#pragma once
// Gfx.Pick: finds the frontmost draw at the pointed pixel.
// In the frame after the request, it records the draws of that app to the
// pointed target (main_tex or an XR eye). Call sites come from the player
// (GameHost.call_sites), which is made to write the current call stack at each
// draw. At the end of that frame, it replays the recorded draws
// for the single pointed pixel, with the same vertex shader and a fragment
// shader that writes the draw index, and reads it back. Depth test and depth
// write stay as in the original draws, so what remains is the draw that appears
// frontmost on screen. When the readback arrives, it returns the draw index and
// the call sites recorded for that draw. If a buffer or texture used by a
// recorded draw is recreated or updated during that frame, pick keeps the old
// one and uses it for the replay. Storage buffers updated by a later compute in
// the same frame are replayed with their updated contents.
#include "backend.h"
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

struct App;
struct ResEntry;

// target is -1 = main_tex, 0 / 1 = XR eye.
// Discards the result of the previous request (when called in a frame being
// recorded, that frame keeps recording the previous request and its result is
// discarded, and this request is recorded from the next frame)
void pick_request(struct App *app, int target, int x, int y);

// Call at the start of the frame (before Frame).
// If there is a request, records this frame
void pick_frame_begin(struct App *app);

// Call at every begin_pass.
// target is -1 = main_tex, 0 / 1 = XR eye, -2 = anything else (not recorded)
void pick_begin_pass(struct App *app, int target, SglLoadAction load,
                     float clear_depth);

// Records a draw (does nothing in frames that are not recorded).
// The following pick_record_uniform calls are the uniform blocks of this draw
void pick_record_draw(struct App *app, struct ResEntry *sh,
                      const BindingsDesc *bind, int cull, int prim,
                      bool depth_test, bool depth_write, int count,
                      int instance_count);
void pick_record_uniform(struct App *app, int stage, int slot,
                         const float *data, size_t bytes);

// Call before recreating or updating a buffer or image.
// If a draw being recorded uses it, pick keeps it (destroying it after the
// replay) and returns true, and the caller creates a new one without destroying
// or updating it
bool pick_take_buffer(struct App *app, BackendBuffer buf);
bool pick_take_image(struct App *app, BackendImage image);

// Call at the end of the frame (outside a pass, before the backend end_frame).
// If the frame was recorded, replays it and requests a readback, and receives
// any pending readback.
// With readback_fixed_latency the readback is received at the end of the frame
// after the replay, waiting for the GPU there, so the result is seen exactly 2
// frames after the recorded one
void pick_frame_end(struct App *app);

// false while a readback that readback_fixed_latency makes due has not arrived
// from the GPU (receives it if it has). Checked by app_frame_waits_for_gpu on a
// backend that cannot wait for the GPU
bool pick_due_ready(struct App *app);

// true if the result has arrived.
// draw is the draw index within the frame (0-based, -1 if none). callers is the
// call stack of that draw as the player wrote it, a line for each level from
// the inside: "file:line", followed by "\t" and the Id if there is a self. It
// is valid until the next pick_request
bool pick_result(struct App *app, int *draw, const char **callers);

void pick_shutdown(struct App *app);
