// The host API (include/lub/lub_host.h, src/game_host.h). Every program that
// runs a game goes through it, so this is the only place that knows what a
// frame consists of: the events, dt, begin and end, the last frame.
#include "api_internal.h"
#include "backend.h"
#include "capture.h"
#include "controller.h"
#include "csproj.h"
#include "game_host.h"
#include "gpu_stats.h"
#include "log.h"
#include "path_util.h"
#include "pick.h"
#include "profile.h"
#include "shader_cache.h"
#include "state_dir.h"
#include "ui.h"
#include "watchdog.h"
#if defined(LUB_HAS_OPENXR)
#include "xr.h"
#endif
#include <SDL3/SDL.h>
#ifdef SDL_PLATFORM_ANDROID
#include "android.h"
#endif
#include <stdlib.h>
#include <string.h>
#ifdef __EMSCRIPTEN__
#include <emscripten.h>
#include <emscripten/html5.h>

// EM_JS bodies are JavaScript; keep clang-format away from them (same guard as
// src/host.c).
// clang-format off
// SDL looks at modifier keys only by physical position (code), so on setups where CapsLock is mapped to Ctrl, it does not treat the key ("Control", code "CapsLock")
// as a modifier. Re-dispatch the event with its code fixed from the logical key before SDL sees it.
EM_JS(void, lub_web_fix_modifier_codes, (void), {
  const names = {Control: "Control", Shift: "Shift", Alt: "Alt"};
  const side = (e) => (e.location === 2 ? "Right" : "Left");
  const fixedCode = (e) => {
    if (names[e.key])
      return e.code.startsWith(names[e.key]) ? null : names[e.key] + side(e);
    // The Hankaku/Zenkaku code is Backquote, the same as ` on US layouts, so left as is, SDL would make it a key that types `
    return e.key === "Zenkaku" || e.key === "Hankaku" ? "Lang5" : null;
  };
  const fix = (e) => {
    const code = fixedCode(e);
    if (!code || e.code === code || e.lubFixed)
      return;
    e.stopImmediatePropagation();
    const copy = new KeyboardEvent(e.type, {
      key: e.key, code, location: names[e.key] && e.location === 2 ? 2 : names[e.key] ? 1 : e.location, repeat: e.repeat,
      ctrlKey: e.ctrlKey, shiftKey: e.shiftKey, altKey: e.altKey, metaKey: e.metaKey,
      bubbles: true, cancelable: true,
    });
    copy.lubFixed = true;
    e.target.dispatchEvent(copy);
    if (copy.defaultPrevented)
      e.preventDefault();
  };
  window.addEventListener("keydown", fix, {capture: true});
  window.addEventListener("keyup", fix, {capture: true});
});
// clang-format on
#endif

static int gamepad_slot(Process *proc, SDL_JoystickID id) {
  for (int i = 0; i < LUB_GAMEPAD_SLOTS; ++i)
    if (proc->gamepads[i] && proc->gamepad_ids[i] == id)
      return i;
  return -1;
}

// Put it in the first free slot. The slot, or -1 if every slot is taken.
static int gamepad_add(Process *proc, SDL_JoystickID id) {
  int slot = gamepad_slot(proc, id);
  if (slot >= 0)
    return slot;
  for (int i = 0; i < LUB_GAMEPAD_SLOTS; ++i) {
    if (proc->gamepads[i])
      continue;
    proc->gamepads[i] = SDL_OpenGamepad(id);
    proc->gamepad_ids[i] = id;
    return proc->gamepads[i] ? i : -1;
  }
  return -1;
}

// The slot it was in, or -1 if it had none.
static int gamepad_remove(Process *proc, SDL_JoystickID id) {
  int slot = gamepad_slot(proc, id);
  if (slot < 0)
    return -1;
  SDL_CloseGamepad(proc->gamepads[slot]);
  proc->gamepads[slot] = NULL;
  return slot;
}

// Convert an SDL axis (-32768..32767) to an Input.GamepadAxis value.
// Sticks are divided so the ends are -1 and 1, and triggers (0..32767) become
// 0..1.
static float pad_axis(int axis, int value) {
  if (axis == SDL_GAMEPAD_AXIS_LEFT_TRIGGER ||
      axis == SDL_GAMEPAD_AXIS_RIGHT_TRIGGER)
    return value > 0 ? (float)value / 32767.0f : 0.0f;
  return (float)value / (value < 0 ? 32768.0f : 32767.0f);
}

// Pixels of the picture that fills the window for a unit of window coordinates,
// in which SDL reports the mouse and the safe area. The two directions are
// apart because each side of the picture is rounded to whole pixels.
static void picture_scale(Process *proc, float *sx, float *sy) {
  int ww = 0, wh = 0, w = 0, h = 0;
  process_picture_size(proc, &w, &h);
  bool known = proc->window && SDL_GetWindowSize(proc->window, &ww, &wh) &&
               ww > 0 && wh > 0 && w > 0 && h > 0;
  *sx = known ? (float)w / (float)ww : 1.0f;
  *sy = known ? (float)h / (float)wh : 1.0f;
}

void process_ui_scale(Process *proc, float *sx, float *sy) {
  *sx = *sy = 1.0f;
  // A picture of a fixed size is the same on every machine, with all that is
  // drawn in it
  if (proc->fixed_w <= 0)
    picture_scale(proc, sx, sy);
}

// Maps a point in window coordinates to main image pixels: main = window * s -
// o.
typedef struct WindowToMain {
  float sx, sy, ox, oy;
} WindowToMain;

static WindowToMain window_to_main(Process *proc) {
  WindowToMain m;
  picture_scale(proc, &m.sx, &m.sy);
  int x = 0, y = 0, w = 0, h = 0;
  process_main_rect(proc, &x, &y, &w, &h);
  m.ox = (float)x;
  m.oy = (float)y;
  return m;
}

// SDL takes the first value it reads from an axis as the axis at rest and
// sends no event for it (a trigger or a stick already away from the center, or
// one the browser reports only after it moves). Such values are folded in from
// SDL's axis state before the frame.
static void gamepad_axes_settle(App *app) {
  for (int slot = 0; slot < LUB_GAMEPAD_SLOTS; ++slot) {
    SDL_Gamepad *pad = app->proc->gamepads[slot];
    if (!pad || !app->input.pad_connected[slot])
      continue;
    for (int a = 0; a < SDL_GAMEPAD_AXIS_COUNT; ++a) {
      float value = pad_axis(a, SDL_GetGamepadAxis(pad, (SDL_GamepadAxis)a));
      if (value == app->input.pad_axes[slot][a])
        continue;
      InputEvent moved = {.kind = INPUT_PAD_AXIS, .slot = slot, .code = a};
      moved.x = value;
      input_fold(&app->input, &moved);
    }
  }
}

// The cursor that Input.CaptureMouse hides stays at its place in the window
// (hidden_motion in app.c).
// The window can get smaller than that, and its picture another scale, with no
// event of the mouse.
static void hidden_cursor_settle(App *app) {
  SDL_Window *window = app->proc->window;
  // Without the focus SDL shows the cursor, and to warp it would move it
  const SDL_WindowFlags hides =
      SDL_WINDOW_MOUSE_RELATIVE_MODE | SDL_WINDOW_INPUT_FOCUS;
  int w = 0, h = 0;
  if (!window || (SDL_GetWindowFlags(window) & hides) != hides ||
      !SDL_GetWindowSize(window, &w, &h))
    return;
  float x = 0.0f, y = 0.0f;
  SDL_GetMouseState(&x, &y);
  if (x >= (float)w || y >= (float)h) {
    x = SDL_min(x, (float)(w - 1));
    y = SDL_min(y, (float)(h - 1));
    SDL_WarpMouseInWindow(window, x, y);
  }
  WindowToMain m = window_to_main(app->proc);
  InputEvent stays = {.kind = INPUT_MOUSE_MOVE};
  stays.x = x * m.sx - m.ox;
  stays.y = y * m.sy - m.oy;
  input_fold(&app->input, &stays);
}

// Keep the runtime running even if gamepads are unavailable (even if subsystem
// init fails).
// The pads that are there at startup are folded in as connected.
static void gamepads_init(App *app) {
  if (!SDL_InitSubSystem(SDL_INIT_GAMEPAD)) {
    log_error("gamepad init failed: %s", SDL_GetError());
    return;
  }
  int count = 0;
  SDL_JoystickID *ids = SDL_GetGamepads(&count);
  for (int i = 0; ids && i < count; ++i) {
    InputEvent added = {.kind = INPUT_PAD_ADDED};
    added.slot = gamepad_add(app->proc, ids[i]);
    if (added.slot >= 0)
      input_fold(&app->input, &added);
  }
  SDL_free(ids);
}

static void gamepads_close(Process *proc) {
  for (int i = 0; i < LUB_GAMEPAD_SLOTS; ++i) {
    if (proc->gamepads[i])
      SDL_CloseGamepad(proc->gamepads[i]);
    proc->gamepads[i] = NULL;
  }
}

// SDL connects to the session bus and the system bus when it starts, and has
// no hint against it. A headless run uses nothing of the desktop, so the
// addresses of both buses name something that is no socket: the connections
// fail, and libdbus does not start a bus of its own (dbus-launch), as it does
// for a session bus with no address where there is an X11 display.
static void leave_the_desktop_bus(void) {
#if !defined(_WIN32) && !defined(__APPLE__) && !defined(__ANDROID__) &&        \
    !defined(__EMSCRIPTEN__)
  SDL_setenv_unsafe("DBUS_SESSION_BUS_ADDRESS", "unix:path=/dev/null", 1);
  SDL_setenv_unsafe("DBUS_SYSTEM_BUS_ADDRESS", "unix:path=/dev/null", 1);
#endif
}

// What a .csproj declares, into out: a file of this machine, or a path in
// source. false after a line that says why
static bool read_declared(const FileSource *source, LubStr path,
                          FileProject *out) {
  char csproj[FILES_PATH_MAX];
  FileError err;
  if (!lub_str_copy(path, csproj, sizeof(csproj)))
    SDL_strlcpy(err.text, "the project's path is too long", sizeof(err.text));
  else if (csproj_mounts(source, csproj, out, &err))
    return true;
  log_error("lub: %s", err.text);
  return false;
}

// Gives SDL the name of the game, that of its project or without one (NULL)
// that of the program. The title of the window, the driver and the XR runtime
// get it from there
static void take_name(const char *project) {
#ifdef __EMSCRIPTEN__
  // The program of a page has no name
  if (!project)
    project = "lub";
#elif defined(SDL_PLATFORM_WINDOWS)
  // SDL gives that of the file, Cave.exe
  char program[FILES_PATH_MAX];
  const char *file =
      SDL_GetAppMetadataProperty(SDL_PROP_APP_METADATA_NAME_STRING);
  if (!project && path_ends_with(file, ".exe"))
    project = path_basename_noext(file, program, sizeof(program));
#endif
  if (project)
    SDL_SetAppMetadataProperty(SDL_PROP_APP_METADATA_NAME_STRING, project);
}

// Sets the mounts of the process (src/files.h): those the game's project
// declares, those of --mount, and under lub edit those the game it opens
// declares. When the game's root is a pack, *pack becomes it. false after a
// line that says why
static bool mount_files(const LubHostOpts *opts, FileSource *pack) {
  char mounts[4096] = "", defaults[4096] = "";
  if ((opts && opts->mounts.len > 0 &&
       !lub_str_copy(opts->mounts, mounts, sizeof(mounts))) ||
      (opts && opts->defaults.len > 0 &&
       !lub_str_copy(opts->defaults, defaults, sizeof(defaults)))) {
    log_error("lub: --mount: too long");
    return false;
  }
  FileError err;
  if (opts && opts->root_pack &&
      !files_pack(pack, opts->root_pack, opts->root_pack_size, &err)) {
    log_error("lub: the embedded app: %s", err.text);
    return false;
  }
  FileProject project, game;
  FileMounting m = {NULL, defaults, mounts, state_dir(), NULL, NULL};
  if (opts && opts->project.len > 0) {
    if (!read_declared(pack->ops ? pack : NULL, opts->project, &project))
      return false;
    m.project = &project;
  }
  take_name(m.project ? project.name : NULL);
  char game_csproj[FILES_PATH_MAX], game_dir[FILES_PATH_MAX];
  if (opts && opts->game.len > 0) {
    if (!read_declared(NULL, opts->game, &game))
      return false;
    lub_str_copy(opts->game, game_csproj, sizeof(game_csproj));
    files_project_dir(game_csproj, game_dir, sizeof(game_dir));
    m.game_dir = game_dir;
    m.game = &game;
  }
  if (!files_mount(&m, &err)) {
    log_error("lub: %s", err.text);
    return false;
  }
  return true;
}

static bool open_state_dir(const LubHostOpts *opts) {
  if (opts && opts->state_dir_temporary)
    return state_dir_open(NULL);
  if (!opts || opts->state_dir.len <= 0)
    return true;
  char dir[1024];
  if (!lub_str_copy(opts->state_dir, dir, sizeof(dir))) {
    log_error("lub: the path of --state-dir is too long");
    return false;
  }
  return state_dir_open(dir);
}

// The file of --exit-file, or NULL. It is not in the App, because hang writes
// it while the main thread is still in the game.
static char *exit_file;

static void write_exit_file(int32_t code) {
  if (!exit_file)
    return;
  char line[32];
  int n = SDL_snprintf(line, sizeof(line), "%d\n", (int)code);
  if (!SDL_SaveFile(exit_file, line, (size_t)n))
    log_error("lub: --exit-file %s: %s", exit_file, SDL_GetError());
}

#ifndef __EMSCRIPTEN__
// A call into the game has not returned, and nothing can stop it, so the run
// ends here, on the watchdog's thread, while the main thread is still in the
// call. The program that drives lub reads a failed answer, not the end of
// stdout. The line on stderr comes last: a stderr that nobody reads would keep
// it waiting.
static void hang(const char *call, int seconds) {
  char why[160];
  SDL_snprintf(why, sizeof(why),
               "%s has not returned in %d seconds, so lub ends (exit code 1)",
               call, seconds);
  control_hang(why);
  state_dir_close();
  write_exit_file(1);
  log_error("lub: %s; --debug lets a call take as long as it takes", why);
  _Exit(1);
}
#endif

LubContext *lub_host_create(const LubHostOpts *opts) {
  // .NET starts here
  log_start();
  // For the .NET host (dotnet/Lub), this is the entry point to SDL.
  // As in the player (src/main.c), make assertions abort instead of showing a
  // dialog. The SDL_ASSERT environment variable takes precedence.
  SDL_SetHint(SDL_HINT_ASSERT, "abort");
#ifdef __EMSCRIPTEN__
  // The web tcs VM player goes through here before bringing up SDL
  lub_web_fix_modifier_codes();
#endif
#ifdef SDL_PLATFORM_ANDROID
  // Copy the APK data to internal storage and make it the cwd
  if (!android_prepare())
    return NULL;
#endif
  bool headless = opts && opts->headless;
#ifndef __EMSCRIPTEN__
  // Export draws nothing, so it needs no window either
  headless = headless || export_active();
#endif
  // SDL's video subsystem stays up (SDL_GPU loads Vulkan through it) but uses
  // no display. The SDL_VIDEO_DRIVER environment variable takes precedence.
  if (headless) {
    SDL_SetHint(SDL_HINT_VIDEO_DRIVER, "offscreen");
    leave_the_desktop_bus();
  }
  if (!open_state_dir(opts))
    return NULL;
  // The game's root when it is a pack (files_view_pack keeps a copy)
  FileSource pack = {0};
  if (!mount_files(opts, &pack)) {
    state_dir_close();
    return NULL;
  }
  if (!SDL_Init(SDL_INIT_VIDEO)) {
    log_error("SDL_Init failed: %s", SDL_GetError());
    state_dir_close();
    return NULL;
  }
  Process *proc = (Process *)calloc(1, sizeof(Process));
  App *app = (App *)calloc(1, sizeof(App));
  LubStr backend = {0};
  if (opts)
    backend = opts->backend;
  gpu_stats_init(opts ? (uint64_t)opts->gpu_stats_every : 0);
  if (!proc || !app || !process_init(proc, backend, headless)) {
    free(app);
    free(proc);
    SDL_Quit();
    state_dir_close();
    return NULL;
  }
  if (!app_init(app, proc, NULL)) {
    process_shutdown(proc);
    free(app);
    free(proc);
    SDL_Quit();
    state_dir_close();
    return NULL;
  }
  // After android_prepare, which makes its copy of the game the working
  // directory
  char root[FILES_PATH_MAX] = ".";
  if (opts && opts->root.len > 0 &&
      !lub_str_copy(opts->root, root, sizeof(root)))
    SDL_strlcpy(root, ".", sizeof(root));
  char abs_root[FILES_PATH_MAX];
  files_from_cwd(root, abs_root, sizeof(abs_root));
  if (pack.ops) {
    // A pack has no cache/shader/ of an export
    files_view_pack(&app->view, &pack);
  } else {
    files_view(&app->view, abs_root, false);
    shader_cache_set_root(app->view.root.host.dir);
  }
  if (opts && opts->args.len > 0 && !app_set_args(app, opts->args)) {
    app_shutdown(app);
    process_shutdown(proc);
    free(app);
    free(proc);
    SDL_Quit();
    state_dir_close();
    return NULL;
  }
  if (opts) {
    app->digest.enabled = opts->digest;
    app->digest.is_traced = opts->digest_trace;
    profile_state_init(&app->profile, (uint64_t)opts->profile_every);
    proc->gpu_validation = opts->gpu_validation;
    proc->vulkan_render_pass = opts->vulkan_render_pass;
    if (opts->exit_file.len > 0)
      exit_file = SDL_strndup(opts->exit_file.ptr, (size_t)opts->exit_file.len);
    proc->readback_fixed_latency = opts->readback_fixed_latency;
    app->readback_fixed_latency = opts->readback_fixed_latency;
    app->proc->fixed_frame_dt =
        opts->fixed_dt > 0.0f ? (double)opts->fixed_dt : 0.0;
    if (app->proc->fixed_frame_dt > 0.0)
      SDL_Log("fixed frame dt enabled: %.17g seconds",
              app->proc->fixed_frame_dt);
    if (opts->capture_path.len > 0) {
      char path[1024];
      if (lub_str_copy(opts->capture_path, path, sizeof(path))) {
        capture_schedule(
            &app->proc->capture, path,
            (uint64_t)(opts->capture_frame > 0 ? opts->capture_frame : 0));
        SDL_Log("capture scheduled: path=%s at_frame=%d", path,
                opts->capture_frame);
      }
    }
  }
  if (proc->window)
    gamepads_init(app);
  bool is_heard = proc->window != NULL;
#ifndef __EMSCRIPTEN__
  is_heard = is_heard && proc->fixed_frame_dt <= 0.0;
#endif
  if (is_heard)
    proc->audio_device = audio_device_create();
  // Without a window (--headless), what drives the game is where input comes
  // from, so it is focused
  if (!proc->window ||
      (SDL_GetWindowFlags(proc->window) & SDL_WINDOW_INPUT_FOCUS))
    input_fold(&app->input, &(InputEvent){.kind = INPUT_FOCUS_GAINED});
#ifndef __EMSCRIPTEN__
  if (!opts || !opts->debug)
    watchdog_start(hang);
#endif
  return lub_api_ctx(app);
}

LubStatus lub_host_start(LubContext *ctx) {
  App *app = lub_api_app(ctx);
  Process *proc = app->proc;
  if (app->quit_requested)
    return LUB_OK;
#ifndef __EMSCRIPTEN__
  // On the web the window is the box that the page gives the canvas
  if (proc->window && proc->cfg_w > 0 && proc->cfg_h > 0)
    SDL_SetWindowSize(proc->window, proc->cfg_w, proc->cfg_h);
#endif
  if (!proc->window || proc->capture.pending || proc->controlled) {
    proc->fixed_w = proc->cfg_w > 0 ? proc->cfg_w : LUB_DEFAULT_WINDOW_W;
    proc->fixed_h = proc->cfg_h > 0 ? proc->cfg_h : LUB_DEFAULT_WINDOW_H;
  }
  if (app_backend_init(app))
    return LUB_OK;
  log_error("lub: backend init failed");
  app->exit_code = 1;
  return lub_api_fail(app, "backend init failed");
}

void process_picture_size(Process *proc, int *w, int *h) {
  *w = *h = 0;
  if (proc->fixed_w > 0 && proc->fixed_h > 0) {
    *w = proc->fixed_w;
    *h = proc->fixed_h;
    return;
  }
  if (!proc->window) {
    *w = proc->cfg_w > 0 ? proc->cfg_w : LUB_DEFAULT_WINDOW_W;
    *h = proc->cfg_h > 0 ? proc->cfg_h : LUB_DEFAULT_WINDOW_H;
    return;
  }
  SDL_GetWindowSizeInPixels(proc->window, w, h);
  int ww = 0, wh = 0;
  if (proc->max_density > 0.0f && SDL_GetWindowSize(proc->window, &ww, &wh)) {
    *w = SDL_min(*w, (int)SDL_lroundf((float)ww * proc->max_density));
    *h = SDL_min(*h, (int)SDL_lroundf((float)wh * proc->max_density));
  }
}

void process_main_rect(Process *proc, int *x, int *y, int *w, int *h) {
  *x = *y = 0;
  process_picture_size(proc, w, h);
  SDL_Rect safe;
  // A picture of fixed size is stretched over the whole window
  if (!proc->window || proc->fixed_w > 0 ||
      !SDL_GetWindowSafeArea(proc->window, &safe) || safe.w <= 0 || safe.h <= 0)
    return;
  float sx, sy;
  picture_scale(proc, &sx, &sy);
  int x0 = (int)(safe.x * sx + 0.5f);
  int y0 = (int)(safe.y * sy + 0.5f);
  int x1 = (int)((safe.x + safe.w) * sx + 0.5f);
  int y1 = (int)((safe.y + safe.h) * sy + 0.5f);
  if (x0 < 0 || y0 < 0 || x1 > *w || y1 > *h || x1 <= x0 || y1 <= y0)
    return;
  *x = x0;
  *y = y0;
  *w = x1 - x0;
  *h = y1 - y0;
}

// KeyMods
static int32_t event_mods(SDL_Keymod mod) {
  return ((mod & SDL_KMOD_SHIFT) ? INPUT_MOD_SHIFT : 0) |
         ((mod & SDL_KMOD_CTRL) ? INPUT_MOD_CTRL : 0) |
         ((mod & SDL_KMOD_ALT) ? INPUT_MOD_ALT : 0);
}

// Typed and Plain of a key event. The keymap is the OS layout on native;
// on web, SDL builds it from the keydown key
static int32_t event_char(SDL_Scancode scancode, SDL_Keymod mod) {
  SDL_Keycode k = SDL_GetKeyFromScancode(scancode, mod, false);
  if (k < 32 || k == 127 || (k & (SDLK_SCANCODE_MASK | SDLK_EXTENDED_MASK)))
    return 0;
  return (int32_t)k;
}

// The input event of an SDL input event: the OS keymap fills the characters,
// and the window's scale and safe area the position. false if the event is not
// input, or is input of a device lub does not track (a gamepad without a slot).
static bool os_input_event(App *app, const SDL_Event *e, InputEvent *out) {
  memset(out, 0, sizeof(*out));
  out->mods = event_mods(SDL_GetModState());
  WindowToMain m = window_to_main(app->proc);
  switch (e->type) {
  case SDL_EVENT_KEY_DOWN:
  case SDL_EVENT_KEY_UP:
    out->kind = e->type == SDL_EVENT_KEY_DOWN ? INPUT_KEY_DOWN : INPUT_KEY_UP;
    out->code = (int32_t)e->key.scancode;
    out->repeat = e->key.repeat;
    out->mods = event_mods(e->key.mod);
    out->typed = event_char(e->key.scancode, e->key.mod);
    out->plain = event_char(e->key.scancode, SDL_KMOD_NONE);
    return true;
  case SDL_EVENT_MOUSE_BUTTON_DOWN:
  case SDL_EVENT_MOUSE_BUTTON_UP:
    out->kind = e->type == SDL_EVENT_MOUSE_BUTTON_DOWN ? INPUT_MOUSE_DOWN
                                                       : INPUT_MOUSE_UP;
    out->code = e->button.button;
    out->x = e->button.x * m.sx - m.ox;
    out->y = e->button.y * m.sy - m.oy;
    return true;
  case SDL_EVENT_MOUSE_MOTION:
    out->kind = INPUT_MOUSE_MOVE;
    out->x = e->motion.x * m.sx - m.ox;
    out->y = e->motion.y * m.sy - m.oy;
    out->dx = e->motion.xrel * m.sx;
    out->dy = e->motion.yrel * m.sy;
    return true;
  case SDL_EVENT_MOUSE_WHEEL:
    out->kind = INPUT_MOUSE_WHEEL;
    out->dx = e->wheel.x;
    out->dy = e->wheel.y;
    return true;
  case SDL_EVENT_GAMEPAD_ADDED:
    // SDL also sends this for the pads gamepads_init already folded in
    if (gamepad_slot(app->proc, e->gdevice.which) >= 0)
      return false;
    out->kind = INPUT_PAD_ADDED;
    out->slot = gamepad_add(app->proc, e->gdevice.which);
    return out->slot >= 0;
  case SDL_EVENT_GAMEPAD_REMOVED:
    // SDL sends the releases of held buttons as button events before this
    out->kind = INPUT_PAD_REMOVED;
    out->slot = gamepad_remove(app->proc, e->gdevice.which);
    return out->slot >= 0;
  case SDL_EVENT_GAMEPAD_BUTTON_DOWN:
  case SDL_EVENT_GAMEPAD_BUTTON_UP:
    out->kind = e->gbutton.down ? INPUT_PAD_DOWN : INPUT_PAD_UP;
    out->slot = gamepad_slot(app->proc, e->gbutton.which);
    out->code = e->gbutton.button;
    return out->slot >= 0;
  case SDL_EVENT_GAMEPAD_AXIS_MOTION:
    out->kind = INPUT_PAD_AXIS;
    out->slot = gamepad_slot(app->proc, e->gaxis.which);
    out->code = e->gaxis.axis;
    out->x = pad_axis(e->gaxis.axis, e->gaxis.value);
    return out->slot >= 0;
  case SDL_EVENT_WINDOW_FOCUS_GAINED:
  case SDL_EVENT_WINDOW_FOCUS_LOST:
    out->kind = e->type == SDL_EVENT_WINDOW_FOCUS_GAINED ? INPUT_FOCUS_GAINED
                                                         : INPUT_FOCUS_LOST;
    return true;
  default:
    return false;
  }
}

void game_host_input(App *app, const InputEvent *e) {
  input_fold(&app->input, e);
  LubInputEvent event;
  if (input_event(e, &event))
    app_add_event(app, &event);
}

void game_host_sdl_event(App *app, const SDL_Event *e) {
  InputEvent input;
  // Under --control the program that drives lub gives all of the input, and
  // only closing and resizing the window come from the OS
  if (!app->proc->controlled && os_input_event(app, e, &input)) {
    game_host_input(app, &input);
  } else if (e->type == SDL_EVENT_QUIT) {
    app->proc->quit_requested = true;
  } else if (e->type == SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED) {
    app->proc->pending_resize = true;
  }
}

#ifdef __EMSCRIPTEN__
// SDL takes the box of the canvas as the window and the pixels of the display
// in it as its density, but it looks at them only when the browser window
// changes. The page can lay the canvas out anew at any time, and the browser
// window can go to another display.
static void follow_canvas(SDL_Window *window) {
  double box_w = 0, box_h = 0;
  int w = 0, h = 0, pixel_w = 0, pixel_h = 0;
  emscripten_get_element_css_size("#canvas", &box_w, &box_h);
  int new_w = (int)SDL_lround(box_w), new_h = (int)SDL_lround(box_h);
  // The canvas of a page that hides it for a while keeps its size
  if (new_w <= 0 || new_h <= 0)
    return;
  float density = (float)emscripten_get_device_pixel_ratio();
  SDL_GetWindowSize(window, &w, &h);
  SDL_GetWindowSizeInPixels(window, &pixel_w, &pixel_h);
  if (new_w != w || new_h != h || SDL_lroundf(w * density) != pixel_w ||
      SDL_lroundf(h * density) != pixel_h)
    SDL_SetWindowSize(window, new_w, new_h);
}
#endif

void game_host_set(App *app, const GameHost *host) { app->host = *host; }

void game_host_begins(App *app) { app_begin(app); }

void game_host_reloaded(App *app) { app->just_loaded = true; }

void lub_host_stopped(LubContext *ctx, const char *in, LubStr why) {
  App *app = lub_api_app(ctx);
  app->stopped = true;
#ifndef __EMSCRIPTEN__
  if (export_active())
    export_fail();
#endif
  log_error("the game stopped: %.*s", (int)why.len, why.ptr);
  free(app->error);
  app->error = (char *)malloc((size_t)why.len + 1);
  if (app->error)
    lub_str_copy(why, app->error, (size_t)why.len + 1);
  if (control_on() && app->error)
    control_fault(in, app->error);
}

bool lub_host_control(LubContext *ctx, bool (*frame)(void *user), void *user) {
  return control_start(ctx, &(ControlPlayer){.user = user, .frame = frame});
}

bool lub_host_command(LubContext *ctx) {
  if (game_host_quits(lub_api_app(ctx)))
    return false;
  control_iterate();
  return true;
}

void lub_host_wrote(LubContext *ctx, LubStr text) {
  (void)ctx;
  control_write(NULL, text.ptr, (size_t)text.len);
}

bool game_host_quits(const App *app) {
  return app->quit_requested || app->proc->quit_requested ||
         app->proc->capture_then_exit;
}

LubHostStep lub_host_frame_begin(LubContext *ctx, float *dt) {
  App *app = lub_api_app(ctx);
  Process *proc = app->proc;
#ifdef __EMSCRIPTEN__
  follow_canvas(proc->window);
#endif
  SDL_Event e;
  while (SDL_PollEvent(&e))
    game_host_sdl_event(app, &e);
#if defined(LUB_HAS_OPENXR)
  // The headset says when a frame is due, so without a session there is none,
  // except the last one, which draws nothing
  bool xr = proc->backend.kind == BACKEND_OPENXR;
  if (xr && !lubxr_poll(&proc->quit_requested) && !game_host_quits(app))
    return LUB_HOST_WAIT;
#endif
  bool quits = game_host_quits(app);
  // A game that ran no frame has nothing to put in order
  if (app->ended || (quits && proc->frame_index == 0))
    return LUB_HOST_END;
  if (app->quitting) {
    // The last frame of App.Restart is over
    if (quits)
      return LUB_HOST_END;
    app->quitting = false;
    app->restart_requested = false;
    return LUB_HOST_RESTART;
  }
  int w = 0, h = 0;
  if (proc->window) {
    SDL_GetWindowSizeInPixels(proc->window, &w, &h);
    // The last frame does not wait for the window to get a size again
    if ((w == 0 || h == 0) && !quits)
      return LUB_HOST_WAIT;
  }
  if (process_frame_waits_for_gpu(proc) || app_frame_waits_for_gpu(app))
    return LUB_HOST_WAIT;
  app_tell_size(app);
  if (!proc->controlled) {
    gamepad_axes_settle(app);
    hidden_cursor_settle(app);
  }
  uint64_t now = SDL_GetPerformanceCounter();
  if (proc->fixed_frame_dt > 0.0) {
    proc->frame_dt = proc->fixed_frame_dt;
  } else if (proc->frame_prev_counter != 0) {
    proc->frame_dt = (double)(now - proc->frame_prev_counter) /
                     (double)SDL_GetPerformanceFrequency();
    if (proc->frame_dt > 0.25)
      proc->frame_dt = 0.25;
  } else {
    proc->frame_dt = 1.0 / 60.0;
  }
  proc->frame_prev_counter = now;
  profile_frame_begin(&app->profile);
  profile_begin_scope(&app->profile, "runtime.begin_frame");
  process_frame_begin(proc, &w, &h);
  app->main_color = proc->main_color;
  app->main_depth = proc->main_depth;
  app->main_fmt = g_backend->main_format;
  app->main_w = w;
  app->main_h = h;
#if defined(LUB_HAS_OPENXR)
  if (xr && lubxr_active())
    proc->frame_dt = lubxr_frame_dt();
#endif
  profile_end_scope(&app->profile, "runtime.begin_frame");
  app->in_init = false;
  app->stopped = false;
  app->quitting = quits || app->restart_requested;
#ifndef __EMSCRIPTEN__
  app->exporting = export_active();
#endif
  app->declare_epoch++;
  float sx, sy;
  process_ui_scale(proc, &sx, &sy);
  ui_new_frame(app, (float)proc->frame_dt, w, h, sx, sy);
  pick_frame_begin(app);
  profile_begin_scope(&app->profile, "game.frame");
  *dt = (float)proc->frame_dt;
  return LUB_HOST_FRAME;
}

void lub_host_frame_end(LubContext *ctx) {
  App *app = lub_api_app(ctx);
  profile_end_scope(&app->profile, "game.frame");
  input_frame_clear(&app->input);
  app->nevents = 0;
  profile_begin_scope(&app->profile, "runtime.pass_guard");
  if (pass_state_in_pass(&app->pass))
    pass_state_end(&app->pass);
  profile_end_scope(&app->profile, "runtime.pass_guard");
  // The apps that the game opened have their last frame with it, before the end
  // as before a restart
  api_app_close_unused(app, app->exporting || app->quitting);
  pick_frame_end(app);
  profile_begin_scope(&app->profile, "runtime.end_frame");
  process_frame_submit(app->proc);
  app_frame_end(app);
  process_frame_end(app->proc);
  profile_end_scope(&app->profile, "runtime.end_frame");
  profile_frame_end(&app->profile, app->frame_index);
  // Quit in the last frame of App.Restart ends the game, too
  app->ended = app->exporting || (app->quitting && game_host_quits(app));
}

int32_t lub_host_exit_code(LubContext *ctx) {
  return lub_api_app(ctx)->exit_code;
}

void lub_host_destroy(LubContext *ctx) {
  if (!ctx)
    return;
  App *app = lub_api_app(ctx);
  Process *proc = app->proc;
  control_end();
  watchdog_stop();
  write_exit_file(app->exit_code);
  SDL_free(exit_file);
  exit_file = NULL;
  profile_end(&app->profile, app->frame_index);
  ui_shutdown();
  app_shutdown(app);
  free(app);
  gamepads_close(proc);
  process_shutdown(proc);
  free(proc);
  SDL_Quit();
  state_dir_close();
}
