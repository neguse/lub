// A program for the VM, and one that comes from a module (vm_origin.h).
#include "extension.h"
#include "files.h"
#include "path_util.h"
#include "tcs-vm/tcs_vm.h"
#include "vm_origin.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

Program *program_of_vm(TcsProgram *tcs) {
  static const ProgramOps ops = {tcs_vm_reload, tcs_vm_notes, tcs_vm_load_state,
                                 tcs_vm_stack, tcs_vm_unload};
  return program_new(tcs, &ops);
}

typedef struct Module {
  Origin origin;
  char *path; // NULL once it was read, with whatever result
  char *name; // for whoever opened it
} Module;

// NULL with why in *why, which is given back with free.
static TcsProgram *read_module(const char *path, char **why) {
  if (!path_ends_with(path, ".tcsb")) {
    *why = strdup("this lub does not compile; it runs a .tcsb");
    return NULL;
  }
  size_t size;
  FileError error;
  char *bytes = files_read(NULL, path, &size, &error);
  if (!bytes) {
    *why = strdup(error.text);
    return NULL;
  }
  Externals externals = {0};
  externals_begin(&externals);
  TcsProgram *tcs = tcs_vm_load((const uint8_t *)bytes, size, externals.items,
                                externals.count, why);
  externals_free(&externals);
  files_free(bytes);
  return tcs;
}

static void update(Origin *origin, Player *player) {
  Module *m = (Module *)origin;
  if (!m->path)
    return;
  uint64_t began = SDL_GetTicksNS();
  char *why = NULL;
  TcsProgram *tcs = read_module(m->path, &why);
  Program *program = tcs ? program_of_vm(tcs) : NULL;
  if (program)
    player_take(player, program, m->name, began);
  else
    player_refuse(
        player, RELOAD_FAILED,
        &(BuildError){m->name, 0, 0, why ? why : "there is no memory for it"},
        1);
  program_drop(program);
  free(why);
  free(m->path);
  m->path = NULL;
}

static void close_module(Origin *origin) {
  Module *m = (Module *)origin;
  free(m->path);
  free(m->name);
  free(m);
}

Origin *module_open(const char *path, const char *name) {
  Module *m = (Module *)calloc(1, sizeof(Module));
  if (!m)
    return NULL;
  m->origin = (Origin){update, close_module, NULL, false};
  m->path = strdup(path);
  m->name = strdup(name);
  if (!m->path || !m->name) {
    close_module(&m->origin);
    return NULL;
  }
  return &m->origin;
}

Origin *origin_of(const char *path, const char *name) {
#ifdef LUB_HAS_COMPILER
  if (path_ends_with(path, ".csproj"))
    return live_open(path);
#endif
  return module_open(path, name);
}

#ifndef LUB_HAS_COMPILER
void live_edit(Origin *origin, const char *path, const char *text) {
  (void)origin;
  (void)path;
  (void)text;
}
#endif
