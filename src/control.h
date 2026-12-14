#pragma once
// The command processor of --control (docs/manual/11-export-and-run.md): turns
// one line of the protocol (a JSON object) into a ControlCmd, and writes the
// lines that go back. It reads and writes no stream and keeps no state (the
// controller keeps the virtual input devices), so the lines can come from
// anywhere (stdin on native; a JS function on the web), and src/controller.c
// runs the commands in the frame loop of the player.
#include "input.h"
#include <stdarg.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

// The input devices the program drives: what it holds, and where it put the
// mouse. Input events take their modifier keys, characters (the fixed US
// layout) and pointer position from here, never from the OS.
typedef struct Control {
  bool keys[SDL_SCANCODE_COUNT];
  float mouse_x, mouse_y;
  bool pads[LUB_GAMEPAD_SLOTS];
} Control;

typedef enum ControlCmdKind {
  CONTROL_RUN,         // advance frames, and capture the last one
  CONTROL_INPUT,       // queue input events for the next frame
  CONTROL_WAIT_RELOAD, // wait until the next reload ends
  CONTROL_WAIT_LOG,    // advance frames until the game writes a line with text
  CONTROL_INSPECT,     // the children of a node of the value tree (Sys.Inspect)
  CONTROL_QUIT,        // end as closing the window does
} ControlCmdKind;

typedef struct ControlCmd {
  ControlCmdKind kind;
  // RUN: frames to advance. WAIT_LOG: at most this many
  int32_t frames;
  // RUN: the PNG of the last frame (NULL for none)
  char *capture;
  // WAIT_LOG: the text the line contains
  char *text;
  // WAIT_RELOAD: seconds to wait at most (0 for no limit)
  double timeout;
  // INSPECT
  char *path;
  int32_t offset, count;
  // INPUT: in order, and the devices after them
  InputEvent *events;
  int32_t nevents;
  Control devices;
} ControlCmd;

// Parses one line against the devices as they are, and changes nothing: an
// INPUT command carries the devices after its events, for the player to take
// with the events once it accepts the command. On success out is to be freed
// with control_cmd_free; otherwise error says why.
bool control_parse(const Control *c, const char *line, size_t len,
                   ControlCmd *out, char *error, size_t cap);
void control_cmd_free(ControlCmd *cmd);

// A line to send back, built in pieces. len 0 after a failed allocation (the
// line is dropped).
typedef struct ControlLine {
  char *p;
  size_t len, cap;
  bool failed;
} ControlLine;

void control_line_reset(ControlLine *l);
void control_line_free(ControlLine *l);
void control_line_printf(ControlLine *l, const char *fmt, ...);
// A JSON string with the quotes. Bytes that are not UTF-8 become U+FFFD.
void control_line_string(ControlLine *l, const char *s, size_t len);
// {"ok":false,"error":...,"frame":frame}
void control_line_error(ControlLine *l, int64_t frame, const char *fmt, ...);
