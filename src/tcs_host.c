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
  if (setjmp(tcs_fault_jmp) == 0) {
    action = tcs_game_on_error(tcs_fault_kind);
    tcs_fault_armed = false;
  } else {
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
  if (setjmp(tcs_fault_jmp) != 0) {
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
// The value of the option at argv[*i], or NULL after an error line when it is
// missing, empty or starts with '-', or when the option was given before
// (*seen): the same rule and errors as the tcs VM player (src/vm_args.c) and
// .NET execution give
static const char *option_value(int argc, char **argv, int *i, const char *what,
                                bool *seen) {
  const char *option = argv[*i];
  if (*i + 1 >= argc || !argv[*i + 1][0] || argv[*i + 1][0] == '-') {
    fprintf(stderr, "lub: %s needs %s\n", option, what);
    return NULL;
  }
  if (*seen) {
    fprintf(stderr, "lub: %s is given twice\n", option);
    return NULL;
  }
  *seen = true;
  return argv[++*i];
}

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

int main(int argc, char **argv) {
  LubHostOpts opts = {0};
  bool backend = false, fixed_dt = false, capture = false,
       capture_frame = false;
  for (int i = 1; i < argc; i++) {
    const char *value;
    if (!strcmp(argv[i], "--digest"))
      opts.digest = true;
    else if (!strcmp(argv[i], "--headless"))
      opts.headless = true;
    else if (!strcmp(argv[i], "--control"))
      tcs_controlled = true;
    else if (!strcmp(argv[i], "--backend")) {
      if (!(value =
                option_value(argc, argv, &i, "<backend>[:<device>]", &backend)))
        return 1;
      opts.backend = (LubStr){value, (int32_t)strlen(value)};
    } else if (!strcmp(argv[i], "--fixed-dt")) {
      if (!(value = option_value(argc, argv, &i, "S", &fixed_dt)))
        return 1;
      opts.fixed_dt = strtof(value, NULL);
    } else if (!strcmp(argv[i], "--capture-frame")) {
      if (!(value = option_value(argc, argv, &i, "N", &capture_frame)))
        return 1;
      opts.capture_frame = atoi(value);
    } else if (!strcmp(argv[i], "--capture")) {
      if (!(value = option_value(argc, argv, &i, "PNG", &capture)))
        return 1;
      opts.capture_path = (LubStr){value, (int32_t)strlen(value)};
    } else {
      fprintf(stderr, "lub: unknown argument %s\n", argv[i]);
      return 1;
    }
  }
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
