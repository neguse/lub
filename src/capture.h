#pragma once
#include <stdbool.h>
#include <stdint.h>

struct Process;

typedef enum CaptureOutcome {
  CAPTURE_NONE, // scheduled or in flight
  CAPTURE_WRITTEN,
  CAPTURE_FAILED,
} CaptureOutcome;

// Capture state attached to Process.
// --capture reads the main image (Process.main_color) of the frame, or while
// XR draws, the eyes side by side, with a readback recorded into the frame.
typedef struct CaptureState {
  bool pending;          // true = capture next presented frame
  char *path;            // strdup'd PNG path (free on shutdown / after capture)
  uint64_t target_frame; // frame index at/after which to capture (0 = next)
  uint32_t retries_left; // frames left to slip past while XR misses an eye
  // The readback (BackendReadback) of frame target_frame; 0 when none is in
  // flight.
  uintptr_t readback;
  // Whether lub exits when the capture is over (--capture)
  bool then_exit;
  // How the last scheduled capture ended
  CaptureOutcome outcome;
} CaptureState;

void capture_state_init(CaptureState *c);
void capture_state_shutdown(CaptureState *c);

// Schedule a capture: takes ownership of a copy of `path`.
// `at_frame` is the 1-based count of rendered frames: N captures the Nth
// frame's draw ("after N frames are drawn"). 0 means "capture as soon as
// possible".
// The capture of --capture: while XR draws, it slips past frames that miss an
// eye, and lub exits when it is over.
void capture_schedule(CaptureState *c, const char *path, uint64_t at_frame);
// The capture of --control: the frame at_frame or none (CAPTURE_FAILED), and
// lub goes on.
void capture_schedule_exact(CaptureState *c, const char *path,
                            uint64_t at_frame);

// Called from process_frame_submit before the backend's end_frame. If a
// capture is due, requests its readback and leaves it in flight. Returns true
// only when the capture failed and is over (outcome is CAPTURE_FAILED).
bool capture_state_drain(CaptureState *c, struct Process *proc);

bool capture_state_in_flight(const CaptureState *c);
// Writes the PNG of the in-flight readback once it is READY (wait: block on
// the GPU until it is). Returns true when the capture is over (written or
// failed; outcome says which), false while it is pending.
bool capture_state_finish(CaptureState *c, bool wait);
