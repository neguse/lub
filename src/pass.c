#include "pass.h"
#include "app.h"
#include "backend.h"
#include "gpu_time.h"
#include "log.h"
#include <SDL3/SDL.h>
#include <string.h>

void pass_state_init(PassState *p) {
  p->in_pass = false;
  p->app = NULL;
  p->current_n_color_targets = 1;
  for (int i = 0; i < SGL_MAX_COLOR_TARGETS; ++i) {
    p->current_color_fmts[i] = SGL_PF_RGBA8;
  }
  p->current_has_depth = false;
  p->current_depth_fmt = SGL_PF_DEPTH24_STENCIL8;
}

void pass_state_set_app(PassState *p, struct App *app) { p->app = app; }

bool pass_state_in_pass(const PassState *p) { return p->in_pass; }

void pass_state_label(PassState *p, const char *label) { p->label = label; }

// The eyes of both XR runtimes (OpenXR, WebXR) are RGBA8 and take colors as
// they are seen, like the main image. Neither converts what is written.
void pass_state_begin_xr(PassState *p, int xr_eye, const float clear[4],
                         float clear_depth, SglLoadAction load) {
  if (p->in_pass) {
    log_error("begin_pass called while already in pass (nested passes not "
              "supported)");
    return;
  }
  PassBeginDesc d = {
      .n_color_targets = 1,
      .color_fmts = {SGL_PF_RGBA8},
      .clear = {{clear[0], clear[1], clear[2], clear[3]}},
      .clear_depth = clear_depth,
      .has_depth = true,
      .depth_fmt = SGL_PF_DEPTH24_STENCIL8,
      .load = load,
      .xr_eye = xr_eye,
      .timed = gpu_time_wants_pass(p->app),
  };
  g_backend->begin_pass(p->app->proc, &d);
  gpu_time_pass_begin(p->app, p->label);
  p->label = NULL;
  p->in_pass = true;
  p->current_n_color_targets = 1;
  p->current_color_fmts[0] = SGL_PF_RGBA8;
  p->current_has_depth = true;
  p->current_depth_fmt = SGL_PF_DEPTH24_STENCIL8;
}

void pass_state_begin_ex(PassState *p, int n_targets, const uintptr_t *targets,
                         const SglPixelFormat *fmts, int target_w, int target_h,
                         const float (*clears)[4], uintptr_t depth_target,
                         SglPixelFormat depth_fmt, float clear_depth,
                         SglLoadAction load) {
  if (p->in_pass) {
    log_error("begin_pass called while already in pass (nested passes not "
              "supported)");
    return;
  }
  if (n_targets < 0)
    n_targets = 0;
  if (n_targets > SGL_MAX_COLOR_TARGETS)
    n_targets = SGL_MAX_COLOR_TARGETS;
  PassBeginDesc d = {0};
  d.n_color_targets = n_targets;
  d.target_w = target_w;
  d.target_h = target_h;
  d.depth_target = depth_target;
  d.depth_fmt = depth_fmt;
  d.clear_depth = clear_depth;
  d.has_depth = (depth_target != 0);
  d.load = load;
  d.xr_eye = -1;
  d.timed = gpu_time_wants_pass(p->app);
  for (int i = 0; i < n_targets; ++i) {
    d.targets[i] = targets[i];
    d.color_fmts[i] = fmts[i];
    d.clear[i][0] = clears[i][0];
    d.clear[i][1] = clears[i][1];
    d.clear[i][2] = clears[i][2];
    d.clear[i][3] = clears[i][3];
  }
  g_backend->begin_pass(p->app->proc, &d);
  gpu_time_pass_begin(p->app, p->label);
  p->label = NULL;
  p->in_pass = true;
  p->current_n_color_targets = n_targets;
  for (int i = 0; i < n_targets; ++i) {
    p->current_color_fmts[i] = fmts[i];
  }
  p->current_has_depth = (depth_target != 0);
  p->current_depth_fmt = depth_fmt;
}

void pass_state_end(PassState *p) {
  if (!p->in_pass) {
    log_error("end_pass called without matching begin_pass");
    return;
  }
  gpu_time_pass_end(p->app);
  g_backend->end_pass(p->app->proc);
  p->in_pass = false;
}
