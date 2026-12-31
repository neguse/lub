// App.Use / App.Step: open another app in the same process and have it draw its
// picture into a texture. The opened app has its own App (resource table,
// physics, audio, recorded input) and shares the Process (window, backend) with
// the opener. Its program is run by the player through LubAppHooks
// (src/game_host.h). It has a heap of its own, so that a reload, a restart and
// a saved state are about one app as a whole, and no rule is needed to tell
// which object belongs to which side. It is no process of its own, so that its
// picture can be placed on the opener's screen and its state be read within the
// same frame.
#include "api_internal.h"
#include "backend.h"
#include "pages.h"
#include "path_util.h"
#include "pick.h"
#include "ui.h"
#include <stdlib.h>
#include <string.h>

typedef struct Depth {
  BackendImage image;
  int w, h;
} Depth;

typedef struct OpenApp {
  char key[LUB_KEY_MAX];
  char module[1024];
  char entry[256];
  // Same value for the lifetime of the entry (1-based serial number)
  int32_t id;
  App *app;
  void *player; // of LubAppHooks
  // Depth for the main pass and for the eyes of StepInput.Eyes
  Depth depth, eye_depth[2];
  int64_t last_seen_frame;
  // Another app has the key now: this one gets its last frame at the end of
  // the frame of the opener
  bool replaced;
  // The slots that App.Save or App.Load, and StepInput.Keep, had last of this
  // app. The next copy is likely to be mostly the same as these. No more than a
  // guess: the slot can be gone, or be of another app by now
  int32_t last_state, last_input;
} OpenApp;

// What App.Save and StepInput.Keep wrote
typedef struct StateSlot {
  struct StateSlot *next; // at the same place of the table
  int32_t slot;
  // What App.Save has written: the GameState (program is NULL if there is
  // none), what the version numbers of the app stood for and which size it knew
  // then
  void *program;
  bool just_loaded;
  Pages state, versions;
  int told_w, told_h;
  // Input written by StepInput.Keep (empty if none)
  Pages input, events;
} StateSlot;

struct OpenApps {
  OpenApp *e;
  int n, cap;
  int32_t next_id;
  // The slots, found by the low bits of their numbers. An editor that goes back
  // through the last minutes of a game has one for each frame
  StateSlot **states;
  uint32_t nstates, places; // places is a power of 2, or 0
  size_t states_held;       // the memory of all slots, for App.SavedBytes
  // Where a state is in one piece while the player writes or reads it
  GameState room;
};

// Match the depth to the target size
static bool depth_fit(Depth *depth, int w, int h) {
  if (depth->image && depth->w == w && depth->h == h)
    return true;
  if (depth->image)
    g_backend->destroy_image(depth->image);
  ImageDesc id = {
      .fmt = SGL_PF_DEPTH24_STENCIL8,
      .w = w,
      .h = h,
      .filter = SGL_FILTER_NEAREST,
      .render_target = true,
  };
  *depth = (Depth){g_backend->make_image(&id), w, h};
  return depth->image != 0;
}

// Nothing that the game before asked for is left when the new one runs Init,
// which can ask for the same again.
static void open_app_restart(App *owner, OpenApp *o) {
  App *child = o->app;
  child->ended = child->quit_requested = false;
  child->exit_code = 0;
  child->restart_requested = child->restart_by_opener = false;
  owner->host.apps->restart(o->player);
}

// One frame of the opened app, whose main target is set: what is new in its
// program, Frame, and behind the last one the restart that was asked for. An
// app that has ended had its last frame, so it is made anew in front of this
// one, which leaves no frame without a picture. false when Frame did not run to
// its end.
static bool open_app_frame(App *owner, OpenApp *o, float dt, bool closes) {
  App *child = o->app;
  ui_set_enabled(false);
  if (!closes)
    owner->host.apps->update(o->player);
  if (child->ended)
    open_app_restart(owner, o);
  child->quitting = closes || child->quit_requested ||
                    child->restart_requested || child->restart_by_opener;
  app_tell_size(child);
  child->in_init = false;
  child->stopped = false;
  child->declare_epoch++;
  pick_frame_begin(child);
  if (!owner->host.apps->frame(o->player, dt))
    child->stopped = true;
  bool ok = !child->stopped;
  if (pass_state_in_pass(&child->pass))
    pass_state_end(&child->pass);
  // Redraw for Gfx.Pick while the main render target is still available
  pick_frame_end(child);
  child->nevents = 0;
  app_frame_end(child);
  if (child->quitting) {
    // Where the game asked for both, it ends, as in lub_host_frame_end
    child->ended =
        closes || (child->quit_requested && !child->restart_by_opener);
    if (!child->ended)
      open_app_restart(owner, o);
  }
  child->quitting = false;
  ui_set_enabled(true);
  return ok;
}

// The last frame of an app whose target is gone draws into an image of its
// own, which nobody sees.
static void open_app_last_frame(App *owner, OpenApp *o) {
  App *child = o->app;
  if (child->ended || !child->main_w)
    return;
  ImageDesc id = {.fmt = child->main_fmt,
                  .w = child->main_w,
                  .h = child->main_h,
                  .render_target = true};
  child->main_color = g_backend->make_image(&id);
  if (child->main_color && depth_fit(&o->depth, id.w, id.h)) {
    child->main_depth = o->depth.image;
    memset(&child->input, 0, sizeof(child->input));
    open_app_frame(owner, o, (float)owner->proc->frame_dt, true);
  }
  if (child->main_color)
    g_backend->destroy_image(child->main_color);
  child->main_color = child->main_depth = 0;
}

static void open_app_close(App *owner, OpenApp *o) {
  owner->host.apps->close(o->player);
  if (o->depth.image)
    g_backend->destroy_image(o->depth.image);
  for (int i = 0; i < 2; ++i)
    if (o->eye_depth[i].image)
      g_backend->destroy_image(o->eye_depth[i].image);
  app_shutdown(o->app);
  free(o->app);
}

void api_app_close_unused(App *app, bool all) {
  struct OpenApps *s = app->open_apps;
  int64_t keep = app->resource_sweep_after_frames;
  for (int i = 0; s && i < s->n;) {
    OpenApp *o = &s->e[i];
    bool unused = keep > 0 && app->resource_frame - o->last_seen_frame > keep;
    if (!all && !o->replaced && !unused) {
      ++i;
      continue;
    }
    open_app_last_frame(app, o);
    open_app_close(app, o);
    s->e[i] = s->e[--s->n];
  }
}

LubStatus lub_app_use(LubContext *ctx, LubStr key, LubStr module, LubStr entry,
                      LubAppRef *out) {
  App *app = lub_api_app(ctx);
  if (app->opened_by)
    return lub_api_fail(app, "app_use: an opened app cannot open another app");
  if (!app->host.apps)
    return lub_api_fail(app, "app_use: this player cannot open an app");
  OpenApp want = {0};
  if (key.len <= 0 || !lub_str_copy(key, want.key, sizeof(want.key)))
    return lub_api_fail(app, "app_use: key must be 1 to %d bytes",
                        LUB_KEY_MAX - 1);
  char module_path[sizeof(want.module)];
  if (module.len <= 0 ||
      !lub_str_copy(module, module_path, sizeof(module_path)))
    return lub_api_fail(app, "app_use: module must be 1 to %d bytes",
                        (int)sizeof(want.module) - 1);
  // The module is a path of the game; the player opens it where it really is
  // (src/files.h)
  FileError err;
  if (!files_names(&app->view, module_path, &err))
    return lub_api_fail(app, "app_use: %s", err.text);
  if (!files_real_path(&app->view, module_path, want.module,
                       sizeof(want.module)))
    return lub_api_fail(app, "app_use: %s is not a file of this machine",
                        module_path);
  if (!lub_str_copy(entry, want.entry, sizeof(want.entry)))
    return lub_api_fail(app, "app_use: entry is too long");
  if (!app->open_apps)
    app->open_apps = (struct OpenApps *)calloc(1, sizeof(struct OpenApps));
  struct OpenApps *s = app->open_apps;
  if (!s)
    return lub_api_fail(app, "app_use: out of memory");
  OpenApp *o = NULL;
  for (int i = 0; i < s->n; ++i)
    if (!s->e[i].replaced && strcmp(s->e[i].key, want.key) == 0)
      o = &s->e[i];
  if (o && (strcmp(o->module, want.module) != 0 ||
            strcmp(o->entry, want.entry) != 0)) {
    o->replaced = true;
    o = NULL;
  }
  if (!o) {
    if (s->n == s->cap) {
      int cap = s->cap ? s->cap * 2 : 4;
      OpenApp *grown = (OpenApp *)realloc(s->e, sizeof(OpenApp) * (size_t)cap);
      if (!grown)
        return lub_api_fail(app, "app_use: out of memory");
      s->e = grown;
      s->cap = cap;
    }
    want.app = (App *)calloc(1, sizeof(App));
    if (!want.app || !app_init(want.app, app->proc, app)) {
      free(want.app);
      return lub_api_fail(app, "app_use: out of memory");
    }
    // The opened app's relative paths go to its own project, and of the mounts
    // it has the libraries only
    char root[FILES_PATH_MAX];
    files_project_dir(want.module, root, sizeof(root));
    files_view(&want.app->view, root, true);
    want.player = app->host.apps->open(app, want.app, want.module, module_path,
                                       want.entry);
    if (!want.player) {
      app_shutdown(want.app);
      free(want.app);
      return lub_api_fail(app, "app_use: out of memory");
    }
    want.id = ++s->next_id;
    o = &s->e[s->n++];
    *o = want;
  }
  o->last_seen_frame = app->resource_frame;
  out->id = o->id;
  return LUB_OK;
}

static OpenApp *open_app_find(App *app, LubAppRef ref) {
  struct OpenApps *s = app->open_apps;
  for (int i = 0; s && i < s->n; ++i)
    if (s->e[i].id == ref.id && !s->e[i].replaced)
      return &s->e[i];
  return NULL;
}

App *api_app_observed(App *app, LubAppRef ref) {
  if (!ref.id)
    return app;
  OpenApp *o = open_app_find(app, ref);
  return o ? o->app : NULL;
}

static LubStatus closed(App *app, const char *function) {
  return lub_api_fail(
      app, "%s: the app is closed (declare it with App.Use every frame)",
      function);
}

// The ImGui context belongs to the opener, so Ui.* in the opened app does
// nothing
static void open_app_update(App *app, OpenApp *o) {
  ui_set_enabled(false);
  app->host.apps->update(o->player);
  ui_set_enabled(true);
}

// Where the pointer to the slot is, or the NULL where it would be. The table
// has places.
static StateSlot **state_place(struct OpenApps *s, int32_t slot) {
  StateSlot **at = &s->states[(uint32_t)slot & (s->places - 1)];
  while (*at && (*at)->slot != slot)
    at = &(*at)->next;
  return at;
}

static StateSlot *state_find(struct OpenApps *s, int32_t slot) {
  return s && s->places ? *state_place(s, slot) : NULL;
}

static bool states_grow(struct OpenApps *s) {
  StateSlot **old = s->states;
  uint32_t nold = s->places, places = nold ? nold * 2 : 64;
  StateSlot **grown = (StateSlot **)calloc(places, sizeof(*grown));
  if (!grown)
    return false;
  s->states = grown;
  s->places = places;
  for (uint32_t i = 0; i < nold; ++i) {
    for (StateSlot *st = old[i], *next; st; st = next) {
      next = st->next;
      st->next = NULL;
      *state_place(s, st->slot) = st;
    }
  }
  free(old);
  return true;
}

// Find the slot with the number, or create an empty one if there is none
// (NULL if out of memory)
static StateSlot *state_get(struct OpenApps *s, int32_t slot) {
  StateSlot *st = state_find(s, slot);
  if (st)
    return st;
  if (s->nstates == s->places && !states_grow(s))
    return NULL;
  st = (StateSlot *)calloc(1, sizeof(*st));
  if (!st)
    return NULL;
  st->slot = slot;
  *state_place(s, slot) = st;
  s->nstates++;
  s->states_held += sizeof(*st);
  return st;
}

// Frees what App.Save has written to the slot
static void state_clear(App *app, StateSlot *st) {
  size_t *held = &app->open_apps->states_held;
  if (st->program)
    app->host.apps->drop(st->program);
  st->program = NULL;
  pages_free(&st->state, held);
  pages_free(&st->versions, held);
}

static void state_free(App *app, StateSlot *st) {
  size_t *held = &app->open_apps->states_held;
  state_clear(app, st);
  pages_free(&st->input, held);
  pages_free(&st->events, held);
  *held -= sizeof(*st);
  free(st);
}

static bool room_for(GameState *room, size_t size) {
  if (size <= room->space)
    return true;
  uint8_t *bytes = (uint8_t *)realloc(room->bytes, size);
  if (!bytes)
    return false;
  room->bytes = bytes;
  room->space = size;
  return true;
}

// Input shown to the opened app: from the input of the opener or of a slot,
// the kinds that were not selected are set to "nothing pressed"
static void step_input(InputState *to, const InputState *from,
                       const LubStepInput *in) {
  *to = *from;
  if (!in->keyboard) {
    memset(to->keys, 0, sizeof(to->keys));
    memset(to->key_pressed, 0, sizeof(to->key_pressed));
    memset(to->key_released, 0, sizeof(to->key_released));
  }
  if (!in->mouse) {
    to->mouse_buttons = 0;
    to->mouse_pressed_mask = 0;
    to->mouse_released_mask = 0;
    to->mouse_rel_x = to->mouse_rel_y = 0;
    to->mouse_wheel_x = to->mouse_wheel_y = 0;
  }
  if (!in->gamepad) {
    memset(to->pad_connected, 0, sizeof(to->pad_connected));
    memset(to->pad_axes, 0, sizeof(to->pad_axes));
    memset(to->pad_down, 0, sizeof(to->pad_down));
    memset(to->pad_pressed, 0, sizeof(to->pad_pressed));
    memset(to->pad_released, 0, sizeof(to->pad_released));
  }
  if (in->has_mouse_at) {
    to->mouse_x = in->mouse_at.x;
    to->mouse_y = in->mouse_at.y;
  }
}

// The color texture that the opened app draws into. NULL after an error that
// starts with what
static const ResEntry *step_target(App *app, LubTextureRef ref,
                                   const char *what) {
  ResEntry *te = res_table_get_by_handle(&app->res, ref.id);
  if (!te || te->kind != RES_TEXTURE || !te->u.tex.is_target ||
      te->u.tex.fmt == SGL_PF_DEPTH16 ||
      te->u.tex.fmt == SGL_PF_DEPTH24_STENCIL8 ||
      te->u.tex.fmt == SGL_PF_DEPTH32F) {
    lub_api_fail(app,
                 "app_step: %s must be a color texture declared with Target = "
                 "true",
                 what);
    return NULL;
  }
  res_table_touch(te, app->resource_frame);
  return te;
}

LubStatus lub_app_step(LubContext *ctx, LubAppRef ref, LubTextureRef target,
                       float dt, const LubStepInput *input, bool *out) {
  App *app = lub_api_app(ctx);
  OpenApp *o = open_app_find(app, ref);
  if (!o)
    return closed(app, "app_step");
  if (!app->proc->in_frame)
    return lub_api_fail(app, "app_step: must be called inside Frame");
  if (pass_state_in_pass(&app->pass))
    return lub_api_fail(app, "app_step: must be called outside a pass");
  const ResEntry *te = step_target(app, target, "target");
  if (!te)
    return LUB_ERROR;
  if (!depth_fit(&o->depth, te->u.tex.w, te->u.tex.h_))
    return lub_api_fail(app, "app_step: cannot create the depth target");
  o->last_seen_frame = app->resource_frame;

  App *child = o->app;
  struct OpenApps *s = app->open_apps;
  const InputState *shown = &app->input;
  const LubInputEvent *events = input->events;
  int32_t nevents = input->events_count;
  InputState replayed;
  if (input->has_replay) {
    const StateSlot *st = state_find(s, input->replay);
    if (!st || st->input.size == 0)
      return lub_api_fail(app, "app_step: slot %d has no input to replay",
                          (int)input->replay);
    if (!room_for(&s->room, st->events.size))
      return lub_api_fail(app, "app_step: out of memory");
    pages_read(&st->input, &replayed);
    shown = &replayed;
    pages_read(&st->events, s->room.bytes);
    events = (const LubInputEvent *)(const void *)s->room.bytes;
    nevents = (int32_t)(st->events.size / sizeof(*events));
  }
  bool gives_eyes = input->xr && input->eyes_count > 0;
  if (gives_eyes && input->eyes_count != 2)
    return lub_api_fail(app, "app_step: Eyes must have 2 items (left, right)");
  for (int i = 0; gives_eyes && i < 2; ++i) {
    const ResEntry *eye = step_target(app, input->eyes[i].target,
                                      i ? "Eyes[1].Target" : "Eyes[0].Target");
    if (!eye)
      return LUB_ERROR;
    if (!depth_fit(&o->eye_depth[i], eye->u.tex.w, eye->u.tex.h_))
      return lub_api_fail(app, "app_step: cannot create the depth target");
    child->xr_color[i] = eye->u.tex.h;
    child->xr_depth[i] = o->eye_depth[i].image;
    child->xr_fmt[i] = eye->u.tex.fmt;
    child->xr_w[i] = eye->u.tex.w;
    child->xr_h[i] = eye->u.tex.h_;
    child->xr_vp[i] = input->eyes[i].view_projection;
  }
  step_input(&child->input, shown, input);
  child->nevents = 0;
  for (int32_t i = 0; i < nevents; ++i)
    // The size of another window. app_tell_size tells the app of its own
    if (events[i].which != LUB_INPUT_EVENT_WINDOW_RESIZE_EVENT)
      app_add_event(child, &events[i]);
  if (input->has_keep) {
    StateSlot *st = state_get(s, input->keep);
    const StateSlot *last = state_find(s, o->last_input);
    if (!st ||
        !pages_set(&st->input, &child->input, sizeof(child->input),
                   last ? &last->input : NULL, &s->states_held) ||
        !pages_set(&st->events, child->events,
                   (size_t)child->nevents * sizeof(*child->events),
                   last ? &last->events : NULL, &s->states_held))
      return lub_api_fail(app, "app_step: out of memory");
    o->last_input = input->keep;
  }

  child->xr_hidden = !input->xr;
  child->xr_given = gives_eyes;
  child->main_color = te->u.tex.h;
  child->main_depth = o->depth.image;
  child->main_fmt = te->u.tex.fmt;
  child->main_w = te->u.tex.w;
  child->main_h = te->u.tex.h_;
  *out = false;
  if (!child->ended || child->restart_by_opener) {
    child->replaying = input->has_replay;
    *out = open_app_frame(app, o, dt, false);
    child->replaying = false;
  }
  child->main_color = 0;
  child->main_depth = 0;
  child->xr_given = false;
  return LUB_OK;
}

LubStatus lub_app_edit(LubContext *ctx, LubAppRef ref, LubStr path,
                       const LubStr *text) {
  App *app = lub_api_app(ctx);
  OpenApp *o = open_app_find(app, ref);
  if (!o)
    return closed(app, "app_edit");
  char *copied = NULL;
  char name[FILES_PATH_MAX];
  if (path.len <= 0 || !lub_str_copy(path, name, sizeof(name)))
    return lub_api_fail(app, "app_edit: path must be 1 to %d bytes",
                        FILES_PATH_MAX - 1);
  if (path_is_absolute(name) || !path_ends_with(name, ".cs"))
    return lub_api_fail(app,
                        "app_edit: path must be that of a .cs file from the "
                        "directory of the .csproj, not %s",
                        name);
  if (text && !(copied = SDL_strndup(text->ptr, (size_t)text->len)))
    return lub_api_fail(app, "app_edit: out of memory");
  app->host.apps->edit(o->player, name, copied);
  SDL_free(copied);
  return LUB_OK;
}

LubStatus lub_app_status(LubContext *ctx, LubAppRef ref, LubAppStatus *out) {
  App *app = lub_api_app(ctx);
  memset(out, 0, sizeof(*out));
  OpenApp *o = open_app_find(app, ref);
  if (!o)
    return closed(app, "app_status");
  app->host.apps->status(o->player, app, out);
  out->running = out->running && !o->app->ended;
  out->has_exit_code = o->app->ended;
  out->exit_code = o->app->exit_code;
  return LUB_OK;
}

LubStatus lub_app_save(LubContext *ctx, LubAppRef ref, int32_t slot,
                       LubStr *out) {
  App *app = lub_api_app(ctx);
  OpenApp *o = open_app_find(app, ref);
  if (!o)
    return closed(app, "app_save");
  struct OpenApps *s = app->open_apps;
  GameState *room = &s->room;
  char error[1024];
  open_app_update(app, o);
  if (!app->host.apps->save(o->player, room, error, sizeof(error))) {
    *out = lub_api_frame_str(app, error);
    return LUB_OK;
  }
  // The slot keeps what it has until the new state is whole
  Pages state = {0}, versions = {0};
  const Versions *now = &o->app->versions;
  const StateSlot *last = state_find(s, o->last_state);
  StateSlot *st = NULL;
  if (pages_set(&state, room->bytes, room->size, last ? &last->state : NULL,
                &s->states_held) &&
      pages_set(&versions, now->all, now->space * sizeof(*now->all),
                last ? &last->versions : NULL, &s->states_held))
    st = state_get(s, slot);
  if (!st) {
    pages_free(&state, &s->states_held);
    pages_free(&versions, &s->states_held);
    app->host.apps->drop(room->program);
    *out = lub_api_frame_str(app, "out of memory");
    return LUB_OK;
  }
  state_clear(app, st);
  st->program = room->program;
  st->just_loaded = room->just_loaded;
  st->state = state;
  st->versions = versions;
  st->told_w = o->app->told_w;
  st->told_h = o->app->told_h;
  o->last_state = slot;
  return LUB_NONE;
}

LubStatus lub_app_load(LubContext *ctx, LubAppRef ref, int32_t slot,
                       LubStr *out) {
  App *app = lub_api_app(ctx);
  OpenApp *o = open_app_find(app, ref);
  if (!o)
    return closed(app, "app_load");
  struct OpenApps *s = app->open_apps;
  GameState *room = &s->room;
  const StateSlot *st = state_find(s, slot);
  char error[1024];
  if (!st || !st->program) {
    SDL_snprintf(error, sizeof(error), "slot %d is empty", (int)slot);
  } else if (!room_for(room, SDL_max(st->state.size, st->versions.size))) {
    SDL_strlcpy(error, "out of memory", sizeof(error));
  } else {
    open_app_update(app, o);
    pages_read(&st->state, room->bytes);
    room->size = st->state.size;
    room->program = st->program;
    room->just_loaded = st->just_loaded;
    if (app->host.apps->load(o->player, room, error, sizeof(error))) {
      pages_read(&st->versions, room->bytes);
      versions_set_back(&o->app->versions,
                        &(Versions){.all = (Meaning *)(void *)room->bytes,
                                    .space = (uint32_t)(st->versions.size /
                                                        sizeof(Meaning))});
      o->app->told_w = st->told_w;
      o->app->told_h = st->told_h;
      o->last_state = slot;
      return LUB_NONE;
    }
  }
  *out = lub_api_frame_str(app, error);
  return LUB_OK;
}

LubStatus lub_app_drop(LubContext *ctx, int32_t slot) {
  App *app = lub_api_app(ctx);
  struct OpenApps *s = app->open_apps;
  StateSlot *st = state_find(s, slot);
  if (st) {
    *state_place(s, slot) = st->next;
    s->nstates--;
    state_free(app, st);
  }
  return LUB_OK;
}

LubStatus lub_app_saved_bytes(LubContext *ctx, int32_t *out) {
  const struct OpenApps *s = lub_api_app(ctx)->open_apps;
  *out = s ? (int32_t)SDL_min(s->states_held, INT32_MAX) : 0;
  return LUB_OK;
}

void api_app_shutdown(App *app) {
  struct OpenApps *s = app->open_apps;
  if (!s)
    return;
  for (int i = 0; i < s->n; ++i)
    open_app_close(app, &s->e[i]);
  for (uint32_t i = 0; i < s->places; ++i) {
    for (StateSlot *st = s->states[i], *next; st; st = next) {
      next = st->next;
      state_free(app, st);
    }
  }
  free(s->states);
  free(s->room.bytes);
  free(s->e);
  free(s);
  app->open_apps = NULL;
}
