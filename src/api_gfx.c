// C API of Gfx.
#include "api_internal.h"
#include "backend.h"
#include "enums.h"
#include "gpu_time.h"
#include "log.h"
#include "pass.h"
#include "pick.h"
#include "pipeline.h"
#include "pixel_format.h"
#include "resources.h"
#include "shader.h"
#include <SDL3/SDL.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static bool is_depth_format(SglPixelFormat fmt) {
  return fmt == SGL_PF_DEPTH16 || fmt == SGL_PF_DEPTH24_STENCIL8 ||
         fmt == SGL_PF_DEPTH32F;
}

static const char *pixel_format_name(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_RGBA8:
    return "rgba8";
  case SGL_PF_R8:
    return "r8";
  case SGL_PF_RG8:
    return "rg8";
  case SGL_PF_R16F:
    return "r16f";
  case SGL_PF_RG16F:
    return "rg16f";
  case SGL_PF_R32F:
    return "r32f";
  case SGL_PF_RGBA16F:
    return "rgba16f";
  case SGL_PF_RGBA32F:
    return "rgba32f";
  default:
    return "another format";
  }
}

// Whether a texture of the format gets its pixels from a byte array.
static bool takes_bytes(SglPixelFormat fmt) {
  return fmt == SGL_PF_RGBA8 || fmt == SGL_PF_R8 || fmt == SGL_PF_RG8;
}

static bool is_known_format(int fmt) {
  return fmt >= SGL_PF_RGBA8 && fmt <= SGL_PF_DEPTH32F;
}

static ShaderTargetBackend shader_target_for_backend(void) {
#if defined(__EMSCRIPTEN__)
  // wasm: webgpu backend only.
  // slang-wasm emits WGSL.
  return SHADER_TARGET_WGSL;
#else
  if (export_active()) {
    const ShaderTargetBackend *targets;
    export_targets(&targets);
    return targets[0];
  }
#if defined(_WIN32)
  if (g_backend == &g_backend_d3d12)
    return SHADER_TARGET_D3D12;
  // vulkan / sdlgpu consume the SPIR-V of the SDLGPU target (because the
  // descriptor set convention follows SDL_GPU).
  return SHADER_TARGET_SDLGPU;
#elif defined(__APPLE__)
  if (g_backend == &g_backend_metal)
    return SHADER_TARGET_METAL;
  return SHADER_TARGET_SDLGPU;
#else
  return SHADER_TARGET_SDLGPU;
#endif
#endif
}

// The targets that this run may compile a shader for. The game is built before
// its App.Config chooses the backend, so they are those of every backend that
// this lub has.
static int shader_targets(const ShaderTargetBackend **out) {
#if defined(__EMSCRIPTEN__)
  static const ShaderTargetBackend targets[] = {SHADER_TARGET_WGSL};
#else
#if defined(_WIN32)
  static const ShaderTargetBackend targets[] = {SHADER_TARGET_D3D12,
                                                SHADER_TARGET_SDLGPU};
#elif defined(__APPLE__)
  static const ShaderTargetBackend targets[] = {SHADER_TARGET_METAL,
                                                SHADER_TARGET_SDLGPU};
#else
  static const ShaderTargetBackend targets[] = {SHADER_TARGET_SDLGPU};
#endif
  if (export_active())
    return export_targets(out);
#endif
  *out = targets;
  return (int)SDL_arraysize(targets);
}

const char *const *shader_forms(void) {
  static const char *forms[4];
  const ShaderTargetBackend *targets;
  int n = shader_targets(&targets), count = 0;
  for (int i = 0; i < n; ++i) {
    const char *form = shader_form(targets[i]);
    if (form)
      forms[count++] = form;
  }
  forms[count] = NULL;
  return forms;
}

#ifndef __EMSCRIPTEN__
// On export, also compile for the remaining targets used by that OS's player
// and put the results in the generated cache (the output is not used). On
// export, any compile failure fails the export (a UI shader failure does not
// become a game error).
static bool export_other_targets(const char *vs, const char *fs, const char *cs,
                                 char *err, size_t err_size) {
  if (!export_active())
    return true;
  const ShaderTargetBackend *targets;
  int n = export_targets(&targets);
  for (int i = 1; i < n; ++i) {
    ShaderBlob a = {0}, b = {0};
    ShaderReflection refl;
    bool ok =
        cs ? shader_compile_compute(cs, targets[i], &a, &refl, err, err_size)
           : shader_compile(vs, fs, targets[i], &a, &b, &refl, err, err_size);
    shader_blob_free(&a);
    shader_blob_free(&b);
    if (!ok)
      return false;
  }
  return true;
}
#endif

// Compiling a shader is work for the GPU, which inside a hook of the game does
// not count toward the watchdog (src/watchdog.h)
bool shader_compile_for_backend(const char *vs, const char *fs,
                                ShaderBlob *out_vs, ShaderBlob *out_fs,
                                ShaderReflection *out_refl, char *err,
                                size_t err_size) {
  watchdog_wait_begin();
  bool ok = shader_compile(vs, fs, shader_target_for_backend(), out_vs, out_fs,
                           out_refl, err, err_size);
#ifndef __EMSCRIPTEN__
  if (ok && !export_other_targets(vs, fs, NULL, err, err_size)) {
    shader_blob_free(out_vs);
    shader_blob_free(out_fs);
    ok = false;
  }
  if (!ok && export_active())
    export_fail();
#endif
  watchdog_wait_end();
  return ok;
}

bool shader_compile_compute_for_backend(const char *cs, ShaderBlob *out_cs,
                                        ShaderReflection *out_refl, char *err,
                                        size_t err_size) {
  watchdog_wait_begin();
  bool ok = shader_compile_compute(cs, shader_target_for_backend(), out_cs,
                                   out_refl, err, err_size);
#ifndef __EMSCRIPTEN__
  if (ok && !export_other_targets(NULL, NULL, cs, err, err_size)) {
    shader_blob_free(out_cs);
    ok = false;
  }
  if (!ok && export_active())
    export_fail();
#endif
  watchdog_wait_end();
  return ok;
}

// The same key refers to the same thing, so declaring different versions within
// one callback is a contradiction. A declaration in a different callback is
// treated as an edit, even within the same host frame or after a call that
// ended in an error.
static bool declare_conflicts(const App *app, const ResEntry *e, int64_t ver) {
  return e->declared_epoch == app->declare_epoch && e->declared_version != ver;
}

// The Version of a ref: 0 where the game gave no number
static int32_t version_shown(int64_t version) {
  return version == VERSION_EMPTY ? 0 : (int32_t)version;
}

static void declare_mark(const App *app, ResEntry *e, int64_t ver) {
  e->declared_epoch = app->declare_epoch;
  e->declared_version = ver;
}

static const char *res_kind_name(ResKind kind) {
  return kind == RES_TEXTURE  ? "texture"
         : kind == RES_BUFFER ? "buffer"
                              : "shader";
}

// Error message for a handle that cannot be looked up.
// If a record of the sweep remains, show the key and the number of unused
// frames.
static void format_stale_handle(const App *app, char *buf, size_t size,
                                const char *fn, const char *what, int32_t h) {
  const ResSwept *s = res_table_find_swept(&app->res, h);
  if (s)
    SDL_snprintf(buf, size,
                 "%s: %s %s '%s' was swept (not used for %lld frames); "
                 "declare it again with use_*",
                 fn, what, res_kind_name(s->kind), s->key,
                 (long long)s->unused_frames);
  else
    SDL_snprintf(buf, size,
                 "%s: %s handle %d was destroyed or swept; declare it again "
                 "with use_*",
                 fn, what, (int)h);
}

static ResEntry *entry_from_handle(App *app, int32_t h, ResKind kind,
                                   const char *fn, const char *what) {
  ResEntry *e = res_table_get_by_handle(&app->res, h);
  if (!e) {
    char msg[512];
    format_stale_handle(app, msg, sizeof(msg), fn, what, h);
    lub_api_fail(app, "%s", msg);
    return NULL;
  }
  if (e->kind != kind) {
    lub_api_fail(app, "%s: %s handle %d is not a %s", fn, what, (int)h,
                 res_kind_name(kind));
    return NULL;
  }
  return e;
}

// The backend (renderer) starts after Init (lub_host_start).
// Calling an API that touches the backend before that finds g_backend NULL, so
// return an error instead of crashing.
static bool require_backend(App *app, const char *fn) {
  if (app->proc->phase == APP_PHASE_POST_BACKEND && g_backend)
    return true;
  lub_api_fail(app, "%s: not available in Init (the renderer starts after it)",
               fn);
  return false;
}

static bool key_arg(App *app, LubStr key, char *buf, const char *fn) {
  if (key.len <= 0) {
    lub_api_fail(app, "%s: key must not be empty", fn);
    return false;
  }
  if (!lub_str_copy(key, buf, LUB_KEY_MAX)) {
    lub_api_fail(app, "%s: key too long (%d bytes, max %d)", fn, key.len,
                 LUB_KEY_MAX - 1);
    return false;
  }
  return true;
}

LubStatus lub_gfx_size(LubContext *ctx, int32_t *out_w, int32_t *out_h) {
  int w, h;
  app_size(lub_api_app(ctx), &w, &h);
  *out_w = w;
  *out_h = h;
  return LUB_OK;
}

// ------------------------------------------------------------ resources

static size_t next_pow2(size_t n) {
  size_t p = 1;
  while (p < n)
    p <<= 1;
  return p;
}

// The entry of a key that is to be declared as kind. NULL after lub_api_fail.
static ResEntry *declared_entry(App *app, const char *fn, LubStr key,
                                ResKind kind, char *kbuf) {
  if (!require_backend(app, fn) || !key_arg(app, key, kbuf, fn))
    return NULL;
  ResEntry *e = res_table_get_or_create(&app->res, kbuf, kind);
  if (!e) {
    lub_api_fail(app, "%s: key '%s' already used as different kind", fn, kbuf);
    return NULL;
  }
  res_table_touch(e, app->resource_frame);
  return e;
}

// The entry of a key that still holds version, declared again with it.
// NULL with LUB_NONE in *st when there is none, or after lub_api_fail.
static ResEntry *kept_entry(App *app, const char *fn, LubStr key, ResKind kind,
                            int32_t version, LubStatus *st) {
  char kbuf[LUB_KEY_MAX];
  *st = LUB_ERROR;
  if (!require_backend(app, fn) || !key_arg(app, key, kbuf, fn))
    return NULL;
  ResEntry *e = res_table_get(&app->res, kbuf);
  *st = LUB_NONE;
  if (!e)
    return NULL;
  if (e->kind != kind) {
    *st = lub_api_fail(app, "%s: key '%s' is a %s", fn, kbuf,
                       res_kind_name(e->kind));
    return NULL;
  }
  res_table_touch(e, app->resource_frame);
  if (!version_is(&app->versions, &e->version, version) ||
      !(kind == RES_BUFFER ? e->u.buf.h : e->u.tex.h))
    return NULL;
  declare_mark(app, e, version);
  *st = LUB_OK;
  return e;
}

// data NULL makes a buffer that compute shaders fill.
static LubStatus use_buffer(App *app, const char *fn, LubStr key,
                            SglBufferType type, const void *data, size_t bytes,
                            int64_t version, LubBufferRef *out) {
  char kbuf[LUB_KEY_MAX];
  ResEntry *e = declared_entry(app, fn, key, RES_BUFFER, kbuf);
  if (!e)
    return LUB_ERROR;
  *out = (LubBufferRef){e->handle, version_shown(version)};
  if (version_is(&app->versions, &e->version, version) && e->u.buf.h != 0 &&
      e->u.buf.type == type && (data || e->u.buf.size_bytes == bytes)) {
    declare_mark(app, e, version);
    return LUB_OK;
  }
  if (declare_conflicts(app, e, version))
    return lub_api_fail(app,
                        "%s: key '%s' declared twice in a frame with different "
                        "versions; use frame_data for per-draw data",
                        fn, kbuf);
  declare_mark(app, e, version);

  size_t cap = e->u.buf.capacity_bytes;
  bool resizable = e->u.buf.h != 0 && e->u.buf.type == type && data &&
                   !g_backend->binds_whole_buffers;
  // If Gfx.Pick uses it to replay this frame's draws, hand it over and create a
  // new one
  bool taken = e->u.buf.h != 0 && pick_take_buffer(app, e->u.buf.h);
  // The GPU writes all of a buffer that it makes, so the old one will do.
  // An empty one holds 0, so it is made anew.
  if (e->u.buf.h != 0 && e->u.buf.type == type && !data && !taken &&
      version != VERSION_EMPTY && e->u.buf.size_bytes == bytes) {
    cap = e->u.buf.capacity_bytes;
  } else if (e->u.buf.h != 0 && e->u.buf.type == type && data && !taken &&
             (bytes == cap || (resizable && bytes < cap && bytes >= cap / 4))) {
    g_backend->update_buffer(e->u.buf.h, data, bytes);
  } else {
    if (e->u.buf.h != 0 && !taken)
      g_backend->destroy_buffer(e->u.buf.h);
    // A resized buffer is rounded up so that the extra room absorbs the next
    // change.
    cap = resizable ? next_pow2(bytes) : bytes;
    e->u.buf.h = g_backend->make_buffer(type, cap == bytes ? data : NULL, cap);
    if (e->u.buf.h == 0 && cap != bytes) {
      cap = bytes;
      e->u.buf.h = g_backend->make_buffer(type, data, cap);
    }
    if (e->u.buf.h == 0)
      return lub_api_fail(app,
                          "%s: a buffer of %zu bytes cannot be made (see the "
                          "log)",
                          fn, cap);
    if (cap != bytes)
      g_backend->update_buffer(e->u.buf.h, data, bytes);
    e->u.buf.type = type;
    e->u.buf.capacity_bytes = cap;
  }
  e->u.buf.size_bytes = bytes;
  version_give(&app->versions, &e->version, version);
  return LUB_OK;
}

// The version decides identity, not the data, so the length of the data is not
// in the digest: a call that finds the buffer and one that makes it are the
// same.
static void digest_use_buffer(App *app, const char *tag, LubStr key,
                              SglBufferType type, int32_t count,
                              int32_t version) {
  if (!app->digest.enabled)
    return;
  digest_tag(app, tag);
  digest_str(app, key);
  digest_i32(app, type);
  digest_i32(app, count);
  digest_i32(app, version);
}

// The size of data that a game gives as a list of values, in bytes. Every
// backend copies whole 4-byte values. 0 after lub_api_fail.
static size_t data_bytes(App *app, const char *fn, int32_t count,
                         int32_t size) {
  int64_t bytes = (int64_t)count * size;
  if (bytes <= 0)
    lub_api_fail(app, "%s: empty data", fn);
  else if (bytes % 4 != 0)
    lub_api_fail(app, "%s: %lld bytes is not a multiple of 4", fn,
                 (long long)bytes);
  else
    return (size_t)bytes;
  return 0;
}

LubStatus lub_gfx_use_buffer(LubContext *ctx, LubStr key, const void *data,
                             int32_t data_count, int32_t data_size,
                             int32_t version, LubBufferRef *out) {
  App *app = lub_api_app(ctx);
  digest_use_buffer(app, "use_buffer", key, SGL_BUFFER_STORAGE, 0, version);
  size_t bytes = data_bytes(app, "use_buffer", data_count, data_size);
  if (!bytes)
    return LUB_ERROR;
  return use_buffer(app, "use_buffer", key, SGL_BUFFER_STORAGE, data, bytes,
                    version, out);
}

LubStatus lub_gfx_use_indices(LubContext *ctx, LubStr key,
                              const int32_t *indices, int32_t indices_count,
                              int32_t version, LubBufferRef *out) {
  App *app = lub_api_app(ctx);
  digest_use_buffer(app, "use_buffer_ints", key, SGL_BUFFER_INDEX, 0, version);
  size_t bytes = data_bytes(app, "use_indices", indices_count, 4);
  if (!bytes)
    return LUB_ERROR;
  return use_buffer(app, "use_indices", key, SGL_BUFFER_INDEX, indices, bytes,
                    version, out);
}

LubStatus lub_gfx_use_buffer_empty(LubContext *ctx, LubStr key, int32_t bytes,
                                   LubBufferRef *out) {
  App *app = lub_api_app(ctx);
  digest_use_buffer(app, "use_buffer_empty", key, SGL_BUFFER_STORAGE, bytes / 4,
                    1);
  if (bytes <= 0 || bytes % 4 != 0)
    return lub_api_fail(
        app, "use_buffer_empty: %d bytes; a multiple of 4 is needed", bytes);
  return use_buffer(app, "use_buffer_empty", key, SGL_BUFFER_STORAGE, NULL,
                    (size_t)bytes, VERSION_EMPTY, out);
}

LubStatus lub_gfx_use_buffer_made(LubContext *ctx, LubStr key, int32_t bytes,
                                  int32_t version, LubBufferRef *out) {
  App *app = lub_api_app(ctx);
  digest_use_buffer(app, "use_buffer_made", key, SGL_BUFFER_STORAGE, bytes / 4,
                    version);
  if (bytes <= 0 || bytes % 4 != 0)
    return lub_api_fail(
        app, "use_buffer_made: %d bytes; a multiple of 4 is needed", bytes);
  return use_buffer(app, "use_buffer_made", key, SGL_BUFFER_STORAGE, NULL,
                    (size_t)bytes, version, out);
}

LubStatus lub_gfx_keep_buffer(LubContext *ctx, LubStr key, int32_t version,
                              LubBufferRef *out) {
  App *app = lub_api_app(ctx);
  LubStatus st;
  const ResEntry *e =
      kept_entry(app, "keep_buffer", key, RES_BUFFER, version, &st);
  if (!e)
    return st;
  digest_use_buffer(
      app, e->u.buf.type == SGL_BUFFER_INDEX ? "use_buffer_ints" : "use_buffer",
      key, e->u.buf.type, 0, version);
  *out = (LubBufferRef){e->handle, version};
  return LUB_OK;
}

// A range of frame data has no key, and its handle points to a position in this
// frame's table. The id is a serial number, so a handle for a range from a
// previous frame does not hit this frame's table.
#define FRAME_RANGE_BIT 0x40000000
#define FRAME_RANGE_ID_MASK 0x3fffffffu

typedef struct FrameRangeEntry {
  BackendFrameRange range;
  SglBufferType type;
} FrameRangeEntry;

struct GfxFrameRanges {
  int64_t frame;
  uint32_t first_id, next_id;
  int32_t count, cap;
  FrameRangeEntry *items;
};

// NULL if it is not a range of this frame.
static const FrameRangeEntry *frame_range_entry(App *app, int32_t h) {
  struct GfxFrameRanges *r = app->frame_ranges;
  if (!r || !(h & FRAME_RANGE_BIT) || !app->proc->in_frame ||
      r->frame != (int64_t)app->frame_index)
    return NULL;
  uint32_t index = ((uint32_t)h - r->first_id) & FRAME_RANGE_ID_MASK;
  return index < (uint32_t)r->count ? &r->items[index] : NULL;
}

// Upper limit of a single allocation.
// A size at which one range can be bound on every backend: the guaranteed
// minimum of Vulkan's maxStorageBufferRange and WebGPU's
// maxStorageBufferBindingSize.
#define FRAME_DATA_MAX_BYTES (128 * 1024 * 1024)

static LubStatus frame_data(App *app, const char *fn, SglBufferType type,
                            const void *data, int32_t count, int32_t size,
                            LubFrameRange *out) {
  if (app->digest.enabled) {
    digest_tag(app,
               type == SGL_BUFFER_INDEX ? "frame_buffer_ints" : "frame_buffer");
    digest_i32(app, type);
    digest_i32(app, (int32_t)((int64_t)count * size / 4));
  }
  if (!require_backend(app, fn))
    return LUB_ERROR;
  if (!app->proc->in_frame)
    return lub_api_fail(app, "%s: only available inside a frame", fn);
  size_t bytes = data_bytes(app, fn, count, size);
  if (!bytes)
    return LUB_ERROR;
  if (bytes > FRAME_DATA_MAX_BYTES)
    return lub_api_fail(app,
                        "%s: %zu bytes is over the limit of %d bytes; split "
                        "the data into several ranges",
                        fn, bytes, FRAME_DATA_MAX_BYTES);
  struct GfxFrameRanges *r = app->frame_ranges;
  if (!r) {
    r = (struct GfxFrameRanges *)calloc(1, sizeof(*r));
    if (!r)
      return lub_api_fail(app, "%s: out of memory", fn);
    r->frame = -1;
    app->frame_ranges = r;
  }
  if (r->frame != (int64_t)app->frame_index) {
    r->frame = (int64_t)app->frame_index;
    r->first_id = r->next_id;
    r->count = 0;
  }
  if (r->count == r->cap) {
    int32_t cap = r->cap ? r->cap * 2 : 64;
    FrameRangeEntry *items =
        (FrameRangeEntry *)realloc(r->items, (size_t)cap * sizeof(*items));
    if (!items)
      return lub_api_fail(app, "%s: out of memory", fn);
    r->items = items;
    r->cap = cap;
  }
  FrameRangeEntry *e = &r->items[r->count];
  if (!g_backend->frame_buffer(type, data, bytes, &e->range))
    return lub_api_fail(app, "%s: out of memory (%zu bytes)", fn, bytes);
  e->type = type;
  r->count++;
  out->id = (int32_t)(FRAME_RANGE_BIT | (r->next_id & FRAME_RANGE_ID_MASK));
  r->next_id = (r->next_id + 1) & FRAME_RANGE_ID_MASK;
  return LUB_OK;
}

LubStatus lub_gfx_frame_data(LubContext *ctx, const void *data,
                             int32_t data_count, int32_t data_size,
                             LubFrameRange *out) {
  return frame_data(lub_api_app(ctx), "frame_data", SGL_BUFFER_STORAGE, data,
                    data_count, data_size, out);
}

LubStatus lub_gfx_frame_indices(LubContext *ctx, const int32_t *indices,
                                int32_t indices_count, LubFrameRange *out) {
  return frame_data(lub_api_app(ctx), "frame_indices", SGL_BUFFER_INDEX,
                    indices, indices_count, 4, out);
}

// pixels NULL makes a texture that a pass or a compute shader fills.
static LubStatus use_texture(App *app, const char *fn, LubStr key, int32_t w,
                             int32_t h, LubGfxPixelFormat format,
                             const uint8_t *pixels, int32_t pixels_len,
                             int64_t version, const LubTextureOptions *o,
                             LubTextureRef *out) {
  if (!is_known_format((int)format))
    return lub_api_fail(app, "%s: unknown format %d", fn, (int)format);
  if (o->filter != LUB_GFX_FILTER_LINEAR && o->filter != LUB_GFX_FILTER_NEAREST)
    return lub_api_fail(app, "%s: Filter must be Linear or Nearest", fn);
  if (o->wrap != LUB_GFX_WRAP_REPEAT && o->wrap != LUB_GFX_WRAP_CLAMP)
    return lub_api_fail(app, "%s: Wrap must be Repeat or Clamp", fn);
  SglPixelFormat fmt = (SglPixelFormat)format;
  bool depth = is_depth_format(fmt);
  if (depth && !o->target)
    return lub_api_fail(app, "%s: a depth format needs Target", fn);
  if (depth && o->storage)
    return lub_api_fail(app, "%s: a depth format cannot have Storage", fn);
  if (w <= 0 || h <= 0)
    return lub_api_fail(app, "%s: invalid size %dx%d", fn, w, h);
  // WebGPU can only sample depth as unfilterable-float; a filtering sampler is
  // a validation error there (and LINEAR on D32 is optional in Vulkan).
  SglFilter filter = depth ? SGL_FILTER_NEAREST : (SglFilter)o->filter;
  SglWrap wrap = (SglWrap)o->wrap;

  char kbuf[LUB_KEY_MAX];
  ResEntry *e = declared_entry(app, fn, key, RES_TEXTURE, kbuf);
  if (!e)
    return LUB_ERROR;
  *out = (LubTextureRef){e->handle, version_shown(version)};

  bool same_shape = e->u.tex.h != 0 && e->u.tex.w == w && e->u.tex.h_ == h &&
                    e->u.tex.fmt == fmt && e->u.tex.filter == filter &&
                    e->u.tex.wrap == wrap && e->u.tex.is_target == o->target &&
                    e->u.tex.storage == o->storage;
  if (same_shape && version_is(&app->versions, &e->version, version))
    return LUB_OK;

  size_t bytes = 0;
  if (pixels) {
    if (!takes_bytes(fmt))
      return lub_api_fail(app, "%s: %s cannot be given as bytes", fn,
                          pixel_format_name(fmt));
    int bpp = pixel_format_bytes(fmt);
    int64_t area = (int64_t)w * h;
    if (area > INT32_MAX || pixels_len != area * bpp)
      return lub_api_fail(app,
                          "%s: byte size mismatch: got %d, expected %d x %d x "
                          "%d",
                          fn, pixels_len, w, h, bpp);
    bytes = (size_t)pixels_len;
  }

  // If Gfx.Pick uses it to replay this frame's draws, hand it over and create a
  // new one
  bool taken = e->u.tex.h != 0 && pick_take_image(app, e->u.tex.h);
  if (same_shape && pixels && !taken) {
    g_backend->update_image(e->u.tex.h, pixels, bytes);
  } else {
    if (e->u.tex.h != 0 && !taken)
      g_backend->destroy_image(e->u.tex.h);
    ImageDesc id = {
        .fmt = fmt,
        .w = w,
        .h = h,
        .data = pixels,
        .data_bytes = bytes,
        .filter = filter,
        .wrap = wrap,
        .render_target = o->target,
        .storage = o->storage,
    };
    e->u.tex.h = g_backend->make_image(&id);
    if (e->u.tex.h == 0)
      return lub_api_fail(app,
                          "%s: a %dx%d %s texture cannot be made (see the log)",
                          fn, w, h, pixel_format_name(fmt));
    e->u.tex.w = w;
    e->u.tex.h_ = h;
    e->u.tex.fmt = fmt;
  }
  e->u.tex.filter = filter;
  e->u.tex.wrap = wrap;
  e->u.tex.is_target = o->target;
  e->u.tex.storage = o->storage;
  version_give(&app->versions, &e->version, version);
  return LUB_OK;
}

// As with buffers, the length of the pixels is not in the digest.
static void digest_use_texture(App *app, LubStr key, int32_t w, int32_t h,
                               int32_t format, int32_t version) {
  if (!app->digest.enabled)
    return;
  digest_tag(app, "use_texture");
  digest_str(app, key);
  digest_i32(app, w);
  digest_i32(app, h);
  digest_i32(app, format);
  digest_i32(app, 0);
  digest_i32(app, version);
}

LubStatus lub_gfx_use_texture(LubContext *ctx, LubStr key, int32_t width,
                              int32_t height, LubGfxPixelFormat format,
                              const LubByteSource *pixels, int32_t version,
                              const LubTextureOptions *options,
                              LubTextureRef *out) {
  App *app = lub_api_app(ctx);
  digest_use_texture(app, key, width, height, format, version);
  if (options->target || options->storage)
    return lub_api_fail(app, "use_texture: a texture with Target or Storage "
                             "takes no pixels; use use_texture_empty");
  const uint8_t *bytes;
  int32_t count;
  if (!lub_api_source(app, pixels, &bytes, &count))
    return LUB_ERROR;
  if (count <= 0)
    return lub_api_fail(app, "use_texture: no pixels");
  return use_texture(app, "use_texture", key, width, height, format, bytes,
                     count, version, options, out);
}

LubStatus lub_gfx_use_texture_empty(LubContext *ctx, LubStr key, int32_t width,
                                    int32_t height, LubGfxPixelFormat format,
                                    const LubTextureOptions *options,
                                    LubTextureRef *out) {
  App *app = lub_api_app(ctx);
  digest_use_texture(app, key, width, height, format, 1);
  if (!options->target && !options->storage)
    return lub_api_fail(app, "use_texture_empty: Target or Storage is needed");
  return use_texture(app, "use_texture_empty", key, width, height, format, NULL,
                     0, VERSION_EMPTY, options, out);
}

LubStatus lub_gfx_keep_texture(LubContext *ctx, LubStr key, int32_t version,
                               LubTextureRef *out) {
  App *app = lub_api_app(ctx);
  LubStatus st;
  const ResEntry *e =
      kept_entry(app, "keep_texture", key, RES_TEXTURE, version, &st);
  if (!e)
    return st;
  digest_use_texture(app, key, e->u.tex.w, e->u.tex.h_, (int32_t)e->u.tex.fmt,
                     version);
  *out = (LubTextureRef){e->handle, version};
  return LUB_OK;
}

// Whether the last declaration of the entry was given this text.
static bool same_text(const ResEntry *e, LubStr first, LubStr fs,
                      bool compute) {
  const char *text = e->u.sh.text;
  return text && e->u.sh.first_len == first.len &&
         e->u.sh.fs_len == (compute ? -1 : fs.len) &&
         memcmp(text, first.ptr, (size_t)first.len) == 0 &&
         (compute || memcmp(text + first.len + 1, fs.ptr, (size_t)fs.len) == 0);
}

static bool keep_text(ResEntry *e, LubStr first, LubStr fs, bool compute) {
  int32_t fs_len = compute ? 0 : fs.len;
  char *text = (char *)malloc((size_t)first.len + (size_t)fs_len + 2);
  if (!text)
    return false;
  memcpy(text, first.ptr, (size_t)first.len);
  text[first.len] = '\0';
  char *text_fs = text + first.len + 1;
  if (fs_len > 0)
    memcpy(text_fs, fs.ptr, (size_t)fs_len);
  text_fs[fs_len] = '\0';
  free(e->u.sh.text);
  e->u.sh.text = text;
  e->u.sh.first_len = first.len;
  e->u.sh.fs_len = compute ? -1 : fs.len;
  return true;
}

// The shader of the text that the entry keeps. 0 with the reason in err.
static BackendShader make_shader(const App *app, const ResEntry *e,
                                 ShaderReflection *refl, char *err,
                                 size_t err_size) {
  bool compute = e->u.sh.fs_len < 0;
  const char *text = e->u.sh.text;
  ShaderBlob vsb = {0}, fsb = {0}, csb = {0};
  bool ok =
      compute
          ? shader_compile_compute_for_backend(text, &csb, refl, err, err_size)
          : shader_compile_for_backend(text, text + e->u.sh.first_len + 1, &vsb,
                                       &fsb, refl, err, err_size);
  BackendShader made = 0;
  if (ok) {
    ShaderDesc sd = {
        .vs_spirv = vsb.spirv,
        .vs_bytes = vsb.bytes,
        .fs_spirv = fsb.spirv,
        .fs_bytes = fsb.bytes,
        .cs_spirv = csb.spirv,
        .cs_bytes = csb.bytes,
        .refl = refl,
        .is_live = app->host.is_live,
    };
    made = backend_make_shader(&sd);
    if (!made)
      SDL_snprintf(err, err_size, "the backend refused it (see the log)");
  }
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);
  shader_blob_free(&csb);
  return made;
}

// Declares a shader: first and fs are the vertex and the fragment source, or
// first is a compute source. The version says which text it is. With
// VERSION_NONE the text itself does, and it is compared with the last one.
// The text of the last declaration has the same answer as then, also when it
// did not compile. Another text is compiled. If that fails, an older shader
// stays in use and the log says why; without one it is an error.
// Declares the shader of an entry, which declared_entry gave for its key.
static LubStatus use_shader_entry(App *app, const char *fn, ResEntry *e,
                                  LubStr first, LubStr fs, bool compute,
                                  int64_t version, LubShaderRef *out) {
  const char *kbuf = e->key;
  // Without the version, which is another one where tcs wrote the same shader
  // in other forms (a game of `tcs c`)
  if (app->digest.enabled) {
    digest_tag(app, compute ? "use_shader_compute" : "use_shader");
    digest_str(app, lub_str_c(kbuf));
  }
  bool by_text = version == VERSION_NONE;
  bool same = by_text ? same_text(e, first, fs, compute)
                      : version_is(&app->versions, &e->version, version);
  if (!same && e->declared_epoch == app->declare_epoch)
    return lub_api_fail(
        app, "%s: key '%s' declared twice in a frame with different %s", fn,
        kbuf, by_text ? "sources" : "versions");
  e->declared_epoch = app->declare_epoch;
  *out = (LubShaderRef){e->handle};
  if (same)
    return e->u.sh.h ? LUB_OK : lub_api_fail(app, "%s", e->u.sh.error);

  if (!keep_text(e, first, fs, compute))
    return lub_api_fail(app, "%s: out of memory", fn);
  version_give(&app->versions, &e->version, version);
  free(e->u.sh.error);
  e->u.sh.error = NULL;
  char err[1024];
  ShaderReflection refl;
  uint64_t times_from = SDL_GetTicksNS(); // throwaway
  BackendShader made = make_shader(app, e, &refl, err, sizeof(err));
  SDL_Log("times: shader %.2f ms",
          (double)(SDL_GetTicksNS() - times_from) / 1e6);
  if (!made && e->u.sh.h) {
    log_error("%s: recompile failed for key '%s': %s (keeping old)", fn, kbuf,
              err);
    return LUB_OK;
  }
  if (!made) {
    char why[1100];
    SDL_snprintf(why, sizeof(why), "%s compile error: %s",
                 compute ? "compute shader" : "shader", err);
    e->u.sh.error = strdup(why);
    return lub_api_fail(app, "%s", why);
  }
  if (e->u.sh.h) {
    pipeline_cache_invalidate_shader(&app->pip_cache, e->u.sh.h);
    g_backend->destroy_shader(e->u.sh.h);
  }
  if (e->u.sh.pick_h) {
    pipeline_cache_invalidate_shader(&app->pip_cache, e->u.sh.pick_h);
    g_backend->destroy_shader(e->u.sh.pick_h);
    e->u.sh.pick_h = 0;
  }
  free(e->u.sh.vs_src);
  e->u.sh.vs_src = compute ? NULL : strdup(e->u.sh.text);
  e->u.sh.h = made;
  e->u.sh.refl = refl;
  return LUB_OK;
}

static LubStatus use_shader(App *app, const char *fn, LubStr key, LubStr first,
                            LubStr fs, bool compute, int64_t version,
                            LubShaderRef *out) {
  char kbuf[LUB_KEY_MAX];
  ResEntry *e = declared_entry(app, fn, key, RES_SHADER, kbuf);
  if (!e)
    return LUB_ERROR;
  return use_shader_entry(app, fn, e, first, fs, compute, version, out);
}

LubStatus lub_gfx_use_shader(LubContext *ctx, LubStr key, LubStr vertex,
                             LubStr fragment, LubShaderRef *out) {
  return use_shader(lub_api_app(ctx), "use_shader", key, vertex, fragment,
                    false, VERSION_NONE, out);
}

LubStatus lub_gfx_use_shader_made(LubContext *ctx, LubStr key, LubStr vertex,
                                  LubStr fragment, int32_t version,
                                  LubShaderRef *out) {
  return use_shader(lub_api_app(ctx), "use_shader_made", key, vertex, fragment,
                    false, version, out);
}

LubStatus lub_gfx_use_compute_shader(LubContext *ctx, LubStr key, LubStr source,
                                     LubShaderRef *out) {
  return use_shader(lub_api_app(ctx), "use_compute_shader", key, source,
                    (LubStr){NULL, 0}, true, VERSION_NONE, out);
}

LubStatus lub_gfx_use_compute_shader_made(LubContext *ctx, LubStr key,
                                          LubStr source, int32_t version,
                                          LubShaderRef *out) {
  return use_shader(lub_api_app(ctx), "use_compute_shader_made", key, source,
                    (LubStr){NULL, 0}, true, version, out);
}

// ----------------------------------------------------------------- pass

static ResEntry *color_target_entry(App *app, int32_t h, int i) {
  ResEntry *te = entry_from_handle(app, h, RES_TEXTURE, "begin_pass", "target");
  if (!te)
    return NULL;
  if (!te->u.tex.is_target) {
    lub_api_fail(app,
                 "begin_pass: target texture '%s' was not declared with "
                 "Target",
                 te->key);
    return NULL;
  }
  if (is_depth_format(te->u.tex.fmt)) {
    lub_api_fail(app,
                 "begin_pass: target %d must be a color texture; use "
                 "DepthTarget for depth textures",
                 i);
    return NULL;
  }
  return te;
}

LubStatus lub_gfx_begin_pass(LubContext *ctx, const LubPassOptions *o) {
  App *app = lub_api_app(ctx);
  int n = o->has_target ? 1 + o->extra_targets_count : 0;
  if (app->digest.enabled) {
    digest_tag(app, "begin_pass");
    digest_i32(app, n == 1 ? o->target.id : 0);
    digest_i32(app, n > 1 ? n : 0);
    digest_i32(app, o->has_depth_target ? o->depth_target.id : 0);
  }
  if (!require_backend(app, "begin_pass"))
    return LUB_ERROR;
  if (pass_state_in_pass(&app->pass))
    return lub_api_fail(app, "begin_pass: already inside a pass");
  if (!o->has_target && o->extra_targets_count > 0)
    return lub_api_fail(app, "begin_pass: ExtraTargets needs Target");
  if (n > SGL_MAX_COLOR_TARGETS)
    return lub_api_fail(app, "begin_pass: too many targets (%d > %d)", n,
                        SGL_MAX_COLOR_TARGETS);
  if (o->load != LUB_GFX_LOAD_ACTION_CLEAR &&
      o->load != LUB_GFX_LOAD_ACTION_LOAD)
    return lub_api_fail(app, "begin_pass: Load must be Clear or Load");
  SglLoadAction load = (SglLoadAction)o->load;
  if (!(o->clear_depth >= 0.0f && o->clear_depth <= 1.0f))
    return lub_api_fail(app, "begin_pass: ClearDepth must be from 0 to 1");
  int32_t ids[SGL_MAX_COLOR_TARGETS] = {0};
  LubColor clears[SGL_MAX_COLOR_TARGETS] = {o->clear_color};
  for (int i = 0; i < n; ++i) {
    ids[i] = i ? o->extra_targets[i - 1].texture.id : o->target.id;
    clears[i] = i ? o->extra_targets[i - 1].clear_color : o->clear_color;
  }
  const float (*clear)[4] = (const float (*)[4])clears;
  pick_begin_pass(app, -2, load, o->clear_depth);

  uintptr_t depth_image = 0;
  SglPixelFormat depth_fmt = SGL_PF_DEPTH24_STENCIL8;
  int depth_w = 0, depth_h = 0;
  const char *depth_key = NULL;
  if (o->has_depth_target) {
    ResEntry *de = entry_from_handle(app, o->depth_target.id, RES_TEXTURE,
                                     "begin_pass", "depth target");
    if (!de)
      return LUB_ERROR;
    if (!de->u.tex.is_target || !is_depth_format(de->u.tex.fmt))
      return lub_api_fail(app,
                          "begin_pass: DepthTarget '%s' must be a depth "
                          "texture declared with Target",
                          de->key);
    depth_image = de->u.tex.h;
    depth_fmt = de->u.tex.fmt;
    depth_key = de->key;
    depth_w = de->u.tex.w;
    depth_h = de->u.tex.h_;
  }

  // MainTex, or one XR eye
  int xr_eye = n == 1 ? lub_xr_eye_of(ids[0]) : -1;
  if (n == 1 && (ids[0] == LUB_MAIN_TEX || xr_eye >= 0)) {
    const char *what = xr_eye >= 0 ? "an XR eye target" : "MainTex";
    if (depth_image)
      return lub_api_fail(app,
                          "begin_pass: %s uses its own depth buffer; "
                          "DepthTarget is only for passes to textures",
                          what);
    // An opened app draws to the XR eyes the same way as the app that draws
    // to the window, and to MainTex whether or not XR is active
    bool xr_active = false;
    lub_xr_active(ctx, &xr_active);
    if (xr_eye >= 0 && !xr_active)
      return lub_api_fail(app, "begin_pass: XR eye target is unavailable; "
                               "XR is not active");
    if (xr_eye < 0 && xr_active && !app->opened_by)
      return lub_api_fail(app, "begin_pass: MainTex is unavailable while XR "
                               "is active; draw into Xr.View().Target");
    if (xr_eye < 0) {
      if (!app->main_color)
        return lub_api_fail(app, "begin_pass: MainTex is only available "
                                 "inside Frame");
      uintptr_t color[1] = {app->main_color};
      SglPixelFormat fmt[1] = {app->main_fmt};
      pick_begin_pass(app, -1, load, o->clear_depth);
      pass_state_label(&app->pass, "main");
      pass_state_begin_ex(&app->pass, 1, color, fmt, app->main_w, app->main_h,
                          clear, app->main_depth, SGL_PF_DEPTH24_STENCIL8,
                          o->clear_depth, load);
      return LUB_OK;
    }
    if (app->xr_given) {
      // Eyes provided by the opener: a pass to that render target and depth.
      // If it is the same render target as main, Gfx.Pick treats it as the main
      // pass
      if (app->xr_color[xr_eye] == app->main_color)
        pick_begin_pass(app, -1, load, o->clear_depth);
      pass_state_label(&app->pass, xr_eye == 0 ? "xr0" : "xr1");
      pass_state_begin_ex(&app->pass, 1, &app->xr_color[xr_eye],
                          &app->xr_fmt[xr_eye], app->xr_w[xr_eye],
                          app->xr_h[xr_eye], clear, app->xr_depth[xr_eye],
                          SGL_PF_DEPTH24_STENCIL8, o->clear_depth, load);
      return LUB_OK;
    }
    pick_begin_pass(app, xr_eye, load, o->clear_depth);
    pass_state_label(&app->pass, xr_eye == 0 ? "xr0" : "xr1");
    pass_state_begin_xr(&app->pass, xr_eye, clear[0], o->clear_depth, load);
    return LUB_OK;
  }

  if (n == 0 && !depth_image)
    return lub_api_fail(app, "begin_pass: Target or DepthTarget is needed");

  uintptr_t targets[SGL_MAX_COLOR_TARGETS] = {0};
  SglPixelFormat fmts[SGL_MAX_COLOR_TARGETS] = {0};
  int tw = depth_w, th = depth_h;
  const char *label = depth_key;
  for (int i = 0; i < n; ++i) {
    if (ids[i] == LUB_MAIN_TEX || lub_xr_eye_of(ids[i]) >= 0)
      return lub_api_fail(app, "begin_pass: MainTex and XR eye targets cannot "
                               "be combined with other targets");
    ResEntry *te = color_target_entry(app, ids[i], i);
    if (!te)
      return LUB_ERROR;
    if (i == 0) {
      tw = te->u.tex.w;
      th = te->u.tex.h_;
    } else if (te->u.tex.w != tw || te->u.tex.h_ != th) {
      return lub_api_fail(app,
                          "begin_pass: targets must share the same size (got "
                          "%dx%d at [%d], expected %dx%d)",
                          te->u.tex.w, te->u.tex.h_, i, tw, th);
    }
    targets[i] = te->u.tex.h;
    fmts[i] = te->u.tex.fmt;
    if (i == 0)
      label = te->key;
  }
  if (n > 0 && depth_image && (depth_w != tw || depth_h != th))
    return lub_api_fail(
        app,
        "begin_pass: DepthTarget size %dx%d must match color targets %dx%d",
        depth_w, depth_h, tw, th);
  pass_state_label(&app->pass, label);
  pass_state_begin_ex(&app->pass, n, targets, fmts, tw, th, clear, depth_image,
                      depth_fmt, o->clear_depth, load);
  return LUB_OK;
}

LubStatus lub_gfx_end_pass(LubContext *ctx) {
  App *app = lub_api_app(ctx);
  if (app->digest.enabled)
    digest_tag(app, "end_pass");
  if (!pass_state_in_pass(&app->pass))
    return lub_api_fail(app, "end_pass: no pass is active");
  pass_state_end(&app->pass);
  return LUB_OK;
}

// ----------------------------------------------------------------- draw

typedef struct BoundBuffer {
  LubStr name;
  BackendBuffer buf;
  size_t offset, bytes;
  SglBufferType type;
  bool frame_range;
} BoundBuffer;

typedef struct BoundTexture {
  LubStr name;
  ResEntry *entry;
} BoundTexture;

typedef struct Uniform {
  LubStr name;
  const float *values;
  int32_t count;
} Uniform;

// The bindings of a call by kind, with their handles looked up.
typedef struct Bindings {
  BoundBuffer buffers[16];
  int32_t n_buffers;
  BoundTexture textures[16];
  int32_t n_textures;
  Uniform uniforms[64];
  int32_t n_uniforms;
} Bindings;

// The numbers of a value. false for a texture or a buffer.
static bool uniform_values(const LubBindingValue *v, const float **values,
                           int32_t *count) {
  switch (v->which) {
  case LUB_BINDING_VALUE_FLOAT:
    *values = &v->of.float_;
    *count = 1;
    return true;
  case LUB_BINDING_VALUE_VEC2:
    *values = &v->of.vec2.x;
    *count = 2;
    return true;
  case LUB_BINDING_VALUE_VEC3:
    *values = &v->of.vec3.x;
    *count = 3;
    return true;
  case LUB_BINDING_VALUE_VEC4:
    *values = &v->of.vec4.x;
    *count = 4;
    return true;
  case LUB_BINDING_VALUE_COLOR:
    *values = &v->of.color.r;
    *count = 4;
    return true;
  case LUB_BINDING_VALUE_MAT4:
    *values = &v->of.mat4.m00;
    *count = 16;
    return true;
  case LUB_BINDING_VALUE_FLOAT_LIST:
    *values = v->of.float_list.items;
    *count = v->of.float_list.count;
    return true;
  default:
    return false;
  }
}

static int32_t binding_id(const LubBindingValue *v) {
  switch (v->which) {
  case LUB_BINDING_VALUE_TEXTURE_REF:
    return v->of.texture_ref.id;
  case LUB_BINDING_VALUE_BUFFER_REF:
    return v->of.buffer_ref.id;
  case LUB_BINDING_VALUE_FRAME_RANGE:
    return v->of.frame_range.id;
  default:
    return 0;
  }
}

static bool name_eq(LubStr a, LubStr b) {
  return a.len == b.len && memcmp(a.ptr, b.ptr, (size_t)a.len) == 0;
}

static LubStatus split_bindings(App *app, const char *fn,
                                const LubBinding *bindings, int32_t n,
                                Bindings *out) {
  out->n_buffers = out->n_textures = out->n_uniforms = 0;
  for (int32_t i = 0; i < n; ++i) {
    const LubBinding *b = &bindings[i];
    LubStr name = b->name;
    for (int32_t k = 0; k < i; ++k)
      if (name_eq(name, bindings[k].name))
        return lub_api_fail(app, "%s: binding '%.*s' is given twice", fn,
                            name.len, name.ptr);
    Uniform u = {name, NULL, 0};
    if (uniform_values(&b->value, &u.values, &u.count)) {
      if (out->n_uniforms >= 64)
        return lub_api_fail(app, "%s: too many uniforms (max 64)", fn);
      out->uniforms[out->n_uniforms++] = u;
      continue;
    }
    int32_t id = binding_id(&b->value);
    if (b->value.which == LUB_BINDING_VALUE_FRAME_RANGE) {
      const FrameRangeEntry *fr = frame_range_entry(app, id);
      if (!fr)
        return lub_api_fail(app,
                            "%s: binding '%.*s' is frame data of an earlier "
                            "frame; call frame_data again",
                            fn, name.len, name.ptr);
      if (out->n_buffers >= 16)
        return lub_api_fail(app, "%s: too many buffers (max 16)", fn);
      out->buffers[out->n_buffers++] = (BoundBuffer){
          name,     fr->range.buf, fr->range.offset, fr->range.bytes,
          fr->type, true};
      continue;
    }
    bool texture = b->value.which == LUB_BINDING_VALUE_TEXTURE_REF;
    char what[128];
    SDL_snprintf(what, sizeof(what), "binding '%.*s'", (int)name.len, name.ptr);
    ResEntry *e = entry_from_handle(app, id, texture ? RES_TEXTURE : RES_BUFFER,
                                    fn, what);
    if (!e)
      return LUB_ERROR;
    if (texture) {
      if (out->n_textures >= 16)
        return lub_api_fail(app, "%s: too many textures (max 16)", fn);
      out->textures[out->n_textures++] = (BoundTexture){name, e};
    } else {
      if (out->n_buffers >= 16)
        return lub_api_fail(app, "%s: too many buffers (max 16)", fn);
      out->buffers[out->n_buffers++] = (BoundBuffer){
          name, e->u.buf.h, 0, e->u.buf.size_bytes, e->u.buf.type, false};
    }
  }
  return LUB_OK;
}

// Fill the reflected uniform block from the list of named values.
// check_uniforms has already validated the mapping of fields to values, so only
// the padding between fields stays 0. Only the size passed to the backend is
// zero-filled, and the caller has checked that size is at most
// SGL_MAX_UNIFORM_FLOATS.
static void pack_uniform_block(const ShaderUniformBlock *ub,
                               const Uniform *uniforms, int32_t n, float *dst,
                               int size) {
  memset(dst, 0, (size_t)size * sizeof(float));
  for (int m = 0; m < ub->member_count; ++m) {
    const ShaderUniformMember *mem = &ub->members[m];
    for (int32_t i = 0; i < n; ++i) {
      if (!lub_str_eq(uniforms[i].name, mem->name))
        continue;
      const float *values = uniforms[i].values;
      int left = SDL_min(uniforms[i].count, mem->comp_count);
      for (int at = mem->offset_floats; left > 0 && at < size;
           at += mem->stride_floats) {
        int run = SDL_min(SDL_min(mem->run_floats, left), size - at);
        memcpy(dst + at, values, (size_t)run * sizeof(float));
        values += run;
        left -= run;
      }
      break;
    }
  }
}

typedef struct NameList {
  char text[512];
  size_t len;
  int count;
} NameList;

static void name_list_add(NameList *l, const char *fmt, ...) {
  if (l->len < sizeof(l->text) && l->count > 0) {
    int w = snprintf(l->text + l->len, sizeof(l->text) - l->len, ", ");
    l->len += w > 0 ? (size_t)w : 0;
  }
  if (l->len < sizeof(l->text)) {
    va_list ap;
    va_start(ap, fmt);
    int w = vsnprintf(l->text + l->len, sizeof(l->text) - l->len, fmt, ap);
    va_end(ap);
    l->len += w > 0 ? (size_t)w : 0;
  }
  l->count++;
}

// A draw shader looks at the vertex and fragment blocks, and a dispatch shader
// looks at the compute block.
static bool ub_in_scope(const ShaderUniformBlock *ub, bool graphics) {
  return graphics ? ub->stage != SGL_STAGE_COMPUTE
                  : ub->stage == SGL_STAGE_COMPUTE;
}

static const ShaderUniformMember *
refl_uniform_field(const ShaderReflection *refl, bool graphics, LubStr name) {
  for (int i = 0; i < refl->ub_count; ++i) {
    const ShaderUniformBlock *ub = &refl->ubs[i];
    if (!ub_in_scope(ub, graphics))
      continue;
    for (int m = 0; m < ub->member_count; ++m)
      if (lub_str_eq(name, ub->members[m].name))
        return &ub->members[m];
  }
  return NULL;
}

// Uniforms in bindings must exactly match the fields the shader declares.
// Missing fields (including when a whole block is not passed), names the shader
// does not have, and value counts that differ from the field size are all
// listed in one failure. If both vertex and fragment declare a field with the
// same name, one value goes into both.
static LubStatus check_uniforms(App *app, const char *fn, const ResEntry *sh,
                                const Bindings *bs, bool graphics) {
  const ShaderReflection *refl = &sh->u.sh.refl;
  NameList missing = {0}, unknown = {0}, counts = {0};
  for (int i = 0; i < refl->ub_count; ++i) {
    const ShaderUniformBlock *ub = &refl->ubs[i];
    if (!ub_in_scope(ub, graphics))
      continue;
    for (int m = 0; m < ub->member_count; ++m) {
      const ShaderUniformMember *mem = &ub->members[m];
      LubStr name = {mem->name, (int32_t)strlen(mem->name)};
      // Do not count names already counted in a previous block or a previous
      // field
      if (refl_uniform_field(refl, graphics, name) != mem)
        continue;
      bool found = false;
      for (int32_t u = 0; u < bs->n_uniforms && !found; ++u)
        found = lub_str_eq(bs->uniforms[u].name, mem->name);
      if (!found)
        name_list_add(&missing, "'%s'", mem->name);
    }
  }
  for (int32_t u = 0; u < bs->n_uniforms; ++u) {
    const Uniform *b = &bs->uniforms[u];
    const ShaderUniformMember *mem =
        refl_uniform_field(refl, graphics, b->name);
    if (!mem)
      name_list_add(&unknown, "'%.*s'", (int)b->name.len, b->name.ptr);
    else if (b->count != mem->comp_count)
      name_list_add(&counts, "'%s' has %d (want %d)", mem->name, (int)b->count,
                    mem->comp_count);
  }
  if (missing.count == 0 && unknown.count == 0 && counts.count == 0)
    return LUB_OK;
  return lub_api_fail(
      app, "%s: uniforms don't match shader '%s':%s%s%s%s%s%s", fn, sh->key,
      missing.count ? " missing " : "", missing.text,
      unknown.count
          ? (missing.count ? "; not in the shader " : " not in the shader ")
          : "",
      unknown.text,
      counts.count ? (missing.count || unknown.count ? "; values " : " values ")
                   : "",
      counts.text);
}

static bool refl_texture_index(const ShaderReflection *refl, LubStr name,
                               int *out_index) {
  for (int i = 0; i < refl->tex_count; ++i) {
    if (lub_str_eq(name, refl->texs[i].name)) {
      *out_index = i;
      return true;
    }
  }
  return false;
}

static bool refl_storage_buf_index(const ShaderReflection *refl, LubStr name,
                                   int *out_index) {
  for (int i = 0; i < refl->storage_buf_count; ++i) {
    if (lub_str_eq(name, refl->storage_bufs[i].name)) {
      *out_index = i;
      return true;
    }
  }
  return false;
}

static bool refl_has_storage_texture(const ShaderReflection *refl,
                                     LubStr name) {
  for (int i = 0; i < refl->storage_tex_count; ++i)
    if (lub_str_eq(name, refl->storage_texs[i].name))
      return true;
  return false;
}

// Ranges of frame data share one buffer, so they cannot be bound for writing.
// A D3D12 view can only address positions in element units, so the size must be
// a multiple of the element size (fail the same way on every backend).
static LubStatus check_frame_range(App *app, const char *fn,
                                   const ShaderReflection *refl,
                                   const BoundBuffer *bb) {
  for (int i = 0; i < refl->storage_buf_count; ++i) {
    const ShaderStorageBuf *sb = &refl->storage_bufs[i];
    if (!lub_str_eq(bb->name, sb->name))
      continue;
    if (!sb->readonly)
      return lub_api_fail(
          app, "%s: '%s' is written by the shader; frame data is read-only", fn,
          sb->name);
    if (sb->elem_stride > 0 && bb->bytes % (size_t)sb->elem_stride != 0)
      return lub_api_fail(app,
                          "%s: frame data for '%s' is %d bytes, not a "
                          "multiple of the element size %d",
                          fn, sb->name, (int)bb->bytes, sb->elem_stride);
  }
  return LUB_OK;
}

// The order of bindings can differ between execution forms, so use a sum of
// per-item hashes to get an order-independent value.
static void digest_bindings(App *app, const LubBinding *bindings,
                            int32_t bindings_count) {
  digest_i32(app, bindings_count);
  uint64_t acc = 0;
  for (int32_t i = 0; i < bindings_count; ++i) {
    uint64_t h = 1469598103934665603ULL;
    for (int32_t j = 0; j < bindings[i].name.len; ++j) {
      h ^= (uint8_t)bindings[i].name.ptr[j];
      h *= 1099511628211ULL;
    }
    const float *values;
    int32_t count = 0;
    uniform_values(&bindings[i].value, &values, &count);
    h ^= (uint64_t)(uint32_t)binding_id(&bindings[i].value);
    h *= 1099511628211ULL;
    h ^= (uint64_t)(uint32_t)count;
    h *= 1099511628211ULL;
    acc += h;
  }
  digest_i32(app, (int32_t)(acc & 0xffffffffu));
  digest_i32(app, (int32_t)(acc >> 32));
}

// Check a Blend and convert it to SglBlend.
// Accept only combinations that give the same result on every backend.
// Color factors (Src / Dst and their inverses) cannot be used as alpha factors
// (D3D12 rejects them). Min / Max factors must be One (a WebGPU rule. Other
// backends do not use the factors).
static bool blend_factor_ok(int32_t f, bool alpha) {
  if (f < SGL_BLEND_ZERO || f > SGL_BLEND_ONE_MINUS_DST_ALPHA)
    return false;
  return !alpha || !(f == SGL_BLEND_SRC || f == SGL_BLEND_ONE_MINUS_SRC ||
                     f == SGL_BLEND_DST || f == SGL_BLEND_ONE_MINUS_DST);
}

static bool blend_part_ok(int32_t src, int32_t dst, int32_t op, bool alpha) {
  if (op < SGL_BLEND_OP_ADD || op > SGL_BLEND_OP_MAX ||
      !blend_factor_ok(src, alpha) || !blend_factor_ok(dst, alpha))
    return false;
  if (op == SGL_BLEND_OP_MIN || op == SGL_BLEND_OP_MAX)
    return src == SGL_BLEND_ONE && dst == SGL_BLEND_ONE;
  return true;
}

static LubStatus to_blend(App *app, const LubBlend *b, SglBlend *out) {
  if (!blend_part_ok(b->src, b->dst, b->op, false))
    return lub_api_fail(
        app,
        "draw: invalid blend (Src %d, Dst %d, Op %d): Min / Max "
        "need factor One",
        (int)b->src, (int)b->dst, (int)b->op);
  if (!blend_part_ok(b->src_alpha, b->dst_alpha, b->op_alpha, true))
    return lub_api_fail(
        app,
        "draw: invalid blend (SrcAlpha %d, DstAlpha %d, OpAlpha %d): alpha "
        "factors are Zero / One / SrcAlpha / DstAlpha and their OneMinus, Min "
        "/ Max need factor One",
        (int)b->src_alpha, (int)b->dst_alpha, (int)b->op_alpha);
  *out = (SglBlend){1,
                    (uint8_t)b->src,
                    (uint8_t)b->dst,
                    (uint8_t)b->op,
                    (uint8_t)b->src_alpha,
                    (uint8_t)b->dst_alpha,
                    (uint8_t)b->op_alpha};
  return LUB_OK;
}

// Blending for draw (whether it is on, and the equation).
static void digest_blend(App *app, const LubDrawOptions *d) {
  digest_i32(app, d->has_blend);
  if (!d->has_blend)
    return;
  const LubBlend *b = &d->blend;
  digest_i32(app, b->src);
  digest_i32(app, b->dst);
  digest_i32(app, b->op);
  digest_i32(app, b->src_alpha);
  digest_i32(app, b->dst_alpha);
  digest_i32(app, b->op_alpha);
}

// The stages of a made draw. Their numbers go to the shader without names: a
// uniform block of the corners is the first of their words, and one of the
// pixels the first of theirs.
typedef struct MadeStages {
  const LubGpuCode *corner, *pixel;
} MadeStages;

// A draw. With `made`, the uniform blocks are those of its stages, and no
// binding is a number.
static LubStatus draw(LubContext *ctx, LubShaderRef shader, int32_t count,
                      const LubBinding *bindings, int32_t bindings_count,
                      const LubDrawOptions *d, int32_t instances,
                      const MadeStages *made) {
  App *app = lub_api_app(ctx);
  if (app->digest.enabled) {
    digest_tag(app, "draw");
    digest_i32(app, count);
    digest_i32(app, shader.id);
    digest_blend(app, d);
    digest_bindings(app, bindings, bindings_count);
  }
  if (!require_backend(app, "draw"))
    return LUB_ERROR;
  if (!pass_state_in_pass(&app->pass))
    return lub_api_fail(app,
                        "draw: must be called between BeginPass and EndPass");
  ResEntry *sh =
      entry_from_handle(app, shader.id, RES_SHADER, "draw", "shader");
  if (!sh)
    return LUB_ERROR;
  if (sh->u.sh.refl.is_compute)
    return lub_api_fail(app, "draw: shader '%s' is a compute shader", sh->key);
  Bindings bs;
  if (split_bindings(app, "draw", bindings, bindings_count, &bs) != LUB_OK)
    return LUB_ERROR;
  if (made && bs.n_uniforms > 0)
    return lub_api_fail(app,
                        "draw_made: '%.*s' is a number, and the stages have "
                        "theirs in their words",
                        (int)bs.uniforms[0].name.len, bs.uniforms[0].name.ptr);
  if (!made && check_uniforms(app, "draw", sh, &bs, true) != LUB_OK)
    return LUB_ERROR;
  if (count < 0)
    return lub_api_fail(app, "draw: count is %d", (int)count);
  // Then validation and digest run as usual and only the backend draw is
  // skipped.
  bool skip_draw = instances <= 0 || count == 0;
  SglBlend blend = {0};
  if (d->has_blend && to_blend(app, &d->blend, &blend) != LUB_OK)
    return LUB_ERROR;
  int cull = d->cull;
  int prim = d->primitive;
  bool depth_test = d->depth;
  bool depth_write = d->depth && d->depth_write;
  if (cull < SGL_CULL_NONE || cull > SGL_CULL_FRONT)
    return lub_api_fail(app, "draw: invalid Cull %d", cull);
  if (prim < SGL_PRIM_TRIANGLES || prim > SGL_PRIM_POINTS)
    return lub_api_fail(app, "draw: invalid Primitive %d", prim);

  BindingsDesc bind = {0};
  bind.refl = &sh->u.sh.refl;
  uint8_t depth_tex_mask = 0;
  // buffers: "indices" is the index buffer, and the others are bound to the
  // StructuredBuffer the shader declares with the same name (vertex pulling).
  // Names with no declaration are ignored.
  int sbi = 0;
  for (int32_t i = 0; i < bs.n_buffers; ++i) {
    const BoundBuffer *bb = &bs.buffers[i];
    if (lub_str_eq(bb->name, "indices")) {
      if (bb->type != SGL_BUFFER_INDEX)
        return lub_api_fail(app, "draw: 'indices' must be made by UseIndices "
                                 "or FrameIndices");
      if ((size_t)count > bb->bytes / 4)
        return lub_api_fail(app, "draw: count is %d, but 'indices' has %zu",
                            (int)count, bb->bytes / 4);
      bind.ibuf = bb->buf;
      bind.ibuf_offset = bb->offset;
      bind.ibuf_bytes = bb->bytes;
    } else if ((bb->type == SGL_BUFFER_STORAGE ||
                bb->type == SGL_BUFFER_INDEX) &&
               refl_storage_buf_index(&sh->u.sh.refl, bb->name, &sbi)) {
      if (bb->frame_range &&
          check_frame_range(app, "draw", &sh->u.sh.refl, bb) != LUB_OK)
        return LUB_ERROR;
      if (bind.storage_buf_count < SGL_MAX_STORAGE_BUFS) {
        bind.storage_bufs[bind.storage_buf_count].name =
            sh->u.sh.refl.storage_bufs[sbi].name;
        bind.storage_bufs[bind.storage_buf_count].buf = bb->buf;
        bind.storage_bufs[bind.storage_buf_count].offset = bb->offset;
        bind.storage_bufs[bind.storage_buf_count].bytes = bb->bytes;
        bind.storage_buf_count++;
      }
    }
  }
  const int max_tex = (int)(sizeof(bind.textures) / sizeof(bind.textures[0]));
  for (int32_t i = 0; i < bs.n_textures; ++i) {
    LubStr name = bs.textures[i].name;
    ResEntry *te = bs.textures[i].entry;
    if (bind.texture_count >= max_tex)
      return lub_api_fail(app, "draw: too many textures (max %d)", max_tex);
    // name is the shader's reflection name (must be guaranteed NUL-terminated)
    int ti = 0;
    if (!refl_texture_index(&sh->u.sh.refl, name, &ti))
      continue; // Ignore textures the shader does not use (as before)
    bind.textures[bind.texture_count].name = sh->u.sh.refl.texs[ti].name;
    bind.textures[bind.texture_count].image = te->u.tex.h;
    bind.texture_count++;
    if (is_depth_format(te->u.tex.fmt))
      depth_tex_mask |= (uint8_t)(1u << ti);
  }

  BackendPipeline pip = pipeline_cache_get(
      &app->pip_cache, sh->u.sh.h, &sh->u.sh.refl, blend, depth_test,
      depth_write, (SglCull)cull, (SglPrimitive)prim,
      app->pass.current_n_color_targets, app->pass.current_color_fmts,
      app->pass.current_has_depth, app->pass.current_depth_fmt, depth_tex_mask,
      app->resource_frame);
  if (!skip_draw) {
    g_backend->apply_pipeline(pip);
    g_backend->apply_bindings(&bind);
    pick_record_draw(app, sh, &bind, cull, prim, depth_test, depth_write, count,
                     instances);
  }

  if ((made || bs.n_uniforms > 0) && sh->u.sh.refl.ub_count > 0) {
    float buf[SGL_MAX_UNIFORM_FLOATS];
    for (int i = 0; i < sh->u.sh.refl.ub_count; ++i) {
      const ShaderUniformBlock *ub = &sh->u.sh.refl.ubs[i];
      if (ub->stage == SGL_STAGE_COMPUTE)
        continue;
      int size = ub->size_floats < 0 ? 0 : ub->size_floats;
      if (size > SGL_MAX_UNIFORM_FLOATS)
        return lub_api_fail(app,
                            "draw: uniform block too large (%d floats > %d)",
                            size, SGL_MAX_UNIFORM_FLOATS);
      const float *numbers = buf;
      if (made) {
        const LubGpuCode *code =
            ub->stage == SGL_STAGE_VERTEX ? made->corner : made->pixel;
        if (code->words_count < size)
          return lub_api_fail(app,
                              "draw_made: '%s' reads %d numbers, and %d came",
                              ub->name, size, (int)code->words_count);
        numbers = code->words;
      }
      if (skip_draw)
        continue;
      if (!made)
        pack_uniform_block(ub, bs.uniforms, bs.n_uniforms, buf, size);
      g_backend->apply_uniforms(ub->stage, ub->slot, numbers,
                                (size_t)size * sizeof(float));
      pick_record_uniform(app, ub->stage, ub->slot, numbers,
                          (size_t)size * sizeof(float));
    }
  }
  if (!skip_draw) {
    g_backend->draw(0, count, instances);
    gpu_time_draw(app);
  }
  return LUB_OK;
}

LubStatus lub_gfx_draw(LubContext *ctx, LubShaderRef shader, int32_t count,
                       const LubBinding *bindings, int32_t bindings_count,
                       const LubDrawOptions *d, int32_t instances) {
  return draw(ctx, shader, count, bindings, bindings_count, d, instances, NULL);
}

// A stage that reads lists among its numbers declares the words, and reads all
// the numbers there in this frame. The first of them go as its uniform block
// too (draw).
static LubStatus made_words(LubContext *ctx, const ShaderReflection *refl,
                            const LubGpuCode *code, LubStr name,
                            LubBinding *all, int32_t *n) {
  int at = 0;
  if (code->words_count <= 0 || !refl_storage_buf_index(refl, name, &at))
    return LUB_OK;
  LubBinding *to = &all[(*n)++];
  to->name = name;
  to->value.which = LUB_BINDING_VALUE_FRAME_RANGE;
  return lub_gfx_frame_data(ctx, code->words, code->words_count,
                            (int32_t)sizeof(float), &to->value.of.frame_range);
}

// Any corners go with any pixels, so the two together name the shader: the key
// of the corners, kMadeBetween, and the key of the pixels.
static const char kMadeBetween[] = " + ";

static bool made_key_is(const char *key, LubStr corner, LubStr pixel) {
  size_t c = (size_t)corner.len, b = sizeof(kMadeBetween) - 1,
         p = (size_t)pixel.len;
  return strlen(key) == c + b + p && memcmp(key, corner.ptr, c) == 0 &&
         memcmp(key + c, kMadeBetween, b) == 0 &&
         memcmp(key + c + b, pixel.ptr, p) == 0;
}

// The entry of the shader of two made stages, declared for this frame. NULL
// after lub_api_fail. The keys of the stages are constants of the game's code,
// so a draw comes with the same two addresses again, and finds the entry by
// them (App.made_shaders) while its key is still what lies there.
static ResEntry *made_shader(App *app, const LubGpuCode *corner,
                             const LubGpuCode *pixel) {
  static const char fn[] = "draw_made";
  uint64_t mixed =
      (uint64_t)(uintptr_t)corner->key.ptr * 0x9E3779B97F4A7C15ull ^
      (uint64_t)(uintptr_t)pixel->key.ptr * 0xC2B2AE3D27D4EB4Full;
  MadeShader *at = &app->made_shaders[(mixed >> 40) & (MADE_SHADERS - 1)];
  if (at->corner == corner->key.ptr && at->pixel == pixel->key.ptr &&
      corner->key.len > 0 && pixel->key.len > 0 && require_backend(app, fn)) {
    ResEntry *e = res_table_get_by_handle(&app->res, at->handle);
    if (e && e->kind == RES_SHADER &&
        made_key_is(e->key, corner->key, pixel->key)) {
      res_table_touch(e, app->resource_frame);
      return e;
    }
  }
  char key[LUB_KEY_MAX], kbuf[LUB_KEY_MAX];
  int32_t size =
      corner->key.len + pixel->key.len + (int32_t)sizeof(kMadeBetween) - 1;
  if (corner->key.len <= 0 || pixel->key.len <= 0 || size >= LUB_KEY_MAX) {
    lub_api_fail(app, "%s: the keys have %d and %d bytes", fn,
                 (int)corner->key.len, (int)pixel->key.len);
    return NULL;
  }
  memcpy(key, corner->key.ptr, (size_t)corner->key.len);
  memcpy(key + corner->key.len, kMadeBetween, sizeof(kMadeBetween) - 1);
  memcpy(key + size - pixel->key.len, pixel->key.ptr, (size_t)pixel->key.len);
  ResEntry *e = declared_entry(app, fn, (LubStr){key, size}, RES_SHADER, kbuf);
  if (e)
    *at = (MadeShader){corner->key.ptr, pixel->key.ptr, e->handle};
  return e;
}

// A texture that the game does not have is not read, but the stage names it,
// so something stands there. It is declared in the frame that draws, because a
// stage as a value can be older than that.
static LubStatus made_bindings(LubContext *ctx, const LubBinding *from,
                               int32_t count, LubBinding *all, int32_t *n) {
  static const char none[] = "lub/no texture";
  for (int32_t i = 0; i < count; i++) {
    LubBinding *to = &all[(*n)++];
    *to = from[i];
    if (to->value.which != LUB_BINDING_VALUE_TEXTURE_REF ||
        to->value.of.texture_ref.id != 0)
      continue;
    LubTextureOptions options = {LUB_GFX_FILTER_LINEAR, LUB_GFX_WRAP_REPEAT,
                                 true, false};
    if (lub_gfx_use_texture_empty(ctx, (LubStr){none, sizeof(none) - 1}, 1, 1,
                                  LUB_GFX_PIXEL_FORMAT_RGBA8, &options,
                                  &to->value.of.texture_ref) != LUB_OK)
      return LUB_ERROR;
  }
  return LUB_OK;
}

enum { MADE_BINDINGS_MAX = 64 };

LubStatus lub_gfx_draw_made(LubContext *ctx, const LubGpuCode *corner,
                            const LubGpuCode *pixel, int32_t count,
                            const LubBinding *more, int32_t more_count,
                            const LubDrawOptions *options, int32_t instances) {
  App *app = lub_api_app(ctx);
  if (count <= 0 || instances <= 0)
    return LUB_OK;
  if (corner->bindings_count + pixel->bindings_count + more_count + 2 >
      MADE_BINDINGS_MAX)
    return lub_api_fail(app, "draw_made: more than %d bindings",
                        MADE_BINDINGS_MAX - 2);
  ResEntry *sh = made_shader(app, corner, pixel);
  if (!sh)
    return LUB_ERROR;
  // The version of the shader comes from both of its stages
  uint32_t mixed =
      ((uint32_t)corner->version ^ (uint32_t)pixel->version) * 2654435769u;
  int32_t version = (int32_t)((mixed ^ mixed >> 15) | 0x80000000u);
  LubShaderRef shader;
  if (use_shader_entry(app, "draw_made", sh, corner->text, pixel->text, false,
                       version, &shader) != LUB_OK)
    return LUB_ERROR;

  LubBinding all[MADE_BINDINGS_MAX];
  int32_t n = 0;
  if (made_bindings(ctx, corner->bindings, corner->bindings_count, all, &n) !=
          LUB_OK ||
      made_bindings(ctx, pixel->bindings, pixel->bindings_count, all, &n) !=
          LUB_OK)
    return LUB_ERROR;
  for (int32_t i = 0; i < more_count; i++)
    all[n++] = more[i];
  static const char kCornerWords[] = "corner_words",
                    kPixelWords[] = "pixel_words";
  const ShaderReflection *refl = &sh->u.sh.refl;
  if (made_words(ctx, refl, corner,
                 (LubStr){kCornerWords, sizeof(kCornerWords) - 1}, all,
                 &n) != LUB_OK ||
      made_words(ctx, refl, pixel,
                 (LubStr){kPixelWords, sizeof(kPixelWords) - 1}, all,
                 &n) != LUB_OK)
    return LUB_ERROR;
  MadeStages made = {corner, pixel};
  return draw(ctx, shader, count, all, n, options, instances, &made);
}

LubStatus lub_gfx_pick(LubContext *ctx, LubAppRef of, LubTextureRef target,
                       int32_t x, int32_t y) {
  App *app = lub_api_app(ctx);
  App *seen = api_app_observed(app, of);
  if (!seen)
    return LUB_OK;
  int eye = of.id ? -1 : lub_xr_eye_of(target.id);
  if (target.id != LUB_MAIN_TEX && eye < 0)
    return lub_api_fail(app, "pick: the target must be MainTex%s",
                        of.id ? "" : " or an XR eye target");
  pick_request(seen, eye, x, y);
  return LUB_OK;
}

LubStatus lub_gfx_pick_result(LubContext *ctx, LubAppRef of, LubPickHit *out) {
  App *app = lub_api_app(ctx);
  App *seen = api_app_observed(app, of);
  const char *callers;
  if (!seen || !pick_result(seen, &out->draw, &callers))
    return LUB_NONE;
  // One line for each caller: "file:line", and "\t" and the Id of its this
  int32_t n = 0;
  for (const char *c = callers; *c; ++c)
    n += *c == '\n' || !c[1];
  LubPickCaller *list =
      (LubPickCaller *)lub_api_frame_memory(app, (size_t)n * sizeof(*list));
  char *line = (char *)lub_api_frame_copy(app, callers, strlen(callers) + 1);
  for (int32_t i = 0; i < n; ++i) {
    char *end = line + strcspn(line, "\n");
    char *next = *end ? end + 1 : end;
    *end = '\0';
    char *tab = strchr(line, '\t');
    if (tab)
      *tab++ = '\0';
    list[i] = (LubPickCaller){lub_str_c(line), lub_str_c(tab ? tab : end)};
    line = next;
  }
  out->callers = list;
  out->callers_count = n;
  return LUB_OK;
}

// What every backend can do: the limit of D3D12 and WebGPU, and the least that
// Vulkan guarantees.
#define DISPATCH_MAX_GROUPS 65535

LubStatus lub_gfx_dispatch(LubContext *ctx, LubShaderRef shader, int32_t x,
                           int32_t y, int32_t z, const LubBinding *bindings,
                           int32_t bindings_count) {
  App *app = lub_api_app(ctx);
  if (app->digest.enabled) {
    digest_tag(app, "dispatch");
    digest_i32(app, x);
    digest_i32(app, y);
    digest_i32(app, z);
    digest_i32(app, shader.id);
    digest_bindings(app, bindings, bindings_count);
  }
  if (!require_backend(app, "dispatch"))
    return LUB_ERROR;
  if (pass_state_in_pass(&app->pass))
    return lub_api_fail(app, "dispatch: must be called outside a pass");
  ResEntry *sh =
      entry_from_handle(app, shader.id, RES_SHADER, "dispatch", "shader");
  if (!sh)
    return LUB_ERROR;
  if (!sh->u.sh.refl.is_compute)
    return lub_api_fail(app, "dispatch: shader '%s' is not a compute shader",
                        sh->key);
  Bindings bs;
  if (split_bindings(app, "dispatch", bindings, bindings_count, &bs) != LUB_OK)
    return LUB_ERROR;
  if (check_uniforms(app, "dispatch", sh, &bs, false) != LUB_OK)
    return LUB_ERROR;
  const int32_t groups[] = {x, y, z};
  for (int i = 0; i < 3; ++i)
    if (groups[i] < 0 || groups[i] > DISPATCH_MAX_GROUPS)
      return lub_api_fail(app,
                          "dispatch: %d x %d x %d groups; each is from 0 "
                          "to %d",
                          (int)x, (int)y, (int)z, DISPATCH_MAX_GROUPS);
  const ShaderReflection *refl = &sh->u.sh.refl;
  BackendPipeline pip = pipeline_cache_get_compute(&app->pip_cache, sh->u.sh.h,
                                                   refl, app->resource_frame);
  ComputeDispatchDesc dd = {0};
  dd.pipeline = pip;
  dd.refl = refl;
  dd.groups_x = x;
  dd.groups_y = y;
  dd.groups_z = z;

  for (int32_t i = 0; i < bs.n_buffers; ++i) {
    const BoundBuffer *bb = &bs.buffers[i];
    if (bb->type != SGL_BUFFER_STORAGE)
      continue;
    if (bb->frame_range &&
        check_frame_range(app, "dispatch", refl, bb) != LUB_OK)
      return LUB_ERROR;
    for (int k = 0; k < refl->storage_buf_count; ++k) {
      if (!lub_str_eq(bb->name, refl->storage_bufs[k].name))
        continue;
      if (dd.n_storage_bufs < SGL_MAX_STORAGE_BUFS) {
        dd.storage_bufs[dd.n_storage_bufs].name = refl->storage_bufs[k].name;
        dd.storage_bufs[dd.n_storage_bufs].buf = bb->buf;
        dd.storage_bufs[dd.n_storage_bufs].offset = bb->offset;
        dd.storage_bufs[dd.n_storage_bufs].bytes = bb->bytes;
        dd.n_storage_bufs++;
      }
      break;
    }
  }
  for (int32_t i = 0; i < bs.n_textures; ++i) {
    LubStr name = bs.textures[i].name;
    ResEntry *te = bs.textures[i].entry;
    if (refl_has_storage_texture(refl, name)) {
      if (!te->u.tex.storage)
        return lub_api_fail(
            app, "dispatch: texture '%s' was not declared with Storage",
            te->key);
      for (int k = 0; k < refl->storage_tex_count; ++k) {
        if (!lub_str_eq(name, refl->storage_texs[k].name))
          continue;
        // WebGPU rejects a mismatch and Vulkan leaves it undefined, so fail the
        // same way on every backend.
        if (te->u.tex.fmt != refl->storage_texs[k].access_format)
          return lub_api_fail(
              app,
              "dispatch: texture '%s' is %s but shader variable '%s' is %s; "
              "declare the texture's format in the shader with "
              "[format(\"...\")] (float4 without it is rgba32f, float is r32f)",
              te->key, pixel_format_name(te->u.tex.fmt),
              refl->storage_texs[k].name,
              pixel_format_name(refl->storage_texs[k].access_format));
        if (dd.n_storage_textures < SGL_MAX_STORAGE_TEXTURES) {
          dd.storage_textures[dd.n_storage_textures].name =
              refl->storage_texs[k].name;
          dd.storage_textures[dd.n_storage_textures].image = te->u.tex.h;
          dd.n_storage_textures++;
        }
        break;
      }
    } else {
      int ti = 0;
      if (refl_texture_index(refl, name, &ti) &&
          dd.texture_count < SGL_MAX_TEXTURES) {
        dd.textures[dd.texture_count].name = refl->texs[ti].name;
        dd.textures[dd.texture_count].image = te->u.tex.h;
        dd.texture_count++;
      }
    }
  }
  for (int i = 0; i < dd.texture_count; ++i)
    for (int j = 0; j < dd.n_storage_textures; ++j)
      if (dd.textures[i].image &&
          dd.textures[i].image == dd.storage_textures[j].image)
        return lub_api_fail(app, "dispatch: same texture cannot be read and "
                                 "written in one dispatch");

  float ubufs[SGL_MAX_UNIFORM_BLOCKS][SGL_MAX_UNIFORM_FLOATS];
  if (bs.n_uniforms > 0 && refl->ub_count > 0) {
    for (int i = 0;
         i < refl->ub_count && dd.uniform_count < SGL_MAX_UNIFORM_BLOCKS; ++i) {
      const ShaderUniformBlock *ub = &refl->ubs[i];
      int size = ub->size_floats < 0 ? 0 : ub->size_floats;
      if (size > SGL_MAX_UNIFORM_FLOATS)
        return lub_api_fail(
            app, "dispatch: uniform block too large (%d floats > %d)", size,
            SGL_MAX_UNIFORM_FLOATS);
      pack_uniform_block(ub, bs.uniforms, bs.n_uniforms,
                         ubufs[dd.uniform_count], size);
      dd.uniforms[dd.uniform_count].stage = ub->stage;
      dd.uniforms[dd.uniform_count].slot = ub->slot;
      dd.uniforms[dd.uniform_count].data = ubufs[dd.uniform_count];
      dd.uniforms[dd.uniform_count].bytes = (size_t)size * sizeof(float);
      dd.uniform_count++;
    }
  }
  if (x && y && z) {
    gpu_time_pass_begin(app,
                        "dispatch"); // throwaway: so that its time is counted
    g_backend->dispatch(app->proc, &dd);
    gpu_time_pass_end(app);
  }
  return LUB_OK;
}

// ------------------------------------------------------------- readback

#define RB_MAX_DEPTH 32
#define RB_MAX_QUEUES 16

typedef struct RbItem {
  BackendReadback req;
  ReadbackResult rb;
  int32_t id;
  // In the guaranteed mode, the first frame at which it can be delivered (the
  // requested frame + 2). 0 for requests made outside a frame.
  int64_t due_frame;
  enum { RB_EMPTY = 0, RB_PENDING, RB_READY, RB_FAILED } state;
} RbItem;

typedef struct RbQueue {
  char key[LUB_KEY_MAX];
  int depth, head, count;
  int64_t last_seen_frame; // Last frame it was polled. Swept when polling stops
  RbItem items[RB_MAX_DEPTH];
} RbQueue;

struct GfxReadbackQueues {
  int n;
  RbQueue q[RB_MAX_QUEUES];
};

static void rb_item_clear(RbItem *it) {
  if (it->req && g_backend && g_backend->destroy_readback)
    g_backend->destroy_readback(it->req);
  it->req = 0;
  free(it->rb.data);
  memset(&it->rb, 0, sizeof(it->rb));
  it->state = RB_EMPTY;
}

static void rb_queue_clear(RbQueue *q) {
  for (int k = 0; k < RB_MAX_DEPTH; ++k)
    rb_item_clear(&q->items[k]);
  q->head = 0;
  q->count = 0;
}

void api_gfx_shutdown(App *app) {
  if (app->frame_ranges) {
    free(app->frame_ranges->items);
    free(app->frame_ranges);
    app->frame_ranges = NULL;
  }
  api_gfx_drop_reads(app);
}

void api_gfx_drop_reads(App *app) {
  struct GfxReadbackQueues *qs = app->readbacks;
  if (!qs)
    return;
  for (int i = 0; i < qs->n; ++i)
    rb_queue_clear(&qs->q[i]);
  free(qs);
  app->readbacks = NULL;
}

// Drop queues that have not been polled for resource_sweep_after_frames.
void api_gfx_frame_end(App *app) {
  struct GfxReadbackQueues *qs = app->readbacks;
  if (!qs || app->resource_sweep_after_frames <= 0)
    return;
  int64_t cf = app->resource_frame;
  int64_t thr = (int64_t)app->resource_sweep_after_frames;
  for (int i = 0; i < qs->n;) {
    if (cf - qs->q[i].last_seen_frame > thr) {
      rb_queue_clear(&qs->q[i]);
      qs->q[i] = qs->q[qs->n - 1];
      memset(&qs->q[qs->n - 1], 0, sizeof(RbQueue));
      qs->n--;
    } else {
      ++i;
    }
  }
}

static RbQueue *rb_queue_get(App *app, const char *fn, LubStr key) {
  char kbuf[LUB_KEY_MAX];
  if (!key_arg(app, key, kbuf, fn))
    return NULL;
  if (!app->readbacks) {
    app->readbacks =
        (struct GfxReadbackQueues *)calloc(1, sizeof(*app->readbacks));
    if (!app->readbacks) {
      lub_api_fail(app, "%s: out of memory", fn);
      return NULL;
    }
  }
  struct GfxReadbackQueues *qs = app->readbacks;
  for (int i = 0; i < qs->n; ++i)
    if (lub_str_eq(key, qs->q[i].key)) {
      qs->q[i].last_seen_frame = app->resource_frame;
      return &qs->q[i];
    }
  if (qs->n >= RB_MAX_QUEUES) {
    lub_api_fail(app, "%s: too many keys (max %d)", fn, RB_MAX_QUEUES);
    return NULL;
  }
  RbQueue *q = &qs->q[qs->n];
  memcpy(q->key, kbuf, sizeof(kbuf));
  int depth = app->readback_depth;
  if (depth < 1)
    depth = 1;
  if (depth > RB_MAX_DEPTH)
    depth = RB_MAX_DEPTH;
  q->depth = depth;
  q->head = 0;
  q->count = 0;
  q->last_seen_frame = app->resource_frame;
  qs->n++;
  return q;
}

// Advance the request.
// true if complete (READY / FAILED).
static bool rb_poll_item(RbItem *it, bool wait) {
  if (it->state != RB_PENDING)
    return true;
  ReadbackResult out = {0};
  ReadbackPollStatus st = g_backend->poll_readback(it->req, wait, &out);
  if (st == READBACK_POLL_PENDING)
    return false;
  g_backend->destroy_readback(it->req);
  it->req = 0;
  it->rb = out;
  it->state = st == READBACK_POLL_READY ? RB_READY : RB_FAILED;
  return true;
}

// Whether the first request can be delivered.
// In the guaranteed mode, do not deliver until the requested frame + 2, and
// wait for the GPU if it has not finished by that frame.
static bool rb_poll_head(App *app, RbItem *it) {
  if (!app->readback_fixed_latency)
    return rb_poll_item(it, false);
  if ((int64_t)app->frame_index < it->due_frame)
    return false;
  return rb_poll_item(it, true);
}

bool api_gfx_readbacks_due_ready(App *app) {
  struct GfxReadbackQueues *qs = app->readbacks;
  if (!qs)
    return true;
  for (int i = 0; i < qs->n; ++i) {
    RbQueue *q = &qs->q[i];
    for (int k = 0; k < q->count; ++k) {
      RbItem *it = &q->items[(q->head + k) % RB_MAX_DEPTH];
      if ((int64_t)app->frame_index < it->due_frame)
        break; // Later requests are newer
      if (!rb_poll_item(it, false))
        return false;
    }
  }
  return true;
}

LubStatus lub_gfx_request_read(LubContext *ctx, LubStr key,
                               LubTextureRef texture, int32_t id) {
  App *app = lub_api_app(ctx);
  const char *fn = "request_read";
  if (!require_backend(app, fn))
    return LUB_ERROR;
  if (pass_state_in_pass(&app->pass))
    return lub_api_fail(app, "%s: not between BeginPass and EndPass", fn);
  if (texture.id == LUB_MAIN_TEX || lub_xr_eye_of(texture.id) >= 0)
    return lub_api_fail(app,
                        "%s: only a texture declared with "
                        "UseTexture or UseTextureEmpty can be read",
                        fn);
  RbQueue *q = rb_queue_get(app, fn, key);
  if (!q)
    return LUB_ERROR;
  const ResEntry *e =
      entry_from_handle(app, texture.id, RES_TEXTURE, fn, "texture");
  if (!e)
    return LUB_ERROR;
  if (is_depth_format(e->u.tex.fmt))
    return lub_api_fail(app, "%s: a depth texture cannot be read", fn);
  if (!g_backend->request_readback_image || !g_backend->poll_readback ||
      !g_backend->destroy_readback)
    return lub_api_fail(app, "%s: the backend cannot read textures", fn);
  if (q->count >= q->depth)
    return LUB_OK;
  BackendReadback req = 0;
  if (!g_backend->request_readback_image(app->proc, e->u.tex.h, e->u.tex.w,
                                         e->u.tex.h_, e->u.tex.fmt, &req) ||
      !req)
    return lub_api_fail(app, "%s: the backend refused to read '%s'", fn,
                        e->key);
  RbItem *it = &q->items[(q->head + q->count) % RB_MAX_DEPTH];
  rb_item_clear(it);
  it->req = req;
  it->state = RB_PENDING;
  it->id = id;
  it->due_frame = app->proc->in_frame ? (int64_t)app->frame_index + 2 : 0;
  q->count++;
  return LUB_OK;
}

LubStatus lub_gfx_take_read(LubContext *ctx, LubStr key, LubTextureRead *out) {
  App *app = lub_api_app(ctx);
  if (!require_backend(app, "take_read"))
    return LUB_ERROR;
  RbQueue *q = rb_queue_get(app, "take_read", key);
  if (!q)
    return LUB_ERROR;
  if (q->count == 0 || !rb_poll_head(app, &q->items[q->head]))
    return LUB_NONE;
  RbItem *it = &q->items[q->head];
  q->head = (q->head + 1) % RB_MAX_DEPTH;
  q->count--;
  if (it->state == RB_FAILED) {
    rb_item_clear(it);
    return lub_api_fail(app, "take_read: reading the texture failed");
  }
  *out = (LubTextureRead){
      it->id,
      it->rb.w,
      it->rb.h,
      (LubGfxPixelFormat)it->rb.fmt,
      it->rb.stride,
      lub_api_bytes(app, it->rb.data, (int32_t)it->rb.data_bytes)};
  app_frame_garbage_push(app, it->rb.data);
  it->rb.data = NULL;
  rb_item_clear(it);
  return LUB_OK;
}
