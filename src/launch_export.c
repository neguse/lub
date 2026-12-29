// `lub export <os> <program> -o <dir>` (player_launch.h): what is shipped is
// the module of the game, its .csproj, which declares its mounts, the shaders
// and files that one frame of it asks for (src/backend_export.c), and for the
// web the page that has all of it in it (src/export_web.c).
#include "backend.h"
#include "build_once.h"
#include "extension.h"
#include "files.h"
#include "log.h"
#include "path_util.h"
#include "player_launch.h"
#include "vm_origin.h"
#include <SDL3/SDL.h>
#include <string.h>

// What the files of the game are called: as --entry says it, with the namespace
// if it has one, so that whoever runs the module runs the same game, and else
// as they were.
static char name[256];

// The module of a project, which is built here. NULL after its errors.
static char *build_module(const char *csproj, size_t *size) {
  BuiltOnce built = build_once(csproj);
  // The game runs once, so it needs its C too
  int32_t count;
  project_sources(built.project, &count);
  for (int32_t i = 0; built.bytes && i < count; i++) {
    const char *file = project_file(built.project, i);
    if (file && path_ends_with(file, ".ref.cs"))
      extension_link_beside(file);
  }
  *size = built.size;
  char *bytes = built.bytes ? (char *)SDL_malloc(built.size) : NULL;
  if (bytes)
    memcpy(bytes, built.bytes, built.size);
  built_once_free(&built);
  return bytes;
}

static Origin *open_exported(const RunOptions *options, const char **module) {
  static char file[sizeof name + 8];
  const char *program = options->words[1];
  char *bytes;
  size_t size;
  if (path_ends_with(program, ".csproj")) {
    bytes = build_module(program, &size);
  } else {
    char path[FILES_PATH_MAX];
    FileError error;
    files_from_cwd(program, path, sizeof path);
    bytes = files_read(NULL, path, &size, &error);
    if (!bytes)
      log_error("lub: %s", error.text);
  }
  if (!bytes)
    return NULL;
  SDL_snprintf(file, sizeof file, "%s.csproj", name);
  if (options->host.project.len > 0)
    export_copy(options->host.project.ptr, file);
  SDL_snprintf(file, sizeof file, "%s.tcsb", name);
  export_record(file, (const uint8_t *)bytes, size);
  *module = file;
  return module_of_bytes(bytes, size, file);
}

static bool finish(void) {
  bool went_well = !export_failed();
  if (went_well && !strcmp(export_os(), "web")) {
    char start[sizeof name + 8];
    SDL_snprintf(start, sizeof start, "%s.tcsb", name);
    went_well = export_write_web_page(export_out_dir(), name, start);
  }
  if (went_well)
    SDL_Log("export: wrote %s", export_out_dir());
  else
    log_error("export: failed");
  return went_well;
}

static SDL_EnumerationResult SDLCALL found(void *is_empty, const char *dir,
                                           const char *file) {
  (void)dir;
  (void)file;
  *(bool *)is_empty = false;
  return SDL_ENUM_SUCCESS;
}

SDL_AppResult launch_export(RunOptions *options) {
  static const RunKind kind = {open_exported, NULL, NULL, finish};
  const char *os = options->words[0];
  if (options->word_count != 2 || !options->out) {
    log_error("usage: lub export <web|linux|windows|macos|ios|android> <entry> "
              "-o <dir>");
    return SDL_APP_FAILURE;
  }
  if (options->controlled || options->host.backend.len > 0 ||
      options->host.gpu_validation || options->host.vulkan_render_pass) {
    log_error("lub: export draws nothing and runs one frame, so it takes no "
              "--control, --backend, --gpu-validation or "
              "--vulkan-render-pass");
    return SDL_APP_FAILURE;
  }
  // What is left of another export would be shipped too
  bool is_empty = true;
  if (SDL_GetPathInfo(options->out, NULL))
    SDL_EnumerateDirectory(options->out, found, &is_empty);
  if (!is_empty) {
    log_error("export: %s is not empty", options->out);
    return SDL_APP_FAILURE;
  }
  if (!export_begin(os, options->out))
    return SDL_APP_FAILURE;
  // The frame runs as for someone who has never played: what the developer
  // saved would decide what is shipped, and the frame would write over it
  if (options->host.state_dir.len == 0)
    options->host.state_dir_temporary = true;
  const char *program = options->words[1] = launch_find(options->words[1]);
  launch_place(&options->host, program);
  if (options->entry)
    SDL_strlcpy(name, options->entry, sizeof name);
  else
    path_basename_noext(program, name, sizeof name);
  return run_begin(options, &kind);
}
