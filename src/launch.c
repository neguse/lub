// What the command line of the player asks for (include/lub/lub_player.h): to
// run a program, to check, edit or export one.
#include "api_internal.h"
#include "debug.h"
#include "log.h"
#ifdef LUB_HAS_COMPILER
#include "build_once.h"
#endif
#include "extension.h"
#include "files.h"
#include "opened.h"
#include "path_util.h"
#include "player_launch.h"
#include "run.h"
#include "vm_origin.h"
#include "watchdog.h"
#include <SDL3/SDL.h>
#define SDL_MAIN_NOIMPL // main is where LUB_PLAYER_MAIN is
#include <lub/lub_player.h>
#include <stdlib.h>
#include <string.h>

bool launch_is_file(const char *path) {
  SDL_PathInfo info;
  return SDL_GetPathInfo(path, &info) && info.type == SDL_PATHTYPE_FILE;
}

static void print_usage(void) {
  char virtual_[256];
  player_args_virtual_text(virtual_, sizeof(virtual_));
  SDL_Log(
      "usage: lub <Entry>.csproj|<Entry>.tcsb|<sample> [options] [-- args...]\n"
      "       lub check <Entry>.csproj\n"
      "       lub edit [<Game>.csproj] [options] [-- lider's arguments]\n"
      "       lub export <web|linux|windows|macos|ios|android> <entry> "
      "-o <dir>\n"
      "\n"
      "options:\n"
      "  --entry CLASS              the class of the game, when the program "
      "has several\n"
      "                             (Cave.Game where another namespace has a "
      "Game too)\n"
      "  --backend B[:D]            draw with backend B on device D (no D = "
      "the GPU),\n"
      "                             over the Backend of App.Config\n"
      "                             B: d3d12|vulkan|metal|sdlgpu|openxr\n"
      "                             D: warp (d3d12), "
      "lavapipe|swiftshader|<icd>.json\n"
      "                             (vulkan, sdlgpu)\n"
      "  --extension LIB            load a library with C for the game\n"
      "  --capture PNG              save a frame to PNG and exit\n"
      "  --capture-frame N          frame number to capture\n"
      "  --fixed-dt S               fixed frame dt in seconds (0 < S <= 0.25, "
      "tests/replay),\n"
      "                             and no audio device\n"
      "  --readback-fixed-latency   deliver Gfx.RequestRead on frame N+2\n"
      "  --digest                   print per-frame API call digests\n"
      "  --digest-trace             print the values that go into them, too\n"
      "  --profile N                log where the CPU and the GPU spend their "
      "time, every N\n"
      "                             frames\n"
      "  --gpu-stats N              log how many resources the GPU holds, "
      "every N frames\n"
      "  --gpu-validation           check how lub uses the GPU: with the "
      "validation layer\n"
      "                             of Vulkan or the debug layer of D3D12, "
      "which has to be\n"
      "                             installed, or with the checks of SDL "
      "(sdlgpu)\n"
      "  --vulkan-render-pass       draw with VkRenderPass, as on a device "
      "without\n"
      "                             dynamic rendering\n"
      "  --headless                 show no window, open no audio device, "
      "read no OS input,\n"
      "                             connect to no D-Bus\n"
      "  --window                   show the window (the opposite of "
      "--headless)\n"
      "  --control                  take commands on stdin (below)\n"
      "  --state-dir DIR            write the saves (save/) under DIR, not in "
      "the user's\n"
      "                             data directory\n"
      "  --exit-file FILE           write the exit code to FILE\n"
      "  --debug                    a person is debugging: a call into the "
      "game may take\n"
      "                             any time (below)\n"
      "  --mount PREFIX=DIR         serve the game's paths under PREFIX from "
      "DIR\n"
      "                             (--mount cs-lib=cs-lib: edit cs-lib with "
      "hot reload;\n"
      "                             lub edit --mount lider=lider/src: edit "
      "lider)\n"
      "  --virtual                  a run for a program to drive: the "
      "switches below, each\n"
      "                             unless the command line gives it "
      "(--window for\n"
      "                             --headless). The temporary directory goes "
      "when lub ends\n"
      "                             %s\n"
      "  -h, --help                 show this help\n"
      "\n"
      "What follows -- is the game's (App.Args); lub reads none of it.\n"
      "\n"
      "A call into the game (Init, Frame) that has not returned in %d seconds "
      "ends lub\n"
      "with exit code 1, unless --debug.\n"
      "\n"
      "--control: one JSON object per line. Frames run, reloads apply and "
      "input comes\n"
      "only when a command says so.\n"
      "  {\"cmd\":\"run\",\"frames\":N[,\"capture\":\"a.png\"]}  advance N "
      "frames\n"
      "  {\"cmd\":\"key\",\"key\":\"space\",\"down\":true}  "
      "{\"cmd\":\"text\",\"text\":\"abc\"}\n"
      "  {\"cmd\":\"mouse\",\"x\":X,\"y\":Y}  "
      "{\"cmd\":\"mouse\",\"button\":1,\"down\":true}  "
      "{\"cmd\":\"mouse\",\"wheel_y\":1}\n"
      "  {\"cmd\":\"pad\",\"slot\":0,\"connected\":true}  "
      "(or \"button\":\"South\",\"down\":true / "
      "\"axis\":\"LeftX\",\"value\":0.5)\n"
      "      input for the next frame (US layout)\n"
      "  {\"cmd\":\"wait\",\"for\":\"reload\"[,\"timeout\":S]}  "
      "applied|build_failed|restarted|failed\n"
      "  {\"cmd\":\"wait\",\"for\":\"log\",\"text\":\"x\",\"frames\":N}  run "
      "until the game writes a line with x\n"
      "  {\"cmd\":\"inspect\",\"path\":\"game(Game)\"}  {\"cmd\":\"quit\"}\n"
      "answers: {\"ok\":true,\"frame\":N,...} or "
      "{\"ok\":false,\"error\":\"...\",\"frame\":N}\n"
      "events:  {\"event\":\"log\",\"frame\":N,\"text\":\"...\"}  "
      "{\"event\":\"error\",\"frame\":N,\"in\":\"Frame\",\"text\":\"...\"}\n"
      "         {\"event\":\"digest\",\"frame\":N,\"hash\":\"...\"}",
      virtual_, WATCHDOG_SECONDS);
}

// ---- The program to run

// The .tcsb beside lub, which is what `lub export` puts there and where the
// resources of an app bundle are. NULL when there is none.
static const char *find_beside(void) {
  const char *base = SDL_GetBasePath();
  int count = 0;
  char **found =
      base ? SDL_GlobDirectory(base, "*.tcsb", SDL_GLOB_CASEINSENSITIVE, &count)
           : NULL;
  char *path = NULL;
  if (count > 0)
    SDL_asprintf(&path, "%s%s", base, found[0]);
  SDL_free(found);
  return path;
}

// A name that is no path is a sample: samples/<name>/<Entry>.csproj.
static const char *find_sample(const char *word) {
  if (path_ends_with(word, ".csproj") || path_ends_with(word, ".tcsb") ||
      strpbrk(word, "/\\"))
    return word;
  char dir[512];
  SDL_snprintf(dir, sizeof dir, "samples/%s", word);
  int count = 0;
  char **found = SDL_GlobDirectory(dir, "*.csproj", 0, &count);
  char *path = NULL;
  if (count > 0)
    SDL_asprintf(&path, "%s/%s", dir, found[0]);
  SDL_free(found);
  return path ? path : word;
}

const char *launch_find(const char *word) {
  return word ? find_sample(word) : find_beside();
}

void launch_place(LubHostOpts *host, const char *program) {
  char root[FILES_PATH_MAX], csproj[FILES_PATH_MAX];
  files_project_dir(program, root, sizeof root);
  if (path_ends_with(program, ".csproj")) {
    files_from_cwd(program, csproj, sizeof csproj);
  } else {
    char name[256];
    path_basename_noext(program, name, sizeof name);
    SDL_snprintf(csproj, sizeof csproj, "%s/%s.csproj", root, name);
    if (!launch_is_file(csproj))
      csproj[0] = 0;
  }
  host->root = lub_str_c(SDL_strdup(root));
  host->project = lub_str_c(SDL_strdup(csproj));
}

static Origin *open_program(const RunOptions *options, const char **module) {
  char path[FILES_PATH_MAX];
  *module = options->words[0];
  files_from_cwd(options->words[0], path, sizeof path);
  return origin_of(path, options->words[0]);
}

static SDL_AppResult launch_run(RunOptions *options) {
  static const RunKind kind = {open_program, &opened_apps, &debug_hooks, NULL};
  options->words[0] = launch_find(options->words[0]);
  if (!options->words[0] || options->word_count > 1) {
    print_usage();
    return SDL_APP_FAILURE;
  }
  launch_place(&options->host, options->words[0]);
  return run_begin(options, &kind);
}

static SDL_AppResult launch_check(int argc, char **argv) {
#ifdef LUB_HAS_COMPILER
  if (argc != 3 || !path_ends_with(argv[2], ".csproj")) {
    log_error("usage: lub check <Entry>.csproj");
    return SDL_APP_FAILURE;
  }
  // cs-lib/ is what lub carries
  FileError error;
  if (!files_mount(&(FileMounting){0}, &error)) {
    log_error("lub: %s", error.text);
    return SDL_APP_FAILURE;
  }
  BuiltOnce built = build_once(argv[2]);
  bool is_right = built.bytes != NULL;
  built_once_free(&built);
  return is_right ? SDL_APP_SUCCESS : SDL_APP_FAILURE;
#else
  (void)argc;
  (void)argv;
  log_error("lub check: this lub does not compile");
  return SDL_APP_FAILURE;
#endif
}

// ---- lub_player.h

SDL_AppResult lub_player_init(int argc, char **argv, const LubPlayer *player) {
  log_start();
  // Nobody is there to answer the dialog of an assertion in a run without a
  // window. The environment variable SDL_ASSERT wins
  SDL_SetHint(SDL_HINT_ASSERT, "abort");
  const char *command = argc > 1 ? argv[1] : "";
  if (!strcmp(command, "-h") || !strcmp(command, "--help")) {
    print_usage();
    return SDL_APP_SUCCESS;
  }
  for (int32_t i = 0; i < player->count; i++)
    extension_link(player->externals[i].items, *player->externals[i].count);
  if (!strcmp(command, "check"))
    return launch_check(argc, argv);
  bool edits = !strcmp(command, "edit"), exports = !strcmp(command, "export");
  RunOptions options;
  if (!player_args_read(&options, argc, argv, edits || exports ? 2 : 1))
    return SDL_APP_FAILURE;
  for (int i = 0; i < options.extension_count; i++)
    if (!extension_link_library(options.extensions[i]))
      return SDL_APP_FAILURE;
  if (edits)
    return launch_edit(&options, player);
  if (!exports)
    return launch_run(&options);
#if defined(LUB_HAS_COMPILER) && !defined(__EMSCRIPTEN__)
  return launch_export(&options);
#else
  log_error("lub export: this lub does not export");
  return SDL_APP_FAILURE;
#endif
}

SDL_AppResult lub_player_event(const SDL_Event *event) {
  return run_event(event);
}

SDL_AppResult lub_player_iterate(void) { return run_iterate(); }

void lub_player_quit(SDL_AppResult result) { run_end(result); }
