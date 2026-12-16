#include "player_args.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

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
    [PLAYER_ARG_READBACK_FIXED_LATENCY] = {"--readback-fixed-latency"},
    [PLAYER_ARG_HEADLESS] = {"--headless"},
    [PLAYER_ARG_WINDOW] = {"--window"},
    [PLAYER_ARG_CONTROL] = {"--control"},
    [PLAYER_ARG_STATE_DIR] = {"--state-dir", "DIR"},
    [PLAYER_ARG_DEBUG] = {"--debug"},
    [PLAYER_ARG_VIRTUAL] = {"--virtual"},
    [PLAYER_ARG_MOUNT] = {"--mount", "PREFIX=DIR", true},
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
    args->option = k_options[a].name;
    *value = k_virtual[i].value;
    return a;
  }
  return PLAYER_ARG_END;
}

PlayerArg player_arg_next(PlayerArgs *args, const char **value) {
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
    return player_arg_next(args, value);
  }
  *value = arg;
  args->option = arg;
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

char *player_args_app(const PlayerArgs *args, size_t *len) {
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
