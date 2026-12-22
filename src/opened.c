// The apps that a game opens with App.Use (opened.h). They are played as the
// game itself is, one by one inside of its frame.
#include "opened.h"
#include "api_internal.h"
#include "debug.h"
#include "player.h"
#include "vm_origin.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

typedef struct Opened {
  App *app;
  Player *player;
  Origin *origin; // the player's
} Opened;

static void *open_app(App *owner, App *child, const char *path,
                      const char *module, const char *entry) {
  (void)owner;
  Opened *o = (Opened *)calloc(1, sizeof(Opened));
  Origin *origin = o ? origin_of(path, module) : NULL;
  Player *player = origin ? player_new(child, origin, entry, module) : NULL;
  if (!player) {
    if (origin)
      origin->free(origin);
    free(o);
    return NULL;
  }
  *o = (Opened){child, player, origin};
  game_host_set(child, &(GameHost){.debug = &debug_hooks,
                                   .call_sites = player_call_sites,
                                   .user = player,
                                   .restarts = true});
  return o;
}

static void close_app(void *opened) {
  player_free(((Opened *)opened)->player);
  free(opened);
}

static void edit(void *opened, const char *path, const char *text) {
  live_edit(((Opened *)opened)->origin, path, text);
}

static void update(void *opened) { player_update(((Opened *)opened)->player); }

static bool frame(void *opened, float dt) {
  return player_frame(((Opened *)opened)->player, dt);
}

static void restart(void *opened) {
  player_restart(((Opened *)opened)->player);
}

static LubStr text_for(App *owner, const char *text, size_t size) {
  return (LubStr){(const char *)lub_api_frame_copy(owner, text, size),
                  (int32_t)size};
}

// The lines of a text.
static const LubStr *lines_for(App *owner, const char *text, int32_t *count) {
  int32_t most = 1;
  for (const char *c = text; *c; c++)
    most += *c == '\n';
  LubStr *lines =
      (LubStr *)lub_api_frame_memory(owner, (size_t)most * sizeof(LubStr));
  *count = 0;
  while (*text) {
    size_t size = strcspn(text, "\n");
    lines[(*count)++] = text_for(owner, text, size);
    text += size + (text[size] == '\n');
  }
  return lines;
}

static void status(void *opened, App *owner, LubAppStatus *out) {
  PlayerStatus now = player_status(((Opened *)opened)->player);
  out->running = now.is_running;
  out->reloads = now.reloads;
  out->restarts = now.restarts;
  LubBuildError *errors = (LubBuildError *)lub_api_frame_memory(
      owner, (size_t)(now.error_count + 1) * sizeof(LubBuildError));
  for (int32_t i = 0; i < now.error_count; i++) {
    const BuildError *e = &now.errors[i];
    errors[i] =
        (LubBuildError){text_for(owner, e->path, strlen(e->path)), e->line,
                        e->column, text_for(owner, e->text, strlen(e->text))};
  }
  out->build_errors = errors;
  out->build_errors_count = now.error_count;
  out->reload_notes = lines_for(owner, now.notes, &out->reload_notes_count);
}

// A state and the program that it was saved under, which says what the bytes
// mean.
typedef struct Saved {
  Program *program;
  TcsBytes state;
  bool just_loaded; // App.JustLoaded of the frame that comes after it
} Saved;

static void drop(void *saved) {
  Saved *s = (Saved *)saved;
  program_drop(s->program);
  free(s->state.bytes);
  free(s);
}

static void *save(void *opened, char *error, size_t error_size) {
  const Opened *o = (const Opened *)opened;
  const Player *player = o->player;
  TcsHeap *heap = player_heap(player);
  if (!heap) {
    SDL_strlcpy(error, "the app does not run", error_size);
    return NULL;
  }
  Saved *s = (Saved *)calloc(1, sizeof(Saved));
  if (!s)
    return NULL;
  s->program = program_keep(player_program(player));
  s->just_loaded = o->app->just_loaded;
  if (tcs_save(heap, &s->state))
    return s;
  SDL_strlcpy(error, tcs_why(heap), error_size);
  drop(s);
  return NULL;
}

static bool load(void *opened, const void *saved, char *error,
                 size_t error_size) {
  const Opened *o = (const Opened *)opened;
  const Player *player = o->player;
  const Saved *s = (const Saved *)saved;
  TcsHeap *heap = player_heap(player);
  const Program *now = player_program(player);
  if (heap && now->ops->load_state(heap, s->program->tcs, s->state.bytes,
                                   s->state.size)) {
    // What other code made is made again
    o->app->just_loaded = s->just_loaded || s->program != now;
    return true;
  }
  SDL_strlcpy(error, heap ? tcs_why(heap) : "the app does not run", error_size);
  return false;
}

const LubAppHooks opened_apps = {.open = open_app,
                                 .close = close_app,
                                 .edit = edit,
                                 .update = update,
                                 .frame = frame,
                                 .restart = restart,
                                 .status = status,
                                 .save = save,
                                 .load = load,
                                 .drop = drop};
