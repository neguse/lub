// App.Use / App.Step: open another app in the same process and have it draw its
// picture into a texture. The opened app has its own App (resource table,
// physics, audio, recorded input) and shares the Process (window, backend) with
// the opener. The app's internals (tcs VM and entry calls) are created by the
// player through LubAppHooks. On a host without the hook, this is an error. The
// opened app is not put in the same VM as the opener so that recreation,
// reload, and state saving all work on one unit, the app's VM, and no rule is
// needed to tell which object belongs to which side. It is not a separate
// process so that the opened app's picture can be placed on the opener's screen
// and its state read with function calls within the same frame (a tcs VM fault
// stops inside the VM, and Step returns false).
#include "api_internal.h"
#include "backend.h"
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
  // Player state. Created on the first Step (NULL = not opened yet)
  void *player;
  // Depth for the main pass and for the eyes of StepInput.Eyes
  Depth depth, eye_depth[2];
  int64_t last_seen_frame;
  // Another app has the key now: this one gets its last frame at the end of
  // the frame of the opener
  bool replaced;
} OpenApp;

// What App.Save and StepInput.Keep wrote
typedef struct StateSlot {
  int32_t slot;
  // State written by App.Save (NULL if none)
  uint8_t *bytes;
  size_t size;
  // Input written by StepInput.Keep (NULL if none)
  InputState *input;
  LubInputEvent *events;
  int32_t nevents;
} StateSlot;

struct OpenApps {
  OpenApp *e;
  int n, cap;
  int32_t next_id;
  StateSlot *states;
  int nstates, capstates;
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

// One frame of the opened app, whose main target is set: Frame, and behind the
// last one what App.Restart asked for. false when Frame did not run to its end.
static bool open_app_frame(App *owner, OpenApp *o, float dt, bool closes) {
  App *child = o->app;
  bool ends = closes || child->quit_requested;
  child->quitting = ends || child->restart_requested;
  child->in_init = false;
  child->stopped = false;
  child->declare_epoch++;
  ui_set_enabled(false);
  pick_frame_begin(child);
  if (!owner->host.apps->step(o->player, dt))
    child->stopped = true;
  bool ok = !child->stopped;
  if (pass_state_in_pass(&child->pass))
    pass_state_end(&child->pass);
  // Redraw for Gfx.Pick while the main render target is still available
  pick_frame_end(child);
  child->nevents = 0;
  app_frame_end(child);
  child->ended = ends;
  if (child->quitting && !ends) {
    child->restart_requested = false;
    child->in_init = true;
    owner->host.apps->restart(o->player);
  }
  child->quitting = false;
  ui_set_enabled(true);
  return ok;
}

// The last frame of an app whose target is gone draws into an image of its
// own, which nobody sees.
static void open_app_last_frame(App *owner, OpenApp *o) {
  App *child = o->app;
  if (!o->player || child->ended || !child->main_w)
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
  if (o->player)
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
    if (!want.app || !app_init(want.app, app->proc)) {
      free(want.app);
      return lub_api_fail(app, "app_use: out of memory");
    }
    want.app->opened_by = app;
    want.app->in_init = true;
    want.app->readback_fixed_latency = app->proc->readback_fixed_latency;
    // The opened app's relative paths go to its own project, and of the mounts
    // it has cs-lib only
    char root[FILES_PATH_MAX];
    files_project_dir(want.module, root, sizeof(root));
    files_view(&want.app->view, root, true);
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

// Load the module and call Init (if not done yet).
// The ImGui context belongs to the opener, so Ui.* in the opened app does
// nothing
static bool open_app_player(App *app, OpenApp *o) {
  if (o->player)
    return true;
  ui_set_enabled(false);
  o->player = app->host.apps->open(app, o->app, o->module, o->entry);
  ui_set_enabled(true);
  return o->player != NULL;
}

static StateSlot *state_find(struct OpenApps *s, int32_t slot) {
  for (int i = 0; s && i < s->nstates; ++i)
    if (s->states[i].slot == slot)
      return &s->states[i];
  return NULL;
}

// Find the slot with the number, or create an empty one if there is none
// (NULL if out of memory)
static StateSlot *state_get(struct OpenApps *s, int32_t slot) {
  StateSlot *st = state_find(s, slot);
  if (st)
    return st;
  if (s->nstates == s->capstates) {
    int cap = s->capstates ? s->capstates * 2 : 8;
    StateSlot *grown =
        (StateSlot *)realloc(s->states, sizeof(StateSlot) * (size_t)cap);
    if (!grown)
      return NULL;
    s->states = grown;
    s->capstates = cap;
  }
  st = &s->states[s->nstates++];
  *st = (StateSlot){.slot = slot};
  return st;
}

static void state_free(StateSlot *st) {
  free(st->bytes);
  free(st->input);
  free(st->events);
}

static bool events_copy(LubInputEvent **to, const LubInputEvent *from,
                        int32_t n) {
  if (n == 0)
    return true;
  LubInputEvent *events =
      (LubInputEvent *)realloc(*to, (size_t)n * sizeof(*events));
  if (!events)
    return false;
  memcpy(events, from, (size_t)n * sizeof(*events));
  *to = events;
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
  const InputState *shown = &app->input;
  const LubInputEvent *events = input->events;
  int32_t nevents = input->events_count;
  if (input->has_replay) {
    const StateSlot *st = state_find(app->open_apps, input->replay);
    if (!st || !st->input)
      return lub_api_fail(app, "app_step: slot %d has no input to replay",
                          (int)input->replay);
    shown = st->input;
    events = st->events;
    nevents = st->nevents;
  }
  child->xr_hidden = !input->xr;
  child->xr_given = input->xr && input->eyes_count > 0;
  if (child->xr_given && input->eyes_count != 2)
    return lub_api_fail(app, "app_step: Eyes must have 2 items (left, right)");
  for (int i = 0; child->xr_given && i < 2; ++i) {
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
  if (!events_copy(&child->events, events, nevents))
    return lub_api_fail(app, "app_step: out of memory");
  child->nevents = nevents;
  if (input->has_keep) {
    StateSlot *st = state_get(app->open_apps, input->keep);
    if (st && !st->input)
      st->input = (InputState *)malloc(sizeof(InputState));
    if (!st || !st->input || !events_copy(&st->events, events, nevents))
      return lub_api_fail(app, "app_step: out of memory");
    *st->input = child->input;
    st->nevents = nevents;
  }

  child->main_color = te->u.tex.h;
  child->main_depth = o->depth.image;
  child->main_fmt = te->u.tex.fmt;
  child->main_w = te->u.tex.w;
  child->main_h = te->u.tex.h_;
  *out = false;
  if (open_app_player(app, o) && !child->ended) {
    child->replaying = input->has_replay;
    *out = open_app_frame(app, o, dt, false);
    child->replaying = false;
  }
  child->main_color = 0;
  child->main_depth = 0;
  child->xr_given = false;
  return LUB_OK;
}

// The parent directory of a folded path ("a/b" -> "a", "a" -> "")
static void dir_of(const char *path, char *out, size_t cap) {
  SDL_strlcpy(out, path, cap);
  char *slash = SDL_strrchr(out, '/');
  if (slash)
    *slash = '\0';
  else
    out[0] = '\0';
}

// The paths of this machine, or cs-lib/... of the pack, as paths of the game:
// one under the directory of the .csproj from where the game named the .csproj
// (real_dir is where that is), the rest from the closest directory of the view.
// false (after a line that says which) for one that the game cannot name.
static bool paths_in_view(App *app, const LubStr **paths, int32_t count,
                          const char *real_dir, const char *given_dir) {
  LubStr *out =
      (LubStr *)lub_api_frame_memory(app, (size_t)count * sizeof(*out));
  size_t dir_len = SDL_strlen(real_dir);
  for (int32_t i = 0; i < count; i++) {
    char real[FILES_PATH_MAX], norm[FILES_PATH_MAX], game[FILES_PATH_MAX];
    SDL_snprintf(real, sizeof(real), "%.*s", (int)(*paths)[i].len,
                 (*paths)[i].ptr);
    files_normalize(real, norm, sizeof(norm));
    if (SDL_strncmp(norm, real_dir, dir_len) == 0 &&
        (norm[dir_len] == '/' || !norm[dir_len])) {
      const char *rest = norm + dir_len + (norm[dir_len] ? 1 : 0);
      SDL_snprintf(game, sizeof(game), "%s%s%s", given_dir,
                   given_dir[0] && rest[0] ? "/" : "", rest);
      // The directory of a .csproj at the top of the root is the root
      if (!game[0])
        SDL_strlcpy(game, ".", sizeof(game));
    } else if (!files_view_path(&app->view, real, game, sizeof(game))) {
      SDL_Log("app_inputs: %s is outside what the game can name (its "
              "project and its mounts)",
              real);
      return false;
    }
    out[i] = lub_api_frame_str(app, game);
  }
  *paths = out;
  return true;
}

LubStatus lub_app_inputs(LubContext *ctx, LubStr csproj,
                         LubProjectInputs *out) {
  App *app = lub_api_app(ctx);
  // The .csproj is a path of the game, and so are the inputs it gives: lub
  // collects them where they really are (src/files.h), and the game gets them
  // by the names it can use
  char path[1024], real[FILES_PATH_MAX];
  memset(out, 0, sizeof(*out));
  if (!app->host.apps || !app->host.apps->inputs ||
      !lub_str_copy(csproj, path, sizeof(path)) ||
      !files_real_path(&app->view, path, real, sizeof(real)) ||
      !app->host.apps->inputs(app, real, out))
    return LUB_NONE;
  char real_dir[FILES_PATH_MAX], norm[FILES_PATH_MAX], given_dir[1024];
  dir_of(real, real_dir, sizeof(real_dir));
  files_normalize(path, norm, sizeof(norm));
  dir_of(norm, given_dir, sizeof(given_dir));
  return paths_in_view(app, &out->dirs, out->dirs_count, real_dir, given_dir) &&
                 paths_in_view(app, &out->sources, out->sources_count, real_dir,
                               given_dir) &&
                 paths_in_view(app, &out->refs, out->refs_count, real_dir,
                               given_dir)
             ? LUB_OK
             : LUB_NONE;
}

LubStatus lub_app_status(LubContext *ctx, LubAppRef ref, LubAppStatus *out) {
  App *app = lub_api_app(ctx);
  memset(out, 0, sizeof(*out));
  OpenApp *o = open_app_find(app, ref);
  if (!o)
    return closed(app, "app_status");
  if (o->player)
    app->host.apps->status(o->player, app, out);
  return LUB_OK;
}

LubStatus lub_app_save(LubContext *ctx, LubAppRef ref, int32_t slot,
                       LubStr *out) {
  App *app = lub_api_app(ctx);
  OpenApp *o = open_app_find(app, ref);
  if (!o)
    return closed(app, "app_save");
  uint8_t *bytes = NULL;
  size_t size = 0;
  char error[1024] = "out of memory";
  if (open_app_player(app, o) &&
      app->host.apps->save(o->player, &bytes, &size, error, sizeof(error))) {
    StateSlot *st = state_get(app->open_apps, slot);
    if (st) {
      free(st->bytes);
      st->bytes = bytes;
      st->size = size;
      return LUB_NONE;
    }
    free(bytes);
    SDL_strlcpy(error, "out of memory", sizeof(error));
  }
  *out = lub_api_frame_str(app, error);
  return LUB_OK;
}

LubStatus lub_app_load(LubContext *ctx, LubAppRef ref, int32_t slot,
                       LubStr *out) {
  App *app = lub_api_app(ctx);
  OpenApp *o = open_app_find(app, ref);
  if (!o)
    return closed(app, "app_load");
  const StateSlot *st = state_find(app->open_apps, slot);
  char error[1024] = "out of memory";
  if (!st || !st->bytes)
    SDL_snprintf(error, sizeof(error), "slot %d is empty", (int)slot);
  else if (open_app_player(app, o) &&
           app->host.apps->load(o->player, st->bytes, st->size, error,
                                sizeof(error)))
    return LUB_NONE;
  *out = lub_api_frame_str(app, error);
  return LUB_OK;
}

LubStatus lub_app_drop(LubContext *ctx, int32_t slot) {
  struct OpenApps *s = lub_api_app(ctx)->open_apps;
  StateSlot *st = state_find(s, slot);
  if (st) {
    state_free(st);
    *st = s->states[--s->nstates];
  }
  return LUB_OK;
}

void api_app_shutdown(App *app) {
  struct OpenApps *s = app->open_apps;
  if (!s)
    return;
  for (int i = 0; i < s->n; ++i)
    open_app_close(app, &s->e[i]);
  for (int i = 0; i < s->nstates; ++i)
    state_free(&s->states[i]);
  free(s->states);
  free(s->e);
  free(s);
  app->open_apps = NULL;
}
