// A project that is built once (build_once.h).
#include "build_once.h"
#include "api_internal.h"
#include "files.h"
#include "log.h"
#include <SDL3/SDL.h>
#include <string.h>

static bool is_carried(const char *path) {
  return strncmp(path, "cs-lib/", 7) == 0 ||
         strncmp(path, "tcs-system/", 11) == 0;
}

static void print_errors(const char *csproj, const BuildError *errors,
                         int32_t count) {
  const char *slash = strrchr(csproj, '/');
  int front = slash ? (int)(slash + 1 - csproj) : 0;
  for (int32_t i = 0; i < count; i++) {
    const BuildError *e = &errors[i];
    char place[FILES_PATH_MAX + 32] = "";
    if (e->path[0])
      SDL_snprintf(place, sizeof place, "%.*s%s",
                   is_carried(e->path) ? 0 : front, csproj, e->path);
    size_t used = strlen(place);
    if (e->line > 0)
      SDL_snprintf(place + used, sizeof place - used, "(%d,%d)", (int)e->line,
                   (int)e->column);
    log_error("%s%serror: %s", place, place[0] ? ": " : "", e->text);
  }
}

BuiltOnce build_once(const char *csproj) {
  char path[FILES_PATH_MAX];
  files_from_cwd(csproj, path, sizeof path);
  BuiltOnce built = {project_new(path), compiler_new(shader_forms()), NULL, 0};
  ProjectChange now = project_change(built.project, true);
  if (now.error_count) {
    print_errors(csproj, now.errors, now.error_count);
    return built;
  }
  Build build = compiler_build(built.compiler, now.files, now.count);
  print_errors(csproj, build.errors, build.error_count);
  built.bytes = build.bytes;
  built.size = build.size;
  return built;
}

void built_once_free(BuiltOnce *built) {
  compiler_free(built->compiler);
  project_free(built->project);
  *built = (BuiltOnce){0};
}
