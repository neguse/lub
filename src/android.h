#pragma once
#include <stdbool.h>

// Startup preparation for the Android player (src/android.c).
// Called by lub_host_create before SDL_Init.
bool android_prepare(void);

// argv with the words of the system property debug.lub.args behind it, so that
// a developer can give the game options without building the app again. main
// calls it before it reads the options. What it returns stays good until the
// process ends.
char **android_args(int *argc, char **argv);
