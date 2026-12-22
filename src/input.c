#include "input.h"
#include <SDL3/SDL_keyboard.h>
#include <SDL3/SDL_mouse.h>
#include <ctype.h>
#include <stdlib.h>
#include <string.h>

_Static_assert(SDL_GAMEPAD_BUTTON_COUNT <= 32,
               "gamepad buttons are kept in a uint32_t bit mask");

static bool pad_valid(const InputEvent *e) {
  return e->slot >= 0 && e->slot < LUB_GAMEPAD_SLOTS;
}

static uint32_t pad_bit(const InputEvent *e) {
  return e->code >= 0 && e->code < SDL_GAMEPAD_BUTTON_COUNT
             ? UINT32_C(1) << e->code
             : 0;
}

void input_fold(InputState *in, const InputEvent *e) {
  bool key = e->code >= 0 && e->code < SDL_SCANCODE_COUNT;
  switch (e->kind) {
  case INPUT_KEY_DOWN:
    if (!key)
      return;
    if (!e->repeat)
      in->key_pressed[e->code] = true;
    in->keys[e->code] = true;
    return;
  case INPUT_KEY_UP:
    if (!key)
      return;
    in->key_released[e->code] = true;
    in->keys[e->code] = false;
    return;
  case INPUT_MOUSE_DOWN:
    in->mouse_buttons |= input_mouse_bit(e->code);
    in->mouse_pressed_mask |= input_mouse_bit(e->code);
    in->mouse_x = e->x;
    in->mouse_y = e->y;
    return;
  case INPUT_MOUSE_UP:
    in->mouse_buttons &= ~input_mouse_bit(e->code);
    in->mouse_released_mask |= input_mouse_bit(e->code);
    in->mouse_x = e->x;
    in->mouse_y = e->y;
    return;
  case INPUT_MOUSE_MOVE:
    in->mouse_x = e->x;
    in->mouse_y = e->y;
    in->mouse_rel_x += e->dx;
    in->mouse_rel_y += e->dy;
    return;
  case INPUT_MOUSE_WHEEL:
    in->mouse_wheel_x += e->dx;
    in->mouse_wheel_y += e->dy;
    return;
  case INPUT_PAD_ADDED:
    if (!pad_valid(e))
      return;
    in->pad_connected[e->slot] = true;
    in->pad_down[e->slot] = 0;
    memset(in->pad_axes[e->slot], 0, sizeof(in->pad_axes[e->slot]));
    return;
  case INPUT_PAD_REMOVED:
    // Buttons held when the pad goes away are released in that frame
    if (!pad_valid(e))
      return;
    in->pad_released[e->slot] |= in->pad_down[e->slot];
    in->pad_down[e->slot] = 0;
    in->pad_connected[e->slot] = false;
    memset(in->pad_axes[e->slot], 0, sizeof(in->pad_axes[e->slot]));
    return;
  case INPUT_PAD_DOWN:
    if (!pad_valid(e) || !in->pad_connected[e->slot])
      return;
    in->pad_down[e->slot] |= pad_bit(e);
    in->pad_pressed[e->slot] |= pad_bit(e);
    return;
  case INPUT_PAD_UP:
    if (!pad_valid(e) || !in->pad_connected[e->slot])
      return;
    in->pad_down[e->slot] &= ~pad_bit(e);
    in->pad_released[e->slot] |= pad_bit(e);
    return;
  case INPUT_PAD_AXIS:
    if (!pad_valid(e) || !in->pad_connected[e->slot] || e->code < 0 ||
        e->code >= SDL_GAMEPAD_AXIS_COUNT)
      return;
    in->pad_axes[e->slot][e->code] = e->x;
    return;
  case INPUT_FOCUS_GAINED:
    in->focused = true;
    return;
  case INPUT_FOCUS_LOST:
    in->focused = false;
    return;
  }
}

void input_frame_clear(InputState *in) {
  memset(in->key_pressed, 0, sizeof(in->key_pressed));
  memset(in->key_released, 0, sizeof(in->key_released));
  in->mouse_pressed_mask = 0;
  in->mouse_released_mask = 0;
  in->mouse_rel_x = 0.0f;
  in->mouse_rel_y = 0.0f;
  in->mouse_wheel_x = 0.0f;
  in->mouse_wheel_y = 0.0f;
  memset(in->pad_pressed, 0, sizeof(in->pad_pressed));
  memset(in->pad_released, 0, sizeof(in->pad_released));
}

// Key and MouseButton have the numbers of SDL.
_Static_assert((int)LUB_KEY_A == (int)SDL_SCANCODE_A &&
                   (int)LUB_KEY_RIGHT_SUPER == (int)SDL_SCANCODE_RGUI,
               "Key follows SDL_Scancode");
_Static_assert((int)LUB_MOUSE_BUTTON_X2 == SDL_BUTTON_X2,
               "MouseButton follows SDL");

bool input_event(const InputEvent *e, LubInputEvent *out) {
  memset(out, 0, sizeof(*out));
  LubVec2 at = {e->x, e->y}, moved = {e->dx, e->dy};
  switch (e->kind) {
  case INPUT_KEY_DOWN:
    out->which = LUB_INPUT_EVENT_KEY_DOWN_EVENT;
    out->of.key_down_event =
        (LubKeyDownEvent){(LubKey)e->code, e->mods, e->typed, e->plain};
    return true;
  case INPUT_KEY_UP:
    out->which = LUB_INPUT_EVENT_KEY_UP_EVENT;
    out->of.key_up_event =
        (LubKeyUpEvent){(LubKey)e->code, e->mods, e->typed, e->plain};
    return true;
  case INPUT_MOUSE_DOWN:
    out->which = LUB_INPUT_EVENT_MOUSE_DOWN_EVENT;
    out->of.mouse_down_event = (LubMouseDownEvent){(LubMouseButton)e->code, at};
    return true;
  case INPUT_MOUSE_UP:
    out->which = LUB_INPUT_EVENT_MOUSE_UP_EVENT;
    out->of.mouse_up_event = (LubMouseUpEvent){(LubMouseButton)e->code, at};
    return true;
  case INPUT_MOUSE_MOVE:
    out->which = LUB_INPUT_EVENT_MOUSE_MOVE_EVENT;
    out->of.mouse_move_event = (LubMouseMoveEvent){at, moved};
    return true;
  case INPUT_MOUSE_WHEEL:
    out->which = LUB_INPUT_EVENT_MOUSE_WHEEL_EVENT;
    out->of.mouse_wheel_event = (LubMouseWheelEvent){moved};
    return true;
  default:
    return false;
  }
}

SDL_Scancode input_scancode(const char *name, size_t len) {
  if (!name || len == 0)
    return SDL_SCANCODE_UNKNOWN;
  char key[32];
  size_t n = len < sizeof(key) - 1 ? len : sizeof(key) - 1;
  for (size_t i = 0; i < n; ++i)
    key[i] = (char)tolower((unsigned char)name[i]);
  key[n] = '\0';

  if (n == 1) {
    if (key[0] >= 'a' && key[0] <= 'z')
      return (SDL_Scancode)(SDL_SCANCODE_A + (key[0] - 'a'));
    if (key[0] >= '1' && key[0] <= '9')
      return (SDL_Scancode)(SDL_SCANCODE_1 + (key[0] - '1'));
    if (key[0] == '0')
      return SDL_SCANCODE_0;
  }
  if (strcmp(key, "left") == 0 || strcmp(key, "arrowleft") == 0)
    return SDL_SCANCODE_LEFT;
  if (strcmp(key, "right") == 0 || strcmp(key, "arrowright") == 0)
    return SDL_SCANCODE_RIGHT;
  if (strcmp(key, "up") == 0 || strcmp(key, "arrowup") == 0)
    return SDL_SCANCODE_UP;
  if (strcmp(key, "down") == 0 || strcmp(key, "arrowdown") == 0)
    return SDL_SCANCODE_DOWN;
  if (strcmp(key, "space") == 0 || strcmp(key, "spacebar") == 0)
    return SDL_SCANCODE_SPACE;
  if (strcmp(key, "enter") == 0 || strcmp(key, "return") == 0)
    return SDL_SCANCODE_RETURN;
  if (strcmp(key, "escape") == 0 || strcmp(key, "esc") == 0)
    return SDL_SCANCODE_ESCAPE;
  if (strcmp(key, "tab") == 0)
    return SDL_SCANCODE_TAB;
  if (strcmp(key, "backspace") == 0)
    return SDL_SCANCODE_BACKSPACE;
  if (key[0] == 'f' && n >= 2 && n <= 3) {
    int fn = atoi(key + 1);
    if (fn >= 1 && fn <= 12)
      return (SDL_Scancode)(SDL_SCANCODE_F1 + (fn - 1));
  }
  // SDL's scancode names are a fixed table (they do not follow the layout)
  return SDL_GetScancodeFromName(key);
}

int32_t input_us_mod(SDL_Scancode key) {
  switch (key) {
  case SDL_SCANCODE_LSHIFT:
  case SDL_SCANCODE_RSHIFT:
    return INPUT_MOD_SHIFT;
  case SDL_SCANCODE_LCTRL:
  case SDL_SCANCODE_RCTRL:
    return INPUT_MOD_CTRL;
  case SDL_SCANCODE_LALT:
  case SDL_SCANCODE_RALT:
    return INPUT_MOD_ALT;
  default:
    return 0;
  }
}

// The keys that type a character on the US layout, from SDL_SCANCODE_1, with
// and without Shift. Letters are separate.
static const struct {
  SDL_Scancode key;
  char plain, shifted;
} us_keys[] = {
    {SDL_SCANCODE_1, '1', '!'},
    {SDL_SCANCODE_2, '2', '@'},
    {SDL_SCANCODE_3, '3', '#'},
    {SDL_SCANCODE_4, '4', '$'},
    {SDL_SCANCODE_5, '5', '%'},
    {SDL_SCANCODE_6, '6', '^'},
    {SDL_SCANCODE_7, '7', '&'},
    {SDL_SCANCODE_8, '8', '*'},
    {SDL_SCANCODE_9, '9', '('},
    {SDL_SCANCODE_0, '0', ')'},
    {SDL_SCANCODE_SPACE, ' ', ' '},
    {SDL_SCANCODE_MINUS, '-', '_'},
    {SDL_SCANCODE_EQUALS, '=', '+'},
    {SDL_SCANCODE_LEFTBRACKET, '[', '{'},
    {SDL_SCANCODE_RIGHTBRACKET, ']', '}'},
    {SDL_SCANCODE_BACKSLASH, '\\', '|'},
    {SDL_SCANCODE_SEMICOLON, ';', ':'},
    {SDL_SCANCODE_APOSTROPHE, '\'', '"'},
    {SDL_SCANCODE_GRAVE, '`', '~'},
    {SDL_SCANCODE_COMMA, ',', '<'},
    {SDL_SCANCODE_PERIOD, '.', '>'},
    {SDL_SCANCODE_SLASH, '/', '?'},
};

int32_t input_us_char(SDL_Scancode key, bool shift) {
  if (key >= SDL_SCANCODE_A && key <= SDL_SCANCODE_Z)
    return (shift ? 'A' : 'a') + (int32_t)(key - SDL_SCANCODE_A);
  for (size_t i = 0; i < SDL_arraysize(us_keys); i++)
    if (us_keys[i].key == key)
      return shift ? us_keys[i].shifted : us_keys[i].plain;
  return 0;
}

bool input_us_key(int32_t c, SDL_Scancode *key, bool *shift) {
  if (c >= 'a' && c <= 'z') {
    *key = (SDL_Scancode)(SDL_SCANCODE_A + (c - 'a'));
    *shift = false;
    return true;
  }
  if (c >= 'A' && c <= 'Z') {
    *key = (SDL_Scancode)(SDL_SCANCODE_A + (c - 'A'));
    *shift = true;
    return true;
  }
  for (size_t i = 0; i < SDL_arraysize(us_keys); i++) {
    if (us_keys[i].plain == c || us_keys[i].shifted == c) {
      *key = us_keys[i].key;
      *shift = us_keys[i].plain != c;
      return true;
    }
  }
  return false;
}
