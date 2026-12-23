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

// The functions of the library that the OS finds under this name. NULL after a
// line that says why there are none.
static const TcsExternal *load(const char *name, int32_t *count) {
  static const LubExtensionApi api = {
      LUB_EXTENSION_VERSION, tcs_string, tcs_list,     tcs_object, tcs_stored,
      tcs_call_func,         tcs_stop,   lub_real_path};
  SDL_SharedObject *library = SDL_LoadObject(name);
  LubExtensionOpen open =
      library
          ? (LubExtensionOpen)SDL_LoadFunction(library, LUB_EXTENSION_SYMBOL)
          : NULL;
  const TcsExternal *items = open ? open(&api, count) : NULL;
  if (!open)
    SDL_Log("lub: %s is no extension: %s", name, SDL_GetError());
  else if (!items)
    SDL_Log("lub: %s was built for another version of lub", name);
  // The OS gives a library that is still loaded again, whatever its file has
  // become
  if (!items)
    SDL_UnloadObject(library);
  return items;
}

// A library beside a X.ref.cs that has been loaded. It stays loaded: the
// program that runs calls it until another one has its place, and it may have
// begun something that goes on.
typedef struct Library {
  struct Library *next;
  char *path;
  FileStat file; // what it was made of
  const TcsExternal *items;
  int32_t count;
} Library;

static Library *libraries; // the last one is the first

// While a library is loaded, the OS gives it to whoever asks for its name. So a
// file that has been built again is asked for by another one, with as many ./
// in it as there were libraries before.
static bool name_anew(const char *path, char *name, size_t size) {
  const char *slash = strrchr(path, '/'), *base = slash ? slash + 1 : path;
  size_t used = (size_t)(base - path);
  if (used >= size)
    return false;
  memcpy(name, path, used);
  name[used] = 0;
  for (const Library *l = libraries; l; l = l->next)
    if (strcmp(l->path, path) == 0)
      SDL_strlcat(name, "./", size);
  return SDL_strlcat(name, base, size) < size;
}

static const Library *library_of(const char *path, const FileStat *file) {
  Library *known = libraries;
  while (known && strcmp(known->path, path) != 0)
    known = known->next;
  if (known && known->file.version == file->version &&
      known->file.size == file->size)
    return known;
  char name[FILES_PATH_MAX];
  int32_t count = 0;
  const TcsExternal *items =
      name_anew(path, name, sizeof name) ? load(name, &count) : NULL;
  if (!items)
    return NULL;
  if (known && known->items == items) {
    SDL_Log("lub: %s was built again, but the one from before stays loaded "
            "until lub starts again",
            path);
    known->file = *file;
    return known;
  }
  Library *library = (Library *)calloc(1, sizeof(Library));
  char *own = SDL_strdup(path);
  if (!library || !own) {
    free(library);
    SDL_free(own);
    return NULL;
  }
  *library = (Library){libraries, own, *file, items, count};
  libraries = library;
  return library;
}

void extension_link(const TcsExternal *items, int32_t count) {
  add(&linked, items, count);
}

bool extension_link_library(const char *path) {
  int32_t count = 0;
  const TcsExternal *items = load(path, &count);
  if (items)
    add(&linked, items, count);
  return items != NULL;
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
    const Library *library = library_of(path, &stat);
    if (library)
      add(externals, library->items, library->count);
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
