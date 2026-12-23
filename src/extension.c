// The C functions that a program under the VM can call (extension.h).
#include "extension.h"
#include "api_internal.h"
#include "files.h"
#include "lub/lub_extension.h"
#include "lub_glue.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

static Externals linked;

bool lub_real_path(TcsHeap *heap, const char *path, char *out, size_t size) {
  const App *app = lub_api_app((LubContext *)tcs_host(heap));
  return files_real_path(&app->view, path, out, size);
}

static void add(Externals *to, const TcsExternal *items, int32_t count) {
  TcsExternal *more = (TcsExternal *)realloc(
      to->items, sizeof(TcsExternal) * (size_t)(to->count + count + 1));
  if (!more)
    return;
  to->items = more;
  memcpy(to->items + to->count, items, sizeof(TcsExternal) * (size_t)count);
  to->count += count;
}

static bool add_library(Externals *to, const char *path) {
  static const LubExtensionApi api = {
      LUB_EXTENSION_VERSION, tcs_string, tcs_list,     tcs_object, tcs_stored,
      tcs_call_func,         tcs_stop,   lub_real_path};
  SDL_SharedObject *library = SDL_LoadObject(path);
  LubExtensionOpen open =
      library
          ? (LubExtensionOpen)SDL_LoadFunction(library, LUB_EXTENSION_SYMBOL)
          : NULL;
  int32_t count = 0;
  const TcsExternal *items = open ? open(&api, &count) : NULL;
  if (!open)
    SDL_Log("lub: %s is no extension: %s", path, SDL_GetError());
  else if (!items)
    SDL_Log("lub: %s was built for another version of lub", path);
  else
    add(to, items, count);
  // The OS gives a library that is still loaded again, whatever its file has
  // become
  if (!items)
    SDL_UnloadObject(library);
  return items != NULL;
}

void extension_link(const TcsExternal *items, int32_t count) {
  add(&linked, items, count);
}

bool extension_link_library(const char *path) {
  return add_library(&linked, path);
}

void externals_begin(Externals *externals) {
  externals->count = 0;
  add(externals, lub_externals, lub_externals_count);
  add(externals, linked.items, linked.count);
}

void externals_add_beside(Externals *externals, const char *reference) {
#if defined(_WIN32)
  static const char end[] = ".dll";
#elif defined(__APPLE__)
  static const char end[] = ".dylib";
#else
  static const char end[] = ".so";
#endif
  static const char *const fronts[] = {"", "lib"};
  const char *slash = strrchr(reference, '/');
  const char *name = slash ? slash + 1 : reference;
  int name_size = (int)(strlen(name) - strlen(".ref.cs"));
  for (size_t i = 0; i < sizeof fronts / sizeof fronts[0]; i++) {
    char path[FILES_PATH_MAX];
    FileStat stat;
    SDL_snprintf(path, sizeof path, "%.*s%s%.*s%s", (int)(name - reference),
                 reference, fronts[i], name_size, name, end);
    if (!files_stat(NULL, path, &stat) || stat.kind != FILE_REGULAR)
      continue;
    add_library(externals, path);
    return;
  }
}

void extension_link_beside(const char *reference) {
  externals_add_beside(&linked, reference);
}

void externals_free(Externals *externals) {
  free(externals->items);
  *externals = (Externals){0};
}
