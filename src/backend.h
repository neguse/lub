#pragma once
#include "enums.h"
#include "shader.h"
#include "watchdog.h"
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

struct Process;

// Opaque handles. Each backend casts integer IDs or pointers into uintptr_t.
typedef uintptr_t BackendBuffer;
typedef uintptr_t BackendImage;
typedef uintptr_t BackendShader;
typedef uintptr_t BackendPipeline;
typedef uintptr_t BackendReadback;

// Max color attachments for MRT (G-buffer style). SDL_GPU supports up to 4
// on every platform. lub exposes 4 until a real use case needs more.
#define SGL_MAX_COLOR_TARGETS 4

typedef struct ImageDesc {
  SglPixelFormat fmt;
  int w, h;
  const uint8_t *data; // NULL = the image holds 0, in every format
  size_t data_bytes;
  SglFilter filter;   // 0 = default (LINEAR)
  SglWrap wrap;       // 0 = default (REPEAT)
  bool render_target; // true = usable as color attachment (no initial data)
  bool storage;       // true = usable as compute storage texture output
} ImageDesc;

typedef struct ShaderDesc {
  const uint32_t *vs_spirv;
  size_t vs_bytes;
  const uint32_t *fs_spirv;
  size_t fs_bytes;
  // Compute shader. Either (vs_spirv & fs_spirv) or cs_spirv is non-NULL,
  // never both; the backend branches on cs_spirv != NULL.
  const uint32_t *cs_spirv;
  size_t cs_bytes;
  const ShaderReflection *refl;
  // The text of the shader may be edited while the game runs, so what matters
  // is how soon an edit is on the screen, also with many pipelines of the
  // shader. false: only how fast it draws matters.
  bool is_live;
} ShaderDesc;

typedef struct PipelineDesc {
  BackendShader shader;
  const ShaderReflection *refl;
  SglBlend blend;
  bool depth_test;
  bool depth_write;
  SglCull cull;
  SglPrimitive primitive;
  int n_color_targets; // 1..SGL_MAX_COLOR_TARGETS
  SglPixelFormat color_fmts[SGL_MAX_COLOR_TARGETS];
  bool has_depth;           // false = offscreen color-only pass
  SglPixelFormat depth_fmt; // valid when has_depth
  bool is_compute; // true: make_pipeline ignores graphics state and builds a
                   // compute pipeline
  // Bit i = reflection texture i is bound to a depth-format texture. Only
  // the webgpu backend consumes this (bind group layout sample type).
  uint8_t depth_tex_mask;
} PipelineDesc;

typedef struct PassBeginDesc {
  int n_color_targets; // 0..SGL_MAX_COLOR_TARGETS; 0 = depth-only
  // targets[0] == 0 (with n_color_targets == 1) => the XR eye xr_eye, whose
  // image and depth belong to the XR runtime.
  BackendImage targets[SGL_MAX_COLOR_TARGETS];
  SglPixelFormat color_fmts[SGL_MAX_COLOR_TARGETS]; // per-target color format
  int target_w, target_h; // target size (ignored for an XR eye)
  float clear[SGL_MAX_COLOR_TARGETS][4];
  BackendImage depth_target; // 0 = an XR eye's depth or no depth
  SglPixelFormat depth_fmt;
  float clear_depth;
  bool has_depth;
  // Applies to all attachments (color + depth). 0 (unset) behaves as
  // SGL_LOAD_CLEAR; SGL_LOAD_LOAD preserves the previous contents.
  SglLoadAction load;
  // 0 / 1 = that XR eye's image (targets[0] == 0), -1 otherwise.
  int xr_eye;
  // Write GPU timestamps around this pass (gpu_time_wants_pass, gpu_time.h).
  bool timed;
} PassBeginDesc;

typedef struct BindingsDesc {
  const ShaderReflection
      *refl; // for resolving texture name -> slot. NULL = skip texture binding.
  BackendBuffer ibuf; // 0 = none (non-indexed); non-0 = u32 index buffer
  size_t ibuf_offset;
  size_t ibuf_bytes; // 0 = up to the end of the buffer
  int texture_count;
  struct {
    const char *name; // matches reflection name
    BackendImage image;
  } textures[8];
  // Graphics-stage read-only storage buffers (StructuredBuffer<T> in a
  // vertex or fragment shader), resolved by reflection name like textures.
  int storage_buf_count;
  struct {
    const char *name; // matches ShaderStorageBuf.name
    BackendBuffer buf;
    size_t offset;
    size_t bytes; // 0 = up to the end of the buffer
  } storage_bufs[SGL_MAX_STORAGE_BUFS];
} BindingsDesc;

typedef struct ReadbackResult {
  int w, h;
  int stride;
  SglPixelFormat fmt; // result format, currently RGBA8
  uint8_t *data;      // malloc'd; caller takes ownership
  size_t data_bytes;
} ReadbackResult;

typedef enum XrCapture {
  XR_CAPTURE_NONE = 0,
  XR_CAPTURE_STARTED = 1,
  XR_CAPTURE_LATER = 2,
} XrCapture;

typedef enum ReadbackPollStatus {
  READBACK_POLL_PENDING = 0,
  READBACK_POLL_READY = 1,
  READBACK_POLL_ERROR = 2,
} ReadbackPollStatus;

// Compute dispatch: bundles pipeline + storage-buffer bindings + uniform data
// into a single backend call. The backend wraps everything in its own
// compute pass (begin/dispatch/end). Issued outside begin_pass/end_pass.
typedef struct ComputeDispatchDesc {
  BackendPipeline pipeline;
  const ShaderReflection *refl;
  int groups_x, groups_y, groups_z;
  int n_storage_bufs;
  struct {
    const char *name; // matches ShaderStorageBuf.name
    BackendBuffer buf;
    size_t offset;
    size_t bytes; // 0 = up to the end of the buffer
  } storage_bufs[SGL_MAX_STORAGE_BUFS];
  int texture_count;
  struct {
    const char *name; // matches ShaderTexture.name
    BackendImage image;
  } textures[SGL_MAX_TEXTURES];
  int n_storage_textures;
  struct {
    const char *name; // matches ShaderStorageTexture.name
    BackendImage image;
  } storage_textures[SGL_MAX_STORAGE_TEXTURES];
  int uniform_count;
  struct {
    SglShaderStage stage;
    int slot;
    const void *data;
    size_t bytes;
  } uniforms[SGL_MAX_UNIFORM_BLOCKS];
} ComputeDispatchDesc;

// A range of a buffer that stays valid until the frame ends.
typedef struct BackendFrameRange {
  BackendBuffer buf;
  size_t offset;
  size_t bytes;
} BackendFrameRange;

typedef struct RenderBackend {
  const char *name;

  bool (*init)(struct Process *proc);
  void (*shutdown)(struct Process *proc);

  // Every frame draws its main pass into the process's main image
  // (Process.main_color), never into the window. begin_frame returns the size
  // for it: that of the window's drawable, or of the safe area in it
  // (process_main_rect). It leaves *out_w / *out_h untouched without a window
  // (--headless), and a fixed size (Process.fixed_w) replaces what it returns.
  // end_frame submits the frame and, with a window, copies the main image to
  // the drawable and presents it. When the window has no image to give (none
  // returned in time, window hidden), only the present is skipped.
  void (*begin_frame)(struct Process *proc, int *out_w, int *out_h);
  void (*end_frame)(struct Process *proc);

  // data NULL = the buffer holds 0.
  BackendBuffer (*make_buffer)(SglBufferType type, const void *data,
                               size_t bytes);
  BackendImage (*make_image)(const ImageDesc *desc);
  BackendShader (*make_shader)(const ShaderDesc *desc);
  BackendPipeline (*make_pipeline)(const PipelineDesc *desc);

  void (*destroy_buffer)(BackendBuffer);
  void (*destroy_image)(BackendImage);
  void (*destroy_shader)(BackendShader);
  void (*destroy_pipeline)(BackendPipeline);

  void (*update_buffer)(BackendBuffer h, const void *data, size_t bytes);
  void (*update_image)(BackendImage h, const void *data, size_t bytes);
  // Only inside a frame. Ranges never overlap, so draws recorded earlier in the
  // frame keep reading their own data whenever the commands run.
  bool (*frame_buffer)(SglBufferType type, const void *data, size_t bytes,
                       BackendFrameRange *out);

  // The core API exposes neither barriers nor resource states, so each backend
  // is responsible for ordering work so that later draws and dispatches can
  // read what was written before end_pass and dispatch. Using the same texture
  // for both reading and writing in the same dispatch is turned into an error
  // by api_gfx.c before it reaches the backend.
  void (*begin_pass)(struct Process *proc, const PassBeginDesc *);
  void (*end_pass)(struct Process *proc);

  void (*apply_pipeline)(BackendPipeline);
  void (*apply_bindings)(const BindingsDesc *);
  void (*apply_uniforms)(SglShaderStage stage, int ub_slot, const void *data,
                         size_t bytes);
  void (*draw)(int base, int count, int instance_count);
  // Scissor rect in framebuffer pixels, top-left origin. Only valid inside a
  // render pass; begin_pass resets it to the full target.
  void (*set_scissor)(int x, int y, int w, int h);

  // Compute dispatch (outside any render pass). The backend opens its own
  // compute pass internally; the call must not be made between begin_pass
  // and end_pass.
  void (*dispatch)(struct Process *proc, const ComputeDispatchDesc *);

  // A request made inside a frame reads what the frame recorded before it.
  // Outside a frame (proc->in_frame false) no frame submit follows, so the
  // backend finishes it before returning when it can.
  bool (*request_readback_image)(struct Process *proc, BackendImage image,
                                 int w, int h, SglPixelFormat src_fmt,
                                 BackendReadback *out);
  // wait: block until the GPU has finished the request instead of returning
  // PENDING (ignored when cannot_block_on_gpu).
  ReadbackPollStatus (*poll_readback)(BackendReadback req, bool wait,
                                      ReadbackResult *out);
  void (*destroy_readback)(BackendReadback req);

  // The format of the main image: one the window's drawable can be copied
  // from as it is.
  SglPixelFormat main_format;
  // The capture of a frame while XR draws the eyes instead of the main image:
  // a readback of the eyes side by side, made like request_readback_image.
  // XR_CAPTURE_NONE when XR is not drawing this frame (the capture reads the
  // main image), XR_CAPTURE_LATER when the frame cannot be captured (an eye
  // was not drawn) and the capture moves to the next frame. NULL for backends
  // without XR.
  XrCapture (*request_xr_capture)(struct Process *proc, BackendReadback *out);

  // The backend cannot block on GPU work (webgpu: a buffer map completes only
  // after control returns to the browser), so poll_readback ignores wait.
  // GPU results a frame needs are waited for at the frame boundary instead:
  // the host does not begin the frame while app_frame_waits_for_gpu is true.
  bool cannot_block_on_gpu;
  // The backend binds only whole buffers, so a buffer's capacity is what the
  // shader sees and must equal the declared size.
  bool binds_whole_buffers;
  // Write the GPU timestamp as the index-th one of this frame (gpu_time.h).
  // true if written. NULL for backends that cannot measure. Written timestamps
  // are returned by gpu_time_resolved after the GPU finishes that frame
  bool (*timestamp)(struct Process *proc, uint32_t index);
} RenderBackend;

extern const RenderBackend *g_backend;

// A shader or a pipeline made with the backend. The driver compiles it (on
// lavapipe through LLVM): work for the GPU, which inside a hook of the game
// does not count toward the watchdog (src/watchdog.h)
static inline BackendShader backend_make_shader(const ShaderDesc *desc) {
  watchdog_wait_begin();
  BackendShader shader = g_backend->make_shader(desc);
  watchdog_wait_end();
  return shader;
}

static inline BackendPipeline backend_make_pipeline(const PipelineDesc *desc) {
  watchdog_wait_begin();
  BackendPipeline pipeline = g_backend->make_pipeline(desc);
  watchdog_wait_end();
  return pipeline;
}
extern const RenderBackend g_backend_sdlgpu;
extern const RenderBackend g_backend_webgpu;
#ifdef _WIN32
extern const RenderBackend g_backend_d3d12; // backend_d3d12.cpp, Windows-only
#endif
#if defined(LUB_HAS_VULKAN)
extern const RenderBackend g_backend_vulkan; // backend_vulkan.c ("vulkan")
#endif
#ifdef __APPLE__
extern const RenderBackend g_backend_metal; // backend_metal.m, Apple-only
#endif
#ifndef __EMSCRIPTEN__
// backend_export.c: the export mode (`lub export <os>`) and its backend.
// export_begin chooses the OS and the snapshot directory before the runtime
// starts; false (logged) for an unknown OS. export_record writes a file of
// the game at its relative path in the snapshot (export_copy reads it from
// src first); paths outside the game directory are logged and skipped.
// export_fail marks the export as failed for things that are not errors in
// the game's code.
extern const RenderBackend g_backend_export;
bool export_begin(const char *os, const char *out_dir);
bool export_active(void);
const char *export_os(void);
const char *export_out_dir(void);
// export_web.c: at the end of a web export, write to out_dir an index.html that
// embeds the snapshot and the whole web player. The embedded player is the tcs
// VM player (build/wasm/vm), and start is the snapshot entry passed to the
// player (<Entry>.tcsb). On false, the error is already logged.
bool export_write_web_page(const char *out_dir, const char *title,
                           const char *start);
int export_targets(const ShaderTargetBackend **out);
void export_record(const char *path, const uint8_t *bytes, size_t len);
void export_copy(const char *src, const char *path);
void export_fail(void);
bool export_failed(void);
#endif

#ifdef __cplusplus
}
#endif
