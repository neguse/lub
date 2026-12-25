// C API of App (the settings and the end of the game), Input, Sys, Profiler.
#include "api_internal.h"
#include "backend.h"
#include "gpu_time.h"
#include "profile.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

#define LUB_READBACK_DEPTH_MAX 32

LubStatus lub_app_config(LubContext *ctx, const LubConfigOptions *d) {
  App *app = lub_api_app(ctx);
  Process *proc = app->proc;
  if (!app->in_init)
    return lub_api_fail(app, "config: must be called inside Init");
  // The Init behind App.Restart, and of an app opened with App.Use, runs after
  // the backend started: the backend and the window stay, and only a line says
  // so
  bool running = proc->phase != APP_PHASE_PRE_BACKEND;

  // backend is "<backend>[:<device>]", as --backend takes it, and replaces
  // the default as a whole. The host's choice (--backend) wins over it, and a
  // value that loses is still parsed, so that a game's mistake shows on every
  // run. "default" keeps the choice process_init made.
  // WASM: the backend is always webgpu, so ignore the setting (so that samples
  // shared with native do not break even if they have a native-specific
  // setting).
#ifndef __EMSCRIPTEN__
  if (d->backend.len > 0 && !lub_str_eq(d->backend, "default") &&
      !export_active()) {
    BackendChoice choice;
    char error[1024];
    if (!backend_choice_parse(d->backend, &choice, error, sizeof(error)))
      return lub_api_fail(app, "config: backend: %s", error);
    if (!backend_choice_equal(&choice, &proc->backend)) {
      if (proc->backend_from_host)
        SDL_Log("config: backend '%.*s' is overridden by --backend",
                (int)d->backend.len, d->backend.ptr);
      else if (running)
        SDL_Log("config: backend '%.*s' applies after restarting lub",
                (int)d->backend.len, d->backend.ptr);
      else
        proc->backend = choice;
    }
  }
#endif

  if (d->resource_sweep_after_frames < 0)
    return lub_api_fail(app, "config: ResourceSweepAfterFrames must be >= 0");
  if (d->readback_depth < 1 || d->readback_depth > LUB_READBACK_DEPTH_MAX)
    return lub_api_fail(app, "config: ReadbackDepth must be 1 to %d",
                        LUB_READBACK_DEPTH_MAX);
  if (d->width <= 0 || d->height <= 0)
    return lub_api_fail(app, "config: Width and Height must be > 0");
  if (d->has_max_pixel_density && !(d->max_pixel_density >= 1.0f))
    return lub_api_fail(app, "config: MaxPixelDensity must be >= 1");
  app->resource_sweep_after_frames = d->resource_sweep_after_frames;
  app->readback_depth = d->readback_depth;
  app->readback_fixed_latency =
      d->readback_fixed_latency || proc->readback_fixed_latency;
  // An opened app draws to an image of its opener, not to the window
  if (!app->opened_by)
    proc->max_density = d->has_max_pixel_density ? d->max_pixel_density : 0.0f;
  if (!running) {
    proc->cfg_w = d->width;
    proc->cfg_h = d->height;
  } else if (!app->opened_by &&
             (d->width != proc->cfg_w || d->height != proc->cfg_h)) {
    SDL_Log("config: size %dx%d applies after restarting lub", d->width,
            d->height);
  }
  return LUB_OK;
}

LubStatus lub_app_quit(LubContext *ctx, int32_t code) {
  App *app = lub_api_app(ctx);
  app->quit_requested = true;
  app->exit_code = code;
  return LUB_OK;
}

LubStatus lub_app_quitting(LubContext *ctx, bool *out) {
  *out = lub_api_app(ctx)->quitting;
  return LUB_OK;
}

LubStatus lub_app_exporting(LubContext *ctx, bool *out) {
  *out = lub_api_app(ctx)->exporting;
  return LUB_OK;
}

LubStatus lub_app_just_loaded(LubContext *ctx, bool *out) {
  *out = lub_api_app(ctx)->just_loaded;
  return LUB_OK;
}

LubStatus lub_app_take_error(LubContext *ctx, LubStr *out) {
  App *app = lub_api_app(ctx);
  if (!app->error)
    return LUB_NONE;
  *out = lub_api_frame_str(app, app->error);
  free(app->error);
  app->error = NULL;
  return LUB_OK;
}

LubStatus lub_app_restart(LubContext *ctx, LubAppRef of) {
  App *asker = lub_api_app(ctx);
  App *app = api_app_observed(asker, of);
  if (!app || !app->host.restarts)
    return LUB_OK;
  if (app == asker)
    app->restart_requested = true;
  else
    app->restart_by_opener = true;
  return LUB_OK;
}

LubStatus lub_app_args(LubContext *ctx, const LubStr **out,
                       int32_t *out_count) {
  App *app = lub_api_app(ctx);
  *out = app->args;
  *out_count = app->nargs;
  return LUB_OK;
}

// ----------------------------------------------------------------- input

LubStatus lub_input_key_down(LubContext *ctx, LubKey key, bool *out) {
  *out =
      (unsigned)key < SDL_SCANCODE_COUNT && lub_api_app(ctx)->input.keys[key];
  return LUB_OK;
}

LubStatus lub_input_key_pressed(LubContext *ctx, LubKey key, bool *out) {
  *out = (unsigned)key < SDL_SCANCODE_COUNT &&
         lub_api_app(ctx)->input.key_pressed[key];
  return LUB_OK;
}

LubStatus lub_input_key_released(LubContext *ctx, LubKey key, bool *out) {
  *out = (unsigned)key < SDL_SCANCODE_COUNT &&
         lub_api_app(ctx)->input.key_released[key];
  return LUB_OK;
}

LubStatus lub_input_mouse_down(LubContext *ctx, LubMouseButton button,
                               bool *out) {
  *out = lub_api_app(ctx)->input.mouse_buttons & input_mouse_bit((int)button);
  return LUB_OK;
}

LubStatus lub_input_mouse_pressed(LubContext *ctx, LubMouseButton button,
                                  bool *out) {
  *out =
      lub_api_app(ctx)->input.mouse_pressed_mask & input_mouse_bit((int)button);
  return LUB_OK;
}

LubStatus lub_input_mouse_released(LubContext *ctx, LubMouseButton button,
                                   bool *out) {
  *out = lub_api_app(ctx)->input.mouse_released_mask &
         input_mouse_bit((int)button);
  return LUB_OK;
}

LubStatus lub_input_mouse_pos(LubContext *ctx, LubVec2 *out) {
  const InputState *in = &lub_api_app(ctx)->input;
  *out = (LubVec2){in->mouse_x, in->mouse_y};
  return LUB_OK;
}

LubStatus lub_input_mouse_delta(LubContext *ctx, LubVec2 *out) {
  const InputState *in = &lub_api_app(ctx)->input;
  *out = (LubVec2){in->mouse_rel_x, in->mouse_rel_y};
  return LUB_OK;
}

LubStatus lub_input_events(LubContext *ctx, const LubInputEvent **out,
                           int32_t *out_count) {
  App *app = lub_api_app(ctx);
  *out = app->events;
  *out_count = app->nevents;
  return LUB_OK;
}

LubStatus lub_input_focused(LubContext *ctx, bool *out) {
  *out = lub_api_app(ctx)->input.focused;
  return LUB_OK;
}

// On web, SDL defers the Pointer Lock request until the next input event
// (Pointer Lock is granted only during a user action).
LubStatus lub_input_capture_mouse(LubContext *ctx, bool captured) {
  App *app = lub_api_app(ctx);
  SDL_Window *window = app->proc->window;
  if (window && SDL_SetWindowRelativeMouseMode(window, captured))
    app->captures_mouse = captured;
  return LUB_OK;
}

LubStatus lub_input_mouse_captured(LubContext *ctx, bool *out) {
  *out = lub_api_app(ctx)->captures_mouse;
  return LUB_OK;
}

void api_input_release_mouse(App *app) {
  if (app->captures_mouse && app->proc->window)
    SDL_SetWindowRelativeMouseMode(app->proc->window, false);
  app->captures_mouse = false;
}

// InputPadAxis and InputPadButton have the numbers of SDL.
_Static_assert((int)LUB_INPUT_PAD_AXIS_RIGHT_TRIGGER ==
                   (int)SDL_GAMEPAD_AXIS_RIGHT_TRIGGER,
               "InputPadAxis follows SDL_GamepadAxis");
_Static_assert((int)LUB_INPUT_PAD_BUTTON_DPAD_RIGHT ==
                   (int)SDL_GAMEPAD_BUTTON_DPAD_RIGHT,
               "InputPadButton follows SDL_GamepadButton");

static bool slot_valid(int32_t slot) {
  return slot >= 0 && slot < LUB_GAMEPAD_SLOTS;
}

LubStatus lub_input_gamepad_connected(LubContext *ctx, int32_t slot,
                                      bool *out) {
  *out = slot_valid(slot) && lub_api_app(ctx)->input.pad_connected[slot];
  return LUB_OK;
}

LubStatus lub_input_gamepad_axis(LubContext *ctx, int32_t slot,
                                 LubInputPadAxis axis, float *out) {
  *out = slot_valid(slot) && (unsigned)axis < SDL_GAMEPAD_AXIS_COUNT
             ? lub_api_app(ctx)->input.pad_axes[slot][axis]
             : 0.0f;
  return LUB_OK;
}

static LubStatus pad_button(const uint32_t bits[LUB_GAMEPAD_SLOTS],
                            int32_t slot, LubInputPadButton button, bool *out) {
  *out = slot_valid(slot) && (unsigned)button < SDL_GAMEPAD_BUTTON_COUNT &&
         (bits[slot] & (UINT32_C(1) << button)) != 0;
  return LUB_OK;
}

LubStatus lub_input_gamepad_down(LubContext *ctx, int32_t slot,
                                 LubInputPadButton button, bool *out) {
  return pad_button(lub_api_app(ctx)->input.pad_down, slot, button, out);
}

LubStatus lub_input_gamepad_pressed(LubContext *ctx, int32_t slot,
                                    LubInputPadButton button, bool *out) {
  return pad_button(lub_api_app(ctx)->input.pad_pressed, slot, button, out);
}

LubStatus lub_input_gamepad_released(LubContext *ctx, int32_t slot,
                                     LubInputPadButton button, bool *out) {
  return pad_button(lub_api_app(ctx)->input.pad_released, slot, button, out);
}

// -------------------------------------------------------------- profiler

LubStatus lub_profiler_begin_scope(LubContext *ctx, LubStr name) {
  char buf[128];
  if (lub_str_copy(name, buf, sizeof(buf)))
    profile_begin_scope(&lub_api_app(ctx)->profile, buf);
  return LUB_OK;
}

LubStatus lub_profiler_end_scope(LubContext *ctx, LubStr name) {
  char buf[128];
  if (lub_str_copy(name, buf, sizeof(buf)))
    profile_end_scope(&lub_api_app(ctx)->profile, buf);
  return LUB_OK;
}

// ------------------------------------------------------------------- sys

LubStatus lub_sys_is_web(LubContext *ctx, bool *out) {
  (void)ctx;
#ifdef __EMSCRIPTEN__
  *out = true;
#else
  *out = false;
#endif
  return LUB_OK;
}

LubStatus lub_sys_actual_fps(LubContext *ctx, float *out) {
  *out = (float)lub_api_app(ctx)->proc->actual_fps;
  return LUB_OK;
}

LubStatus lub_sys_seconds(LubContext *ctx, float *out) {
  Process *proc = lub_api_app(ctx)->proc;
  // Under --fixed-dt the clock is the frames, not the wall: the sum of the dt
  // given to Frame so far, counting the frame running. Reading the wall here
  // would give the same commands of --control different frames on each run.
  if (proc->fixed_frame_dt > 0.0)
    *out = (float)((double)(proc->frame_index + (proc->in_frame ? 1 : 0)) *
                   proc->fixed_frame_dt);
  else
    *out = (float)((double)SDL_GetTicksNS() / (double)SDL_NS_PER_SECOND);
  return LUB_OK;
}

// The functions that look at an app that runs: nothing comes back when it is
// closed, or when its player cannot tell (LubDebugHooks).
static const LubDebugHooks *hooks_of(App *app, LubAppRef of, App **seen) {
  static const LubDebugHooks none = {0};
  *seen = api_app_observed(app, of);
  return *seen && (*seen)->host.debug ? (*seen)->host.debug : &none;
}

LubStatus lub_sys_take_trace(LubContext *ctx, LubAppRef of, const LubStr **out,
                             int32_t *out_count) {
  App *app = lub_api_app(ctx), *seen;
  const LubDebugHooks *hooks = hooks_of(app, of, &seen);
  *out = NULL;
  *out_count = 0;
  if (hooks->take_trace)
    hooks->take_trace(seen, app, (LubStr){"", 0}, out, out_count);
  return LUB_OK;
}

LubStatus lub_sys_take_trace_for(LubContext *ctx, LubAppRef of, LubStr key,
                                 const LubStr **out, int32_t *out_count) {
  App *app = lub_api_app(ctx), *seen;
  const LubDebugHooks *hooks = hooks_of(app, of, &seen);
  *out = NULL;
  *out_count = 0;
  if (hooks->take_trace)
    hooks->take_trace(seen, app, key, out, out_count);
  return LUB_OK;
}

LubStatus lub_sys_take_values(LubContext *ctx, LubAppRef of,
                              const LubTraceValue **out, int32_t *out_count) {
  App *app = lub_api_app(ctx), *seen;
  const LubDebugHooks *hooks = hooks_of(app, of, &seen);
  *out = NULL;
  *out_count = 0;
  if (hooks->take_values)
    hooks->take_values(seen, app, out, out_count);
  return LUB_OK;
}

LubStatus lub_sys_inspect(LubContext *ctx, LubAppRef of, LubStr path,
                          int32_t offset, int32_t count,
                          const LubInspectNode **out, int32_t *out_count) {
  App *app = lub_api_app(ctx), *seen;
  const LubDebugHooks *hooks = hooks_of(app, of, &seen);
  *out = NULL;
  *out_count = 0;
  if (hooks->inspect && count > 0)
    hooks->inspect(seen, app, path, offset, count, out, out_count);
  return LUB_OK;
}

LubStatus lub_sys_inspect_instances(LubContext *ctx, LubAppRef of,
                                    int32_t max_depth, int32_t max_children,
                                    const LubInspectInstance **out,
                                    int32_t *out_count) {
  App *app = lub_api_app(ctx), *seen;
  const LubDebugHooks *hooks = hooks_of(app, of, &seen);
  *out = NULL;
  *out_count = 0;
  if (hooks->inspect_instances && max_depth > 0 && max_children > 0)
    hooks->inspect_instances(seen, app, max_depth, max_children, out,
                             out_count);
  return LUB_OK;
}

LubStatus lub_sys_inspect_pin(LubContext *ctx, LubAppRef of, LubStr key,
                              LubStr path) {
  App *seen;
  const LubDebugHooks *hooks = hooks_of(lub_api_app(ctx), of, &seen);
  if (hooks->inspect_pin)
    hooks->inspect_pin(seen, key, path);
  return LUB_OK;
}

LubStatus lub_sys_inspect_pinned(LubContext *ctx, LubAppRef of, LubStr key,
                                 LubStr id, bool *out) {
  App *seen;
  const LubDebugHooks *hooks = hooks_of(lub_api_app(ctx), of, &seen);
  *out = hooks->inspect_pinned && hooks->inspect_pinned(seen, key, id);
  return LUB_OK;
}

LubStatus lub_sys_inspect_set(LubContext *ctx, LubAppRef of, LubStr path,
                              LubStr text, LubStr *out) {
  App *app = lub_api_app(ctx), *seen;
  const LubDebugHooks *hooks = hooks_of(app, of, &seen);
  char error[512] = "";
  if (!hooks->inspect_set)
    SDL_strlcpy(error,
                seen ? "this player cannot write the values of an app"
                     : "the app is closed",
                sizeof(error));
  else if (hooks->inspect_set(seen, path, text, error, sizeof(error)))
    return LUB_NONE;
  *out = lub_api_frame_str(app, error);
  return LUB_OK;
}

LubStatus lub_sys_profile_lines(LubContext *ctx, LubAppRef of, bool on) {
  App *seen;
  const LubDebugHooks *hooks = hooks_of(lub_api_app(ctx), of, &seen);
  if (seen)
    gpu_time_enable(seen, on);
  if (hooks->profile_lines)
    hooks->profile_lines(seen, on);
  return LUB_OK;
}

LubStatus lub_sys_take_profile(LubContext *ctx, LubAppRef of,
                               const LubProfileLine **out, int32_t *out_count) {
  App *app = lub_api_app(ctx), *seen;
  const LubDebugHooks *hooks = hooks_of(app, of, &seen);
  *out = NULL;
  *out_count = 0;
  if (hooks->take_profile)
    hooks->take_profile(seen, app, out, out_count);
  return LUB_OK;
}

LubStatus lub_sys_take_gc_pauses(LubContext *ctx, LubAppRef of,
                                 const LubGcPause **out, int32_t *out_count) {
  App *app = lub_api_app(ctx), *seen;
  const LubDebugHooks *hooks = hooks_of(app, of, &seen);
  *out = NULL;
  *out_count = 0;
  if (hooks->take_gc_pauses)
    hooks->take_gc_pauses(seen, app, out, out_count);
  return LUB_OK;
}

LubStatus lub_sys_take_kept(LubContext *ctx, LubAppRef of,
                            const LubKeptObject **out, int32_t *out_count) {
  App *app = lub_api_app(ctx), *seen;
  const LubDebugHooks *hooks = hooks_of(app, of, &seen);
  *out = NULL;
  *out_count = 0;
  if (hooks->take_kept)
    hooks->take_kept(seen, app, out, out_count);
  return LUB_OK;
}

LubStatus lub_sys_take_gpu_passes(LubContext *ctx, LubAppRef of,
                                  const LubGpuPass **out, int32_t *out_count) {
  App *app = lub_api_app(ctx);
  App *seen = api_app_observed(app, of);
  *out = NULL;
  *out_count = 0;
  if (seen)
    gpu_time_take(seen, app, out, out_count);
  return LUB_OK;
}
