// What a program that runs a game with lub calls: the player, the program that
// tcs c makes, and the .NET side. The functions the game calls are in
// lub_api.h.
//
//   ctx = lub_host_create(&opts);
//   game = new Game(); game.Init();
//   if (lub_host_start(ctx) == LUB_OK)
//     for (;;)
//       switch (lub_host_frame_begin(ctx, &dt)) {
//       case LUB_HOST_FRAME: game.Frame(dt); lub_host_frame_end(ctx); break;
//       case LUB_HOST_WAIT: sleep a little; break;
//       case LUB_HOST_RESTART: game = new Game(); game.Init(); break;
//       case LUB_HOST_END: goto end;
//       }
//   end: code = lub_host_exit_code(ctx); lub_host_destroy(ctx);
//
// When Init or Frame stops in the middle, lub_host_stopped comes right after.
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
  // used. len 0 = the game's Config.
  LubStr backend;
  // If > 0, this dt is used every frame (for tests), and no audio device is
  // opened, except on the web.
  // 0 = measured.
  float fixed_dt;
  // len 0 = none.
  // Writes frame number capture_frame to a PNG, and then ends the run as Quit
  // does.
  LubStr capture_path;
  int32_t capture_frame;
  // Prints a digest of each frame (the structure of draws and resource
  // declarations) to stdout.
  bool digest;
  // With digest, prints each value that goes into it too. Not with
  // lub_host_control, whose answers go to stdout.
  bool digest_trace;
  // If > 0, logs after every so many frames, and at the end of the run for the
  // frames that are left, where the CPU and the GPU spent their time.
  int32_t profile_every;
  // If > 0, logs after every so many frames, and at the end of the run, how
  // many resources the GPU holds.
  int32_t gpu_stats_every;
  // Turns on the validation layer of Vulkan or the debug layer of D3D12.
  // Without the layer on this machine, or with a backend that has none,
  // lub_host_start fails.
  bool gpu_validation;
  // Draws with VkRenderPass, as on a device without dynamic rendering. With a
  // backend that does not draw with Vulkan, lub_host_start fails.
  bool vulkan_render_pass;
  // Turns on ReadbackFixedLatency of the game's Config.
  bool readback_fixed_latency;
  // Shows no window, opens no audio device, reads no OS input and connects to
  // no D-Bus; every frame still runs and draws, at Width / Height from the
  // game's Config. Neither a display nor a GPU is needed when the backend's
  // device does not need them.
  bool headless;
  // Where the run writes (src/state_dir.h): the saves (save/<name>/) and the
  // data of the user. len 0 = the user's data directory, or with
  // state_dir_temporary a fresh private temporary directory, removed when the
  // run ends.
  LubStr state_dir;
  bool state_dir_temporary;
  // A person is debugging, and the game may stop at a breakpoint:
  // no call into it is timed (src/watchdog.h). Otherwise one that the player
  // marks and that has not returned in 10 seconds ends the process with exit
  // code 1.
  bool debug;
  // The file that gets the exit code when the run ends, for whoever starts lub
  // and cannot receive the code (the iOS simulator, the web). len 0 = none.
  LubStr exit_file;
  // The directory the game's relative paths go to (src/files.h): the
  // directory of its project. len 0 = the working directory at the start.
  LubStr root;
  // Lines "<prefix>=<dir>" (--mount): each gives a prefix of the game's paths
  // a directory of this machine, in place of what it has (cs-lib: the pack
  // embedded in lub, a declared mount: the directory lub chooses for its kind).
  // len 0 = none.
  LubStr mounts;
  // The .csproj whose <LubMount> items declare the game's mounts, and whose
  // name is the game's (AppData goes under it, and the title of the window and
  // the XR runtime show it). len 0 = none: the mounts are cs-lib and those of
  // mounts, and the name is that of the executable.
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

// Reads the command line (argv without the name of the program) of a program
// that is one game: what tcs c makes, and the .NET side. It takes the options
// of the player (docs/manual/11-export-and-run.md) but those that name or make
// another program. entry is the class of the game that --entry names, or NULL,
// and with controlled (--control) the host calls lub_host_control.
// What it points to is in argv, or stays good until the process ends. false
// after a line that says why, and the run ends with exit code 1.
LUB_API bool lub_host_args(int32_t argc, char **argv, LubHostOpts *opts,
                           const char **entry, bool *controlled);

// Initializes SDL and the runtime and creates a context.
// NULL on failure (already logged).
LUB_API LubContext *lub_host_create(const LubHostOpts *opts);

// Call after the game's Init, whose App.Config chose the size and the backend.
// Opens the backend. Nothing to open, and LUB_OK, when Init called App.Quit.
// On LUB_ERROR the reason is in the log and the exit code is 1.
LUB_API LubStatus lub_host_start(LubContext *ctx);

typedef enum LubHostStep {
  // Call the game's Frame with dt, then lub_host_frame_end.
  LUB_HOST_FRAME = 0,
  // Nothing can be drawn now (the window has no size, or on the web the GPU is
  // not done). Wait a little and ask again.
  LUB_HOST_WAIT = 1,
  // App.Restart: make a new game and call its Init, then ask again. Only for a
  // host that said that it can.
  LUB_HOST_RESTART = 2,
  // The last frame was run. Leave the loop.
  LUB_HOST_END = 3,
} LubHostStep;

// Takes the events that wait, and says what comes next.
LUB_API LubHostStep lub_host_frame_begin(LubContext *ctx, float *dt);

LUB_API void lub_host_frame_end(LubContext *ctx);

// Init or Frame, as `in` says, stopped before its end. why, with the place,
// goes to the log and to App.TakeError. The frame still ends with
// lub_host_frame_end, and no resource is dropped for not being declared in it.
LUB_API void lub_host_stopped(LubContext *ctx, const char *in, LubStr why);

// --control (docs/manual/11-export-and-run.md): another program gives the input
// and says when a frame runs. Call this after lub_host_create, before the
// game's Init. frame runs one frame as the loop above does, and returns false
// when none ran. false: the reason is in the log.
// From here on stdout belongs to the answers, so what the game writes goes to
// lub_host_wrote.
LUB_API bool lub_host_control(LubContext *ctx, bool (*frame)(void *user),
                              void *user);

// Goes one step on with the command that waits. true: call it again. false: the
// run ends, and the loop above is there for the last frame.
LUB_API bool lub_host_command(LubContext *ctx);

// Text that the game wrote. A \n ends a line.
LUB_API void lub_host_wrote(LubContext *ctx, LubStr text);

// The exit code passed to Quit (0 if there was no Quit).
LUB_API int32_t lub_host_exit_code(LubContext *ctx);

// Writes the exit code to LubHostOpts.exit_file, shuts down the runtime and SDL
// and discards the context.
LUB_API void lub_host_destroy(LubContext *ctx);

#ifdef __cplusplus
}
#endif
