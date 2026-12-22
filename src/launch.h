#pragma once
// The parts of launch.c that `lub edit` and App.Use need too.
#include "player.h"

// The file of a program from what somebody typed: a path, the name of a
// sample, or with NULL what lies beside lub. NULL when there is none.
const char *launch_program(const char *word);

// The program in a .csproj or a .tcsb, a file of this machine. NULL after a
// line that says why.
Origin *launch_origin(const char *path);
