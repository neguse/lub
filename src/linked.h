#pragma once
// The programs that are linked into a game made with `tcs c`: its own, and
// those of the games that it opens with App.Use.
#include "player.h"

// The program as an origin, called `name` in the log. NULL as the program:
// there is none of this name, which the player is told. NULL without memory.
Origin *linked_open(const TcsProgram *program, const char *name);

// What LUB_GAME_APPS (CMakeLists.txt) says. The last one has no module.
typedef struct LinkedApp {
  const char *module; // as the game calls it in App.Use
  const TcsProgram *program;
} LinkedApp;
extern const LinkedApp linked_apps[];
