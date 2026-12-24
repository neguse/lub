// A game made with `tcs c`: its program is linked in, and neither the VM nor
// the compiler is there.
#include "linked.h"
#include "log.h"
#include "opened.h"
#include "run.h"
#include <SDL3/SDL.h>
#define SDL_MAIN_USE_CALLBACKS 1
#include <SDL3/SDL_main.h>

static Origin *open_game(const RunOptions *options, const char **module) {
  (void)module;
  if (options->word_count || options->out || options->extension_count) {
    log_error("lub: this is one game: it takes neither a project nor -o and "
              "--extension");
    return NULL;
  }
  return linked_open(&tcs_program, "the game");
}

SDL_AppResult SDL_AppInit(void **state, int argc, char **argv) {
  (void)state;
  log_start();
  static const RunKind kind = {open_game, &opened_apps, NULL, NULL};
  RunOptions options;
  if (!run_options(&options, argc, argv, 1))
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
