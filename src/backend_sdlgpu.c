// SDL3 GPU backend.
//
// Sequence per frame:
//   begin_frame: AcquireGPUCommandBuffer
//   begin_pass : BeginGPURenderPass with LOADOP_CLEAR or LOADOP_LOAD
//   end_pass   : EndGPURenderPass
//   end_frame  : (with a window) AcquireGPUSwapchainTexture -> BlitGPUTexture
//                of the main image -> SubmitGPUCommandBuffer
// What buffers and textures get goes into a command buffer of its own (uploads,
// below), submitted right before that one.
#include "app.h"
#include "backend.h"
#include "gpu_stats.h"
#include "log.h"
#include "pixel_format.h"
#include <SDL3/SDL.h>
#include <SDL3/SDL_gpu.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

// Render pass handle is per begin/end-pass pair. Stored in a file-static
// because the vtable's begin_pass/end_pass don't take a backend cookie.
static SDL_GPURenderPass *g_render_pass = NULL;

// The GPU device and the per-frame objects. The backend is one per process,
// like the window it presents to.
static SDL_GPUDevice *g_device;
static SDL_GPUCommandBuffer *g_cmd; // current frame
// What SGL_PF_DEPTH24_STENCIL8 maps to on this device
static SDL_GPUTextureFormat g_depth_fmt;

// Pipeline of the last apply_pipeline in the current pass; cleared at
// end_pass. SDL_GPU binds pipelines per render pass, so apply_pipeline binds
// only while a pass is open and nothing re-issues it later.
static struct SgPipeline *g_current_pip = NULL;

// Whether the most recent apply_bindings bound an index buffer. sg_draw
// branches on this between SDL_DrawGPUIndexedPrimitives and
// SDL_DrawGPUPrimitives.
static bool g_last_indexed = false;

static SDL_GPUTextureFormat sg_choose_depth_format(SDL_GPUDevice *dev) {
  const SDL_GPUTextureFormat candidates[] = {
      SDL_GPU_TEXTUREFORMAT_D32_FLOAT_S8_UINT,
      SDL_GPU_TEXTUREFORMAT_D24_UNORM_S8_UINT,
      SDL_GPU_TEXTUREFORMAT_D32_FLOAT,
      SDL_GPU_TEXTUREFORMAT_D24_UNORM,
      SDL_GPU_TEXTUREFORMAT_D16_UNORM,
  };
  for (size_t i = 0; i < sizeof(candidates) / sizeof(candidates[0]); ++i) {
    if (SDL_GPUTextureSupportsFormat(
            dev, candidates[i], SDL_GPU_TEXTURETYPE_2D,
            SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET)) {
      return candidates[i];
    }
  }
  return SDL_GPU_TEXTUREFORMAT_INVALID;
}

static SDL_GPUTextureFormat sgl_to_sdl_texture_format(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_R8:
    return SDL_GPU_TEXTUREFORMAT_R8_UNORM;
  case SGL_PF_RG8:
    return SDL_GPU_TEXTUREFORMAT_R8G8_UNORM;
  case SGL_PF_R16F:
    return SDL_GPU_TEXTUREFORMAT_R16_FLOAT;
  case SGL_PF_RG16F:
    return SDL_GPU_TEXTUREFORMAT_R16G16_FLOAT;
  case SGL_PF_R32F:
    return SDL_GPU_TEXTUREFORMAT_R32_FLOAT;
  case SGL_PF_RGBA16F:
    return SDL_GPU_TEXTUREFORMAT_R16G16B16A16_FLOAT;
  case SGL_PF_RGBA32F:
    return SDL_GPU_TEXTUREFORMAT_R32G32B32A32_FLOAT;
  case SGL_PF_DEPTH16:
    return SDL_GPU_TEXTUREFORMAT_D16_UNORM;
  case SGL_PF_DEPTH32F:
    return SDL_GPU_TEXTUREFORMAT_D32_FLOAT;
  case SGL_PF_DEPTH24_STENCIL8:
    // The first of the depth-stencil formats the device has
    return g_depth_fmt;
  case SGL_PF_BGRA8:
    return SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM;
  case SGL_PF_RGBA8:
  default:
    return SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM;
  }
}

static bool sgl_is_depth_format(SglPixelFormat fmt) {
  return fmt == SGL_PF_DEPTH16 || fmt == SGL_PF_DEPTH24_STENCIL8 ||
         fmt == SGL_PF_DEPTH32F;
}

static bool sg_acquire_command_buffer(const char *context) {
  if (g_cmd)
    return true;
  g_cmd = SDL_AcquireGPUCommandBuffer(g_device);
  if (!g_cmd) {
    log_error("%s: SDL_AcquireGPUCommandBuffer failed: %s", context,
              SDL_GetError());
    return false;
  }
  return true;
}

// --- per-resource backend objects ----------------------------------------

typedef struct SgBuffer {
  SDL_GPUBuffer *gpu;
  Uint32 bytes;
  SglBufferType type;
} SgBuffer;

typedef struct SgShader {
  SDL_GPUShader *vs;
  SDL_GPUShader *fs;
  // Compute pipeline (SDL_GPU collapses shader+pipeline for compute). Set
  // when the shader was created from a compute SPIR-V blob.
  SDL_GPUComputePipeline *compute_pip;
  ShaderReflection refl;
} SgShader;

typedef struct SgPipeline {
  SDL_GPUGraphicsPipeline *gpu;
  // Compute pipeline shadow — for compute, the SgShader already owns the
  // SDL_GPUComputePipeline, so the SgPipeline wrapping it just holds a
  // weak pointer and the reflection for binding resolution.
  SDL_GPUComputePipeline *compute_gpu;
  bool is_compute;
  ShaderReflection refl;
} SgPipeline;

typedef struct SgImage {
  SDL_GPUTexture *tex;
  SDL_GPUSampler *smp;
  int w, h;
  SglPixelFormat fmt;
  bool render_target;
  bool storage;
} SgImage;

// Placeholders for the texture / storage buffer slots a draw leaves unbound.
// SDL_GPU requires every slot the shader declares to be bound (the debug
// device asserts, an empty binding crashes the driver), so apply_bindings
// fills each stage's slots with these first, as the vulkan backend does.
static SgImage *g_dummy_tex = NULL;   // 1x1 white
static SgBuffer *g_dummy_sbuf = NULL; // zeros

static BackendImage sg_make_image(const ImageDesc *d);
static BackendBuffer sg_make_buffer(SglBufferType type, const void *data,
                                    size_t bytes);
static void sg_destroy_image(BackendImage h);
static void sg_destroy_buffer(BackendBuffer h);
static bool sg_upload_to_buffer(SDL_GPUBuffer *dst, const void *data,
                                size_t bytes, bool cycle);

// --- backend lifecycle ----------------------------------------------------

static bool sg_make_dummies(void) {
  static const uint8_t white[4] = {255, 255, 255, 255};
  static const uint8_t zeros[256] = {0};
  g_dummy_tex = (SgImage *)sg_make_image(&(ImageDesc){
      .fmt = SGL_PF_RGBA8,
      .w = 1,
      .h = 1,
      .data = white,
      .data_bytes = sizeof(white),
  });
  g_dummy_sbuf =
      (SgBuffer *)sg_make_buffer(SGL_BUFFER_STORAGE, zeros, sizeof(zeros));
  return g_dummy_tex && g_dummy_sbuf;
}

static void sg_destroy_dummies(void) {
  sg_destroy_image((BackendImage)g_dummy_tex);
  sg_destroy_buffer((BackendBuffer)g_dummy_sbuf);
  g_dummy_tex = NULL;
  g_dummy_sbuf = NULL;
}

static void sg_shutdown(Process *proc);

static bool sg_init(Process *proc) {
  // In its debug mode SDL checks how lub uses it, and turns on the validation
  // layer of Vulkan where the machine has it. It logs which it does, and only
  // its errors get into the log by default
  if (proc->gpu_validation)
    SDL_SetLogPriority(SDL_LOG_CATEGORY_GPU, SDL_LOG_PRIORITY_INFO);
  // With a Vulkan ICD chosen (sdlgpu:lavapipe), only SDL_GPU's Vulkan driver
  // may draw: if it failed, SDL would fall back to another driver, which draws
  // with the GPU instead of the ICD
  g_device = SDL_CreateGPUDevice(
      SDL_GPU_SHADERFORMAT_SPIRV, proc->gpu_validation,
      proc->backend.device == BACKEND_DEVICE_VK_ICD ? "vulkan" : NULL);
  if (!g_device) {
    log_error("SDL_CreateGPUDevice failed: %s", SDL_GetError());
    return false;
  }
  SDL_Log("sdlgpu: adapter: %s (%s)",
          SDL_GetStringProperty(SDL_GetGPUDeviceProperties(g_device),
                                SDL_PROP_GPU_DEVICE_NAME_STRING, "unknown"),
          SDL_GetGPUDeviceDriver(g_device));
  g_depth_fmt = sg_choose_depth_format(g_device);
  if (proc->window && !SDL_ClaimWindowForGPUDevice(g_device, proc->window)) {
    log_error("SDL_ClaimWindowForGPUDevice failed: %s", SDL_GetError());
    SDL_DestroyGPUDevice(g_device);
    g_device = NULL;
    return false;
  }
  if (!sg_make_dummies()) {
    log_error("sdlgpu: dummy resource creation failed");
    sg_shutdown(proc);
    return false;
  }
  return true;
}

static void sg_release_frame_bufs(void);

static void sg_release_frame_fences(void);

static void sg_shutdown_uploads(void);

static void sg_shutdown(Process *proc) {
  if (g_device) {
    sg_shutdown_uploads();
    SDL_WaitForGPUIdle(g_device);
    sg_release_frame_fences();
    sg_release_frame_bufs();
    sg_destroy_dummies();
    if (proc->window)
      SDL_ReleaseWindowFromGPUDevice(g_device, proc->window);
    SDL_DestroyGPUDevice(g_device);
    g_device = NULL;
  }
}

// SDL_GPU binds only whole buffers, so each range is its own buffer. Those of
// a frame are kept for the next one, which takes the ones of the sizes that it
// asks for again and releases the rest. The release waits for the GPU.
typedef struct SgFrameBufs {
  BackendBuffer *at;
  int count, cap;
} SgFrameBufs;

// What the ranges of this frame are in, and what is left of the frame before
static SgFrameBufs g_frame_bufs, g_kept_bufs;
// A frame mostly asks for the sizes of the one before, in the same order, so
// a range looks among the kept ones from where the last one was found
static int g_kept_next;
enum { SG_KEPT_LOOK = 8 };

static void sg_release_bufs(SgFrameBufs *bufs) {
  for (int i = 0; i < bufs->count; ++i)
    sg_destroy_buffer(bufs->at[i]);
  bufs->count = 0;
}

static void sg_release_frame_bufs(void) {
  sg_release_bufs(&g_frame_bufs);
  sg_release_bufs(&g_kept_bufs);
}

// The next frame begins: what no range took is released, and what the ranges
// of the last frame were in is kept.
static void sg_turn_frame_bufs(void) {
  sg_release_bufs(&g_kept_bufs);
  SgFrameBufs empty = g_kept_bufs;
  g_kept_bufs = g_frame_bufs;
  g_frame_bufs = empty;
  g_kept_next = 0;
}

// A kept buffer of this type and size, with data in it. 0 when there is none
// near, or when the upload fails (logged).
static BackendBuffer sg_take_kept_buf(SglBufferType type, const void *data,
                                      size_t bytes) {
  for (int n = 0; n < SG_KEPT_LOOK && g_kept_next + n < g_kept_bufs.count;
       ++n) {
    SgBuffer *b = (SgBuffer *)g_kept_bufs.at[g_kept_next + n];
    if (!b || b->bytes != bytes || b->type != type)
      continue;
    // What the last frame drew may still read the buffer, so SDL gives it
    // another backing then.
    if (!sg_upload_to_buffer(b->gpu, data, bytes, /*cycle=*/true))
      return 0;
    g_kept_bufs.at[g_kept_next + n] = 0;
    g_kept_next += n + 1;
    return (BackendBuffer)b;
  }
  return 0;
}

static bool sg_frame_buffer(SglBufferType type, const void *data, size_t bytes,
                            BackendFrameRange *out) {
  if (g_frame_bufs.count == g_frame_bufs.cap) {
    int cap = g_frame_bufs.cap ? g_frame_bufs.cap * 2 : 64;
    BackendBuffer *grown =
        (BackendBuffer *)realloc(g_frame_bufs.at, (size_t)cap * sizeof(*grown));
    if (!grown)
      return false;
    g_frame_bufs.at = grown;
    g_frame_bufs.cap = cap;
  }
  BackendBuffer buf = data ? sg_take_kept_buf(type, data, bytes) : 0;
  if (!buf)
    buf = sg_make_buffer(type, data, bytes);
  if (!buf)
    return false;
  g_frame_bufs.at[g_frame_bufs.count++] = buf;
  out->buf = buf;
  out->offset = 0;
  out->bytes = bytes;
  return true;
}

static void sg_wait_frames_in_flight(void);

static void sg_begin_frame(Process *proc, int *out_w, int *out_h) {
  sg_wait_frames_in_flight();
  sg_turn_frame_bufs();
  (void)sg_acquire_command_buffer("sg_begin_frame");
  // SDL sizes the swapchain to the window's pixels
  if (proc->window)
    SDL_GetWindowSizeInPixels(proc->window, out_w, out_h);
}

static bool sg_submit_frame(bool wait, bool end_of_frame);

// The swapchain texture is NULL when the window has none to give (too many
// frames in flight, window hidden): only the present is skipped
static void sg_end_frame(Process *proc) {
  SgImage *main = (SgImage *)proc->main_color;
  SDL_GPUTexture *sc = NULL;
  Uint32 sw = 0, sh = 0;
  if (proc->window && g_cmd && main &&
      !SDL_AcquireGPUSwapchainTexture(g_cmd, proc->window, &sc, &sw, &sh))
    log_error("SDL_AcquireGPUSwapchainTexture failed: %s", SDL_GetError());
  if (sc)
    SDL_BlitGPUTexture(g_cmd,
                       &(SDL_GPUBlitInfo){
                           .source = {.texture = main->tex,
                                      .w = (Uint32)main->w,
                                      .h = (Uint32)main->h},
                           .destination = {.texture = sc, .w = sw, .h = sh},
                           .load_op = SDL_GPU_LOADOP_DONT_CARE,
                           .filter = SDL_GPU_FILTER_LINEAR,
                       });
  (void)sg_submit_frame(false, true);
}

static void sg_begin_pass(Process *proc, const PassBeginDesc *d) {
  (void)proc;
  if (!sg_acquire_command_buffer("sg_begin_pass")) {
    g_render_pass = NULL;
    return;
  }
  SDL_GPULoadOp load_op =
      (d->load == SGL_LOAD_LOAD) ? SDL_GPU_LOADOP_LOAD : SDL_GPU_LOADOP_CLEAR;
  int nct = d->n_color_targets > 0 ? d->n_color_targets : 0;
  if (nct > SGL_MAX_COLOR_TARGETS)
    nct = SGL_MAX_COLOR_TARGETS;
  SDL_GPUColorTargetInfo targets[SGL_MAX_COLOR_TARGETS] = {0};
  for (int i = 0; i < nct; ++i) {
    SgImage *im = (SgImage *)d->targets[i];
    if (!im || !im->tex) {
      g_render_pass = NULL;
      return;
    }
    targets[i].texture = im->tex;
    targets[i].clear_color = (SDL_FColor){d->clear[i][0], d->clear[i][1],
                                          d->clear[i][2], d->clear[i][3]};
    targets[i].load_op = load_op;
    targets[i].store_op = SDL_GPU_STOREOP_STORE;
  }
  SDL_GPUDepthStencilTargetInfo depth = {0};
  SDL_GPUDepthStencilTargetInfo *depth_ptr = NULL;
  if (d->depth_target) {
    SgImage *di = (SgImage *)d->depth_target;
    if (!di || !di->tex) {
      g_render_pass = NULL;
      return;
    }
    depth = (SDL_GPUDepthStencilTargetInfo){
        .texture = di->tex,
        .clear_depth = d->clear_depth,
        .load_op = load_op,
        .store_op = SDL_GPU_STOREOP_STORE,
        .stencil_load_op = SDL_GPU_LOADOP_DONT_CARE,
        .stencil_store_op = SDL_GPU_STOREOP_DONT_CARE,
    };
    depth_ptr = &depth;
  }
  g_render_pass = SDL_BeginGPURenderPass(g_cmd, nct > 0 ? targets : NULL,
                                         (Uint32)nct, depth_ptr);
}

static void sg_end_pass(Process *proc) {
  (void)proc;
  if (g_render_pass) {
    SDL_EndGPURenderPass(g_render_pass);
    g_render_pass = NULL;
  }
  g_current_pip = NULL;
}

// --- uploads --------------------------------------------------------------

// All uploads up to the next submit of g_cmd share one command buffer. SDL
// lends every command buffer a cache of descriptor sets, and a cache keeps the
// size of the most draws it ever served. A command buffer per upload would make
// as many caches, and all of them grow to the draws of a whole frame as they
// take turns.
//
// The uploads run before everything that g_cmd holds, also before the draws,
// dispatches and downloads recorded earlier. So an upload into a resource that
// was given out before has to set `cycle`: SDL then writes to another backing
// if a command buffer still uses the current one, and only the commands
// recorded afterwards see it.
static SDL_GPUCommandBuffer *g_upload_cmd;
static SDL_GPUCopyPass *g_upload_pass; // open in g_upload_cmd, or NULL

static bool sg_acquire_upload_commands(void) {
  if (g_upload_cmd)
    return true;
  g_upload_cmd = SDL_AcquireGPUCommandBuffer(g_device);
  if (!g_upload_cmd)
    log_error("sdlgpu: uploads: SDL_AcquireGPUCommandBuffer failed: %s",
              SDL_GetError());
  return g_upload_cmd != NULL;
}

static void sg_end_upload_pass(void) {
  if (g_upload_pass)
    SDL_EndGPUCopyPass(g_upload_pass);
  g_upload_pass = NULL;
}

// The uploads take their bytes from one transfer buffer after the other. SDL
// looks for room for a transfer buffer among all that are in use, so one per
// upload gets slow with the uploads of a frame. The last one of a frame stays
// for the next: SDL gives memory that nothing uses back to the driver, and
// would ask for it again in each frame.
#define SG_UPLOAD_CHUNK ((size_t)1024 * 1024)
static struct {
  SDL_GPUTransferBuffer *buf;
  size_t bytes;
  size_t used; // since the last submit
} g_upload_chunk;

// SDL frees it after the command buffers that read it.
static void sg_release_upload_chunk(void) {
  if (!g_upload_chunk.buf)
    return;
  SDL_ReleaseGPUTransferBuffer(g_device, g_upload_chunk.buf);
  gpu_stats_destroy(GPU_STAT_TRANSFER_BUFFER, g_upload_chunk.bytes);
  g_upload_chunk.buf = NULL;
}

static void sg_submit_uploads(void) {
  if (!g_upload_cmd)
    return;
  g_upload_chunk.used = 0;
  if (g_upload_chunk.bytes > SG_UPLOAD_CHUNK)
    sg_release_upload_chunk();
  sg_end_upload_pass();
  if (!SDL_SubmitGPUCommandBuffer(g_upload_cmd))
    log_error("sdlgpu: uploads: SDL_SubmitGPUCommandBuffer failed: %s",
              SDL_GetError());
  g_upload_cmd = NULL;
}

// SDL never frees what a command buffer that was not submitted refers to, so
// the uploads that are left are submitted too.
static void sg_shutdown_uploads(void) {
  sg_submit_uploads();
  sg_release_upload_chunk();
}

// Opens the copy pass of the uploads and puts data at a multiple of align into
// g_upload_chunk.buf. false (logged) on failure.
static bool sg_begin_upload(const void *data, size_t bytes, size_t align,
                            Uint32 *out_offset) {
  if (!sg_acquire_upload_commands())
    return false;
  size_t offset = (g_upload_chunk.used + align - 1) & ~(align - 1);
  if (!g_upload_chunk.buf || offset + bytes > g_upload_chunk.bytes) {
    sg_release_upload_chunk();
    size_t size = bytes > SG_UPLOAD_CHUNK ? bytes : SG_UPLOAD_CHUNK;
    g_upload_chunk.buf = SDL_CreateGPUTransferBuffer(
        g_device, &(SDL_GPUTransferBufferCreateInfo){
                      .usage = SDL_GPU_TRANSFERBUFFERUSAGE_UPLOAD,
                      .size = (Uint32)size,
                  });
    if (!g_upload_chunk.buf) {
      log_error("sdlgpu: SDL_CreateGPUTransferBuffer(%zu) failed: %s", size,
                SDL_GetError());
      return false;
    }
    gpu_stats_create(GPU_STAT_TRANSFER_BUFFER, size);
    g_upload_chunk.bytes = size;
    g_upload_chunk.used = 0;
    offset = 0;
  }
  // The copies recorded since the last submit read other parts of the buffer.
  // Those submitted before may read this one, so the first use after a submit
  // gets another backing.
  uint8_t *map = SDL_MapGPUTransferBuffer(g_device, g_upload_chunk.buf,
                                          /*cycle=*/g_upload_chunk.used == 0);
  if (!map) {
    log_error("sdlgpu: SDL_MapGPUTransferBuffer failed: %s", SDL_GetError());
    return false;
  }
  memcpy(map + offset, data, bytes);
  SDL_UnmapGPUTransferBuffer(g_device, g_upload_chunk.buf);
  g_upload_chunk.used = offset + bytes;
  if (!g_upload_pass)
    g_upload_pass = SDL_BeginGPUCopyPass(g_upload_cmd);
  *out_offset = (Uint32)offset;
  return true;
}

static bool sg_upload_to_buffer(SDL_GPUBuffer *dst, const void *data,
                                size_t bytes, bool cycle) {
  Uint32 offset;
  if (!sg_begin_upload(data, bytes, 4, &offset))
    return false;
  SDL_UploadToGPUBuffer(
      g_upload_pass,
      &(SDL_GPUTransferBufferLocation){
          .transfer_buffer = g_upload_chunk.buf,
          .offset = offset,
      },
      &(SDL_GPUBufferRegion){.buffer = dst, .size = (Uint32)bytes}, cycle);
  return true;
}

static bool sg_upload_to_image(SDL_GPUTexture *dst, int w, int h,
                               const void *data, size_t bytes, bool cycle) {
  Uint32 offset;
  // D3D12 reads a texture from a multiple of 512; SDL copies it there first
  // when it is not.
  if (!sg_begin_upload(data, bytes, 512, &offset))
    return false;
  SDL_UploadToGPUTexture(g_upload_pass,
                         &(SDL_GPUTextureTransferInfo){
                             .transfer_buffer = g_upload_chunk.buf,
                             .offset = offset,
                         },
                         &(SDL_GPUTextureRegion){
                             .texture = dst,
                             .w = (Uint32)w,
                             .h = (Uint32)h,
                             .d = 1,
                         },
                         cycle);
  return true;
}

// --- resources ------------------------------------------------------------

static BackendBuffer sg_make_buffer(SglBufferType type, const void *data,
                                    size_t bytes) {
  if (!g_device) {
    log_error("sg_make_buffer: no GPU device");
    return 0;
  }
  SgBuffer *b = (SgBuffer *)calloc(1, sizeof(SgBuffer));
  if (!b)
    return 0;
  b->bytes = (Uint32)bytes;
  b->type = type;
  SDL_GPUBufferUsageFlags usage;
  switch (type) {
  case SGL_BUFFER_INDEX:
    usage = SDL_GPU_BUFFERUSAGE_INDEX;
    break;
  case SGL_BUFFER_STORAGE:
    // Storage buffer for compute and for graphics-stage reads (vertex
    // pulling): the compute pass writes via COMPUTE_STORAGE_*, the render
    // pass reads it as a graphics storage buffer.
    usage = SDL_GPU_BUFFERUSAGE_COMPUTE_STORAGE_READ |
            SDL_GPU_BUFFERUSAGE_COMPUTE_STORAGE_WRITE |
            SDL_GPU_BUFFERUSAGE_GRAPHICS_STORAGE_READ;
    break;
  default:
    log_error("sg_make_buffer: unsupported buffer type %d", (int)type);
    free(b);
    return 0;
  }
  b->gpu = SDL_CreateGPUBuffer(g_device, &(SDL_GPUBufferCreateInfo){
                                             .usage = usage,
                                             .size = (Uint32)bytes,
                                         });
  if (!b->gpu) {
    log_error("SDL_CreateGPUBuffer failed: %s", SDL_GetError());
    free(b);
    return 0;
  }
  gpu_stats_create(GPU_STAT_BUFFER, b->bytes);
  // SDL gives memory that can still hold what another buffer had.
  void *zeros = data ? NULL : calloc(1, bytes);
  bool filled = (data || zeros) &&
                sg_upload_to_buffer(b->gpu, data ? data : zeros, bytes, false);
  free(zeros);
  if (!filled) {
    SDL_ReleaseGPUBuffer(g_device, b->gpu);
    gpu_stats_destroy(GPU_STAT_BUFFER, b->bytes);
    free(b);
    return 0;
  }
  return (uintptr_t)b;
}

static void sg_destroy_buffer(BackendBuffer h) {
  SgBuffer *b = (SgBuffer *)h;
  if (!b)
    return;
  if (g_device && b->gpu) {
    SDL_ReleaseGPUBuffer(g_device, b->gpu);
    gpu_stats_destroy(GPU_STAT_BUFFER, b->bytes);
  }
  free(b);
}

static Uint32 refl_uniform_count(const ShaderReflection *refl,
                                 SglShaderStage stage) {
  int max_slot = -1;
  if (!refl)
    return 0;
  for (int i = 0; i < refl->ub_count; ++i) {
    if (refl->ubs[i].stage == stage && refl->ubs[i].slot > max_slot)
      max_slot = refl->ubs[i].slot;
  }
  return (Uint32)(max_slot + 1);
}

static Uint32 refl_sampler_count(const ShaderReflection *refl,
                                 SglShaderStage stage) {
  int max_slot = -1;
  if (!refl)
    return 0;
  for (int i = 0; i < refl->tex_count; ++i) {
    if (refl->texs[i].stage == stage && refl->texs[i].smp_slot > max_slot)
      max_slot = refl->texs[i].smp_slot;
  }
  return (Uint32)(max_slot + 1);
}

static Uint32 refl_storage_buf_count(const ShaderReflection *refl,
                                     SglShaderStage stage, bool readonly) {
  int max_slot = -1;
  if (!refl)
    return 0;
  for (int i = 0; i < refl->storage_buf_count; ++i) {
    if (refl->storage_bufs[i].stage == stage &&
        refl->storage_bufs[i].readonly == readonly &&
        refl->storage_bufs[i].slot > max_slot)
      max_slot = refl->storage_bufs[i].slot;
  }
  return (Uint32)(max_slot + 1);
}

static Uint32 refl_storage_tex_count(const ShaderReflection *refl,
                                     SglShaderStage stage, bool readonly) {
  int max_slot = -1;
  if (!refl)
    return 0;
  for (int i = 0; i < refl->storage_tex_count; ++i) {
    if (refl->storage_texs[i].stage == stage &&
        refl->storage_texs[i].readonly == readonly &&
        refl->storage_texs[i].slot > max_slot)
      max_slot = refl->storage_texs[i].slot;
  }
  return (Uint32)(max_slot + 1);
}

// SDL gives memory that can still hold what another texture had.
static bool sg_clear_image(const SgImage *im) {
  if (!sgl_is_depth_format(im->fmt)) {
    size_t bytes = gpu_stats_image_bytes(im->fmt, im->w, im->h);
    void *zeros = calloc(1, bytes);
    bool ok =
        zeros && sg_upload_to_image(im->tex, im->w, im->h, zeros, bytes, false);
    free(zeros);
    return ok;
  }
  if (!sg_acquire_upload_commands())
    return false;
  sg_end_upload_pass();
  SDL_EndGPURenderPass(
      SDL_BeginGPURenderPass(g_upload_cmd, NULL, 0,
                             &(SDL_GPUDepthStencilTargetInfo){
                                 .texture = im->tex,
                                 .load_op = SDL_GPU_LOADOP_CLEAR,
                                 .store_op = SDL_GPU_STOREOP_STORE,
                                 .stencil_load_op = SDL_GPU_LOADOP_CLEAR,
                                 .stencil_store_op = SDL_GPU_STOREOP_STORE,
                             }));
  return true;
}

static BackendImage sg_make_image(const ImageDesc *d) {
  if (!g_device) {
    log_error("sg_make_image: no GPU device");
    return 0;
  }
  SgImage *im = (SgImage *)calloc(1, sizeof(SgImage));
  if (!im)
    return 0;
  im->w = d->w;
  im->h = d->h;
  im->fmt = d->fmt;
  im->render_target = d->render_target;
  im->storage = d->storage;

  SDL_GPUTextureFormat tfmt = sgl_to_sdl_texture_format(d->fmt);
  Uint32 usage = SDL_GPU_TEXTUREUSAGE_SAMPLER;
  if (d->render_target) {
    usage |= sgl_is_depth_format(d->fmt)
                 ? SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET
                 : SDL_GPU_TEXTUREUSAGE_COLOR_TARGET;
  }
  if (d->storage) {
    usage |= SDL_GPU_TEXTUREUSAGE_COMPUTE_STORAGE_WRITE;
  }
  im->tex = SDL_CreateGPUTexture(g_device, &(SDL_GPUTextureCreateInfo){
                                               .type = SDL_GPU_TEXTURETYPE_2D,
                                               .format = tfmt,
                                               .usage = usage,
                                               .width = (Uint32)d->w,
                                               .height = (Uint32)d->h,
                                               .layer_count_or_depth = 1,
                                               .num_levels = 1,
                                           });
  if (!im->tex) {
    log_error("sg_make_image: SDL_CreateGPUTexture failed: %s", SDL_GetError());
    free(im);
    return 0;
  }
  gpu_stats_create(GPU_STAT_TEXTURE, gpu_stats_image_bytes(d->fmt, d->w, d->h));

  if (!(d->data ? sg_upload_to_image(im->tex, d->w, d->h, d->data,
                                     d->data_bytes, false)
                : sg_clear_image(im))) {
    SDL_ReleaseGPUTexture(g_device, im->tex);
    gpu_stats_destroy(GPU_STAT_TEXTURE,
                      gpu_stats_image_bytes(d->fmt, d->w, d->h));
    free(im);
    return 0;
  }

  SDL_GPUFilter sf = (d->filter == SGL_FILTER_NEAREST) ? SDL_GPU_FILTER_NEAREST
                                                       : SDL_GPU_FILTER_LINEAR;
  SDL_GPUSamplerAddressMode sw = (d->wrap == SGL_WRAP_CLAMP)
                                     ? SDL_GPU_SAMPLERADDRESSMODE_CLAMP_TO_EDGE
                                     : SDL_GPU_SAMPLERADDRESSMODE_REPEAT;
  im->smp = SDL_CreateGPUSampler(g_device, &(SDL_GPUSamplerCreateInfo){
                                               .min_filter = sf,
                                               .mag_filter = sf,
                                               .address_mode_u = sw,
                                               .address_mode_v = sw,
                                               .address_mode_w = sw,
                                           });
  if (!im->smp) {
    log_error("sg_make_image: SDL_CreateGPUSampler failed: %s", SDL_GetError());
    SDL_ReleaseGPUTexture(g_device, im->tex);
    gpu_stats_destroy(GPU_STAT_TEXTURE,
                      gpu_stats_image_bytes(d->fmt, d->w, d->h));
    free(im);
    return 0;
  }
  gpu_stats_create(GPU_STAT_SAMPLER, 0);
  return (uintptr_t)im;
}

static BackendShader sg_make_shader(const ShaderDesc *d) {
  if (!g_device) {
    log_error("sg_make_shader: no GPU device");
    return 0;
  }
  SgShader *s = (SgShader *)calloc(1, sizeof(SgShader));
  if (!s)
    return 0;
  if (d->refl)
    s->refl = *d->refl;
  // Compute path collapses shader+pipeline into SDL_GPUComputePipeline.
  if (d->cs_spirv) {
    s->compute_pip = SDL_CreateGPUComputePipeline(
        g_device,
        &(SDL_GPUComputePipelineCreateInfo){
            .code = (const Uint8 *)d->cs_spirv,
            .code_size = d->cs_bytes,
            .entrypoint = "main",
            .format = SDL_GPU_SHADERFORMAT_SPIRV,
            .num_samplers = refl_sampler_count(&s->refl, SGL_STAGE_COMPUTE),
            .num_readonly_storage_textures =
                refl_storage_tex_count(&s->refl, SGL_STAGE_COMPUTE, true),
            .num_readonly_storage_buffers =
                refl_storage_buf_count(&s->refl, SGL_STAGE_COMPUTE, true),
            .num_readwrite_storage_textures =
                refl_storage_tex_count(&s->refl, SGL_STAGE_COMPUTE, false),
            .num_readwrite_storage_buffers =
                refl_storage_buf_count(&s->refl, SGL_STAGE_COMPUTE, false),
            .num_uniform_buffers =
                refl_uniform_count(&s->refl, SGL_STAGE_COMPUTE),
            .threadcount_x = (Uint32)s->refl.workgroup[0],
            .threadcount_y = (Uint32)s->refl.workgroup[1],
            .threadcount_z = (Uint32)s->refl.workgroup[2],
        });
    if (!s->compute_pip) {
      log_error("sg_make_shader: SDL_CreateGPUComputePipeline failed: %s",
                SDL_GetError());
      free(s);
      return 0;
    }
    gpu_stats_create(GPU_STAT_PIPELINE, 0);
    return (uintptr_t)s;
  }
  // Slang's SPIR-V emitter renames the entry-point function to "main".
  // Both vs and fs blobs each have a single "main" entry point.
  s->vs = SDL_CreateGPUShader(
      g_device,
      &(SDL_GPUShaderCreateInfo){
          .code = (const Uint8 *)d->vs_spirv,
          .code_size = d->vs_bytes,
          .entrypoint = "main",
          .format = SDL_GPU_SHADERFORMAT_SPIRV,
          .stage = SDL_GPU_SHADERSTAGE_VERTEX,
          .num_uniform_buffers = refl_uniform_count(d->refl, SGL_STAGE_VERTEX),
          .num_storage_buffers =
              refl_storage_buf_count(d->refl, SGL_STAGE_VERTEX, true),
          .num_storage_textures =
              refl_storage_tex_count(d->refl, SGL_STAGE_VERTEX, true),
          .num_samplers = refl_sampler_count(d->refl, SGL_STAGE_VERTEX),
      });
  s->fs = SDL_CreateGPUShader(
      g_device,
      &(SDL_GPUShaderCreateInfo){
          .code = (const Uint8 *)d->fs_spirv,
          .code_size = d->fs_bytes,
          .entrypoint = "main",
          .format = SDL_GPU_SHADERFORMAT_SPIRV,
          .stage = SDL_GPU_SHADERSTAGE_FRAGMENT,
          .num_uniform_buffers =
              refl_uniform_count(d->refl, SGL_STAGE_FRAGMENT),
          .num_storage_buffers =
              refl_storage_buf_count(d->refl, SGL_STAGE_FRAGMENT, true),
          .num_storage_textures =
              refl_storage_tex_count(d->refl, SGL_STAGE_FRAGMENT, true),
          .num_samplers = refl_sampler_count(d->refl, SGL_STAGE_FRAGMENT),
      });
  if (!s->vs || !s->fs) {
    log_error("sg_make_shader: shader create failed (vs=%p fs=%p): %s",
              (void *)s->vs, (void *)s->fs, SDL_GetError());
    if (s->vs)
      SDL_ReleaseGPUShader(g_device, s->vs);
    if (s->fs)
      SDL_ReleaseGPUShader(g_device, s->fs);
    free(s);
    return 0;
  }
  gpu_stats_create(GPU_STAT_SHADER, 0);
  gpu_stats_create(GPU_STAT_SHADER, 0);
  return (uintptr_t)s;
}

static void sg_destroy_shader(BackendShader h) {
  SgShader *s = (SgShader *)h;
  if (!s)
    return;
  if (g_device) {
    if (s->vs)
      SDL_ReleaseGPUShader(g_device, s->vs);
    if (s->vs)
      gpu_stats_destroy(GPU_STAT_SHADER, 0);
    if (s->fs)
      SDL_ReleaseGPUShader(g_device, s->fs);
    if (s->fs)
      gpu_stats_destroy(GPU_STAT_SHADER, 0);
    if (s->compute_pip)
      SDL_ReleaseGPUComputePipeline(g_device, s->compute_pip);
    if (s->compute_pip)
      gpu_stats_destroy(GPU_STAT_PIPELINE, 0);
  }
  free(s);
}

// Indexed by SglBlendFactor / SglBlendOp value.
static const SDL_GPUBlendFactor kSgBlendFactor[] = {
    SDL_GPU_BLENDFACTOR_ZERO,
    SDL_GPU_BLENDFACTOR_ZERO,
    SDL_GPU_BLENDFACTOR_ONE,
    SDL_GPU_BLENDFACTOR_SRC_COLOR,
    SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_COLOR,
    SDL_GPU_BLENDFACTOR_SRC_ALPHA,
    SDL_GPU_BLENDFACTOR_ONE_MINUS_SRC_ALPHA,
    SDL_GPU_BLENDFACTOR_DST_COLOR,
    SDL_GPU_BLENDFACTOR_ONE_MINUS_DST_COLOR,
    SDL_GPU_BLENDFACTOR_DST_ALPHA,
    SDL_GPU_BLENDFACTOR_ONE_MINUS_DST_ALPHA,
};
static const SDL_GPUBlendOp kSgBlendOp[] = {
    SDL_GPU_BLENDOP_ADD,      SDL_GPU_BLENDOP_ADD,
    SDL_GPU_BLENDOP_SUBTRACT, SDL_GPU_BLENDOP_REVERSE_SUBTRACT,
    SDL_GPU_BLENDOP_MIN,      SDL_GPU_BLENDOP_MAX,
};

static SDL_GPUColorTargetBlendState to_sdl_blend(SglBlend b) {
  SDL_GPUColorTargetBlendState bs = {
      .src_color_blendfactor = SDL_GPU_BLENDFACTOR_ONE,
      .dst_color_blendfactor = SDL_GPU_BLENDFACTOR_ZERO,
      .color_blend_op = SDL_GPU_BLENDOP_ADD,
      .src_alpha_blendfactor = SDL_GPU_BLENDFACTOR_ONE,
      .dst_alpha_blendfactor = SDL_GPU_BLENDFACTOR_ZERO,
      .alpha_blend_op = SDL_GPU_BLENDOP_ADD,
      .color_write_mask = SDL_GPU_COLORCOMPONENT_R | SDL_GPU_COLORCOMPONENT_G |
                          SDL_GPU_COLORCOMPONENT_B | SDL_GPU_COLORCOMPONENT_A,
      .enable_color_write_mask = true,
  };
  if (!b.enabled)
    return bs;
  bs.enable_blend = true;
  bs.src_color_blendfactor = kSgBlendFactor[b.src];
  bs.dst_color_blendfactor = kSgBlendFactor[b.dst];
  bs.color_blend_op = kSgBlendOp[b.op];
  bs.src_alpha_blendfactor = kSgBlendFactor[b.src_alpha];
  bs.dst_alpha_blendfactor = kSgBlendFactor[b.dst_alpha];
  bs.alpha_blend_op = kSgBlendOp[b.op_alpha];
  return bs;
}

static BackendPipeline sg_make_pipeline(const PipelineDesc *d) {
  if (!g_device) {
    log_error("sg_make_pipeline: no GPU device");
    return 0;
  }
  SgShader *sh = (SgShader *)d->shader;
  if (!sh) {
    log_error("sg_make_pipeline: null shader");
    return 0;
  }
  if (d->is_compute) {
    if (!sh->compute_pip) {
      log_error("sg_make_pipeline: shader is not compute");
      return 0;
    }
    SgPipeline *p = (SgPipeline *)calloc(1, sizeof(SgPipeline));
    if (!p)
      return 0;
    p->compute_gpu = sh->compute_pip;
    p->is_compute = true;
    if (d->refl)
      p->refl = *d->refl;
    return (uintptr_t)p;
  }
  if (!sh->vs || !sh->fs) {
    log_error("sg_make_pipeline: invalid shader");
    return 0;
  }
  SgPipeline *p = (SgPipeline *)calloc(1, sizeof(SgPipeline));
  if (!p)
    return 0;
  if (d->refl)
    p->refl = *d->refl;

  int nct = d->n_color_targets > 0 ? d->n_color_targets : 0;
  if (nct > SGL_MAX_COLOR_TARGETS)
    nct = SGL_MAX_COLOR_TARGETS;
  SDL_GPUColorTargetDescription ctd[SGL_MAX_COLOR_TARGETS] = {0};
  SDL_GPUColorTargetBlendState blend = to_sdl_blend(d->blend);
  for (int i = 0; i < nct; ++i) {
    SDL_GPUTextureFormat tf = sgl_to_sdl_texture_format(d->color_fmts[i]);
    ctd[i].format = tf;
    ctd[i].blend_state = blend;
  }

  SDL_GPUPrimitiveType prim;
  switch (d->primitive) {
  case SGL_PRIM_LINES:
    prim = SDL_GPU_PRIMITIVETYPE_LINELIST;
    break;
  case SGL_PRIM_LINE_STRIP:
    prim = SDL_GPU_PRIMITIVETYPE_LINESTRIP;
    break;
  case SGL_PRIM_POINTS:
    prim = SDL_GPU_PRIMITIVETYPE_POINTLIST;
    break;
  case SGL_PRIM_TRIANGLE_STRIP:
    prim = SDL_GPU_PRIMITIVETYPE_TRIANGLESTRIP;
    break;
  case SGL_PRIM_TRIANGLES:
  default:
    prim = SDL_GPU_PRIMITIVETYPE_TRIANGLELIST;
    break;
  }

  SDL_GPUCullMode cull = (d->cull == SGL_CULL_BACK)    ? SDL_GPU_CULLMODE_BACK
                         : (d->cull == SGL_CULL_FRONT) ? SDL_GPU_CULLMODE_FRONT
                                                       : SDL_GPU_CULLMODE_NONE;

  SDL_GPUTextureFormat depth_fmt = SDL_GPU_TEXTUREFORMAT_INVALID;
  if (d->has_depth) {
    depth_fmt = sgl_to_sdl_texture_format(d->depth_fmt);
    if (depth_fmt == SDL_GPU_TEXTUREFORMAT_INVALID) {
      log_error("sg_make_pipeline: no supported depth format");
      free(p);
      return 0;
    }
  }

  p->gpu = SDL_CreateGPUGraphicsPipeline(
      g_device,
      &(SDL_GPUGraphicsPipelineCreateInfo){
          .vertex_shader = sh->vs,
          .fragment_shader = sh->fs,
          .primitive_type = prim,
          .rasterizer_state =
              {
                  .fill_mode = SDL_GPU_FILLMODE_FILL,
                  .cull_mode = cull,
                  // Clockwise front faces in every backend (D3D
                  // convention, left-handed Mat4).
                  .front_face = SDL_GPU_FRONTFACE_CLOCKWISE,
              },
          .multisample_state =
              {
                  .sample_count = SDL_GPU_SAMPLECOUNT_1,
              },
          .depth_stencil_state =
              {
                  .compare_op = (d->has_depth && d->depth_test)
                                    ? SDL_GPU_COMPAREOP_LESS_OR_EQUAL
                                    : SDL_GPU_COMPAREOP_ALWAYS,
                  .enable_depth_test = d->has_depth && d->depth_test,
                  .enable_depth_write = d->has_depth && d->depth_write,
              },
          .target_info =
              {
                  .color_target_descriptions = nct > 0 ? ctd : NULL,
                  .num_color_targets = (Uint32)nct,
                  .depth_stencil_format = depth_fmt,
                  .has_depth_stencil_target = d->has_depth,
              },
      });
  if (!p->gpu) {
    log_error("sg_make_pipeline: SDL_CreateGPUGraphicsPipeline failed: %s",
              SDL_GetError());
    free(p);
    return 0;
  }
  gpu_stats_create(GPU_STAT_PIPELINE, 0);
  return (uintptr_t)p;
}

static void sg_destroy_pipeline(BackendPipeline h) {
  SgPipeline *p = (SgPipeline *)h;
  if (!p)
    return;
  if (g_device && p->gpu) {
    SDL_ReleaseGPUGraphicsPipeline(g_device, p->gpu);
    gpu_stats_destroy(GPU_STAT_PIPELINE, 0);
  }
  // p->compute_gpu is owned by SgShader, do not release here.
  free(p);
}

static void sg_update_buffer(BackendBuffer h, const void *data, size_t bytes) {
  if (!h || !data || bytes == 0)
    return;
  SgBuffer *b = (SgBuffer *)h;
  sg_upload_to_buffer(b->gpu, data, bytes, /*cycle=*/true);
}

static void sg_update_image(BackendImage h, const void *data, size_t bytes) {
  if (!h || !data || bytes == 0)
    return;
  SgImage *si = (SgImage *)h;
  sg_upload_to_image(si->tex, si->w, si->h, data, bytes, /*cycle=*/true);
}

static void sg_destroy_image(BackendImage h) {
  SgImage *im = (SgImage *)h;
  if (!im)
    return;
  if (g_device) {
    if (im->tex)
      SDL_ReleaseGPUTexture(g_device, im->tex);
    if (im->tex)
      gpu_stats_destroy(GPU_STAT_TEXTURE,
                        gpu_stats_image_bytes(im->fmt, im->w, im->h));
    if (im->smp)
      SDL_ReleaseGPUSampler(g_device, im->smp);
    if (im->smp)
      gpu_stats_destroy(GPU_STAT_SAMPLER, 0);
  }
  free(im);
}

// --- draw -----------------------------------------------------------------

static void sg_apply_pipeline(BackendPipeline h) {
  g_current_pip = (SgPipeline *)h;
  if (g_current_pip && g_current_pip->gpu && g_render_pass) {
    SDL_BindGPUGraphicsPipeline(g_render_pass, g_current_pip->gpu);
  }
}

// Binds every texture+sampler and read-only storage buffer slot the shader
// declares for `stage`: placeholders first, then the resources the caller
// passed, resolved name->slot via reflection. SDL_GPU numbers each kind in
// its own per-stage slot space (the reflected smp_slot / slot). The same name
// can be declared by both stages; each stage binds its own declaration.
static void sg_bind_stage_resources(const BindingsDesc *b,
                                    SglShaderStage stage) {
  Uint32 n_tex = refl_sampler_count(b->refl, stage);
  Uint32 n_buf = refl_storage_buf_count(b->refl, stage, true);
  if (n_tex > SGL_MAX_TEXTURES)
    n_tex = SGL_MAX_TEXTURES;
  if (n_buf > SGL_MAX_STORAGE_BUFS)
    n_buf = SGL_MAX_STORAGE_BUFS;

  SDL_GPUTextureSamplerBinding tsb[SGL_MAX_TEXTURES];
  for (Uint32 i = 0; i < n_tex; ++i)
    tsb[i] = (SDL_GPUTextureSamplerBinding){.texture = g_dummy_tex->tex,
                                            .sampler = g_dummy_tex->smp};
  for (int i = 0; i < b->texture_count; ++i) {
    SgImage *im = (SgImage *)b->textures[i].image;
    if (!b->textures[i].name || !im || !im->tex || !im->smp)
      continue;
    for (int j = 0; j < b->refl->tex_count; ++j) {
      const ShaderTexture *t = &b->refl->texs[j];
      if (t->stage != stage || t->smp_slot < 0 ||
          (Uint32)t->smp_slot >= n_tex ||
          strcmp(t->name, b->textures[i].name) != 0)
        continue;
      tsb[t->smp_slot] = (SDL_GPUTextureSamplerBinding){.texture = im->tex,
                                                        .sampler = im->smp};
    }
  }

  SDL_GPUBuffer *bufs[SGL_MAX_STORAGE_BUFS];
  for (Uint32 i = 0; i < n_buf; ++i)
    bufs[i] = g_dummy_sbuf->gpu;
  for (int i = 0; i < b->storage_buf_count; ++i) {
    SgBuffer *sb = (SgBuffer *)b->storage_bufs[i].buf;
    if (!b->storage_bufs[i].name || !sb || !sb->gpu)
      continue;
    for (int j = 0; j < b->refl->storage_buf_count; ++j) {
      const ShaderStorageBuf *r = &b->refl->storage_bufs[j];
      if (r->stage != stage || !r->readonly || r->slot < 0 ||
          (Uint32)r->slot >= n_buf ||
          strcmp(r->name, b->storage_bufs[i].name) != 0)
        continue;
      bufs[r->slot] = sb->gpu;
    }
  }

  if (stage == SGL_STAGE_VERTEX) {
    if (n_tex > 0)
      SDL_BindGPUVertexSamplers(g_render_pass, 0, tsb, n_tex);
    if (n_buf > 0)
      SDL_BindGPUVertexStorageBuffers(g_render_pass, 0, bufs, n_buf);
  } else {
    if (n_tex > 0)
      SDL_BindGPUFragmentSamplers(g_render_pass, 0, tsb, n_tex);
    if (n_buf > 0)
      SDL_BindGPUFragmentStorageBuffers(g_render_pass, 0, bufs, n_buf);
  }
}

static void sg_apply_bindings(const BindingsDesc *b) {
  if (!g_render_pass)
    return;
  if (b->ibuf) {
    SgBuffer *ib = (SgBuffer *)b->ibuf;
    if (ib && ib->gpu) {
      SDL_BindGPUIndexBuffer(
          g_render_pass,
          &(SDL_GPUBufferBinding){.buffer = ib->gpu, .offset = 0},
          SDL_GPU_INDEXELEMENTSIZE_32BIT);
      g_last_indexed = true;
    } else {
      g_last_indexed = false;
    }
  } else {
    g_last_indexed = false;
  }
  if (b->refl) {
    sg_bind_stage_resources(b, SGL_STAGE_VERTEX);
    sg_bind_stage_resources(b, SGL_STAGE_FRAGMENT);
  }
}

static void sg_apply_uniforms(SglShaderStage stage, int slot, const void *d,
                              size_t b) {
  if (!g_cmd)
    return;
  if (stage == SGL_STAGE_FRAGMENT) {
    SDL_PushGPUFragmentUniformData(g_cmd, (Uint32)slot, d, (Uint32)b);
  } else if (stage == SGL_STAGE_COMPUTE) {
    SDL_PushGPUComputeUniformData(g_cmd, (Uint32)slot, d, (Uint32)b);
  } else {
    SDL_PushGPUVertexUniformData(g_cmd, (Uint32)slot, d, (Uint32)b);
  }
}

static void sg_draw(int base, int count, int instance_count) {
  if (!g_render_pass)
    return;
  Uint32 instances = (Uint32)(instance_count > 0 ? instance_count : 1);
  if (g_last_indexed) {
    SDL_DrawGPUIndexedPrimitives(g_render_pass, (Uint32)count, instances,
                                 (Uint32)base, 0, 0);
  } else {
    SDL_DrawGPUPrimitives(g_render_pass, (Uint32)count, instances, (Uint32)base,
                          0);
  }
}

static void sg_set_scissor(int x, int y, int w, int h) {
  if (!g_render_pass)
    return;
  SDL_SetGPUScissor(g_render_pass, &(SDL_Rect){.x = x, .y = y, .w = w, .h = h});
}

static void sg_dispatch(Process *proc, const ComputeDispatchDesc *d) {
  (void)proc;
  if (!d || !d->pipeline || !d->refl)
    return;
  if (!sg_acquire_command_buffer("sg_dispatch"))
    return;
  SgPipeline *p = (SgPipeline *)d->pipeline;
  if (!p->is_compute || !p->compute_gpu) {
    log_error("sg_dispatch: not a compute pipeline");
    return;
  }
  // Resolve storage buffers into ordered RW / RO arrays per the SDL_GPU
  // layout (set 1 = RW, set 0 = RO). The slot number from reflection is
  // the binding within its set; the current compute binding normally uses
  // one of each.
  SDL_GPUStorageBufferReadWriteBinding rw[SGL_MAX_STORAGE_BUFS] = {0};
  SDL_GPUBuffer *ro[SGL_MAX_STORAGE_BUFS] = {0};
  int n_rw = 0, n_ro = 0;
  for (int i = 0; i < d->n_storage_bufs; ++i) {
    SgBuffer *buf = (SgBuffer *)d->storage_bufs[i].buf;
    if (!buf || !buf->gpu || !d->storage_bufs[i].name)
      continue;
    for (int k = 0; k < d->refl->storage_buf_count; ++k) {
      if (strcmp(d->refl->storage_bufs[k].name, d->storage_bufs[i].name) != 0)
        continue;
      if (d->refl->storage_bufs[k].readonly) {
        int slot = d->refl->storage_bufs[k].slot;
        if (slot >= 0 && slot < SGL_MAX_STORAGE_BUFS) {
          ro[slot] = buf->gpu;
          if (slot + 1 > n_ro)
            n_ro = slot + 1;
        }
      } else {
        int slot = d->refl->storage_bufs[k].slot;
        if (slot >= 0 && slot < SGL_MAX_STORAGE_BUFS) {
          rw[slot].buffer = buf->gpu;
          // The shader may read what earlier dispatches or uploads wrote,
          // so bind the same backing: cycling would swap in one with other
          // content. SDL orders the passes within the command buffer.
          rw[slot].cycle = false;
          if (slot + 1 > n_rw)
            n_rw = slot + 1;
        }
      }
      break;
    }
  }
  SDL_GPUStorageTextureReadWriteBinding rw_tex[SGL_MAX_STORAGE_TEXTURES] = {0};
  SDL_GPUTexture *ro_tex[SGL_MAX_STORAGE_TEXTURES] = {0};
  int n_rw_tex = 0, n_ro_tex = 0;
  for (int i = 0; i < d->n_storage_textures; ++i) {
    SgImage *img = (SgImage *)d->storage_textures[i].image;
    if (!img || !img->tex || !d->storage_textures[i].name)
      continue;
    for (int k = 0; k < d->refl->storage_tex_count; ++k) {
      if (strcmp(d->refl->storage_texs[k].name, d->storage_textures[i].name) !=
          0)
        continue;
      int slot = d->refl->storage_texs[k].slot;
      if (slot < 0 || slot >= SGL_MAX_STORAGE_TEXTURES)
        break;
      if (d->refl->storage_texs[k].readonly) {
        ro_tex[slot] = img->tex;
        if (slot + 1 > n_ro_tex)
          n_ro_tex = slot + 1;
      } else {
        rw_tex[slot].texture = img->tex;
        rw_tex[slot].mip_level = 0;
        rw_tex[slot].layer = 0;
        // Same as the buffers: keep texels this dispatch does not write.
        rw_tex[slot].cycle = false;
        if (slot + 1 > n_rw_tex)
          n_rw_tex = slot + 1;
      }
      break;
    }
  }
  SDL_GPUComputePass *cp = SDL_BeginGPUComputePass(
      g_cmd, rw_tex, (Uint32)n_rw_tex, rw, (Uint32)n_rw);
  if (!cp) {
    log_error("sg_dispatch: SDL_BeginGPUComputePass failed: %s",
              SDL_GetError());
    return;
  }
  SDL_BindGPUComputePipeline(cp, p->compute_gpu);
  if (d->texture_count > 0) {
    SDL_GPUTextureSamplerBinding tsb[SGL_MAX_TEXTURES] = {0};
    int max_slot = -1;
    for (int i = 0; i < d->texture_count; ++i) {
      SgImage *img = (SgImage *)d->textures[i].image;
      if (!img || !img->tex || !img->smp || !d->textures[i].name)
        continue;
      for (int k = 0; k < d->refl->tex_count; ++k) {
        if (strcmp(d->refl->texs[k].name, d->textures[i].name) != 0)
          continue;
        int slot = d->refl->texs[k].smp_slot;
        if (slot >= 0 && slot < SGL_MAX_TEXTURES) {
          tsb[slot].texture = img->tex;
          tsb[slot].sampler = img->smp;
          if (slot > max_slot)
            max_slot = slot;
        }
        break;
      }
    }
    if (max_slot >= 0) {
      SDL_BindGPUComputeSamplers(cp, 0, tsb, (Uint32)(max_slot + 1));
    }
  }
  if (n_ro_tex > 0) {
    SDL_BindGPUComputeStorageTextures(cp, 0, ro_tex, (Uint32)n_ro_tex);
  }
  if (n_ro > 0) {
    SDL_BindGPUComputeStorageBuffers(cp, 0, ro, (Uint32)n_ro);
  }
  for (int i = 0; i < d->uniform_count; ++i) {
    if (d->uniforms[i].slot >= 0 && d->uniforms[i].data &&
        d->uniforms[i].bytes > 0) {
      SDL_PushGPUComputeUniformData(g_cmd, (Uint32)d->uniforms[i].slot,
                                    d->uniforms[i].data,
                                    (Uint32)d->uniforms[i].bytes);
    }
  }
  SDL_DispatchGPUCompute(cp, (Uint32)d->groups_x, (Uint32)d->groups_y,
                         (Uint32)d->groups_z);
  SDL_EndGPUComputePass(cp);
}

// A readback is a download recorded into the frame command buffer when it is
// requested, so it sees exactly the work recorded before it. That command
// buffer holds the swapchain texture and submitting it presents, so it is
// never submitted early: the download completes with the frame's submit
// (end_frame or capture). The submit takes a fence that the frame's
// readbacks share; poll checks it and only blocks when asked to wait.
typedef enum SgReadbackState {
  SG_READBACK_RECORDED,  // in the frame command buffer, not submitted yet
  SG_READBACK_SUBMITTED, // fence holds the frame's submit
  SG_READBACK_READY,
  SG_READBACK_FAILED,
} SgReadbackState;

typedef struct SgFrameFence {
  SDL_GPUFence *fence;
  int refs; // readbacks of that frame not yet resolved or destroyed
} SgFrameFence;

typedef struct SgReadbackRequest {
  SgReadbackState state;
  SDL_GPUTransferBuffer *tb;
  Uint32 tb_bytes;
  int w, h;
  SglPixelFormat src_fmt;
  SgFrameFence *fence; // while SUBMITTED
  ReadbackResult rb;
  struct SgReadbackRequest *next; // in g_frame_readbacks while RECORDED
} SgReadbackRequest;

// Readbacks recorded into the current frame command buffer.
static SgReadbackRequest *g_frame_readbacks = NULL;

static void sg_readback_release_tb(SgReadbackRequest *req) {
  if (!req->tb)
    return;
  SDL_ReleaseGPUTransferBuffer(g_device, req->tb);
  gpu_stats_destroy(GPU_STAT_TRANSFER_BUFFER, req->tb_bytes);
  req->tb = NULL;
}

static void sg_frame_fence_unref(SgFrameFence *f) {
  if (!f || --f->refs > 0)
    return;
  SDL_ReleaseGPUFence(g_device, f->fence);
  gpu_stats_destroy(GPU_STAT_FENCE, 0);
  free(f);
}

// The fences of the last frames. begin_frame waits on the oldest, so that the
// CPU stays at most SG_FRAMES_IN_FLIGHT frames ahead of the GPU: without a
// window no swapchain holds it back.
#define SG_FRAMES_IN_FLIGHT 2
static SgFrameFence *g_frame_fences[SG_FRAMES_IN_FLIGHT];
static int g_frame_fence_slot;

static void sg_wait_frames_in_flight(void) {
  SgFrameFence *f = g_frame_fences[g_frame_fence_slot];
  if (!f)
    return;
  if (!SDL_WaitForGPUFences(g_device, true, &f->fence, 1))
    log_error("sg_begin_frame: SDL_WaitForGPUFences failed: %s",
              SDL_GetError());
  sg_frame_fence_unref(f);
  g_frame_fences[g_frame_fence_slot] = NULL;
}

static void sg_release_frame_fences(void) {
  for (int i = 0; i < SG_FRAMES_IN_FLIGHT; ++i) {
    sg_frame_fence_unref(g_frame_fences[i]);
    g_frame_fences[i] = NULL;
  }
}

static void sg_readback_release_fence(SgReadbackRequest *req) {
  sg_frame_fence_unref(req->fence);
  req->fence = NULL;
}

// Copies a completed download out of its transfer buffer as RGBA8.
static bool sg_readback_resolve(SgReadbackRequest *req) {
  SDL_GPUDevice *dev = g_device;
  Uint32 dst_stride = (Uint32)req->w * 4;
  Uint32 dst_bytes = dst_stride * (Uint32)req->h;
  void *src = SDL_MapGPUTransferBuffer(dev, req->tb, false);
  if (!src) {
    log_error("sg_readback: SDL_MapGPUTransferBuffer failed: %s",
              SDL_GetError());
    return false;
  }
  uint8_t *rgba = (uint8_t *)malloc(dst_bytes);
  if (!rgba) {
    log_error("sg_readback: out of memory (%u bytes)", dst_bytes);
    SDL_UnmapGPUTransferBuffer(dev, req->tb);
    return false;
  }
  pixel_format_to_rgba8(req->src_fmt, (const uint8_t *)src,
                        (size_t)req->w *
                            pixel_format_readback_bytes(req->src_fmt),
                        req->w, req->h, rgba);
  SDL_UnmapGPUTransferBuffer(dev, req->tb);
  req->rb = (ReadbackResult){
      .w = req->w,
      .h = req->h,
      .stride = (int)dst_stride,
      .fmt = SGL_PF_RGBA8,
      .data = rgba,
      .data_bytes = dst_bytes,
  };
  return true;
}

static void sg_readback_finish(SgReadbackRequest *req, bool ok) {
  req->state =
      ok && sg_readback_resolve(req) ? SG_READBACK_READY : SG_READBACK_FAILED;
  sg_readback_release_tb(req);
  sg_readback_release_fence(req);
}

// Submits the uploads and then the frame command buffer, which presents the
// swapchain texture it holds (if any). The readbacks recorded into it get its
// fence; with `wait` set, the GPU is waited for and they are resolved right
// away. The submit at the end of a frame keeps its fence for
// sg_wait_frames_in_flight.
static bool sg_submit_frame(bool wait, bool end_of_frame) {
  sg_submit_uploads();
  SDL_GPUCommandBuffer *cmd = g_cmd;
  g_cmd = NULL;
  bool ok = true;
  SgFrameFence *frame_fence = NULL;
  if (cmd && (wait || end_of_frame || g_frame_readbacks)) {
    SDL_GPUFence *fence = SDL_SubmitGPUCommandBufferAndAcquireFence(cmd);
    if (!fence) {
      log_error("sg_submit_frame: SubmitAndAcquireFence failed: %s",
                SDL_GetError());
      ok = false;
    } else {
      gpu_stats_create(GPU_STAT_FENCE, 0);
      frame_fence = (SgFrameFence *)calloc(1, sizeof(SgFrameFence));
      if (!frame_fence) {
        SDL_ReleaseGPUFence(g_device, fence);
        gpu_stats_destroy(GPU_STAT_FENCE, 0);
        ok = false;
      } else {
        frame_fence->fence = fence;
        frame_fence->refs = 1; // this function's, dropped below
      }
    }
    if (ok && wait &&
        !SDL_WaitForGPUFences(g_device, true, &frame_fence->fence, 1)) {
      log_error("sg_submit_frame: SDL_WaitForGPUFences failed: %s",
                SDL_GetError());
      ok = false;
    }
  } else if (cmd && !SDL_SubmitGPUCommandBuffer(cmd)) {
    log_error("SDL_SubmitGPUCommandBuffer failed: %s", SDL_GetError());
    ok = false;
  }
  if (ok && frame_fence && end_of_frame && !wait) {
    frame_fence->refs++;
    g_frame_fences[g_frame_fence_slot] = frame_fence;
    g_frame_fence_slot = (g_frame_fence_slot + 1) % SG_FRAMES_IN_FLIGHT;
  }
  while (g_frame_readbacks) {
    SgReadbackRequest *req = g_frame_readbacks;
    g_frame_readbacks = req->next;
    req->next = NULL;
    if (ok && !wait) {
      req->state = SG_READBACK_SUBMITTED;
      req->fence = frame_fence;
      frame_fence->refs++;
    } else {
      sg_readback_finish(req, ok);
    }
  }
  sg_frame_fence_unref(frame_fence);
  return ok;
}

static bool sg_request_readback_image(Process *proc, BackendImage image, int w,
                                      int h, SglPixelFormat src_fmt,
                                      BackendReadback *out) {
  if (!out)
    return false;
  *out = 0;
  SgImage *im = (SgImage *)image;
  if (!proc || !g_device || !im || !im->tex || w <= 0 || h <= 0)
    return false;
  int bpp = pixel_format_readback_bytes(src_fmt);
  if (bpp == 0) {
    log_error("sg_request_readback_image: unsupported format %d", (int)src_fmt);
    return false;
  }
  SgReadbackRequest *req =
      (SgReadbackRequest *)calloc(1, sizeof(SgReadbackRequest));
  if (!req)
    return false;
  req->w = w;
  req->h = h;
  req->src_fmt = src_fmt;
  req->tb_bytes = (Uint32)w * (Uint32)bpp * (Uint32)h;
  req->tb = SDL_CreateGPUTransferBuffer(
      g_device, &(SDL_GPUTransferBufferCreateInfo){
                    .usage = SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD,
                    .size = req->tb_bytes,
                });
  if (!req->tb) {
    log_error("sg_request_readback_image: SDL_CreateGPUTransferBuffer failed: "
              "%s",
              SDL_GetError());
    free(req);
    return false;
  }
  gpu_stats_create(GPU_STAT_TRANSFER_BUFFER, req->tb_bytes);
  // Outside a frame no frame submit follows, so the readback
  // gets its own command buffer, submitted and waited for right away.
  bool outside_frame = g_cmd == NULL;
  if (!sg_acquire_command_buffer("sg_request_readback_image")) {
    sg_readback_release_tb(req);
    free(req);
    return false;
  }
  SDL_GPUCopyPass *cp = SDL_BeginGPUCopyPass(g_cmd);
  if (!cp) {
    log_error("sg_request_readback_image: SDL_BeginGPUCopyPass failed: %s",
              SDL_GetError());
    if (outside_frame)
      (void)sg_submit_frame(false, false);
    sg_readback_release_tb(req);
    free(req);
    return false;
  }
  SDL_DownloadFromGPUTexture(cp,
                             &(SDL_GPUTextureRegion){
                                 .texture = im->tex,
                                 .w = (Uint32)w,
                                 .h = (Uint32)h,
                                 .d = 1,
                             },
                             &(SDL_GPUTextureTransferInfo){
                                 .transfer_buffer = req->tb,
                                 .offset = 0,
                                 .pixels_per_row = (Uint32)w,
                                 .rows_per_layer = (Uint32)h,
                             });
  SDL_EndGPUCopyPass(cp);
  req->state = SG_READBACK_RECORDED;
  req->next = g_frame_readbacks;
  g_frame_readbacks = req;
  if (outside_frame)
    (void)sg_submit_frame(true, false);
  *out = (BackendReadback)req;
  return true;
}

static ReadbackPollStatus sg_poll_readback(BackendReadback h, bool wait,
                                           ReadbackResult *out) {
  if (!h || !out)
    return READBACK_POLL_ERROR;
  SgReadbackRequest *req = (SgReadbackRequest *)h;
  if (req->state == SG_READBACK_SUBMITTED) {
    SDL_GPUDevice *dev = g_device;
    if (!SDL_QueryGPUFence(dev, req->fence->fence)) {
      if (!wait)
        return READBACK_POLL_PENDING;
      if (!SDL_WaitForGPUFences(dev, true, &req->fence->fence, 1)) {
        log_error("sg_poll_readback: SDL_WaitForGPUFences failed: %s",
                  SDL_GetError());
        sg_readback_finish(req, false);
        return READBACK_POLL_ERROR;
      }
    }
    sg_readback_finish(req, true);
  }
  switch (req->state) {
  case SG_READBACK_RECORDED:
    return READBACK_POLL_PENDING;
  case SG_READBACK_READY:
    *out = req->rb;
    memset(&req->rb, 0, sizeof(req->rb));
    return READBACK_POLL_READY;
  default:
    return READBACK_POLL_ERROR;
  }
}

static void sg_destroy_readback(BackendReadback h) {
  if (!h)
    return;
  SgReadbackRequest *req = (SgReadbackRequest *)h;
  for (SgReadbackRequest **p = &g_frame_readbacks; *p; p = &(*p)->next) {
    if (*p == req) {
      *p = req->next;
      break;
    }
  }
  sg_readback_release_tb(req);
  sg_readback_release_fence(req);
  if (req->rb.data)
    free(req->rb.data);
  free(req);
}

const RenderBackend g_backend_sdlgpu = {
    .name = "sdlgpu",
    .init = sg_init,
    .shutdown = sg_shutdown,
    .begin_frame = sg_begin_frame,
    .end_frame = sg_end_frame,
    .make_buffer = sg_make_buffer,
    .make_image = sg_make_image,
    .make_shader = sg_make_shader,
    .make_pipeline = sg_make_pipeline,
    .destroy_buffer = sg_destroy_buffer,
    .destroy_image = sg_destroy_image,
    .destroy_shader = sg_destroy_shader,
    .destroy_pipeline = sg_destroy_pipeline,
    .update_buffer = sg_update_buffer,
    .frame_buffer = sg_frame_buffer,
    .update_image = sg_update_image,
    .begin_pass = sg_begin_pass,
    .end_pass = sg_end_pass,
    .apply_pipeline = sg_apply_pipeline,
    .apply_bindings = sg_apply_bindings,
    .apply_uniforms = sg_apply_uniforms,
    .draw = sg_draw,
    .set_scissor = sg_set_scissor,
    .dispatch = sg_dispatch,
    .request_readback_image = sg_request_readback_image,
    .poll_readback = sg_poll_readback,
    .destroy_readback = sg_destroy_readback,
    .main_format = SGL_PF_RGBA8,
    .binds_whole_buffers = true,
};
