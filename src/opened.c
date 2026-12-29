// The apps that a game opens with App.Use (opened.h). They are played as the
// game itself is, one by one inside of its frame.
#include "opened.h"
#include "api_internal.h"
#include "pages.h"
#include "player.h"
#include "tcs-runtime/tcs_state.h"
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
  game_host_set(child, &(GameHost){.debug = owner->host.debug,
                                   .call_sites = player_call_sites,
                                   .user = player,
                                   .restarts = true,
                                   .is_live = origin->is_live});
  return o;
}

static void close_app(void *opened) {
  player_free(((Opened *)opened)->player);
  free(opened);
}

static void edit(void *opened, const char *path, const char *text) {
  Origin *origin = ((Opened *)opened)->origin;
  if (origin->edit)
    origin->edit(origin, path, text);
}

static void update(void *opened) { player_update(((Opened *)opened)->player); }

static bool frame(void *opened, float dt) {
  return player_frame(((Opened *)opened)->player, dt);
}

static void restart(void *opened) {
  player_restart(((Opened *)opened)->player);
}

static LubStr text_for(App *owner, const char *text) {
  size_t size = strlen(text);
  return (LubStr){(const char *)lub_api_frame_copy(owner, text, size),
                  (int32_t)size};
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
    errors[i] = (LubBuildError){text_for(owner, e->path), e->line, e->column,
                                text_for(owner, e->text)};
  }
  out->build_errors = errors;
  out->build_errors_count = now.error_count;
  LubReloadNote *notes = (LubReloadNote *)lub_api_frame_memory(
      owner, (size_t)(now.note_count + 1) * sizeof(LubReloadNote));
  for (int32_t i = 0; i < now.note_count; i++) {
    const TcsNote *n = &now.notes[i];
    notes[i] =
        (LubReloadNote){text_for(owner, n->path), n->more,
                        text_for(owner, n->declared), text_for(owner, n->text)};
  }
  out->reload_notes = notes;
  out->reload_notes_count = now.note_count;
}

// Else no page of a long list would be shared once what is in front of the list
// has grown.
_Static_assert(TCS_STATE_PART % PAGE_BYTES == 0,
               "a long list begins where a page does");

// The bytes of a state mean something only together with the program that it
// was saved under.
static void drop(void *program) { program_drop((Program *)program); }

static bool save(void *opened, GameState *out, char *error, size_t error_size) {
  const Opened *o = (const Opened *)opened;
  TcsHeap *heap = player_heap(o->player);
  if (!heap) {
    SDL_strlcpy(error, "the app does not run", error_size);
    return false;
  }
  TcsBytes state = {out->bytes, out->size, out->space};
  bool is_saved = tcs_save(heap, &state);
  // In any case, for the room can have moved
  out->bytes = state.bytes;
  out->size = state.size;
  out->space = state.space;
  if (!is_saved) {
    SDL_strlcpy(error, tcs_why(heap), error_size);
    return false;
  }
  out->program = program_keep(player_program(o->player));
  out->just_loaded = o->app->just_loaded;
  return true;
}

// The VM can move a state over to other code. A program that is linked in takes
// only what it can have saved itself.
static bool load_state(TcsHeap *heap, const Program *now, const Program *was,
                       const GameState *state) {
  return now->ops
             ? now->ops->load_state(heap, was->tcs, state->bytes, state->size)
             : tcs_load(heap, state->bytes, state->size);
}

static bool load(void *opened, const GameState *state, char *error,
                 size_t error_size) {
  const Opened *o = (const Opened *)opened;
  const Player *player = o->player;
  TcsHeap *heap = player_heap(player);
  const Program *now = player_program(player);
  const Program *was = (const Program *)state->program;
  if (heap && load_state(heap, now, was, state)) {
    // What other code made is made again
    o->app->just_loaded = state->just_loaded || was->tcs != now->tcs;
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
