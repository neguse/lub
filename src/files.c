// The file layer (src/files.h).
#include "files.h"
#include <SDL3/SDL.h>

static FileMounts g_mounts;

static bool is_absolute(const char *p) {
  return p[0] == '/' || p[0] == '\\' || (p[0] && p[1] == ':');
}

void files_normalize(const char *in, char *out, size_t cap) {
  char buf[FILES_PATH_MAX];
  SDL_strlcpy(buf, in, sizeof(buf));
  for (char *c = buf; *c; c++)
    if (*c == '\\')
      *c = '/';
  // The first two separators of a UNC path (\\server\share) stay "//"
  bool unc = buf[0] == '/' && buf[1] == '/' && buf[2] != '/';
  bool absolute = buf[0] == '/';
  const char *seg[128];
  int n = 0;
  char *save = NULL;
  for (char *tok = SDL_strtok_r(buf, "/", &save); tok;
       tok = SDL_strtok_r(NULL, "/", &save)) {
    if (SDL_strcmp(tok, ".") == 0)
      continue;
    if (SDL_strcmp(tok, "..") == 0 && n > 0 && SDL_strcmp(seg[n - 1], "..")) {
      n--;
      continue;
    }
    if (n < 128)
      seg[n++] = tok;
  }
  size_t len = 0;
  out[0] = '\0';
  if (absolute)
    len = SDL_strlcpy(out, unc ? "//" : "/", cap);
  for (int i = 0; i < n && len < cap; i++)
    len += SDL_snprintf(out + len, cap - len, "%s%s", i ? "/" : "", seg[i]);
  if (n == 0 && !absolute)
    SDL_strlcpy(out, ".", cap);
}

void files_from_cwd(const char *arg, char *out, size_t cap) {
  char joined[FILES_PATH_MAX * 2];
  char *cwd = is_absolute(arg) ? NULL : SDL_GetCurrentDirectory();
  SDL_snprintf(joined, sizeof(joined), "%s%s", cwd ? cwd : "", arg);
  SDL_free(cwd);
  files_normalize(joined, out, cap);
}

static bool ends_with(const char *s, const char *suffix) {
  size_t ls = SDL_strlen(s), lf = SDL_strlen(suffix);
  return ls >= lf && SDL_strcasecmp(s + ls - lf, suffix) == 0;
}

// The directory part of an absolute, normalized path ("/a/b" -> "/a", "/a" ->
// "/")
static void parent_of(const char *path, char *out, size_t cap) {
  SDL_strlcpy(out, path, cap);
  char *slash = SDL_strrchr(out, '/');
  if (!slash)
    return;
  if (slash == out || (slash == out + 1 && out[0] == '/'))
    slash[1] = '\0';
  else
    *slash = '\0';
}

void files_project_dir(const char *entry, char *out, size_t cap) {
  char abs[FILES_PATH_MAX];
  files_from_cwd(entry, abs, sizeof(abs));
  parent_of(abs, out, cap);
  const char *base = SDL_strrchr(out, '/');
  if (ends_with(entry, ".tcsb") && base && SDL_strcmp(base, "/.lub") == 0) {
    char built_in[FILES_PATH_MAX];
    SDL_strlcpy(built_in, out, sizeof(built_in));
    parent_of(built_in, out, cap);
  }
}

// ---- Host directories ----

// The path of a host file: the directory joined with path, folded
static bool host_path(const FileSource *s, const char *path, char *out,
                      size_t cap) {
  char joined[FILES_PATH_MAX * 2];
  size_t n = SDL_strlen(s->host.dir);
  // A root directory ("/", "C:/") already ends with its separator
  if (n)
    SDL_snprintf(joined, sizeof(joined), "%s%s%s", s->host.dir,
                 s->host.dir[n - 1] == '/' ? "" : "/", path);
  else
    SDL_strlcpy(joined, path, sizeof(joined));
  if (SDL_strlen(joined) >= cap)
    return false;
  files_normalize(joined, out, cap);
  return true;
}

static void host_error(FileError *err, const char *what, const char *path) {
  if (err)
    SDL_snprintf(err->text, sizeof(err->text), "%s %s: %s", what, path,
                 SDL_GetError());
}

static bool host_stat(const FileSource *s, const char *path, FileStat *out) {
  char full[FILES_PATH_MAX];
  SDL_PathInfo info;
  *out = (FileStat){FILE_MISSING, 0, 0};
  if (!host_path(s, path, full, sizeof(full)) || !SDL_GetPathInfo(full, &info))
    return false;
  out->kind = info.type == SDL_PATHTYPE_DIRECTORY ? FILE_DIRECTORY
              : info.type == SDL_PATHTYPE_FILE    ? FILE_REGULAR
                                                  : FILE_MISSING;
  out->size = info.size;
  out->version = (int64_t)info.modify_time;
  return out->kind != FILE_MISSING;
}

static char *host_read(const FileSource *s, const char *path, size_t *len,
                       FileError *err) {
  char full[FILES_PATH_MAX];
  if (!host_path(s, path, full, sizeof(full))) {
    SDL_SetError("path too long");
    host_error(err, "cannot read", path);
    return NULL;
  }
  char *bytes = (char *)SDL_LoadFile(full, len);
  if (!bytes)
    host_error(err, "cannot read", full);
  return bytes;
}

static int compare_entries(const void *a, const void *b) {
  return SDL_strcmp(((const FileEntry *)a)->name, ((const FileEntry *)b)->name);
}

typedef struct HostListing {
  const char *dir;
  FileList *list;
  int cap;
  bool failed;
} HostListing;

static SDL_EnumerationResult SDLCALL host_entry(void *user, const char *dir,
                                                const char *name) {
  (void)dir;
  HostListing *h = (HostListing *)user;
  char full[FILES_PATH_MAX * 2];
  SDL_snprintf(full, sizeof(full), "%s/%s", h->dir, name);
  SDL_PathInfo info;
  if (!SDL_GetPathInfo(full, &info))
    return SDL_ENUM_CONTINUE;
  FileList *l = h->list;
  if (l->count == h->cap) {
    int cap = h->cap ? h->cap * 2 : 16;
    FileEntry *grown =
        (FileEntry *)SDL_realloc(l->entries, sizeof(FileEntry) * (size_t)cap);
    if (!grown) {
      h->failed = true;
      return SDL_ENUM_FAILURE;
    }
    l->entries = grown;
    h->cap = cap;
  }
  FileKind kind = info.type == SDL_PATHTYPE_DIRECTORY ? FILE_DIRECTORY
                  : info.type == SDL_PATHTYPE_FILE    ? FILE_REGULAR
                                                      : FILE_MISSING;
  char *copy = SDL_strdup(name);
  if (!copy) {
    h->failed = true;
    return SDL_ENUM_FAILURE;
  }
  l->entries[l->count++] = (FileEntry){copy, kind};
  return SDL_ENUM_CONTINUE;
}

static bool host_list(const FileSource *s, const char *path, FileList *out,
                      FileError *err) {
  char full[FILES_PATH_MAX];
  *out = (FileList){NULL, 0};
  SDL_PathInfo info;
  if (!host_path(s, path, full, sizeof(full)) ||
      !SDL_GetPathInfo(full, &info) || info.type != SDL_PATHTYPE_DIRECTORY) {
    if (err)
      SDL_snprintf(err->text, sizeof(err->text), "%s is not a directory", path);
    return false;
  }
  HostListing h = {full, out, 0, false};
  if (!SDL_EnumerateDirectory(full, host_entry, &h) || h.failed) {
    host_error(err, "cannot list", full);
    files_list_free(out);
    return false;
  }
  if (out->count > 1)
    SDL_qsort(out->entries, (size_t)out->count, sizeof(FileEntry),
              compare_entries);
  return true;
}

static bool host_real_path(const FileSource *s, const char *path, char *out,
                           size_t cap) {
  return host_path(s, path, out, cap);
}

static bool make_parents(const char *full, FileError *err) {
  char parent[FILES_PATH_MAX];
  parent_of(full, parent, sizeof(parent));
  if (SDL_strcmp(parent, full) == 0 || SDL_CreateDirectory(parent))
    return true;
  host_error(err, "cannot make the directory", parent);
  return false;
}

// Written to a temporary file next to it, then renamed over it, so that a
// reader never sees half of it
static bool host_write(const FileSource *s, const char *path, const void *data,
                       size_t len, FileError *err) {
  char full[FILES_PATH_MAX], temporary[FILES_PATH_MAX + 64];
  if (!host_path(s, path, full, sizeof(full))) {
    SDL_SetError("path too long");
    host_error(err, "cannot write", path);
    return false;
  }
  if (!make_parents(full, err))
    return false;
  SDL_snprintf(temporary, sizeof(temporary), "%s.lub-%" SDL_PRIu64 ".tmp", full,
               SDL_GetPerformanceCounter());
  SDL_IOStream *stream = SDL_IOFromFile(temporary, "wbx");
  if (!stream) {
    host_error(err, "cannot write", full);
    return false;
  }
  if (!SDL_SaveFile_IO(stream, data ? data : "", len, true) ||
      !SDL_RenamePath(temporary, full)) {
    host_error(err, "cannot write", full);
    SDL_RemovePath(temporary);
    return false;
  }
  return true;
}

static bool host_remove(const FileSource *s, const char *path, FileError *err) {
  char full[FILES_PATH_MAX];
  if (!host_path(s, path, full, sizeof(full)) || !SDL_RemovePath(full)) {
    host_error(err, "cannot remove", path);
    return false;
  }
  return true;
}

static const FileSourceOps host_ops = {host_stat,      host_read,  host_list,
                                       host_real_path, host_write, host_remove};

void files_host(FileSource *out, const char *dir) {
  out->ops = &host_ops;
  files_normalize(dir, out->host.dir, sizeof(out->host.dir));
  size_t n = SDL_strlen(out->host.dir);
  if (n > 1 && out->host.dir[n - 1] == '/')
    out->host.dir[n - 1] = '\0';
}

// Absolute paths
static const FileSource g_machine = {&host_ops, {""}};

// ---- Resolution ----

// The source of path and the path in it. false (with err) when a relative path
// has no root to go to.
static const FileSource *resolve(const FileSource *root, const char *path,
                                 char *rest, size_t cap, FileError *err) {
  char norm[FILES_PATH_MAX];
  files_normalize(path, norm, sizeof(norm));
  if (is_absolute(path)) {
    SDL_strlcpy(rest, norm, cap);
    return &g_machine;
  }
  const char *slash = SDL_strchr(norm, '/');
  size_t first = slash ? (size_t)(slash - norm) : SDL_strlen(norm);
  for (int i = 0; i < g_mounts.count; i++) {
    const FileMount *m = &g_mounts.items[i];
    if (SDL_strlen(m->prefix) == first &&
        SDL_strncmp(m->prefix, norm, first) == 0) {
      SDL_strlcpy(rest, norm[first] ? norm + first + 1 : "", cap);
      return &m->source;
    }
  }
  if (!root) {
    if (err)
      SDL_snprintf(err->text, sizeof(err->text),
                   "%s is relative, and there is no project to resolve it in",
                   path);
    return NULL;
  }
  SDL_strlcpy(rest, SDL_strcmp(norm, ".") == 0 ? "" : norm, cap);
  return root;
}

bool files_stat(const FileSource *root, const char *path, FileStat *out) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(root, path, rest, sizeof(rest), NULL);
  *out = (FileStat){FILE_MISSING, 0, 0};
  return s && s->ops->stat(s, rest, out);
}

char *files_read(const FileSource *root, const char *path, size_t *len,
                 FileError *err) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(root, path, rest, sizeof(rest), err);
  *len = 0;
  return s ? s->ops->read(s, rest, len, err) : NULL;
}

bool files_list(const FileSource *root, const char *path, FileList *out,
                FileError *err) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(root, path, rest, sizeof(rest), err);
  *out = (FileList){NULL, 0};
  return s && s->ops->list(s, rest, out, err);
}

void files_list_free(FileList *list) {
  for (int i = 0; i < list->count; i++)
    SDL_free(list->entries[i].name);
  SDL_free(list->entries);
  *list = (FileList){NULL, 0};
}

bool files_real_path(const FileSource *root, const char *path, char *out,
                     size_t cap) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(root, path, rest, sizeof(rest), NULL);
  return s && s->ops->real_path(s, rest, out, cap);
}

bool files_write(const FileSource *root, const char *path, const void *data,
                 size_t len, FileError *err) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(root, path, rest, sizeof(rest), err);
  return s && s->ops->write(s, rest, data, len, err);
}

bool files_remove(const FileSource *root, const char *path, FileError *err) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(root, path, rest, sizeof(rest), err);
  return s && s->ops->remove(s, rest, err);
}
