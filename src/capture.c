#include "capture.h"
#include "app.h"
#include "backend.h"
#include "log.h"

#include "stb_image_write.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

// While XR draws, a frame missing an eye never reaches the headset, so the
// capture slips past it, up to this many frames.
#define CAPTURE_RETRY_FRAMES 120

void capture_state_init(CaptureState *c) {
  if (!c)
    return;
  c->pending = false;
  c->path = NULL;
  c->target_frame = 0;
  c->retries_left = 0;
  c->readback = 0;
}

void capture_state_shutdown(CaptureState *c) {
  if (!c)
    return;
  if (c->readback) {
    g_backend->destroy_readback(c->readback);
    c->readback = 0;
  }
  if (c->path) {
    free(c->path);
    c->path = NULL;
  }
  c->pending = false;
  c->target_frame = 0;
}

void capture_schedule(CaptureState *c, const char *path, uint64_t at_frame) {
  if (!c || !path)
    return;
  if (c->path) {
    free(c->path);
    c->path = NULL;
  }
  size_t n = strlen(path);
  c->path = (char *)malloc(n + 1);
  if (c->path) {
    memcpy(c->path, path, n + 1);
  }
  // `at_frame` is the 1-based count of rendered frames ("capture after N
  // frames"); frame_index is 0-based, so the Nth frame has index N-1.
  // 0 keeps the "capture as soon as possible" meaning.
  c->target_frame = at_frame > 0 ? at_frame - 1 : 0;
  c->pending = true;
  c->retries_left = CAPTURE_RETRY_FRAMES;
  c->then_exit = true;
  c->outcome = CAPTURE_NONE;
}

void capture_schedule_exact(CaptureState *c, const char *path,
                            uint64_t at_frame) {
  capture_schedule(c, path, at_frame);
  c->retries_left = 0;
  c->then_exit = false;
}

static bool capture_state_due(const CaptureState *c, uint64_t frame_index) {
  return c && c->pending && c->path && frame_index >= c->target_frame;
}

static void capture_state_end(CaptureState *c) {
  free(c->path);
  c->path = NULL;
  c->pending = false;
}

bool capture_state_drain(CaptureState *c, struct Process *proc) {
  if (!capture_state_due(c, proc->frame_index))
    return false;
  BackendReadback rb = 0;
  XrCapture xr = g_backend->request_xr_capture
                     ? g_backend->request_xr_capture(proc, &rb)
                     : XR_CAPTURE_NONE;
  if (xr == XR_CAPTURE_LATER && c->retries_left > 0) {
    c->retries_left--;
    c->target_frame = proc->frame_index + 1;
    return false;
  }
  bool ok = xr == XR_CAPTURE_STARTED ||
            (xr == XR_CAPTURE_NONE &&
             g_backend->request_readback_image(proc, proc->main_color,
                                               proc->last_w, proc->last_h,
                                               g_backend->main_format, &rb));
  if (!ok) {
    log_error("capture failed (frame %llu, path=%s)",
              (unsigned long long)proc->frame_index, c->path);
    c->outcome = CAPTURE_FAILED;
    capture_state_end(c);
    return true;
  }
  c->readback = rb;
  c->target_frame = proc->frame_index;
  c->pending = false;
  return false;
}

bool capture_state_in_flight(const CaptureState *c) {
  return c && c->readback != 0;
}

bool capture_state_finish(CaptureState *c, bool wait) {
  ReadbackResult res = {0};
  ReadbackPollStatus st = g_backend->poll_readback(c->readback, wait, &res);
  if (st == READBACK_POLL_PENDING)
    return false;
  bool ok = st == READBACK_POLL_READY &&
            stbi_write_png(c->path, res.w, res.h, 4, res.data, res.stride);
  if (ok)
    // Log the 1-based frame count to match the --capture-frame argument.
    SDL_Log("captured frame %llu -> %s",
            (unsigned long long)(c->target_frame + 1), c->path);
  else
    log_error("capture failed (frame %llu, path=%s)",
              (unsigned long long)c->target_frame, c->path);
  c->outcome = ok ? CAPTURE_WRITTEN : CAPTURE_FAILED;
  free(res.data);
  g_backend->destroy_readback(c->readback);
  c->readback = 0;
  capture_state_end(c);
  return true;
}
