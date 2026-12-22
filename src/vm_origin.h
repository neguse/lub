#pragma once
// Programs for the VM (player.h): a module, which stays as it is, and a project
// that is being edited.
#include "player.h"

// A program of the VM. NULL without memory.
Program *program_of_vm(TcsProgram *tcs);

// The program in this file: a .csproj is a project, everything else a module.
// path is of this machine and absolute. NULL without memory.
Origin *origin_of(const char *path);
Origin *module_open(const char *path);
Origin *live_open(const char *csproj);

// What an editor has for a source of a project (project_edit). Nothing for a
// module.
void live_edit(Origin *origin, const char *path, const char *text);
// NULL when the origin is no project.
struct Project *live_project(Origin *origin);
