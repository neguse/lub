// The C functions that a program under the VM can call (extension.h).
#include "extension.h"
#include "api_internal.h"
#include "files.h"
#include "log.h"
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
    log_error("lub: %s is no extension: %s", name, SDL_GetError());
  else if (!items)
    log_error("lub: %s was built for another version of lub", name);
  if (!items)
    SDL_UnloadObject(library);
  return items;
}

// A library beside a X.ref.cs, as it was built once. One with functions stays
// loaded: the program that runs calls it until another one has its place, and
// it may have begun something that goes on.
typedef struct Library {
  struct Library *next;
  char *path;
  char *name; // what the OS knows it by
  FileStat file;
  const TcsExternal *items; // NULL: it has none
  int32_t count;
} Library;

static Library *libraries; // the last one is the first

// While a library is loaded, the OS gives it to whoever asks for its name, and
// some it never lets go. So the file that was built after it is asked for by
// another name, with one more ./ in it.
static Library *remember(const Library *before, const char *path,
                         const FileStat *file) {
  const char *name = before ? before->name : path;
  const char *slash = strrchr(name, '/');
  int dir = slash ? (int)(slash + 1 - name) : 0;
  Library *library = (Library *)SDL_calloc(1, sizeof(Library));
  if (!library)
    return NULL;
  *library = (Library){libraries, SDL_strdup(path), NULL, *file, NULL, 0};
  SDL_asprintf(&library->name, "%.*s%s%s", dir, name, before ? "./" : "",
               name + dir);
  if (!library->path || !library->name) {
    SDL_free(library->path);
    SDL_free(library->name);
    SDL_free(library);
    return NULL;
  }
  libraries = library;
  return library;
}

static bool is_of(const Library *library, const char *path,
                  const FileStat *file) {
  return strcmp(library->path, path) == 0 &&
         library->file.version == file->version &&
         library->file.size == file->size;
}

// One without functions after a line that says why. NULL: out of memory.
static const Library *library_of(const char *path, const FileStat *file) {
  Library *before = libraries;
  while (before && strcmp(before->path, path) != 0)
    before = before->next;
  bool is_known = before && is_of(before, path, file);
  if (is_known && before->items)
    return before;
  Library *library = is_known ? before : remember(before, path, file);
  if (!library)
    return NULL;
  library->items = load(library->name, &library->count);
  if (library->items && before && !is_known && library->items == before->items)
    log_error("lub: %s was built again, but the one from before stays loaded "
              "until lub starts again",
              path);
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
  externals->count = externals->library_count = 0;
  add(externals, lub_externals, lub_externals_count);
  add(externals, linked.items, linked.count);
}

static bool find_beside(const char *reference, char path[FILES_PATH_MAX],
                        FileStat *file) {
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
    SDL_snprintf(path, FILES_PATH_MAX, "%.*s%s%.*s%s", (int)(name - reference),
                 reference, fronts[i], name_size, name, end);
    if (files_stat(NULL, path, file) && file->kind == FILE_REGULAR)
      return true;
  }
  return false;
}

void externals_add_beside(Externals *externals, const char *reference) {
  char path[FILES_PATH_MAX];
  FileStat file;
  const Library *library =
      find_beside(reference, path, &file) ? library_of(path, &file) : NULL;
  const Library **more =
      library ? (const Library **)realloc(
                    externals->libraries,
                    sizeof(Library *) * (size_t)(externals->library_count + 1))
              : NULL;
  if (!more)
    return;
  externals->libraries = more;
  more[externals->library_count++] = library;
  if (library->items)
    add(externals, library->items, library->count);
}

bool externals_is_old(const Externals *externals, const char *reference) {
  char path[FILES_PATH_MAX];
  FileStat file;
  if (!find_beside(reference, path, &file))
    return false;
  for (int32_t i = 0; i < externals->library_count; i++)
    if (is_of(externals->libraries[i], path, &file))
      return false;
  return true;
}

void extension_link_beside(const char *reference) {
  externals_add_beside(&linked, reference);
}

void externals_free(Externals *externals) {
  free(externals->items);
  free(externals->libraries);
  *externals = (Externals){0};
}
