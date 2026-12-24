// C API of Io and Png.
// The runtime owns the file cache (the version of the file layer as the fast
// path + a content-hash version) and the loaders. The cache is keyed by path,
// and what it holds stays until the end of the frame when it is replaced.
#include "api_internal.h"
#include "backend.h"
#include "gltf.h"
#include "state_dir.h"
#include "stb_image.h"
#include "stb_image_write.h"
#include <SDL3/SDL.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// PNG in memory, from stb_image_write.h (src/stb_impl.c). Release with free.
unsigned char *stbi_write_png_to_mem(const unsigned char *pixels,
                                     int stride_bytes, int x, int y, int n,
                                     int *out_len);

uint64_t lub_io_fnv1a64(const void *data, size_t len) {
  uint64_t h = 0xcbf29ce484222325ULL;
  const unsigned char *p = (const unsigned char *)data;
  for (size_t i = 0; i < len; ++i) {
    h ^= p[i];
    h *= 0x100000001b3ULL;
  }
  return h;
}

// -------------------------------------------------------- save directory
// save/<name>/<file> refers to the user's save location.
// On native, it is under <name> of SDL_GetPrefPath without an organization name
// (Linux: $XDG_DATA_HOME/<name>/, Windows: %APPDATA%\<name>\), or with a
// state directory (src/state_dir.h) save/<name>/ in it. On web, it is
// under /save/<name>/, which is synced to IndexedDB, and it stays Pending until
// it has been read from IndexedDB. When IndexedDB is unavailable, saving to a
// location that does not persist is not allowed, and both loading and saving
// fail with an error. The name and each file path segment must not be empty,
// ".", or ".." (to stay inside the save location).

typedef enum SavePath {
  SAVE_NONE,
  SAVE_OK,
  SAVE_INVALID,
  SAVE_PENDING,
  SAVE_UNAVAILABLE
} SavePath;

#ifdef __EMSCRIPTEN__
#include <emscripten.h>
// clang-format off
EM_JS(void, save_mount_js, (void), {
  Module.lubSave = { state: 0, busy: false, dirty: false };
  try {
    FS.mkdirTree('/save');
    FS.mount(IDBFS, {}, '/save');
  } catch (e) {
    console.error('[lub] save directory:', e);
    Module.lubSave.state = 2;
    return;
  }
  FS.syncfs(true, function (e) {
    if (e) console.error('[lub] save directory:', e);
    Module.lubSave.state = e ? 2 : 1;
  });
});
// 0 is loading, 1 is available, 2 is unavailable.
EM_JS(int, save_state_js, (void), {
  return Module.lubSave.state;
});
// If another save comes in while writing, write again after the current write finishes (syncfs is not run concurrently).
EM_JS(void, save_flush_js, (void), {
  var s = Module.lubSave;
  if (s.busy) {
    s.dirty = true;
    return;
  }
  s.busy = true;
  var run = function () {
    FS.syncfs(false, function (e) {
      if (e) console.error('[lub] save directory:', e);
      if (s.dirty) {
        s.dirty = false;
        run();
      } else {
        s.busy = false;
      }
    });
  };
  run();
});
// clang-format on
#endif

static bool save_segment_ok(const char *s, size_t n) {
  if (n == 0 || (n == 1 && s[0] == '.') ||
      (n == 2 && s[0] == '.' && s[1] == '.'))
    return false;
  for (size_t i = 0; i < n; ++i)
    if (s[i] == '\\' || s[i] == ':')
      return false;
  return true;
}

// true if every '/'-separated segment passes save_segment_ok.
static bool save_segments_ok(const char *s) {
  for (;;) {
    const char *end = strchr(s, '/');
    if (!save_segment_ok(s, end ? (size_t)(end - s) : strlen(s)))
      return false;
    if (!end)
      return true;
    s = end + 1;
  }
}

// If path starts with save/, write the path in the save location to out.
static SavePath save_resolve(const char *path, char *out, size_t cap) {
  if (strncmp(path, "save/", 5) != 0)
    return SAVE_NONE;
  const char *name = path + 5;
  const char *slash = strchr(name, '/');
  if (!slash || !save_segment_ok(name, (size_t)(slash - name)))
    return SAVE_INVALID;
  const char *rest = slash + 1;
  for (const char *seg = rest;;) {
    const char *end = strchr(seg, '/');
    size_t seg_len = end ? (size_t)(end - seg) : strlen(seg);
    if (!save_segment_ok(seg, seg_len))
      return SAVE_INVALID;
    if (!end)
      break;
    seg = end + 1;
  }
#ifdef __EMSCRIPTEN__
  static bool mounted;
  if (!mounted) {
    mounted = true;
    save_mount_js();
  }
  int state = save_state_js();
  if (state == 0)
    return SAVE_PENDING;
  if (state == 2)
    return SAVE_UNAVAILABLE;
  int n = SDL_snprintf(out, cap, "/%s", path);
#else
  // The run keeps its saves to itself: the path as the game wrote it, in the
  // state directory. Directories are made when a file is saved
  if (state_dir()) {
    int n = SDL_snprintf(out, cap, "%s/%s", state_dir(), path);
    return n > 0 && (size_t)n < cap ? SAVE_OK : SAVE_INVALID;
  }
  size_t name_len = (size_t)(slash - name);
  char app_name[256];
  if (name_len >= sizeof(app_name))
    return SAVE_INVALID;
  memcpy(app_name, name, name_len);
  app_name[name_len] = '\0';
  char *base = SDL_GetPrefPath("", app_name);
  if (!base)
    return SAVE_INVALID;
  int n = SDL_snprintf(out, cap, "%s%s", base, rest);
  SDL_free(base);
#endif
  return n > 0 && (size_t)n < cap ? SAVE_OK : SAVE_INVALID;
}

// ------------------------------------------------------------ file cache

typedef enum IoKind { IO_TEXT = 1, IO_GLTF, IO_PNG } IoKind;

typedef struct IoEntry {
  char *path;
  IoKind kind;
  // The frame (App.declare_epoch) in which the file was looked at. All that a
  // game asks in one frame gets the same answer. 0: look again.
  uint64_t looked;
  // That answer
  LubIoStatus status;
  int32_t version;
  char error[512];
  bool gives; // Whether the contents are given out
  // What the file was when it was read (FILE_MISSING: read it again)
  FileStat read;
  uint64_t hash;
  bool parsed_ok; // Whether the parsed contents are valid
  // parsed (per kind)
  uint8_t *bytes; // TEXT: contents (NUL-terminated). Others: unused
  size_t bytes_len;
  GltfMesh *gltf;
  LubGltfPrimitive *gltf_prims; // points into the gltf arrays
  uint8_t *pixels;
  int32_t w, h, stride;
  struct IoEntry *next;
} IoEntry;

#define IO_BUCKETS 64

struct IoCache {
  IoEntry *buckets[IO_BUCKETS];
};

// TEXT bytes come from the file layer (SDL_malloc)
static void sdl_free(void *p) { SDL_free(p); }

static void io_entry_free_parsed(IoEntry *e) {
  SDL_free(e->bytes);
  e->bytes = NULL;
  e->bytes_len = 0;
  gltf_free(e->gltf);
  e->gltf = NULL;
  free(e->gltf_prims);
  e->gltf_prims = NULL;
  if (e->pixels)
    stbi_image_free(e->pixels);
  e->pixels = NULL;
  e->parsed_ok = false;
}

static void gltf_free_any(void *m) { gltf_free((GltfMesh *)m); }

// Before replacing the contents on reload, hand the old contents over until the
// end of the frame: what was given out earlier in the same frame points into
// them.
static void io_entry_retire_parsed(App *app, IoEntry *e) {
  app_frame_garbage_push_fn(app, e->bytes, sdl_free);
  app_frame_garbage_push_fn(app, e->gltf, gltf_free_any);
  app_frame_garbage_push(app, e->gltf_prims);
  app_frame_garbage_push_fn(app, e->pixels, stbi_image_free);
  e->bytes = NULL;
  e->bytes_len = 0;
  e->gltf = NULL;
  e->gltf_prims = NULL;
  e->pixels = NULL;
  e->parsed_ok = false;
}

void api_io_shutdown(App *app) {
  struct IoCache *c = app->io_cache;
  if (!c)
    return;
  for (int i = 0; i < IO_BUCKETS; ++i) {
    IoEntry *e = c->buckets[i];
    while (e) {
      IoEntry *n = e->next;
      io_entry_free_parsed(e);
      free(e->path);
      free(e);
      e = n;
    }
  }
  free(c);
  app->io_cache = NULL;
}

static IoEntry *io_entry_get(App *app, const char *path, IoKind kind,
                             bool create) {
  if (!app->io_cache) {
    app->io_cache = (struct IoCache *)calloc(1, sizeof(struct IoCache));
    if (!app->io_cache)
      return NULL;
  }
  uint32_t h = (uint32_t)lub_io_fnv1a64(path, strlen(path)) & (IO_BUCKETS - 1);
  for (IoEntry *e = app->io_cache->buckets[h]; e; e = e->next)
    if (e->kind == kind && strcmp(e->path, path) == 0)
      return e;
  if (!create)
    return NULL;
  IoEntry *e = (IoEntry *)calloc(1, sizeof(IoEntry));
  if (!e)
    return NULL;
  e->path = strdup(path);
  e->kind = kind;
  e->next = app->io_cache->buckets[h];
  app->io_cache->buckets[h] = e;
  return e;
}

// On export, copy the files the game read to the same relative paths in the
// snapshot (the player uses the snapshot as the root and reads the same
// paths), also those of cs-lib, which that player may not carry. What is under
// a mount that the project declares is the user's, and left out. A prefix that
// only this run was given is not there, so a game that needs it cannot be
// shipped.
static void export_read(const FileView *view, const char *path,
                        const uint8_t *bytes, size_t len) {
#ifdef __EMSCRIPTEN__
  (void)view;
  (void)path;
  (void)bytes;
  (void)len;
#else
  const FileMount *mount = files_mounted(view, path);
  if (!mount || !strcmp(mount->prefix, "cs-lib")) {
    export_record(path, bytes, len);
  } else if (!mount->declared && export_active()) {
    SDL_Log("export: %s was read through --mount %s, which the exported game "
            "does not have: put the file in the game's directory",
            path, mount->prefix);
    export_fail();
  }
#endif
}

static bool exporting(void) {
#ifdef __EMSCRIPTEN__
  return false;
#else
  return export_active();
#endif
}

// Below 0, which tells it from the numbers that a game counts (see
// src/versions.c).
static int32_t version_of(uint64_t hash) {
  return (int32_t)((uint32_t)(hash ^ (hash >> 32)) | 0x80000000u);
}

// What a look at the file came to.
static void io_answer(IoEntry *e, LubIoStatus status, int32_t version,
                      const char *error, bool gives) {
  e->status = status;
  e->version = version;
  SDL_strlcpy(e->error, error, sizeof(e->error));
  e->gives = gives;
}

// The contents could not be read or understood: the ones before stay.
static void io_keep(IoEntry *e, const char *error) {
  io_answer(e, LUB_IO_STATUS_ERROR, e->parsed_ok ? version_of(e->hash) : 0,
            error, e->parsed_ok);
}

// true if all external gltf buffers (.bin / .glb) exist (copied to the snapshot
// during export). If any is missing, write its path to missing and return
// false.
static bool gltf_deps_ready(const FileView *view, const char *path,
                            const uint8_t *src, size_t len, char *missing,
                            size_t missing_cap) {
  const char *base_end = strrchr(path, '/');
  size_t base_len = base_end ? (size_t)(base_end - path + 1) : 0;
  const char *p = (const char *)src;
  const char *end = p + len;
  static char dep_buf[1024];
  while ((p = strstr(p, "\"uri\"")) != NULL && p < end) {
    p += 5;
    while (p < end && (*p == ' ' || *p == ':' || *p == '\t'))
      p++;
    if (p >= end || *p != '"')
      continue;
    p++;
    const char *q = memchr(p, '"', (size_t)(end - p));
    if (!q)
      break;
    size_t ul = (size_t)(q - p);
    bool blocking = (ul > 4 && strncmp(q - 4, ".bin", 4) == 0) ||
                    (ul > 4 && strncmp(q - 4, ".glb", 4) == 0);
    bool requestable = ul > 0 && p[0] != '/' && strncmp(p, "data:", 5) != 0 &&
                       strncmp(p, "http:", 5) != 0 &&
                       strncmp(p, "https:", 6) != 0;
    if (blocking && requestable && base_len + ul < sizeof(dep_buf)) {
      memcpy(dep_buf, path, base_len);
      memcpy(dep_buf + base_len, p, ul);
      dep_buf[base_len + ul] = '\0';
      FileStat dep_stat;
      if (!files_stat(view, dep_buf, &dep_stat) ||
          dep_stat.kind != FILE_REGULAR) {
        SDL_strlcpy(missing, dep_buf, missing_cap);
        return false;
      }
      if (exporting()) {
        size_t dep_len = 0;
        char *dep = files_read(view, dep_buf, &dep_len, NULL);
        if (dep)
          export_read(view, dep_buf, (const uint8_t *)dep, dep_len);
        SDL_free(dep);
      }
    }
    p = q + 1;
  }
  return true;
}

static void optional_str(const char *text, bool *has, LubStr *out) {
  *has = text != NULL;
  *out = lub_str_c(text);
}

// NULL when there is no memory for it.
static LubGltfPrimitive *gltf_view(const GltfMesh *m) {
  LubGltfPrimitive *prims = (LubGltfPrimitive *)calloc(
      m->primitive_count ? m->primitive_count : 1, sizeof(LubGltfPrimitive));
  if (!prims)
    return NULL;
  for (int i = 0; i < m->primitive_count; ++i) {
    const GltfPrimitive *p = &m->primitives[i];
    LubGltfPrimitive *v = &prims[i];
    int32_t n = p->vert_count;
    v->mesh.positions = (const LubVec3 *)p->positions;
    v->mesh.positions_count = n;
    v->mesh.normals = (const LubVec3 *)p->normals;
    v->mesh.normals_count = p->normals ? n : 0;
    v->mesh.uvs = (const LubVec2 *)p->uvs;
    v->mesh.uvs_count = p->uvs ? n : 0;
    v->mesh.tangents = (const LubVec4 *)p->tangents;
    v->mesh.tangents_count = p->tangents ? n : 0;
    v->mesh.indices = (const int32_t *)p->indices;
    v->mesh.indices_count = p->indices ? p->index_count : 0;
    if (n > 0)
      v->mesh.bounds_min = v->mesh.bounds_max = v->mesh.positions[0];
    for (int32_t k = 1; k < n; ++k) {
      LubVec3 at = v->mesh.positions[k];
      LubVec3 *lo = &v->mesh.bounds_min, *hi = &v->mesh.bounds_max;
      *lo = (LubVec3){SDL_min(lo->x, at.x), SDL_min(lo->y, at.y),
                      SDL_min(lo->z, at.z)};
      *hi = (LubVec3){SDL_max(hi->x, at.x), SDL_max(hi->y, at.y),
                      SDL_max(hi->z, at.z)};
    }
    v->material_index = p->material_index;
    if (p->material_index < 0 || p->material_index >= m->material_count)
      continue;
    const GltfMaterial *g = &m->materials[p->material_index];
    LubGltfMaterial *to = &v->material;
    v->has_material = true;
    to->base_color =
        (LubColor){g->base_color_factor[0], g->base_color_factor[1],
                   g->base_color_factor[2], g->base_color_factor[3]};
    to->metallic = g->metallic_factor;
    to->roughness = g->roughness_factor;
    to->normal_scale = g->normal_scale;
    to->alpha_mode = (LubGltfAlphaMode)g->alpha_mode;
    to->alpha_cutoff = g->alpha_cutoff;
    to->double_sided = g->double_sided;
    optional_str(g->name, &to->has_name, &to->name);
    optional_str(g->base_color_path, &to->has_base_color_path,
                 &to->base_color_path);
    optional_str(g->metallic_roughness_path, &to->has_metallic_roughness_path,
                 &to->metallic_roughness_path);
    optional_str(g->normal_path, &to->has_normal_path, &to->normal_path);
  }
  return prims;
}

// Looks at the file of the entry, and reads it when it has changed.
// save: the file is in the save location, so view is NULL and file absolute.
static void io_look(App *app, IoEntry *e, const FileView *view,
                    const char *file, bool save) {
  FileStat st;
  if (!files_stat(view, file, &st) || st.kind != FILE_REGULAR) {
    // A path the game cannot name says why
    FileError why;
    io_answer(e, LUB_IO_STATUS_ERROR, 0,
              files_names(view, file, &why) ? "missing" : why.text, false);
    e->read.kind = FILE_MISSING;
    return;
  }
  // Two files can have one time (from one archive), so the size counts too
  if (e->read.kind == FILE_REGULAR && e->read.version == st.version &&
      e->read.size == st.size)
    return;
  e->read.kind = FILE_MISSING;
  size_t len = 0;
  uint8_t *bytes = (uint8_t *)files_read(view, file, &len, NULL);
  if (!bytes) {
    io_keep(e, "missing");
    return;
  }
  if (!save)
    export_read(view, e->path, bytes, len);
  uint64_t hash = lub_io_fnv1a64(bytes, len);
  if (e->parsed_ok && e->hash == hash) {
    e->read = st;
    SDL_free(bytes);
    io_answer(e, LUB_IO_STATUS_READY, version_of(hash), "", true);
    return;
  }

  char err[512] = "";
  switch (e->kind) {
  case IO_TEXT: {
    io_entry_retire_parsed(app, e);
    e->bytes = bytes;
    e->bytes_len = len;
    bytes = NULL;
    e->parsed_ok = true;
    break;
  }
  case IO_GLTF: {
    size_t pl = strlen(e->path);
    bool is_json = pl > 5 && strcmp(e->path + pl - 5, ".gltf") == 0;
    // External buffers under save/ are not exported, so skip the pre-check;
    // gltf_load checks that they do not leave the save location and reads them
    if (!save && is_json &&
        !gltf_deps_ready(view, e->path, bytes, len, err, sizeof(err)))
      break;
    GltfMesh *m = gltf_load(view, file, bytes, len, e->path,
                            save ? save_segments_ok : NULL, err, sizeof(err));
    if (!m)
      break;
    LubGltfPrimitive *prims = gltf_view(m);
    if (!prims) {
      gltf_free(m);
      snprintf(err, sizeof(err), "load_gltf: out of memory");
      break;
    }
    io_entry_retire_parsed(app, e);
    e->gltf = m;
    e->gltf_prims = prims;
    e->parsed_ok = true;
    break;
  }
  case IO_PNG: {
    int w = 0, h = 0;
    unsigned char *px =
        stbi_load_from_memory(bytes, (int)len, &w, &h, NULL, STBI_rgb_alpha);
    if (!px) {
      snprintf(err, sizeof(err), "png_load failed: %s", stbi_failure_reason());
      // The same bytes fail again. A glTF is tried again, because it also takes
      // other files.
      e->read = st;
      break;
    }
    io_entry_retire_parsed(app, e);
    e->pixels = px;
    e->w = w;
    e->h = h;
    e->stride = w * STBI_rgb_alpha;
    e->parsed_ok = true;
    break;
  }
  }
  SDL_free(bytes);
  if (err[0]) {
    io_keep(e, err);
    return;
  }
  e->read = st;
  e->hash = hash;
  io_answer(e, LUB_IO_STATUS_READY, version_of(hash), "", true);
}

// What every Load gives beside the contents.
typedef struct IoResult {
  LubIoStatus status;
  int32_t version;
  bool has_error;
  LubStr error;
} IoResult;

static IoEntry *io_refuse(IoResult *r, const char *error) {
  r->has_error = true;
  r->error = lub_str_c(error);
  return NULL;
}

// Shared by all loaders: the entry with the contents, or NULL when there are
// none. r receives status, version and error.
static IoEntry *io_refresh(App *app, LubStr path_s, IoKind kind, IoResult *r) {
  char path[1024];
  *r = (IoResult){.status = LUB_IO_STATUS_ERROR};
  if (!lub_str_copy(path_s, path, sizeof(path)))
    return io_refuse(r, "path too long");
  char save_file[1024];
  SavePath save = save_resolve(path, save_file, sizeof(save_file));
  if (save == SAVE_INVALID)
    return io_refuse(r, "invalid save path");
  if (save == SAVE_PENDING) {
    r->status = LUB_IO_STATUS_PENDING;
    return NULL;
  }
  if (save == SAVE_UNAVAILABLE)
    return io_refuse(r, "the save directory is not available");
  IoEntry *e = io_entry_get(app, path, kind, true);
  if (!e)
    return io_refuse(r, "out of memory");
  if (e->looked != app->declare_epoch) {
    // A save is a file of this machine (absolute); the rest goes through the
    // file layer in the app's view
    if (save == SAVE_OK)
      io_look(app, e, NULL, save_file, true);
    else
      io_look(app, e, &app->view, path, false);
    e->looked = app->declare_epoch;
  }
  *r = (IoResult){e->status, e->version, e->error[0] != '\0',
                  lub_api_frame_str(app, e->error)};
  return e->gives ? e : NULL;
}

LubStatus lub_io_load_text(LubContext *ctx, LubStr path, LubLoadedText *out) {
  IoResult r;
  const IoEntry *e = io_refresh(lub_api_app(ctx), path, IO_TEXT, &r);
  *out = (LubLoadedText){e != NULL, {"", 0},     r.version,
                         r.status,  r.has_error, r.error};
  if (e)
    out->text = (LubStr){(const char *)e->bytes, (int32_t)e->bytes_len};
  return LUB_OK;
}

LubStatus lub_io_load_bytes(LubContext *ctx, LubStr path, LubLoadedBytes *out) {
  App *app = lub_api_app(ctx);
  IoResult r;
  const IoEntry *e = io_refresh(app, path, IO_TEXT, &r);
  *out = (LubLoadedBytes){e != NULL, {0, 0},      r.version,
                          r.status,  r.has_error, r.error};
  if (e)
    out->data = lub_api_bytes(app, e->bytes, (int32_t)e->bytes_len);
  return LUB_OK;
}

LubStatus lub_io_load_gltf(LubContext *ctx, LubStr path, LubLoadedGltf *out) {
  IoResult r;
  const IoEntry *e = io_refresh(lub_api_app(ctx), path, IO_GLTF, &r);
  *out = (LubLoadedGltf){NULL, 0, r.version, r.status, r.has_error, r.error};
  if (e) {
    out->primitives = e->gltf_prims;
    out->primitives_count = e->gltf->primitive_count;
  }
  return LUB_OK;
}

LubStatus lub_png_load(LubContext *ctx, LubStr path, LubLoadedImage *out) {
  App *app = lub_api_app(ctx);
  IoResult r;
  const IoEntry *e = io_refresh(app, path, IO_PNG, &r);
  *out = (LubLoadedImage){.format = LUB_GFX_PIXEL_FORMAT_RGBA8,
                          .version = r.version,
                          .status = r.status,
                          .has_error = r.has_error,
                          .error = r.error};
  if (e) {
    out->has_pixels = true;
    out->pixels = lub_api_bytes(app, e->pixels, e->stride * e->h);
    out->width = e->w;
    out->height = e->h;
    out->stride = e->stride;
  }
  return LUB_OK;
}

// Where the functions below look: a save is its file on this machine
// (absolute), the rest goes through the file layer in the app's view. false
// when path is a save path that is not there now (invalid, still loading,
// unavailable): why is in err.
static bool io_where(App *app, LubStr path, const FileView **view, char *file,
                     size_t cap, FileError *err) {
  char key[1024];
  if ((path.len > 0 && memchr(path.ptr, 0, (size_t)path.len)) ||
      !lub_str_copy(path, key, sizeof(key))) {
    SDL_strlcpy(err->text, "invalid path", sizeof(err->text));
    return false;
  }
  SavePath save = save_resolve(key, file, cap);
  if (save == SAVE_NONE) {
    SDL_strlcpy(file, key, cap);
    *view = &app->view;
    return true;
  }
  *view = NULL;
  if (save == SAVE_OK)
    return true;
  SDL_strlcpy(err->text,
              save == SAVE_PENDING ? "the save directory is still loading"
              : save == SAVE_UNAVAILABLE
                  ? "the save directory is not available"
                  : "invalid save path (save/<name>/<file>)",
              sizeof(err->text));
  return false;
}

// The game changed the file, and gets the new contents in this frame already.
static void io_look_again(App *app, LubStr path) {
  if (!app->io_cache)
    return;
  for (int i = 0; i < IO_BUCKETS; ++i)
    for (IoEntry *e = app->io_cache->buckets[i]; e; e = e->next)
      if (lub_str_eq(path, e->path)) {
        e->looked = 0;
        e->read.kind = FILE_MISSING;
      }
}

// Writes the file of a game path, which the next Load reads again. LUB_NONE,
// or the reason in out.
static LubStatus io_write(App *app, LubStr path, const void *data, size_t size,
                          LubStr *out) {
  const FileView *view;
  char file[1024];
  FileError err;
  if (!io_where(app, path, &view, file, sizeof(file), &err) ||
      !files_write(view, file, data, size, &err)) {
    *out = lub_api_frame_str(app, err.text);
    return LUB_OK;
  }
  io_look_again(app, path);
#ifdef __EMSCRIPTEN__
  if (!view)
    save_flush_js();
#endif
  return LUB_NONE;
}

LubStatus lub_io_save_text(LubContext *ctx, LubStr path, LubStr text,
                           LubStr *out) {
  return io_write(lub_api_app(ctx), path, text.ptr, (size_t)text.len, out);
}

LubStatus lub_io_stat(LubContext *ctx, LubStr path, LubFileStat *out) {
  const FileView *view;
  char file[1024];
  FileError err;
  FileStat st;
  *out = (LubFileStat){LUB_IO_KIND_MISSING, 0, 0};
  if (io_where(lub_api_app(ctx), path, &view, file, sizeof(file), &err) &&
      files_stat(view, file, &st))
    *out = (LubFileStat){st.kind == FILE_DIRECTORY ? LUB_IO_KIND_DIRECTORY
                                                   : LUB_IO_KIND_FILE,
                         st.size > INT32_MAX ? INT32_MAX : (int32_t)st.size,
                         version_of((uint64_t)st.version ^ st.size)};
  return LUB_OK;
}

LubStatus lub_io_list_directory(LubContext *ctx, LubStr path,
                                const LubIoEntry **out, int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const FileView *view;
  char file[1024];
  FileError err;
  FileList list;
  if (!io_where(app, path, &view, file, sizeof(file), &err) ||
      !files_list(view, file, &list, &err))
    return LUB_NONE;
  LubIoEntry *entries = (LubIoEntry *)lub_api_frame_memory(
      app, (size_t)list.count * sizeof(*entries));
  for (int i = 0; i < list.count; i++)
    entries[i] = (LubIoEntry){lub_api_frame_str(app, list.entries[i].name),
                              list.entries[i].stat.kind == FILE_DIRECTORY
                                  ? LUB_IO_KIND_DIRECTORY
                                  : LUB_IO_KIND_FILE};
  *out = entries;
  *out_count = list.count;
  files_list_free(&list);
  return LUB_OK;
}

LubStatus lub_io_remove(LubContext *ctx, LubStr path, LubStr *out) {
  App *app = lub_api_app(ctx);
  const FileView *view;
  char file[1024];
  FileError err;
  FileStat st;
  if (io_where(app, path, &view, file, sizeof(file), &err)) {
    if (!files_stat(view, file, &st) && files_names(view, file, &err))
      SDL_snprintf(err.text, sizeof(err.text), "%s does not exist", file);
    else if (files_remove(view, file, &err)) {
      io_look_again(app, path);
      return LUB_NONE;
    }
  }
  *out = lub_api_frame_str(app, err.text);
  return LUB_OK;
}

LubStatus lub_io_real_path(LubContext *ctx, LubStr path, LubStr *out) {
  App *app = lub_api_app(ctx);
  const FileView *view;
  char file[1024], where[FILES_PATH_MAX];
  FileError err;
  if (!io_where(app, path, &view, file, sizeof(file), &err) ||
      !files_real_path(view, file, where, sizeof(where)))
    return LUB_NONE;
  *out = lub_api_frame_str(app, where);
  return LUB_OK;
}

LubStatus lub_png_save(LubContext *ctx, LubStr path,
                       const LubByteSource *pixels, int32_t width,
                       int32_t height, int32_t stride, LubStr *out) {
  App *app = lub_api_app(ctx);
  const uint8_t *data;
  int32_t count;
  if (!lub_api_source(app, pixels, &data, &count))
    return LUB_ERROR;
  if (width <= 0 || height <= 0 || width > INT32_MAX / 4)
    return lub_api_fail(app, "png_save: invalid size %dx%d", width, height);
  if (stride < width * 4)
    return lub_api_fail(app, "png_save: stride %d is smaller than width * 4",
                        stride);
  if ((int64_t)count < (int64_t)stride * height)
    return lub_api_fail(app, "png_save: %d bytes given, %d x %d needs %lld",
                        count, width, height, (long long)stride * height);
  int size = 0;
  unsigned char *png =
      stbi_write_png_to_mem(data, stride, width, height, 4, &size);
  if (!png)
    return lub_api_fail(app, "png_save: out of memory");
  LubStatus st = io_write(app, path, png, (size_t)size, out);
  free(png);
  return st;
}
