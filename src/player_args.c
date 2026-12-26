#include "player_args.h"
#include "api_internal.h"
#include "log.h"
#include <SDL3/SDL_log.h>
#include <SDL3/SDL_stdinc.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef enum PlayerArg {
  PLAYER_ARG_END,        // no arguments left
  PLAYER_ARG_BAD,        // PlayerArgs.error says why
  PLAYER_ARG_POSITIONAL, // not an option: the entry, or the os of lub export
  PLAYER_ARG_ENTRY,
  PLAYER_ARG_BACKEND,
  PLAYER_ARG_EXTENSION,
  PLAYER_ARG_CAPTURE,
  PLAYER_ARG_CAPTURE_FRAME,
  PLAYER_ARG_FIXED_DT,
  PLAYER_ARG_OUT, // -o of lub export
  PLAYER_ARG_DIGEST,
  PLAYER_ARG_DIGEST_TRACE,
  PLAYER_ARG_PROFILE,
  PLAYER_ARG_GPU_STATS,
  PLAYER_ARG_GPU_VALIDATION,
  PLAYER_ARG_VULKAN_RENDER_PASS,
  PLAYER_ARG_READBACK_FIXED_LATENCY,
  PLAYER_ARG_HEADLESS,
  PLAYER_ARG_WINDOW,
  PLAYER_ARG_CONTROL,
  PLAYER_ARG_STATE_DIR,
  PLAYER_ARG_DEBUG,
  PLAYER_ARG_VIRTUAL,
  PLAYER_ARG_MOUNT,
  PLAYER_ARG_EXIT_FILE,
  PLAYER_ARG_COUNT
} PlayerArg;

typedef struct PlayerArgs {
  int argc;
  char **argv;
  int next; // index in argv of the next argument to read
  // index in argv of the first argument after "--": what follows is the
  // app's (App.Args), and lub reads none of it. 0 when there is no "--"
  int app;
  unsigned seen; // bit (1 << PlayerArg) of each option read so far
  // The switches of --virtual given so far, once argv has ended (k_virtual)
  int virtual_next;
  char error[128];
} PlayerArgs;

// Every option of the players. An option with a value names what it takes in
// the error for a missing one. An option with a value given twice is an error,
// since one of the two values would be dropped without a word, unless the
// option collects its values (many).
static const struct {
  const char *name;
  const char *value; // NULL for an option without a value
  bool many;
} k_options[PLAYER_ARG_COUNT] = {
    [PLAYER_ARG_ENTRY] = {"--entry", "CLASS"},
    [PLAYER_ARG_BACKEND] = {"--backend", "<backend>[:<device>]"},
    [PLAYER_ARG_EXTENSION] = {"--extension", "LIB", true},
    [PLAYER_ARG_CAPTURE] = {"--capture", "PNG"},
    [PLAYER_ARG_CAPTURE_FRAME] = {"--capture-frame", "N"},
    [PLAYER_ARG_FIXED_DT] = {"--fixed-dt", "S"},
    [PLAYER_ARG_OUT] = {"-o", "DIR"},
    [PLAYER_ARG_DIGEST] = {"--digest"},
    [PLAYER_ARG_DIGEST_TRACE] = {"--digest-trace"},
    [PLAYER_ARG_PROFILE] = {"--profile", "N"},
    [PLAYER_ARG_GPU_STATS] = {"--gpu-stats", "N"},
    [PLAYER_ARG_GPU_VALIDATION] = {"--gpu-validation"},
    [PLAYER_ARG_VULKAN_RENDER_PASS] = {"--vulkan-render-pass"},
    [PLAYER_ARG_READBACK_FIXED_LATENCY] = {"--readback-fixed-latency"},
    [PLAYER_ARG_HEADLESS] = {"--headless"},
    [PLAYER_ARG_WINDOW] = {"--window"},
    [PLAYER_ARG_CONTROL] = {"--control"},
    [PLAYER_ARG_STATE_DIR] = {"--state-dir", "DIR"},
    [PLAYER_ARG_DEBUG] = {"--debug"},
    [PLAYER_ARG_VIRTUAL] = {"--virtual"},
    [PLAYER_ARG_MOUNT] = {"--mount", "PREFIX=DIR", true},
    [PLAYER_ARG_EXIT_FILE] = {"--exit-file", "FILE"},
};

// The device a virtual run draws with: the CPU rasterizer of the OS, so that
// the same commands draw the same pixels on any machine with that OS. macOS
// has none, so there the machine's GPU draws.
#if defined(_WIN32)
#define VIRTUAL_BACKEND "d3d12:warp"
#elif defined(__APPLE__)
#define VIRTUAL_BACKEND "metal"
#else
#define VIRTUAL_BACKEND "sdlgpu:lavapipe"
#endif

// --virtual names these switches: a run that a program drives by commands,
// that shows nothing, reads no clock, draws the same pixels on any machine of
// the OS, and keeps nothing after it ends. Each is given unless the command
// line gives it, or the switch that is its opposite (unless).
static const struct {
  PlayerArg arg;
  PlayerArg unless;
  // The value of an option with one. NULL for --state-dir: a fresh temporary
  // directory, removed when the run ends.
  const char *value;
} k_virtual[] = {
    {PLAYER_ARG_CONTROL, PLAYER_ARG_END, NULL},
    {PLAYER_ARG_HEADLESS, PLAYER_ARG_WINDOW, NULL},
    // One step of the physics worlds' default FixedDt per frame
    {PLAYER_ARG_FIXED_DT, PLAYER_ARG_END, "0.0166666666666667"},
    {PLAYER_ARG_BACKEND, PLAYER_ARG_END, VIRTUAL_BACKEND},
    {PLAYER_ARG_STATE_DIR, PLAYER_ARG_END, NULL},
};

#define SEEN(args, a) (((args)->seen & (1u << (a))) != 0)

static PlayerArg bad(PlayerArgs *args, const char *fmt, const char *what) {
  snprintf(args->error, sizeof(args->error), fmt, what);
  return PLAYER_ARG_BAD;
}

// The next switch of --virtual that the command line did not give
static PlayerArg next_virtual(PlayerArgs *args, const char **value) {
  while (args->virtual_next < (int)(sizeof k_virtual / sizeof *k_virtual)) {
    int i = args->virtual_next++;
    PlayerArg a = k_virtual[i].arg;
    if (SEEN(args, a) || (k_virtual[i].unless != PLAYER_ARG_END &&
                          SEEN(args, k_virtual[i].unless)))
      continue;
    *value = k_virtual[i].value;
    return a;
  }
  return PLAYER_ARG_END;
}

// Reads the argument at args->next, and the value of an option that takes
// one. *value is that value, or the positional argument itself. "--" ends
// lub's arguments (args->app). Once they have ended, a --virtual among them
// gives the switches it names that the command line did not give, as if they
// were written last; PLAYER_ARG_STATE_DIR comes from it with *value NULL, for
// a fresh temporary directory.
static PlayerArg next_arg(PlayerArgs *args, const char **value) {
  if (args->next >= args->argc) {
    if (!SEEN(args, PLAYER_ARG_VIRTUAL))
      return PLAYER_ARG_END;
#ifdef __EMSCRIPTEN__
    // The page shows the game, and the browser has no CPU device to choose
    return bad(args, "%s is not available on the web player", "--virtual");
#else
    return next_virtual(args, value);
#endif
  }
  const char *arg = args->argv[args->next++];
  if (strcmp(arg, "--") == 0) {
    args->app = args->next;
    args->next = args->argc;
    return next_arg(args, value);
  }
  *value = arg;
  if (arg[0] != '-')
    return PLAYER_ARG_POSITIONAL;
  for (int a = PLAYER_ARG_POSITIONAL + 1; a < PLAYER_ARG_COUNT; a++) {
    if (strcmp(arg, k_options[a].name) != 0)
      continue;
    // --window is the opposite of --headless: with both, one would be dropped
    if ((a == PLAYER_ARG_WINDOW && SEEN(args, PLAYER_ARG_HEADLESS)) ||
        (a == PLAYER_ARG_HEADLESS && SEEN(args, PLAYER_ARG_WINDOW)))
      return bad(args, "%s and --headless are opposites; give one", "--window");
    if (!k_options[a].value) {
      args->seen |= 1u << a;
      return (PlayerArg)a;
    }
    // An empty value, or one that starts with '-', is missing too: a script
    // whose variable B was never set passes `--backend "$B"` as an empty
    // value, and `--backend $B --headless` as `--backend --headless`. Taking
    // the next option for the value would fail later with an error that does
    // not name this option. No value lub takes starts with '-': a number is
    // never negative, and a path that does is written ./-x
    if (args->next >= args->argc || !args->argv[args->next][0] ||
        args->argv[args->next][0] == '-') {
      snprintf(args->error, sizeof(args->error), "%s needs %s", arg,
               k_options[a].value);
      return PLAYER_ARG_BAD;
    }
    if (!k_options[a].many && SEEN(args, a))
      return bad(args, "%s is given twice", arg);
    args->seen |= 1u << a;
    *value = args->argv[args->next++];
    return (PlayerArg)a;
  }
  return bad(args, "unknown argument %s", arg);
}

// The app's arguments (after "--") as LubHostOpts.args takes them: each
// followed by a NUL, in one block the caller frees with free(). NULL with
// *len 0 when there are none.
static char *app_args(const PlayerArgs *args, size_t *len) {
  *len = 0;
  if (!args->app)
    return NULL;
  for (int i = args->app; i < args->argc; i++)
    *len += strlen(args->argv[i]) + 1;
  char *out = *len ? (char *)malloc(*len) : NULL;
  if (!out) {
    *len = 0;
    return NULL;
  }
  size_t at = 0;
  for (int i = args->app; i < args->argc; i++) {
    size_t n = strlen(args->argv[i]) + 1;
    memcpy(out + at, args->argv[i], n);
    at += n;
  }
  return out;
}

bool player_args_add_line(LubStr *lines, const char *line) {
  size_t size = (size_t)lines->len + strlen(line) + 2;
  char *all = (char *)malloc(size);
  if (!all)
    return false;
  SDL_snprintf(all, size, "%.*s%s\n", (int)lines->len,
               lines->len ? lines->ptr : "", line);
  *lines = lub_str_c(all);
  return true;
}

// The value of an option that takes a number of frames. false after a line that
// says why.
static bool read_frames(PlayerArg arg, const char *value, int32_t *out) {
  char *end;
  long frames = strtol(value, &end, 10);
  if (*end || frames <= 0 || frames > INT32_MAX) {
    log_error("lub: %s needs N > 0, not %s", k_options[arg].name, value);
    return false;
  }
  *out = (int32_t)frames;
  return true;
}

bool player_args_read(RunOptions *out, int argc, char **argv, int first) {
  *out = (RunOptions){0};
  LubHostOpts *host = &out->host;
  PlayerArgs args = {.argc = argc, .argv = argv, .next = first};
  const char *value;
  char *end;
  for (PlayerArg arg; (arg = next_arg(&args, &value)) != PLAYER_ARG_END;) {
    switch (arg) {
    case PLAYER_ARG_END:
    case PLAYER_ARG_COUNT:
    case PLAYER_ARG_VIRTUAL: // the switches that it names come by themselves
      break;
    case PLAYER_ARG_BAD:
      log_error("lub: %s", args.error);
      return false;
    case PLAYER_ARG_POSITIONAL:
      if (out->word_count == RUN_WORDS) {
        log_error("lub: unknown argument %s", value);
        return false;
      }
      out->words[out->word_count++] = value;
      break;
    case PLAYER_ARG_ENTRY:
      out->entry = value;
      break;
    case PLAYER_ARG_OUT:
      out->out = value;
      break;
    case PLAYER_ARG_EXTENSION:
      if (out->extension_count == RUN_EXTENSIONS) {
        log_error("lub: --extension: too many");
        return false;
      }
      out->extensions[out->extension_count++] = value;
      break;
    case PLAYER_ARG_BACKEND:
      host->backend = lub_str_c(value);
      break;
    case PLAYER_ARG_CAPTURE:
      host->capture_path = lub_str_c(value);
      if (!host->capture_frame)
        host->capture_frame = 30;
      break;
    case PLAYER_ARG_CAPTURE_FRAME:
      if (!read_frames(arg, value, &host->capture_frame))
        return false;
      break;
    case PLAYER_ARG_PROFILE:
      if (!read_frames(arg, value, &host->profile_every))
        return false;
      break;
    case PLAYER_ARG_GPU_STATS:
      if (!read_frames(arg, value, &host->gpu_stats_every))
        return false;
      break;
    case PLAYER_ARG_GPU_VALIDATION:
      host->gpu_validation = true;
      break;
    case PLAYER_ARG_VULKAN_RENDER_PASS:
      host->vulkan_render_pass = true;
      break;
    case PLAYER_ARG_EXIT_FILE:
      host->exit_file = lub_str_c(value);
      break;
    case PLAYER_ARG_FIXED_DT:
      host->fixed_dt = strtof(value, &end);
      if (*end || !(host->fixed_dt > 0 && host->fixed_dt <= 0.25f)) {
        log_error("lub: --fixed-dt needs 0 < S <= 0.25, not %s", value);
        return false;
      }
      break;
    case PLAYER_ARG_DIGEST:
      host->digest = true;
      break;
    case PLAYER_ARG_DIGEST_TRACE:
      host->digest = host->digest_trace = true;
      break;
    case PLAYER_ARG_READBACK_FIXED_LATENCY:
      host->readback_fixed_latency = true;
      break;
    case PLAYER_ARG_HEADLESS:
      host->headless = true;
      break;
    case PLAYER_ARG_WINDOW:
      host->headless = false;
      break;
    case PLAYER_ARG_CONTROL:
      out->controlled = true;
      break;
    case PLAYER_ARG_DEBUG:
      host->debug = true;
      break;
    case PLAYER_ARG_STATE_DIR:
#ifdef __EMSCRIPTEN__
      log_error("lub: on the web the saves are in the page, so there is no "
                "--state-dir");
      return false;
#else
      if (value)
        host->state_dir = lub_str_c(value);
      else
        host->state_dir_temporary = true;
      break;
#endif
    case PLAYER_ARG_MOUNT:
      if (!player_args_add_line(&host->mounts, value))
        return false;
      break;
    }
  }
  size_t size = 0;
  char *words = app_args(&args, &size);
  if (words)
    host->args = (LubStr){words, (int32_t)size};
  if (out->controlled && host->capture_path.len > 0) {
    log_error("lub: under --control the command run captures, not --capture");
    return false;
  }
  if (out->controlled && host->digest_trace) {
    log_error("lub: --digest-trace writes to stdout, where --control answers");
    return false;
  }
  return true;
}

bool lub_host_args(int32_t argc, char **argv, LubHostOpts *opts,
                   const char **entry, bool *controlled) {
  RunOptions options;
  if (!player_args_read(&options, argc, argv, 0))
    return false;
  if (options.word_count || options.out || options.extension_count) {
    log_error("lub: this is one game: it takes neither a project nor -o and "
              "--extension");
    return false;
  }
  *opts = options.host;
  *entry = options.entry;
  *controlled = options.controlled;
  return true;
}

void player_args_virtual_text(char *out, size_t cap) {
  size_t n = 0;
  out[0] = '\0';
  for (size_t i = 0; i < sizeof k_virtual / sizeof *k_virtual && n < cap; i++) {
    const char *value = k_virtual[i].value;
    if (k_options[k_virtual[i].arg].value && !value)
      value = "<a fresh temporary directory>";
    int w = snprintf(out + n, cap - n, "%s%s%s%s", i ? " " : "",
                     k_options[k_virtual[i].arg].name, value ? " " : "",
                     value ? value : "");
    if (w < 0)
      break;
    n += (size_t)w;
  }
}
