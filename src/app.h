#pragma once
#include "audio.h"
#include "backend_choice.h"
#include "capture.h"
#include "digest.h"
#include "files.h"
#include "game_host.h"
#include "input.h"
#include "lub/lub_api.h"
#include "pass.h"
#include "physics_box2d.h"
#include "physics_box3d.h"
#include "pipeline.h"
#include "profile.h"
#include "resources.h"
#include <SDL3/SDL.h>
#include <stdbool.h>
#include <stdint.h>

typedef enum { APP_PHASE_PRE_BACKEND, APP_PHASE_POST_BACKEND } AppPhase;

// Window size when App.Config does not specify Width / Height.
#define LUB_DEFAULT_WINDOW_W 1280
#define LUB_DEFAULT_WINDOW_H 720

// The per-process part: SDL, window and screen size, backend choice, gamepads,
// frame clock. App (the per-VM context) points to this via proc.
typedef struct Process {
  // NULL with --headless: nothing is shown, and neither OS input nor an audio
  // device is opened.
  SDL_Window *window;
  int cfg_w, cfg_h; // Width / Height from App.Config. 0 = keep the default
  // MaxPixelDensity from App.Config: the most pixels drawn for a unit of window
  // coordinates. 0 = as many as the display has
  float max_density;
  // > 0: the main image has this size instead of the window's drawable. Set
  // by lub_host_start without a window, and for --capture and --control: a
  // window larger than the screen gets shrunk, and on Retina the pixels are
  // doubled, so the window's pixels would make the capture depend on the
  // machine.
  int fixed_w, fixed_h;
  // The main image: the color and depth images every frame's main pass draws
  // into, made by process_frame_begin at the frame's size (last_w, last_h).
  // With a window, end_frame copies it to the window. --capture reads it.
  uintptr_t main_color, main_depth;
  int last_w, last_h;
  // Set by game_host_sdl_event on SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED.
  // The backend's begin_frame checks this and rebuilds its swapchain before
  // acquire. The vulkan backend's VkResult path (OUT_OF_DATE / SUBOPTIMAL)
  // sets its own need_recreate, which begin_frame checks alongside this flag,
  // so the swapchain is only ever rebuilt at frame start.
  bool pending_resize;

  // The backend and its device. process_init sets phase = PRE_BACKEND and
  // backend from the host's choice (--backend; none = the platform's default
  // backend on its GPU: Windows d3d12, Linux vulkan, Apple metal, wasm webgpu,
  // else sdlgpu). The game's App.Config() may replace the default during
  // Init (PRE_BACKEND only), but not the host's choice, so that whoever
  // starts lub (CI, an agent) can draw with a device the game did not name.
  // app_backend_init flips phase to POST_BACKEND after init() succeeds.
  AppPhase phase;
  BackendChoice backend;
  bool backend_from_host;

  // Gamepads by player slot. A slot keeps its pad until that pad is removed.
  SDL_Gamepad *gamepads[LUB_GAMEPAD_SLOTS];
  SDL_JoystickID gamepad_ids[LUB_GAMEPAD_SLOTS];

  // What the apps are heard on. NULL: nothing is heard, without a window, and
  // with --fixed-dt. Such a run is the same every time, and a device opens when
  // the machine lets it, and then goes by its own clock. On the web, where it
  // opens in the call, --fixed-dt has one.
  AudioDevice *audio_device;

  // Effective frame delta time in seconds, passed to UI and Frame(dt).
  // Normally measured from the real frame clock and clamped so a debugger
  // pause or window drag does not produce a giant step.
  double frame_dt;
  // Test-only override from --fixed-dt. 0 means use the real frame clock.
  double fixed_frame_dt;
  uint64_t frame_prev_counter;
  // updated once per second after backend end_frame/present.
  // With --fixed-dt, it does not depend on the wall clock and is updated to the
  // reciprocal of fixed dt (rounded to 1e-3) every second's worth of frames.
  double actual_fps;
  uint64_t fps_fixed_ns;
  uint64_t fps_last_ns;
  int fps_frame_count;

  // Screen frame number (used by the backend, screen capture, and GPU timing).
  // The App's frame_index is the frame number the game sees and is counted
  // separately.
  uint64_t frame_index;
  // true from process_frame_begin until process_frame_submit (from the
  // backend's begin_frame to end_frame).
  bool in_frame;
  // Screen capture (--capture)
  CaptureState capture;
  bool capture_then_exit; // set by process_frame_submit after a successful
                          // capture
  // --readback-fixed-latency: App.readback_fixed_latency whatever the game's
  // Config says
  bool readback_fixed_latency;
  // --gpu-validation and --vulkan-render-pass, which the backend reads in init
  bool gpu_validation, vulkan_render_pass;
  // Set when the window is closed or the XR session ends (App.Quit uses the
  // App's quit_requested)
  bool quit_requested;
  // --control: input comes only from the program that drives lub, and the OS
  // gives only the closing and resizing of the window (src/host_api.c)
  bool controlled;
  // The last resource handle issued.
  // Apps in the same process share the numbering, so one app's handle never
  // points to another app's resource
  int32_t res_next_handle;
} Process;

// The shader of a made draw, by where the keys of its two stages lie
// (made_shader in src/api_gfx.c). It is that of `handle` while the key of that
// entry is still what lies there.
typedef struct MadeShader {
  const char *corner, *pixel;
  int32_t handle;
} MadeShader;
#define MADE_SHADERS 64

typedef struct App {
  Process *proc;
  // What the app's paths name (src/files.h): the directory of its project and
  // the mounts. Fixed when the app is made
  FileView view;

  PassState pass;
  ProfileState profile;
  ResTable res;
  MadeShader made_shaders[MADE_SHADERS];
  // Of its textures, buffers, sounds, and lists of a physics form
  Versions versions;
  PhysState phys;
  Phys3dState phys3;
  // Created lazily on the first lub_audio_* call. If it is still NULL, audio
  // has never been used.
  AudioState *audio;
  PipelineCache pip_cache;
  uint64_t frame_index;
  // A counter that advances by 1 on each call of Frame. Used to check whether
  // declarations of different contents for the same key are in the same call (a
  // contradiction). 0 is used for "not declared yet", so it starts at 1.
  uint64_t declare_epoch;
  // Frame number used to count resource lifetimes.
  // It does not advance on frames where Frame ended in an error (including
  // frames without a VM), so nothing is swept while the code is being fixed.
  int64_t resource_frame;

  DigestState digest;  // --digest, --digest-trace (host opts)
  bool quit_requested; // Set by App.Quit
  bool captures_mouse; // Input.CaptureMouse
  int32_t exit_code;   // Quit code (0 = success)
  // Set by App.Restart. The next frame is a last one (quitting), and the game
  // is made anew behind it
  bool restart_requested;
  // Set by App.Restart of the app that opened this one, whose word wins over
  // that of the game: over App.Quit too, and over an end that has come
  bool restart_by_opener;
  // Where the game is. in_init: from its creation to its first frame, when
  // App.Config may be called. quitting: App.Quitting of this frame.
  // just_loaded: no frame has ended yet with this code and this state
  // (App.JustLoaded). stopped: this frame stopped before its end. ended: the
  // last frame was run
  bool in_init, quitting, exporting, just_loaded, stopped, ended;
  // What App.TakeError gives next (malloc, NULL = nothing)
  char *error;

  // The size that the game draws at (app_size), as it was last told: what
  // Gfx.Size gave before Init, and after that by each WindowResizeEvent. The
  // game holds on to it, so App.Save writes it with the state
  int told_w, told_h;
  // Input read by Input.* (input.h), and the events of this frame
  InputState input;
  LubInputEvent *events;
  int32_t nevents, capevents;

  // How many frames after its declarations (use* / snd / readback poll) stop a
  // resource is destroyed. Default 120; 0 never destroys. app_frame_end drops
  // entries whose last_seen_frame is older than (resource_frame -
  // resource_sweep_after_frames). Can be changed with Config in Init.
  int resource_sweep_after_frames;

  // Default readback queue depth for Gfx.RequestRead queues. Configurable
  // via App.Config (ReadbackDepth) during Init.
  int readback_depth;
  // Mode that guarantees the frame in which readbacks arrive
  // (ConfigOptions.ReadbackFixedLatency, startup option
  // --readback-fixed-latency). Used by api_gfx.c.
  bool readback_fixed_latency;

  // State for the C API (include/lub/lub_api.h).
  // last_error is the message of the latest LUB_ERROR, and readbacks are the
  // readback queues declared by key (owned by api_gfx.c).
  char last_error[512];
  struct GfxReadbackQueues *readbacks;
  struct GfxFrameRanges
      *frame_ranges; // FrameBuffers of this frame (owned by api_gfx.c)
  struct AudioSnds *audio_snds; // snds declared by key (owned by api_audio.c)
  struct IoCache *io_cache;     // File cache for lub_io_* / lub_png_load
  // What the functions of the API gave the game in this frame:
  // lub_api_frame_memory, the memory of other libraries (app_frame_garbage),
  // and what a Bytes of the game stands for (lub_api_bytes)
  struct FrameMemory *frame_memory;
  struct FrameGarbage *frame_garbage;
  int frame_garbage_count, frame_garbage_cap;
  struct FrameBytes *frame_bytes;

  // What the player gives (game_host_set). All of it can be missing
  GameHost host;
  // true only while the opener steps with recorded input (StepInput.Replay).
  // The same frame is being recreated, so do not play sound
  bool replaying;
  // Whether the GPU time of passes is being counted (Sys.ProfileLines), and the
  // screen frame where counting starts (src/gpu_time.c)
  bool gpu_time_on;
  uint64_t gpu_time_from;
  // Gfx.Pick state (owned by pick.c, created on the first request).
  struct PickState *pick;

  // The arguments App.Args returns (LubHostOpts.args): views into args_text.
  // An app opened with App.Use has none
  LubStr *args;
  int32_t nargs;
  char *args_text;

  // Table of apps opened with App.Use (owned by api_app.c)
  struct OpenApps *open_apps;
  // The app that opened this app with App.Use (NULL for the app that draws to
  // the window).
  struct App *opened_by;
  // The target main_tex draws into, and its depth: the process's main image
  // for the app that draws to the window (set by each frame begin), the target
  // App.Step passed for an opened app (only during App.Step, 0 otherwise).
  // main_w / main_h are its size; for an opened app, the size of the last
  // Step.
  uintptr_t main_color, main_depth;
  SglPixelFormat main_fmt;
  int main_w, main_h;
  // Whether XR is hidden from an opened app (during a Step where StepInput.Xr
  // is false).
  bool xr_hidden;
  // XR eyes provided by the opener (only during a Step that passed
  // StepInput.Eyes). Render target and depth, size, view-projection.
  bool xr_given;
  uintptr_t xr_color[2], xr_depth[2];
  SglPixelFormat xr_fmt[2];
  int xr_w[2], xr_h[2];
  LubMat4 xr_vp[2];
} App;

// Call after SDL_Init. Decides the backend and creates the window (none when
// headless). backend is the host's choice (LubHostOpts.backend); len 0 = none.
// false if the choice is invalid (logged)
bool process_init(Process *proc, LubStr backend, bool headless);
// Shut down the backend and destroy the window (after every app_shutdown,
// before SDL_Quit)
void process_shutdown(Process *proc);
// opened_by: that of App
bool app_init(App *app, Process *proc, App *opened_by);
// A game begins, the first one of the app or, after a restart, one in the place
// of another. What a game makes while it runs is as in the beginning: the
// settings of App.Config, the physics worlds, the apps it opened and the states
// it saved of them, the master volume, the mouse. The resources and sounds
// declared by a key stay, but only those with a number of Io need not be given
// again.
void app_begin(App *app);
// The size that the game draws at, which Gfx.Size returns: that of the target
// of App.Step for an opened app, else that of the main image
// (process_main_rect).
void app_size(App *app, int *w, int *h);
// Adds an event to those that Input.Events returns in the next frame.
void app_add_event(App *app, const LubInputEvent *e);
// Before each frame: adds the event that tells the game of the size that it
// draws at, when that is not the one it was last told.
void app_tell_size(App *app);
bool app_backend_init(App *app); // call after Init has run; returns false
                                 // on backend init failure
// A screen frame starts with process_frame_begin; after the context callbacks,
// process_frame_submit hands it to the backend to present, and after the
// contexts' app_frame_end, it ends with process_frame_end. true if the screen
// capture readback has not arrived yet (after writing, capture_then_exit
// exits). The host does not start a frame meanwhile.
bool process_frame_waits_for_gpu(Process *proc);
void process_frame_begin(Process *proc, int *out_w, int *out_h);
void process_frame_submit(Process *proc);
void process_frame_end(Process *proc);
// true on a backend that cannot wait for the GPU (cannot_block_on_gpu) if the
// GPU results needed by this context's next frame have not arrived yet. The
// host does not start a frame meanwhile.
bool app_frame_waits_for_gpu(App *app);
// End-of-frame cleanup for a context (resource sweep, reclaiming frame-scoped
// views, digest).
void app_frame_end(App *app);
void app_shutdown(App *app);
// Keeps a copy of the arguments App.Args returns (LubHostOpts.args: each
// followed by a NUL). false when out of memory
bool app_set_args(App *app, LubStr args);

// The pixels of the picture that fills the window: those of the display, or
// fewer on a high pixel density window (Process.max_density), where the system
// stretches the picture. A fixed size (Process.fixed_w) replaces them, and
// without a window it is Width / Height from App.Config.
void process_picture_size(Process *proc, int *w, int *h);

// Rectangle of the main image in that picture.
// On devices with a notch or home indicator it is the safe area, and the origin
// for game drawing and input is its top-left corner. Otherwise it is all of it
// (x = y = 0).
void process_main_rect(Process *proc, int *x, int *y, int *w, int *h);

// Pixels of the main image for a unit of the UI, which counts in window
// coordinates.
void process_ui_scale(Process *proc, float *sx, float *sy);
