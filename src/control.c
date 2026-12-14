#include "control.h"
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// The length of the UTF-8 sequence at p, with its code point, or 0 if the bytes
// there are not one (an overlong form, a surrogate, past U+10FFFF, cut short)
static int utf8_next(const unsigned char *p, const unsigned char *end,
                     uint32_t *out) {
  unsigned char b = *p;
  if (b < 0x80) {
    *out = b;
    return 1;
  }
  int n = (b & 0xE0) == 0xC0   ? 2
          : (b & 0xF0) == 0xE0 ? 3
          : (b & 0xF8) == 0xF0 ? 4
                               : 0;
  if (!n || end - p < n)
    return 0;
  uint32_t c = b & (0x7Fu >> n);
  for (int i = 1; i < n; i++) {
    if ((p[i] & 0xC0) != 0x80)
      return 0;
    c = (c << 6) | (p[i] & 0x3Fu);
  }
  static const uint32_t least[] = {0, 0, 0x80, 0x800, 0x10000};
  if (c < least[n] || c > 0x10FFFF || (c >= 0xD800 && c <= 0xDFFF))
    return 0;
  *out = c;
  return n;
}

// ---- Reading a line: one flat JSON object ----

typedef enum { J_STRING, J_NUMBER, J_BOOL, J_NULL } JType;

typedef struct JField {
  char key[32];
  JType type;
  char *s; // J_STRING: decoded UTF-8 with no NUL but the terminating one
  size_t slen;
  double n;
  bool b;
  bool used;
} JField;

#define MAX_FIELDS 16

typedef struct JObj {
  JField f[MAX_FIELDS];
  int n;
} JObj;

typedef struct Reader {
  const char *p, *end;
  char *error;
  size_t cap;
} Reader;

static bool fail(Reader *r, const char *fmt, ...) {
  va_list ap;
  va_start(ap, fmt);
  vsnprintf(r->error, r->cap, fmt, ap);
  va_end(ap);
  return false;
}

static void skip_ws(Reader *r) {
  while (r->p < r->end &&
         (*r->p == ' ' || *r->p == '\t' || *r->p == '\r' || *r->p == '\n'))
    r->p++;
}

static void put_utf8(char *out, size_t *n, uint32_t c) {
  if (c < 0x80) {
    out[(*n)++] = (char)c;
  } else if (c < 0x800) {
    out[(*n)++] = (char)(0xC0 | (c >> 6));
    out[(*n)++] = (char)(0x80 | (c & 0x3F));
  } else if (c < 0x10000) {
    out[(*n)++] = (char)(0xE0 | (c >> 12));
    out[(*n)++] = (char)(0x80 | ((c >> 6) & 0x3F));
    out[(*n)++] = (char)(0x80 | (c & 0x3F));
  } else {
    out[(*n)++] = (char)(0xF0 | (c >> 18));
    out[(*n)++] = (char)(0x80 | ((c >> 12) & 0x3F));
    out[(*n)++] = (char)(0x80 | ((c >> 6) & 0x3F));
    out[(*n)++] = (char)(0x80 | (c & 0x3F));
  }
}

static bool hex4(Reader *r, uint32_t *out) {
  if (r->end - r->p < 4)
    return fail(r, "a \\u escape needs 4 hex digits");
  uint32_t v = 0;
  for (int i = 0; i < 4; i++) {
    char ch = *r->p++;
    v <<= 4;
    if (ch >= '0' && ch <= '9')
      v |= (uint32_t)(ch - '0');
    else if (ch >= 'a' && ch <= 'f')
      v |= (uint32_t)(ch - 'a' + 10);
    else if (ch >= 'A' && ch <= 'F')
      v |= (uint32_t)(ch - 'A' + 10);
    else
      return fail(r, "a \\u escape needs 4 hex digits");
  }
  *out = v;
  return true;
}

// A string at r->p (on the opening quote). The decoded text is never longer
// than the source, so it is decoded into a buffer of the source's size.
static bool read_string(Reader *r, char **out, size_t *len) {
  r->p++;
  char *buf = (char *)malloc((size_t)(r->end - r->p) + 1);
  if (!buf)
    return fail(r, "out of memory");
  size_t n = 0;
  for (;;) {
    if (r->p >= r->end) {
      free(buf);
      return fail(r, "a string is not closed");
    }
    unsigned char ch = (unsigned char)*r->p++;
    if (ch == '"')
      break;
    if (ch < 0x20) {
      free(buf);
      return fail(r, "a control character in a string");
    }
    if (ch != '\\') {
      buf[n++] = (char)ch;
      continue;
    }
    if (r->p >= r->end) {
      free(buf);
      return fail(r, "a string is not closed");
    }
    char esc = *r->p++;
    uint32_t c = 0;
    switch (esc) {
    case '"':
    case '\\':
    case '/':
      buf[n++] = esc;
      continue;
    case 'b':
      buf[n++] = '\b';
      continue;
    case 'f':
      buf[n++] = '\f';
      continue;
    case 'n':
      buf[n++] = '\n';
      continue;
    case 'r':
      buf[n++] = '\r';
      continue;
    case 't':
      buf[n++] = '\t';
      continue;
    case 'u':
      if (!hex4(r, &c)) {
        free(buf);
        return false;
      }
      if (c >= 0xD800 && c <= 0xDBFF) {
        uint32_t low = 0;
        if (r->end - r->p < 2 || r->p[0] != '\\' || r->p[1] != 'u') {
          free(buf);
          return fail(r, "a lone surrogate in a \\u escape");
        }
        r->p += 2;
        if (!hex4(r, &low) || low < 0xDC00 || low > 0xDFFF) {
          free(buf);
          return fail(r, "a lone surrogate in a \\u escape");
        }
        c = 0x10000 + ((c - 0xD800) << 10) + (low - 0xDC00);
      } else if (c >= 0xDC00 && c <= 0xDFFF) {
        free(buf);
        return fail(r, "a lone surrogate in a \\u escape");
      } else if (c == 0) {
        // Names, paths and texts go on as C strings, which would end at it and
        // take the rest of the string for something it is not
        free(buf);
        return fail(r, "a string with U+0000");
      }
      put_utf8(buf, &n, c);
      continue;
    default:
      free(buf);
      return fail(r, "an unknown escape \\%c", esc);
    }
  }
  buf[n] = '\0';
  *out = buf;
  *len = n;
  return true;
}

static bool read_number(Reader *r, double *out) {
  const char *start = r->p;
  if (r->p < r->end && *r->p == '-')
    r->p++;
  while (r->p < r->end &&
         ((*r->p >= '0' && *r->p <= '9') || *r->p == '.' || *r->p == 'e' ||
          *r->p == 'E' || *r->p == '+' || *r->p == '-'))
    r->p++;
  char tmp[64];
  size_t n = (size_t)(r->p - start);
  if (n == 0 || n >= sizeof(tmp))
    return fail(r, "a value is not JSON");
  memcpy(tmp, start, n);
  tmp[n] = '\0';
  char *end = NULL;
  *out = strtod(tmp, &end);
  if (end != tmp + n || !isfinite(*out))
    return fail(r, "%s is not a number", tmp);
  return true;
}

static bool word(Reader *r, const char *w) {
  size_t n = strlen(w);
  if ((size_t)(r->end - r->p) < n || memcmp(r->p, w, n) != 0)
    return false;
  r->p += n;
  return true;
}

static void obj_free(JObj *o) {
  for (int i = 0; i < o->n; i++)
    free(o->f[i].s);
  o->n = 0;
}

static bool read_object(Reader *r, JObj *o) {
  o->n = 0;
  skip_ws(r);
  if (r->p >= r->end || *r->p != '{')
    return fail(r, "a command is one JSON object on one line");
  r->p++;
  skip_ws(r);
  if (r->p < r->end && *r->p == '}') {
    r->p++;
  } else {
    for (;;) {
      skip_ws(r);
      if (r->p >= r->end || *r->p != '"')
        return fail(r, "a field name is a string");
      char *key = NULL;
      size_t klen = 0;
      if (!read_string(r, &key, &klen))
        return false;
      if (o->n == MAX_FIELDS || klen >= sizeof(o->f[0].key)) {
        free(key);
        return fail(r, "too many fields, or a field name too long");
      }
      for (int i = 0; i < o->n; i++)
        if (!strcmp(o->f[i].key, key)) {
          fail(r, "the field \"%s\" appears twice", key);
          free(key);
          return false;
        }
      JField *f = &o->f[o->n++];
      memset(f, 0, sizeof(*f));
      memcpy(f->key, key, klen + 1);
      free(key);
      skip_ws(r);
      if (r->p >= r->end || *r->p != ':')
        return fail(r, "a ':' is missing after \"%s\"", f->key);
      r->p++;
      skip_ws(r);
      if (r->p >= r->end)
        return fail(r, "the value of \"%s\" is missing", f->key);
      if (*r->p == '"') {
        f->type = J_STRING;
        if (!read_string(r, &f->s, &f->slen))
          return false;
      } else if (word(r, "true")) {
        f->type = J_BOOL;
        f->b = true;
      } else if (word(r, "false")) {
        f->type = J_BOOL;
      } else if (word(r, "null")) {
        f->type = J_NULL;
      } else if (*r->p == '-' || (*r->p >= '0' && *r->p <= '9')) {
        f->type = J_NUMBER;
        if (!read_number(r, &f->n))
          return false;
      } else {
        return fail(r,
                    "the value of \"%s\" is not a string, number, true, "
                    "false or null",
                    f->key);
      }
      skip_ws(r);
      if (r->p < r->end && *r->p == ',') {
        r->p++;
        continue;
      }
      if (r->p < r->end && *r->p == '}') {
        r->p++;
        break;
      }
      return fail(r, "a ',' or '}' is missing after \"%s\"", f->key);
    }
  }
  skip_ws(r);
  if (r->p != r->end)
    return fail(r, "text after the object");
  return true;
}

static JField *field(JObj *o, const char *key) {
  for (int i = 0; i < o->n; i++)
    if (!strcmp(o->f[i].key, key)) {
      o->f[i].used = true;
      return &o->f[i];
    }
  return NULL;
}

static bool has(JObj *o, const char *key) {
  for (int i = 0; i < o->n; i++)
    if (!strcmp(o->f[i].key, key))
      return true;
  return false;
}

static bool get_string(Reader *r, JObj *o, const char *key, bool required,
                       JField **out) {
  JField *f = field(o, key);
  *out = NULL;
  if (!f)
    return !required || fail(r, "\"%s\" is missing", key);
  if (f->type != J_STRING)
    return fail(r, "\"%s\" is a string", key);
  *out = f;
  return true;
}

static bool get_bool(Reader *r, JObj *o, const char *key, bool *out) {
  JField *f = field(o, key);
  if (!f)
    return fail(r, "\"%s\" is missing", key);
  if (f->type != J_BOOL)
    return fail(r, "\"%s\" is true or false", key);
  *out = f->b;
  return true;
}

static bool get_number(Reader *r, JObj *o, const char *key, bool required,
                       double *out) {
  JField *f = field(o, key);
  if (!f)
    return !required || fail(r, "\"%s\" is missing", key);
  if (f->type != J_NUMBER)
    return fail(r, "\"%s\" is a number", key);
  *out = f->n;
  return true;
}

// An integer in [lo, hi]
static bool get_int(Reader *r, JObj *o, const char *key, bool required,
                    int32_t lo, int32_t hi, int32_t *out) {
  double v = 0;
  if (!get_number(r, o, key, required, &v))
    return false;
  if (!has(o, key))
    return true;
  if (v != floor(v) || v < lo || v > hi)
    return fail(r, "\"%s\" is an integer from %d to %d", key, (int)lo, (int)hi);
  *out = (int32_t)v;
  return true;
}

// ---- Input events of the virtual devices ----

static int32_t held_mods(const Control *c) {
  int32_t mods = 0;
  static const SDL_Scancode mod_keys[] = {
      SDL_SCANCODE_LSHIFT, SDL_SCANCODE_RSHIFT, SDL_SCANCODE_LCTRL,
      SDL_SCANCODE_RCTRL,  SDL_SCANCODE_LALT,   SDL_SCANCODE_RALT};
  for (size_t i = 0; i < sizeof(mod_keys) / sizeof(mod_keys[0]); i++)
    if (c->keys[mod_keys[i]])
      mods |= input_us_mod(mod_keys[i]);
  return mods;
}

typedef struct Events {
  InputEvent *v;
  int32_t n, cap;
} Events;

static InputEvent *push(Reader *r, Events *ev, Control *c,
                        InputEventKind kind) {
  if (ev->n == ev->cap) {
    int32_t cap = ev->cap ? ev->cap * 2 : 8;
    InputEvent *g = (InputEvent *)realloc(ev->v, (size_t)cap * sizeof(*g));
    if (!g) {
      fail(r, "out of memory");
      return NULL;
    }
    ev->v = g;
    ev->cap = cap;
  }
  InputEvent *e = &ev->v[ev->n++];
  memset(e, 0, sizeof(*e));
  e->kind = kind;
  e->x = c->mouse_x;
  e->y = c->mouse_y;
  return e;
}

// A key goes down or up on the devices, and the event says what it types
static bool key_event(Reader *r, Events *ev, Control *c, SDL_Scancode key,
                      bool down) {
  InputEvent *e = push(r, ev, c, down ? INPUT_KEY_DOWN : INPUT_KEY_UP);
  if (!e)
    return false;
  e->code = (int32_t)key;
  e->repeat = down && c->keys[key];
  c->keys[key] = down;
  e->mods = held_mods(c);
  e->typed = input_us_char(key, (e->mods & INPUT_MOD_SHIFT) != 0);
  e->plain = input_us_char(key, false);
  return true;
}

static bool cmd_key(Reader *r, JObj *o, Control *c, Events *ev) {
  JField *name;
  bool down;
  if (!get_string(r, o, "key", true, &name) || !get_bool(r, o, "down", &down))
    return false;
  SDL_Scancode key = input_scancode(name->s, name->slen);
  if (key == SDL_SCANCODE_UNKNOWN)
    return fail(r, "no key is named \"%s\"", name->s);
  if (!down && !c->keys[key])
    return fail(r, "the key \"%s\" is not held", name->s);
  return key_event(r, ev, c, key, down);
}

// Each character is one press and release of its key on the US layout, with
// Shift around it when the character needs it
static bool cmd_text(Reader *r, JObj *o, Control *c, Events *ev) {
  JField *text;
  if (!get_string(r, o, "text", true, &text))
    return false;
  if (held_mods(c))
    return fail(r, "text is typed with no modifier key held");
  const unsigned char *p = (const unsigned char *)text->s;
  const unsigned char *end = p + text->slen;
  while (p < end) {
    uint32_t ch = 0;
    int n = utf8_next(p, end, &ch);
    if (!n)
      return fail(r, "the text is not UTF-8");
    p += n;
    SDL_Scancode key;
    bool shift = false;
    if (ch == '\n')
      key = SDL_SCANCODE_RETURN;
    else if (ch == '\t')
      key = SDL_SCANCODE_TAB;
    else if (!input_us_key((int32_t)ch, &key, &shift))
      return fail(r, "the US layout has no key for U+%04X", (unsigned)ch);
    if (c->keys[key])
      return fail(r, "a key of the text is held");
    if ((shift && !key_event(r, ev, c, SDL_SCANCODE_LSHIFT, true)) ||
        !key_event(r, ev, c, key, true) || !key_event(r, ev, c, key, false) ||
        (shift && !key_event(r, ev, c, SDL_SCANCODE_LSHIFT, false)))
      return false;
  }
  return true;
}

static bool cmd_mouse(Reader *r, JObj *o, Control *c, Events *ev) {
  int groups = (has(o, "x") || has(o, "y")) + has(o, "button") +
               (has(o, "wheel_x") || has(o, "wheel_y"));
  if (groups != 1)
    return fail(r, "mouse takes x and y, or button and down, or wheel_x and "
                   "wheel_y");
  InputEvent *e;
  if (has(o, "button")) {
    int32_t button = 0;
    bool down;
    if (!get_int(r, o, "button", true, 1, 32, &button) ||
        !get_bool(r, o, "down", &down))
      return false;
    if (!(e = push(r, ev, c, down ? INPUT_MOUSE_DOWN : INPUT_MOUSE_UP)))
      return false;
    e->code = button;
  } else if (has(o, "x") || has(o, "y")) {
    double x = 0, y = 0;
    if (!get_number(r, o, "x", true, &x) || !get_number(r, o, "y", true, &y))
      return false;
    if (!(e = push(r, ev, c, INPUT_MOUSE_MOVE)))
      return false;
    e->x = (float)x;
    e->y = (float)y;
    e->dx = e->x - c->mouse_x;
    e->dy = e->y - c->mouse_y;
    c->mouse_x = e->x;
    c->mouse_y = e->y;
  } else {
    double wx = 0, wy = 0;
    if (!get_number(r, o, "wheel_x", false, &wx) ||
        !get_number(r, o, "wheel_y", false, &wy))
      return false;
    if (!(e = push(r, ev, c, INPUT_MOUSE_WHEEL)))
      return false;
    e->dx = (float)wx;
    e->dy = (float)wy;
  }
  e->mods = held_mods(c);
  return true;
}

// Names of Input.PadButton and Input.PadAxis, by value
static const char *const pad_buttons[] = {
    "South",         "East",   "West",      "North",      "Back",
    "Guide",         "Start",  "LeftStick", "RightStick", "LeftShoulder",
    "RightShoulder", "DpadUp", "DpadDown",  "DpadLeft",   "DpadRight"};
static const char *const pad_axes[] = {"LeftX",  "LeftY",       "RightX",
                                       "RightY", "LeftTrigger", "RightTrigger"};

static int32_t find_name(const char *const *names, size_t n, const char *s) {
  for (size_t i = 0; i < n; i++)
    if (!strcmp(names[i], s))
      return (int32_t)i;
  return -1;
}

static bool cmd_pad(Reader *r, JObj *o, Control *c, Events *ev) {
  int32_t slot = 0;
  if (!get_int(r, o, "slot", true, 0, LUB_GAMEPAD_SLOTS - 1, &slot))
    return false;
  int groups = has(o, "connected") + has(o, "button") + has(o, "axis");
  if (groups != 1)
    return fail(r, "pad takes connected, or button and down, or axis and "
                   "value");
  InputEvent *e;
  if (has(o, "connected")) {
    bool connected;
    if (!get_bool(r, o, "connected", &connected))
      return false;
    if (connected == c->pads[slot])
      return fail(r, "the pad in slot %d is already %s", (int)slot,
                  connected ? "connected" : "disconnected");
    if (!(e = push(r, ev, c, connected ? INPUT_PAD_ADDED : INPUT_PAD_REMOVED)))
      return false;
    c->pads[slot] = connected;
  } else {
    if (!c->pads[slot])
      return fail(r, "no pad is connected in slot %d", (int)slot);
    JField *name;
    if (has(o, "button")) {
      bool down;
      if (!get_string(r, o, "button", true, &name) ||
          !get_bool(r, o, "down", &down))
        return false;
      int32_t button = find_name(
          pad_buttons, sizeof(pad_buttons) / sizeof(pad_buttons[0]), name->s);
      if (button < 0)
        return fail(r, "no PadButton is named \"%s\"", name->s);
      if (!(e = push(r, ev, c, down ? INPUT_PAD_DOWN : INPUT_PAD_UP)))
        return false;
      e->code = button;
    } else {
      double value = 0;
      if (!get_string(r, o, "axis", true, &name) ||
          !get_number(r, o, "value", true, &value))
        return false;
      int32_t axis =
          find_name(pad_axes, sizeof(pad_axes) / sizeof(pad_axes[0]), name->s);
      if (axis < 0)
        return fail(r, "no PadAxis is named \"%s\"", name->s);
      bool trigger = axis == SDL_GAMEPAD_AXIS_LEFT_TRIGGER ||
                     axis == SDL_GAMEPAD_AXIS_RIGHT_TRIGGER;
      if (value < (trigger ? 0.0 : -1.0) || value > 1.0)
        return fail(r, "the value of %s is from %s to 1", name->s,
                    trigger ? "0" : "-1");
      if (!(e = push(r, ev, c, INPUT_PAD_AXIS)))
        return false;
      e->code = axis;
      e->x = (float)value;
    }
  }
  e->slot = slot;
  e->mods = held_mods(c);
  return true;
}

// ---- Commands ----

static char *take(JField *f) {
  char *s = f->s;
  f->s = NULL;
  return s;
}

static bool parse_cmd(Reader *r, JObj *o, const Control *c, ControlCmd *out) {
  JField *cmd;
  if (!get_string(r, o, "cmd", true, &cmd))
    return false;
  JField *s;
  if (!strcmp(cmd->s, "run")) {
    out->kind = CONTROL_RUN;
    if (!get_int(r, o, "frames", true, 1, INT32_MAX, &out->frames) ||
        !get_string(r, o, "capture", false, &s))
      return false;
    if (s && !s->slen)
      return fail(r, "\"capture\" is a path");
    if (s)
      out->capture = take(s);
    return true;
  }
  if (!strcmp(cmd->s, "key") || !strcmp(cmd->s, "text") ||
      !strcmp(cmd->s, "mouse") || !strcmp(cmd->s, "pad")) {
    out->kind = CONTROL_INPUT;
    out->devices = *c;
    Events ev = {0};
    bool ok = !strcmp(cmd->s, "key")     ? cmd_key(r, o, &out->devices, &ev)
              : !strcmp(cmd->s, "text")  ? cmd_text(r, o, &out->devices, &ev)
              : !strcmp(cmd->s, "mouse") ? cmd_mouse(r, o, &out->devices, &ev)
                                         : cmd_pad(r, o, &out->devices, &ev);
    out->events = ev.v;
    out->nevents = ev.n;
    return ok;
  }
  if (!strcmp(cmd->s, "wait")) {
    JField *what;
    if (!get_string(r, o, "for", true, &what))
      return false;
    if (!strcmp(what->s, "reload")) {
      out->kind = CONTROL_WAIT_RELOAD;
      if (!get_number(r, o, "timeout", false, &out->timeout))
        return false;
      if (out->timeout < 0)
        return fail(r, "\"timeout\" is seconds (0 or more)");
      return true;
    }
    if (!strcmp(what->s, "log")) {
      out->kind = CONTROL_WAIT_LOG;
      if (!get_string(r, o, "text", true, &s) ||
          !get_int(r, o, "frames", true, 1, INT32_MAX, &out->frames))
        return false;
      if (!s->slen)
        return fail(r, "\"text\" is not empty");
      out->text = take(s);
      return true;
    }
    return fail(r, "wait is for \"reload\" or \"log\"");
  }
  if (!strcmp(cmd->s, "inspect")) {
    out->kind = CONTROL_INSPECT;
    out->count = 4096;
    if (!get_string(r, o, "path", true, &s) ||
        !get_int(r, o, "offset", false, 0, INT32_MAX, &out->offset) ||
        !get_int(r, o, "count", false, 1, 4096, &out->count))
      return false;
    out->path = take(s);
    return true;
  }
  if (!strcmp(cmd->s, "quit")) {
    out->kind = CONTROL_QUIT;
    return true;
  }
  return fail(r, "no command is named \"%s\"", cmd->s);
}

bool control_parse(const Control *c, const char *line, size_t len,
                   ControlCmd *out, char *error, size_t cap) {
  memset(out, 0, sizeof(*out));
  Reader r = {line, line + len, error, cap};
  JObj o;
  bool ok = read_object(&r, &o) && parse_cmd(&r, &o, c, out);
  for (int i = 0; ok && i < o.n; i++)
    if (!o.f[i].used)
      ok = fail(&r, "the field \"%s\" is not one this command takes",
                o.f[i].key);
  obj_free(&o);
  if (!ok)
    control_cmd_free(out);
  return ok;
}

void control_cmd_free(ControlCmd *cmd) {
  free(cmd->capture);
  free(cmd->text);
  free(cmd->path);
  free(cmd->events);
  memset(cmd, 0, sizeof(*cmd));
}

// ---- Writing a line ----

static void reserve(ControlLine *l, size_t more) {
  if (l->failed || l->len + more + 1 <= l->cap)
    return;
  size_t cap = l->cap ? l->cap : 256;
  while (cap < l->len + more + 1)
    cap *= 2;
  char *g = (char *)realloc(l->p, cap);
  if (!g) {
    l->failed = true;
    return;
  }
  l->p = g;
  l->cap = cap;
}

void control_line_reset(ControlLine *l) {
  l->len = 0;
  l->failed = false;
  if (l->p)
    l->p[0] = '\0';
}

void control_line_free(ControlLine *l) {
  free(l->p);
  memset(l, 0, sizeof(*l));
}

static void vprint(ControlLine *l, const char *fmt, va_list ap) {
  va_list copy;
  va_copy(copy, ap);
  int n = vsnprintf(NULL, 0, fmt, copy);
  va_end(copy);
  if (n < 0)
    return;
  reserve(l, (size_t)n);
  if (l->failed)
    return;
  vsnprintf(l->p + l->len, l->cap - l->len, fmt, ap);
  l->len += (size_t)n;
}

void control_line_printf(ControlLine *l, const char *fmt, ...) {
  va_list ap;
  va_start(ap, fmt);
  vprint(l, fmt, ap);
  va_end(ap);
}

// Bytes that are not UTF-8 become U+FFFD, so that every line is JSON whatever
// the text came from (a command, the game, the OS)
void control_line_string(ControlLine *l, const char *s, size_t len) {
  // Every byte takes at most 6 ("\u00XX", "\ufffd")
  reserve(l, len * 6 + 2);
  if (l->failed)
    return;
  const unsigned char *p = (const unsigned char *)s, *end = p + len;
  char *o = l->p + l->len;
  *o++ = '"';
  for (size_t i = 0; i < len; i++) {
    unsigned char ch = p[i];
    uint32_t cp;
    int n = ch < 0x80 ? 1 : utf8_next(p + i, end, &cp);
    if (n > 1) {
      memcpy(o, p + i, (size_t)n);
      o += n;
      i += (size_t)n - 1;
    } else if (!n) {
      memcpy(o, "\\ufffd", 6);
      o += 6;
    } else if (ch == '"' || ch == '\\') {
      *o++ = '\\';
      *o++ = (char)ch;
    } else if (ch == '\n') {
      *o++ = '\\';
      *o++ = 'n';
    } else if (ch == '\r') {
      *o++ = '\\';
      *o++ = 'r';
    } else if (ch == '\t') {
      *o++ = '\\';
      *o++ = 't';
    } else if (ch < 0x20 || ch == 0x7F) {
      o += snprintf(o, 7, "\\u%04x", ch);
    } else {
      *o++ = (char)ch;
    }
  }
  *o++ = '"';
  *o = '\0';
  l->len = (size_t)(o - l->p);
}

void control_line_error(ControlLine *l, int64_t frame, const char *fmt, ...) {
  char text[1024];
  va_list ap;
  va_start(ap, fmt);
  vsnprintf(text, sizeof(text), fmt, ap);
  va_end(ap);
  control_line_printf(l, "{\"ok\":false,\"error\":");
  control_line_string(l, text, strlen(text));
  control_line_printf(l, ",\"frame\":%lld}", (long long)frame);
}
