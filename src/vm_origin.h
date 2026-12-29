#pragma once
// Programs for the VM (player.h): a module, which stays as it is, and a project
// that is being edited.
#include "player.h"

// A program of the VM. NULL without memory.
Program *program_of_vm(TcsProgram *tcs);

// As origin_of (player.h). NULL without memory.
Origin *module_open(const char *path, const char *name);
// The same with what is in the file. The bytes become the origin's, which gives
// them back with files_free.
Origin *module_of_bytes(char *bytes, size_t size, const char *name);
Origin *live_open(const char *csproj);
