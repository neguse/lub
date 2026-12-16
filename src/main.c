#define SDL_MAIN_USE_CALLBACKS 1
#include "files.h"
#include "player_args.h"
#include "vm_project.h"
#include "watchdog.h"
#include <SDL3/SDL.h>
#include <SDL3/SDL_main.h>
#include <lub/lub_vm.h>
#include <stdbool.h>
#include <string.h>

// Entry point of the lub executable.
// Games are run by the tcs VM player (src/vm_player.c); this code only
// dispatches on the kind of launch. `lub check <entry>.csproj` creates neither
// a window nor a VM and turns the tcs check result into the exit code.

static bool has_extension(const char *path, const char *ext) {
  size_t n = SDL_strlen(path), m = SDL_strlen(ext);
  return n >= m && SDL_strcasecmp(path + n - m, ext) == 0;
}

// Decide the entry to pass to the tcs VM player.
// If entry is a sample name (samples/<name>/), use the .csproj inside it.
// If there is no entry, run the .tcsb (a lub export snapshot) next to the
// executable (the resource location in an app bundle). Set *argv to the
// arguments to pass to the VM player. false if there is no entry to run.
static char g_vm_entry[1024];
static char *g_vm_argv[64];
static SDL_EnumerationResult SDLCALL find_tcsb(void *out, const char *dir,
                                               const char *name) {
  (void)dir;
  size_t len = SDL_strlen(name);
  if (len > 5 && SDL_strcasecmp(name + len - 5, ".tcsb") == 0) {
    SDL_strlcpy((char *)out, name, 256);
    return SDL_ENUM_SUCCESS;
  }
  return SDL_ENUM_CONTINUE;
}
static bool resolve_entry(int *argc, char ***argvp) {
  char **argv = *argvp;
  int n = *argc;
  // Under lub export, the first positional argument is the os
  bool exporting = n >= 2 && strcmp(argv[1], "export") == 0;
  PlayerArgs args = {.argc = n, .argv = argv, .next = exporting ? 2 : 1};
  int entry = -1, positionals = 0;
  const char *value;
  for (PlayerArg arg;
       (arg = player_arg_next(&args, &value)) != PLAYER_ARG_END;) {
    // The player reports a bad argument, wherever the entry is
    if (arg == PLAYER_ARG_BAD)
      return true;
    if (arg == PLAYER_ARG_POSITIONAL && positionals++ == (exporting ? 1 : 0))
      entry = args.next - 1;
  }
  if (entry < 0) {
    // Launch without an entry (a distributed snapshot): the .tcsb next to the
    // executable, by its absolute path, so that the directory of the
    // executable is the game's root (src/files.h)
    const char *base = SDL_GetBasePath();
    if (exporting || !base || n + 2 > (int)SDL_arraysize(g_vm_argv))
      return false;
    char name[256] = "";
    SDL_EnumerateDirectory(base, find_tcsb, name);
    if (!name[0])
      return false;
    SDL_snprintf(g_vm_entry, sizeof(g_vm_entry), "%s%s", base, name);
    g_vm_argv[0] = argv[0];
    g_vm_argv[1] = g_vm_entry;
    for (int i = 1; i < n; ++i)
      g_vm_argv[i + 1] = argv[i];
    g_vm_argv[n + 1] = NULL;
    *argvp = g_vm_argv;
    *argc = n + 1;
    return true;
  }
  // Sample name
  const char *path = argv[entry];
  if (has_extension(path, ".csproj") || has_extension(path, ".tcsb") ||
      strchr(path, '/') || strchr(path, '\\'))
    return true;
  char dir[512];
  SDL_snprintf(dir, sizeof(dir), "samples/%s", path);
  int count = 0;
  char **found = SDL_GlobDirectory(dir, "*.csproj", 0, &count);
  if (found && count > 0) {
    SDL_snprintf(g_vm_entry, sizeof(g_vm_entry), "%s/%s", dir, found[0]);
    argv[entry] = g_vm_entry;
  }
  SDL_free(found);
  return true;
}

static void print_usage(void) {
  char virtual_[256];
  player_args_virtual_text(virtual_, sizeof(virtual_));
  SDL_Log("usage: lub <Entry>.csproj|<Entry>.tcsb|<sample> [options] "
          "[-- args...]\n"
          "       lub check <Entry>.csproj\n"
          "       lub edit [<Game>.csproj] [options] [-- lider's arguments]\n"
          "       lub export <web|linux|windows|macos|ios|android> <entry> "
          "-o <dir>\n"
          "\n"
          "options:\n"
          "  --entry CLASS              entry class name\n"
          "  --backend B[:D]            draw with backend B on device D "
          "(no D = the GPU),\n"
          "                             over the Backend of "
          "App.Config\n"
          "                             B: "
          "d3d12|vulkan|metal|sdlgpu|openxr\n"
          "                             D: warp (d3d12), "
          "lavapipe|swiftshader|<icd>.json\n"
          "                             (vulkan, sdlgpu)\n"
          "  --extension LIB            load a native VM extension library\n"
          "  --capture PNG              save a frame to PNG and exit\n"
          "  --capture-frame N          frame number to capture\n"
          "  --fixed-dt S               fixed frame dt in seconds "
          "(0 < S <= 0.25, tests/replay)\n"
          "  --readback-fixed-latency   deliver Gfx.ReadTexture on frame N+2\n"
          "  --digest                   print per-frame API call digests\n"
          "  --headless                 show no window, open no audio device, "
          "read no OS input,\n"
          "                             connect to no D-Bus\n"
          "  --window                   show the window (the opposite of "
          "--headless)\n"
          "  --control                  take commands on stdin (below)\n"
          "  --state-dir DIR            write the build, the saves (save/) and "
          "the\n"
          "                             temporary files of tcs under DIR, "
          "not in the\n"
          "                             project and the user's data directory\n"
          "  --debug                    a person is debugging: a call into the "
          "game may\n"
          "                             take any time (below)\n"
          "  --mount PREFIX=DIR         serve the game's paths under PREFIX "
          "from DIR\n"
          "                             (--mount cs-lib=cs-lib: edit cs-lib "
          "with hot reload;\n"
          "                             lub edit --mount lider=lider/src: "
          "edit lider)\n"
          "  --virtual                  a run for a program to drive: the "
          "switches below,\n"
          "                             each unless the command line gives it "
          "(--window\n"
          "                             for --headless). The temporary "
          "directory goes\n"
          "                             when lub ends\n"
          "                             %s\n"
          "  -h, --help                 show this help\n"
          "\n"
          "What follows -- is the game's (App.Args); lub reads none of it.\n"
          "\n"
          "A call into the game (OnInit, OnFrame, OnEvent, OnReload, ...) that "
          "has not\n"
          "returned in %d seconds ends lub with exit code 1, unless --debug.\n"
          "\n"
          "env:\n"
          "  LUB_PROFILE=1              enable CPU profiler "
          "(LUB_PROFILE_START_FRAME/FRAME/EVERY/LABEL)\n"
          "\n"
          "--control: one JSON object per line. Frames run, reloads apply and "
          "input\n"
          "comes only when a command says so.\n"
          "  {\"cmd\":\"run\",\"frames\":N[,\"capture\":\"a.png\"]}  "
          "advance N frames\n"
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
          "  {\"cmd\":\"wait\",\"for\":\"log\",\"text\":\"x\","
          "\"frames\":N}  run until the game writes a line with x\n"
          "  {\"cmd\":\"inspect\",\"path\":\"Game\"}  "
          "{\"cmd\":\"quit\"}\n"
          "answers: {\"ok\":true,\"frame\":N,...} or "
          "{\"ok\":false,\"error\":\"...\",\"frame\":N}\n"
          "events:  {\"event\":\"log\",\"frame\":N,\"text\":\"...\"}  "
          "{\"event\":\"error\",\"frame\":N,\"in\":\"OnFrame\","
          "\"text\":\"...\"}\n"
          "         {\"event\":\"digest\",\"frame\":N,\"hash\":\"...\"}",
          virtual_, WATCHDOG_SECONDS);
}

#ifdef LUB_EDITOR
// lider, which `lub edit` runs (src/vm_player.c): its pack (cmake/Pack.cmake),
// the kana-kanji conversion (src/jamo_extension.c) and the tcs compiler
// (src/tcs_extension.c) it calls
extern const unsigned char lub_lider_pack[];
extern const size_t lub_lider_pack_size;
bool lub_vm_extension_jamo(const LubVmExtensionApi *api, TvmVm *vm);
bool lub_vm_extension_tcs(const LubVmExtensionApi *api, TvmVm *vm);
static const LubVmExtensionFn k_editor_extensions[] = {lub_vm_extension_jamo,
                                                       lub_vm_extension_tcs};
#endif

SDL_AppResult SDL_AppInit(void **appstate, int argc, char *argv[]) {
  (void)appstate;

  // By default, SDL assertions open a message box and wait for the user's
  // choice. In headless runs (Xvfb / CI / bench) nobody clicks, so the process
  // stays stuck. Abort without showing a dialog. If the SDL_ASSERT environment
  // variable is set, it takes precedence over the hint (SDL_GetHint checks env
  // first), so the user's setting still applies.
  SDL_SetHint(SDL_HINT_ASSERT, "abort");

  if (argc > 1 &&
      (strcmp(argv[1], "-h") == 0 || strcmp(argv[1], "--help") == 0)) {
    print_usage();
    return SDL_APP_SUCCESS;
  }
#ifdef LUB_HAS_COMPILER
  // `lub check <entry>`: create neither a window nor a VM, and turn the tcs
  // result into the exit code
  if (argc > 1 && strcmp(argv[1], "check") == 0) {
    if (argc != 3 || !has_extension(argv[2], ".csproj")) {
      SDL_Log("usage: lub check <entry>.csproj");
      return SDL_APP_FAILURE;
    }
    // No host is made, so the mounts are set here (cs-lib: the pack)
    FileError err;
    FileMounting none = {0};
    if (!files_mount(&none, &err)) {
      SDL_Log("lub: %s", err.text);
      return SDL_APP_FAILURE;
    }
    return vm_project_check(argv[2]) ? SDL_APP_SUCCESS : SDL_APP_FAILURE;
  }
#endif
  if (argc > 1 && strcmp(argv[1], "edit") == 0) {
#ifdef LUB_EDITOR
    static LubVmEditor editor;
    static LubVmConfig config;
    editor =
        (LubVmEditor){lub_lider_pack, lub_lider_pack_size, k_editor_extensions,
                      (int)SDL_arraysize(k_editor_extensions)};
    config = (LubVmConfig){NULL, 0, &editor};
    return lub_vm_app_init(argc, argv, &config);
#else
    SDL_Log("lub edit: this lub has no editor (it cannot compile)");
    return SDL_APP_FAILURE;
#endif
  }
  if (!resolve_entry(&argc, &argv)) {
    print_usage();
    return SDL_APP_FAILURE;
  }
  return lub_vm_app_init(argc, argv, NULL);
}

SDL_AppResult SDL_AppEvent(void *appstate, SDL_Event *event) {
  (void)appstate;
  return lub_vm_app_event(event);
}

SDL_AppResult SDL_AppIterate(void *appstate) {
  (void)appstate;
  return lub_vm_app_iterate();
}

void SDL_AppQuit(void *appstate, SDL_AppResult result) {
  (void)appstate;
  lub_vm_app_quit(result);
}
