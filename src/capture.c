#include "capture.h"
#include "app.h"
#include "backend.h"

#include "stb_image_write.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

// A backend's capture may legitimately fail for several frames in a row
// (e.g. the Windows SDL_GPU swapchain returns NULL while the OS compositor
// catches up after window creation). Allow the capture to slip forward up to
// this many frames before giving up so a one-shot --capture --capture-frame N
// still succeeds.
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

bool capture_state_due(const CaptureState *c, uint64_t frame_index) {
  return c && c->pending && c->path && frame_index >= c->target_frame;
}

bool capture_state_drain(CaptureState *c, struct Process *proc) {
  if (!capture_state_due(c, proc->frame_index))
    return false;

  bool ok = false;
  if (g_backend->request_capture) {
    BackendReadback rb = 0;
    if (g_backend->request_capture(proc, &rb)) {
      c->readback = rb;
      c->target_frame = proc->frame_index;
      c->pending = false;
      return false;
    }
  } else {
    ok = g_backend->capture(proc, c->path);
  }
  if (ok) {
    // Log the 1-based frame count to match the --capture-frame argument.
    SDL_Log("captured frame %llu -> %s",
            (unsigned long long)(proc->frame_index + 1), c->path);
    c->outcome = CAPTURE_WRITTEN;
  } else if (c->retries_left > 0) {
    c->retries_left--;
    // Slip the target forward one frame and try again next iteration.
    c->target_frame = proc->frame_index + 1;
    return false; // not consumed yet
  } else {
    SDL_Log("capture failed (frame %llu, path=%s)",
            (unsigned long long)proc->frame_index, c->path);
    c->outcome = CAPTURE_FAILED;
  }
  free(c->path);
  c->path = NULL;
  c->pending = false;
  return true; // consume the request
}

bool capture_state_in_flight(const CaptureState *c) {
  return c && c->readback != 0;
}

bool capture_state_finish(CaptureState *c) {
  ReadbackResult res = {0};
  ReadbackPollStatus st = g_backend->poll_readback(c->readback, false, &res);
  if (st == READBACK_POLL_PENDING)
    return false;
  bool ok = st == READBACK_POLL_READY &&
            stbi_write_png(c->path, res.w, res.h, 4, res.data, res.stride);
  if (ok)
    SDL_Log("captured frame %llu -> %s",
            (unsigned long long)(c->target_frame + 1), c->path);
  else
    SDL_Log("capture failed (frame %llu, path=%s)",
            (unsigned long long)c->target_frame, c->path);
  c->outcome = ok ? CAPTURE_WRITTEN : CAPTURE_FAILED;
  free(res.data);
  g_backend->destroy_readback(c->readback);
  c->readback = 0;
  free(c->path);
  c->path = NULL;
  return true;
}
