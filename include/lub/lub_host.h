// The lub host API.
// A pull-style surface used by whatever drives the runtime (the lub player, the
// .NET execution host, the tcs2c execution host), separate from the surface the
// game sees (lub_api.h). The host calls
//   create → game OnInit → start → { poll_event* → frame_begin →
//   game OnFrame → frame_end }* → game OnQuit → destroy
// in this order.
// Main thread only.
#pragma once
#include "lub_api.h"

#ifdef __cplusplus
extern "C" {
#endif

typedef struct LubHostOpts {
  // The backend and its device, "<backend>[:<device>]" as the option --backend
  // of the players takes it ("vulkan", "d3d12:warp", "vulkan:lavapipe").
  // It wins over the backend of the game's Config, which is logged and not
  // used. len 0 = the game's Config, else the platform's default.
  LubStr backend;
  // If > 0, this dt is used every frame (for tests).
  // 0 = measured.
  float fixed_dt;
  // len 0 = none.
  // Writes frame number capture_frame to a PNG, after which
  // lub_host_quit_requested returns true.
  LubStr capture_path;
  int32_t capture_frame;
  // Prints a digest of each frame (the structure of draws and resource
  // declarations) to stdout.
  bool digest;
  // Default for the mode that guarantees the frame in which readbacks arrive
  // (ReadbackFixedLatency in the game's Config wins if specified).
  bool readback_fixed_latency;
  // Shows no window, opens no audio device, reads no OS input and connects to
  // no D-Bus; every frame still runs and draws, at Width / Height from the
  // game's Config. Neither a display nor a GPU is needed when the backend's
  // device does not need them.
  bool headless;
  // Where the run writes (src/state_dir.h): the build of a project, the saves
  // (save/<name>/) and the temporary files of the programs lub starts.
  // len 0 = where lub always writes (the project's .lub/, the user's data
  // directory), or with state_dir_temporary a fresh private temporary
  // directory, removed when the run ends.
  LubStr state_dir;
  bool state_dir_temporary;
  // A person is debugging, and a hook of the game may stop at a breakpoint:
  // no hook is timed (src/watchdog.h). Otherwise a hook that the player marks
  // and that has not returned in 10 seconds ends the process with exit code 1.
  bool debug;
  // The directory the game's relative paths go to (src/files.h): the
  // directory of its project. len 0 = the working directory at the start.
  LubStr root;
  // Lines "<prefix>=<dir>" (--mount): each gives a prefix of the game's paths
  // a directory of this machine, in place of what it has (cs-lib: the pack
  // embedded in lub, a declared mount: the directory lub chooses for its kind).
  // len 0 = none.
  LubStr mounts;
  // The .csproj whose <LubMount> items declare the game's mounts, and whose
  // name is the game's (AppData goes under it). len 0 = none: the mounts are
  // cs-lib and those of mounts.
  LubStr project;
  // The game's arguments (what follows "--" on the command line), each
  // followed by a NUL. App.Args returns them; lub reads none of them. len 0 =
  // none.
  LubStr args;
  // The game's root is this pack (a zip of stored entries) in place of the
  // directory root: an app the player embeds (lub edit's lider). project is
  // then the path of the .csproj in the pack. NULL = root.
  const void *root_pack;
  size_t root_pack_size;
  // Lines "<prefix>=<dir>": mounts lub gives the game besides those its project
  // declares (lub edit gives lider work/ and dict/). mounts wins over them,
  // and an app the game opens does not get them. len 0 = none.
  LubStr defaults;
  // lub edit: the .csproj of the game the started app opens with App.Use.
  // That app gets the mounts the .csproj declares, as under
  // `lub Game.csproj`. len 0 = none.
  LubStr game;
} LubHostOpts;

// Initializes SDL and the runtime and creates a context.
// NULL on failure (already logged).
LUB_API LubContext *lub_host_create(const LubHostOpts *opts);

// Call after the game's OnInit (Config).
// Applies the window size and starts the backend.
LUB_API LubStatus lub_host_start(LubContext *ctx);

// Takes one pending event.
// false if there is none.
// A quit request arrives as LUB_EVENT_KIND_QUIT, after which quit_requested
// becomes true.
LUB_API bool lub_host_poll_event(LubContext *ctx, LubEventData *out);

// Begins a frame and returns dt (seconds).
// false means a frame that cannot be drawn (the window has 0 size, or on the
// web the GPU results the frame needs have not arrived yet), and the host waits
// a little and moves on to the next frame.
LUB_API bool lub_host_frame_begin(LubContext *ctx, float *dt);

// Ends the frame (after the game's OnFrame).
// frame_ok is whether the game's OnFrame finished without an error.
// Frames with false are not counted toward the frames until the resource sweep.
LUB_API void lub_host_frame_end(LubContext *ctx, bool frame_ok);

// Quit was called, the capture finished, or the window was closed.
LUB_API bool lub_host_quit_requested(LubContext *ctx);

// The exit code passed to Quit (0 if there was no Quit).
LUB_API int32_t lub_host_exit_code(LubContext *ctx);

// Shuts down the runtime and SDL and discards the context.
// If env LUB_EXIT_FILE is set, writes the exit code to that file (for the iOS
// simulator and the web, which cannot receive the exit code).
LUB_API void lub_host_destroy(LubContext *ctx);

#ifdef __cplusplus
}
#endif
