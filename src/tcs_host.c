#ifdef __EMSCRIPTEN__
#define SDL_MAIN_USE_CALLBACKS 1
#include "api_internal.h"
#include "host_api.h"
#include <SDL3/SDL.h>
#include <SDL3/SDL_main.h>
#include <emscripten.h>
#include <lub/lub_host.h>
#else
#include <SDL3/SDL_timer.h>
#include <lub/lub_host.h>
#ifdef __ANDROID__
// On Android, the SDL Activity (SDLActivity) calls SDL_main in libmain.so.
// SDL_main.h turns the main below into SDL_main.
#include <SDL3/SDL_main.h>
#endif
#endif
#include "controller.h"
#include "player_args.h"
#include "watchdog.h"
#include <setjmp.h>
#include LUB_TCS_GAME
#include LUB_TCS_BINDING
#ifndef LUB_TCS_ENTRY
#error                                                                         \
    "no entry in binding: pass the game sources (a class with static void OnFrame(float)) to lub-gen tcs, or --entry CLASS; regenerate older bindings"
#endif

// A fault in a callback (tcs_fault) aborts that callback and asks OnError of
// the entry what to do (Log if there is none). If OnError itself faults or
// returns anything other than Log, Abort (exits with exit code 1). A fault in a
// callback that a runtime function is calling (a query visitor) is handled by
// the binding (tcs_lub_callback_fault): the query is null. A fault in a static
// initializer leaves the game unstarted (tcs_host_load), as a module that does
// not load on the tcs VM player; the web player has no unstarted state, so
// there it stops the process.
static jmp_buf tcs_fault_jmp;
static bool tcs_fault_armed;
static const char *tcs_fault_kind;
// --control (src/controller.h) was given: faults are also error events
static bool tcs_controlled;
// The kind of the fault of a static initializer, or NULL: no callback runs
static const char *tcs_unloaded;

static void tcs_host_on_fault(const char *kind) {
  tcs_lub_callback_fault(kind);
  if (!tcs_fault_armed)
    return;
  tcs_fault_armed = false;
  tcs_fault_kind = kind;
  longjmp(tcs_fault_jmp, 1);
}

static void tcs_host_ask_on_error(void) {
  int32_t action = LUB_ERROR_ACTION_ABORT;
  tcs_lib_unwind();
  tcs_fault_armed = true;
  watchdog_enter("OnError");
  if (setjmp(tcs_fault_jmp) == 0) {
    action = tcs_game_on_error(tcs_fault_kind);
    tcs_fault_armed = false;
    watchdog_leave();
  } else {
    watchdog_leave();
    tcs_lib_unwind();
    if (tcs_controlled)
      control_fault("OnError", tcs_fault_kind);
  }
  if (action != LUB_ERROR_ACTION_LOG)
    lub_app_quit(tcs_lub_context, 1);
}

typedef enum {
  TCS_HOOK_INIT,
  TCS_HOOK_EVENT,
  TCS_HOOK_FRAME,
  TCS_HOOK_QUIT
} TcsHook;

static const char *const tcs_hook_names[] = {"OnInit", "OnEvent", "OnFrame",
                                             "OnQuit"};

// Calls one callback.
// true if it finishes without a fault.
static bool tcs_host_call(TcsHook hook, const LubEventData *event, float dt) {
  if (tcs_unloaded)
    return false;
  tcs_fault_armed = true;
  watchdog_enter(tcs_hook_names[hook]);
  if (setjmp(tcs_fault_jmp) != 0) {
    watchdog_leave();
    // The C fault has a kind and no stack trace
    if (tcs_controlled)
      control_fault(tcs_hook_names[hook], tcs_fault_kind);
    tcs_host_ask_on_error();
    return false;
  }
  switch (hook) {
  case TCS_HOOK_INIT:
    tcs_game_on_init();
    break;
  case TCS_HOOK_EVENT:
    tcs_game_on_event(event);
    break;
  case TCS_HOOK_FRAME:
    tcs_game_on_frame(dt);
    break;
  case TCS_HOOK_QUIT:
    tcs_game_on_quit();
    break;
  }
  tcs_fault_armed = false;
  watchdog_leave();
  return true;
}

#ifdef __EMSCRIPTEN__
static bool tcs_shutting_down;

// Called by the page before removing the player (once removed, SDL_AppQuit is
// not called). Stops the loop, runs OnQuit, then releases the runtime (the SDL
// event handler is removed by SDL_Quit in lub_host_destroy). Host.Send in
// OnQuit is synchronous, so the save message reaches the page before the
// context goes away. The second and later calls, and calls from inside OnQuit
// (the page receives the message and calls this right away), do nothing.
EMSCRIPTEN_KEEPALIVE void lub_tcs_shutdown(void) {
  if (!tcs_lub_context || tcs_shutting_down)
    return;
  tcs_shutting_down = true;
  emscripten_cancel_main_loop();
  tcs_host_call(TCS_HOOK_QUIT, NULL, 0);
  lub_host_destroy(tcs_lub_context);
  tcs_lub_context = NULL;
}

EMSCRIPTEN_KEEPALIVE void lub_tcs_volume(float volume) {
  if (tcs_lub_context)
    lub_audio_master_volume(tcs_lub_context, volume);
}

SDL_AppResult SDL_AppInit(void **appstate, int argc, char **argv) {
  (void)appstate;
  (void)argc;
  (void)argv;
  LubHostOpts opts = {0};
  tcs_lub_context = lub_host_create(&opts);
  if (!tcs_lub_context)
    return SDL_APP_FAILURE;
  tcs_lib_on_fault(tcs_host_on_fault);
  tcs_lib_init();
  tcs_host_call(TCS_HOOK_INIT, NULL, 0);
  return lub_host_start(tcs_lub_context) == LUB_OK ? SDL_APP_CONTINUE
                                                   : SDL_APP_FAILURE;
}

SDL_AppResult SDL_AppEvent(void *appstate, SDL_Event *event) {
  (void)appstate;
  LubEventData translated;
  if (!lub_host_translate_event(lub_api_app(tcs_lub_context), event,
                                &translated))
    return SDL_APP_CONTINUE;
  if (translated.kind == LUB_EVENT_KIND_QUIT)
    return SDL_APP_SUCCESS;
  tcs_host_call(TCS_HOOK_EVENT, &translated, 0);
  return SDL_APP_CONTINUE;
}

SDL_AppResult SDL_AppIterate(void *appstate) {
  (void)appstate;
  // Do not run the frame in which OnEvent called Quit
  if (lub_host_quit_requested(tcs_lub_context))
    return SDL_APP_SUCCESS;
  float dt;
  if (lub_host_frame_begin(tcs_lub_context, &dt)) {
    bool ok = tcs_host_call(TCS_HOOK_FRAME, NULL, dt);
    lub_host_frame_end(tcs_lub_context, ok);
  }
  return lub_host_quit_requested(tcs_lub_context) ? SDL_APP_SUCCESS
                                                  : SDL_APP_CONTINUE;
}

void SDL_AppQuit(void *appstate, SDL_AppResult result) {
  (void)appstate;
  (void)result;
  lub_tcs_shutdown();
}
#else
// --control: the game's callbacks, for the commands
static void control_event(void *user, const LubEventData *event) {
  (void)user;
  tcs_host_call(TCS_HOOK_EVENT, event, 0);
}

static bool control_frame(void *user) {
  (void)user;
  float dt;
  if (!lub_host_frame_begin(tcs_lub_context, &dt))
    return false;
  bool ok = tcs_host_call(TCS_HOOK_FRAME, NULL, dt);
  lub_host_frame_end(tcs_lub_context, ok);
  return true;
}

// Console output of the game: log events
static void control_console(const char *text, size_t length) {
  control_write(NULL, text, length);
}

// The game does not start once a static initializer faulted
static const char *control_unstarted(void *user, const char **errors) {
  (void)user;
  *errors = tcs_unloaded;
  return tcs_unloaded ? "its module did not load" : NULL;
}

// Runs the static initializers: false if one faulted (tcs_unloaded)
static bool tcs_host_load(void) {
  tcs_fault_armed = true;
  if (setjmp(tcs_fault_jmp) != 0) {
    tcs_lib_unwind();
    tcs_unloaded = tcs_fault_kind;
    return false;
  }
  tcs_lib_init();
  tcs_fault_armed = false;
  return true;
}

// The options of the tcs VM player (src/player_args.c) that this player takes,
// and the same errors for the rest. It builds nothing and loads no module, so
// --entry, --extension and an entry are unknown here. It has no project, so
// the game's relative paths go to the working directory, and its mounts are
// cs-lib and those --mount gives
static bool parse_args(int argc, char **argv, LubHostOpts *opts) {
  PlayerArgs args = {.argc = argc, .argv = argv, .next = 1};
  const char *value;
  for (PlayerArg arg;
       (arg = player_arg_next(&args, &value)) != PLAYER_ARG_END;) {
    switch (arg) {
    case PLAYER_ARG_BAD:
      fprintf(stderr, "lub: %s\n", args.error);
      return false;
    case PLAYER_ARG_DIGEST:
      opts->digest = true;
      break;
    case PLAYER_ARG_HEADLESS:
      opts->headless = true;
      break;
    case PLAYER_ARG_WINDOW:
      opts->headless = false;
      break;
    case PLAYER_ARG_CONTROL:
      tcs_controlled = true;
      break;
    case PLAYER_ARG_DEBUG:
      opts->debug = true;
      break;
    case PLAYER_ARG_VIRTUAL:
      break;
    case PLAYER_ARG_BACKEND:
      opts->backend = (LubStr){value, (int32_t)strlen(value)};
      break;
    case PLAYER_ARG_FIXED_DT:
      opts->fixed_dt = strtof(value, NULL);
      break;
    case PLAYER_ARG_CAPTURE_FRAME:
      opts->capture_frame = atoi(value);
      break;
    case PLAYER_ARG_CAPTURE:
      opts->capture_path = (LubStr){value, (int32_t)strlen(value)};
      break;
    case PLAYER_ARG_STATE_DIR:
      if (value)
        opts->state_dir = (LubStr){value, (int32_t)strlen(value)};
      else
        opts->state_dir_temporary = true;
      break;
    case PLAYER_ARG_MOUNT: {
      // Lines for LubHostOpts.mounts, which checks them
      static char mounts[4096];
      size_t used = strlen(mounts);
      if (snprintf(mounts + used, sizeof(mounts) - used, "%s\n", value) >=
          (int)(sizeof(mounts) - used)) {
        fprintf(stderr, "lub: --mount: too many\n");
        return false;
      }
      opts->mounts = (LubStr){mounts, (int32_t)strlen(mounts)};
      break;
    }
    default:
      fprintf(stderr, "lub: unknown argument %s\n", args.option);
      return false;
    }
  }
  size_t app_len = 0;
  char *app_args = player_args_app(&args, &app_len);
  if (app_args)
    opts->args = (LubStr){app_args, (int32_t)app_len};
  return true;
}

int main(int argc, char **argv) {
  LubHostOpts opts = {0};
  if (!parse_args(argc, argv, &opts))
    return 1;
  if (tcs_controlled && opts.capture_path.len > 0) {
    fprintf(stderr,
            "lub: under --control, the run command captures (not --capture)\n");
    return 1;
  }
  tcs_lub_context = lub_host_create(&opts);
  if (!tcs_lub_context)
    return 1;
  // Before the static initializers, so that what they and OnInit write are log
  // events of frame 0. This player does not reload, and has no value tree to
  // inspect.
  ControlPlayer player = {NULL, control_event, control_frame, NULL,
                          control_unstarted};
  if (tcs_controlled && !control_start(tcs_lub_context, &player)) {
    lub_host_destroy(tcs_lub_context);
    return 1;
  }
  if (tcs_controlled)
    tcs_lib_on_write(control_console);
  tcs_lib_on_fault(tcs_host_on_fault);
  // Without --control nothing is left to answer, and nothing can make the game
  // start, so it ends here
  if (!tcs_host_load() && !tcs_controlled) {
    lub_host_destroy(tcs_lub_context);
    return 1;
  }
  tcs_host_call(TCS_HOOK_INIT, NULL, 0);
  if (lub_host_start(tcs_lub_context) != LUB_OK) {
    lub_host_destroy(tcs_lub_context);
    return 1;
  }
  while (!lub_host_quit_requested(tcs_lub_context)) {
    LubEventData event;
    while (lub_host_poll_event(tcs_lub_context, &event)) {
      if (event.kind == LUB_EVENT_KIND_QUIT)
        break;
      tcs_host_call(TCS_HOOK_EVENT, &event, 0);
    }
    // Do not run the frame that received Quit or the frame in which OnEvent
    // called Quit
    if (lub_host_quit_requested(tcs_lub_context))
      break;
    // The commands run the frames
    if (tcs_controlled) {
      control_iterate();
      continue;
    }
    float dt;
    if (!lub_host_frame_begin(tcs_lub_context, &dt)) {
      SDL_Delay(16);
      continue;
    }
    bool ok = tcs_host_call(TCS_HOOK_FRAME, NULL, dt);
    lub_host_frame_end(tcs_lub_context, ok);
  }
  tcs_host_call(TCS_HOOK_QUIT, NULL, 0);
  control_end();
  int code = lub_host_exit_code(tcs_lub_context);
  lub_host_destroy(tcs_lub_context);
  return code;
}
#endif
