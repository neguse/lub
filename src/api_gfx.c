// C API for gfx (include/lub/lub_api.h).
// Validation and resource resolution live here, and each language binding only
// repacks into desc.
#include "api_internal.h"
#include "backend.h"
#include "enums.h"
#include "gpu_time.h"
#include "host_api.h"
#include "pass.h"
#include "pick.h"
#include "pipeline.h"
#include "resources.h"
#include "shader.h"
#include <SDL3/SDL.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

// Special handle that refers to the swapchain (returned by lub_gfx_main_tex()).
#define LUB_GFX_MAIN_TEX ((LubHandle) - 1)
#define LUB_GFX_MAX_COLOR_TARGETS SGL_MAX_COLOR_TARGETS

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

// Bytes per pixel for formats that can be initialized from a byte array.
// 0 = cannot be initialized.
static int bytes_per_pixel(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_RGBA8:
    return 4;
  case SGL_PF_R8:
    return 1;
  case SGL_PF_RG8:
    return 2;
  default:
    return 0;
  }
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

bool shader_compile_for_backend(const char *vs, const char *fs,
                                ShaderBlob *out_vs, ShaderBlob *out_fs,
                                ShaderReflection *out_refl, char *err,
                                size_t err_size) {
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
  return ok;
}

bool shader_compile_compute_for_backend(const char *cs, ShaderBlob *out_cs,
                                        ShaderReflection *out_refl, char *err,
                                        size_t err_size) {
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
  return ok;
}

// The version argument of use_*.
// NULL declares "the content changed", and the runtime issues a new effective
// version. Non-NULL is an identity claim.
static int64_t effective_version(App *app, const int32_t *version,
                                 bool *declared) {
  if (!version) {
    *declared = true;
    return res_table_next_revision(&app->res);
  }
  *declared = false;
  return (int64_t)*version;
}

// The same key refers to the same thing, so declaring different versions within
// one callback is a contradiction. A declaration in a different callback is
// treated as an edit, even within the same host frame or after a call that
// ended in an error.
static bool declare_conflicts(const App *app, const ResEntry *e, int64_t ver) {
  return e->declared_epoch == app->declare_epoch && e->declared_version != ver;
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
                                const char *fn, const char *what, LubHandle h) {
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

static ResEntry *entry_from_handle(App *app, LubHandle h, ResKind kind,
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
                 kind == RES_TEXTURE  ? "texture"
                 : kind == RES_BUFFER ? "buffer"
                                      : "shader");
    return NULL;
  }
  return e;
}

// The backend (renderer) starts after OnInit (lub_host_start).
// Calling an API that touches the backend before that finds g_backend NULL, so
// return an error instead of crashing.
static bool require_backend(App *app, const char *fn) {
  if (app->proc->phase == APP_PHASE_POST_BACKEND && g_backend)
    return true;
  lub_api_fail(app,
               "%s: not available in OnInit (the renderer starts after "
               "OnInit)",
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

LubHandle lub_gfx_main_tex(LubContext *ctx) {
  (void)ctx;
  return LUB_GFX_MAIN_TEX;
}

void lub_gfx_size(LubContext *ctx, int32_t *out_w, int32_t *out_h) {
  App *app = lub_api_app(ctx);
  int x = 0, y = 0, w = 0, h = 0;
  if (app && app->opened_by) {
    // The main of an opened app is the App.Step target
    w = app->main_w;
    h = app->main_h;
  } else if (app && app->proc->window) {
    lub_host_main_rect(app->proc, &x, &y, &w, &h);
  }
  if (w <= 0)
    w = 1280;
  if (h <= 0)
    h = 720;
  if (out_w)
    *out_w = w;
  if (out_h)
    *out_h = h;
}

static LubHandle lookup_kind(App *app, LubStr key, ResKind kind) {
  if (key.len <= 0)
    return 0;
  ResEntry *e = res_table_get_n(&app->res, key.ptr, (size_t)key.len);
  return e && e->kind == kind ? e->handle : 0;
}

LubHandle lub_gfx_lookup_texture(LubContext *ctx, LubStr key) {
  return lookup_kind(lub_api_app(ctx), key, RES_TEXTURE);
}

LubHandle lub_gfx_lookup_shader(LubContext *ctx, LubStr key) {
  return lookup_kind(lub_api_app(ctx), key, RES_SHADER);
}

LubHandle lub_gfx_lookup_buffer(LubContext *ctx, LubStr key) {
  return lookup_kind(lub_api_app(ctx), key, RES_BUFFER);
}

bool lub_gfx_resource_info(LubContext *ctx, int32_t handle, LubStr *key,
                           int32_t *version) {
  App *app = lub_api_app(ctx);
  ResEntry *e = res_table_get_by_handle(&app->res, handle);
  if (!e)
    return false;
  if (key)
    *key = lub_str_c(e->key);
  if (version)
    *version = (int32_t)e->version;
  return true;
}

// ------------------------------------------------------------ resources

static size_t next_pow2(size_t n) {
  size_t p = 1;
  while (p < n)
    p <<= 1;
  return p;
}

// bytes < 0 is a call without data.
// Succeeds if the version matches; otherwise returns LUB_NOT_FOUND without
// changing anything.
static LubStatus use_buffer_impl(App *app, LubStr key, int32_t type,
                                 const void *data, int32_t bytes,
                                 const int32_t *version, LubHandle *out) {
  bool deferred = bytes < 0;
  if (!require_backend(app, "use_buffer"))
    return LUB_ERROR;
  char kbuf[LUB_KEY_MAX];
  if (!key_arg(app, key, kbuf, "use_buffer"))
    return LUB_ERROR;
  if (type != SGL_BUFFER_INDEX && type != SGL_BUFFER_STORAGE)
    return lub_api_fail(app, "use_buffer: only INDEX/STORAGE are supported");
  if (!deferred && bytes <= 0)
    return lub_api_fail(app, "use_buffer: empty data");
  if (!deferred && !data && type != SGL_BUFFER_STORAGE)
    return lub_api_fail(app,
                        "use_buffer: VERTEX/INDEX buffers must be given data");

  bool declared = false;
  int64_t ver = effective_version(app, version, &declared);
  ResEntry *e = deferred ? res_table_get(&app->res, kbuf)
                         : res_table_get_or_create(&app->res, kbuf, RES_BUFFER);
  if (deferred && !e)
    return LUB_NOT_FOUND;
  if (deferred && e->kind != RES_BUFFER)
    return lub_api_fail(
        app, "use_buffer: key '%s' already used as different kind", kbuf);
  if (!e)
    return lub_api_fail(
        app, "use_buffer: key '%s' already used as different kind", kbuf);
  res_table_touch(e, app->resource_frame);

  if (!declared && e->version == ver && e->u.buf.h != 0) {
    declare_mark(app, e, ver);
    *out = e->handle;
    return LUB_OK;
  }
  // A declaration without data does not count as a declaration when it merely
  // misses (a match was counted as a declaration above).
  if (deferred)
    return LUB_NOT_FOUND;
  if (!declared && declare_conflicts(app, e, ver))
    return lub_api_fail(
        app,
        "use_buffer: key '%s' declared twice in a frame with different "
        "versions; use frame_buffer for per-draw data",
        kbuf);
  declare_mark(app, e, ver);

  size_t new_bytes = (size_t)bytes;
  size_t cap = e->u.buf.capacity_bytes;
  bool resizable = e->u.buf.h != 0 && e->u.buf.type == (SglBufferType)type &&
                   data && !g_backend->binds_whole_buffers;
  // If Gfx.Pick uses it to replay this frame's draws, hand it over and create a
  // new one
  bool taken = e->u.buf.h != 0 && pick_take_buffer(app, e->u.buf.h);
  if (e->u.buf.h != 0 && e->u.buf.type == (SglBufferType)type && data &&
      !taken &&
      (new_bytes == cap ||
       (resizable && new_bytes < cap && new_bytes >= cap / 4))) {
    g_backend->update_buffer(e->u.buf.h, data, new_bytes);
  } else {
    if (e->u.buf.h != 0 && !taken)
      g_backend->destroy_buffer(e->u.buf.h);
    // A resized buffer is rounded up so that the extra room absorbs the next
    // change.
    cap = resizable ? next_pow2(new_bytes) : new_bytes;
    e->u.buf.h = g_backend->make_buffer((SglBufferType)type,
                                        cap == new_bytes ? data : NULL, cap);
    if (e->u.buf.h != 0 && cap != new_bytes)
      g_backend->update_buffer(e->u.buf.h, data, new_bytes);
    e->u.buf.type = (SglBufferType)type;
    e->u.buf.capacity_bytes = cap;
  }
  e->u.buf.size_bytes = new_bytes;
  e->version = ver;
  *out = e->handle;
  return LUB_OK;
}

// Declaration with data == NULL.
// Succeeds only when the version matches; a mismatch returns LUB_NOT_FOUND.
// A call that has no version either (data_count is not LUB_DATA_DEFERRED) is an
// error.
static LubStatus use_buffer_no_data(App *app, const char *fn, LubStr key,
                                    int32_t type, int32_t data_count,
                                    const int32_t *version, LubHandle *out) {
  LubStatus st = use_buffer_impl(app, key, type, NULL, -1, version, out);
  if (st == LUB_NOT_FOUND && !version && data_count != LUB_DATA_DEFERRED)
    return lub_api_fail(app, "%s: data is required unless the version is given",
                        fn);
  return st;
}

// A declaration with a version decides identity by the version, not by the data
// contents, so the data length is not added to the digest (matching the path
// that does not read the data).
static void digest_use_buffer(App *app, const char *tag, LubStr key,
                              int32_t type, int32_t data_count,
                              const int32_t *version) {
  digest_tag(app, tag);
  digest_str(app, key);
  digest_i32(app, type);
  digest_i32(app, version ? 0 : data_count);
  digest_i32(app, version ? *version : 0);
}

// data is a float array.
// INDEX is copied to uint32 before being passed.
static LubStatus use_buffer_floats(App *app, const char *fn, LubStr key,
                                   int32_t type, const float *data,
                                   int32_t data_count, const int32_t *version,
                                   LubHandle *out) {
  if (!data) {
    LubStatus st =
        use_buffer_no_data(app, fn, key, type, data_count, version, out);
    if (st == LUB_OK && app->digest.enabled)
      digest_use_buffer(app, fn, key, type, 0, version);
    return st;
  }
  if (app->digest.enabled)
    digest_use_buffer(app, fn, key, type, data_count, version);
  if (data_count <= 0)
    return lub_api_fail(app, "%s: empty data", fn);
  if (type == SGL_BUFFER_INDEX) {
    // Check a stored version match before allocating and converting every
    // element, so re-asserting an unchanged INDEX buffer does not read data.
    if (version) {
      LubStatus hit = use_buffer_impl(app, key, type, NULL, -1, version, out);
      if (hit != LUB_NOT_FOUND)
        return hit;
    }
    uint32_t *idx = (uint32_t *)malloc(sizeof(uint32_t) * (size_t)data_count);
    if (!idx)
      return lub_api_fail(app, "%s: out of memory", fn);
    for (int32_t i = 0; i < data_count; ++i)
      idx[i] = (uint32_t)data[i];
    LubStatus st =
        use_buffer_impl(app, key, type, idx,
                        data_count * (int32_t)sizeof(uint32_t), version, out);
    free(idx);
    return st;
  }
  return use_buffer_impl(app, key, type, data,
                         data_count * (int32_t)sizeof(float), version, out);
}

LubStatus lub_gfx_use_buffer(LubContext *ctx, LubStr key, int32_t type,
                             const float *data, int32_t data_count,
                             const int32_t *version, LubHandle *out) {
  return use_buffer_floats(lub_api_app(ctx), "use_buffer", key, type, data,
                           data_count, version, out);
}

LubStatus lub_gfx_use_buffer_array(LubContext *ctx, LubStr key, int32_t type,
                                   const float *data, int32_t data_count,
                                   const int32_t *version, LubHandle *out) {
  return use_buffer_floats(lub_api_app(ctx), "use_buffer_array", key, type,
                           data, data_count, version, out);
}

LubStatus lub_gfx_use_buffer_ints(LubContext *ctx, LubStr key, int32_t type,
                                  const int32_t *data, int32_t data_count,
                                  const int32_t *version, LubHandle *out) {
  App *app = lub_api_app(ctx);
  if (!data) {
    LubStatus st = use_buffer_no_data(app, "use_buffer_ints", key, type,
                                      data_count, version, out);
    if (st == LUB_OK && app->digest.enabled)
      digest_use_buffer(app, "use_buffer_ints", key, type, 0, version);
    return st;
  }
  if (app->digest.enabled)
    digest_use_buffer(app, "use_buffer_ints", key, type, data_count, version);
  if (data_count <= 0)
    return lub_api_fail(app, "use_buffer_ints: empty data");
  if (type == SGL_BUFFER_INDEX || type == SGL_BUFFER_STORAGE) {
    // index is u32, and STORAGE is read by the shader's StructuredBuffer<int> /
    // <uint>. Use the int32 bit pattern as is
    return use_buffer_impl(app, key, type, data,
                           data_count * (int32_t)sizeof(uint32_t), version,
                           out);
  }
  float *f = (float *)malloc(sizeof(float) * (size_t)data_count);
  if (!f)
    return lub_api_fail(app, "use_buffer_ints: out of memory");
  for (int32_t i = 0; i < data_count; ++i)
    f[i] = (float)data[i];
  LubStatus st = use_buffer_impl(
      app, key, type, f, data_count * (int32_t)sizeof(float), version, out);
  free(f);
  return st;
}

LubStatus lub_gfx_use_buffer_empty(LubContext *ctx, LubStr key, int32_t type,
                                   int32_t count, const int32_t *version,
                                   LubHandle *out) {
  App *app = lub_api_app(ctx);
  if (app->digest.enabled) {
    digest_tag(app, "use_buffer_empty");
    digest_str(app, key);
    digest_i32(app, type);
    digest_i32(app, count);
    digest_i32(app, version ? *version : 0);
  }
  if (count <= 0)
    return lub_api_fail(app, "use_buffer: count must be > 0");
  return use_buffer_impl(app, key, type, NULL, count * (int32_t)sizeof(float),
                         version, out);
}

// A frame_buffer range has no key, and its handle points to a position in this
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

static bool is_frame_range_handle(LubHandle h) {
  return h > 0 && (h & FRAME_RANGE_BIT) != 0;
}

// NULL if it is not a range of this frame.
static const FrameRangeEntry *frame_range_entry(App *app, LubHandle h) {
  struct GfxFrameRanges *r = app->frame_ranges;
  if (!r || !app->proc->in_frame || r->frame != (int64_t)app->frame_index)
    return NULL;
  uint32_t index = ((uint32_t)h - r->first_id) & FRAME_RANGE_ID_MASK;
  return index < (uint32_t)r->count ? &r->items[index] : NULL;
}

// Upper limit of a single allocation.
// A size at which one range can be bound on every backend: the guaranteed
// minimum of Vulkan's maxStorageBufferRange and WebGPU's
// maxStorageBufferBindingSize.
#define FRAME_BUFFER_MAX_BYTES (128 * 1024 * 1024)

static LubStatus frame_buffer_check(App *app, const char *fn, int32_t type,
                                    const void *data, int32_t count) {
  if (app->digest.enabled) {
    digest_tag(app, fn);
    digest_i32(app, type);
    digest_i32(app, count);
  }
  if (!require_backend(app, fn))
    return LUB_ERROR;
  if (!app->proc->in_frame)
    return lub_api_fail(app, "%s: only available inside a frame", fn);
  if (type != SGL_BUFFER_INDEX && type != SGL_BUFFER_STORAGE)
    return lub_api_fail(app, "%s: only INDEX/STORAGE are supported", fn);
  if (!data || count <= 0)
    return lub_api_fail(app, "%s: empty data", fn);
  if ((int64_t)count * 4 > FRAME_BUFFER_MAX_BYTES)
    return lub_api_fail(app,
                        "%s: %lld bytes is over the limit of %d bytes; split "
                        "the data into several ranges",
                        fn, (long long)count * 4, FRAME_BUFFER_MAX_BYTES);
  return LUB_OK;
}

// data is count 4-byte values.
static LubStatus frame_buffer_store(App *app, const char *fn, int32_t type,
                                    const void *data, int32_t count,
                                    LubHandle *out) {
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
  size_t bytes = (size_t)count * 4;
  if (!g_backend->frame_buffer((SglBufferType)type, data, bytes, &e->range))
    return lub_api_fail(app, "%s: out of memory (%zu bytes)", fn, bytes);
  e->type = (SglBufferType)type;
  r->count++;
  *out = (LubHandle)(FRAME_RANGE_BIT | (r->next_id & FRAME_RANGE_ID_MASK));
  r->next_id = (r->next_id + 1) & FRAME_RANGE_ID_MASK;
  return LUB_OK;
}

static LubStatus frame_buffer_floats(App *app, const char *fn, int32_t type,
                                     const float *data, int32_t count,
                                     LubHandle *out) {
  if (frame_buffer_check(app, fn, type, data, count) != LUB_OK)
    return LUB_ERROR;
  if (type != SGL_BUFFER_INDEX)
    return frame_buffer_store(app, fn, type, data, count, out);
  uint32_t *idx = (uint32_t *)malloc(sizeof(uint32_t) * (size_t)count);
  if (!idx)
    return lub_api_fail(app, "%s: out of memory", fn);
  for (int32_t i = 0; i < count; ++i)
    idx[i] = (uint32_t)data[i];
  LubStatus st = frame_buffer_store(app, fn, type, idx, count, out);
  free(idx);
  return st;
}

LubStatus lub_gfx_frame_buffer(LubContext *ctx, int32_t type, const float *data,
                               int32_t data_count, LubHandle *out) {
  return frame_buffer_floats(lub_api_app(ctx), "frame_buffer", type, data,
                             data_count, out);
}

LubStatus lub_gfx_frame_buffer_array(LubContext *ctx, int32_t type,
                                     const float *data, int32_t data_count,
                                     LubHandle *out) {
  return frame_buffer_floats(lub_api_app(ctx), "frame_buffer_array", type, data,
                             data_count, out);
}

LubStatus lub_gfx_frame_buffer_ints(LubContext *ctx, int32_t type,
                                    const int32_t *data, int32_t data_count,
                                    LubHandle *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "frame_buffer_ints";
  if (frame_buffer_check(app, fn, type, data, data_count) != LUB_OK)
    return LUB_ERROR;
  // index is u32, and STORAGE is read by the shader's StructuredBuffer<int> /
  // <uint>, so use the int32 bit pattern as is
  if (type == SGL_BUFFER_INDEX || type == SGL_BUFFER_STORAGE)
    return frame_buffer_store(app, fn, type, data, data_count, out);
  float *f = (float *)malloc(sizeof(float) * (size_t)data_count);
  if (!f)
    return lub_api_fail(app, "%s: out of memory", fn);
  for (int32_t i = 0; i < data_count; ++i)
    f[i] = (float)data[i];
  LubStatus st = frame_buffer_store(app, fn, type, f, data_count, out);
  free(f);
  return st;
}

// Body of use_texture.
// pixels is borrowed only for the duration of the call.
typedef struct TextureDesc {
  int32_t w, h;
  int32_t format;
  const uint8_t *pixels;
  int32_t pixels_len;
  int32_t filter, wrap;
  bool target, storage;
  // Query without pixels.
  // Succeeds if the version matches; otherwise LUB_NOT_FOUND without changing
  // anything.
  bool deferred;
} TextureDesc;

static LubStatus use_texture_impl(App *app, LubStr key, const TextureDesc *d,
                                  const int32_t *version, LubHandle *out) {
  if (!require_backend(app, "use_texture"))
    return LUB_ERROR;
  char kbuf[LUB_KEY_MAX];
  if (!key_arg(app, key, kbuf, "use_texture"))
    return LUB_ERROR;
  if (!is_known_format(d->format))
    return lub_api_fail(app, "use_texture: format not supported "
                             "(RGBA8/R8/RG8/R16F/RG16F/R32F/RGBA16F/RGBA32F/"
                             "depth target formats only)");
  SglPixelFormat fmt = (SglPixelFormat)d->format;
  SglFilter filter = SGL_FILTER_LINEAR;
  SglWrap wrap = SGL_WRAP_REPEAT;
  bool filter_explicit = false;
  if (d->filter != 0) {
    if (d->filter != SGL_FILTER_LINEAR && d->filter != SGL_FILTER_NEAREST)
      return lub_api_fail(app,
                          "use_texture: opts.filter must be LINEAR or NEAREST");
    filter = (SglFilter)d->filter;
    filter_explicit = true;
  }
  if (d->wrap != 0) {
    if (d->wrap != SGL_WRAP_REPEAT && d->wrap != SGL_WRAP_CLAMP)
      return lub_api_fail(app,
                          "use_texture: opts.wrap must be REPEAT or CLAMP");
    wrap = (SglWrap)d->wrap;
  }
  bool has_data = d->pixels != NULL;
  if (d->target && has_data)
    return lub_api_fail(
        app, "use_texture: render target cannot be initialized with data");
  if (d->storage && has_data)
    return lub_api_fail(
        app, "use_texture: storage texture cannot be initialized with data");
  bool depth = is_depth_format(fmt);
  if (depth && !d->target)
    return lub_api_fail(
        app,
        "use_texture: depth formats are only supported with {target=true}");
  if (depth && d->storage)
    return lub_api_fail(app,
                        "use_texture: depth formats cannot use storage=true");
  if (depth) {
    // WebGPU can only sample depth as unfilterable-float; a filtering sampler
    // is a validation error there (and LINEAR on D32 is optional in Vulkan).
    if (filter_explicit && filter == SGL_FILTER_LINEAR)
      return lub_api_fail(
          app, "use_texture: depth textures must use NEAREST filter");
    filter = SGL_FILTER_NEAREST;
  }
  if (d->w <= 0 || d->h <= 0)
    return lub_api_fail(app, "use_texture: invalid size %dx%d", d->w, d->h);

  bool declared = false;
  int64_t ver = effective_version(app, version, &declared);
  ResEntry *e = d->deferred
                    ? res_table_get(&app->res, kbuf)
                    : res_table_get_or_create(&app->res, kbuf, RES_TEXTURE);
  if (d->deferred && !e)
    return LUB_NOT_FOUND;
  if (d->deferred && e->kind != RES_TEXTURE)
    return lub_api_fail(
        app, "use_texture: key '%s' already used as different kind", kbuf);
  if (!e)
    return lub_api_fail(
        app, "use_texture: key '%s' already used as different kind", kbuf);
  res_table_touch(e, app->resource_frame);

  bool sampler_changed =
      (e->u.tex.h != 0) && (e->u.tex.filter != filter || e->u.tex.wrap != wrap);
  bool target_changed = (e->u.tex.h != 0) && (e->u.tex.is_target != d->target);
  bool storage_changed = (e->u.tex.h != 0) && (e->u.tex.storage != d->storage);
  if (!declared && e->version == ver && e->u.tex.h != 0 && !sampler_changed &&
      !target_changed && !storage_changed) {
    *out = e->handle;
    return LUB_OK;
  }
  if (d->deferred)
    return LUB_NOT_FOUND;

  size_t new_bytes = 0;
  if (has_data) {
    int bpp = bytes_per_pixel(fmt);
    if (bpp == 0)
      return lub_api_fail(app, "use_texture: this texture format cannot be "
                               "initialized with byte data");
    size_t expected = (size_t)d->w * (size_t)d->h * (size_t)bpp;
    if ((size_t)d->pixels_len != expected)
      return lub_api_fail(
          app, "use_texture: byte size mismatch: got %d, expected %zu",
          d->pixels_len, expected);
    new_bytes = expected;
  }

  bool same_shape = (e->u.tex.h != 0) && (e->u.tex.w == d->w) &&
                    (e->u.tex.h_ == d->h) && (e->u.tex.fmt == fmt);
  // If Gfx.Pick uses it to replay this frame's draws, hand it over and create a
  // new one
  bool taken = e->u.tex.h != 0 && pick_take_image(app, e->u.tex.h);
  if (same_shape && !sampler_changed && !target_changed && !storage_changed &&
      has_data && new_bytes > 0 && !taken) {
    g_backend->update_image(e->u.tex.h, d->pixels, new_bytes);
  } else {
    if (e->u.tex.h != 0 && !taken)
      g_backend->destroy_image(e->u.tex.h);
    ImageDesc id = {
        .fmt = fmt,
        .w = d->w,
        .h = d->h,
        .data = has_data ? d->pixels : NULL,
        .data_bytes = new_bytes,
        .filter = filter,
        .wrap = wrap,
        .render_target = d->target,
        .storage = d->storage,
    };
    e->u.tex.h = g_backend->make_image(&id);
    e->u.tex.w = d->w;
    e->u.tex.h_ = d->h;
    e->u.tex.fmt = fmt;
  }
  e->u.tex.filter = filter;
  e->u.tex.wrap = wrap;
  e->u.tex.is_target = d->target;
  e->u.tex.storage = d->storage;
  e->version = ver;
  *out = e->handle;
  return LUB_OK;
}

static void texture_desc_init(TextureDesc *d, int32_t w, int32_t h, int32_t fmt,
                              const LubTextureOpts *opts) {
  memset(d, 0, sizeof(*d));
  d->w = w;
  d->h = h;
  d->format = fmt;
  if (opts) {
    d->filter = opts->has_filter ? opts->filter : 0;
    d->wrap = opts->has_wrap ? opts->wrap : 0;
    d->target = opts->has_target && opts->target;
    d->storage = opts->has_storage && opts->storage;
  }
}

// A declaration with a version decides identity by the version, not by the
// pixel contents, so the pixels length is not added to the digest (matching the
// path that does not read the pixels).
static void digest_use_texture(App *app, LubStr key, int32_t w, int32_t h,
                               int32_t fmt, int32_t px_len,
                               const int32_t *version) {
  digest_tag(app, "use_texture");
  digest_str(app, key);
  digest_i32(app, w);
  digest_i32(app, h);
  digest_i32(app, fmt);
  digest_i32(app, version ? 0 : px_len);
  digest_i32(app, version ? *version : 0);
}

// If px_len is LUB_DATA_DEFERRED and px is NULL, this is a query that succeeds
// only when the version matches (distinguished from a declaration without px).
static LubStatus use_texture_bytes_digested(App *app, LubStr key, int32_t w,
                                            int32_t h, int32_t fmt,
                                            const uint8_t *px, int32_t px_len,
                                            const int32_t *version,
                                            const LubTextureOpts *opts,
                                            LubHandle *out) {
  bool deferred = !px && px_len == LUB_DATA_DEFERRED;
  if (app->digest.enabled && !deferred)
    digest_use_texture(app, key, w, h, fmt, px_len, version);
  TextureDesc d;
  texture_desc_init(&d, w, h, fmt, opts);
  d.pixels = px;
  d.pixels_len = px ? px_len : 0;
  d.deferred = deferred;
  LubStatus st = use_texture_impl(app, key, &d, version, out);
  if (deferred && st == LUB_OK && app->digest.enabled)
    digest_use_texture(app, key, w, h, fmt, 0, version);
  return st;
}

LubStatus lub_gfx_use_texture_bytes(LubContext *ctx, LubStr key, int32_t w,
                                    int32_t h, int32_t fmt, const uint8_t *px,
                                    int32_t px_len, const int32_t *version,
                                    const LubTextureOpts *opts,
                                    LubHandle *out) {
  return use_texture_bytes_digested(lub_api_app(ctx), key, w, h, fmt, px,
                                    px_len, version, opts, out);
}

// px is an array of byte values (0..255).
LubStatus lub_gfx_use_texture(LubContext *ctx, LubStr key, int32_t w, int32_t h,
                              int32_t fmt, const int32_t *px, int32_t px_count,
                              const int32_t *version,
                              const LubTextureOpts *opts, LubHandle *out) {
  App *app = lub_api_app(ctx);
  uint8_t *bytes = NULL;
  if (px) {
    bytes = (uint8_t *)malloc((size_t)(px_count > 0 ? px_count : 1));
    if (!bytes)
      return lub_api_fail(app, "use_texture: out of memory");
    for (int32_t i = 0; i < px_count; ++i) {
      int32_t v = px[i];
      bytes[i] = (uint8_t)(v < 0 ? 0 : v > 255 ? 255 : v);
    }
  }
  LubStatus st = use_texture_bytes_digested(app, key, w, h, fmt, bytes,
                                            px_count, version, opts, out);
  free(bytes);
  return st;
}

// Compile and swap in vs/fs (graphics) or cs (compute).
// On failure, keep the existing shader and only log if there is one; otherwise
// LUB_ERROR.
static LubStatus use_shader_impl(App *app, const char *fn, LubStr key,
                                 LubStr vs, LubStr fs, LubStr cs,
                                 const int32_t *version, LubHandle *out) {
  if (!require_backend(app, fn))
    return LUB_ERROR;
  char kbuf[LUB_KEY_MAX];
  if (!key_arg(app, key, kbuf, fn))
    return LUB_ERROR;
  bool declared = false;
  int64_t ver = effective_version(app, version, &declared);
  ResEntry *e = res_table_get_or_create(&app->res, kbuf, RES_SHADER);
  if (!e)
    return lub_api_fail(app, "%s: key '%s' already used as different kind", fn,
                        kbuf);
  if (!declared && declare_conflicts(app, e, ver))
    return lub_api_fail(
        app, "%s: key '%s' declared twice in a frame with different versions",
        fn, kbuf);
  res_table_touch(e, app->resource_frame);
  declare_mark(app, e, ver);
  if (!declared && e->version == ver && e->u.sh.h != 0) {
    *out = e->handle;
    return LUB_OK;
  }
  // A failed version is not recompiled until it is fixed, and the old shader
  // stays in use.
  if (!declared && e->u.sh.failed && e->u.sh.failed_version == ver &&
      e->u.sh.h != 0) {
    *out = e->handle;
    return LUB_OK;
  }

  // Copy the source, which is borrowed only for the call, into a NUL-terminated
  // buffer.
  char *vs_s = NULL, *fs_s = NULL, *cs_s = NULL;
  bool compute = cs.ptr != NULL;
  if (compute) {
    cs_s = (char *)malloc((size_t)cs.len + 1);
    if (!cs_s)
      return lub_api_fail(app, "%s: out of memory", fn);
    memcpy(cs_s, cs.ptr, (size_t)cs.len);
    cs_s[cs.len] = '\0';
  } else {
    vs_s = (char *)malloc((size_t)vs.len + 1);
    fs_s = (char *)malloc((size_t)fs.len + 1);
    if (!vs_s || !fs_s) {
      free(vs_s);
      free(fs_s);
      return lub_api_fail(app, "%s: out of memory", fn);
    }
    memcpy(vs_s, vs.ptr, (size_t)vs.len);
    vs_s[vs.len] = '\0';
    memcpy(fs_s, fs.ptr, (size_t)fs.len);
    fs_s[fs.len] = '\0';
  }
  // Keep the vertex shader source for Gfx.Pick (moved to the entry once swapped
  // in)
  char *vs_keep = vs_s ? strdup(vs_s) : NULL;

  char err[1024];
  ShaderBlob vsb = {0}, fsb = {0}, csb = {0};
  ShaderReflection new_refl;
  bool ok = compute ? shader_compile_compute_for_backend(cs_s, &csb, &new_refl,
                                                         err, sizeof(err))
                    : shader_compile_for_backend(vs_s, fs_s, &vsb, &fsb,
                                                 &new_refl, err, sizeof(err));
  free(vs_s);
  free(fs_s);
  free(cs_s);
  if (!ok) {
    free(vs_keep);
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
    shader_blob_free(&csb);
    if (e->u.sh.h == 0)
      return lub_api_fail(app, "%s compile error: %s",
                          compute ? "compute shader" : "shader", err);
    SDL_Log("%s: recompile failed for key '%s': %s (keeping old)", fn, kbuf,
            err);
    e->u.sh.failed = true;
    e->u.sh.failed_version = ver;
    *out = e->handle;
    return LUB_OK;
  }
  ShaderDesc sd = {
      .vs_spirv = vsb.spirv,
      .vs_bytes = vsb.bytes,
      .fs_spirv = fsb.spirv,
      .fs_bytes = fsb.bytes,
      .cs_spirv = csb.spirv,
      .cs_bytes = csb.bytes,
      .refl = &new_refl,
  };
  BackendShader new_h = g_backend->make_shader(&sd);
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);
  shader_blob_free(&csb);
  if (!new_h) {
    free(vs_keep);
    if (e->u.sh.h == 0)
      return lub_api_fail(app, "%s: make_shader failed for key '%s'", fn, kbuf);
    SDL_Log("%s: make_shader failed for key '%s' (keeping old)", fn, kbuf);
    e->u.sh.failed = true;
    e->u.sh.failed_version = ver;
    *out = e->handle;
    return LUB_OK;
  }
  BackendShader old_h = e->u.sh.h;
  if (old_h) {
    pipeline_cache_invalidate_shader(&app->pip_cache, (uintptr_t)old_h);
    g_backend->destroy_shader(old_h);
  }
  if (e->u.sh.pick_h) {
    pipeline_cache_invalidate_shader(&app->pip_cache, e->u.sh.pick_h);
    g_backend->destroy_shader(e->u.sh.pick_h);
    e->u.sh.pick_h = 0;
  }
  free(e->u.sh.vs_src);
  e->u.sh.vs_src = vs_keep;
  e->u.sh.h = new_h;
  e->u.sh.refl = new_refl;
  e->u.sh.failed = false;
  e->version = ver;
  *out = e->handle;
  return LUB_OK;
}

LubStatus lub_gfx_use_shader(LubContext *ctx, LubStr key, LubStr vs, LubStr fs,
                             const int32_t *version, LubHandle *out) {
  LubStr none = {NULL, 0};
  if (lub_api_app(ctx)->digest.enabled) {
    digest_tag(lub_api_app(ctx), "use_shader");
    digest_str(lub_api_app(ctx), key);
    digest_i32(lub_api_app(ctx), version ? *version : 0);
  }
  return use_shader_impl(lub_api_app(ctx), "use_shader", key, vs, fs, none,
                         version, out);
}

LubStatus lub_gfx_use_shader_compute(LubContext *ctx, LubStr key, LubStr cs,
                                     const int32_t *version, LubHandle *out) {
  LubStr none = {NULL, 0};
  if (lub_api_app(ctx)->digest.enabled) {
    digest_tag(lub_api_app(ctx), "use_shader_compute");
    digest_str(lub_api_app(ctx), key);
    digest_i32(lub_api_app(ctx), version ? *version : 0);
  }
  if (!cs.ptr)
    return lub_api_fail(lub_api_app(ctx),
                        "use_shader_compute: source required");
  return use_shader_impl(lub_api_app(ctx), "use_shader_compute", key, none,
                         none, cs, version, out);
}

// ----------------------------------------------------------------- pass

static ResEntry *color_target_entry(App *app, LubHandle h, int i) {
  ResEntry *te = entry_from_handle(app, h, RES_TEXTURE, "begin_pass", "target");
  if (!te)
    return NULL;
  if (!te->u.tex.is_target) {
    lub_api_fail(app,
                 "begin_pass: target texture '%s' was not declared with "
                 "{target=true}",
                 te->key);
    return NULL;
  }
  if (is_depth_format(te->u.tex.fmt)) {
    lub_api_fail(app,
                 "begin_pass: targets[%d] must be a color texture; use "
                 "depth_target for depth textures",
                 i + 1);
    return NULL;
  }
  return te;
}

// Flattened form of a pass declaration.
// The combinations of target / targets / clear_color / clear_colors are
// absorbed by reinterpreting opts.
typedef struct PassDesc {
  int32_t n_targets;
  LubHandle targets[LUB_GFX_MAX_COLOR_TARGETS];
  float clear_color[LUB_GFX_MAX_COLOR_TARGETS][4];
  LubHandle depth_target;
  float clear_depth;
  int32_t load;
} PassDesc;

static LubStatus pass_desc_from_opts(App *app, const LubPassOpts *o,
                                     PassDesc *d) {
  memset(d, 0, sizeof(*d));
  d->clear_depth = 1.0f;
  if (o->targets) {
    if (o->target != 0)
      return lub_api_fail(app, "begin_pass: target and targets are exclusive");
    if (o->targets_count > LUB_GFX_MAX_COLOR_TARGETS)
      return lub_api_fail(app, "begin_pass: too many targets (%d > %d)",
                          o->targets_count, LUB_GFX_MAX_COLOR_TARGETS);
    d->n_targets = o->targets_count;
    for (int32_t i = 0; i < o->targets_count; ++i)
      d->targets[i] = o->targets[i];
  } else if (o->target != 0) {
    d->n_targets = 1;
    d->targets[0] = o->target;
  }
  d->depth_target = o->depth_target;
  if (o->has_clear_depth)
    d->clear_depth = o->clear_depth;
  if (o->has_load)
    d->load = o->load;
  // Default clear is opaque black
  for (int i = 0; i < LUB_GFX_MAX_COLOR_TARGETS; ++i) {
    d->clear_color[i][0] = 0;
    d->clear_color[i][1] = 0;
    d->clear_color[i][2] = 0;
    d->clear_color[i][3] = 1;
  }
  if (o->has_clear_color)
    for (int i = 0; i < LUB_GFX_MAX_COLOR_TARGETS; ++i)
      memcpy(d->clear_color[i], o->clear_color, sizeof(o->clear_color));
  if (o->clear_colors)
    for (int32_t i = 0;
         i < o->clear_colors_count && i < LUB_GFX_MAX_COLOR_TARGETS; ++i)
      memcpy(d->clear_color[i], o->clear_colors[i], sizeof(d->clear_color[i]));
  return LUB_OK;
}

LubStatus lub_gfx_begin_pass(LubContext *ctx, const LubPassOpts *opts) {
  App *app = lub_api_app(ctx);
  if (app->digest.enabled) {
    digest_tag(app, "begin_pass");
    digest_i32(app, opts ? opts->target : 0);
    digest_i32(app, opts ? opts->targets_count : 0);
    digest_i32(app, opts ? opts->depth_target : 0);
  }
  if (!require_backend(app, "begin_pass"))
    return LUB_ERROR;
  if (!opts)
    return lub_api_fail(app, "begin_pass: opts required");
  if (pass_state_in_pass(&app->pass))
    return lub_api_fail(app, "begin_pass: already inside a pass");
  PassDesc desc;
  if (pass_desc_from_opts(app, opts, &desc) != LUB_OK)
    return LUB_ERROR;
  pick_begin_pass(app, -2);
  const PassDesc *d = &desc;
  SglLoadAction load = SGL_LOAD_CLEAR;
  if (d->load != 0) {
    if (d->load != SGL_LOAD_CLEAR && d->load != SGL_LOAD_LOAD)
      return lub_api_fail(app, "begin_pass: load must be CLEAR or LOAD");
    load = (SglLoadAction)d->load;
  }
  float clear_depth = d->clear_depth;

  uintptr_t depth_image = 0;
  SglPixelFormat depth_fmt = SGL_PF_DEPTH24_STENCIL8;
  int depth_w = 0, depth_h = 0;
  const char *depth_key = NULL;
  if (d->depth_target != 0) {
    ResEntry *de = entry_from_handle(app, d->depth_target, RES_TEXTURE,
                                     "begin_pass", "depth_target");
    if (!de)
      return LUB_ERROR;
    if (!de->u.tex.is_target || !is_depth_format(de->u.tex.fmt))
      return lub_api_fail(app,
                          "begin_pass: depth_target '%s' must be a depth "
                          "texture declared with {target=true}",
                          de->key);
    depth_image = de->u.tex.h;
    depth_fmt = de->u.tex.fmt;
    depth_key = de->key;
    depth_w = de->u.tex.w;
    depth_h = de->u.tex.h_;
  }

  if (d->n_targets < 0 || d->n_targets > SGL_MAX_COLOR_TARGETS)
    return lub_api_fail(app, "begin_pass: too many targets (%d > %d)",
                        d->n_targets, SGL_MAX_COLOR_TARGETS);

  // swapchain pass (main_tex, or one XR eye)
  int xr_eye = d->n_targets == 1 ? lub_gfx_xr_eye_of(d->targets[0]) : -1;
  if (d->n_targets == 1 && (d->targets[0] == LUB_GFX_MAIN_TEX || xr_eye >= 0)) {
    const char *what = xr_eye >= 0 ? "an XR eye target" : "main_tex";
    // An opened app also draws to the XR eyes the same way as an app that draws
    // to the window (the pass below)
    if (app->opened_by && xr_eye < 0) {
      // The main of an opened app is a pass to the target and depth passed by
      // App.Step
      if (depth_image)
        return lub_api_fail(app, "begin_pass: an opened app draws to main_tex "
                                 "with the default depth buffer");
      if (!app->main_color)
        return lub_api_fail(app, "begin_pass: main_tex of an opened app is "
                                 "only available inside OnFrame");
      uintptr_t color[1] = {app->main_color};
      SglPixelFormat fmt[1] = {app->main_fmt};
      pick_begin_pass(app, -1);
      pass_state_label(&app->pass, "main");
      pass_state_begin_ex(&app->pass, 1, color, fmt, app->main_w, app->main_h,
                          (const float (*)[4])d->clear_color, app->main_depth,
                          SGL_PF_DEPTH24_STENCIL8, 1.0f, load);
      return LUB_OK;
    }
    if (depth_image)
      return lub_api_fail(app,
                          "begin_pass: %s uses the default depth buffer; "
                          "depth_target is only for offscreen passes",
                          what);
    if (xr_eye >= 0 && app->xr_given) {
      // Eyes provided by the opener: a pass to that render target and depth.
      // If it is the same render target as main, Gfx.Pick treats it as the main
      // pass
      if (app->xr_color[xr_eye] == app->main_color)
        pick_begin_pass(app, -1);
      pass_state_label(&app->pass, xr_eye == 0 ? "xr0" : "xr1");
      pass_state_begin_ex(&app->pass, 1, &app->xr_color[xr_eye],
                          &app->xr_fmt[xr_eye], app->xr_w[xr_eye],
                          app->xr_h[xr_eye], (const float (*)[4])d->clear_color,
                          app->xr_depth[xr_eye], SGL_PF_DEPTH24_STENCIL8, 1.0f,
                          load);
      return LUB_OK;
    }
    bool xr_active = lub_xr_active(ctx);
    if (xr_eye >= 0 && !xr_active)
      return lub_api_fail(app, "begin_pass: XR eye target is unavailable; "
                               "XR is not active");
    if (xr_eye < 0 && xr_active)
      return lub_api_fail(app, "begin_pass: main_tex is unavailable while XR "
                               "is active; draw into Xr.View().Target");
    const float *c = d->clear_color[0];
    pick_begin_pass(app, xr_eye >= 0 ? xr_eye : -1);
    pass_state_label(&app->pass,
                     xr_eye < 0 ? "main" : (xr_eye == 0 ? "xr0" : "xr1"));
    pass_state_begin(&app->pass, 0, SGL_PF_RGBA8, 0, 0, c[0], c[1], c[2], c[3],
                     load, xr_eye);
    return LUB_OK;
  }

  if (d->n_targets == 0 && !depth_image)
    return lub_api_fail(app, "begin_pass: target must be main_tex, an XR eye "
                             "target, a color TextureRef, or omitted for a "
                             "depth-only pass");

  uintptr_t targets[SGL_MAX_COLOR_TARGETS] = {0};
  SglPixelFormat fmts[SGL_MAX_COLOR_TARGETS] = {0};
  float clears[SGL_MAX_COLOR_TARGETS][4];
  int tw = depth_w, th = depth_h;
  const char *label = depth_key;
  for (int i = 0; i < d->n_targets; ++i) {
    if (d->targets[i] == LUB_GFX_MAIN_TEX ||
        lub_gfx_xr_eye_of(d->targets[i]) >= 0)
      return lub_api_fail(app, "begin_pass: main_tex and XR eye targets cannot "
                               "be combined with other targets");
    ResEntry *te = color_target_entry(app, d->targets[i], i);
    if (!te)
      return LUB_ERROR;
    if (i == 0) {
      tw = te->u.tex.w;
      th = te->u.tex.h_;
    } else if (te->u.tex.w != tw || te->u.tex.h_ != th) {
      return lub_api_fail(app,
                          "begin_pass: targets must share the same size (got "
                          "%dx%d at [%d], expected %dx%d)",
                          te->u.tex.w, te->u.tex.h_, i + 1, tw, th);
    }
    targets[i] = te->u.tex.h;
    fmts[i] = te->u.tex.fmt;
    if (i == 0)
      label = te->key;
    memcpy(clears[i], d->clear_color[i], sizeof(clears[i]));
  }
  if (d->n_targets > 0 && depth_image && (depth_w != tw || depth_h != th))
    return lub_api_fail(
        app,
        "begin_pass: depth_target size %dx%d must match color targets %dx%d",
        depth_w, depth_h, tw, th);
  if (d->n_targets == 0) {
    clears[0][0] = 0;
    clears[0][1] = 0;
    clears[0][2] = 0;
    clears[0][3] = 1;
  }
  pass_state_label(&app->pass, label);
  pass_state_begin_ex(&app->pass, d->n_targets, targets, fmts, tw, th,
                      (const float (*)[4])clears, depth_image, depth_fmt,
                      clear_depth, load);
  return LUB_OK;
}

LubStatus lub_gfx_end_pass(LubContext *ctx) {
  if (lub_api_app(ctx)->digest.enabled)
    digest_tag(lub_api_app(ctx), "end_pass");
  App *app = lub_api_app(ctx);
  if (!pass_state_in_pass(&app->pass))
    return lub_api_fail(app, "end_pass: no pass is active");
  pass_state_end(&app->pass);
  return LUB_OK;
}

// ----------------------------------------------------------------- draw

enum { UB_MAX_FLOATS = 512 };

// Split bindings by kind (the handle kind is determined from the resource
// table).
typedef struct BoundBuffer {
  BackendBuffer buf;
  size_t offset, bytes;
  SglBufferType type;
  bool frame_range;
} BoundBuffer;

typedef struct Bindings {
  const LubBinding *buffers[16];
  BoundBuffer bound_buffers[16];
  int32_t n_buffers;
  const LubBinding *textures[16];
  ResEntry *texture_entries[16];
  int32_t n_textures;
  const LubBinding *uniforms[64];
  int32_t n_uniforms;
} Bindings;

static LubStatus split_bindings(App *app, const char *fn,
                                const LubBinding *bindings, int32_t n,
                                Bindings *out) {
  out->n_buffers = out->n_textures = out->n_uniforms = 0;
  for (int32_t i = 0; i < n; ++i) {
    const LubBinding *b = &bindings[i];
    if (b->handle == 0) {
      if (out->n_uniforms >= 64)
        return lub_api_fail(app, "%s: too many uniforms (max 64)", fn);
      out->uniforms[out->n_uniforms++] = b;
      continue;
    }
    if (is_frame_range_handle(b->handle)) {
      const FrameRangeEntry *fr = frame_range_entry(app, b->handle);
      if (!fr)
        return lub_api_fail(app,
                            "%s: binding '%.*s' is a frame_buffer range of an "
                            "earlier frame; call frame_buffer again",
                            fn, b->name.len, b->name.ptr ? b->name.ptr : "");
      if (out->n_buffers >= 16)
        return lub_api_fail(app, "%s: too many buffers (max 16)", fn);
      out->bound_buffers[out->n_buffers] = (BoundBuffer){
          fr->range.buf, fr->range.offset, fr->range.bytes, fr->type, true};
      out->buffers[out->n_buffers++] = b;
      continue;
    }
    ResEntry *e = res_table_get_by_handle(&app->res, b->handle);
    if (!e) {
      char what[128], msg[512];
      SDL_snprintf(what, sizeof(what), "binding '%.*s'", (int)b->name.len,
                   b->name.ptr ? b->name.ptr : "");
      format_stale_handle(app, msg, sizeof(msg), fn, what, b->handle);
      return lub_api_fail(app, "%s", msg);
    }
    if (e->kind == RES_BUFFER) {
      if (out->n_buffers >= 16)
        return lub_api_fail(app, "%s: too many buffers (max 16)", fn);
      out->bound_buffers[out->n_buffers] = (BoundBuffer){
          e->u.buf.h, 0, e->u.buf.size_bytes, e->u.buf.type, false};
      out->buffers[out->n_buffers++] = b;
    } else if (e->kind == RES_TEXTURE) {
      if (out->n_textures >= 16)
        return lub_api_fail(app, "%s: too many textures (max 16)", fn);
      out->texture_entries[out->n_textures] = e;
      out->textures[out->n_textures++] = b;
    } else {
      return lub_api_fail(app, "%s: binding '%.*s' must be a buffer or texture",
                          fn, b->name.len, b->name.ptr ? b->name.ptr : "");
    }
  }
  return LUB_OK;
}

// Fill the reflected uniform block from the list of named values.
// check_uniforms has already validated the mapping of fields to values, so only
// the padding between fields stays 0. Only the size passed to the backend is
// zero-filled, and the caller has checked that size is at most UB_MAX_FLOATS.
static void pack_uniform_block(const ShaderUniformBlock *ub,
                               const LubBinding *const *uniforms, int32_t n,
                               float *dst, int size) {
  memset(dst, 0, (size_t)size * sizeof(float));
  for (int m = 0; m < ub->member_count; ++m) {
    const ShaderUniformMember *mem = &ub->members[m];
    for (int32_t i = 0; i < n; ++i) {
      if (!lub_str_eq(uniforms[i]->name, mem->name))
        continue;
      int copy = uniforms[i]->count < mem->comp_count ? uniforms[i]->count
                                                      : mem->comp_count;
      if (mem->offset_floats + copy > UB_MAX_FLOATS)
        copy = UB_MAX_FLOATS - mem->offset_floats;
      for (int j = 0; j < copy; ++j)
        dst[mem->offset_floats + j] = uniforms[i]->values[j];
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
        found = lub_str_eq(bs->uniforms[u]->name, mem->name);
      if (!found)
        name_list_add(&missing, "'%s'", mem->name);
    }
  }
  for (int32_t u = 0; u < bs->n_uniforms; ++u) {
    const LubBinding *b = bs->uniforms[u];
    const ShaderUniformMember *mem =
        refl_uniform_field(refl, graphics, b->name);
    if (!mem)
      name_list_add(&unknown, "'%.*s'", (int)b->name.len,
                    b->name.ptr ? b->name.ptr : "");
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

// frame_buffer ranges share one buffer, so they cannot be bound for writing.
// A D3D12 view can only address positions in element units, so the size must be
// a multiple of the element size (fail the same way on every backend).
static LubStatus check_frame_range(App *app, const char *fn,
                                   const ShaderReflection *refl,
                                   const LubBinding *b, const BoundBuffer *bb) {
  for (int i = 0; i < refl->storage_buf_count; ++i) {
    const ShaderStorageBuf *sb = &refl->storage_bufs[i];
    if (!lub_str_eq(b->name, sb->name))
      continue;
    if (!sb->readonly)
      return lub_api_fail(
          app,
          "%s: '%s' is written by the shader; a frame_buffer range is "
          "read-only",
          fn, sb->name);
    if (sb->elem_stride > 0 && bb->bytes % (size_t)sb->elem_stride != 0)
      return lub_api_fail(app,
                          "%s: frame_buffer range for '%s' is %d bytes, not a "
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
    h ^= (uint64_t)(uint32_t)bindings[i].handle;
    h *= 1099511628211ULL;
    h ^= (uint64_t)(uint32_t)bindings[i].count;
    h *= 1099511628211ULL;
    acc += h;
  }
  digest_i32(app, (int32_t)(acc & 0xffffffffu));
  digest_i32(app, (int32_t)(acc >> 32));
}

// Validate the stub's Blend and convert it to SglBlend.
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
static void digest_blend(App *app, const LubDrawOpts *d) {
  bool has = d && d->has_blend;
  digest_i32(app, has);
  if (!has)
    return;
  const LubBlend *b = &d->blend;
  digest_i32(app, b->src);
  digest_i32(app, b->dst);
  digest_i32(app, b->op);
  digest_i32(app, b->src_alpha);
  digest_i32(app, b->dst_alpha);
  digest_i32(app, b->op_alpha);
}

LubStatus lub_gfx_draw_items(LubContext *ctx, int32_t count,
                             const LubBinding *bindings, int32_t bindings_count,
                             const LubDrawOpts *d, int32_t instances) {
  App *app = lub_api_app(ctx);
  if (app->digest.enabled) {
    digest_tag(app, "draw");
    digest_i32(app, count);
    digest_i32(app, d ? d->shader : 0);
    digest_blend(app, d);
    digest_bindings(app, bindings, bindings_count);
  }
  if (!require_backend(app, "draw"))
    return LUB_ERROR;
  if (!d)
    return lub_api_fail(app, "draw: opts required");
  if (!pass_state_in_pass(&app->pass))
    return lub_api_fail(app, "draw: must be called inside begin_pass/end_pass");
  ResEntry *sh =
      entry_from_handle(app, d->shader, RES_SHADER, "draw", "shader");
  if (!sh)
    return LUB_ERROR;
  if (sh->u.sh.refl.is_compute)
    return lub_api_fail(app, "draw: shader '%s' is a compute shader", sh->key);
  Bindings bs;
  if (split_bindings(app, "draw", bindings, bindings_count, &bs) != LUB_OK)
    return LUB_ERROR;
  if (check_uniforms(app, "draw", sh, &bs, true) != LUB_OK)
    return LUB_ERROR;
  // For 0 or less, validation and digest run as usual and only the backend draw
  // is skipped (as the stub describes).
  bool skip_draw = instances <= 0;
  SglBlend blend = {0};
  if (d->has_blend && to_blend(app, &d->blend, &blend) != LUB_OK)
    return LUB_ERROR;
  int cull = d->has_cull ? d->cull : SGL_CULL_BACK;
  int prim = d->has_primitive ? d->primitive : SGL_PRIM_TRIANGLES;
  bool depth_test = d->has_depth ? d->depth : true;
  bool depth_write = d->has_depth_write ? d->depth_write : depth_test;
  if (cull < SGL_CULL_NONE || cull > SGL_CULL_FRONT)
    return lub_api_fail(app, "draw: invalid cull %d", cull);
  if (prim < SGL_PRIM_TRIANGLES || prim > SGL_PRIM_POINTS)
    return lub_api_fail(app, "draw: invalid primitive %d", prim);

  BindingsDesc bind = {0};
  bind.refl = &sh->u.sh.refl;
  uint8_t depth_tex_mask = 0;
  // buffers: "indices" is the index buffer, and the others are bound to the
  // StructuredBuffer the shader declares with the same name (vertex pulling).
  // Names with no declaration are ignored.
  int sbi = 0;
  for (int32_t i = 0; i < bs.n_buffers; ++i) {
    const LubBinding *b = bs.buffers[i];
    const BoundBuffer *bb = &bs.bound_buffers[i];
    if (lub_str_eq(b->name, "indices")) {
      if (bb->type != SGL_BUFFER_INDEX)
        return lub_api_fail(
            app, "draw: 'indices' must be an INDEX buffer (got type %d)",
            (int)bb->type);
      bind.ibuf = bb->buf;
      bind.ibuf_offset = bb->offset;
      bind.ibuf_bytes = bb->bytes;
    } else if (bb->type == SGL_BUFFER_STORAGE &&
               refl_storage_buf_index(&sh->u.sh.refl, b->name, &sbi)) {
      if (bb->frame_range &&
          check_frame_range(app, "draw", &sh->u.sh.refl, b, bb) != LUB_OK)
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
    const LubBinding *t = bs.textures[i];
    ResEntry *te = bs.texture_entries[i];
    if (bind.texture_count >= max_tex)
      return lub_api_fail(app, "draw: too many textures (max %d)", max_tex);
    // name is the shader's reflection name (must be guaranteed NUL-terminated)
    int ti = 0;
    if (!refl_texture_index(&sh->u.sh.refl, t->name, &ti))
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

  if (bs.n_uniforms > 0 && sh->u.sh.refl.ub_count > 0) {
    float buf[UB_MAX_FLOATS];
    for (int i = 0; i < sh->u.sh.refl.ub_count; ++i) {
      const ShaderUniformBlock *ub = &sh->u.sh.refl.ubs[i];
      if (ub->stage == SGL_STAGE_COMPUTE)
        continue;
      int size = ub->size_floats < 0 ? 0 : ub->size_floats;
      if (size > UB_MAX_FLOATS)
        return lub_api_fail(app,
                            "draw: uniform block too large (%d floats > %d)",
                            size, UB_MAX_FLOATS);
      if (skip_draw)
        continue;
      pack_uniform_block(ub, bs.uniforms, bs.n_uniforms, buf, size);
      g_backend->apply_uniforms(ub->stage, ub->slot, buf,
                                (size_t)size * sizeof(float));
      pick_record_uniform(app, ub->stage, ub->slot, buf,
                          (size_t)size * sizeof(float));
    }
  }
  if (!skip_draw) {
    g_backend->draw(0, count, instances);
    gpu_time_draw(app);
  }
  return LUB_OK;
}

void lub_gfx_pick(LubContext *ctx, LubHandle target, int32_t x, int32_t y,
                  LubHandle of) {
  App *app = api_app_observed(lub_api_app(ctx), of);
  if (!app)
    return;
  int eye = of ? -1 : lub_gfx_xr_eye_of(target);
  if (target != LUB_GFX_MAIN_TEX && eye < 0) {
    SDL_Log("gfx.pick: target must be main_tex or an XR eye target");
    return;
  }
  pick_request(app, eye >= 0 ? eye : -1, x, y);
}

LubStatus lub_gfx_pick_result(LubContext *ctx, LubHandle of, LubPickHit *out) {
  int draw = -1;
  const char *site = NULL, *self = NULL;
  App *app = api_app_observed(lub_api_app(ctx), of);
  if (!app || !pick_result(app, &draw, &site, &self))
    return LUB_NOT_FOUND;
  out->draw = draw;
  out->site.ptr = site;
  out->site.len = (int32_t)strlen(site);
  out->self.ptr = self;
  out->self.len = (int32_t)strlen(self);
  return LUB_OK;
}

LubStatus lub_gfx_dispatch_items(LubContext *ctx, int32_t x, int32_t y,
                                 int32_t z, const LubBinding *bindings,
                                 int32_t bindings_count,
                                 const LubDispatchOpts *d) {
  App *app = lub_api_app(ctx);
  if (app->digest.enabled) {
    digest_tag(app, "dispatch");
    digest_i32(app, x);
    digest_i32(app, y);
    digest_i32(app, z);
    digest_i32(app, d ? d->shader : 0);
    digest_bindings(app, bindings, bindings_count);
  }
  if (!require_backend(app, "dispatch"))
    return LUB_ERROR;
  if (!d)
    return lub_api_fail(app, "dispatch: opts required");
  if (pass_state_in_pass(&app->pass))
    return lub_api_fail(app,
                        "dispatch: must be called outside begin_pass/end_pass");
  ResEntry *sh =
      entry_from_handle(app, d->shader, RES_SHADER, "dispatch", "shader");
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
    const LubBinding *b = bs.buffers[i];
    const BoundBuffer *bb = &bs.bound_buffers[i];
    if (bb->type != SGL_BUFFER_STORAGE)
      continue;
    if (bb->frame_range &&
        check_frame_range(app, "dispatch", refl, b, bb) != LUB_OK)
      return LUB_ERROR;
    for (int k = 0; k < refl->storage_buf_count; ++k) {
      if (!lub_str_eq(b->name, refl->storage_bufs[k].name))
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
    const LubBinding *t = bs.textures[i];
    ResEntry *te = bs.texture_entries[i];
    if (refl_has_storage_texture(refl, t->name)) {
      if (!te->u.tex.storage)
        return lub_api_fail(
            app, "dispatch: texture '%s' must be created with storage=true",
            te->key);
      for (int k = 0; k < refl->storage_tex_count; ++k) {
        if (!lub_str_eq(t->name, refl->storage_texs[k].name))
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
      if (refl_texture_index(refl, t->name, &ti) &&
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

  float ubufs[SGL_MAX_UNIFORM_BLOCKS][UB_MAX_FLOATS];
  if (bs.n_uniforms > 0 && refl->ub_count > 0) {
    for (int i = 0;
         i < refl->ub_count && dd.uniform_count < SGL_MAX_UNIFORM_BLOCKS; ++i) {
      const ShaderUniformBlock *ub = &refl->ubs[i];
      int size = ub->size_floats < 0 ? 0 : ub->size_floats;
      if (size > UB_MAX_FLOATS)
        return lub_api_fail(
            app, "dispatch: uniform block too large (%d floats > %d)", size,
            UB_MAX_FLOATS);
      pack_uniform_block(ub, bs.uniforms, bs.n_uniforms,
                         ubufs[dd.uniform_count], size);
      dd.uniforms[dd.uniform_count].stage = ub->stage;
      dd.uniforms[dd.uniform_count].slot = ub->slot;
      dd.uniforms[dd.uniform_count].data = ubufs[dd.uniform_count];
      dd.uniforms[dd.uniform_count].bytes = (size_t)size * sizeof(float);
      dd.uniform_count++;
    }
  }
  g_backend->dispatch(app->proc, &dd);
  return LUB_OK;
}

// ------------------------------------------------------------- readback

#define RB_MAX_DEPTH 32
#define RB_MAX_QUEUES 16

typedef struct RbItem {
  BackendReadback req;
  ReadbackResult rb;
  char *error;
  int32_t token;
  // In the guaranteed mode, the first frame at which it can be delivered (the
  // requested frame + 2). 0 for requests made outside a frame.
  int64_t due_frame;
  enum { RB_EMPTY = 0, RB_PENDING, RB_READY, RB_ERROR } state;
} RbItem;

typedef struct RbQueue {
  char key[64];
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
  free(it->error);
  it->error = NULL;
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

static RbQueue *rb_queue_get(App *app, LubStr key) {
  if (!app->readbacks) {
    app->readbacks =
        (struct GfxReadbackQueues *)calloc(1, sizeof(*app->readbacks));
    if (!app->readbacks) {
      lub_api_fail(app, "readback: out of memory");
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
    lub_api_fail(app, "readback: too many readback queues (max %d)",
                 RB_MAX_QUEUES);
    return NULL;
  }
  RbQueue *q = &qs->q[qs->n];
  if (!lub_str_copy(key, q->key, sizeof(q->key))) {
    lub_api_fail(app, "readback: key too long");
    return NULL;
  }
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
// true if complete (READY / ERROR).
static bool rb_poll_item(RbItem *it, bool wait) {
  if (it->state == RB_READY || it->state == RB_ERROR)
    return true;
  if (it->state != RB_PENDING || !it->req) {
    it->error = SDL_strdup("read_texture: invalid readback request");
    it->state = RB_ERROR;
    return true;
  }
  if (!g_backend || !g_backend->poll_readback || !g_backend->destroy_readback) {
    it->error = SDL_strdup("read_texture: backend does not support readback");
    it->state = RB_ERROR;
    return true;
  }
  ReadbackResult out = {0};
  ReadbackPollStatus st = g_backend->poll_readback(it->req, wait, &out);
  if (st == READBACK_POLL_PENDING)
    return false;
  g_backend->destroy_readback(it->req);
  it->req = 0;
  if (st == READBACK_POLL_READY) {
    it->rb = out;
    it->state = RB_READY;
  } else {
    it->error = SDL_strdup("read_texture: backend readback failed");
    it->state = RB_ERROR;
  }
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

static void rb_enqueue(App *app, RbQueue *q, LubHandle tex, int32_t token) {
  int tail = (q->head + q->count) % RB_MAX_DEPTH;
  RbItem *it = &q->items[tail];
  rb_item_clear(it);
  it->token = token;
  it->due_frame = app->proc->in_frame ? (int64_t)app->frame_index + 2 : 0;
  q->count++;
  ResEntry *e = res_table_get_by_handle(&app->res, tex);
  if (!e || e->kind != RES_TEXTURE || e->u.tex.h == 0) {
    char msg[512];
    format_stale_handle(app, msg, sizeof(msg), "read_texture", "source", tex);
    it->error = SDL_strdup(msg);
    it->state = RB_ERROR;
    return;
  }
  if (is_depth_format(e->u.tex.fmt)) {
    it->error = SDL_strdup("read_texture: depth textures are not supported");
    it->state = RB_ERROR;
    return;
  }
  if (!g_backend || !g_backend->request_readback_image) {
    it->error = SDL_strdup("read_texture: backend does not support readback");
    it->state = RB_ERROR;
    return;
  }
  BackendReadback req = 0;
  if (!g_backend->request_readback_image(app->proc, e->u.tex.h, e->u.tex.w,
                                         e->u.tex.h_, e->u.tex.fmt, &req) ||
      !req) {
    it->error = SDL_strdup("read_texture: backend readback request failed");
    it->state = RB_ERROR;
    return;
  }
  it->req = req;
  it->state = RB_PENDING;
}

// Copy a completed item to out, hand the view's backing data over until the end
// of the frame, and empty the item.
typedef struct ReadbackTaken {
  int32_t status;
  LubView pixels;
  int32_t w, h, format, stride;
  int32_t token;
  LubStr error;
} ReadbackTaken;

static void rb_take(App *app, RbItem *it, ReadbackTaken *out) {
  memset(out, 0, sizeof(*out));
  out->token = it->token;
  if (it->state == RB_ERROR || it->error) {
    out->status = LUB_GFX_READBACK_STATUS_ERROR;
    char *err = it->error ? it->error : SDL_strdup("read_texture: error");
    it->error = NULL;
    app_frame_garbage_push(app, err);
    out->error = lub_str_c(err);
  } else {
    out->status = LUB_GFX_READBACK_STATUS_READY;
    uint8_t *data = it->rb.data;
    it->rb.data = NULL;
    app_frame_garbage_push(app, data);
    out->pixels.ptr = data;
    out->pixels.len = (int32_t)it->rb.data_bytes;
    out->pixels.frame = (int32_t)app->frame_index;
    out->w = it->rb.w;
    out->h = it->rb.h;
    out->format = (int32_t)it->rb.fmt;
    out->stride = it->rb.stride;
  }
  rb_item_clear(it);
}

LubStatus lub_gfx_read_texture(LubContext *ctx, LubStr rb, LubHandle tex,
                               const int32_t *id, int32_t *status,
                               LubView *bytes, int32_t *width, int32_t *height,
                               int32_t *format, int32_t *stride,
                               int32_t *result_id, int32_t *dropped,
                               LubStr *error) {
  App *app = lub_api_app(ctx);
  if (pass_state_in_pass(&app->pass))
    return lub_api_fail(app,
                        "read_texture: cannot read while a pass is active");
  RbQueue *q = rb_queue_get(app, rb);
  if (!q)
    return LUB_ERROR;
  bool has_request = id != NULL;
  int32_t token = id ? *id : 0;
  *status = LUB_GFX_READBACK_STATUS_PROCESSING;
  memset(bytes, 0, sizeof(*bytes));
  *width = *height = *format = *stride = 0;
  *result_id = *dropped = 0;
  error->ptr = NULL;
  error->len = 0;
  if (q->count > 0 && rb_poll_head(app, &q->items[q->head])) {
    int idx = q->head;
    q->head = (q->head + 1) % RB_MAX_DEPTH;
    q->count--;
    if (has_request && q->count < q->depth)
      rb_enqueue(app, q, tex, token);
    ReadbackTaken r;
    rb_take(app, &q->items[idx], &r);
    *status = r.status;
    *result_id = r.token;
    if (r.status == LUB_GFX_READBACK_STATUS_READY) {
      *bytes = r.pixels;
      *width = r.w;
      *height = r.h;
      *format = r.format;
      *stride = r.stride;
    } else {
      *error = r.error;
    }
    return LUB_OK;
  }
  if (has_request) {
    if (q->count >= q->depth) {
      *status = LUB_GFX_READBACK_STATUS_DROPPED;
      *dropped = token;
      return LUB_OK;
    }
    rb_enqueue(app, q, tex, token);
  }
  return LUB_OK;
}
