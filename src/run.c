// One run that plays a game (run.h).
#include "run.h"
#include "api_internal.h"
#include "game_host.h"
#include "log.h"
#include "player_args.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>
#ifdef __EMSCRIPTEN__
#include <emscripten.h>
#endif

static struct {
  LubContext *ctx;
  Player *player;
  bool is_live;    // a program that is not there yet can still come
  bool controlled; // --control: frames and reloads are commands
  bool is_started; // the game has run Init, and what it draws with is open
  bool (*finish)(void);
} run;

// ---- The command line

bool run_add_line(LubStr *lines, const char *line) {
  size_t size = (size_t)lines->len + strlen(line) + 2;
  char *all = (char *)malloc(size);
  if (!all)
    return false;
  SDL_snprintf(all, size, "%.*s%s\n", (int)lines->len,
               lines->len ? lines->ptr : "", line);
  *lines = lub_str_c(all);
  return true;
}

bool run_options(RunOptions *out, int argc, char **argv, int first) {
  *out = (RunOptions){0};
  LubHostOpts *host = &out->host;
  PlayerArgs args = {.argc = argc, .argv = argv, .next = first};
  const char *value;
  char *end;
  for (PlayerArg arg;
       (arg = player_arg_next(&args, &value)) != PLAYER_ARG_END;) {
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
    case PLAYER_ARG_CAPTURE_FRAME: {
      long frame = strtol(value, &end, 10);
      if (*end || frame <= 0 || frame > INT32_MAX) {
        log_error("lub: --capture-frame needs N > 0, not %s", value);
        return false;
      }
      host->capture_frame = (int32_t)frame;
      break;
    }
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
      if (!run_add_line(&host->mounts, value))
        return false;
      break;
    }
  }
  size_t size = 0;
  char *words = player_args_app(&args, &size);
  if (words)
    host->args = (LubStr){words, (int32_t)size};
  if (out->controlled && host->capture_path.len > 0) {
    log_error("lub: under --control the command run captures, not --capture");
    return false;
  }
  return true;
}

// ---- The loop

static App *app(void) { return lub_api_app(run.ctx); }

// Behind the Init of the first game: opens what it asked for.
static bool start(void) {
  run.is_started = true;
  return lub_host_start(run.ctx) == LUB_OK;
}

// One frame, or what stands in its place.
static LubHostStep step(void) {
  float dt;
  LubHostStep what = lub_host_frame_begin(run.ctx, &dt);
  if (what == LUB_HOST_RESTART) {
    player_restart(run.player);
    return what;
  }
  // As late as it can be, so that what was saved a moment ago runs in this
  // frame; and without one too, so that errors are seen
  if (!run.controlled && what != LUB_HOST_END)
    player_update(run.player);
  if (what == LUB_HOST_FRAME) {
    // A game that has to make room for the new code has its last frame now
    app()->quitting = app()->quitting || app()->restart_requested;
    player_frame(run.player, dt);
    lub_host_frame_end(run.ctx);
  }
  return what;
}

static SDL_AppResult result(void) {
  bool went_well =
      lub_host_exit_code(run.ctx) == 0 && (!run.finish || run.finish());
  return went_well ? SDL_APP_SUCCESS : SDL_APP_FAILURE;
}

// ---- --control (controller.h)

static bool control_frame(void *user) {
  (void)user;
  LubHostStep what;
  do
    what = step();
  while (what == LUB_HOST_RESTART);
  return what == LUB_HOST_FRAME;
}

static ReloadEnd control_reload(void *user, const char **errors) {
  (void)user;
  player_update(run.player);
  if (run.is_started) {
    // The game that has to make room gets its last frame before the new one is
    // there
    while (app()->restart_requested && !game_host_quits(app())) {
      LubHostStep what = step();
      if (what == LUB_HOST_RESTART || what == LUB_HOST_END)
        break;
    }
  } else if (player_heap(run.player) && !start()) {
    lub_app_quit(run.ctx, 1);
  }
  return player_end(run.player, errors);
}

static const char *control_unstarted(void *user, const char **errors) {
  (void)user;
  return player_unstarted(run.player, errors);
}

// ---- run.h

SDL_AppResult run_begin(const RunOptions *options, const RunKind *kind) {
  player_catch_crashes();
  run.controlled = options->controlled;
  run.finish = kind->finish;
  run.ctx = lub_host_create(&options->host);
  if (!run.ctx)
    return SDL_APP_FAILURE;
  const char *module = "";
  Origin *origin = kind->open(options, &module);
  if (!origin)
    return SDL_APP_FAILURE;
  run.is_live = origin->is_live;
  // Only a program that can change is waited for
  ControlPlayer player = {NULL, control_frame,
                          run.is_live ? control_reload : NULL,
                          control_unstarted};
  if (run.controlled && !control_start(run.ctx, &player)) {
    origin->free(origin);
    return SDL_APP_FAILURE;
  }
  run.player =
      player_new(app(), origin, options->entry ? options->entry : "", module);
  if (!run.player)
    return SDL_APP_FAILURE;
  game_host_set(app(), &(GameHost){kind->debug, kind->apps, player_call_sites,
                                   run.player, true});
  player_update(run.player);
  if (player_heap(run.player))
    return start() ? SDL_APP_CONTINUE : SDL_APP_FAILURE;
  // Under --control a program without a game answers its commands. Without a
  // window nobody is there who would mend the source
  bool goes_on = run.controlled || (run.is_live && !options->host.headless);
  return goes_on ? SDL_APP_CONTINUE : SDL_APP_FAILURE;
}

SDL_AppResult run_event(const SDL_Event *event) {
  game_host_sdl_event(app(), event);
  return SDL_APP_CONTINUE;
}

SDL_AppResult run_iterate(void) {
  if (run.controlled && !game_host_quits(app())) {
    control_iterate();
    return SDL_APP_CONTINUE;
  }
  if (!run.is_started) {
    if (game_host_quits(app()))
      return result();
    player_update(run.player);
    if (!player_heap(run.player))
      SDL_Delay(1);
    else if (!start())
      return SDL_APP_FAILURE;
    return SDL_APP_CONTINUE;
  }
  switch (step()) {
  case LUB_HOST_END:
    return result();
  case LUB_HOST_WAIT:
#ifndef __EMSCRIPTEN__
    SDL_Delay(1);
#endif
    return SDL_APP_CONTINUE;
  default:
    return SDL_APP_CONTINUE;
  }
}

static void close(void) {
  player_free(run.player);
  run.player = NULL;
  lub_host_destroy(run.ctx);
  run.ctx = NULL;
}

void run_end(SDL_AppResult result) {
  if (!run.ctx)
    return;
  // What failed without App.Quit fails for whoever reads the exit code too
  if (result == SDL_APP_FAILURE && lub_host_exit_code(run.ctx) == 0)
    lub_app_quit(run.ctx, 1);
  int32_t code = lub_host_exit_code(run.ctx);
  close();
#ifndef __EMSCRIPTEN__
  // SDL gives 0 or 1
  if (code > 1 || code < 0) {
    SDL_Quit();
    exit(code);
  }
#else
  (void)code;
#endif
}

#ifdef __EMSCRIPTEN__
// The page is about to remove the player: SDL would not come back. The game
// gets its last frame first.
EMSCRIPTEN_KEEPALIVE void lub_player_shutdown(void) {
  static bool is_closing; // the game's last frame tells the page, which asks
                          // again
  if (!run.ctx || is_closing)
    return;
  is_closing = true;
  emscripten_cancel_main_loop();
  app()->proc->quit_requested = true;
  if (run.is_started)
    step();
  close();
  is_closing = false;
}

EMSCRIPTEN_KEEPALIVE void lub_player_volume(float volume) {
  if (run.ctx)
    game_host_volume(app(), volume);
}
#endif
