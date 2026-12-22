// A game made with `tcs c`: its program is linked in, and neither the VM nor
// the compiler is there.
#include "run.h"
#include <SDL3/SDL.h>
#define SDL_MAIN_USE_CALLBACKS 1
#include <SDL3/SDL_main.h>
#include <stdlib.h>

// The program is there once, and nothing ever comes after it.
static void update(Origin *origin, Player *player) {
  (void)origin;
  if (player_program(player))
    return;
  Program *program = program_new(&tcs_program, NULL);
  if (program)
    player_take(player, program, "the game", SDL_GetTicksNS());
  program_drop(program);
}

static void nothing(Origin *origin) { (void)origin; }

static Origin *open_linked(const RunOptions *options, const char **game) {
  static Origin origin = {update, nothing, false};
  if (options->word_count || options->out || options->extension_count) {
    SDL_Log("lub: this is one game: it takes neither a project nor -o and "
            "--extension");
    return NULL;
  }
  int32_t count;
  const TcsGame *games = tcs_games(&tcs_program, &count);
  *game = options->entry ? options->entry : count ? games[0].name : "";
  if (count == 1 || options->entry)
    return &origin;
  SDL_Log("lub: the program has %d games; --entry says which one", (int)count);
  return NULL;
}

SDL_AppResult SDL_AppInit(void **state, int argc, char **argv) {
  (void)state;
  static const RunKind kind = {open_linked, NULL, NULL};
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
