// The file layer (src/files.h).
#include "files.h"
#include <SDL3/SDL.h>
#include <string.h>

// The mounts of the app lub starts, and of an app another app opens (cs-lib)
static FileMounts g_mounts, g_opened, g_game;
// The project directory of the game lub edit opens (g_game), "" for none
static char g_game_dir[FILES_PATH_MAX];
static int compare_entries(const void *a, const void *b);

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

// Whether a relative path goes above its root
static bool climbs(const char *path) {
  if (is_absolute(path))
    return false;
  char norm[FILES_PATH_MAX];
  files_normalize(path, norm, sizeof(norm));
  // What is left of a normalized path that climbs starts with ".."
  return norm[0] == '.' && norm[1] == '.' && (norm[2] == '/' || !norm[2]);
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
static const FileSource g_machine = {&host_ops, {.host = {""}}};

// ---- Packs ----

// The entry named path, or NULL
static const FilePackEntry *pack_find(const FilePack *p, const char *path) {
  size_t n = SDL_strlen(path);
  int lo = 0, hi = p->count;
  while (lo < hi) {
    int mid = (lo + hi) / 2;
    const FilePackEntry *e = &p->entries[mid];
    size_t m = e->name_len < n ? e->name_len : n;
    int c = SDL_memcmp(e->name, path, m);
    if (c == 0)
      c = e->name_len < n ? -1 : e->name_len > n ? 1 : 0;
    if (c == 0)
      return e;
    if (c < 0)
      lo = mid + 1;
    else
      hi = mid;
  }
  return NULL;
}

// Whether entry e is under the directory path ("" is the top)
static bool pack_under(const FilePackEntry *e, const char *path, size_t n) {
  return n == 0 || (e->name_len > n && e->name[n] == '/' &&
                    SDL_memcmp(e->name, path, n) == 0);
}

static bool pack_is_dir(const FilePack *p, const char *path) {
  size_t n = SDL_strlen(path);
  for (int i = 0; i < p->count; i++)
    if (pack_under(&p->entries[i], path, n))
      return true;
  return false;
}

static bool pack_stat(const FileSource *s, const char *path, FileStat *out) {
  const FilePackEntry *e = pack_find(&s->pack, path);
  if (e)
    *out = (FileStat){FILE_REGULAR, e->size, e->crc};
  else if (pack_is_dir(&s->pack, path))
    *out = (FileStat){FILE_DIRECTORY, 0, 0};
  else
    *out = (FileStat){FILE_MISSING, 0, 0};
  return out->kind != FILE_MISSING;
}

static char *pack_read(const FileSource *s, const char *path, size_t *len,
                       FileError *err) {
  const FilePackEntry *e = pack_find(&s->pack, path);
  char *bytes = e ? (char *)SDL_malloc((size_t)e->size + 1) : NULL;
  if (!bytes) {
    if (err)
      SDL_snprintf(err->text, sizeof(err->text), "cannot read %s: %s", path,
                   e ? "out of memory" : "it is not in the pack");
    return NULL;
  }
  SDL_memcpy(bytes, e->data, e->size);
  bytes[e->size] = '\0';
  *len = e->size;
  return bytes;
}

static bool pack_list(const FileSource *s, const char *path, FileList *out,
                      FileError *err) {
  *out = (FileList){NULL, 0};
  size_t n = SDL_strlen(path);
  if (n && !pack_is_dir(&s->pack, path)) {
    if (err)
      SDL_snprintf(err->text, sizeof(err->text), "%s is not a directory", path);
    return false;
  }
  int cap = 0;
  for (int i = 0; i < s->pack.count; i++) {
    const FilePackEntry *e = &s->pack.entries[i];
    if (!pack_under(e, path, n))
      continue;
    const char *rest = e->name + (n ? n + 1 : 0);
    size_t rest_len = e->name_len - (size_t)(rest - e->name);
    const char *slash = (const char *)memchr(rest, '/', rest_len);
    size_t name_len = slash ? (size_t)(slash - rest) : rest_len;
    // A directory is named by each entry under it; the entries are sorted, so
    // those come one after another
    if (slash && out->count > 0 &&
        out->entries[out->count - 1].kind == FILE_DIRECTORY &&
        SDL_strlen(out->entries[out->count - 1].name) == name_len &&
        SDL_memcmp(out->entries[out->count - 1].name, rest, name_len) == 0)
      continue;
    if (out->count == cap) {
      cap = cap ? cap * 2 : 16;
      FileEntry *grown = (FileEntry *)SDL_realloc(
          out->entries, sizeof(FileEntry) * (size_t)cap);
      if (!grown) {
        files_list_free(out);
        return false;
      }
      out->entries = grown;
    }
    char *name = SDL_strndup(rest, name_len);
    if (!name) {
      files_list_free(out);
      return false;
    }
    out->entries[out->count++] =
        (FileEntry){name, slash ? FILE_DIRECTORY : FILE_REGULAR};
  }
  if (out->count > 1)
    SDL_qsort(out->entries, (size_t)out->count, sizeof(FileEntry),
              compare_entries);
  return true;
}

static bool pack_real_path(const FileSource *s, const char *path, char *out,
                           size_t cap) {
  (void)s;
  (void)path;
  (void)out;
  (void)cap;
  return false;
}

static bool pack_write(const FileSource *s, const char *path, const void *data,
                       size_t len, FileError *err) {
  (void)s;
  (void)path;
  (void)data;
  (void)len;
  if (err)
    SDL_strlcpy(err->text,
                "it is in a pack embedded in lub, which is read-only",
                sizeof(err->text));
  return false;
}

static bool pack_remove(const FileSource *s, const char *path, FileError *err) {
  return pack_write(s, path, NULL, 0, err);
}

static const FileSourceOps pack_ops = {pack_stat,      pack_read,  pack_list,
                                       pack_real_path, pack_write, pack_remove};

static uint32_t le16(const uint8_t *p) { return (uint32_t)p[0] | p[1] << 8; }
static uint32_t le32(const uint8_t *p) {
  return (uint32_t)p[0] | (uint32_t)p[1] << 8 | (uint32_t)p[2] << 16 |
         (uint32_t)p[3] << 24;
}

static int compare_pack_entries(const void *a, const void *b) {
  const FilePackEntry *x = (const FilePackEntry *)a;
  const FilePackEntry *y = (const FilePackEntry *)b;
  size_t m = x->name_len < y->name_len ? x->name_len : y->name_len;
  int c = SDL_memcmp(x->name, y->name, m);
  return c ? c : (x->name_len > y->name_len) - (x->name_len < y->name_len);
}

// The zip's end of central directory, the central directory, and for each
// entry its local header, which says where the data starts. Directory entries
// (a name ending with '/') are left out: a directory is what names are under.
bool files_pack(FileSource *out, const void *blob, size_t len, FileError *err) {
  const uint8_t *z = (const uint8_t *)blob;
  // The end record is the last 22 bytes, unless a comment (up to 65535
  // bytes) follows it
  const uint8_t *end = NULL;
  size_t lowest = len > 22 + 65535 ? len - 22 - 65535 : 0;
  for (size_t i = len >= 22 ? len - 21 : 0; !end && i-- > lowest;)
    if (le32(z + i) == 0x06054b50)
      end = z + i;
  if (!end) {
    SDL_strlcpy(err->text, "the pack is not a zip", sizeof(err->text));
    return false;
  }
  uint32_t count = le16(end + 10), dir_size = le32(end + 12),
           dir_at = le32(end + 16);
  if ((size_t)dir_at + dir_size > len) {
    SDL_strlcpy(err->text, "the pack's directory is outside it",
                sizeof(err->text));
    return false;
  }
  FilePackEntry *entries =
      (FilePackEntry *)SDL_calloc(count ? count : 1, sizeof(FilePackEntry));
  if (!entries) {
    SDL_strlcpy(err->text, "out of memory", sizeof(err->text));
    return false;
  }
  int n = 0;
  const uint8_t *c = z + dir_at, *dir_end = c + dir_size;
  for (uint32_t i = 0; i < count; i++) {
    if (c + 46 > dir_end || le32(c) != 0x02014b50)
      goto bad;
    uint32_t method = le16(c + 10), crc = le32(c + 16), packed = le32(c + 20),
             size = le32(c + 24), name_len = le16(c + 28),
             extra_len = le16(c + 30), comment_len = le16(c + 32),
             local_at = le32(c + 42);
    const char *name = (const char *)c + 46;
    if (c + 46 + name_len > dir_end || (size_t)local_at + 30 > len ||
        le32(z + local_at) != 0x04034b50)
      goto bad;
    size_t data_at = (size_t)local_at + 30 + le16(z + local_at + 26) +
                     le16(z + local_at + 28);
    c += 46 + name_len + extra_len + comment_len;
    if (name_len > 0 && name[name_len - 1] == '/')
      continue;
    if (method != 0 || packed != size) {
      SDL_snprintf(err->text, sizeof(err->text),
                   "%.*s in the pack is compressed (method %u): a pack holds "
                   "only stored entries",
                   (int)name_len, name, (unsigned)method);
      SDL_free(entries);
      return false;
    }
    if (data_at + size > len)
      goto bad;
    entries[n++] = (FilePackEntry){name, name_len, z + data_at, size, crc};
  }
  SDL_qsort(entries, (size_t)n, sizeof(FilePackEntry), compare_pack_entries);
  out->ops = &pack_ops;
  out->pack = (FilePack){entries, n};
  return true;
bad:
  SDL_strlcpy(err->text, "the pack is not a well-formed zip",
              sizeof(err->text));
  SDL_free(entries);
  return false;
}

// ---- Mounts ----

// Whether the first n bytes of s hold any of chars
static bool has_any(const char *s, size_t n, const char *chars) {
  for (size_t i = 0; i < n; i++)
    if (SDL_strchr(chars, s[i]))
      return true;
  return false;
}

static FileMount *mount_find(FileMounts *mounts, const char *prefix) {
  for (int i = 0; i < mounts->count; i++)
    if (SDL_strcmp(mounts->items[i].prefix, prefix) == 0)
      return &mounts->items[i];
  return NULL;
}

// A prefix is one segment, and not one that means something else
static bool prefix_ok(const char *prefix, size_t len) {
  return len > 0 && len < FILES_PREFIX_MAX && !has_any(prefix, len, "/\\:") &&
         !(len == 1 && prefix[0] == '.') &&
         !(len == 2 && prefix[0] == '.' && prefix[1] == '.') &&
         !(len == 4 && SDL_strncmp(prefix, "save", 4) == 0);
}

// One line of --mount
typedef struct Override {
  char prefix[FILES_PREFIX_MAX];
  char dir[FILES_PATH_MAX]; // absolute
} Override;

// Reads the lines "<prefix>=<dir>" of --mount into out
static bool read_overrides(const char *overrides, Override *out, int *count,
                           FileError *err) {
  *count = 0;
  for (const char *line = overrides; line && *line;) {
    const char *nl = SDL_strchr(line, '\n');
    size_t len = nl ? (size_t)(nl - line) : SDL_strlen(line);
    char arg[FILES_PATH_MAX];
    SDL_snprintf(arg, sizeof(arg), "%.*s", (int)len, line);
    line = nl ? nl + 1 : NULL;
    char *eq = SDL_strchr(arg, '=');
    size_t prefix_len = eq ? (size_t)(eq - arg) : 0;
    if (!eq || !eq[1] || !prefix_ok(arg, prefix_len)) {
      SDL_snprintf(err->text, sizeof(err->text),
                   "--mount %s: give <prefix>=<dir>, where the prefix is the "
                   "first segment of a path (cs-lib), and not ., .. or save",
                   arg);
      return false;
    }
    *eq = '\0';
    const char *prefix = arg, *dir = eq + 1;
    for (int i = 0; i < *count; i++) {
      if (SDL_strcmp(out[i].prefix, prefix) == 0) {
        SDL_snprintf(err->text, sizeof(err->text),
                     "--mount gives %s twice: a prefix has one source", prefix);
        return false;
      }
    }
    if (*count == FILES_MOUNTS_MAX) {
      SDL_strlcpy(err->text, "--mount: too many prefixes", sizeof(err->text));
      return false;
    }
    Override *o = &out[(*count)++];
    SDL_strlcpy(o->prefix, prefix, sizeof(o->prefix));
    files_from_cwd(dir, o->dir, sizeof(o->dir));
    SDL_PathInfo info;
    if (!SDL_GetPathInfo(o->dir, &info) ||
        info.type != SDL_PATHTYPE_DIRECTORY) {
      SDL_snprintf(err->text, sizeof(err->text),
                   "--mount %s=%s: %s is not a directory", prefix, dir, o->dir);
      return false;
    }
  }
  return true;
}

// The directory lub chooses for a mount of kind, made if missing
static bool default_target(FileMountKind kind, const char *app,
                           const char *state, char *out, size_t cap,
                           FileError *err) {
  if (kind == FILE_MOUNT_WORK_DIR) {
    char *cwd = SDL_GetCurrentDirectory();
    if (!cwd) {
      SDL_snprintf(err->text, sizeof(err->text),
                   "cannot read the working directory: %s", SDL_GetError());
      return false;
    }
    SDL_strlcpy(out, cwd, cap);
    SDL_free(cwd);
    return true;
  }
  // The run keeps its files to itself, as it does its saves (src/state_dir.h)
  if (state) {
    SDL_snprintf(out, cap, "%s/appdata/%s", state, app);
  } else {
#ifdef SDL_PLATFORM_WINDOWS
    // SDL's place (%APPDATA%) roams with the user: this data is the machine's
    const char *local = SDL_getenv("LOCALAPPDATA");
    if (!local || !*local) {
      SDL_strlcpy(err->text,
                  "AppData: LOCALAPPDATA is not set, so lub cannot find the "
                  "user's data directory",
                  sizeof(err->text));
      return false;
    }
    SDL_snprintf(out, cap, "%s\\%s", local, app);
#else
    char *pref = SDL_GetPrefPath("", app);
    if (!pref) {
      SDL_snprintf(err->text, sizeof(err->text),
                   "AppData: cannot find the user's data directory: %s",
                   SDL_GetError());
      return false;
    }
    SDL_strlcpy(out, pref, cap);
    SDL_free(pref);
#endif
  }
  if (!SDL_CreateDirectory(out)) {
    SDL_snprintf(err->text, sizeof(err->text), "cannot make %s: %s", out,
                 SDL_GetError());
    return false;
  }
  return true;
}

// The mount on prefix in mounts, added if missing. NULL when it is full
static FileMount *mount_put(FileMounts *mounts, const char *prefix,
                            FileError *err) {
  FileMount *m = mount_find(mounts, prefix);
  if (m)
    return m;
  if (mounts->count == FILES_MOUNTS_MAX) {
    SDL_strlcpy(err->text, "too many mounts", sizeof(err->text));
    return NULL;
  }
  m = &mounts->items[mounts->count++];
  SDL_strlcpy(m->prefix, prefix, sizeof(m->prefix));
  return m;
}

// One app's mounts: cs-lib on the pack embedded in lub, then the mounts
// project declares at the targets lub chooses for their kinds, then the
// overrides: every one when all, else those of cs-lib and of the prefixes
// project declares. A declared mount an override gives is not looked up, so
// its default directory is not made
static bool mount_app(FileMounts *out, const FileProject *project,
                      const Override *defaults, int ndefaults,
                      const Override *given, int ngiven, bool all,
                      const char *state, FileError *err) {
  FileMount *lib = &out->items[out->count++];
  SDL_strlcpy(lib->prefix, "cs-lib", sizeof(lib->prefix));
  FileError pack_err;
  if (!files_pack(&lib->source, lub_cs_lib_pack, lub_cs_lib_pack_size,
                  &pack_err)) {
    SDL_snprintf(err->text, sizeof(err->text), "cs-lib: %s", pack_err.text);
    return false;
  }
  for (int i = 0; project && i < project->count; i++) {
    const FileMountDecl *d = &project->mounts[i];
    size_t len = SDL_strlen(d->prefix);
    if (!prefix_ok(d->prefix, len) || SDL_strcmp(d->prefix, "cs-lib") == 0 ||
        mount_find(out, d->prefix)) {
      SDL_snprintf(err->text, sizeof(err->text),
                   "LubMount %s: the prefix is one segment of a path, given "
                   "once, and not cs-lib, ., .. or save",
                   d->prefix);
      return false;
    }
    FileMount *m = mount_put(out, d->prefix, err);
    if (!m)
      return false;
    bool overridden = false;
    for (int k = 0; k < ngiven; k++)
      overridden = overridden || SDL_strcmp(given[k].prefix, d->prefix) == 0;
    char dir[FILES_PATH_MAX];
    if (!overridden) {
      if (!default_target(d->kind, project->app, state, dir, sizeof(dir), err))
        return false;
      files_host(&m->source, dir);
    }
  }
  for (int k = 0; k < ndefaults; k++) {
    FileMount *m = mount_put(out, defaults[k].prefix, err);
    if (!m)
      return false;
    files_host(&m->source, defaults[k].dir);
  }
  for (int k = 0; k < ngiven; k++) {
    if (!all && !mount_find(out, given[k].prefix))
      continue;
    FileMount *m = mount_put(out, given[k].prefix, err);
    if (!m)
      return false;
    files_host(&m->source, given[k].dir);
  }
  return true;
}

bool files_mount(const FileMounting *m, FileError *err) {
  static bool mounted;
  if (mounted) {
    SDL_strlcpy(err->text, "the mounts are set once", sizeof(err->text));
    return false;
  }
  mounted = true;
  Override given[FILES_MOUNTS_MAX], defaults[FILES_MOUNTS_MAX];
  int ngiven = 0, ndefaults = 0;
  if (!read_overrides(m->overrides, given, &ngiven, err) ||
      !read_overrides(m->defaults, defaults, &ndefaults, err) ||
      !mount_app(&g_mounts, m->project, defaults, ndefaults, given, ngiven,
                 true, m->state, err))
    return false;
  g_opened.items[0] = g_mounts.items[0];
  g_opened.count = 1;
  if (!m->game_dir)
    return true;
  files_normalize(m->game_dir, g_game_dir, sizeof(g_game_dir));
  return mount_app(&g_game, m->game, NULL, 0, given, ngiven, false, m->state,
                   err);
}

void files_view(FileView *out, const char *dir, bool opened) {
  files_host(&out->root, dir);
  char norm[FILES_PATH_MAX];
  files_normalize(dir, norm, sizeof(norm));
  out->mounts = !opened                                          ? &g_mounts
                : g_game_dir[0] && !SDL_strcmp(norm, g_game_dir) ? &g_game
                                                                 : &g_opened;
}

void files_view_pack(FileView *out, const FileSource *pack) {
  out->root = *pack;
  out->mounts = &g_mounts;
}

// ---- Resolution ----

// The mount whose prefix is the first segment of norm, a folded relative path
static const FileMount *mount_of(const FileMounts *mounts, const char *norm) {
  const char *slash = SDL_strchr(norm, '/');
  size_t first = slash ? (size_t)(slash - norm) : SDL_strlen(norm);
  for (int i = 0; i < mounts->count; i++) {
    const FileMount *m = &mounts->items[i];
    if (SDL_strlen(m->prefix) == first &&
        SDL_strncmp(m->prefix, norm, first) == 0)
      return m;
  }
  return NULL;
}

// The source of path and the path in it. false (with err) when a relative path
// has no root to go to, or goes above it.
static const FileSource *resolve(const FileView *view, const char *path,
                                 char *rest, size_t cap, FileError *err) {
  char norm[FILES_PATH_MAX];
  files_normalize(path, norm, sizeof(norm));
  if (is_absolute(path)) {
    // A game names no place of the machine: what it can name is its view
    if (view) {
      if (err)
        SDL_snprintf(err->text, sizeof(err->text),
                     "%s is absolute: a game names a file by a path relative "
                     "to its project, or under a mount",
                     path);
      return NULL;
    }
    SDL_strlcpy(rest, norm, cap);
    return &g_machine;
  }
  const FileMount *m = mount_of(view ? view->mounts : &g_mounts, norm);
  if (m) {
    size_t first = SDL_strlen(m->prefix);
    SDL_strlcpy(rest, norm[first] ? norm + first + 1 : "", cap);
    return &m->source;
  }
  if (!view) {
    if (err)
      SDL_snprintf(err->text, sizeof(err->text),
                   "%s is relative, and there is no project to resolve it in",
                   path);
    return NULL;
  }
  if (climbs(path)) {
    if (err)
      SDL_snprintf(err->text, sizeof(err->text),
                   "%s is outside the project: a path cannot go above its root",
                   path);
    return NULL;
  }
  SDL_strlcpy(rest, SDL_strcmp(norm, ".") == 0 ? "" : norm, cap);
  return &view->root;
}

bool files_names(const FileView *view, const char *path, FileError *err) {
  char rest[FILES_PATH_MAX];
  return resolve(view, path, rest, sizeof(rest), err) != NULL;
}

bool files_mounted(const FileView *view, const char *path) {
  char norm[FILES_PATH_MAX];
  files_normalize(path, norm, sizeof(norm));
  return !is_absolute(path) &&
         mount_of(view ? view->mounts : &g_mounts, norm) != NULL;
}

// Whether dir, an absolute folded directory, holds path, and the rest of path
// in it ("" for dir itself)
static bool holds(const char *dir, const char *path, const char **rest) {
  size_t n = SDL_strlen(dir);
  // A root directory ("/", "C:/") already ends with its separator
  bool sep = n > 0 && dir[n - 1] == '/';
  if (SDL_strncmp(dir, path, n) != 0 || (path[n] && !sep && path[n] != '/'))
    return false;
  *rest = path + n + (path[n] == '/' ? 1 : 0);
  return true;
}

bool files_view_path(const FileView *view, const char *real, char *out,
                     size_t cap) {
  if (!is_absolute(real)) {
    SDL_strlcpy(out, real, cap);
    return true;
  }
  char norm[FILES_PATH_MAX];
  files_normalize(real, norm, sizeof(norm));
  // A mount is named before the root that holds the same directory
  const char *best = NULL, *best_prefix = NULL;
  size_t best_len = 0;
  const char *rest;
  for (int i = 0; i < view->mounts->count; i++) {
    const FileMount *m = &view->mounts->items[i];
    size_t n = SDL_strlen(m->source.host.dir);
    if (m->source.ops == &host_ops && (!best || n > best_len) &&
        holds(m->source.host.dir, norm, &rest)) {
      best = rest;
      best_len = n;
      best_prefix = m->prefix;
    }
  }
  size_t n = SDL_strlen(view->root.host.dir);
  if (view->root.ops == &host_ops && (!best || n > best_len) &&
      holds(view->root.host.dir, norm, &rest)) {
    best = rest;
    best_prefix = NULL;
  }
  if (!best)
    return false;
  if (best_prefix)
    SDL_snprintf(out, cap, "%s%s%s", best_prefix, *best ? "/" : "", best);
  else
    SDL_strlcpy(out, *best ? best : ".", cap);
  return true;
}

bool files_stat(const FileView *view, const char *path, FileStat *out) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(view, path, rest, sizeof(rest), NULL);
  *out = (FileStat){FILE_MISSING, 0, 0};
  return s && s->ops->stat(s, rest, out);
}

char *files_read(const FileView *view, const char *path, size_t *len,
                 FileError *err) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(view, path, rest, sizeof(rest), err);
  *len = 0;
  return s ? s->ops->read(s, rest, len, err) : NULL;
}

bool files_list(const FileView *view, const char *path, FileList *out,
                FileError *err) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(view, path, rest, sizeof(rest), err);
  *out = (FileList){NULL, 0};
  return s && s->ops->list(s, rest, out, err);
}

void files_free(void *bytes) { SDL_free(bytes); }

void files_list_free(FileList *list) {
  for (int i = 0; i < list->count; i++)
    SDL_free(list->entries[i].name);
  SDL_free(list->entries);
  *list = (FileList){NULL, 0};
}

bool files_real_path(const FileView *view, const char *path, char *out,
                     size_t cap) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(view, path, rest, sizeof(rest), NULL);
  return s && s->ops->real_path(s, rest, out, cap);
}

// A pack says why it refuses, and this names the path the game gave
static bool refused(const FileSource *s, const char *what, const char *path,
                    FileError *err) {
  if (s->ops == &pack_ops && err) {
    char why[sizeof(err->text)];
    SDL_strlcpy(why, err->text, sizeof(why));
    SDL_snprintf(err->text, sizeof(err->text), "cannot %s %s: %s", what, path,
                 why);
  }
  return false;
}

bool files_write(const FileView *view, const char *path, const void *data,
                 size_t len, FileError *err) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(view, path, rest, sizeof(rest), err);
  return s && (s->ops->write(s, rest, data, len, err) ||
               refused(s, "write", path, err));
}

bool files_remove(const FileView *view, const char *path, FileError *err) {
  char rest[FILES_PATH_MAX];
  const FileSource *s = resolve(view, path, rest, sizeof(rest), err);
  return s && (s->ops->remove(s, rest, err) || refused(s, "remove", path, err));
}
