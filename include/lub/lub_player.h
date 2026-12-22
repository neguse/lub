#pragma once
// The player: the program that runs a game from its .csproj or its .tcsb, with
// hot reload. lub is one (src/main.c). A player of your own is the same with C
// for the game linked in, which is the only way to have such C on the web:
//
//   #include <lub/lub_player.h>
//   LUB_EXTERNALS(Ext);                        // from lub_extension.h
//   static const LubExternals externals[] = {{Ext_externals,
//                                             &Ext_externals_count}};
//   static const LubPlayer player = {.externals = externals, .count = 1};
//   LUB_PLAYER_MAIN(&player)
//
// Write it in the one .c file that has main; it includes SDL_main.h.
#define SDL_MAIN_USE_CALLBACKS 1
#include "tcs.h"
#include <SDL3/SDL.h>
#include <SDL3/SDL_main.h>

#ifdef __cplusplus
extern "C" {
#endif

// What LUB_EXTENSION(name, ...) makes when it is linked in.
#define LUB_EXTERNALS(name)                                                    \
  extern const TcsExternal name##_externals[];                                 \
  extern const int32_t name##_externals_count

typedef struct LubExternals {
  const TcsExternal *items;
  const int32_t *count;
} LubExternals;

typedef struct LubPlayer {
  const LubExternals *externals;
  int32_t count;
  // The app that `lub edit` runs: a zip of stored entries (cmake/Pack.cmake)
  // with one .tcsb at its top. NULL = there is no `edit`.
  const void *editor;
  const size_t *editor_size;
} LubPlayer;

// What the callbacks of SDL do. `player` stays good until lub ends.
SDL_AppResult lub_player_init(int argc, char **argv, const LubPlayer *player);
SDL_AppResult lub_player_event(const SDL_Event *event);
SDL_AppResult lub_player_iterate(void);
void lub_player_quit(SDL_AppResult result);

#ifdef __cplusplus
}
#endif

#define LUB_PLAYER_MAIN(player)                                                \
  SDL_AppResult SDL_AppInit(void **state, int argc, char **argv) {             \
    (void)state;                                                               \
    return lub_player_init(argc, argv, (player));                              \
  }                                                                            \
  SDL_AppResult SDL_AppEvent(void *state, SDL_Event *event) {                  \
    (void)state;                                                               \
    return lub_player_event(event);                                            \
  }                                                                            \
  SDL_AppResult SDL_AppIterate(void *state) {                                  \
    (void)state;                                                               \
    return lub_player_iterate();                                               \
  }                                                                            \
  void SDL_AppQuit(void *state, SDL_AppResult result) {                        \
    (void)state;                                                               \
    lub_player_quit(result);                                                   \
  }
