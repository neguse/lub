// The files of a C# program (project.h).
#include "project.h"
#include "csproj.h"
#include "files.h"
#include "path_util.h"
#include "watch.h"
#include <SDL3/SDL.h>
#include <stdlib.h>

// The standard library as a pack (cmake/Pack.cmake), under tcs-system/
extern const unsigned char lub_tcs_system_pack[];
extern const size_t lub_tcs_system_pack_size;

// What is known of the source with the same number in Project.sources
typedef struct Known {
  char *file; // where it is on the disk, NULL: lub carries it
  // As the disk had it when it was read
  FileStat stat;
  bool is_certain; // the same stat means the same bytes
  // As the disk has it now
  FileStat found;
  uint32_t seen;     // the look that found it
  const char *draft; // stands in front of the file. NULL: none
} Known;

// A text that an editor has, for the file with this absolute path.
typedef struct Draft {
  char *file;
  char *text;
} Draft;

// What lub carries is always there.
#define CARRIED UINT32_MAX

#define AGAIN_MS 20

struct Project {
  char *csproj;
  char dir[FILES_PATH_MAX];
  char name[256];
  Watch *watch;
  uint32_t look; // the number of the look at the files, 0: none yet
  bool is_asked; // the next look has something to do that no file tells
  bool is_due;   // it was hindered, and tries again some time after `looked`
  Uint64 looked;
  SourceText *sources;
  Known *known;
  SourceText *changed;
  int32_t count, space;
  int32_t next; // a look finds the sources in the same order each time
  int32_t changed_count;
  Draft *drafts;
  int32_t draft_count;
  // The .csproj files of the program, as this look has read them
  char **projects;
  int32_t project_count;
  BuildError *errors;
  int32_t error_count;
};

static void *checked(void *memory) {
  if (!memory) {
    SDL_Log("lub: out of memory");
    abort();
  }
  return memory;
}

// ---- The .csproj

static void fail(Project *p, const char *path, const char *format, ...) {
  char text[2048], name[FILES_PATH_MAX];
  path_relative(p->dir, path, name, sizeof name);
  va_list values;
  va_start(values, format);
  SDL_vsnprintf(text, sizeof text, format, values);
  va_end(values);
  p->errors = (BuildError *)checked(SDL_realloc(
      p->errors, sizeof(BuildError) * (size_t)(p->error_count + 1)));
  p->errors[p->error_count++] =
      (BuildError){checked(SDL_strdup(name)), 0, 0, checked(SDL_strdup(text))};
}

static void read_project(Project *p, const char *path);

typedef struct Reading {
  Project *project;
  const char *path;
} Reading;

static bool take_reference(void *user, const char *tag, size_t size) {
  Reading *r = (Reading *)user;
  char role[32], include[FILES_PATH_MAX];
  if (!csproj_attr(tag, size, "Lub", role, sizeof role) ||
      !csproj_attr(tag, size, "Include", include, sizeof include))
    return true;
  if (SDL_strcasecmp(role, "Source") != 0) {
    fail(r->project, r->path,
         "Lub=\"%s\" on a ProjectReference: lub knows "
         "Source",
         role);
    return true;
  }
  if (SDL_strstr(include, "$(")) {
    fail(r->project, r->path,
         "ProjectReference %s: lub does not expand the properties of MSBuild",
         include);
    return true;
  }
  char dir[FILES_PATH_MAX], joined[FILES_PATH_MAX * 2], path[FILES_PATH_MAX];
  bool is_absolute = path_is_absolute(include);
  path_dirname(r->path, dir, sizeof dir);
  SDL_snprintf(joined, sizeof joined, "%s%s%s", is_absolute ? "" : dir,
               is_absolute ? "" : "/", include);
  files_normalize(joined, path, sizeof path);
  FileStat stat;
  if (!files_stat(NULL, path, &stat) || stat.kind != FILE_REGULAR)
    fail(r->project, r->path, "ProjectReference %s: there is no %s", include,
         path);
  else
    read_project(r->project, path);
  return true;
}

static bool refuse_compile(void *user, const char *tag, size_t size) {
  Reading *r = (Reading *)user;
  char what[FILES_PATH_MAX] = "";
  // An Update changes no more than what an IDE shows
  static const char *const names[] = {"Include", "Remove"};
  for (size_t i = 0; i < SDL_arraysize(names) && !what[0]; i++)
    if (csproj_attr(tag, size, names[i], what, sizeof what))
      fail(r->project, r->path,
           "Compile %s=\"%s\": lub reads no Compile items. A program is every "
           ".cs file in the directory of its .csproj and below, without bin, "
           "obj and what begins with a dot",
           names[i], what);
  return true;
}

// Adds a .csproj and those that it takes its sources from.
static void read_project(Project *p, const char *path) {
  for (int32_t i = 0; i < p->project_count; i++)
    if (SDL_strcmp(p->projects[i], path) == 0)
      return;
  p->projects = (char **)checked(SDL_realloc(
      p->projects, sizeof(char *) * (size_t)(p->project_count + 1)));
  p->projects[p->project_count++] = (char *)checked(SDL_strdup(path));
  char dir[FILES_PATH_MAX];
  path_dirname(path, dir, sizeof dir);
  watch_directory(p->watch, dir);
  watch_file(p->watch, path);
  size_t size;
  FileError why;
  char *text = files_read(NULL, path, &size, &why);
  if (!text) {
    fail(p, path, "%s", why.text);
    return;
  }
  Reading reading = {p, path};
  csproj_items(text, "ProjectReference", take_reference, &reading);
  csproj_items(text, "Compile", refuse_compile, &reading);
  files_free(text);
}

// ---- The sources

// The number of the source with this path, a new one when there is none yet.
static int32_t source_of(Project *p, const char *path, const char *file,
                         bool is_library) {
  for (int32_t i = 0; i < p->count; i++) {
    int32_t at = (p->next + i) % p->count;
    if (SDL_strcmp(p->sources[at].path, path) == 0) {
      p->next = at + 1;
      return at;
    }
  }
  if (p->count == p->space) {
    p->space = p->space ? p->space * 2 : 64;
    p->sources = (SourceText *)checked(
        SDL_realloc(p->sources, sizeof(SourceText) * (size_t)p->space));
    p->known = (Known *)checked(
        SDL_realloc(p->known, sizeof(Known) * (size_t)p->space));
    p->changed = (SourceText *)checked(
        SDL_realloc(p->changed, sizeof(SourceText) * (size_t)p->space));
  }
  p->sources[p->count] =
      (SourceText){(char *)checked(SDL_strdup(path)), NULL, 0, is_library};
  p->known[p->count] =
      (Known){.file = file ? (char *)checked(SDL_strdup(file)) : NULL};
  return p->count++;
}

// Gives the source this text, which belongs to the project from here on. NULL:
// it is gone.
static void put_text(Project *p, int32_t number, char *text, size_t size) {
  SourceText *source = &p->sources[number];
  bool is_same = text && source->text && source->size == size &&
                 SDL_memcmp(source->text, text, size) == 0;
  if (is_same || (!text && !source->text)) {
    files_free(text);
    return;
  }
  files_free((void *)source->text);
  source->text = text;
  source->size = size;
  p->changed[p->changed_count++] = *source;
}

// A file written twice within the grain of the times of its file system has one
// stat for two contents. FAT has the coarsest.
static bool is_settled(const FileStat *stat) {
  SDL_Time now;
  return SDL_GetCurrentTime(&now) &&
         stat->version < now - SDL_NS_PER_SECOND * 3;
}

static bool ends_with(const char *text, const char *end) {
  size_t size = SDL_strlen(text), of = SDL_strlen(end);
  return size >= of && SDL_strcmp(text + size - of, end) == 0;
}

// Whether the program has nothing of what is in a directory with this name.
static bool is_left_out(const char *name, size_t size) {
  return name[0] == '.' || (size == 3 && (SDL_strncmp(name, "bin", 3) == 0 ||
                                          SDL_strncmp(name, "obj", 3) == 0));
}

// Finds the sources below a directory of the disk, or of what lub carries.
// `library` is what the program calls the directory. NULL: it is one of a
// project, and its files are called by the way from the game's .csproj, so that
// a file below two projects is one.
static void find_sources(Project *p, const char *dir, const char *library,
                         bool is_carried, int depth) {
  if (depth > 32)
    return; // a link that leads back up
  watch_directory(p->watch, dir);
  FileList list;
  if (!files_list(NULL, dir, &list, NULL))
    return;
  for (int i = 0; i < list.count; i++) {
    const FileEntry *entry = &list.entries[i];
    char below[FILES_PATH_MAX], name[FILES_PATH_MAX] = "";
    if (SDL_snprintf(below, sizeof below, "%s/%s", dir, entry->name) >=
            (int)sizeof below ||
        (library && SDL_snprintf(name, sizeof name, "%s/%s", library,
                                 entry->name) >= (int)sizeof name))
      continue;
    if (entry->stat.kind == FILE_DIRECTORY) {
      if (!is_left_out(entry->name, SDL_strlen(entry->name)))
        find_sources(p, below, library ? name : NULL, is_carried, depth + 1);
    } else if (entry->stat.kind == FILE_REGULAR &&
               ends_with(entry->name, ".cs")) {
      if (!library)
        path_relative(p->dir, below, name, sizeof name);
      int32_t number =
          source_of(p, name, is_carried ? NULL : below, library != NULL);
      if (p->sources[number].is_library && !library)
        continue; // it belongs to the library when both have it
      p->known[number].found = entry->stat;
      p->known[number].seen = is_carried ? CARRIED : p->look;
    }
  }
  files_list_free(&list);
}

// Whether find_sources finds a file with this path once it is there.
static bool is_in_program(const Project *p, const char *file) {
  bool is_in = false;
  for (int32_t i = 0; i < p->project_count && !is_in; i++) {
    char dir[FILES_PATH_MAX], way[FILES_PATH_MAX];
    path_dirname(p->projects[i], dir, sizeof dir);
    path_relative(dir, file, way, sizeof way);
    is_in = !path_is_absolute(way) && ends_with(way, ".cs");
    // Out of the directory a way begins with ..
    const char *name = way;
    for (const char *end; is_in && (end = SDL_strchr(name, '/'));
         name = end + 1)
      is_in = !is_left_out(name, (size_t)(end - name));
  }
  return is_in;
}

// A draft counts as the same text on the disk would: not where the program has
// no files, and not for a library.
static void take_drafts(Project *p) {
  for (int32_t i = 0; i < p->count; i++)
    p->known[i].draft = NULL;
  for (int32_t i = 0; i < p->draft_count; i++) {
    const Draft *draft = &p->drafts[i];
    if (!is_in_program(p, draft->file))
      continue;
    char name[FILES_PATH_MAX];
    path_relative(p->dir, draft->file, name, sizeof name);
    int32_t number = source_of(p, name, draft->file, false);
    if (!p->sources[number].is_library)
      p->known[number].draft = draft->text;
  }
}

static void read_source(Project *p, int32_t number) {
  Known *known = &p->known[number];
  if (known->draft) {
    known->is_certain = false;
    put_text(p, number, (char *)checked(SDL_strdup(known->draft)),
             SDL_strlen(known->draft));
    return;
  }
  if (known->seen != p->look && known->seen != CARRIED) {
    known->is_certain = false;
    put_text(p, number, NULL, 0);
    return;
  }
  if (known->is_certain && known->stat.version == known->found.version &&
      known->stat.size == known->found.size)
    return;
  const char *path = known->file ? known->file : p->sources[number].path;
  if (known->file)
    watch_file(p->watch, path);
  size_t size;
  known->stat = known->found;
  known->is_certain = is_settled(&known->found);
  char *text = files_read(NULL, path, &size, NULL);
  if (text) {
    put_text(p, number, text, size);
    return;
  }
  // Another program holds it. What it said last stays until it can be read
  known->is_certain = false;
  p->is_due = true;
}

// The standard library is what tcs was made with, and no mount replaces it.
static void take_standard_library(Project *p) {
  FileSource pack;
  FileError why;
  if (!files_pack(&pack, lub_tcs_system_pack, lub_tcs_system_pack_size, &why)) {
    SDL_Log("lub: the standard library: %s", why.text);
    abort();
  }
  for (int i = 0; i < pack.pack.count; i++) {
    const FilePackEntry *entry = &pack.pack.entries[i];
    char path[FILES_PATH_MAX];
    SDL_snprintf(path, sizeof path, "tcs-system/%.*s", (int)entry->name_len,
                 entry->name);
    char *text = (char *)checked(SDL_malloc((size_t)entry->size + 1));
    SDL_memcpy(text, entry->data, entry->size);
    text[entry->size] = 0;
    int32_t number = source_of(p, path, NULL, true);
    p->known[number].seen = CARRIED;
    p->known[number].is_certain = true;
    put_text(p, number, text, entry->size);
  }
  SDL_free((void *)pack.pack.entries);
}

static void forget_projects(Project *p) {
  for (int32_t i = 0; i < p->error_count; i++) {
    SDL_free((void *)p->errors[i].path);
    SDL_free((void *)p->errors[i].text);
  }
  p->error_count = 0;
  for (int32_t i = 0; i < p->project_count; i++)
    SDL_free(p->projects[i]);
  p->project_count = 0;
}

ProjectChange project_change(Project *p, bool all) {
  forget_projects(p);
  p->changed_count = 0;
  p->is_asked = p->is_due = false;
  p->looked = SDL_GetTicks();
  read_project(p, p->csproj);
  if (p->error_count > 0) {
    // What is missing may come to a place that nobody watches
    p->is_due = true;
    return (ProjectChange){NULL, 0, p->errors, p->error_count};
  }
  bool is_first = p->look++ == 0;
  if (is_first)
    take_standard_library(p);
  char dir[FILES_PATH_MAX];
  if (files_real_path(NULL, "cs-lib", dir, sizeof dir))
    find_sources(p, dir, "cs-lib", false, 0);
  else if (is_first)
    find_sources(p, "cs-lib", "cs-lib", true, 0);
  for (int32_t i = 0; i < p->project_count; i++) {
    path_dirname(p->projects[i], dir, sizeof dir);
    find_sources(p, dir, NULL, false, 0);
  }
  take_drafts(p);
  for (int32_t i = 0; i < p->count; i++)
    read_source(p, i);
  if (all) {
    p->changed_count = 0;
    for (int32_t i = 0; i < p->count; i++)
      if (p->sources[i].text)
        p->changed[p->changed_count++] = p->sources[i];
  }
  return (ProjectChange){p->changed, p->changed_count, NULL, 0};
}

// ---- project.h

Project *project_new(const char *csproj) {
  Project *p = (Project *)checked(SDL_calloc(1, sizeof(Project)));
  p->csproj = (char *)checked(SDL_strdup(csproj));
  path_basename_noext(csproj, p->name, sizeof p->name);
  path_dirname(csproj, p->dir, sizeof p->dir);
  p->watch = (Watch *)checked(watch_new());
  p->is_asked = true;
  return p;
}

void project_free(Project *p) {
  if (!p)
    return;
  forget_projects(p);
  SDL_free(p->projects);
  SDL_free(p->errors);
  for (int32_t i = 0; i < p->count; i++) {
    SDL_free((void *)p->sources[i].path);
    files_free((void *)p->sources[i].text);
    SDL_free(p->known[i].file);
  }
  for (int32_t i = 0; i < p->draft_count; i++) {
    SDL_free(p->drafts[i].file);
    SDL_free(p->drafts[i].text);
  }
  SDL_free(p->drafts);
  SDL_free(p->sources);
  SDL_free(p->known);
  SDL_free(p->changed);
  watch_free(p->watch);
  SDL_free(p->csproj);
  SDL_free(p);
}

const char *project_path(const Project *p) { return p->csproj; }
const char *project_name(const Project *p) { return p->name; }

bool project_may_have_changed(Project *p) {
  // Asked in any case: what is told now is seen by the look that comes
  bool is_told = watch_changed(p->watch);
  return is_told || p->is_asked ||
         (p->is_due && SDL_GetTicks() - p->looked >= AGAIN_MS);
}

void project_edit(Project *p, const char *path, const char *text) {
  char joined[FILES_PATH_MAX * 2], file[FILES_PATH_MAX];
  SDL_snprintf(joined, sizeof joined, "%s/%s", p->dir, path);
  files_normalize(joined, file, sizeof file);
  int32_t at = 0;
  while (at < p->draft_count && SDL_strcmp(p->drafts[at].file, file) != 0)
    at++;
  if (at < p->draft_count) {
    SDL_free(p->drafts[at].file);
    SDL_free(p->drafts[at].text);
    p->drafts[at] = p->drafts[--p->draft_count];
  }
  if (text) {
    p->drafts = (Draft *)checked(
        SDL_realloc(p->drafts, sizeof(Draft) * (size_t)(p->draft_count + 1)));
    p->drafts[p->draft_count++] = (Draft){(char *)checked(SDL_strdup(file)),
                                          (char *)checked(SDL_strdup(text))};
  }
  p->is_asked = true;
}

const SourceText *project_sources(const Project *p, int32_t *count) {
  *count = p->count;
  return p->sources;
}

const char *project_file(const Project *p, int32_t number) {
  return p->known[number].file;
}
