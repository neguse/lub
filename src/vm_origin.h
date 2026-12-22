#pragma once
// Programs for the VM (player.h): a module, which stays as it is, and a project
// that is being edited.
#include "player.h"

// A program of the VM. NULL without memory.
Program *program_of_vm(TcsProgram *tcs);

// The module (.tcsb) in these bytes, which are copied. `name` is for the log.
Origin *module_open(const char *name, const uint8_t *bytes, size_t size);

// The project of a .csproj, which is an absolute path. Its first program comes
// with the first update.
Origin *live_open(const char *csproj);
// What an editor has for a source of it (project_edit).
void live_edit(Origin *live, const char *path, const char *text);
// NULL when the origin is no project.
struct Project *live_project(Origin *origin);
