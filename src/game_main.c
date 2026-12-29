// A game made with `tcs c`: its program is linked in, and neither the VM nor
// the compiler is there.
#include "linked.h"
#include "log.h"
#include "opened.h"
#include "run.h"
#include <SDL3/SDL.h>
#ifdef SDL_PLATFORM_ANDROID
#include "android.h"
#endif
#define SDL_MAIN_USE_CALLBACKS 1
#include <SDL3/SDL_main.h>

static Origin *open_game(const RunOptions *options, const char **module) {
  (void)options;
  (void)module;
  return linked_open(&tcs_program, "the game");
}

SDL_AppResult SDL_AppInit(void **state, int argc, char **argv) {
  (void)state;
  log_start();
  static const RunKind kind = {open_game, &opened_apps, NULL, NULL};
  RunOptions options = {0};
#ifdef SDL_PLATFORM_ANDROID
  argv = android_args(&argc, argv);
#endif
  if (!lub_host_args(argc - 1, argv + 1, &options.host, &options.entry,
                     &options.controlled))
    return SDL_APP_FAILURE;
  return run_begin(&options, &kind);
}

SDL_AppResult SDL_AppEvent(void *state, SDL_Event *event) {
  (void)state;
  return run_event(event);
}

SDL_AppResult SDL_AppIterate(void *state) {
  (void)state;
  return run_iterate();
}

void SDL_AppQuit(void *state, SDL_AppResult result) {
  (void)state;
  run_end(result);
}
