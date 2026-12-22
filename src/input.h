#pragma once
// Input for one frame. Input.* reads only this (it does not read SDL directly),
// so that an app opened with App.Step can be shown the input the opener
// selected, or input replayed from a recording.
// InputState is a fold over InputEvents: every change to it goes through
// input_fold. The events come from the OS (SDL events, src/host_api.c) or from
// the program that drives lub with --control (src/control.c); both reach the
// game the same way (the fold, and the list of Input.Events).
#include "lub/lub_api.h"
#include <SDL3/SDL_gamepad.h>
#include <SDL3/SDL_scancode.h>
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

// Number of players for Input.Gamepad* (0..3).
#define LUB_GAMEPAD_SLOTS 4

// KeyMods
#define INPUT_MOD_SHIFT 1
#define INPUT_MOD_CTRL 2
#define INPUT_MOD_ALT 4

typedef struct InputState {
  // Whether currently held
  bool keys[SDL_SCANCODE_COUNT];
  // Press / release edges. Cleared after Frame (keys pressed and released
  // within a frame are also visible)
  bool key_pressed[SDL_SCANCODE_COUNT];
  bool key_released[SDL_SCANCODE_COUNT];
  uint32_t mouse_buttons;
  uint32_t mouse_pressed_mask;
  uint32_t mouse_released_mask;
  // Position from the top-left of the main target (framebuffer px)
  float mouse_x, mouse_y;
  // Total motion in the frame (framebuffer px), and total wheel (SDL units. +y
  // is away from the user)
  float mouse_rel_x, mouse_rel_y;
  float mouse_wheel_x, mouse_wheel_y;
  // Per gamepad slot. Axes are Input.GamepadAxis values (sticks -1..1, triggers
  // 0..1)
  bool pad_connected[LUB_GAMEPAD_SLOTS];
  float pad_axes[LUB_GAMEPAD_SLOTS][SDL_GAMEPAD_AXIS_COUNT];
  uint32_t pad_down[LUB_GAMEPAD_SLOTS];
  uint32_t pad_pressed[LUB_GAMEPAD_SLOTS];
  uint32_t pad_released[LUB_GAMEPAD_SLOTS];
  // Whether the window has the input focus
  bool focused;
} InputState;

typedef enum InputEventKind {
  INPUT_KEY_DOWN,
  INPUT_KEY_UP,
  INPUT_MOUSE_DOWN,
  INPUT_MOUSE_UP,
  INPUT_MOUSE_MOVE,
  INPUT_MOUSE_WHEEL,
  INPUT_PAD_ADDED,
  INPUT_PAD_REMOVED,
  INPUT_PAD_DOWN,
  INPUT_PAD_UP,
  INPUT_PAD_AXIS,
  INPUT_FOCUS_GAINED,
  INPUT_FOCUS_LOST,
} InputEventKind;

// One change of the input devices.
typedef struct InputEvent {
  InputEventKind kind;
  // KEY_*: scancode. MOUSE_DOWN / UP: button (1 = left). PAD_DOWN / UP:
  // PadButton. PAD_AXIS: PadAxis
  int32_t code;
  // PAD_*: gamepad slot
  int32_t slot;
  // KEY_DOWN: a repeat of a held key (no press edge)
  bool repeat;
  // Modifier keys held after this event (INPUT_MOD_*), and for KEY_* the
  // characters the key types with them and without them (0 if none).
  // They depend on the keyboard layout, so the source of the event fills them.
  int32_t mods, typed, plain;
  // MOUSE_*: position (main target px). MOUSE_MOVE: motion in dx, dy.
  // MOUSE_WHEEL: wheel in dx, dy. PAD_AXIS: the value in x
  float x, y, dx, dy;
} InputEvent;

// Mask bit for a mouse button (1 = left). 0 if out of range
static inline uint32_t input_mouse_bit(int button) {
  return button >= 1 && button <= 32 ? UINT32_C(1) << (button - 1) : 0;
}

// Applies one event to the state.
void input_fold(InputState *in, const InputEvent *e);
// Clears the press / release edges and the motion and wheel totals (after
// Frame).
void input_frame_clear(InputState *in);
// The event as Input.Events gives it. false for one that it does not give (the
// gamepad and the focus).
bool input_event(const InputEvent *e, LubInputEvent *out);

// The scancode for a key name of --control (case is ignored).
// SDL_SCANCODE_UNKNOWN if there is no such key.
SDL_Scancode input_scancode(const char *name, size_t len);

// The fixed layout of --control (US QWERTY), which does not depend on the
// settings of the OS.
// The INPUT_MOD_* bit a modifier key sets (0 for other keys).
int32_t input_us_mod(SDL_Scancode key);
// The character the key types (0 if none). Only Shift changes it.
int32_t input_us_char(SDL_Scancode key, bool shift);
// The key, and whether Shift is held, that type the character c. false if no
// key types it.
bool input_us_key(int32_t c, SDL_Scancode *key, bool *shift);
