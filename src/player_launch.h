#pragma once
// What the command line of the player starts (src/launch.c), a function for
// each kind: a plain run, `lub check`, `lub edit`, `lub export`.
//
// Not launch.h: macOS has a header of that name, which the headers of its
// frameworks include, and src is on the include path.
#include "run.h"

typedef struct LubPlayer LubPlayer;

// Runs the app that the player carries, or the one in the directory of
// `--mount lider=<dir>`, for the game that the options name.
SDL_AppResult launch_edit(RunOptions *options, const LubPlayer *player);

// Runs one frame of the program without drawing, and puts what a player needs
// to run it into a directory.
SDL_AppResult launch_export(RunOptions *options);

// ---- For all of them

// The program that a word of the command line means: a .csproj, a .tcsb, or
// the name of a sample. NULL: the .tcsb beside lub, or NULL when there is none.
const char *launch_find(const char *word);

// Where the paths of the program go, and the .csproj that declares its mounts:
// that of the program, or for a .tcsb the one of the same name beside it, which
// `lub export` puts there.
void launch_place(LubHostOpts *host, const char *program);

bool launch_is_file(const char *path);
