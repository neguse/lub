#pragma once
#include "backend.h"
#include "enums.h"
#include <stdbool.h>
#include <stdint.h>

struct App; // Forward declaration

typedef struct PassState {
  bool in_pass;
  struct App *app; // the context: its Process for backend calls, its pass label
                   // for gpu_time
  int current_n_color_targets;
  SglPixelFormat
      current_color_fmts[SGL_MAX_COLOR_TARGETS]; // valid while in_pass
  bool current_has_depth;                        // valid while in_pass
  SglPixelFormat current_depth_fmt;              // valid when current_has_depth
  const char *label; // Render target name of the next pass (attached to the GPU
                     // time. Forgotten at begin)
} PassState;

void pass_state_init(PassState *p);
void pass_state_set_app(PassState *p, struct App *app);
bool pass_state_in_pass(const PassState *p);
// Render target name of the next pass to begin (the string is valid until
// begin)
void pass_state_label(PassState *p, const char *label);

// Begin a pass to the image of XR eye xr_eye (0 / 1) with the eye's depth,
// both owned by the XR runtime. load == SGL_LOAD_LOAD keeps the previous
// attachment contents (0 behaves as SGL_LOAD_CLEAR).
void pass_state_begin_xr(PassState *p, int xr_eye, const float clear[4],
                         float clear_depth, SglLoadAction load);

// A pass to images. n_targets may be 0 for a depth-only pass; depth_target is
// optional for color passes.
void pass_state_begin_ex(PassState *p, int n_targets, const uintptr_t *targets,
                         const SglPixelFormat *fmts, int target_w, int target_h,
                         const float (*clears)[4], uintptr_t depth_target,
                         SglPixelFormat depth_fmt, float clear_depth,
                         SglLoadAction load);

void pass_state_end(PassState *p);
