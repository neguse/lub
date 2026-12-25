#pragma once
// One run of lub that plays a game, from its options (player_args.h) to its
// exit code: the loop, and --control. SDL drives it (SDL_MAIN_USE_CALLBACKS),
// so that the loop is the same where the OS or a web page owns it.
#include "player.h"
#include "player_args.h"
#include <SDL3/SDL_events.h>
#include <SDL3/SDL_init.h>

typedef struct RunKind {
  // The program that the options name, and the file it is from (player_new).
  // NULL after a line that says why
  Origin *(*open)(const RunOptions *options, const char **module);
  const LubAppHooks *apps;    // NULL: the program opens no others
  const LubDebugHooks *debug; // NULL: nothing looks into the program
  // What is to do when the game has ended well. false makes the run fail. NULL
  // for nothing
  bool (*finish)(void);
} RunKind;

// SDL_AppInit, SDL_AppEvent, SDL_AppIterate and SDL_AppQuit. run_end ends the
// process itself when the exit code is one that SDL does not give.
SDL_AppResult run_begin(const RunOptions *options, const RunKind *kind);
SDL_AppResult run_event(const SDL_Event *event);
SDL_AppResult run_iterate(void);
void run_end(SDL_AppResult result);
