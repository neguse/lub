// A program that is linked in, as an origin (linked.h).
#include "linked.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

typedef struct Linked {
  Origin origin;
  const TcsProgram *program;
  char *name;
  bool is_given; // the program is there once, and nothing ever comes after it
} Linked;

static void update(Origin *origin, Player *player) {
  Linked *l = (Linked *)origin;
  if (l->is_given)
    return;
  l->is_given = true;
  player_take_only(player, l->program ? program_new(l->program, NULL) : NULL,
                   l->name, SDL_GetTicksNS(),
                   l->program ? NULL
                              : strdup("no program of this name is linked into "
                                       "this game (LUB_GAME_APPS)"));
}

static void close_linked(Origin *origin) {
  Linked *l = (Linked *)origin;
  free(l->name);
  free(l);
}

Origin *linked_open(const TcsProgram *program, const char *name) {
  Linked *l = (Linked *)calloc(1, sizeof(Linked));
  if (!l)
    return NULL;
  l->origin = (Origin){.update = update, .free = close_linked};
  l->program = program;
  l->name = strdup(name);
  if (!l->name) {
    close_linked(&l->origin);
    return NULL;
  }
  return &l->origin;
}

Origin *origin_of(const char *path, const char *name) {
  (void)path; // nothing is read
  const LinkedApp *app = linked_apps;
  while (app->module && strcmp(app->module, name) != 0)
    app++;
  return linked_open(app->program, name);
}
