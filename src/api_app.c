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

typedef struct OpenApp {
  char key[LUB_KEY_MAX];
  char module[1024];
  char entry[256];
  // Same value for the lifetime of the entry (1-based serial number)
  int32_t handle;
  App *app;
  // Player state. Created on the first Step (NULL = not opened yet)
  void *player;
  // Depth for the main pass. Recreated to match the target size
  BackendImage depth;
  int depth_w, depth_h;
  // Depth for the eyes of StepInput.XrTargets
  BackendImage xr_depth[2];
  int xr_depth_w[2], xr_depth_h[2];
  int64_t last_seen_frame;
} OpenApp;

// Kept copy of the state written by App.Save
typedef struct StateSlot {
  int32_t slot;
  // State written by App.Save (NULL if none)
  uint8_t *bytes;
  size_t size;
  // Input written by StepInput.Keep (NULL if none)
  InputState *input;
} StateSlot;

struct OpenApps {
  OpenApp *e;
  int n, cap;
  int32_t next_handle;
  StateSlot *states;
  int nstates, capstates;
  // Reason returned by Save / Load (valid until the next call)
  char state_error[1024];
};

static void open_app_close(App *owner, OpenApp *o) {
  if (o->player)
    owner->app_hooks->close(o->player);
  if (o->depth)
    g_backend->destroy_image(o->depth);
  for (int i = 0; i < 2; ++i)
    if (o->xr_depth[i])
      g_backend->destroy_image(o->xr_depth[i]);
  app_shutdown(o->app);
  free(o->app);
}

void lub_app_args(LubContext *ctx, const LubStr **out, int32_t *out_count) {
  App *app = lub_api_app(ctx);
  *out = app->args;
  *out_count = app->nargs;
}

LubStatus lub_app_use(LubContext *ctx, LubStr key, LubStr module, LubStr entry,
                      LubHandle *out) {
  App *app = lub_api_app(ctx);
  *out = 0;
  if (app->opened_by)
    return lub_api_fail(app, "app_use: an opened app cannot open another app");
  if (!app->app_hooks)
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
    if (strcmp(s->e[i].key, want.key) == 0)
      o = &s->e[i];
  if (o && (strcmp(o->module, want.module) != 0 ||
            strcmp(o->entry, want.entry) != 0)) {
    // A different app with the same key: close it and reopen it in the same
    // slot
    open_app_close(app, o);
    *o = s->e[s->n - 1];
    s->n--;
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
    // The opened app's relative paths go to its own project, and of the mounts
    // it has cs-lib only
    char root[FILES_PATH_MAX];
    files_project_dir(want.module, root, sizeof(root));
    files_view(&want.app->view, root, true);
    want.handle = ++s->next_handle;
    o = &s->e[s->n++];
    *o = want;
  }
  o->last_seen_frame = app->resource_frame;
  *out = o->handle;
  return LUB_OK;
}

// Match the depth to the target size
static bool depth_fit(BackendImage *depth, int *depth_w, int *depth_h, int w,
                      int h) {
  if (*depth && *depth_w == w && *depth_h == h)
    return true;
  if (*depth)
    g_backend->destroy_image(*depth);
  ImageDesc id = {
      .fmt = SGL_PF_DEPTH24_STENCIL8,
      .w = w,
      .h = h,
      .filter = SGL_FILTER_NEAREST,
      .render_target = true,
  };
  *depth = g_backend->make_image(&id);
  *depth_w = w;
  *depth_h = h;
  return *depth != 0;
}

// Validate the render targets in StepInput.XrTargets and make them the XR eyes
// of the opened app
static LubStatus open_app_xr(App *app, OpenApp *o, const LubStepInput *in) {
  App *child = o->app;
  if (in->xr_targets_count != 2 || in->xr_view_projections_count != 2)
    return lub_api_fail(app, "app_step: XrTargets and XrViewProjections "
                             "must have 2 items (left, right)");
  for (int i = 0; i < 2; ++i) {
    ResEntry *te = res_table_get_by_handle(&app->res, in->xr_targets[i]);
    if (!te || te->kind != RES_TEXTURE || !te->u.tex.is_target ||
        te->u.tex.fmt == SGL_PF_DEPTH16 ||
        te->u.tex.fmt == SGL_PF_DEPTH24_STENCIL8 ||
        te->u.tex.fmt == SGL_PF_DEPTH32F)
      return lub_api_fail(app,
                          "app_step: XrTargets[%d] must be a color "
                          "texture declared with {target=true}",
                          i + 1);
    if (!depth_fit(&o->xr_depth[i], &o->xr_depth_w[i], &o->xr_depth_h[i],
                   te->u.tex.w, te->u.tex.h_))
      return lub_api_fail(app, "app_step: cannot create the depth target");
    res_table_touch(te, app->resource_frame);
    child->xr_color[i] = te->u.tex.h;
    child->xr_depth[i] = o->xr_depth[i];
    child->xr_fmt[i] = te->u.tex.fmt;
    child->xr_w[i] = te->u.tex.w;
    child->xr_h[i] = te->u.tex.h_;
    memcpy(child->xr_vp[i], in->xr_view_projections[i], sizeof(float) * 16);
  }
  child->xr_given = true;
  return LUB_OK;
}

// Match the depth of the main pass to the target size
static bool open_app_depth(OpenApp *o, int w, int h) {
  if (o->depth && o->depth_w == w && o->depth_h == h)
    return true;
  if (o->depth)
    g_backend->destroy_image(o->depth);
  ImageDesc id = {
      .fmt = SGL_PF_DEPTH24_STENCIL8,
      .w = w,
      .h = h,
      .filter = SGL_FILTER_NEAREST,
      .render_target = true,
  };
  o->depth = g_backend->make_image(&id);
  o->depth_w = w;
  o->depth_h = h;
  return o->depth != 0;
}

static OpenApp *open_app_find(App *app, LubHandle handle) {
  struct OpenApps *s = app->open_apps;
  for (int i = 0; s && i < s->n; ++i)
    if (s->e[i].handle == handle)
      return &s->e[i];
  return NULL;
}

App *api_app_observed(App *app, LubHandle handle) {
  if (!handle)
    return app;
  OpenApp *o = open_app_find(app, handle);
  return o ? o->app : NULL;
}

// Load the module and call OnInit (if not done yet).
// The ImGui context belongs to the opener, so Ui.* in the opened app does
// nothing
static void open_app_player(App *app, OpenApp *o) {
  if (o->player)
    return;
  ui_set_enabled(false);
  o->player = app->app_hooks->open(app, o->app, o->module, o->entry);
  ui_set_enabled(true);
}

static StateSlot *state_find(struct OpenApps *s, int32_t slot) {
  for (int i = 0; i < s->nstates; ++i)
    if (s->states[i].slot == slot)
      return &s->states[i];
  return NULL;
}

// Find the kept copy for the number, or create an empty one if there is none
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
  memset(st, 0, sizeof(*st));
  st->slot = slot;
  return st;
}

// Input shown to the opened app: from the opener's input, the kinds that were
// not selected are set to "nothing pressed"
static void step_input(InputState *dst, const InputState *src,
                       const LubStepInput *in) {
  *dst = *src;
  if (!in)
    return;
  if (in->has_keyboard && !in->keyboard) {
    memset(dst->keys, 0, sizeof(dst->keys));
    memset(dst->key_pressed, 0, sizeof(dst->key_pressed));
    memset(dst->key_released, 0, sizeof(dst->key_released));
  }
  if (in->has_mouse && !in->mouse) {
    dst->mouse_buttons = 0;
    dst->mouse_pressed_mask = 0;
    dst->mouse_released_mask = 0;
    dst->mouse_rel_x = dst->mouse_rel_y = 0;
    dst->mouse_wheel_x = dst->mouse_wheel_y = 0;
  }
  if (in->has_gamepad && !in->gamepad) {
    memset(dst->pad_connected, 0, sizeof(dst->pad_connected));
    memset(dst->pad_axes, 0, sizeof(dst->pad_axes));
    memset(dst->pad_down, 0, sizeof(dst->pad_down));
    memset(dst->pad_pressed, 0, sizeof(dst->pad_pressed));
    memset(dst->pad_released, 0, sizeof(dst->pad_released));
  }
  if (in->has_mouse_x)
    dst->mouse_x = in->mouse_x;
  if (in->has_mouse_y)
    dst->mouse_y = in->mouse_y;
}

LubStatus lub_app_step(LubContext *ctx, LubHandle handle, LubHandle target,
                       float dt, const LubStepInput *input, bool *out) {
  App *app = lub_api_app(ctx);
  *out = false;
  OpenApp *o = open_app_find(app, handle);
  if (!o)
    return lub_api_fail(app, "app_step: the app is closed (declare it with "
                             "App.Use every frame)");
  if (!app->proc->in_frame)
    return lub_api_fail(app, "app_step: must be called inside OnFrame");
  if (pass_state_in_pass(&app->pass))
    return lub_api_fail(app, "app_step: must be called outside a pass");
  ResEntry *te = res_table_get_by_handle(&app->res, target);
  if (!te || te->kind != RES_TEXTURE || !te->u.tex.is_target ||
      te->u.tex.fmt == SGL_PF_DEPTH16 ||
      te->u.tex.fmt == SGL_PF_DEPTH24_STENCIL8 ||
      te->u.tex.fmt == SGL_PF_DEPTH32F)
    return lub_api_fail(app, "app_step: target must be a color texture "
                             "declared with {target=true}");
  if (!open_app_depth(o, te->u.tex.w, te->u.tex.h_))
    return lub_api_fail(app, "app_step: cannot create the depth target");
  res_table_touch(te, app->resource_frame);
  o->last_seen_frame = app->resource_frame;

  App *child = o->app;
  child->main_color = te->u.tex.h;
  child->main_depth = o->depth;
  child->main_fmt = te->u.tex.fmt;
  child->main_w = te->u.tex.w;
  child->main_h = te->u.tex.h_;
  const InputState *shown = &app->input;
  if (input && input->has_replay) {
    StateSlot *st = state_find(app->open_apps, input->replay);
    if (!st || !st->input)
      return lub_api_fail(app, "app_step: slot %d has no input to replay",
                          (int)input->replay);
    shown = st->input;
  }
  step_input(&child->input, shown, input);
  child->xr_hidden = input && input->has_xr && !input->xr;
  child->xr_given = false;
  if (input && input->xr_targets_count > 0 && !child->xr_hidden) {
    LubStatus st = open_app_xr(app, o, input);
    if (st != LUB_OK)
      return st;
  }
  if (input && input->has_keep) {
    StateSlot *st = state_get(app->open_apps, input->keep);
    if (st && !st->input)
      st->input = (InputState *)malloc(sizeof(InputState));
    if (!st || !st->input)
      return lub_api_fail(app, "app_step: out of memory");
    *st->input = child->input;
  }
  open_app_player(app, o);
  ui_set_enabled(false);
  bool ok = false;
  if (o->player && !child->quit_requested) {
    child->declare_epoch++;
    pick_frame_begin(child);
    child->replaying = input && input->has_replay;
    ok = app->app_hooks->step(o->player, dt);
    child->replaying = false;
    if (pass_state_in_pass(&child->pass))
      pass_state_end(&child->pass);
    // Redraw for Gfx.Pick while the main render target is still available
    pick_frame_end(child);
    app_frame_end(child, ok);
  }
  ui_set_enabled(true);
  child->main_color = 0;
  child->main_depth = 0;
  child->xr_given = false;
  *out = ok;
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

// The lines of text, each a path of this machine or cs-lib/... of the pack, as
// paths of the game: one under the directory of the .csproj from where the
// game named the .csproj (real_dir is where that is), the rest from the
// closest directory of the view. NULL (after a line that says which) for one
// that the game cannot name.
static char *inputs_in_view(App *app, LubStr text, const char *real_dir,
                            const char *given_dir) {
  size_t cap = (size_t)text.len * 2 + 1, len = 0;
  char *out = (char *)SDL_malloc(cap);
  size_t dir_len = SDL_strlen(real_dir);
  for (const char *line = text.ptr, *end = text.ptr + text.len;
       out && line < end;) {
    const char *nl = (const char *)memchr(line, '\n', (size_t)(end - line));
    char real[FILES_PATH_MAX], norm[FILES_PATH_MAX], game[FILES_PATH_MAX];
    SDL_snprintf(real, sizeof(real), "%.*s", (int)((nl ? nl : end) - line),
                 line);
    line = nl ? nl + 1 : end;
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
      SDL_free(out);
      return NULL;
    }
    size_t n = SDL_strlen(game);
    if (len + n + 2 > cap) {
      cap = (len + n + 2) * 2;
      char *grown = (char *)SDL_realloc(out, cap);
      if (!grown)
        SDL_free(out);
      out = grown;
      if (!out)
        break;
    }
    SDL_memcpy(out + len, game, n);
    len += n;
    out[len++] = '\n';
    out[len] = '\0';
  }
  if (out && len == 0)
    out[0] = '\0';
  return out;
}

LubStatus lub_app_inputs(LubContext *ctx, LubStr csproj, LubProjectInputs *out,
                         bool *has) {
  App *app = lub_api_app(ctx);
  memset(out, 0, sizeof(*out));
  *has = false;
  if (!app->app_hooks || !app->app_hooks->inputs)
    return LUB_OK;
  // The .csproj is a path of the game, and so are the inputs it gives: lub
  // collects them where they really are (src/files.h), and the game gets them
  // by the names it can use. The strings are kept until the next call
  static char *named[3];
  char path[1024], real[FILES_PATH_MAX];
  SDL_snprintf(path, sizeof(path), "%.*s", (int)csproj.len, csproj.ptr);
  if (!files_real_path(&app->view, path, real, sizeof(real)) ||
      !app->app_hooks->inputs(real, out))
    return LUB_OK;
  char real_dir[FILES_PATH_MAX], norm[FILES_PATH_MAX], given_dir[1024];
  dir_of(real, real_dir, sizeof(real_dir));
  files_normalize(path, norm, sizeof(norm));
  dir_of(norm, given_dir, sizeof(given_dir));
  LubStr *lists[3] = {&out->dirs, &out->sources, &out->refs};
  for (int i = 0; i < 3; i++) {
    SDL_free(named[i]);
    named[i] = inputs_in_view(app, *lists[i], real_dir, given_dir);
    if (!named[i]) {
      memset(out, 0, sizeof(*out));
      return LUB_OK;
    }
    *lists[i] = (LubStr){named[i], (int32_t)SDL_strlen(named[i])};
  }
  *has = true;
  return LUB_OK;
}

LubStatus lub_app_status(LubContext *ctx, LubHandle handle, LubAppStatus *out) {
  App *app = lub_api_app(ctx);
  memset(out, 0, sizeof(*out));
  out->build_error = (LubStr){"", 0};
  out->reload_notes = (LubStr){"", 0};
  OpenApp *o = open_app_find(app, handle);
  if (!o)
    return lub_api_fail(app, "app_status: the app is closed (declare it with "
                             "App.Use every frame)");
  if (o->player)
    app->app_hooks->status(o->player, out);
  return LUB_OK;
}

LubStatus lub_app_send_event(LubContext *ctx, LubHandle handle,
                             const LubEventData *e, bool *out) {
  App *app = lub_api_app(ctx);
  *out = false;
  OpenApp *o = open_app_find(app, handle);
  if (!o)
    return lub_api_fail(app, "app_send_event: the app is closed (declare it "
                             "with App.Use every frame)");
  if (!e)
    return lub_api_fail(app, "app_send_event: the event is null");
  // Do not deliver to an app that is not opened yet (do not call OnEvent before
  // OnInit)
  if (!o->player) {
    *out = true;
    return LUB_OK;
  }
  ui_set_enabled(false);
  *out = app->app_hooks->event(o->player, e);
  ui_set_enabled(true);
  // Close any pass that OnEvent left open
  if (pass_state_in_pass(&o->app->pass))
    pass_state_end(&o->app->pass);
  return LUB_OK;
}

static void state_result(struct OpenApps *s, bool ok, LubStr *error,
                         bool *out) {
  *out = ok;
  error->ptr = ok ? NULL : s->state_error;
  error->len = ok ? 0 : (int32_t)strlen(s->state_error);
}

LubStatus lub_app_save(LubContext *ctx, LubHandle handle, int32_t slot,
                       LubStr *error, bool *out) {
  App *app = lub_api_app(ctx);
  *out = false;
  error->ptr = NULL;
  error->len = 0;
  OpenApp *o = open_app_find(app, handle);
  if (!o)
    return lub_api_fail(app, "app_save: the app is closed (declare it with "
                             "App.Use every frame)");
  struct OpenApps *s = app->open_apps;
  open_app_player(app, o);
  uint8_t *bytes = NULL;
  size_t size = 0;
  s->state_error[0] = '\0';
  if (!o->player) {
    SDL_snprintf(s->state_error, sizeof(s->state_error), "out of memory");
  } else if (app->app_hooks->save(o->player, &bytes, &size, s->state_error,
                                  sizeof(s->state_error))) {
    StateSlot *st = state_get(s, slot);
    if (st) {
      free(st->bytes);
      st->bytes = bytes;
      st->size = size;
      state_result(s, true, error, out);
      return LUB_OK;
    }
    free(bytes);
    SDL_snprintf(s->state_error, sizeof(s->state_error), "out of memory");
  }
  state_result(s, false, error, out);
  return LUB_OK;
}

LubStatus lub_app_load(LubContext *ctx, LubHandle handle, int32_t slot,
                       LubStr *error, bool *out) {
  App *app = lub_api_app(ctx);
  *out = false;
  error->ptr = NULL;
  error->len = 0;
  OpenApp *o = open_app_find(app, handle);
  if (!o)
    return lub_api_fail(app, "app_load: the app is closed (declare it with "
                             "App.Use every frame)");
  struct OpenApps *s = app->open_apps;
  StateSlot *st = state_find(s, slot);
  s->state_error[0] = '\0';
  bool ok = false;
  if (!st || !st->bytes) {
    SDL_snprintf(s->state_error, sizeof(s->state_error), "slot %d is empty",
                 (int)slot);
  } else {
    open_app_player(app, o);
    if (!o->player)
      SDL_snprintf(s->state_error, sizeof(s->state_error), "out of memory");
    else
      ok = app->app_hooks->load(o->player, st->bytes, st->size, s->state_error,
                                sizeof(s->state_error));
  }
  state_result(s, ok, error, out);
  return LUB_OK;
}

void lub_app_drop(LubContext *ctx, int32_t slot) {
  App *app = lub_api_app(ctx);
  struct OpenApps *s = app->open_apps;
  StateSlot *st = s ? state_find(s, slot) : NULL;
  if (!st)
    return;
  free(st->bytes);
  free(st->input);
  *st = s->states[--s->nstates];
}

void api_app_frame_end(App *app) {
  struct OpenApps *s = app->open_apps;
  if (!s || app->resource_sweep_after_frames <= 0)
    return;
  int64_t cf = app->resource_frame;
  int64_t thr = (int64_t)app->resource_sweep_after_frames;
  for (int i = 0; i < s->n;) {
    if (cf - s->e[i].last_seen_frame > thr) {
      open_app_close(app, &s->e[i]);
      s->e[i] = s->e[s->n - 1];
      s->n--;
    } else {
      ++i;
    }
  }
}

void api_app_shutdown(App *app) {
  struct OpenApps *s = app->open_apps;
  if (!s)
    return;
  for (int i = 0; i < s->n; ++i)
    open_app_close(app, &s->e[i]);
  for (int i = 0; i < s->nstates; ++i) {
    free(s->states[i].bytes);
    free(s->states[i].input);
  }
  free(s->states);
  free(s->e);
  free(s);
  app->open_apps = NULL;
}
