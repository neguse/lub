// A program for the VM, and one that comes from a module (vm_origin.h).
#include "extension.h"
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
  char *name;
  uint8_t *bytes; // NULL once the player has the program
  size_t size;
} Module;

static void update(Origin *origin, Player *player) {
  Module *m = (Module *)origin;
  if (!m->bytes)
    return;
  Externals externals = {0};
  externals_begin(&externals);
  char *why = NULL;
  uint64_t began = SDL_GetTicksNS();
  TcsProgram *tcs =
      tcs_vm_load(m->bytes, m->size, externals.items, externals.count, &why);
  externals_free(&externals);
  free(m->bytes);
  m->bytes = NULL;
  if (!tcs) {
    BuildError error = {m->name, 0, 0, why ? why : "out of memory"};
    player_refuse(player, RELOAD_FAILED, &error, 1);
    free(why);
    return;
  }
  Program *program = program_of_vm(tcs);
  if (program)
    player_take(player, program, m->name, began);
  program_drop(program);
}

static void close_module(Origin *origin) {
  Module *m = (Module *)origin;
  free(m->name);
  free(m->bytes);
  free(m);
}

Origin *module_open(const char *name, const uint8_t *bytes, size_t size) {
  Module *m = (Module *)calloc(1, sizeof(Module));
  if (!m)
    return NULL;
  m->origin = (Origin){update, close_module, false};
  m->name = strdup(name);
  m->bytes = (uint8_t *)malloc(size + 1);
  m->size = size;
  if (m->bytes)
    memcpy(m->bytes, bytes, size);
  return &m->origin;
}
