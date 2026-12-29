// Vulkan backend (Windows / Linux / Android).
// Default on Linux; on Windows, select it with --backend vulkan /
// App.Config(new ConfigOpts { Backend = "vulkan" }).
// A Vulkan ICD chosen with the backend (vulkan:lavapipe) is the only driver the
// loader sees (backend_choice_set_vk_drivers), so the device picked below is
// one of the ICD's.
//
// Implements the RenderBackend vtable directly on Vulkan 1.3 — the
// counterpart of backend_d3d12.cpp, same design:
//
//   * A Vulkan 1.1 device (Meta Quest 2 and other Android devices) works too
//     when it has the KHR extensions that 1.2 / 1.3 made core:
//     synchronization2 and timeline_semaphore. Their commands are loaded
//     from the device under the core or KHR name, and the code calls them by
//     the core name (the vkb_* pointers below).
//   * Passes are drawn with dynamic rendering if the device supports it.
//     On devices without it (Adreno 650 on Quest 2), draw with a VkRenderPass
//     per combination of attachment formats and a VkFramebuffer created each
//     time a pass begins. Pipelines are created with the VkRenderPass for the
//     same format combination and are also compatible with VkRenderPasses that
//     differ in load op. --vulkan-render-pass draws this way on any device, as
//     the test cs.TestDrawStates.parts does.
//
//   * Single graphics queue, kFramesInFlight = 2. One command buffer is open
//     from begin_frame to end_frame; passes, copies and compute all record
//     into it. In-order execution on the one queue reproduces the SDL_GPU
//     "cycle" semantics for mid-frame buffer updates: draws recorded before
//     an update read the old contents.
//   * Uniforms are suballocated from a per-frame host-visible upload arena
//     and bound through per-draw descriptor sets. Each frame slot allocates
//     sets from a list of pools that grows on demand; begin_frame resets them
//     and releases the pools the slot's previous frame left unused.
//   * The pipelines of a shader that can be edited (ShaderDesc.is_live) are
//     linked from four parts, the pipeline libraries of
//     VK_EXT_graphics_pipeline_library: the vertex input, the vertex shader,
//     the fragment shader, and the output. Pipelines share the parts that they
//     have in common, so an edit compiles the stage that changed once and links
//     the rest, however many pipelines use it.
//     The driver cannot optimize across the parts, and what they draw takes the
//     GPU a little longer. So all other pipelines are compiled whole.
//   * Descriptor set layouts are built per shader from ShaderReflection.
//     The SPIR-V is the SHADER_TARGET_SDLGPU output, so spirv_binding in
//     spirv_layout.h decides the set and binding of each resource.
//   * Image layouts are tracked per image and transitioned lazily. Barriers
//     and copies requested inside a pass suspend dynamic rendering and
//     resume it with LOAD ops (D3D12 allows these mid-pass, Vulkan doesn't).
//   * D3D-style clip conventions via negative viewport height; front face
//     stays clockwise to match the d3d12 backend.
//   * The main pass draws into the process's main image. With a window,
//     end_frame acquires a swapchain image, blits the main image to its place
//     there (process_main_rect) and presents it. Around that place the window
//     is black. Without a window (--headless) there is no surface or
//     swapchain.
//     The system can take the surface of a window away (a phone does when the
//     game goes to the background). Nothing is presented then until the window
//     has one again.
#include "app.h"
#include "backend.h"
#include "gpu_stats.h"
#include "gpu_time.h"
#include "log.h"
#include "memory_blocks.h"
#include "pixel_format.h"
#include "spirv_layout.h"
#if defined(LUB_HAS_OPENXR)
#include "xr.h"
#endif

#include <SDL3/SDL.h>
#include <SDL3/SDL_vulkan.h>
#include <vulkan/vulkan.h>

#include <limits.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

// Commands of Vulkan 1.2 / 1.3 that a 1.1 device has as KHR extensions.
// vkb_load_device_commands fills them after the device is created, and the
// rest of this file calls them by their core names.
static PFN_vkCmdBeginRendering vkb_CmdBeginRendering;
static PFN_vkCmdEndRendering vkb_CmdEndRendering;
static PFN_vkCmdPipelineBarrier2 vkb_CmdPipelineBarrier2;
static PFN_vkQueueSubmit2 vkb_QueueSubmit2;
static PFN_vkGetSemaphoreCounterValue vkb_GetSemaphoreCounterValue;
static PFN_vkWaitSemaphores vkb_WaitSemaphores;
#define vkCmdBeginRendering vkb_CmdBeginRendering
#define vkCmdEndRendering vkb_CmdEndRendering
#define vkCmdPipelineBarrier2 vkb_CmdPipelineBarrier2
#define vkQueueSubmit2 vkb_QueueSubmit2
#define vkGetSemaphoreCounterValue vkb_GetSemaphoreCounterValue
#define vkWaitSemaphores vkb_WaitSemaphores

#define KFRAMES_IN_FLIGHT 2
#define KMAX_SWAPCHAIN_IMAGES 8
#define KMAX_RENDER_PASSES 64
#define KARENA_CHUNK_CAP 32
#define KARENA_BASE_CHUNK (4 * 1024 * 1024)
#define KDESC_POOL_SETS 4096
#define KSET_MAX_BINDINGS 16
#define KSET_CACHE_MIN 256 // Power of 2
// How long end_frame waits for a swapchain image. Longer than any refresh
// interval, so FIFO pacing never hits it; a compositor that stops returning
// images (window not shown, display off) then costs one wait per frame instead
// of stalling the main loop, which keeps processing events such as quit.
#define KACQUIRE_TIMEOUT_NS 100000000ull

// --- device memory ----------------------------------------------------------
// vkAllocateMemory takes long, and a device promises no more than 4096 of them
// (maxMemoryAllocationCount). So buffers and images get parts of blocks, except
// large ones and those that the driver wants to have memory of their own.
#define KMEM_BLOCK_MIN ((VkDeviceSize)8 * 1024 * 1024)
#define KMEM_BLOCK_MAX ((VkDeviceSize)64 * 1024 * 1024)
#define KMEM_PART_MAX (KMEM_BLOCK_MAX / 4)

typedef struct VkbMemoryBlock {
  MemoryBlock parts; // First: the pool holds a pointer to it
  VkDeviceMemory mem;
  uint8_t *map;
} VkbMemoryBlock;

typedef struct VkbMemory {
  VkDeviceMemory mem;
  VkDeviceSize offset, size;
  uint8_t *map;          // The bytes, if they were asked for as HOST_VISIBLE
  VkbMemoryBlock *block; // NULL: all of mem belongs to it
  MemoryPool *pool;      // Of block
} VkbMemory;

// An image has to keep bufferImageGranularity away from a buffer in the same
// memory. With blocks of their own they never meet.
typedef enum VkbMemoryUse {
  VKB_MEMORY_BUFFERS,
  VKB_MEMORY_IMAGES,
  VKB_MEMORY_USES,
} VkbMemoryUse;

// --- upload arena -----------------------------------------------------------
// Per-frame transient upload memory (uniforms, buffer/texture updates).
// Chunked linear allocator over host-visible buffers; reset when the frame
// slot's timeline value has passed. Chunks the slot's previous frame did not
// use are released on reset so a one-off spike doesn't pin memory forever.
typedef struct VkbBuffer {
  VkBuffer buf;
  uint64_t gen;
  VkbMemory mem;
  size_t bytes;
  SglBufferType type;
} VkbBuffer;

typedef struct ArenaChunk {
  VkBuffer buf;
  uint64_t gen;
  VkbMemory mem;
  size_t cap, off;
  VkbBuffer whole; // What frame_buffer ranges point to
} ArenaChunk;

typedef struct Arena {
  ArenaChunk chunks[KARENA_CHUNK_CAP];
  int count;
} Arena;

typedef struct UploadAlloc {
  VkBuffer buf;
  uint64_t gen;
  size_t offset;
  uint8_t *cpu;
  VkbBuffer *whole;
} UploadAlloc;

// Map of sets allocated from the frame slot's descriptor pool.
// It is emptied together with the slot's pool on reset, so sets are reused only
// within a single frame. ids are the per-binding object generation and range;
// the Id of a resource cannot be the key because it does not change when the
// object is recreated.
typedef struct SetCacheEntry {
  VkDescriptorSet set; // VK_NULL_HANDLE = empty
  VkDescriptorSetLayout dsl;
  int n;
  uint64_t ids[KSET_MAX_BINDINGS * 2];
} SetCacheEntry;

// --- per-frame context -------------------------------------------------------
typedef struct FrameCtx {
  VkCommandPool pool;
  VkCommandBuffer cmd;
  uint64_t fence_value; // timeline value that retires this slot
  VkSemaphore acquire_sem;
  Arena arena;
  VkDescriptorPool *desc_pools;
  int desc_pool_count, desc_pool_cap;
  int desc_pool_cur;
  SetCacheEntry *set_cache; // open addressing
  size_t set_cache_cap, set_cache_count;
  // GPU timestamps (gpu_time.h): this slot's frame, the count of written
  // indices and their marks, and whether the queries were reset at the start of
  // the frame
  uint64_t ts_frame;
  uint32_t ts_count;
  uint8_t ts_written[GPU_TIME_STAMPS];
  bool ts_reset;
} FrameCtx;

// --- resource wrappers -------------------------------------------------------
typedef struct VkbImage {
  VkImage img;
  uint64_t gen;
  VkbMemory mem;
  VkImageView view;        // sampled/storage view (depth: DEPTH aspect only)
  VkImageView attach_view; // attachment view (full aspect); color: == view
  VkSampler sampler;
  int w, h;
  SglPixelFormat fmt;
  VkFormat vkfmt;
  SglFilter filter;
  SglWrap wrap;
  bool render_target;
  bool storage;
  bool is_depth;
  VkImageLayout layout;
} VkbImage;

// Descriptor set layout contents mirrored for write-time iteration.
typedef struct SetBindingInfo {
  int binding;
  VkDescriptorType type;
  // The format the shader declared for each STORAGE_IMAGE (an empty slot is
  // filled with a placeholder image of this format)
  SglPixelFormat storage_fmt;
} SetBindingInfo;

typedef struct SetInfo {
  int count;
  SetBindingInfo b[KSET_MAX_BINDINGS];
} SetInfo;

// What a graphics pipeline is made of besides its shaders, sorted by the part
// that takes it in. All of it is 4 bytes wide, so there is no padding and
// memcmp compares it.
typedef struct PipelineState {
  struct {
    VkPrimitiveTopology topology;
  } input;
  struct {
    VkCullModeFlags cull;
  } vertex;
  struct {
    VkBool32 depth_test, depth_write;
    VkCompareOp depth_compare;
  } fragment;
  struct {
    uint32_t n_colors;
    VkFormat colors[SGL_MAX_COLOR_TARGETS];
    VkFormat depth;                            // VK_FORMAT_UNDEFINED: none
    VkPipelineColorBlendAttachmentState blend; // the same for every color
  } output;
} PipelineState;

// One part of pipelines, a pipeline library
typedef struct VkbPart {
  VkGraphicsPipelineLibraryFlagBitsEXT kind;
  PipelineState state; // what this kind takes in, and 0 for the rest
  VkPipeline pipe;
  struct VkbPart *next;
} VkbPart;

// The vertex or the fragment shader that live shaders have in common, with the
// parts made of it
typedef struct VkbStage {
  int shaders; // how many have it. It goes with the last one
  uint32_t *code;
  size_t bytes;
  SetInfo sets[4];         // empty where the sets are those of the other stage
  VkPipelineLayout layout; // of the parts
  VkbPart *parts;
  struct VkbStage *next;
} VkbStage;

typedef struct VkbShader {
  ShaderReflection refl;
  VkShaderModule vs, fs, cs;
  VkDescriptorSetLayout dsl[4];
  SetInfo sets[4];
  int n_sets; // 4 graphics, 3 compute
  VkPipelineLayout layout;
  // What its pipelines are linked from. NULL: they are compiled whole
  VkbStage *vertex, *fragment;
  VkPipeline compute_pipe; // compute collapses shader+pipeline
} VkbShader;

typedef struct VkbPipeline {
  VkPipeline pipe;
  VkPipeline compute_pipe;      // weak, owned by VkbShader
  VkPipelineLayout layout;      // weak, owned by VkbShader
  VkDescriptorSetLayout dsl[4]; // weak, owned by VkbShader
  SetInfo sets[4];
  int n_sets;
  ShaderReflection refl;
  bool is_compute;
} VkbPipeline;

// Render pass for the path that draws with VkRenderPass.
// Keyed by attachment formats and load ops; if depth is VK_FORMAT_UNDEFINED,
// there is no depth attachment.
typedef struct RenderPassEntry {
  int n_colors;
  VkFormat colors[SGL_MAX_COLOR_TARGETS];
  VkFormat depth;
  VkAttachmentLoadOp load;
  VkRenderPass pass;
} RenderPassEntry;

// --- global state ------------------------------------------------------------
typedef struct VkbState {
  Process *proc;
  VkInstance instance;
  VkDebugUtilsMessengerEXT messenger;
  VkSurfaceKHR surface;
  bool xr;
  VkbImage *xr_depth[2];
  VkPhysicalDevice phys;
  uint32_t api;               // the device's Vulkan version
  bool dynamic_rendering;     // If false, passes are drawn with VkRenderPass
  bool pipeline_parts;        // Live shaders get their pipelines in parts
  const char *device_exts[8]; // extensions vkb_init enables on the device
  uint32_t n_device_exts;
  // Vertex and fragment shaders can write to storage
  // (vertexPipelineStoresAndAtomics and fragmentStoresAndAtomics are enabled)
  bool vertex_stores;
  bool fragment_stores;
  VkDevice device;
  MemoryPool memory[VK_MAX_MEMORY_TYPES][VKB_MEMORY_USES];
  VkQueue queue;
  uint32_t qfam;
  VkDeviceSize ub_align;
  VkDeviceSize sb_align;
  uint64_t last_gen; // Advanced each time an object is created

  VkSemaphore timeline;
  uint64_t fence_next;
  uint64_t last_submit_value;

  // GPU timestamp queries (GPU_TIME_STAMPS per slot). NULL if the queue has no
  // timestamps
  VkQueryPool ts_pool;
  double ts_period; // ns / tick
  uint64_t ts_mask; // Valid bits

  FrameCtx frames[KFRAMES_IN_FLIGHT];
  int slot;

  // The window's swapchain (none without a window, or with XR). XR uses
  // sc_format and sw_w / sw_h for its eye images.
  VkSwapchainKHR swapchain;
  VkFormat sc_format;
  VkImage sc_images[KMAX_SWAPCHAIN_IMAGES];
  VkSemaphore render_done_sems[KMAX_SWAPCHAIN_IMAGES];
  uint32_t sc_count;
  uint32_t bb_index;
  int sw_w, sw_h;
  // The picture that fills the window (process_picture_size), and where in it
  // the main image begins (process_main_rect)
  int picture_w, picture_h;
  int main_x, main_y;
  bool need_recreate;
  bool surface_lost;
  // The system turns the pictures on their way to the screen, as on a phone
  // that is held sideways
  bool sc_turned;

  // What SGL_PF_DEPTH24_STENCIL8 maps to on this device.
  VkFormat depth24_fmt;

  VkCommandPool oneshot_pool;

  bool recording;
  // A swapchain image was acquired for this frame's present
  bool have_acquired;
  bool acquire_waited;

  // Current pass state (for suspend/resume around mid-pass barriers/copies).
  bool in_pass;
  bool pass_suspended;
  int pass_w, pass_h;
  int pass_n_colors;
  VkRenderingAttachmentInfo pass_colors[SGL_MAX_COLOR_TARGETS];
  VkRenderingAttachmentInfo pass_depth;
  bool pass_has_depth;
  VkFormat pass_color_fmts[SGL_MAX_COLOR_TARGETS];
  VkFormat pass_depth_fmt;
  VkbImage *pass_targets[SGL_MAX_COLOR_TARGETS]; // Offscreen color targets
  int pass_n_targets;

  RenderPassEntry render_passes[KMAX_RENDER_PASSES];
  int n_render_passes;

  VkbStage *stages; // of the live shaders
  // The inputs and the outputs. An edit of a shader makes no new ones, so they
  // stay until the end.
  VkbPart *parts;

  // Dummy resources for unbound descriptor slots (parity with the d3d12
  // backend's null SRV/UAV writes; Vulkan descriptors can't be null).
  VkbImage *dummy_tex; // 1x1 white, SHADER_READ_ONLY
  // A 1x1 image in GENERAL for each format that can be a storage texture
  // (SGL_PF_RGBA8 to SGL_PF_RGBA32F). An image in a format other than the one
  // the shader declared reads and writes undefined values (the validation layer
  // warns too). NULL for a format the device cannot use as storage.
  VkbImage *dummy_storage[SGL_PF_RGBA32F + 1];
  VkbBuffer *dummy_ubuf;
  VkbBuffer *dummy_sbuf;
} VkbState;

static VkbState g;

// Draw-state globals.
static VkbPipeline *g_current_pip = NULL;
static bool g_last_indexed = false;
// Last uniform per stage (0=vertex 1=fragment) and slot.
// Like the d3d12 root CBV, it persists across draws and is rebound with a
// dynamic offset when dirty.
typedef struct UniformSlot {
  VkBuffer buf;
  uint64_t gen;
  VkDeviceSize off;
  size_t bytes;
  bool set;
  bool failed; // the last upload failed; draws that read it are skipped
               // until it uploads again or the pipeline changes
} UniformSlot;
static UniformSlot g_uniforms[2][SGL_MAX_UNIFORM_BLOCKS];
static bool g_uniforms_dirty[2] = {true, true};
// False when the current draw's descriptor sets could not be allocated;
// vkb_draw then skips it rather than read the previous draw's (a failed
// uniform upload is UniformSlot.failed).
static bool g_bindings_ok = true;
// State already bound on the command buffer being recorded, kept to avoid
// binding the same thing again.
static struct {
  VkPipeline pipe;
  VkPipelineLayout layout;
  VkDescriptorSet sets[4];
  uint32_t offsets[4][SGL_MAX_UNIFORM_BLOCKS];
} g_bound;
// Draws and dispatches skipped this frame because their descriptor sets or
// uniforms could not be allocated, and the last Vulkan error behind it;
// vkb_end_frame logs one line for a frame that skipped any.
static int g_skipped_draws, g_skipped_dispatches;
static VkResult g_desc_error = VK_SUCCESS;

static void vkb_drain_zombies(void);
static void vkb_pass_resume(void);
static void vkb_set_cache_reset(FrameCtx *f);

// --- small helpers
// ------------------------------------------------------------

static bool sgl_is_depth_fmt(SglPixelFormat fmt) {
  return fmt == SGL_PF_DEPTH16 || fmt == SGL_PF_DEPTH24_STENCIL8 ||
         fmt == SGL_PF_DEPTH32F;
}

static VkFormat vkb_format(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_R8:
    return VK_FORMAT_R8_UNORM;
  case SGL_PF_RG8:
    return VK_FORMAT_R8G8_UNORM;
  case SGL_PF_R16F:
    return VK_FORMAT_R16_SFLOAT;
  case SGL_PF_RG16F:
    return VK_FORMAT_R16G16_SFLOAT;
  case SGL_PF_R32F:
    return VK_FORMAT_R32_SFLOAT;
  case SGL_PF_RGBA16F:
    return VK_FORMAT_R16G16B16A16_SFLOAT;
  case SGL_PF_RGBA32F:
    return VK_FORMAT_R32G32B32A32_SFLOAT;
  case SGL_PF_DEPTH16:
    return VK_FORMAT_D16_UNORM;
  case SGL_PF_DEPTH32F:
    return VK_FORMAT_D32_SFLOAT;
  case SGL_PF_DEPTH24_STENCIL8:
    return g.depth24_fmt; // D24S8 or D32S8, whichever the device supports
  case SGL_PF_BGRA8:
    return VK_FORMAT_B8G8R8A8_UNORM;
  case SGL_PF_RGBA8:
  default:
    return VK_FORMAT_R8G8B8A8_UNORM;
  }
}

static VkImageAspectFlags vkb_aspect(VkFormat fmt, bool sampled_view) {
  switch (fmt) {
  case VK_FORMAT_D16_UNORM:
  case VK_FORMAT_D32_SFLOAT:
    return VK_IMAGE_ASPECT_DEPTH_BIT;
  case VK_FORMAT_D24_UNORM_S8_UINT:
  case VK_FORMAT_D32_SFLOAT_S8_UINT:
    return sampled_view
               ? VK_IMAGE_ASPECT_DEPTH_BIT
               : (VK_IMAGE_ASPECT_DEPTH_BIT | VK_IMAGE_ASPECT_STENCIL_BIT);
  default:
    return VK_IMAGE_ASPECT_COLOR_BIT;
  }
}

static bool vkb_find_mem_type(uint32_t type_bits, VkMemoryPropertyFlags props,
                              uint32_t *out) {
  VkPhysicalDeviceMemoryProperties mp;
  vkGetPhysicalDeviceMemoryProperties(g.phys, &mp);
  for (uint32_t i = 0; i < mp.memoryTypeCount; ++i) {
    if ((type_bits & (1u << i)) &&
        (mp.memoryTypes[i].propertyFlags & props) == props) {
      *out = i;
      return true;
    }
  }
  return false;
}

static bool vkb_map(VkDeviceMemory mem, uint8_t **out) {
  return vkMapMemory(g.device, mem, 0, VK_WHOLE_SIZE, 0, (void **)out) ==
         VK_SUCCESS;
}

static VkDeviceMemory vkb_allocate(VkDeviceSize bytes, uint32_t type,
                                   const void *next) {
  VkMemoryAllocateInfo ai = {
      .sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
      .pNext = next,
      .allocationSize = bytes,
      .memoryTypeIndex = type,
  };
  VkDeviceMemory mem;
  if (vkAllocateMemory(g.device, &ai, NULL, &mem) != VK_SUCCESS)
    return VK_NULL_HANDLE;
  gpu_stats_create(GPU_STAT_MEMORY, bytes);
  return mem;
}

// Also unmaps it.
static void vkb_free(VkDeviceMemory mem, VkDeviceSize bytes) {
  vkFreeMemory(g.device, mem, NULL);
  gpu_stats_destroy(GPU_STAT_MEMORY, bytes);
}

static void vkb_free_block(VkbMemoryBlock *b) {
  if (!b)
    return;
  vkb_free(b->mem, b->parts.size);
  memory_block_shutdown(&b->parts);
  free(b);
}

// Adds a block with room for a part of size bytes.
static bool vkb_add_block(MemoryPool *pool, uint32_t type, VkDeviceSize size) {
  VkDeviceSize bytes = KMEM_BLOCK_MIN;
  for (int i = 0; i < pool->count && bytes < KMEM_BLOCK_MAX; ++i)
    bytes *= 2;
  while (bytes < size)
    bytes *= 2;
  // With little memory left, a smaller block may still be there
  VkDeviceMemory mem = vkb_allocate(bytes, type, NULL);
  while (!mem && bytes / 2 >= size) {
    bytes /= 2;
    mem = vkb_allocate(bytes, type, NULL);
  }
  if (!mem)
    return false;
  VkbMemoryBlock *b = (VkbMemoryBlock *)calloc(1, sizeof(VkbMemoryBlock));
  if (!b) {
    vkb_free(mem, bytes);
    return false;
  }
  b->mem = mem;
  if (!memory_block_init(&b->parts, bytes) ||
      !memory_pool_add(pool, &b->parts)) {
    vkb_free_block(b);
    return false;
  }
  return true;
}

// Memory for what need describes. dedicated names the buffer or the image.
static bool vkb_memory_alloc(const VkMemoryRequirements2 *need,
                             const VkMemoryDedicatedRequirements *wants,
                             const VkMemoryDedicatedAllocateInfo *dedicated,
                             VkMemoryPropertyFlags props, VkbMemoryUse use,
                             VkbMemory *out) {
  *out = (VkbMemory){0};
  const VkMemoryRequirements *mr = &need->memoryRequirements;
  uint32_t type;
  if (!vkb_find_mem_type(mr->memoryTypeBits, props, &type))
    return false;
  bool map = (props & VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT) != 0;
  VkbMemory m = {.size = mr->size};
  if (mr->size > KMEM_PART_MAX || wants->prefersDedicatedAllocation ||
      wants->requiresDedicatedAllocation) {
    m.mem = vkb_allocate(mr->size, type, dedicated);
    if (!m.mem)
      return false;
    if (map && !vkb_map(m.mem, &m.map)) {
      vkb_free(m.mem, m.size);
      return false;
    }
  } else {
    m.pool = &g.memory[type][use];
    MemoryBlock *b =
        memory_pool_take(m.pool, mr->size, mr->alignment, &m.offset);
    if (!b && vkb_add_block(m.pool, type, mr->size))
      b = memory_pool_take(m.pool, mr->size, mr->alignment, &m.offset);
    if (!b)
      return false;
    m.block = (VkbMemoryBlock *)b;
    m.mem = m.block->mem;
    // Memory can be mapped only once at a time, so the block stays mapped
    if (map && !m.block->map && !vkb_map(m.mem, &m.block->map)) {
      vkb_free_block(
          (VkbMemoryBlock *)memory_pool_give(m.pool, b, m.offset, m.size));
      return false;
    }
    if (map)
      m.map = m.block->map + m.offset;
  }
  *out = m;
  return true;
}

// The GPU must be done with it.
static void vkb_memory_free(VkbMemory m) {
  if (m.block)
    vkb_free_block((VkbMemoryBlock *)memory_pool_give(m.pool, &m.block->parts,
                                                      m.offset, m.size));
  else if (m.mem)
    vkb_free(m.mem, m.size);
}

static void vkb_memory_shutdown(void) {
  for (uint32_t type = 0; type < VK_MAX_MEMORY_TYPES; ++type)
    for (int use = 0; use < VKB_MEMORY_USES; ++use) {
      MemoryPool *pool = &g.memory[type][use];
      while (pool->count)
        vkb_free_block((VkbMemoryBlock *)memory_pool_pop(pool));
      memory_pool_shutdown(pool);
    }
}

static bool vkb_alloc_buffer(VkDeviceSize bytes, VkBufferUsageFlags usage,
                             VkMemoryPropertyFlags props, VkBuffer *out_buf,
                             VkbMemory *out_mem) {
  VkBufferCreateInfo bi = {
      .sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO,
      .size = bytes,
      .usage = usage,
      .sharingMode = VK_SHARING_MODE_EXCLUSIVE,
  };
  if (vkCreateBuffer(g.device, &bi, NULL, out_buf) != VK_SUCCESS)
    return false;
  VkMemoryDedicatedRequirements wants = {
      .sType = VK_STRUCTURE_TYPE_MEMORY_DEDICATED_REQUIREMENTS};
  VkMemoryRequirements2 mr = {.sType = VK_STRUCTURE_TYPE_MEMORY_REQUIREMENTS_2,
                              .pNext = &wants};
  vkGetBufferMemoryRequirements2(
      g.device,
      &(VkBufferMemoryRequirementsInfo2){
          .sType = VK_STRUCTURE_TYPE_BUFFER_MEMORY_REQUIREMENTS_INFO_2,
          .buffer = *out_buf,
      },
      &mr);
  VkMemoryDedicatedAllocateInfo dedicated = {
      .sType = VK_STRUCTURE_TYPE_MEMORY_DEDICATED_ALLOCATE_INFO,
      .buffer = *out_buf,
  };
  if (!vkb_memory_alloc(&mr, &wants, &dedicated, props, VKB_MEMORY_BUFFERS,
                        out_mem) ||
      vkBindBufferMemory(g.device, *out_buf, out_mem->mem, out_mem->offset) !=
          VK_SUCCESS) {
    vkDestroyBuffer(g.device, *out_buf, NULL);
    *out_buf = VK_NULL_HANDLE;
    vkb_memory_free(*out_mem);
    *out_mem = (VkbMemory){0};
    return false;
  }
  return true;
}

// --- timeline fence
// -----------------------------------------------------------

static void vkb_wait_for_fence(uint64_t value) {
  if (value == 0)
    return;
  uint64_t done = 0;
  vkGetSemaphoreCounterValue(g.device, g.timeline, &done);
  if (done >= value)
    return;
  VkSemaphoreWaitInfo wi = {
      .sType = VK_STRUCTURE_TYPE_SEMAPHORE_WAIT_INFO,
      .semaphoreCount = 1,
      .pSemaphores = &g.timeline,
      .pValues = &value,
  };
  vkWaitSemaphores(g.device, &wi, UINT64_MAX);
}

static void vkb_wait_idle(void) {
  if (g.queue)
    vkQueueWaitIdle(g.queue);
}

static void vkb_readbacks_submitted(uint64_t value);

// Submit `cmd` signaling the timeline (and optionally the present semaphore
// for the current backbuffer). The first submission of a frame waits on the
// acquire semaphore so swapchain writes are ordered after the acquire.
static uint64_t vkb_submit_cmd(VkCommandBuffer cmd, bool signal_present) {
  VkSemaphoreSubmitInfo waits[1];
  uint32_t n_waits = 0;
  if (g.have_acquired && !g.acquire_waited) {
    waits[0] = (VkSemaphoreSubmitInfo){
        .sType = VK_STRUCTURE_TYPE_SEMAPHORE_SUBMIT_INFO,
        .semaphore = g.frames[g.slot].acquire_sem,
        .stageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
    };
    n_waits = 1;
    g.acquire_waited = true;
  }
  uint64_t value = g.fence_next++;
  VkSemaphoreSubmitInfo signals[2] = {
      {
          .sType = VK_STRUCTURE_TYPE_SEMAPHORE_SUBMIT_INFO,
          .semaphore = g.timeline,
          .value = value,
          .stageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
      },
  };
  uint32_t n_signals = 1;
  if (signal_present) {
    signals[1] = (VkSemaphoreSubmitInfo){
        .sType = VK_STRUCTURE_TYPE_SEMAPHORE_SUBMIT_INFO,
        .semaphore = g.render_done_sems[g.bb_index],
        .stageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
    };
    n_signals = 2;
  }
  VkCommandBufferSubmitInfo ci = {
      .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_SUBMIT_INFO,
      .commandBuffer = cmd,
  };
  VkSubmitInfo2 si = {
      .sType = VK_STRUCTURE_TYPE_SUBMIT_INFO_2,
      .waitSemaphoreInfoCount = n_waits,
      .pWaitSemaphoreInfos = waits,
      .commandBufferInfoCount = 1,
      .pCommandBufferInfos = &ci,
      .signalSemaphoreInfoCount = n_signals,
      .pSignalSemaphoreInfos = signals,
  };
  if (vkQueueSubmit2(g.queue, 1, &si, VK_NULL_HANDLE) != VK_SUCCESS)
    log_error("vk: vkQueueSubmit2 failed");
  g.last_submit_value = value;
  if (cmd == g.frames[g.slot].cmd)
    vkb_readbacks_submitted(value);
  return value;
}

// --- deferred destruction
// ------------------------------------------------------ The GPU may still be
// reading a resource for up to kFramesInFlight frames. Park handles with the
// timeline value that retires them; begin_frame drains.
typedef struct Zombie {
  uint64_t fence_value;
  VkBuffer buf;
  VkbMemory mem;
  VkImage img;
  VkImageView view;
  VkImageView view2;
  VkSampler sampler;
  VkPipeline pipe;
  VkPipelineLayout layout;
  VkDescriptorSetLayout dsl[4];
  VkShaderModule mods[3];
  VkFramebuffer framebuffer;
} Zombie;

static Zombie *g_zombies = NULL;
static size_t g_zombie_count = 0, g_zombie_cap = 0;

static void vkb_zombie_push(const Zombie *z) {
  if (g_zombie_count == g_zombie_cap) {
    g_zombie_cap = g_zombie_cap ? g_zombie_cap * 2 : 64;
    g_zombies = (Zombie *)realloc(g_zombies, g_zombie_cap * sizeof(Zombie));
  }
  g_zombies[g_zombie_count] = *z;
  g_zombies[g_zombie_count].fence_value = g.fence_next; // next signal retires
  g_zombie_count++;
}

static void vkb_zombie_free(const Zombie *z) {
  if (z->framebuffer)
    vkDestroyFramebuffer(g.device, z->framebuffer, NULL);
  if (z->pipe)
    vkDestroyPipeline(g.device, z->pipe, NULL);
  if (z->layout)
    vkDestroyPipelineLayout(g.device, z->layout, NULL);
  for (int i = 0; i < 4; ++i)
    if (z->dsl[i])
      vkDestroyDescriptorSetLayout(g.device, z->dsl[i], NULL);
  for (int i = 0; i < 3; ++i)
    if (z->mods[i])
      vkDestroyShaderModule(g.device, z->mods[i], NULL);
  if (z->view)
    vkDestroyImageView(g.device, z->view, NULL);
  if (z->view2)
    vkDestroyImageView(g.device, z->view2, NULL);
  if (z->sampler)
    vkDestroySampler(g.device, z->sampler, NULL);
  if (z->img)
    vkDestroyImage(g.device, z->img, NULL);
  if (z->buf)
    vkDestroyBuffer(g.device, z->buf, NULL);
  vkb_memory_free(z->mem);
}

static void vkb_drain_zombies(void) {
  uint64_t done = 0;
  vkGetSemaphoreCounterValue(g.device, g.timeline, &done);
  size_t w = 0;
  for (size_t i = 0; i < g_zombie_count; ++i) {
    if (g_zombies[i].fence_value > done)
      g_zombies[w++] = g_zombies[i];
    else
      vkb_zombie_free(&g_zombies[i]);
  }
  g_zombie_count = w;
}

static void vkb_free_zombies_now(void) {
  for (size_t i = 0; i < g_zombie_count; ++i)
    vkb_zombie_free(&g_zombies[i]);
  g_zombie_count = 0;
}

// --- upload arena impl
// ----------------------------------------------------------

static void vkb_arena_reset(Arena *a) {
  int kept = 0;
  for (int i = 0; i < a->count; ++i) {
    ArenaChunk *c = &a->chunks[i];
    if (i > 0 && c->off == 0) {
      vkDestroyBuffer(g.device, c->buf, NULL);
      vkb_memory_free(c->mem);
      continue;
    }
    c->off = 0;
    a->chunks[kept++] = *c;
  }
  a->count = kept;
}

static void vkb_arena_release_all(Arena *a) {
  for (int i = 0; i < a->count; ++i) {
    vkDestroyBuffer(g.device, a->chunks[i].buf, NULL);
    vkb_memory_free(a->chunks[i].mem);
  }
  a->count = 0;
}

// Allocate transient upload memory valid until this frame slot's fence.
static bool vkb_upload_alloc(size_t bytes, size_t align, UploadAlloc *out) {
  Arena *a = &g.frames[g.slot].arena;
  for (int i = 0; i < a->count; ++i) {
    ArenaChunk *c = &a->chunks[i];
    size_t off = (c->off + align - 1) & ~(align - 1);
    if (off + bytes <= c->cap) {
      c->off = off + bytes;
      out->buf = c->buf;
      out->gen = c->gen;
      out->offset = off;
      out->cpu = c->mem.map + off;
      out->whole = &c->whole;
      return true;
    }
  }
  if (a->count == KARENA_CHUNK_CAP) {
    log_error("vk: upload arena chunk cap exceeded");
    return false;
  }
  // The count is limited, so later chunks are made larger.
  size_t base = KARENA_BASE_CHUNK * ((size_t)a->count + 1);
  size_t cap = bytes > base ? bytes : base;
  cap = (cap + 65535) & ~(size_t)65535;
  ArenaChunk c = {0};
  if (!vkb_alloc_buffer(cap,
                        VK_BUFFER_USAGE_TRANSFER_SRC_BIT |
                            VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT |
                            VK_BUFFER_USAGE_STORAGE_BUFFER_BIT |
                            VK_BUFFER_USAGE_INDEX_BUFFER_BIT,
                        VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT |
                            VK_MEMORY_PROPERTY_HOST_COHERENT_BIT,
                        &c.buf, &c.mem)) {
    log_error("vk: upload chunk alloc failed (%zu bytes)", cap);
    return false;
  }
  c.gen = ++g.last_gen;
  c.cap = cap;
  c.off = bytes;
  c.whole = (VkbBuffer){.buf = c.buf, .gen = c.gen, .bytes = cap};
  a->chunks[a->count++] = c;
  ArenaChunk *back = &a->chunks[a->count - 1];
  out->buf = back->buf;
  out->gen = back->gen;
  out->offset = 0;
  out->cpu = back->mem.map;
  out->whole = &back->whole;
  return true;
}

// --- pass suspend/resume
// -------------------------------------------------------- D3D12 lets copies
// and barriers record mid-"pass"; Vulkan forbids them inside a dynamic
// rendering scope. Any such request suspends rendering and the calling vtable
// op resumes it (LOAD ops, state carries over).

static void vkb_end_rendering(void) {
  if (g.dynamic_rendering)
    vkCmdEndRendering(g.frames[g.slot].cmd);
  else
    vkCmdEndRenderPass(g.frames[g.slot].cmd);
}

static void vkb_pass_suspend(void) {
  if (!g.in_pass || g.pass_suspended)
    return;
  vkb_end_rendering();
  g.pass_suspended = true;
}

// VkRenderPass for a format combination and load ops.
// Created ones are kept until shutdown.
// Attachment layouts are ATTACHMENT_OPTIMAL both before and after the pass, and
// transitions are done by barriers outside the pass.
static VkRenderPass vkb_render_pass(int n_colors, const VkFormat *colors,
                                    VkFormat depth, VkAttachmentLoadOp load) {
  for (int i = 0; i < g.n_render_passes; ++i) {
    RenderPassEntry *e = &g.render_passes[i];
    if (e->n_colors == n_colors && e->depth == depth && e->load == load &&
        memcmp(e->colors, colors, (size_t)n_colors * sizeof(VkFormat)) == 0)
      return e->pass;
  }
  if (g.n_render_passes == KMAX_RENDER_PASSES) {
    log_error("vk: more than %d render passes", KMAX_RENDER_PASSES);
    return VK_NULL_HANDLE;
  }
  VkAttachmentDescription atts[SGL_MAX_COLOR_TARGETS + 1];
  VkAttachmentReference color_refs[SGL_MAX_COLOR_TARGETS];
  for (int i = 0; i < n_colors; ++i) {
    atts[i] = (VkAttachmentDescription){
        .format = colors[i],
        .samples = VK_SAMPLE_COUNT_1_BIT,
        .loadOp = load,
        .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
        .stencilLoadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE,
        .stencilStoreOp = VK_ATTACHMENT_STORE_OP_DONT_CARE,
        .initialLayout = VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
        .finalLayout = VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
    };
    color_refs[i] = (VkAttachmentReference){
        (uint32_t)i, VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL};
  }
  // As in the dynamic rendering path, stencil is not attached, so stencil
  // contents are not preserved even with D24S8.
  VkAttachmentReference depth_ref = {
      (uint32_t)n_colors, VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL};
  if (depth != VK_FORMAT_UNDEFINED)
    atts[n_colors] = (VkAttachmentDescription){
        .format = depth,
        .samples = VK_SAMPLE_COUNT_1_BIT,
        .loadOp = load,
        .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
        .stencilLoadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE,
        .stencilStoreOp = VK_ATTACHMENT_STORE_OP_DONT_CARE,
        .initialLayout = VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL,
        .finalLayout = VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL,
    };
  VkSubpassDescription sub = {
      .pipelineBindPoint = VK_PIPELINE_BIND_POINT_GRAPHICS,
      .colorAttachmentCount = (uint32_t)n_colors,
      .pColorAttachments = n_colors > 0 ? color_refs : NULL,
      .pDepthStencilAttachment =
          depth != VK_FORMAT_UNDEFINED ? &depth_ref : NULL,
  };
  VkRenderPassCreateInfo ci = {
      .sType = VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO,
      .attachmentCount =
          (uint32_t)n_colors + (depth != VK_FORMAT_UNDEFINED ? 1u : 0u),
      .pAttachments = atts,
      .subpassCount = 1,
      .pSubpasses = &sub,
  };
  RenderPassEntry *e = &g.render_passes[g.n_render_passes];
  if (vkCreateRenderPass(g.device, &ci, NULL, &e->pass) != VK_SUCCESS) {
    log_error("vk: vkCreateRenderPass failed");
    return VK_NULL_HANDLE;
  }
  e->n_colors = n_colors;
  memset(e->colors, 0, sizeof(e->colors));
  memcpy(e->colors, colors, (size_t)n_colors * sizeof(VkFormat));
  e->depth = depth;
  e->load = load;
  g.n_render_passes++;
  return e->pass;
}

// Begin a pass on the VkRenderPass path.
// A framebuffer is created each time a pass begins and destroyed as a zombie
// once this frame's submit completes.
static bool vkb_begin_render_pass(bool resume) {
  VkAttachmentLoadOp load = resume                ? VK_ATTACHMENT_LOAD_OP_LOAD
                            : g.pass_n_colors > 0 ? g.pass_colors[0].loadOp
                                                  : g.pass_depth.loadOp;
  VkFormat depth_fmt =
      g.pass_has_depth ? g.pass_depth_fmt : VK_FORMAT_UNDEFINED;
  VkRenderPass rp =
      vkb_render_pass(g.pass_n_colors, g.pass_color_fmts, depth_fmt, load);
  if (!rp)
    return false;
  VkImageView views[SGL_MAX_COLOR_TARGETS + 1];
  VkClearValue clears[SGL_MAX_COLOR_TARGETS + 1];
  uint32_t n = 0;
  for (int i = 0; i < g.pass_n_colors; ++i) {
    views[n] = g.pass_colors[i].imageView;
    clears[n++] = g.pass_colors[i].clearValue;
  }
  if (g.pass_has_depth) {
    views[n] = g.pass_depth.imageView;
    clears[n++] = g.pass_depth.clearValue;
  }
  VkFramebufferCreateInfo fci = {
      .sType = VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO,
      .renderPass = rp,
      .attachmentCount = n,
      .pAttachments = views,
      .width = (uint32_t)g.pass_w,
      .height = (uint32_t)g.pass_h,
      .layers = 1,
  };
  Zombie z = {0};
  if (vkCreateFramebuffer(g.device, &fci, NULL, &z.framebuffer) != VK_SUCCESS) {
    log_error("vk: vkCreateFramebuffer failed");
    return false;
  }
  vkb_zombie_push(&z);
  VkRenderPassBeginInfo bi = {
      .sType = VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO,
      .renderPass = rp,
      .framebuffer = z.framebuffer,
      .renderArea = {{0, 0}, {(uint32_t)g.pass_w, (uint32_t)g.pass_h}},
      .clearValueCount = n,
      .pClearValues = clears,
  };
  vkCmdBeginRenderPass(g.frames[g.slot].cmd, &bi, VK_SUBPASS_CONTENTS_INLINE);
  return true;
}

static bool vkb_begin_rendering(bool resume) {
  if (!g.dynamic_rendering)
    return vkb_begin_render_pass(resume);
  VkRenderingAttachmentInfo colors[SGL_MAX_COLOR_TARGETS];
  VkRenderingAttachmentInfo depth;
  for (int i = 0; i < g.pass_n_colors; ++i) {
    colors[i] = g.pass_colors[i];
    if (resume)
      colors[i].loadOp = VK_ATTACHMENT_LOAD_OP_LOAD;
  }
  depth = g.pass_depth;
  if (resume)
    depth.loadOp = VK_ATTACHMENT_LOAD_OP_LOAD;
  VkRenderingInfo ri = {
      .sType = VK_STRUCTURE_TYPE_RENDERING_INFO,
      .renderArea = {{0, 0}, {(uint32_t)g.pass_w, (uint32_t)g.pass_h}},
      .layerCount = 1,
      .colorAttachmentCount = (uint32_t)g.pass_n_colors,
      .pColorAttachments = g.pass_n_colors > 0 ? colors : NULL,
      .pDepthAttachment = g.pass_has_depth ? &depth : NULL,
      .pStencilAttachment = NULL,
  };
  vkCmdBeginRendering(g.frames[g.slot].cmd, &ri);
  return true;
}

static void vkb_pass_resume(void) {
  if (!g.in_pass || !g.pass_suspended)
    return;
  if (!vkb_begin_rendering(/*resume=*/true)) {
    // The pass could not be resumed, so later draws are not recorded.
    g.in_pass = false;
    g.pass_suspended = false;
    return;
  }
  g.pass_suspended = false;
}

// --- one-shot submit (resource work outside a frame)
// -----------------------------

typedef struct OneShot {
  VkCommandBuffer cmd;
  bool ok;
} OneShot;

static OneShot vkb_oneshot_begin(void) {
  OneShot one = {0};
  VkCommandBufferAllocateInfo ai = {
      .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
      .commandPool = g.oneshot_pool,
      .level = VK_COMMAND_BUFFER_LEVEL_PRIMARY,
      .commandBufferCount = 1,
  };
  if (vkAllocateCommandBuffers(g.device, &ai, &one.cmd) != VK_SUCCESS)
    return one;
  VkCommandBufferBeginInfo bi = {
      .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,
      .flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT,
  };
  if (vkBeginCommandBuffer(one.cmd, &bi) != VK_SUCCESS) {
    vkFreeCommandBuffers(g.device, g.oneshot_pool, 1, &one.cmd);
    one.cmd = VK_NULL_HANDLE;
    return one;
  }
  one.ok = true;
  return one;
}

static void vkb_oneshot_submit_and_wait(OneShot *one) {
  vkEndCommandBuffer(one->cmd);
  vkb_submit_cmd(one->cmd, /*signal_present=*/false);
  vkb_wait_idle();
  vkFreeCommandBuffers(g.device, g.oneshot_pool, 1, &one->cmd);
  one->cmd = VK_NULL_HANDLE;
}

// Recording context for copies/barriers: the open frame command buffer
// (suspending the pass if one is active) or a one-shot buffer outside frames.
// Callers pair vkb_record_begin/vkb_record_end around the copy.
typedef struct RecordCtx {
  VkCommandBuffer cmd;
  OneShot one;
  bool used_oneshot;
  bool ok;
} RecordCtx;

static RecordCtx vkb_record_begin(void) {
  RecordCtx ctx = {0};
  if (g.recording) {
    vkb_pass_suspend();
    ctx.cmd = g.frames[g.slot].cmd;
    ctx.ok = true;
    return ctx;
  }
  ctx.one = vkb_oneshot_begin();
  ctx.used_oneshot = true;
  ctx.cmd = ctx.one.cmd;
  ctx.ok = ctx.one.ok;
  return ctx;
}

static void vkb_record_end(RecordCtx *ctx) {
  if (!ctx->ok)
    return;
  if (ctx->used_oneshot)
    vkb_oneshot_submit_and_wait(&ctx->one);
  else
    vkb_pass_resume();
}

// --- barriers
// ---------------------------------------------------------------------

// Coarse global memory barrier: orders every prior write against every
// subsequent access. Per-resource precision isn't worth the bookkeeping at
// lub's draw-call scale.
static void vkb_memory_barrier(VkCommandBuffer cmd) {
  VkMemoryBarrier2 mb = {
      .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER_2,
      .srcStageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
      .srcAccessMask = VK_ACCESS_2_MEMORY_WRITE_BIT,
      .dstStageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
      .dstAccessMask =
          VK_ACCESS_2_MEMORY_READ_BIT | VK_ACCESS_2_MEMORY_WRITE_BIT,
  };
  VkDependencyInfo di = {
      .sType = VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
      .memoryBarrierCount = 1,
      .pMemoryBarriers = &mb,
  };
  vkCmdPipelineBarrier2(cmd, &di);
}

static void vkb_image_barrier(VkCommandBuffer cmd, VkImage img,
                              VkImageAspectFlags aspect, VkImageLayout from,
                              VkImageLayout to) {
  VkImageMemoryBarrier2 ib = {
      .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER_2,
      .srcStageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
      .srcAccessMask = VK_ACCESS_2_MEMORY_WRITE_BIT,
      .dstStageMask = VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT,
      .dstAccessMask =
          VK_ACCESS_2_MEMORY_READ_BIT | VK_ACCESS_2_MEMORY_WRITE_BIT,
      .oldLayout = from,
      .newLayout = to,
      .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
      .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
      .image = img,
      .subresourceRange = {aspect, 0, 1, 0, 1},
  };
  VkDependencyInfo di = {
      .sType = VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
      .imageMemoryBarrierCount = 1,
      .pImageMemoryBarriers = &ib,
  };
  vkCmdPipelineBarrier2(cmd, &di);
}

// Transition a tracked image to `to` on the current recording context.
// Suspends an active pass; the calling vtable op resumes it (inside a
// RecordCtx, call vkb_image_barrier on its cmd instead).
static void vkb_transition(VkbImage *im, VkImageLayout to) {
  if (!im || !im->img || im->layout == to)
    return;
  RecordCtx ctx = vkb_record_begin();
  if (!ctx.ok)
    return;
  vkb_image_barrier(ctx.cmd, im->img, vkb_aspect(im->vkfmt, false), im->layout,
                    to);
  im->layout = to;
  if (ctx.used_oneshot)
    vkb_record_end(&ctx);
  // frame-recording case: leave the pass suspended, caller resumes once.
}

// --- swapchain
// ---------------------------------------------------

static void vkb_destroy_swapchain_sems(void) {
  for (uint32_t i = 0; i < g.sc_count; ++i) {
    if (g.render_done_sems[i])
      vkDestroySemaphore(g.device, g.render_done_sems[i], NULL);
    g.render_done_sems[i] = VK_NULL_HANDLE;
  }
  g.sc_count = 0;
}

static void vkb_destroy_swapchain(void) {
  vkb_destroy_swapchain_sems();
  if (g.swapchain)
    vkDestroySwapchainKHR(g.device, g.swapchain, NULL);
  g.swapchain = VK_NULL_HANDLE;
}

// Takes what a call on the surface or the swapchain returned. True when the
// call did its work.
static bool vkb_surface_ok(const char *call, VkResult r) {
  switch (r) {
  case VK_SUCCESS:
    return true;
  case VK_SUBOPTIMAL_KHR:
    // The system says it of every picture that it turns, and a new swapchain
    // would change nothing
    if (!g.sc_turned)
      g.need_recreate = true;
    return true;
  case VK_ERROR_OUT_OF_DATE_KHR:
    g.need_recreate = true;
    return false;
  case VK_ERROR_SURFACE_LOST_KHR:
    SDL_Log("vk: the window lost its surface");
    g.surface_lost = true;
    return false;
  case VK_TIMEOUT:
  case VK_NOT_READY:
    return false;
  default:
    log_error("vk: %s failed (%d)", call, (int)r);
    return false;
  }
}

static bool vkb_create_swapchain(void) {
  VkSurfaceCapabilitiesKHR caps;
  if (!vkb_surface_ok(
          "vkGetPhysicalDeviceSurfaceCapabilitiesKHR",
          vkGetPhysicalDeviceSurfaceCapabilitiesKHR(g.phys, g.surface, &caps)))
    return false;
  VkExtent2D extent = caps.currentExtent;
  if (extent.width == 0xFFFFFFFFu) {
    int w = 0, h = 0;
    SDL_GetWindowSizeInPixels(g.proc->window, &w, &h);
    extent.width = (uint32_t)w;
    extent.height = (uint32_t)h;
  }
  if (extent.width == 0 || extent.height == 0)
    return false; // minimized; retry next frame

  // Pick a format: prefer RGBA8, else BGRA8 (both take the main image's bytes
  // as they are), else whatever the surface offers first. Only SRGB_NONLINEAR
  // colorspace entries qualify — anything else needs
  // VK_EXT_swapchain_colorspace, which we don't enable.
  uint32_t nfmt = 0;
  vkGetPhysicalDeviceSurfaceFormatsKHR(g.phys, g.surface, &nfmt, NULL);
  VkSurfaceFormatKHR fmts[64];
  if (nfmt > 64)
    nfmt = 64;
  vkGetPhysicalDeviceSurfaceFormatsKHR(g.phys, g.surface, &nfmt, fmts);
  VkSurfaceFormatKHR chosen = fmts[0];
  bool have_chosen = false;
  for (uint32_t i = 0; i < nfmt; ++i) {
    if (fmts[i].colorSpace != VK_COLOR_SPACE_SRGB_NONLINEAR_KHR)
      continue;
    if (!have_chosen) {
      chosen = fmts[i];
      have_chosen = true;
    }
    if (fmts[i].format == VK_FORMAT_B8G8R8A8_UNORM &&
        chosen.format != VK_FORMAT_R8G8B8A8_UNORM)
      chosen = fmts[i];
    if (fmts[i].format == VK_FORMAT_R8G8B8A8_UNORM)
      chosen = fmts[i];
  }
  g.sc_format = chosen.format;

  uint32_t count = caps.minImageCount + 1;
  if (caps.maxImageCount > 0 && count > caps.maxImageCount)
    count = caps.maxImageCount;

  // end_frame blits the main image into it
  VkImageUsageFlags usage = VK_IMAGE_USAGE_TRANSFER_DST_BIT;

  // The main image is upright, so the system turns it where that is needed
  VkSurfaceTransformFlagBitsKHR transform =
      (caps.supportedTransforms & VK_SURFACE_TRANSFORM_IDENTITY_BIT_KHR)
          ? VK_SURFACE_TRANSFORM_IDENTITY_BIT_KHR
          : caps.currentTransform;

  VkSwapchainKHR old = g.swapchain;
  VkSwapchainCreateInfoKHR sci = {
      .sType = VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR,
      .surface = g.surface,
      .minImageCount = count,
      .imageFormat = g.sc_format,
      .imageColorSpace = chosen.colorSpace,
      .imageExtent = extent,
      .imageArrayLayers = 1,
      .imageUsage = usage,
      .imageSharingMode = VK_SHARING_MODE_EXCLUSIVE,
      .preTransform = transform,
      .compositeAlpha = VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR,
      .presentMode = VK_PRESENT_MODE_FIFO_KHR,
      .clipped = VK_TRUE,
      .oldSwapchain = old,
  };
  VkSwapchainKHR sc;
  if (!vkb_surface_ok("vkCreateSwapchainKHR",
                      vkCreateSwapchainKHR(g.device, &sci, NULL, &sc)))
    return false;
  vkb_destroy_swapchain_sems();
  if (old)
    vkDestroySwapchainKHR(g.device, old, NULL);
  g.swapchain = sc;

  uint32_t n = 0;
  vkGetSwapchainImagesKHR(g.device, g.swapchain, &n, NULL);
  if (n > KMAX_SWAPCHAIN_IMAGES) {
    log_error("vk: too many swapchain images (%u)", n);
    return false;
  }
  vkGetSwapchainImagesKHR(g.device, g.swapchain, &n, g.sc_images);
  g.sc_count = n;
  for (uint32_t i = 0; i < n; ++i) {
    VkSemaphoreCreateInfo si = {.sType =
                                    VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO};
    if (vkCreateSemaphore(g.device, &si, NULL, &g.render_done_sems[i]) !=
        VK_SUCCESS) {
      log_error("vk: render-done semaphore create failed");
      return false;
    }
  }
  g.sw_w = (int)extent.width;
  g.sw_h = (int)extent.height;
  g.sc_turned = transform != caps.currentTransform;
  return true;
}

static bool vkb_recreate_swapchain(void) {
  vkb_wait_idle();
  return vkb_create_swapchain();
}

static void vkb_renew_surface(void) {
  if (g.surface) {
    vkb_wait_idle();
    vkb_destroy_swapchain();
    vkDestroySurfaceKHR(g.instance, g.surface, NULL);
    g.surface = VK_NULL_HANDLE;
  }
  // The window has none to give until the game is seen again
  if (!SDL_Vulkan_CreateSurface(g.proc->window, g.instance, NULL, &g.surface))
    return;
  g.surface_lost = false;
  g.need_recreate = true;
}

// --- vtable: lifecycle
// -------------------------------------------------------------

static VKAPI_ATTR VkBool32 VKAPI_CALL
vkb_debug_cb(VkDebugUtilsMessageSeverityFlagBitsEXT severity,
             VkDebugUtilsMessageTypeFlagsEXT types,
             const VkDebugUtilsMessengerCallbackDataEXT *data, void *user) {
  (void)severity;
  (void)types;
  (void)user;
  log_error("vk[validation]: %s", data->pMessage);
  return VK_FALSE;
}

// The features lub needs, from core 1.2 / 1.3 or from KHR extensions on a
// 1.1 device. Fills exts with the extensions to enable (not the swapchain).
// Dynamic rendering and the parts of pipelines are optional, and whether they
// are available is returned in *dynamic and *parts.
static bool vkb_device_support(VkPhysicalDevice dev, uint32_t api,
                               const char **exts, uint32_t *n_exts,
                               bool *dynamic, bool *parts) {
  *n_exts = 0;
  *dynamic = false;
  *parts = false;
  if (api < VK_API_VERSION_1_1)
    return false;
  uint32_t n = 0;
  if (vkEnumerateDeviceExtensionProperties(dev, NULL, &n, NULL) != VK_SUCCESS)
    return false;
  VkExtensionProperties *props =
      n ? (VkExtensionProperties *)calloc(n, sizeof(*props)) : NULL;
  if (n && !props)
    return false;
  if (vkEnumerateDeviceExtensionProperties(dev, NULL, &n, props) !=
      VK_SUCCESS) {
    free(props);
    return false;
  }
  // Extensions the device needs below its version (UINT32_MAX: at any version),
  // in dependency order. The optional ones of one use are all left unused if
  // even one is missing.
  enum { NEEDED, DYNAMIC, PARTS, USES };
  struct {
    const char *name;
    uint32_t core;
    int use;
  } wanted[] = {
      {VK_KHR_TIMELINE_SEMAPHORE_EXTENSION_NAME, VK_API_VERSION_1_2, NEEDED},
      {VK_KHR_SYNCHRONIZATION_2_EXTENSION_NAME, VK_API_VERSION_1_3, NEEDED},
      {VK_KHR_CREATE_RENDERPASS_2_EXTENSION_NAME, VK_API_VERSION_1_2, DYNAMIC},
      {VK_KHR_DEPTH_STENCIL_RESOLVE_EXTENSION_NAME, VK_API_VERSION_1_2,
       DYNAMIC},
      {VK_KHR_DYNAMIC_RENDERING_EXTENSION_NAME, VK_API_VERSION_1_3, DYNAMIC},
      {VK_KHR_PIPELINE_LIBRARY_EXTENSION_NAME, UINT32_MAX, PARTS},
      {VK_EXT_GRAPHICS_PIPELINE_LIBRARY_EXTENSION_NAME, UINT32_MAX, PARTS},
  };
  bool has[USES] = {true, !g.proc->vulkan_render_pass, true};
  for (size_t i = 0; i < SDL_arraysize(wanted); ++i) {
    bool found = api >= wanted[i].core;
    for (uint32_t j = 0; j < n && !found; ++j)
      found = strcmp(props[j].extensionName, wanted[i].name) == 0;
    if (!found)
      has[wanted[i].use] = false;
  }
  free(props);
  if (!has[NEEDED])
    return false;
  VkPhysicalDeviceSynchronization2Features sync2 = {
      .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SYNCHRONIZATION_2_FEATURES};
  VkPhysicalDeviceGraphicsPipelineLibraryFeaturesEXT parts_features = {
      .sType =
          VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GRAPHICS_PIPELINE_LIBRARY_FEATURES_EXT,
      .pNext = &sync2};
  VkPhysicalDeviceDynamicRenderingFeatures dynamic_features = {
      .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_FEATURES,
      .pNext = has[PARTS] ? (void *)&parts_features : (void *)&sync2};
  VkPhysicalDeviceTimelineSemaphoreFeatures timeline = {
      .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TIMELINE_SEMAPHORE_FEATURES,
      .pNext = has[DYNAMIC] ? (void *)&dynamic_features : (void *)&sync2};
  VkPhysicalDeviceFeatures2 f2 = {
      .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2,
      .pNext = &timeline};
  vkGetPhysicalDeviceFeatures2(dev, &f2);
  if (!timeline.timelineSemaphore || !sync2.synchronization2)
    return false;
  has[DYNAMIC] = has[DYNAMIC] && dynamic_features.dynamicRendering;
  // Pipelines for a VkRenderPass are never in parts: these would have to be
  // told apart by render pass as well, and that only for drivers older than the
  // extension.
  has[PARTS] =
      has[PARTS] && has[DYNAMIC] && parts_features.graphicsPipelineLibrary;
  if (has[PARTS]) {
    VkPhysicalDeviceGraphicsPipelineLibraryPropertiesEXT linking = {
        .sType =
            VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GRAPHICS_PIPELINE_LIBRARY_PROPERTIES_EXT};
    VkPhysicalDeviceProperties2 p2 = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2,
        .pNext = &linking};
    vkGetPhysicalDeviceProperties2(dev, &p2);
    // Without fast linking, a link may take the driver as long as a compile,
    // and drawing would get slower for nothing. Without the other one, both
    // stages have to say the same about how a value is interpolated, or the
    // picture is undefined. A game writes the stages in two texts, and nothing
    // compares them.
    has[PARTS] =
        linking.graphicsPipelineLibraryFastLinking &&
        linking.graphicsPipelineLibraryIndependentInterpolationDecoration;
  }
  for (size_t i = 0; i < SDL_arraysize(wanted); ++i)
    if (has[wanted[i].use] && api < wanted[i].core)
      exts[(*n_exts)++] = wanted[i].name;
  *dynamic = has[DYNAMIC];
  *parts = has[PARTS];
  return true;
}

static bool vkb_load_device_commands(void) {
  struct {
    PFN_vkVoidFunction *fn;
    const char *name;
    uint32_t core;
    bool dynamic_rendering; // Needed only when drawing with dynamic rendering
  } commands[] = {
      {(PFN_vkVoidFunction *)&vkb_CmdBeginRendering, "vkCmdBeginRendering",
       VK_API_VERSION_1_3, true},
      {(PFN_vkVoidFunction *)&vkb_CmdEndRendering, "vkCmdEndRendering",
       VK_API_VERSION_1_3, true},
      {(PFN_vkVoidFunction *)&vkb_CmdPipelineBarrier2, "vkCmdPipelineBarrier2",
       VK_API_VERSION_1_3, false},
      {(PFN_vkVoidFunction *)&vkb_QueueSubmit2, "vkQueueSubmit2",
       VK_API_VERSION_1_3, false},
      {(PFN_vkVoidFunction *)&vkb_GetSemaphoreCounterValue,
       "vkGetSemaphoreCounterValue", VK_API_VERSION_1_2, false},
      {(PFN_vkVoidFunction *)&vkb_WaitSemaphores, "vkWaitSemaphores",
       VK_API_VERSION_1_2, false},
  };
  for (size_t i = 0; i < SDL_arraysize(commands); ++i) {
    if (commands[i].dynamic_rendering && !g.dynamic_rendering)
      continue;
    char name[64];
    SDL_snprintf(name, sizeof(name), "%s%s", commands[i].name,
                 g.api >= commands[i].core ? "" : "KHR");
    *commands[i].fn = vkGetDeviceProcAddr(g.device, name);
    if (!*commands[i].fn) {
      log_error("vk: %s is missing", name);
      return false;
    }
  }
  return true;
}

static bool vkb_pick_device(void) {
  uint32_t n = 0;
  vkEnumeratePhysicalDevices(g.instance, &n, NULL);
  if (n == 0) {
    log_error("vk: no physical devices");
    return false;
  }
  VkPhysicalDevice devs[16];
  if (n > 16)
    n = 16;
  vkEnumeratePhysicalDevices(g.instance, &n, devs);

  VkPhysicalDevice xr_physical = VK_NULL_HANDLE;
#if defined(LUB_HAS_OPENXR)
  if (g.xr && !lubxr_physical_device(g.instance, &xr_physical))
    return false;
#endif
  int best_score = -1;
  for (uint32_t i = 0; i < n; ++i) {
    if (g.xr && devs[i] != xr_physical)
      continue;
    VkPhysicalDeviceProperties props;
    vkGetPhysicalDeviceProperties(devs[i], &props);
    const char *exts[SDL_arraysize(g.device_exts)];
    uint32_t n_exts = 0;
    bool dynamic = false, parts = false;
    if (!vkb_device_support(devs[i], props.apiVersion, exts, &n_exts, &dynamic,
                            &parts))
      continue;

    // Need one family with graphics (+ present with a window).
    uint32_t nq = 0;
    vkGetPhysicalDeviceQueueFamilyProperties(devs[i], &nq, NULL);
    VkQueueFamilyProperties qs[32];
    if (nq > 32)
      nq = 32;
    vkGetPhysicalDeviceQueueFamilyProperties(devs[i], &nq, qs);
    int fam = -1;
    for (uint32_t q = 0; q < nq; ++q) {
      if (!(qs[q].queueFlags & VK_QUEUE_GRAPHICS_BIT))
        continue;
      VkBool32 present = !g.surface;
      if (g.surface)
        vkGetPhysicalDeviceSurfaceSupportKHR(devs[i], q, g.surface, &present);
      if (present) {
        fam = (int)q;
        break;
      }
    }
    if (fam < 0)
      continue;

    int score = 0;
    switch (props.deviceType) {
    case VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU:
      score = 3;
      break;
    case VK_PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU:
      score = 2;
      break;
    default:
      score = 1;
      break;
    }
    if (score > best_score) {
      best_score = score;
      g.phys = devs[i];
      g.qfam = (uint32_t)fam;
      g.api = props.apiVersion;
      g.dynamic_rendering = dynamic;
      g.pipeline_parts = parts;
      memcpy(g.device_exts, exts, sizeof(exts));
      g.n_device_exts = n_exts;
    }
  }
  if (best_score < 0) {
    log_error("vk: no device with Vulkan 1.1 + synchronization2 + "
              "timelineSemaphore + present support");
    return false;
  }
  VkPhysicalDeviceProperties props;
  vkGetPhysicalDeviceProperties(g.phys, &props);
  SDL_Log("vk: adapter: %s (Vulkan %u.%u, %s%s)", props.deviceName,
          VK_API_VERSION_MAJOR(g.api), VK_API_VERSION_MINOR(g.api),
          g.dynamic_rendering ? "dynamic rendering" : "render pass",
          g.pipeline_parts ? ", pipeline parts" : "");
  g.ub_align = props.limits.minUniformBufferOffsetAlignment;
  if (g.ub_align < 16)
    g.ub_align = 16;
  {
    VkQueueFamilyProperties qs[32];
    uint32_t nq = 0;
    vkGetPhysicalDeviceQueueFamilyProperties(g.phys, &nq, NULL);
    if (nq > 32)
      nq = 32;
    vkGetPhysicalDeviceQueueFamilyProperties(g.phys, &nq, qs);
    uint32_t bits = g.qfam < nq ? qs[g.qfam].timestampValidBits : 0;
    g.ts_mask = bits >= 64 ? UINT64_MAX
                : bits     ? (((uint64_t)1 << bits) - 1)
                           : 0;
    g.ts_period = props.limits.timestampPeriod;
  }
  g.sb_align = props.limits.minStorageBufferOffsetAlignment;
  if (g.sb_align < 4)
    g.sb_align = 4;
  return true;
}

static bool vkb_make_dummies(void);
static BackendImage vkb_make_image(const ImageDesc *desc);
static void vkb_destroy_parts(VkbPart *parts);

static bool vkb_init(Process *proc) {
  g.proc = proc;
  g.xr = proc->backend.kind == BACKEND_OPENXR;
#if defined(LUB_HAS_OPENXR)
  if (g.xr && !lubxr_init())
    return false;
#else
  if (g.xr) {
    log_error("OpenXR is unavailable in this build");
    return false;
  }
#endif

  bool want_debug = proc->gpu_validation;
#if !defined(NDEBUG)
  want_debug = true;
#endif
  bool have_validation = false;
  if (want_debug) {
    uint32_t nl = 0;
    vkEnumerateInstanceLayerProperties(&nl, NULL);
    VkLayerProperties layers[64];
    if (nl > 64)
      nl = 64;
    vkEnumerateInstanceLayerProperties(&nl, layers);
    for (uint32_t i = 0; i < nl; ++i) {
      if (strcmp(layers[i].layerName, "VK_LAYER_KHRONOS_validation") == 0)
        have_validation = true;
    }
  }
  // A debug build goes on without the layer, as nobody asked for it
  if (proc->gpu_validation && !have_validation) {
    log_error("lub: --gpu-validation needs the validation layer of Vulkan "
              "(VK_LAYER_KHRONOS_validation), which is not installed");
    return false;
  }

  // The window's surface; neither with XR nor without a window
  bool window = !g.xr && proc->window;
  Uint32 n_sdl_ext = 0;
  const char *const *sdl_exts =
      window ? SDL_Vulkan_GetInstanceExtensions(&n_sdl_ext) : NULL;
  if (window && !sdl_exts) {
    log_error("vk: SDL_Vulkan_GetInstanceExtensions failed: %s",
              SDL_GetError());
    return false;
  }
  const char *exts[16];
  uint32_t n_exts = 0;
  for (Uint32 i = 0; i < n_sdl_ext && n_exts < 15; ++i)
    exts[n_exts++] = sdl_exts[i];
  if (have_validation)
    exts[n_exts++] = VK_EXT_DEBUG_UTILS_EXTENSION_NAME;

  const char *layers[1] = {"VK_LAYER_KHRONOS_validation"};
  VkApplicationInfo appi = {
      .sType = VK_STRUCTURE_TYPE_APPLICATION_INFO,
      .pApplicationName =
          SDL_GetAppMetadataProperty(SDL_PROP_APP_METADATA_NAME_STRING),
      .apiVersion = VK_API_VERSION_1_3,
  };
  VkInstanceCreateInfo ici = {
      .sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO,
      .pApplicationInfo = &appi,
      .enabledLayerCount = have_validation ? 1u : 0u,
      .ppEnabledLayerNames = layers,
      .enabledExtensionCount = n_exts,
      .ppEnabledExtensionNames = exts,
  };
#if defined(LUB_HAS_OPENXR)
  if (g.xr) {
    if (!lubxr_create_instance(&ici, &g.instance))
      return false;
  } else
#endif
      if (vkCreateInstance(&ici, NULL, &g.instance) != VK_SUCCESS) {
    log_error("vk: vkCreateInstance failed");
    return false;
  }
  if (have_validation) {
    PFN_vkCreateDebugUtilsMessengerEXT create =
        (PFN_vkCreateDebugUtilsMessengerEXT)vkGetInstanceProcAddr(
            g.instance, "vkCreateDebugUtilsMessengerEXT");
    if (create) {
      VkDebugUtilsMessengerCreateInfoEXT mi = {
          .sType = VK_STRUCTURE_TYPE_DEBUG_UTILS_MESSENGER_CREATE_INFO_EXT,
          .messageSeverity = VK_DEBUG_UTILS_MESSAGE_SEVERITY_WARNING_BIT_EXT |
                             VK_DEBUG_UTILS_MESSAGE_SEVERITY_ERROR_BIT_EXT,
          .messageType = VK_DEBUG_UTILS_MESSAGE_TYPE_VALIDATION_BIT_EXT |
                         VK_DEBUG_UTILS_MESSAGE_TYPE_GENERAL_BIT_EXT,
          .pfnUserCallback = vkb_debug_cb,
      };
      create(g.instance, &mi, NULL, &g.messenger);
      SDL_Log("vk: validation layer enabled");
    }
  }

  if (window &&
      !SDL_Vulkan_CreateSurface(proc->window, g.instance, NULL, &g.surface)) {
    log_error("vk: SDL_Vulkan_CreateSurface failed: %s", SDL_GetError());
    return false;
  }

  if (!vkb_pick_device())
    return false;

  float prio = 1.0f;
  VkDeviceQueueCreateInfo qci = {
      .sType = VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO,
      .queueFamilyIndex = g.qfam,
      .queueCount = 1,
      .pQueuePriorities = &prio,
  };
  // The per-feature structs serve both a 1.3 device and a 1.1 device with
  // the KHR extensions.
  VkPhysicalDeviceSynchronization2Features sync2 = {
      .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SYNCHRONIZATION_2_FEATURES,
      .synchronization2 = VK_TRUE,
  };
  VkPhysicalDeviceGraphicsPipelineLibraryFeaturesEXT parts = {
      .sType =
          VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GRAPHICS_PIPELINE_LIBRARY_FEATURES_EXT,
      .pNext = &sync2,
      .graphicsPipelineLibrary = VK_TRUE,
  };
  VkPhysicalDeviceDynamicRenderingFeatures dynamic = {
      .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_FEATURES,
      .pNext = g.pipeline_parts ? (void *)&parts : (void *)&sync2,
      .dynamicRendering = VK_TRUE,
  };
  VkPhysicalDeviceTimelineSemaphoreFeatures timeline = {
      .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TIMELINE_SEMAPHORE_FEATURES,
      .pNext = g.dynamic_rendering ? (void *)&dynamic : (void *)&sync2,
      .timelineSemaphore = VK_TRUE,
  };
  // The features for writing to storage from vertex and fragment shaders are
  // enabled when the device has them. On a device without them, vkb_make_shader
  // refuses such a shader.
  VkPhysicalDeviceFeatures supported;
  vkGetPhysicalDeviceFeatures(g.phys, &supported);
  VkPhysicalDeviceFeatures features = {
      .vertexPipelineStoresAndAtomics =
          supported.vertexPipelineStoresAndAtomics,
      .fragmentStoresAndAtomics = supported.fragmentStoresAndAtomics,
  };
  g.vertex_stores = features.vertexPipelineStoresAndAtomics;
  g.fragment_stores = features.fragmentStoresAndAtomics;
  const char *dev_exts[SDL_arraysize(g.device_exts) + 1];
  uint32_t n_dev_exts = 0;
  for (uint32_t i = 0; i < g.n_device_exts; ++i)
    dev_exts[n_dev_exts++] = g.device_exts[i];
  if (window)
    dev_exts[n_dev_exts++] = VK_KHR_SWAPCHAIN_EXTENSION_NAME;
  VkDeviceCreateInfo dci = {
      .sType = VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO,
      .pNext = &timeline,
      .queueCreateInfoCount = 1,
      .pQueueCreateInfos = &qci,
      .enabledExtensionCount = n_dev_exts,
      .ppEnabledExtensionNames = dev_exts,
      .pEnabledFeatures = &features,
  };
#if defined(LUB_HAS_OPENXR)
  if (g.xr) {
    if (!lubxr_create_device(&dci, g.phys, &g.device))
      return false;
  } else
#endif
      if (vkCreateDevice(g.phys, &dci, NULL, &g.device) != VK_SUCCESS) {
    log_error("vk: vkCreateDevice failed");
    return false;
  }
  if (!vkb_load_device_commands())
    return false;
  vkGetDeviceQueue(g.device, g.qfam, 0, &g.queue);

  // D24S8 where supported (matches the d3d12 default), else D32S8.
  {
    VkFormatProperties fp;
    vkGetPhysicalDeviceFormatProperties(g.phys, VK_FORMAT_D24_UNORM_S8_UINT,
                                        &fp);
    g.depth24_fmt = (fp.optimalTilingFeatures &
                     VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT)
                        ? VK_FORMAT_D24_UNORM_S8_UINT
                        : VK_FORMAT_D32_SFLOAT_S8_UINT;
  }

  VkSemaphoreTypeCreateInfo tci = {
      .sType = VK_STRUCTURE_TYPE_SEMAPHORE_TYPE_CREATE_INFO,
      .semaphoreType = VK_SEMAPHORE_TYPE_TIMELINE,
      .initialValue = 0,
  };
  VkSemaphoreCreateInfo sci = {.sType = VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO,
                               .pNext = &tci};
  if (vkCreateSemaphore(g.device, &sci, NULL, &g.timeline) != VK_SUCCESS) {
    log_error("vk: timeline semaphore create failed");
    return false;
  }
  g.fence_next = 1;

  for (int i = 0; i < KFRAMES_IN_FLIGHT; ++i) {
    FrameCtx *f = &g.frames[i];
    VkCommandPoolCreateInfo pci = {
        .sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,
        .flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT,
        .queueFamilyIndex = g.qfam,
    };
    if (vkCreateCommandPool(g.device, &pci, NULL, &f->pool) != VK_SUCCESS) {
      log_error("vk: command pool create failed");
      return false;
    }
    VkCommandBufferAllocateInfo cai = {
        .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
        .commandPool = f->pool,
        .level = VK_COMMAND_BUFFER_LEVEL_PRIMARY,
        .commandBufferCount = 1,
    };
    if (vkAllocateCommandBuffers(g.device, &cai, &f->cmd) != VK_SUCCESS) {
      log_error("vk: command buffer alloc failed");
      return false;
    }
    VkSemaphoreCreateInfo asi = {.sType =
                                     VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO};
    if (vkCreateSemaphore(g.device, &asi, NULL, &f->acquire_sem) !=
        VK_SUCCESS) {
      log_error("vk: acquire semaphore create failed");
      return false;
    }
  }
  if (g.ts_mask && g.ts_period > 0) {
    VkQueryPoolCreateInfo qci = {
        .sType = VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO,
        .queryType = VK_QUERY_TYPE_TIMESTAMP,
        .queryCount = KFRAMES_IN_FLIGHT * GPU_TIME_STAMPS,
    };
    if (vkCreateQueryPool(g.device, &qci, NULL, &g.ts_pool) != VK_SUCCESS) {
      log_error("vk: timestamp query pool create failed; no GPU pass times");
      g.ts_pool = VK_NULL_HANDLE;
    }
  }
  {
    VkCommandPoolCreateInfo pci = {
        .sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,
        .flags = VK_COMMAND_POOL_CREATE_TRANSIENT_BIT,
        .queueFamilyIndex = g.qfam,
    };
    if (vkCreateCommandPool(g.device, &pci, NULL, &g.oneshot_pool) !=
        VK_SUCCESS) {
      log_error("vk: one-shot command pool create failed");
      return false;
    }
  }

#if defined(LUB_HAS_OPENXR)
  if (g.xr) {
    if (!lubxr_start(g.instance, g.phys, g.device, g.qfam,
                     proc->capture.pending))
      return false;
    lubxr_size(&g.sw_w, &g.sw_h);
    g.sc_format = VK_FORMAT_R8G8B8A8_UNORM;
    ImageDesc depth = {.fmt = SGL_PF_DEPTH24_STENCIL8,
                       .w = g.sw_w,
                       .h = g.sw_h,
                       .render_target = true};
    for (int eye = 0; eye < 2; ++eye) {
      g.xr_depth[eye] = (VkbImage *)vkb_make_image(&depth);
      if (!g.xr_depth[eye])
        return false;
    }
  } else
#endif
      if (window && !vkb_create_swapchain())
    return false;
  if (!vkb_make_dummies())
    return false;

  SDL_Log("vk: initialized (%s, %d frames in flight)",
          g.xr     ? "XR"
          : window ? "window"
                   : "no window",
          KFRAMES_IN_FLIGHT);
  return true;
}

// forward decls used by shutdown/dummies
static void vkb_destroy_buffer(BackendBuffer h);
static void vkb_destroy_image(BackendImage h);
static BackendBuffer vkb_make_buffer(SglBufferType type, const void *data,
                                     size_t bytes);

static bool vkb_make_dummies(void) {
  static const uint8_t white[4] = {255, 255, 255, 255};
  ImageDesc id = {
      .fmt = SGL_PF_RGBA8,
      .w = 1,
      .h = 1,
      .data = white,
      .data_bytes = 4,
  };
  g.dummy_tex = (VkbImage *)vkb_make_image(&id);
  for (int fmt = SGL_PF_RGBA8; fmt <= SGL_PF_RGBA32F; ++fmt) {
    VkFormatProperties fp;
    vkGetPhysicalDeviceFormatProperties(g.phys, vkb_format((SglPixelFormat)fmt),
                                        &fp);
    if (!(fp.optimalTilingFeatures & VK_FORMAT_FEATURE_STORAGE_IMAGE_BIT))
      continue;
    ImageDesc sd = {
        .fmt = (SglPixelFormat)fmt,
        .w = 1,
        .h = 1,
        .storage = true,
    };
    g.dummy_storage[fmt] = (VkbImage *)vkb_make_image(&sd);
    if (g.dummy_storage[fmt])
      vkb_transition(g.dummy_storage[fmt], VK_IMAGE_LAYOUT_GENERAL);
  }
  static const uint8_t zeros[256] = {0};
  g.dummy_ubuf =
      (VkbBuffer *)vkb_make_buffer(SGL_BUFFER_UNIFORM, zeros, sizeof(zeros));
  g.dummy_sbuf =
      (VkbBuffer *)vkb_make_buffer(SGL_BUFFER_STORAGE, zeros, sizeof(zeros));
  // Every Vulkan device can use rgba8 as storage
  if (!g.dummy_tex || !g.dummy_storage[SGL_PF_RGBA8] || !g.dummy_ubuf ||
      !g.dummy_sbuf) {
    log_error("vk: dummy resource creation failed");
    return false;
  }
  return true;
}

static void vkb_shutdown(Process *proc) {
  (void)proc;
  vkb_wait_idle();
  for (int eye = 0; eye < 2; ++eye)
    if (g.xr_depth[eye])
      vkb_destroy_image((BackendImage)g.xr_depth[eye]);
  if (g.dummy_tex)
    vkb_destroy_image((BackendImage)g.dummy_tex);
  for (int fmt = SGL_PF_RGBA8; fmt <= SGL_PF_RGBA32F; ++fmt)
    if (g.dummy_storage[fmt])
      vkb_destroy_image((BackendImage)g.dummy_storage[fmt]);
  if (g.dummy_ubuf)
    vkb_destroy_buffer((BackendBuffer)g.dummy_ubuf);
  if (g.dummy_sbuf)
    vkb_destroy_buffer((BackendBuffer)g.dummy_sbuf);
  vkb_destroy_parts(g.parts);
  vkb_free_zombies_now();
  free(g_zombies);
  g_zombies = NULL;
  g_zombie_count = g_zombie_cap = 0;
  for (int i = 0; i < KFRAMES_IN_FLIGHT; ++i) {
    FrameCtx *f = &g.frames[i];
    vkb_arena_release_all(&f->arena);
    for (int p = 0; p < f->desc_pool_count; ++p)
      vkDestroyDescriptorPool(g.device, f->desc_pools[p], NULL);
    free(f->desc_pools);
    free(f->set_cache);
    if (f->acquire_sem)
      vkDestroySemaphore(g.device, f->acquire_sem, NULL);
    if (f->pool)
      vkDestroyCommandPool(g.device, f->pool, NULL);
  }
  if (g.oneshot_pool)
    vkDestroyCommandPool(g.device, g.oneshot_pool, NULL);
  for (int i = 0; i < g.n_render_passes; ++i)
    vkDestroyRenderPass(g.device, g.render_passes[i].pass, NULL);
  vkb_destroy_swapchain();
  if (g.timeline)
    vkDestroySemaphore(g.device, g.timeline, NULL);
  if (g.ts_pool)
    vkDestroyQueryPool(g.device, g.ts_pool, NULL);
#if defined(LUB_HAS_OPENXR)
  if (g.xr)
    lubxr_shutdown();
#endif
  if (g.device) {
    vkb_memory_shutdown();
    vkDestroyDevice(g.device, NULL);
  }
  if (g.surface)
    vkDestroySurfaceKHR(g.instance, g.surface, NULL);
  if (g.messenger) {
    PFN_vkDestroyDebugUtilsMessengerEXT destroy =
        (PFN_vkDestroyDebugUtilsMessengerEXT)vkGetInstanceProcAddr(
            g.instance, "vkDestroyDebugUtilsMessengerEXT");
    if (destroy)
      destroy(g.instance, g.messenger, NULL);
  }
  if (g.instance)
    vkDestroyInstance(g.instance, NULL);
  memset(&g, 0, sizeof(g));
  g_current_pip = NULL;
  g_last_indexed = false;
  memset(g_uniforms, 0, sizeof(g_uniforms));
  memset(&g_bound, 0, sizeof(g_bound));
}

// --- vtable: frame
// -----------------------------------------------------------------

// Read and return the timestamps of the slot's previous frame (call after
// waiting on the slot's fence)
static void vkb_timestamps_resolve(int slot) {
  FrameCtx *f = &g.frames[slot];
  if (!f->ts_count)
    return;
  uint64_t raw[GPU_TIME_STAMPS][2];
  uint64_t ns[GPU_TIME_STAMPS];
  // Indices that were not written stay reset with availability 0 (the written
  // ones can be read even with VK_NOT_READY)
  VkResult r = vkGetQueryPoolResults(
      g.device, g.ts_pool, (uint32_t)slot * GPU_TIME_STAMPS, f->ts_count,
      sizeof raw, raw, sizeof raw[0],
      VK_QUERY_RESULT_64_BIT | VK_QUERY_RESULT_WITH_AVAILABILITY_BIT);
  for (uint32_t i = 0; i < f->ts_count; i++)
    ns[i] =
        (r == VK_SUCCESS || r == VK_NOT_READY) && f->ts_written[i] && raw[i][1]
            ? (uint64_t)((double)(raw[i][0] & g.ts_mask) * g.ts_period)
            : GPU_TIME_NONE;
  gpu_time_resolved(f->ts_frame, ns, f->ts_count);
  memset(f->ts_written, 0, f->ts_count);
  f->ts_count = 0;
}

static bool vkb_timestamp(Process *proc, uint32_t index) {
  (void)proc;
  FrameCtx *f = &g.frames[g.slot];
  if (!g.ts_pool || !g.recording || !f->ts_reset || index >= GPU_TIME_STAMPS)
    return false;
  // The before stamp is where the previous commands start, and the after stamp
  // is where the pass's commands have finished
  vkCmdWriteTimestamp(f->cmd,
                      (index & 1) ? VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT
                                  : VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT,
                      g.ts_pool, (uint32_t)g.slot * GPU_TIME_STAMPS + index);
  f->ts_written[index] = 1;
  if (index + 1 > f->ts_count)
    f->ts_count = index + 1;
  return true;
}

static void vkb_begin_frame(Process *proc, int *out_w, int *out_h) {
  if (g.surface_lost)
    vkb_renew_surface();
  if (g.surface && (proc->pending_resize || g.need_recreate)) {
    proc->pending_resize = false;
    g.need_recreate = false;
    if (!vkb_recreate_swapchain())
      g.need_recreate = true; // minimized etc.; retry next frame
  }

  FrameCtx *f = &g.frames[g.slot];
  vkb_wait_for_fence(f->fence_value);
  vkb_timestamps_resolve(g.slot);
  vkb_drain_zombies();
  vkb_arena_reset(&f->arena);
  // Pools past the last one this slot's previous frame allocated from sat
  // idle; release them so one heavy frame doesn't pin its pools forever.
  while (f->desc_pool_count > f->desc_pool_cur + 1)
    vkDestroyDescriptorPool(g.device, f->desc_pools[--f->desc_pool_count],
                            NULL);
  for (int p = 0; p < f->desc_pool_count; ++p)
    vkResetDescriptorPool(g.device, f->desc_pools[p], 0);
  f->desc_pool_cur = 0;
  vkb_set_cache_reset(f);

  vkResetCommandBuffer(f->cmd, 0);
  VkCommandBufferBeginInfo bi = {
      .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,
      .flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT,
  };
  vkBeginCommandBuffer(f->cmd, &bi);
  g.recording = true;
  f->ts_frame = proc->frame_index;
  f->ts_reset = g.ts_pool && gpu_time_enabled();
  if (f->ts_reset)
    vkCmdResetQueryPool(f->cmd, g.ts_pool, (uint32_t)g.slot * GPU_TIME_STAMPS,
                        GPU_TIME_STAMPS);
  g.acquire_waited = false;
  g.have_acquired = false;
  g_current_pip = NULL;
  memset(&g_bound, 0, sizeof(g_bound));
  g_uniforms_dirty[0] = g_uniforms_dirty[1] = true;
  // Cached uniform allocations point into the previous frame's arena;
  // callers re-apply uniforms every draw, so just invalidate.
  memset(g_uniforms, 0, sizeof(g_uniforms));

#if defined(LUB_HAS_OPENXR)
  if (g.xr && !lubxr_begin_frame())
    proc->quit_requested = true;
#endif
  if (g.xr) {
    *out_w = g.sw_w;
    *out_h = g.sw_h;
  } else if (g.swapchain) {
    process_picture_size(proc, &g.picture_w, &g.picture_h);
    process_main_rect(proc, &g.main_x, &g.main_y, out_w, out_h);
  }
}

// Acquires a swapchain image and records the blit of the main image into it.
// false when there is none to present this frame.
static bool vkb_blit_to_swapchain(VkCommandBuffer cmd, VkbImage *main) {
  if (!g.swapchain || g.need_recreate || g.surface_lost || !main)
    return false;
  VkResult r = vkAcquireNextImageKHR(g.device, g.swapchain, KACQUIRE_TIMEOUT_NS,
                                     g.frames[g.slot].acquire_sem,
                                     VK_NULL_HANDLE, &g.bb_index);
  if (!vkb_surface_ok("vkAcquireNextImageKHR", r))
    return false;
  VkImage sc = g.sc_images[g.bb_index];
  vkb_image_barrier(cmd, main->img, VK_IMAGE_ASPECT_COLOR_BIT, main->layout,
                    VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
  main->layout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
  // Present leaves the contents undefined
  vkb_image_barrier(cmd, sc, VK_IMAGE_ASPECT_COLOR_BIT,
                    VK_IMAGE_LAYOUT_UNDEFINED,
                    VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
  if (main->w != g.picture_w || main->h != g.picture_h) {
    VkClearColorValue black = {.float32 = {0, 0, 0, 1}};
    VkImageSubresourceRange all = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1};
    vkCmdClearColorImage(cmd, sc, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, &black,
                         1, &all);
    vkb_image_barrier(cmd, sc, VK_IMAGE_ASPECT_COLOR_BIT,
                      VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
                      VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
  }
  // The picture has the size of the window but for a density cap, a fixed size
  // and a window that is being resized
  float sx = (float)g.sw_w / (float)g.picture_w;
  float sy = (float)g.sw_h / (float)g.picture_h;
  VkOffset3D from = {SDL_lroundf((float)g.main_x * sx),
                     SDL_lroundf((float)g.main_y * sy), 0};
  VkOffset3D to = {SDL_lroundf((float)(g.main_x + main->w) * sx),
                   SDL_lroundf((float)(g.main_y + main->h) * sy), 1};
  VkImageBlit blit = {
      .srcSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1},
      .srcOffsets = {{0, 0, 0}, {main->w, main->h, 1}},
      .dstSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1},
      .dstOffsets = {from, to},
  };
  vkCmdBlitImage(cmd, main->img, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, sc,
                 VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &blit,
                 VK_FILTER_LINEAR);
  vkb_image_barrier(cmd, sc, VK_IMAGE_ASPECT_COLOR_BIT,
                    VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
                    VK_IMAGE_LAYOUT_PRESENT_SRC_KHR);
  return true;
}

static void vkb_end_frame(Process *proc) {
  if (!g.recording)
    return;
  VkCommandBuffer cmd = g.frames[g.slot].cmd;
  g.have_acquired = vkb_blit_to_swapchain(cmd, (VkbImage *)proc->main_color);
  vkEndCommandBuffer(cmd);
  vkb_submit_cmd(cmd, /*signal_present=*/g.have_acquired);
  g.recording = false;
  if (g_skipped_draws || g_skipped_dispatches) {
    log_error("vk: skipped %d draws and %d dispatches this frame: descriptor "
              "sets or uniforms could not be allocated (last error %d)",
              g_skipped_draws, g_skipped_dispatches, (int)g_desc_error);
    g_skipped_draws = g_skipped_dispatches = 0;
    g_desc_error = VK_SUCCESS;
  }

  if (g.have_acquired) {
    VkPresentInfoKHR pi = {
        .sType = VK_STRUCTURE_TYPE_PRESENT_INFO_KHR,
        .waitSemaphoreCount = 1,
        .pWaitSemaphores = &g.render_done_sems[g.bb_index],
        .swapchainCount = 1,
        .pSwapchains = &g.swapchain,
        .pImageIndices = &g.bb_index,
    };
    vkb_surface_ok("vkQueuePresentKHR", vkQueuePresentKHR(g.queue, &pi));
  }

#if defined(LUB_HAS_OPENXR)
  if (g.xr && !lubxr_end_frame())
    proc->quit_requested = true;
#endif
  g.frames[g.slot].fence_value = g.last_submit_value;
  g.slot = (g.slot + 1) % KFRAMES_IN_FLIGHT;
}

// --- vtable: passes
// ------------------------------------------------------------------

// D3D-style clip space: flip the viewport (negative height) so the front
// face stays clockwise like the d3d12 backend. Scissor stays top-left.
static void vkb_set_viewport_scissor(VkCommandBuffer cmd, int w, int h) {
  VkViewport vp = {0.0f, (float)h, (float)w, -(float)h, 0.0f, 1.0f};
  VkRect2D sc = {{0, 0}, {(uint32_t)w, (uint32_t)h}};
  vkCmdSetViewport(cmd, 0, 1, &vp);
  vkCmdSetScissor(cmd, 0, 1, &sc);
}

static void vkb_begin_pass(Process *proc, const PassBeginDesc *d) {
  (void)proc;
  if (!g.recording)
    return;
  VkCommandBuffer cmd = g.frames[g.slot].cmd;
  VkAttachmentLoadOp load_op = (d->load == SGL_LOAD_LOAD)
                                   ? VK_ATTACHMENT_LOAD_OP_LOAD
                                   : VK_ATTACHMENT_LOAD_OP_CLEAR;

  int nct = d->n_color_targets;
  if (nct > SGL_MAX_COLOR_TARGETS)
    nct = SGL_MAX_COLOR_TARGETS;
  int w = 0, h = 0;
  g.pass_n_colors = 0;
  g.pass_has_depth = false;
  g.pass_n_targets = 0;

  if (nct == 1 && d->targets[0] == 0 && !d->depth_target) {
    // An XR eye.
#if defined(LUB_HAS_OPENXR)
    XrEyeImage image;
    if (!g.xr || d->xr_eye < 0 || !lubxr_eye_image(d->xr_eye, &image))
      return;
    VkbImage *depth = g.xr_depth[image.eye];
    vkb_memory_barrier(cmd);
    vkb_image_barrier(cmd, depth->img, vkb_aspect(depth->vkfmt, false),
                      depth->layout,
                      VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL);
    depth->layout = VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL;
    if (image.first_pass) {
      vkb_image_barrier(cmd, image.image, VK_IMAGE_ASPECT_COLOR_BIT,
                        VK_IMAGE_LAYOUT_UNDEFINED,
                        VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL);
      load_op = VK_ATTACHMENT_LOAD_OP_CLEAR;
    }
    lubxr_mark_rendered(image.eye);
    g.pass_colors[0] = (VkRenderingAttachmentInfo){
        .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
        .imageView = image.view,
        .imageLayout = VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
        .loadOp = load_op,
        .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
    };
    memcpy(g.pass_colors[0].clearValue.color.float32, d->clear[0],
           4 * sizeof(float));
    g.pass_color_fmts[0] = g.sc_format;
    g.pass_n_colors = 1;
    g.pass_depth = (VkRenderingAttachmentInfo){
        .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
        .imageView = depth->attach_view,
        .imageLayout = VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL,
        .loadOp = load_op,
        .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
    };
    g.pass_depth.clearValue.depthStencil.depth = 1.0f;
    g.pass_depth_fmt = depth->vkfmt;
    g.pass_has_depth = true;
    w = g.sw_w;
    h = g.sw_h;
#else
    return;
#endif
  } else {
    // Offscreen pass (color targets and/or depth-only).
    for (int i = 0; i < nct; ++i) {
      VkbImage *im = (VkbImage *)d->targets[i];
      if (!im || !im->img)
        return;
      if (im->layout != VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL) {
        vkb_image_barrier(cmd, im->img, VK_IMAGE_ASPECT_COLOR_BIT, im->layout,
                          VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL);
        im->layout = VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL;
      }
      g.pass_colors[i] = (VkRenderingAttachmentInfo){
          .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
          .imageView = im->attach_view,
          .imageLayout = VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
          .loadOp = load_op,
          .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
      };
      memcpy(g.pass_colors[i].clearValue.color.float32, d->clear[i],
             4 * sizeof(float));
      g.pass_color_fmts[i] = im->vkfmt;
      g.pass_targets[i] = im;
      w = im->w;
      h = im->h;
    }
    g.pass_n_colors = nct;
    g.pass_n_targets = nct;
    if (d->depth_target) {
      VkbImage *di = (VkbImage *)d->depth_target;
      if (!di || !di->img)
        return;
      if (di->layout != VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL) {
        vkb_image_barrier(cmd, di->img, vkb_aspect(di->vkfmt, false),
                          di->layout,
                          VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL);
        di->layout = VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL;
      }
      g.pass_depth = (VkRenderingAttachmentInfo){
          .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
          .imageView = di->attach_view,
          .imageLayout = VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL,
          .loadOp = load_op,
          .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
      };
      g.pass_depth.clearValue.depthStencil.depth = d->clear_depth;
      g.pass_depth_fmt = di->vkfmt;
      g.pass_has_depth = true;
      if (nct == 0) {
        w = di->w;
        h = di->h;
      }
    }
  }

  g.pass_w = w;
  g.pass_h = h;
  g.pass_suspended = false;
  if (!vkb_begin_rendering(/*resume=*/false))
    return;
  vkb_set_viewport_scissor(cmd, w, h);
  g.in_pass = true;
}

static void vkb_end_pass(Process *proc) {
  (void)proc;
  bool ended = g.in_pass && g.recording;
  if (ended && !g.pass_suspended)
    vkb_end_rendering();
  g.in_pass = false;
  g.pass_suspended = false;
  g_current_pip = NULL;
  // Color targets that were drawn are often read as textures in later passes.
  // Transitioning at that draw would interrupt the reading pass to store and
  // reload attachments, so put them in a readable layout here.
  if (ended)
    for (int i = 0; i < g.pass_n_targets; ++i)
      vkb_transition(g.pass_targets[i],
                     VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
  g.pass_n_targets = 0;
}

static void vkb_set_scissor(int x, int y, int w, int h) {
  if (!g.recording || !g.in_pass)
    return;
  if (x < 0) {
    w += x;
    x = 0;
  }
  if (y < 0) {
    h += y;
    y = 0;
  }
  if (w < 0)
    w = 0;
  if (h < 0)
    h = 0;
  VkRect2D sc = {{x, y}, {(uint32_t)w, (uint32_t)h}};
  vkCmdSetScissor(g.frames[g.slot].cmd, 0, 1, &sc);
}

// --- buffers
// ---------------------------------------------------------------------

static VkBufferUsageFlags vkb_buffer_usage(SglBufferType type) {
  VkBufferUsageFlags u =
      VK_BUFFER_USAGE_TRANSFER_DST_BIT | VK_BUFFER_USAGE_TRANSFER_SRC_BIT;
  if (type == SGL_BUFFER_INDEX)
    u |= VK_BUFFER_USAGE_INDEX_BUFFER_BIT;
  if (type == SGL_BUFFER_STORAGE)
    u |= VK_BUFFER_USAGE_STORAGE_BUFFER_BIT;
  if (type == SGL_BUFFER_UNIFORM)
    u |= VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT;
  return u;
}

// Vulkan gives memory that can still hold what another buffer had.
static bool vkb_clear_buffer(VkbBuffer *buf) {
  RecordCtx ctx = vkb_record_begin();
  if (!ctx.ok)
    return false;
  vkb_memory_barrier(ctx.cmd);
  vkCmdFillBuffer(ctx.cmd, buf->buf, 0, VK_WHOLE_SIZE, 0);
  vkb_memory_barrier(ctx.cmd);
  vkb_record_end(&ctx);
  return true;
}

// Copy `data` into `buf` through the per-frame upload arena, in command
// order (draws recorded before the update read the old contents).
static bool vkb_upload_buffer_bytes(VkbBuffer *buf, const void *data,
                                    size_t bytes) {
  UploadAlloc ua;
  if (!vkb_upload_alloc(bytes, 4, &ua))
    return false;
  memcpy(ua.cpu, data, bytes);

  RecordCtx ctx = vkb_record_begin();
  if (!ctx.ok)
    return false;
  vkb_memory_barrier(ctx.cmd);
  VkBufferCopy region = {.srcOffset = ua.offset, .size = bytes};
  vkCmdCopyBuffer(ctx.cmd, ua.buf, buf->buf, 1, &region);
  vkb_memory_barrier(ctx.cmd);
  vkb_record_end(&ctx);
  return true;
}

static BackendBuffer vkb_make_buffer(SglBufferType type, const void *data,
                                     size_t bytes) {
  if (bytes == 0)
    return 0;
  VkbBuffer *buf = (VkbBuffer *)calloc(1, sizeof(VkbBuffer));
  buf->gen = ++g.last_gen;
  buf->bytes = bytes;
  buf->type = type;
  if (!vkb_alloc_buffer(bytes, vkb_buffer_usage(type),
                        VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT, &buf->buf,
                        &buf->mem)) {
    log_error("vk: make_buffer: create failed (%zu bytes)", bytes);
    free(buf);
    return 0;
  }
  if (!(data ? vkb_upload_buffer_bytes(buf, data, bytes)
             : vkb_clear_buffer(buf))) {
    vkDestroyBuffer(g.device, buf->buf, NULL);
    vkb_memory_free(buf->mem);
    free(buf);
    return 0;
  }
  gpu_stats_create(GPU_STAT_BUFFER, bytes);
  return (uintptr_t)buf;
}

static void vkb_update_buffer(BackendBuffer h, const void *data, size_t bytes) {
  VkbBuffer *buf = (VkbBuffer *)h;
  if (!buf || !data || bytes == 0)
    return;
  if (bytes > buf->bytes)
    bytes = buf->bytes;
  vkb_upload_buffer_bytes(buf, data, bytes);
}

static bool vkb_frame_buffer(SglBufferType type, const void *data, size_t bytes,
                             BackendFrameRange *out) {
  (void)type;
  UploadAlloc ua;
  if (!vkb_upload_alloc(bytes, (size_t)g.sb_align, &ua))
    return false;
  memcpy(ua.cpu, data, bytes);
  out->buf = (BackendBuffer)ua.whole;
  out->offset = ua.offset;
  out->bytes = bytes;
  return true;
}

static void vkb_destroy_buffer(BackendBuffer h) {
  VkbBuffer *buf = (VkbBuffer *)h;
  if (!buf)
    return;
  gpu_stats_destroy(GPU_STAT_BUFFER, buf->bytes);
  Zombie z = {0};
  z.buf = buf->buf;
  z.mem = buf->mem;
  vkb_zombie_push(&z);
  free(buf);
}

// --- images
// ----------------------------------------------------------------------

// Vulkan gives memory that can still hold what another image had.
static bool vkb_clear_image(VkbImage *im) {
  RecordCtx ctx = vkb_record_begin();
  if (!ctx.ok)
    return false;
  const VkImageLayout layout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
  VkImageAspectFlags aspect = vkb_aspect(im->vkfmt, false);
  VkImageSubresourceRange all = {aspect, 0, 1, 0, 1};
  vkb_image_barrier(ctx.cmd, im->img, aspect, im->layout, layout);
  if (im->is_depth)
    vkCmdClearDepthStencilImage(ctx.cmd, im->img, layout,
                                &(VkClearDepthStencilValue){0}, 1, &all);
  else
    vkCmdClearColorImage(ctx.cmd, im->img, layout, &(VkClearColorValue){0}, 1,
                         &all);
  im->layout = layout;
  vkb_record_end(&ctx);
  return true;
}

// Copy packed pixel data into `im`. Vulkan buffer-image copies accept tight
// rows (bufferRowLength = 0), so no pitch alignment pass is needed.
static bool vkb_upload_image_bytes(VkbImage *im, const void *data,
                                   size_t bytes) {
  int bpp = pixel_format_bytes(im->fmt);
  size_t need = (size_t)im->w * bpp * (size_t)im->h;
  if (bytes < need) {
    log_error("vk: image upload: %zu bytes < expected %zu", bytes, need);
    return false;
  }
  UploadAlloc ua;
  if (!vkb_upload_alloc(need, 16, &ua))
    return false;
  memcpy(ua.cpu, data, need);

  RecordCtx ctx = vkb_record_begin();
  if (!ctx.ok)
    return false;
  vkb_image_barrier(ctx.cmd, im->img, VK_IMAGE_ASPECT_COLOR_BIT, im->layout,
                    VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
  VkBufferImageCopy region = {
      .bufferOffset = ua.offset,
      .imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1},
      .imageExtent = {(uint32_t)im->w, (uint32_t)im->h, 1},
  };
  vkCmdCopyBufferToImage(ctx.cmd, ua.buf, im->img,
                         VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &region);
  vkb_image_barrier(ctx.cmd, im->img, VK_IMAGE_ASPECT_COLOR_BIT,
                    VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
                    VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
  im->layout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
  vkb_record_end(&ctx);
  return true;
}

static BackendImage vkb_make_image(const ImageDesc *d) {
  if (!d || d->w <= 0 || d->h <= 0)
    return 0;
  VkbImage *im = (VkbImage *)calloc(1, sizeof(VkbImage));
  im->gen = ++g.last_gen;
  im->w = d->w;
  im->h = d->h;
  im->fmt = d->fmt;
  im->vkfmt = vkb_format(d->fmt);
  im->filter = d->filter ? d->filter : SGL_FILTER_LINEAR;
  im->wrap = d->wrap ? d->wrap : SGL_WRAP_REPEAT;
  im->render_target = d->render_target;
  im->storage = d->storage;
  im->is_depth = sgl_is_depth_fmt(d->fmt);
  im->layout = VK_IMAGE_LAYOUT_UNDEFINED;

  VkImageUsageFlags usage = VK_IMAGE_USAGE_SAMPLED_BIT |
                            VK_IMAGE_USAGE_TRANSFER_SRC_BIT |
                            VK_IMAGE_USAGE_TRANSFER_DST_BIT;
  if (im->is_depth) {
    usage |= VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT;
  } else {
    if (d->render_target)
      usage |= VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT;
    if (d->storage)
      usage |= VK_IMAGE_USAGE_STORAGE_BIT;
  }

  VkImageCreateInfo ii = {
      .sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
      .imageType = VK_IMAGE_TYPE_2D,
      .format = im->vkfmt,
      .extent = {(uint32_t)d->w, (uint32_t)d->h, 1},
      .mipLevels = 1,
      .arrayLayers = 1,
      .samples = VK_SAMPLE_COUNT_1_BIT,
      .tiling = VK_IMAGE_TILING_OPTIMAL,
      .usage = usage,
      .initialLayout = VK_IMAGE_LAYOUT_UNDEFINED,
  };
  if (vkCreateImage(g.device, &ii, NULL, &im->img) != VK_SUCCESS) {
    log_error("vk: make_image: create failed (%dx%d fmt=%d)", d->w, d->h,
              (int)d->fmt);
    free(im);
    return 0;
  }
  VkMemoryDedicatedRequirements wants = {
      .sType = VK_STRUCTURE_TYPE_MEMORY_DEDICATED_REQUIREMENTS};
  VkMemoryRequirements2 mr = {.sType = VK_STRUCTURE_TYPE_MEMORY_REQUIREMENTS_2,
                              .pNext = &wants};
  vkGetImageMemoryRequirements2(
      g.device,
      &(VkImageMemoryRequirementsInfo2){
          .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_REQUIREMENTS_INFO_2,
          .image = im->img,
      },
      &mr);
  VkMemoryDedicatedAllocateInfo dedicated = {
      .sType = VK_STRUCTURE_TYPE_MEMORY_DEDICATED_ALLOCATE_INFO,
      .image = im->img,
  };
  if (!vkb_memory_alloc(&mr, &wants, &dedicated,
                        VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT, VKB_MEMORY_IMAGES,
                        &im->mem) ||
      vkBindImageMemory(g.device, im->img, im->mem.mem, im->mem.offset) !=
          VK_SUCCESS) {
    log_error("vk: make_image: memory alloc/bind failed");
    vkDestroyImage(g.device, im->img, NULL);
    vkb_memory_free(im->mem);
    free(im);
    return 0;
  }

  // Sampled/storage view. Depth formats sample through a DEPTH-only aspect
  // view; the attachment view carries the full aspect.
  VkImageViewCreateInfo vi = {
      .sType = VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,
      .image = im->img,
      .viewType = VK_IMAGE_VIEW_TYPE_2D,
      .format = im->vkfmt,
      .subresourceRange = {vkb_aspect(im->vkfmt, true), 0, 1, 0, 1},
  };
  if (vkCreateImageView(g.device, &vi, NULL, &im->view) != VK_SUCCESS) {
    log_error("vk: make_image: view create failed");
    vkDestroyImage(g.device, im->img, NULL);
    vkb_memory_free(im->mem);
    free(im);
    return 0;
  }
  if (im->is_depth) {
    vi.subresourceRange.aspectMask = vkb_aspect(im->vkfmt, false);
    if (vkCreateImageView(g.device, &vi, NULL, &im->attach_view) !=
        VK_SUCCESS) {
      log_error("vk: make_image: attach view create failed");
      vkDestroyImageView(g.device, im->view, NULL);
      vkDestroyImage(g.device, im->img, NULL);
      vkb_memory_free(im->mem);
      free(im);
      return 0;
    }
  } else {
    im->attach_view = im->view;
  }

  VkSamplerCreateInfo si = {
      .sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO,
      .magFilter = im->filter == SGL_FILTER_NEAREST ? VK_FILTER_NEAREST
                                                    : VK_FILTER_LINEAR,
      .minFilter = im->filter == SGL_FILTER_NEAREST ? VK_FILTER_NEAREST
                                                    : VK_FILTER_LINEAR,
      .mipmapMode = VK_SAMPLER_MIPMAP_MODE_NEAREST,
      .addressModeU = im->wrap == SGL_WRAP_CLAMP
                          ? VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE
                          : VK_SAMPLER_ADDRESS_MODE_REPEAT,
      .addressModeV = im->wrap == SGL_WRAP_CLAMP
                          ? VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE
                          : VK_SAMPLER_ADDRESS_MODE_REPEAT,
      .addressModeW = im->wrap == SGL_WRAP_CLAMP
                          ? VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE
                          : VK_SAMPLER_ADDRESS_MODE_REPEAT,
  };
  if (vkCreateSampler(g.device, &si, NULL, &im->sampler) != VK_SUCCESS) {
    log_error("vk: make_image: sampler create failed");
    if (im->attach_view != im->view)
      vkDestroyImageView(g.device, im->attach_view, NULL);
    vkDestroyImageView(g.device, im->view, NULL);
    vkDestroyImage(g.device, im->img, NULL);
    vkb_memory_free(im->mem);
    free(im);
    return 0;
  }

  if (!(d->data ? vkb_upload_image_bytes(im, d->data, d->data_bytes)
                : vkb_clear_image(im))) {
    vkDestroySampler(g.device, im->sampler, NULL);
    if (im->attach_view != im->view)
      vkDestroyImageView(g.device, im->attach_view, NULL);
    vkDestroyImageView(g.device, im->view, NULL);
    vkDestroyImage(g.device, im->img, NULL);
    vkb_memory_free(im->mem);
    free(im);
    return 0;
  }
  gpu_stats_create(GPU_STAT_TEXTURE, gpu_stats_image_bytes(d->fmt, d->w, d->h));
  gpu_stats_create(GPU_STAT_SAMPLER, 0);
  return (uintptr_t)im;
}

static void vkb_update_image(BackendImage h, const void *data, size_t bytes) {
  VkbImage *im = (VkbImage *)h;
  if (!im || !data || bytes == 0)
    return;
  vkb_upload_image_bytes(im, data, bytes);
}

static void vkb_destroy_image(BackendImage h) {
  VkbImage *im = (VkbImage *)h;
  if (!im)
    return;
  gpu_stats_destroy(GPU_STAT_TEXTURE,
                    gpu_stats_image_bytes(im->fmt, im->w, im->h));
  gpu_stats_destroy(GPU_STAT_SAMPLER, 0);
  Zombie z = {0};
  z.img = im->img;
  z.mem = im->mem;
  z.view = im->view;
  z.view2 = im->attach_view != im->view ? im->attach_view : VK_NULL_HANDLE;
  z.sampler = im->sampler;
  vkb_zombie_push(&z);
  free(im);
}

// --- shaders / descriptor set layouts
// ----------------------------------------------
// The SPIR-V is the SHADER_TARGET_SDLGPU output, and spirv_binding
// (spirv_layout.h) decides the set and binding of each resource. Textures and
// samplers are combined descriptors (Sampler2D in the sdlgpu prelude).

static void vkb_set_info_add(SetInfo *sets, int n_sets, SpirvBinding at,
                             VkDescriptorType type,
                             SglPixelFormat storage_fmt) {
  if (at.set < 0 || at.set >= n_sets || at.binding < 0) {
    log_error("vk: resource outside the layout (set %d binding %d)", at.set,
              at.binding);
    return;
  }
  SetInfo *s = &sets[at.set];
  if (s->count >= KSET_MAX_BINDINGS) {
    log_error("vk: set binding cap exceeded");
    return;
  }
  for (int i = 0; i < s->count; ++i)
    if (s->b[i].binding == at.binding)
      return; // same register attributed twice
  s->b[s->count].binding = at.binding;
  s->b[s->count].type = type;
  s->b[s->count].storage_fmt = storage_fmt;
  s->count++;
}

// Places every resource of the reflection at the set and binding spirv_binding
// gives. Graphics uniforms are VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER_DYNAMIC, and
// per-draw uniforms switch by offset only.
static void vkb_collect_sets(const ShaderReflection *r,
                             VkDescriptorType ub_type, SetInfo *sets,
                             int n_sets) {
  for (int i = 0; i < r->ub_count; ++i)
    vkb_set_info_add(sets, n_sets, spirv_binding(r, SPIRV_UNIFORM_BLOCK, i),
                     ub_type, 0);
  for (int i = 0; i < r->tex_count; ++i)
    vkb_set_info_add(sets, n_sets, spirv_binding(r, SPIRV_TEXTURE, i),
                     VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER, 0);
  for (int i = 0; i < r->storage_tex_count; ++i)
    vkb_set_info_add(sets, n_sets, spirv_binding(r, SPIRV_STORAGE_TEX, i),
                     VK_DESCRIPTOR_TYPE_STORAGE_IMAGE,
                     r->storage_texs[i].access_format);
  for (int i = 0; i < r->storage_buf_count; ++i)
    vkb_set_info_add(sets, n_sets, spirv_binding(r, SPIRV_STORAGE_BUF, i),
                     VK_DESCRIPTOR_TYPE_STORAGE_BUFFER, 0);
  // Sorted in ascending binding order because dynamic offsets are passed in
  // binding number order.
  for (int si = 0; si < n_sets; ++si) {
    SetInfo *out = &sets[si];
    for (int i = 1; i < out->count; ++i) {
      SetBindingInfo b = out->b[i];
      int j = i;
      for (; j > 0 && out->b[j - 1].binding > b.binding; --j)
        out->b[j] = out->b[j - 1];
      out->b[j] = b;
    }
  }
}

// Whether the shader declares storage that its stage st can write.
static bool vkb_stage_writes_storage(const ShaderReflection *r,
                                     SglShaderStage st) {
  for (int i = 0; i < r->storage_tex_count; ++i)
    if (r->storage_texs[i].stage == st && !r->storage_texs[i].readonly)
      return true;
  for (int i = 0; i < r->storage_buf_count; ++i)
    if (r->storage_bufs[i].stage == st && !r->storage_bufs[i].readonly)
      return true;
  return false;
}

static bool vkb_create_set_layout(const SetInfo *info,
                                  VkShaderStageFlags stages,
                                  VkDescriptorSetLayout *out) {
  VkDescriptorSetLayoutBinding binds[KSET_MAX_BINDINGS];
  for (int i = 0; i < info->count; ++i) {
    binds[i] = (VkDescriptorSetLayoutBinding){
        .binding = (uint32_t)info->b[i].binding,
        .descriptorType = info->b[i].type,
        .descriptorCount = 1,
        .stageFlags = stages,
    };
  }
  VkDescriptorSetLayoutCreateInfo ci = {
      .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO,
      .bindingCount = (uint32_t)info->count,
      .pBindings = binds,
  };
  return vkCreateDescriptorSetLayout(g.device, &ci, NULL, out) == VK_SUCCESS;
}

// The pipelines linked from the parts have to be destroyed before. A part is in
// use for as long as one of them is, and what is parked first is freed first.
static void vkb_destroy_parts(VkbPart *parts) {
  while (parts) {
    VkbPart *part = parts;
    parts = part->next;
    gpu_stats_destroy(GPU_STAT_PIPELINE_PART, 0);
    Zombie z = {0};
    z.pipe = part->pipe;
    vkb_zombie_push(&z);
    free(part);
  }
}

// The stage of a live shader: that of another one if its code and what it binds
// are the same. resources and uniforms are the sets of the stage.
// NULL if it cannot be made.
static VkbStage *vkb_take_stage(const VkbShader *sh, const uint32_t *code,
                                size_t bytes, int resources, int uniforms) {
  SetInfo sets[4] = {0};
  sets[resources] = sh->sets[resources];
  sets[uniforms] = sh->sets[uniforms];
  for (VkbStage *st = g.stages; st; st = st->next)
    if (st->bytes == bytes && memcmp(st->code, code, bytes) == 0 &&
        memcmp(st->sets, sets, sizeof(sets)) == 0) {
      st->shaders++;
      return st;
    }

  VkbStage *st = (VkbStage *)calloc(1, sizeof(VkbStage));
  uint32_t *copy = (uint32_t *)malloc(bytes);
  VkDescriptorSetLayout dsl[4] = {0};
  dsl[resources] = sh->dsl[resources];
  dsl[uniforms] = sh->dsl[uniforms];
  VkPipelineLayoutCreateInfo pli = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,
      .flags = VK_PIPELINE_LAYOUT_CREATE_INDEPENDENT_SETS_BIT_EXT,
      .setLayoutCount = SDL_arraysize(dsl),
      .pSetLayouts = dsl,
  };
  if (!st || !copy ||
      vkCreatePipelineLayout(g.device, &pli, NULL, &st->layout) != VK_SUCCESS) {
    log_error("vk: the stage of a shader could not be made");
    free(copy);
    free(st);
    return NULL;
  }
  memcpy(copy, code, bytes);
  memcpy(st->sets, sets, sizeof(sets));
  st->code = copy;
  st->bytes = bytes;
  st->shaders = 1;
  st->next = g.stages;
  g.stages = st;
  return st;
}

static void vkb_drop_stage(VkbStage *st) {
  if (!st || --st->shaders > 0)
    return;
  VkbStage **at = &g.stages;
  while (*at != st)
    at = &(*at)->next;
  *at = st->next;
  vkb_destroy_parts(st->parts);
  // Below Vulkan 1.3, a layout has to outlive the pipelines created with it
  Zombie z = {0};
  z.layout = st->layout;
  vkb_zombie_push(&z);
  free(st->code);
  free(st);
}

static void vkb_free_shader_objects(VkbShader *sh) {
  vkb_drop_stage(sh->vertex);
  vkb_drop_stage(sh->fragment);
  Zombie z = {0};
  for (int i = 0; i < 4; ++i)
    z.dsl[i] = sh->dsl[i];
  z.layout = sh->layout;
  z.mods[0] = sh->vs;
  z.mods[1] = sh->fs;
  z.mods[2] = sh->cs;
  z.pipe = sh->compute_pipe;
  vkb_zombie_push(&z);
}

static VkShaderModule vkb_make_module(const uint32_t *code, size_t bytes) {
  VkShaderModuleCreateInfo ci = {
      .sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO,
      .codeSize = bytes,
      .pCode = code,
  };
  VkShaderModule mod = VK_NULL_HANDLE;
  if (vkCreateShaderModule(g.device, &ci, NULL, &mod) != VK_SUCCESS)
    log_error("vk: vkCreateShaderModule failed (%zu bytes)", bytes);
  return mod;
}

static BackendShader vkb_make_shader(const ShaderDesc *d) {
  if (!d)
    return 0;
  VkbShader *sh = (VkbShader *)calloc(1, sizeof(VkbShader));
  if (d->refl)
    sh->refl = *d->refl;

  bool ok = true;
  if (d->cs_spirv) {
    sh->n_sets = 3;
    vkb_collect_sets(&sh->refl, VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER, sh->sets,
                     sh->n_sets);
    for (int i = 0; i < sh->n_sets && ok; ++i)
      ok = vkb_create_set_layout(&sh->sets[i], VK_SHADER_STAGE_COMPUTE_BIT,
                                 &sh->dsl[i]);
  } else {
    if (!d->vs_spirv || !d->fs_spirv) {
      log_error("vk: make_shader: missing vs/fs blob");
      free(sh);
      return 0;
    }
    if ((vkb_stage_writes_storage(&sh->refl, SGL_STAGE_VERTEX) &&
         !g.vertex_stores) ||
        (vkb_stage_writes_storage(&sh->refl, SGL_STAGE_FRAGMENT) &&
         !g.fragment_stores)) {
      log_error("vk: make_shader: the device can't write storage from a vertex "
                "or fragment shader (vertexPipelineStoresAndAtomics / "
                "fragmentStoresAndAtomics)");
      free(sh);
      return 0;
    }
    sh->n_sets = 4;
    vkb_collect_sets(&sh->refl, VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER_DYNAMIC,
                     sh->sets, sh->n_sets);
    ok = vkb_create_set_layout(&sh->sets[SPIRV_SET_VERTEX_RESOURCES],
                               VK_SHADER_STAGE_VERTEX_BIT,
                               &sh->dsl[SPIRV_SET_VERTEX_RESOURCES]) &&
         vkb_create_set_layout(&sh->sets[SPIRV_SET_VERTEX_UNIFORMS],
                               VK_SHADER_STAGE_VERTEX_BIT,
                               &sh->dsl[SPIRV_SET_VERTEX_UNIFORMS]) &&
         vkb_create_set_layout(&sh->sets[SPIRV_SET_FRAGMENT_RESOURCES],
                               VK_SHADER_STAGE_FRAGMENT_BIT,
                               &sh->dsl[SPIRV_SET_FRAGMENT_RESOURCES]) &&
         vkb_create_set_layout(&sh->sets[SPIRV_SET_FRAGMENT_UNIFORMS],
                               VK_SHADER_STAGE_FRAGMENT_BIT,
                               &sh->dsl[SPIRV_SET_FRAGMENT_UNIFORMS]);
  }
  if (!ok) {
    log_error("vk: descriptor set layout create failed");
    vkb_free_shader_objects(sh);
    free(sh);
    return 0;
  }

  bool in_parts = d->is_live && g.pipeline_parts && !d->cs_spirv;
  VkPipelineLayoutCreateInfo pli = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,
      // The layouts of its parts have this too, or they would not go together
      .flags =
          in_parts ? VK_PIPELINE_LAYOUT_CREATE_INDEPENDENT_SETS_BIT_EXT : 0,
      .setLayoutCount = (uint32_t)sh->n_sets,
      .pSetLayouts = sh->dsl,
  };
  if (vkCreatePipelineLayout(g.device, &pli, NULL, &sh->layout) != VK_SUCCESS) {
    log_error("vk: vkCreatePipelineLayout failed");
    vkb_free_shader_objects(sh);
    free(sh);
    return 0;
  }

  if (d->cs_spirv) {
    sh->cs = vkb_make_module(d->cs_spirv, d->cs_bytes);
    if (!sh->cs) {
      vkb_free_shader_objects(sh);
      free(sh);
      return 0;
    }
    VkComputePipelineCreateInfo ci = {
        .sType = VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO,
        .stage = {.sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
                  .stage = VK_SHADER_STAGE_COMPUTE_BIT,
                  .module = sh->cs,
                  .pName = "main"},
        .layout = sh->layout,
    };
    if (vkCreateComputePipelines(g.device, VK_NULL_HANDLE, 1, &ci, NULL,
                                 &sh->compute_pipe) != VK_SUCCESS) {
      log_error("vk: vkCreateComputePipelines failed");
      vkb_free_shader_objects(sh);
      free(sh);
      return 0;
    }
    gpu_stats_create(GPU_STAT_PIPELINE, 0);
    return (uintptr_t)sh;
  }

  sh->vs = vkb_make_module(d->vs_spirv, d->vs_bytes);
  sh->fs = vkb_make_module(d->fs_spirv, d->fs_bytes);
  if (in_parts) {
    sh->vertex =
        vkb_take_stage(sh, d->vs_spirv, d->vs_bytes, SPIRV_SET_VERTEX_RESOURCES,
                       SPIRV_SET_VERTEX_UNIFORMS);
    sh->fragment = vkb_take_stage(sh, d->fs_spirv, d->fs_bytes,
                                  SPIRV_SET_FRAGMENT_RESOURCES,
                                  SPIRV_SET_FRAGMENT_UNIFORMS);
    ok = sh->vertex && sh->fragment;
  }
  if (!sh->vs || !sh->fs || !ok) {
    vkb_free_shader_objects(sh);
    free(sh);
    return 0;
  }
  gpu_stats_create(GPU_STAT_SHADER, 0);
  gpu_stats_create(GPU_STAT_SHADER, 0);
  return (uintptr_t)sh;
}

static void vkb_destroy_shader(BackendShader h) {
  VkbShader *sh = (VkbShader *)h;
  if (!sh)
    return;
  if (sh->compute_pipe)
    gpu_stats_destroy(GPU_STAT_PIPELINE, 0);
  else {
    gpu_stats_destroy(GPU_STAT_SHADER, 0);
    gpu_stats_destroy(GPU_STAT_SHADER, 0);
  }
  vkb_free_shader_objects(sh);
  free(sh);
}

// --- pipelines
// --------------------------------------------------------------------

// Indexed by SglBlendFactor / SglBlendOp value.
static const VkBlendFactor kVkbBlendFactor[] = {
    VK_BLEND_FACTOR_ZERO,
    VK_BLEND_FACTOR_ZERO,
    VK_BLEND_FACTOR_ONE,
    VK_BLEND_FACTOR_SRC_COLOR,
    VK_BLEND_FACTOR_ONE_MINUS_SRC_COLOR,
    VK_BLEND_FACTOR_SRC_ALPHA,
    VK_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA,
    VK_BLEND_FACTOR_DST_COLOR,
    VK_BLEND_FACTOR_ONE_MINUS_DST_COLOR,
    VK_BLEND_FACTOR_DST_ALPHA,
    VK_BLEND_FACTOR_ONE_MINUS_DST_ALPHA,
};
static const VkBlendOp kVkbBlendOp[] = {
    VK_BLEND_OP_ADD,      VK_BLEND_OP_ADD,
    VK_BLEND_OP_SUBTRACT, VK_BLEND_OP_REVERSE_SUBTRACT,
    VK_BLEND_OP_MIN,      VK_BLEND_OP_MAX,
};

static void vkb_blend_state(SglBlend b,
                            VkPipelineColorBlendAttachmentState *out) {
  *out = (VkPipelineColorBlendAttachmentState){
      .blendEnable = b.enabled ? VK_TRUE : VK_FALSE,
      .srcColorBlendFactor = VK_BLEND_FACTOR_ONE,
      .dstColorBlendFactor = VK_BLEND_FACTOR_ZERO,
      .colorBlendOp = VK_BLEND_OP_ADD,
      .srcAlphaBlendFactor = VK_BLEND_FACTOR_ONE,
      .dstAlphaBlendFactor = VK_BLEND_FACTOR_ZERO,
      .alphaBlendOp = VK_BLEND_OP_ADD,
      .colorWriteMask = VK_COLOR_COMPONENT_R_BIT | VK_COLOR_COMPONENT_G_BIT |
                        VK_COLOR_COMPONENT_B_BIT | VK_COLOR_COMPONENT_A_BIT,
  };
  if (!b.enabled)
    return;
  out->srcColorBlendFactor = kVkbBlendFactor[b.src];
  out->dstColorBlendFactor = kVkbBlendFactor[b.dst];
  out->colorBlendOp = kVkbBlendOp[b.op];
  out->srcAlphaBlendFactor = kVkbBlendFactor[b.src_alpha];
  out->dstAlphaBlendFactor = kVkbBlendFactor[b.dst_alpha];
  out->alphaBlendOp = kVkbBlendOp[b.op_alpha];
}

static PipelineState vkb_pipeline_state(const PipelineDesc *d) {
  PipelineState s = {0};
  switch (d->primitive) {
  case SGL_PRIM_LINES:
    s.input.topology = VK_PRIMITIVE_TOPOLOGY_LINE_LIST;
    break;
  case SGL_PRIM_LINE_STRIP:
    s.input.topology = VK_PRIMITIVE_TOPOLOGY_LINE_STRIP;
    break;
  case SGL_PRIM_POINTS:
    s.input.topology = VK_PRIMITIVE_TOPOLOGY_POINT_LIST;
    break;
  case SGL_PRIM_TRIANGLE_STRIP:
    s.input.topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_STRIP;
    break;
  case SGL_PRIM_TRIANGLES:
  default:
    s.input.topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST;
    break;
  }
  s.vertex.cull = d->cull == SGL_CULL_BACK    ? VK_CULL_MODE_BACK_BIT
                  : d->cull == SGL_CULL_FRONT ? VK_CULL_MODE_FRONT_BIT
                                              : VK_CULL_MODE_NONE;
  // What does not look at the depth has the same part in a pass without depth
  if (d->has_depth && (d->depth_test || d->depth_write)) {
    s.fragment.depth_test = VK_TRUE;
    s.fragment.depth_write = d->depth_write ? VK_TRUE : VK_FALSE;
    s.fragment.depth_compare =
        d->depth_test ? VK_COMPARE_OP_LESS_OR_EQUAL : VK_COMPARE_OP_ALWAYS;
  }
  int nct = d->n_color_targets > 0 ? d->n_color_targets : 0;
  if (nct > SGL_MAX_COLOR_TARGETS)
    nct = SGL_MAX_COLOR_TARGETS;
  s.output.n_colors = (uint32_t)nct;
  for (int i = 0; i < nct; ++i)
    s.output.colors[i] = vkb_format(d->color_fmts[i]);
  s.output.depth =
      d->has_depth ? vkb_format(d->depth_fmt) : VK_FORMAT_UNDEFINED;
  vkb_blend_state(d->blend, &s.output.blend);
  return s;
}

// A whole pipeline of the shader, or the part `kind` of one (0: whole). A part
// gets the state it does not take in as well, and the driver ignores that.
static VkPipeline vkb_create_pipeline(const VkbShader *sh,
                                      const PipelineState *s,
                                      VkPipelineLayout layout,
                                      VkGraphicsPipelineLibraryFlagsEXT kind) {
  // Vertex pulling: shaders read vertices from storage buffers, so the
  // pipeline declares no vertex input.
  VkPipelineVertexInputStateCreateInfo vin = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO,
  };
  VkPipelineInputAssemblyStateCreateInfo ia = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO,
      .topology = s->input.topology,
  };
  VkPipelineViewportStateCreateInfo vps = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,
      .viewportCount = 1,
      .scissorCount = 1,
  };
  VkPipelineRasterizationStateCreateInfo rs = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO,
      .polygonMode = VK_POLYGON_MODE_FILL,
      .cullMode = s->vertex.cull,
      // D3D-style: clockwise front, paired with the flipped viewport.
      .frontFace = VK_FRONT_FACE_CLOCKWISE,
      .lineWidth = 1.0f,
  };
  VkPipelineMultisampleStateCreateInfo ms = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO,
      .rasterizationSamples = VK_SAMPLE_COUNT_1_BIT,
  };
  VkPipelineDepthStencilStateCreateInfo ds = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO,
      .depthTestEnable = s->fragment.depth_test,
      .depthWriteEnable = s->fragment.depth_write,
      .depthCompareOp = s->fragment.depth_compare,
  };
  VkPipelineColorBlendAttachmentState blends[SGL_MAX_COLOR_TARGETS];
  for (uint32_t i = 0; i < s->output.n_colors; ++i)
    blends[i] = s->output.blend;
  VkPipelineColorBlendStateCreateInfo cb = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO,
      .attachmentCount = s->output.n_colors,
      .pAttachments = blends,
  };
  VkDynamicState dyn[2] = {VK_DYNAMIC_STATE_VIEWPORT, VK_DYNAMIC_STATE_SCISSOR};
  VkPipelineDynamicStateCreateInfo dyns = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO,
      .dynamicStateCount = 2,
      .pDynamicStates = dyn,
  };
  // Passes never attach stencil (pStencilAttachment stays NULL), so the
  // pipeline's stencil format is UNDEFINED even for D24S8 depth targets.
  VkPipelineRenderingCreateInfo pri = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO,
      .colorAttachmentCount = s->output.n_colors,
      .pColorAttachmentFormats = s->output.colors,
      .depthAttachmentFormat = s->output.depth,
      .stencilAttachmentFormat = VK_FORMAT_UNDEFINED,
  };
  VkGraphicsPipelineLibraryCreateInfoEXT library = {
      .sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_LIBRARY_CREATE_INFO_EXT,
      .pNext = &pri,
      .flags = kind,
  };

  VkPipelineShaderStageCreateInfo stages[2];
  uint32_t n_stages = 0;
  if (!kind ||
      kind == VK_GRAPHICS_PIPELINE_LIBRARY_PRE_RASTERIZATION_SHADERS_BIT_EXT)
    stages[n_stages++] = (VkPipelineShaderStageCreateInfo){
        .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
        .stage = VK_SHADER_STAGE_VERTEX_BIT,
        .module = sh->vs,
        .pName = "main",
    };
  if (!kind || kind == VK_GRAPHICS_PIPELINE_LIBRARY_FRAGMENT_SHADER_BIT_EXT)
    stages[n_stages++] = (VkPipelineShaderStageCreateInfo){
        .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
        .stage = VK_SHADER_STAGE_FRAGMENT_BIT,
        .module = sh->fs,
        .pName = "main",
    };
  // When drawing with VkRenderPass, create it compatible with the render pass
  // for the same format combination (load ops do not affect compatibility).
  VkRenderPass render_pass = VK_NULL_HANDLE;
  if (!g.dynamic_rendering) {
    render_pass = vkb_render_pass((int)s->output.n_colors, s->output.colors,
                                  s->output.depth, VK_ATTACHMENT_LOAD_OP_LOAD);
    if (!render_pass)
      return VK_NULL_HANDLE;
  }
  VkGraphicsPipelineCreateInfo ci = {
      .sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,
      .pNext = kind                  ? (void *)&library
               : g.dynamic_rendering ? (void *)&pri
                                     : NULL,
      .flags = kind ? VK_PIPELINE_CREATE_LIBRARY_BIT_KHR : 0,
      .stageCount = n_stages,
      .pStages = stages,
      .pVertexInputState = &vin,
      .pInputAssemblyState = &ia,
      .pViewportState = &vps,
      .pRasterizationState = &rs,
      .pMultisampleState = &ms,
      .pDepthStencilState = &ds,
      .pColorBlendState = &cb,
      .pDynamicState = &dyns,
      .layout = layout,
      .renderPass = render_pass,
  };
  VkPipeline pipe = VK_NULL_HANDLE;
  if (vkCreateGraphicsPipelines(g.device, VK_NULL_HANDLE, 1, &ci, NULL,
                                &pipe) != VK_SUCCESS)
    log_error("vk: vkCreateGraphicsPipelines failed");
  return pipe;
}

// The part of a pipeline of a live shader. It is created from the state that it
// is told apart by, and from nothing else. So a state that is forgotten here is
// wrong in every picture, and not only when two pipelines share the part.
static VkPipeline vkb_part(VkbShader *sh, const PipelineState *s,
                           VkGraphicsPipelineLibraryFlagBitsEXT kind) {
  PipelineState own = {0};
  VkPipelineLayout layout = VK_NULL_HANDLE;
  VkbPart **parts = &g.parts;
  switch (kind) {
  case VK_GRAPHICS_PIPELINE_LIBRARY_VERTEX_INPUT_INTERFACE_BIT_EXT:
    own.input = s->input;
    break;
  case VK_GRAPHICS_PIPELINE_LIBRARY_PRE_RASTERIZATION_SHADERS_BIT_EXT:
    own.vertex = s->vertex;
    layout = sh->vertex->layout;
    parts = &sh->vertex->parts;
    break;
  case VK_GRAPHICS_PIPELINE_LIBRARY_FRAGMENT_SHADER_BIT_EXT:
    own.fragment = s->fragment;
    layout = sh->fragment->layout;
    parts = &sh->fragment->parts;
    break;
  default:
    own.output = s->output;
    break;
  }
  for (VkbPart *part = *parts; part; part = part->next)
    if (part->kind == kind && memcmp(&part->state, &own, sizeof(own)) == 0)
      return part->pipe;

  VkPipeline pipe = vkb_create_pipeline(sh, &own, layout, kind);
  if (!pipe)
    return VK_NULL_HANDLE;
  VkbPart *part = (VkbPart *)calloc(1, sizeof(VkbPart));
  *part = (VkbPart){.kind = kind, .state = own, .pipe = pipe, .next = *parts};
  *parts = part;
  gpu_stats_create(GPU_STAT_PIPELINE_PART, 0);
  return pipe;
}

static VkPipeline vkb_link_pipeline(VkbShader *sh, const PipelineState *s) {
  static const VkGraphicsPipelineLibraryFlagBitsEXT kinds[] = {
      VK_GRAPHICS_PIPELINE_LIBRARY_VERTEX_INPUT_INTERFACE_BIT_EXT,
      VK_GRAPHICS_PIPELINE_LIBRARY_PRE_RASTERIZATION_SHADERS_BIT_EXT,
      VK_GRAPHICS_PIPELINE_LIBRARY_FRAGMENT_SHADER_BIT_EXT,
      VK_GRAPHICS_PIPELINE_LIBRARY_FRAGMENT_OUTPUT_INTERFACE_BIT_EXT,
  };
  VkPipeline parts[SDL_arraysize(kinds)];
  for (size_t i = 0; i < SDL_arraysize(kinds); ++i) {
    parts[i] = vkb_part(sh, s, kinds[i]);
    if (!parts[i])
      return VK_NULL_HANDLE;
  }
  VkPipelineLibraryCreateInfoKHR libraries = {
      .sType = VK_STRUCTURE_TYPE_PIPELINE_LIBRARY_CREATE_INFO_KHR,
      .libraryCount = SDL_arraysize(parts),
      .pLibraries = parts,
  };
  VkGraphicsPipelineCreateInfo ci = {
      .sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,
      .pNext = &libraries,
      .layout = sh->layout,
  };
  VkPipeline pipe = VK_NULL_HANDLE;
  if (vkCreateGraphicsPipelines(g.device, VK_NULL_HANDLE, 1, &ci, NULL,
                                &pipe) != VK_SUCCESS)
    log_error("vk: the parts of a pipeline could not be linked");
  return pipe;
}

static BackendPipeline vkb_make_pipeline(const PipelineDesc *d) {
  VkbShader *sh = (VkbShader *)d->shader;
  if (!sh) {
    log_error("vk: make_pipeline: null shader");
    return 0;
  }
  VkbPipeline *p = (VkbPipeline *)calloc(1, sizeof(VkbPipeline));
  if (d->refl)
    p->refl = *d->refl;
  p->layout = sh->layout;
  p->n_sets = sh->n_sets;
  memcpy(p->sets, sh->sets, sizeof(p->sets));
  memcpy(p->dsl, sh->dsl, sizeof(p->dsl));

  if (d->is_compute) {
    if (!sh->compute_pipe) {
      log_error("vk: make_pipeline: shader is not compute");
      free(p);
      return 0;
    }
    p->compute_pipe = sh->compute_pipe;
    p->is_compute = true;
    return (uintptr_t)p;
  }

  PipelineState s = vkb_pipeline_state(d);
  p->pipe = sh->vertex ? vkb_link_pipeline(sh, &s)
                       : vkb_create_pipeline(sh, &s, sh->layout, 0);
  if (!p->pipe) {
    free(p);
    return 0;
  }
  gpu_stats_create(GPU_STAT_PIPELINE, 0);
  return (uintptr_t)p;
}

static void vkb_destroy_pipeline(BackendPipeline h) {
  VkbPipeline *p = (VkbPipeline *)h;
  if (!p)
    return;
  if (p->pipe) {
    gpu_stats_destroy(GPU_STAT_PIPELINE, 0);
    Zombie z = {0};
    z.pipe = p->pipe;
    vkb_zombie_push(&z);
  }
  free(p);
}

// --- descriptor sets
// ----------------------------------------------------------------

static VkDescriptorPool vkb_new_desc_pool(void) {
  VkDescriptorPoolSize sizes[5] = {
      {VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER, KDESC_POOL_SETS * 2},
      {VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER, KDESC_POOL_SETS * 2},
      {VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER_DYNAMIC, KDESC_POOL_SETS * 2},
      {VK_DESCRIPTOR_TYPE_STORAGE_BUFFER, KDESC_POOL_SETS / 2},
      {VK_DESCRIPTOR_TYPE_STORAGE_IMAGE, KDESC_POOL_SETS / 2},
  };
  VkDescriptorPoolCreateInfo ci = {
      .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO,
      .maxSets = KDESC_POOL_SETS,
      .poolSizeCount = 5,
      .pPoolSizes = sizes,
  };
  VkDescriptorPool pool = VK_NULL_HANDLE;
  VkResult r = vkCreateDescriptorPool(g.device, &ci, NULL, &pool);
  if (r != VK_SUCCESS) {
    g_desc_error = r;
    return VK_NULL_HANDLE;
  }
  return pool;
}

// Allocate a transient descriptor set from this frame's pools, adding a pool
// when the current ones are full.
static VkDescriptorSet vkb_alloc_set(VkDescriptorSetLayout layout) {
  FrameCtx *f = &g.frames[g.slot];
  for (;;) {
    if (f->desc_pool_cur == f->desc_pool_count) {
      if (f->desc_pool_count == f->desc_pool_cap) {
        int cap = f->desc_pool_cap ? f->desc_pool_cap * 2 : 8;
        VkDescriptorPool *pools =
            realloc(f->desc_pools, (size_t)cap * sizeof(*pools));
        if (!pools)
          return VK_NULL_HANDLE;
        f->desc_pools = pools;
        f->desc_pool_cap = cap;
      }
      VkDescriptorPool pool = vkb_new_desc_pool();
      if (!pool)
        return VK_NULL_HANDLE;
      f->desc_pools[f->desc_pool_count++] = pool;
    }
    VkDescriptorSetAllocateInfo ai = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO,
        .descriptorPool = f->desc_pools[f->desc_pool_cur],
        .descriptorSetCount = 1,
        .pSetLayouts = &layout,
    };
    VkDescriptorSet set = VK_NULL_HANDLE;
    VkResult r = vkAllocateDescriptorSets(g.device, &ai, &set);
    if (r == VK_SUCCESS)
      return set;
    if (r == VK_ERROR_OUT_OF_POOL_MEMORY || r == VK_ERROR_FRAGMENTED_POOL) {
      f->desc_pool_cur++;
      continue;
    }
    g_desc_error = r;
    return VK_NULL_HANDLE;
  }
}

static size_t vkb_set_cache_slot(const SetCacheEntry *table, size_t cap,
                                 VkDescriptorSetLayout dsl, const uint64_t *ids,
                                 int n) {
  uint64_t h = (uint64_t)dsl;
  for (int i = 0; i < n; ++i)
    h = (h ^ ids[i]) * 0x9E3779B97F4A7C15ull;
  size_t mask = cap - 1;
  for (size_t i = (size_t)(h ^ (h >> 32)) & mask;; i = (i + 1) & mask) {
    const SetCacheEntry *e = &table[i];
    if (!e->set || (e->dsl == dsl && e->n == n &&
                    memcmp(e->ids, ids, (size_t)n * sizeof(*ids)) == 0))
      return i;
  }
}

static bool vkb_set_cache_grow(FrameCtx *f) {
  size_t cap = f->set_cache_cap ? f->set_cache_cap * 2 : KSET_CACHE_MIN;
  SetCacheEntry *table = (SetCacheEntry *)calloc(cap, sizeof(*table));
  if (!table)
    return false;
  for (size_t i = 0; i < f->set_cache_cap; ++i) {
    const SetCacheEntry *e = &f->set_cache[i];
    if (e->set)
      table[vkb_set_cache_slot(table, cap, e->dsl, e->ids, e->n)] = *e;
  }
  free(f->set_cache);
  f->set_cache = table;
  f->set_cache_cap = cap;
  return true;
}

static void vkb_set_cache_reset(FrameCtx *f) {
  // Do not keep the size of a single heavy frame.
  if (f->set_cache_cap > KSET_CACHE_MIN &&
      f->set_cache_count * 8 < f->set_cache_cap) {
    free(f->set_cache);
    f->set_cache = NULL;
    f->set_cache_cap = 0;
  } else if (f->set_cache_count > 0) {
    memset(f->set_cache, 0, f->set_cache_cap * sizeof(*f->set_cache));
  }
  f->set_cache_count = 0;
}

// If a set with the same contents has already been allocated this frame, return
// it. A freshly allocated set is returned with *fresh set, so the caller writes
// its contents.
static VkDescriptorSet vkb_cached_set(VkDescriptorSetLayout dsl,
                                      const uint64_t *ids, int n, bool *fresh) {
  FrameCtx *f = &g.frames[g.slot];
  *fresh = true;
  if ((f->set_cache_count + 1) * 2 > f->set_cache_cap &&
      !vkb_set_cache_grow(f) && f->set_cache_count == f->set_cache_cap)
    return vkb_alloc_set(dsl);
  size_t slot = vkb_set_cache_slot(f->set_cache, f->set_cache_cap, dsl, ids, n);
  SetCacheEntry *e = &f->set_cache[slot];
  if (e->set) {
    *fresh = false;
    return e->set;
  }
  VkDescriptorSet set = vkb_alloc_set(dsl);
  if (!set)
    return VK_NULL_HANDLE;
  e->set = set;
  e->dsl = dsl;
  e->n = n;
  memcpy(e->ids, ids, (size_t)n * sizeof(*ids));
  f->set_cache_count++;
  return set;
}

// Scratch for building one set's writes.
typedef struct SetWrites {
  VkWriteDescriptorSet writes[KSET_MAX_BINDINGS];
  VkDescriptorImageInfo imgs[KSET_MAX_BINDINGS];
  VkDescriptorBufferInfo bufs[KSET_MAX_BINDINGS];
  uint64_t ids[KSET_MAX_BINDINGS * 2]; // Generation and range of the objects to
                                       // write (the SetCacheEntry key)
  int count;
} SetWrites;

static void vkb_write_default(SetWrites *w, VkDescriptorSet set,
                              const SetBindingInfo *b) {
  int i = w->count++;
  w->ids[i * 2 + 1] = 0;
  w->writes[i] = (VkWriteDescriptorSet){
      .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
      .dstSet = set,
      .dstBinding = (uint32_t)b->binding,
      .descriptorCount = 1,
      .descriptorType = b->type,
  };
  switch (b->type) {
  case VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER:
    w->imgs[i] = (VkDescriptorImageInfo){
        .sampler = g.dummy_tex->sampler,
        .imageView = g.dummy_tex->view,
        .imageLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,
    };
    w->writes[i].pImageInfo = &w->imgs[i];
    w->ids[i * 2] = g.dummy_tex->gen;
    break;
  case VK_DESCRIPTOR_TYPE_STORAGE_IMAGE: {
    // A shader cannot use a format the device cannot use as storage either, so
    // fill with rgba8
    VkbImage *im = b->storage_fmt >= SGL_PF_RGBA8 &&
                           b->storage_fmt <= SGL_PF_RGBA32F &&
                           g.dummy_storage[b->storage_fmt]
                       ? g.dummy_storage[b->storage_fmt]
                       : g.dummy_storage[SGL_PF_RGBA8];
    w->imgs[i] = (VkDescriptorImageInfo){
        .imageView = im->view,
        .imageLayout = VK_IMAGE_LAYOUT_GENERAL,
    };
    w->writes[i].pImageInfo = &w->imgs[i];
    w->ids[i * 2] = im->gen;
    break;
  }
  case VK_DESCRIPTOR_TYPE_STORAGE_BUFFER:
    w->bufs[i] = (VkDescriptorBufferInfo){
        .buffer = g.dummy_sbuf->buf,
        .range = VK_WHOLE_SIZE,
    };
    w->writes[i].pBufferInfo = &w->bufs[i];
    w->ids[i * 2] = g.dummy_sbuf->gen;
    break;
  default: // uniform buffer
    w->bufs[i] = (VkDescriptorBufferInfo){
        .buffer = g.dummy_ubuf->buf,
        .range = VK_WHOLE_SIZE,
    };
    w->writes[i].pBufferInfo = &w->bufs[i];
    w->ids[i * 2] = g.dummy_ubuf->gen;
    break;
  }
}

static int vkb_write_index_for_binding(SetWrites *w, int binding) {
  for (int i = 0; i < w->count; ++i)
    if ((int)w->writes[i].dstBinding == binding)
      return i;
  return -1;
}

// --- draw state
// -----------------------------------------------------------------------

static void vkb_apply_pipeline(BackendPipeline h) {
  g_current_pip = (VkbPipeline *)h;
  for (int si = 0; si < 2; ++si)
    for (int slot = 0; slot < SGL_MAX_UNIFORM_BLOCKS; ++slot)
      g_uniforms[si][slot].failed = false;
  if (!g_current_pip || !g.recording || g_current_pip->is_compute)
    return;
  if (g_bound.pipe != g_current_pip->pipe) {
    vkCmdBindPipeline(g.frames[g.slot].cmd, VK_PIPELINE_BIND_POINT_GRAPHICS,
                      g_current_pip->pipe);
    g_bound.pipe = g_current_pip->pipe;
  }
  g_uniforms_dirty[0] = g_uniforms_dirty[1] = true;
}

static void vkb_write_set(SetWrites *w, VkDescriptorSet set) {
  for (int i = 0; i < w->count; ++i)
    w->writes[i].dstSet = set;
  vkUpdateDescriptorSets(g.device, (uint32_t)w->count, w->writes, 0, NULL);
}

static void vkb_bind_set(int set_index, VkDescriptorSet set,
                         const uint32_t *offsets, int n_offsets) {
  VkPipelineLayout layout = g_current_pip->layout;
  // When the layout changes, sets bound with the previous layout are not
  // guaranteed to be usable.
  if (g_bound.layout != layout) {
    g_bound.layout = layout;
    memset(g_bound.sets, 0, sizeof(g_bound.sets));
  }
  size_t offset_bytes = (size_t)n_offsets * sizeof(*offsets);
  if (g_bound.sets[set_index] == set &&
      (n_offsets == 0 ||
       memcmp(g_bound.offsets[set_index], offsets, offset_bytes) == 0))
    return;
  vkCmdBindDescriptorSets(g.frames[g.slot].cmd, VK_PIPELINE_BIND_POINT_GRAPHICS,
                          layout, (uint32_t)set_index, 1, &set,
                          (uint32_t)n_offsets, offsets);
  g_bound.sets[set_index] = set;
  if (n_offsets > 0)
    memcpy(g_bound.offsets[set_index], offsets, offset_bytes);
}

static void vkb_apply_bindings(const BindingsDesc *b) {
  if (!g.recording || !g_current_pip)
    return;
  g_bindings_ok = true;
  VkCommandBuffer cmd = g.frames[g.slot].cmd;
  const ShaderReflection *refl = &g_current_pip->refl;

  if (b->ibuf) {
    VkbBuffer *ib = (VkbBuffer *)b->ibuf;
    if (ib && ib->buf) {
      vkCmdBindIndexBuffer(cmd, ib->buf, b->ibuf_offset, VK_INDEX_TYPE_UINT32);
      g_last_indexed = true;
    } else {
      g_last_indexed = false;
    }
  } else {
    g_last_indexed = false;
  }

  if (!b->refl)
    return;

  // Resource sets (0 = vertex, 2 = fragment). Transition sampled images
  // first: barriers suspend the pass, descriptor writes/binds don't care.
  for (int i = 0; i < b->texture_count; ++i) {
    VkbImage *im = (VkbImage *)b->textures[i].image;
    if (im && im->img && im->layout != VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL)
      vkb_transition(im, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
  }
  vkb_pass_resume();

  // Unmatched bindings keep dummy descriptors — the moral equivalent of the
  // d3d12 backend's null SRV writes.
  static const struct {
    int set_index;
    SglShaderStage stage;
  } stages[2] = {{SPIRV_SET_VERTEX_RESOURCES, SGL_STAGE_VERTEX},
                 {SPIRV_SET_FRAGMENT_RESOURCES, SGL_STAGE_FRAGMENT}};
  for (int s = 0; s < 2; ++s) {
    const SetInfo *info = &g_current_pip->sets[stages[s].set_index];
    if (info->count == 0)
      continue;
    SetWrites w;
    w.count = 0;
    for (int i = 0; i < info->count; ++i)
      vkb_write_default(&w, VK_NULL_HANDLE, &info->b[i]);

    for (int i = 0; i < b->texture_count; ++i) {
      if (!b->textures[i].name)
        continue;
      VkbImage *im = (VkbImage *)b->textures[i].image;
      if (!im || !im->img)
        continue;
      for (int j = 0; j < refl->tex_count; ++j) {
        const ShaderTexture *rt = &refl->texs[j];
        if (rt->stage != stages[s].stage ||
            strcmp(rt->name, b->textures[i].name) != 0)
          continue;
        int wi = vkb_write_index_for_binding(
            &w, spirv_binding(refl, SPIRV_TEXTURE, j).binding);
        if (wi >= 0) {
          w.imgs[wi].sampler = im->sampler;
          w.imgs[wi].imageView = im->view;
          w.imgs[wi].imageLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
          w.ids[wi * 2] = im->gen;
        }
        // Keep scanning: the same texture name can appear in both stages.
      }
    }
    for (int i = 0; i < b->storage_buf_count; ++i) {
      if (!b->storage_bufs[i].name)
        continue;
      VkbBuffer *buf = (VkbBuffer *)b->storage_bufs[i].buf;
      if (!buf || !buf->buf)
        continue;
      for (int j = 0; j < refl->storage_buf_count; ++j) {
        const ShaderStorageBuf *sb = &refl->storage_bufs[j];
        // A draw binds read-only storage buffers (writable ones stay
        // placeholder buffers, as on d3d12)
        if (sb->stage != stages[s].stage || !sb->readonly ||
            strcmp(sb->name, b->storage_bufs[i].name) != 0)
          continue;
        int wi = vkb_write_index_for_binding(
            &w, spirv_binding(refl, SPIRV_STORAGE_BUF, j).binding);
        if (wi >= 0) {
          size_t bytes = b->storage_bufs[i].bytes;
          size_t offset = b->storage_bufs[i].offset;
          w.bufs[wi] = (VkDescriptorBufferInfo){
              .buffer = buf->buf,
              .offset = offset,
              .range = bytes ? bytes : VK_WHOLE_SIZE,
          };
          w.ids[wi * 2] = buf->gen;
          w.ids[wi * 2 + 1] = ((uint64_t)offset << 32) | (uint64_t)bytes;
        }
      }
    }
    bool fresh;
    VkDescriptorSet set = vkb_cached_set(
        g_current_pip->dsl[stages[s].set_index], w.ids, w.count * 2, &fresh);
    if (!set) {
      g_bindings_ok = false;
      return;
    }
    if (fresh)
      vkb_write_set(&w, set);
    vkb_bind_set(stages[s].set_index, set, NULL, 0);
  }
}

static void vkb_apply_uniforms(SglShaderStage stage, int slot, const void *data,
                               size_t bytes) {
  if (!g.recording || !g_current_pip || !data || bytes == 0)
    return;
  if (stage == SGL_STAGE_COMPUTE)
    return; // compute uniforms flow through vkb_dispatch
  if (slot < 0 || slot >= SGL_MAX_UNIFORM_BLOCKS)
    return;
  int si = stage == SGL_STAGE_VERTEX ? 0 : 1;
  UploadAlloc ua;
  if (!vkb_upload_alloc(bytes, (size_t)g.ub_align, &ua)) {
    g_uniforms[si][slot].set = false;
    g_uniforms[si][slot].failed = true;
    g_uniforms_dirty[si] = true;
    return;
  }
  memcpy(ua.cpu, data, bytes);
  g_uniforms[si][slot].buf = ua.buf;
  g_uniforms[si][slot].gen = ua.gen;
  g_uniforms[si][slot].off = ua.offset;
  g_uniforms[si][slot].bytes = bytes;
  g_uniforms[si][slot].set = true;
  g_uniforms[si][slot].failed = false;
  g_uniforms_dirty[si] = true;
}

// Binds the vertex and fragment uniform sets that changed.
// Returns false if a set cannot be allocated, or if the upload of a uniform the
// set binds failed.
static bool vkb_flush_uniform_sets(void) {
  static const struct {
    int set_index;
    SglShaderStage stage;
  } stages[2] = {{SPIRV_SET_VERTEX_UNIFORMS, SGL_STAGE_VERTEX},
                 {SPIRV_SET_FRAGMENT_UNIFORMS, SGL_STAGE_FRAGMENT}};
  const ShaderReflection *refl = &g_current_pip->refl;
  for (int si = 0; si < 2; ++si) {
    if (!g_uniforms_dirty[si])
      continue;
    int set_index = stages[si].set_index;
    const SetInfo *info = &g_current_pip->sets[set_index];
    if (info->count == 0) {
      g_uniforms_dirty[si] = false;
      continue;
    }
    // The set holds only the buffer and size, and the offset is passed on each
    // bind.
    SetWrites w;
    w.count = 0;
    uint32_t offsets[SGL_MAX_UNIFORM_BLOCKS] = {0};
    for (int i = 0; i < info->count; ++i)
      vkb_write_default(&w, VK_NULL_HANDLE, &info->b[i]);
    for (int k = 0; k < refl->ub_count; ++k) {
      int slot = refl->ubs[k].slot;
      if (refl->ubs[k].stage != stages[si].stage || slot < 0 ||
          slot >= SGL_MAX_UNIFORM_BLOCKS)
        continue;
      const UniformSlot *u = &g_uniforms[si][slot];
      if (u->failed)
        return false;
      int wi = vkb_write_index_for_binding(
          &w, spirv_binding(refl, SPIRV_UNIFORM_BLOCK, k).binding);
      if (wi < 0 || !u->set)
        continue;
      w.bufs[wi] = (VkDescriptorBufferInfo){
          .buffer = u->buf,
          .range = u->bytes,
      };
      w.ids[wi * 2] = u->gen;
      w.ids[wi * 2 + 1] = u->bytes;
      offsets[wi] = (uint32_t)u->off;
    }
    bool fresh;
    VkDescriptorSet set = vkb_cached_set(g_current_pip->dsl[set_index], w.ids,
                                         w.count * 2, &fresh);
    if (!set)
      return false;
    if (fresh)
      vkb_write_set(&w, set);
    vkb_bind_set(set_index, set, offsets, info->count);
    g_uniforms_dirty[si] = false;
  }
  return true;
}

static void vkb_draw(int base, int count, int instance_count) {
  if (!g.recording || !g.in_pass || !g_current_pip || g_current_pip->is_compute)
    return;
  if (!g_bindings_ok || !vkb_flush_uniform_sets()) {
    g_skipped_draws++;
    return;
  }
  VkCommandBuffer cmd = g.frames[g.slot].cmd;
  uint32_t instances = (uint32_t)(instance_count > 0 ? instance_count : 1);
  if (g_last_indexed)
    vkCmdDrawIndexed(cmd, (uint32_t)count, instances, (uint32_t)base, 0, 0);
  else
    vkCmdDraw(cmd, (uint32_t)count, instances, (uint32_t)base, 0);
}

// --- compute
// -----------------------------------------------------------------------

static void vkb_dispatch(Process *proc, const ComputeDispatchDesc *d) {
  (void)proc;
  if (!g.recording) {
    log_error("vk: dispatch: no open frame");
    return;
  }
  if (g.in_pass) {
    log_error("vk: dispatch: called inside a render pass");
    return;
  }
  VkbPipeline *p = (VkbPipeline *)d->pipeline;
  if (!p || !p->is_compute || !p->compute_pipe) {
    log_error("vk: dispatch: not a compute pipeline");
    return;
  }
  VkCommandBuffer cmd = g.frames[g.slot].cmd;
  const ShaderReflection *refl = d->refl ? d->refl : &p->refl;

  // Layouts first (they carry their own barriers), then one global barrier
  // ordering every prior write against the dispatch.
  for (int i = 0; i < d->texture_count; ++i) {
    VkbImage *im = (VkbImage *)d->textures[i].image;
    if (im && im->img && im->layout != VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL)
      vkb_transition(im, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
  }
  for (int i = 0; i < d->n_storage_textures; ++i) {
    VkbImage *im = (VkbImage *)d->storage_textures[i].image;
    if (im && im->img && im->layout != VK_IMAGE_LAYOUT_GENERAL)
      vkb_transition(im, VK_IMAGE_LAYOUT_GENERAL);
  }
  vkb_memory_barrier(cmd);

  vkCmdBindPipeline(cmd, VK_PIPELINE_BIND_POINT_COMPUTE, p->compute_pipe);

  // Three sets: read-only resources, writable storage, and uniforms.
  // Of the resources passed, only those whose spirv_binding set is this set are
  // written.
  for (int set_index = 0; set_index < p->n_sets; ++set_index) {
    const SetInfo *info = &p->sets[set_index];
    if (info->count == 0)
      continue;
    VkDescriptorSet set = vkb_alloc_set(p->dsl[set_index]);
    if (!set) {
      g_skipped_dispatches++;
      return;
    }
    SetWrites w = {0};
    for (int i = 0; i < info->count; ++i)
      vkb_write_default(&w, set, &info->b[i]);

    for (int i = 0; i < d->uniform_count; ++i) {
      if (!d->uniforms[i].data || d->uniforms[i].bytes == 0)
        continue;
      for (int k = 0; k < refl->ub_count; ++k) {
        const ShaderUniformBlock *ub = &refl->ubs[k];
        if (ub->stage != SGL_STAGE_COMPUTE || ub->slot != d->uniforms[i].slot)
          continue;
        SpirvBinding at = spirv_binding(refl, SPIRV_UNIFORM_BLOCK, k);
        int wi = vkb_write_index_for_binding(&w, at.binding);
        if (at.set == set_index && wi >= 0) {
          UploadAlloc ua;
          if (!vkb_upload_alloc(d->uniforms[i].bytes, (size_t)g.ub_align,
                                &ua)) {
            g_skipped_dispatches++;
            return;
          }
          memcpy(ua.cpu, d->uniforms[i].data, d->uniforms[i].bytes);
          w.bufs[wi] = (VkDescriptorBufferInfo){
              .buffer = ua.buf,
              .offset = ua.offset,
              .range = d->uniforms[i].bytes,
          };
        }
        break;
      }
    }
    for (int i = 0; i < d->texture_count; ++i) {
      if (!d->textures[i].name)
        continue;
      VkbImage *im = (VkbImage *)d->textures[i].image;
      if (!im || !im->img)
        continue;
      for (int k = 0; k < refl->tex_count; ++k) {
        const ShaderTexture *rt = &refl->texs[k];
        if (rt->stage != SGL_STAGE_COMPUTE ||
            strcmp(rt->name, d->textures[i].name) != 0)
          continue;
        SpirvBinding at = spirv_binding(refl, SPIRV_TEXTURE, k);
        int wi = vkb_write_index_for_binding(&w, at.binding);
        if (at.set == set_index && wi >= 0) {
          w.imgs[wi].sampler = im->sampler;
          w.imgs[wi].imageView = im->view;
          w.imgs[wi].imageLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
        }
        break;
      }
    }
    for (int i = 0; i < d->n_storage_textures; ++i) {
      if (!d->storage_textures[i].name)
        continue;
      VkbImage *im = (VkbImage *)d->storage_textures[i].image;
      if (!im || !im->img)
        continue;
      for (int k = 0; k < refl->storage_tex_count; ++k) {
        const ShaderStorageTexture *st = &refl->storage_texs[k];
        if (strcmp(st->name, d->storage_textures[i].name) != 0)
          continue;
        SpirvBinding at = spirv_binding(refl, SPIRV_STORAGE_TEX, k);
        int wi = vkb_write_index_for_binding(&w, at.binding);
        if (at.set == set_index && wi >= 0) {
          w.imgs[wi].sampler = VK_NULL_HANDLE;
          w.imgs[wi].imageView = im->view;
          w.imgs[wi].imageLayout = VK_IMAGE_LAYOUT_GENERAL;
        }
        break;
      }
    }
    for (int i = 0; i < d->n_storage_bufs; ++i) {
      if (!d->storage_bufs[i].name)
        continue;
      VkbBuffer *buf = (VkbBuffer *)d->storage_bufs[i].buf;
      if (!buf || !buf->buf)
        continue;
      for (int k = 0; k < refl->storage_buf_count; ++k) {
        const ShaderStorageBuf *sb = &refl->storage_bufs[k];
        if (strcmp(sb->name, d->storage_bufs[i].name) != 0)
          continue;
        SpirvBinding at = spirv_binding(refl, SPIRV_STORAGE_BUF, k);
        int wi = vkb_write_index_for_binding(&w, at.binding);
        if (at.set == set_index && wi >= 0) {
          size_t bytes = d->storage_bufs[i].bytes;
          w.bufs[wi] = (VkDescriptorBufferInfo){
              .buffer = buf->buf,
              .offset = d->storage_bufs[i].offset,
              .range = bytes ? bytes : VK_WHOLE_SIZE,
          };
        }
        break;
      }
    }
    vkUpdateDescriptorSets(g.device, (uint32_t)w.count, w.writes, 0, NULL);
    vkCmdBindDescriptorSets(cmd, VK_PIPELINE_BIND_POINT_COMPUTE, p->layout,
                            (uint32_t)set_index, 1, &set, 0, NULL);
  }

  vkCmdDispatch(cmd, (uint32_t)d->groups_x, (uint32_t)d->groups_y,
                (uint32_t)d->groups_z);

  // Order the storage writes against subsequent reads and park written
  // textures back in their resting sampled state.
  vkb_memory_barrier(cmd);
  for (int i = 0; i < d->n_storage_textures; ++i) {
    VkbImage *im = (VkbImage *)d->storage_textures[i].image;
    if (im && im->img)
      vkb_transition(im, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
  }
}

// --- readback
// -----------------------------------------------------------------------

// A readback records its copy into the frame command buffer, so it reads
// what the frame recorded before it, and completes with the frame's submit.
// The request keeps the timeline value of that submit; poll checks it and
// only blocks when asked to wait.
typedef struct VkbReadbackRequest {
  VkBuffer buf;
  VkbMemory mem;
  int w, h;
  SglPixelFormat src_fmt;
  uint64_t fence_value; // 0 until the command buffer holding the copy is
                        // submitted
  struct VkbReadbackRequest *next; // in g_frame_readbacks until then
} VkbReadbackRequest;

static VkbReadbackRequest *g_frame_readbacks = NULL;

static void vkb_readbacks_submitted(uint64_t value) {
  while (g_frame_readbacks) {
    VkbReadbackRequest *req = g_frame_readbacks;
    g_frame_readbacks = req->next;
    req->next = NULL;
    req->fence_value = value;
  }
}

static bool vkb_request_readback_image(Process *proc, BackendImage image, int w,
                                       int h, SglPixelFormat src_fmt,
                                       BackendReadback *out) {
  (void)proc;
  if (!out)
    return false;
  *out = 0;
  VkbImage *im = (VkbImage *)image;
  if (!im || !im->img || w <= 0 || h <= 0)
    return false;
  int bpp = pixel_format_readback_bytes(src_fmt);
  if (bpp == 0) {
    log_error("vk: readback: unsupported format %d", (int)src_fmt);
    return false;
  }
  VkbReadbackRequest *req =
      (VkbReadbackRequest *)calloc(1, sizeof(VkbReadbackRequest));
  if (!req)
    return false;
  req->w = w;
  req->h = h;
  req->src_fmt = src_fmt;
  if (!vkb_alloc_buffer((VkDeviceSize)w * bpp * h,
                        VK_BUFFER_USAGE_TRANSFER_DST_BIT,
                        VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT |
                            VK_MEMORY_PROPERTY_HOST_COHERENT_BIT,
                        &req->buf, &req->mem)) {
    log_error("vk: readback: alloc failed");
    free(req);
    return false;
  }

  VkImageLayout prev = im->layout;
  RecordCtx ctx = vkb_record_begin();
  if (!ctx.ok) {
    vkDestroyBuffer(g.device, req->buf, NULL);
    vkb_memory_free(req->mem);
    free(req);
    return false;
  }
  vkb_image_barrier(ctx.cmd, im->img, VK_IMAGE_ASPECT_COLOR_BIT, im->layout,
                    VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
  VkBufferImageCopy region = {
      .imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1},
      .imageExtent = {(uint32_t)w, (uint32_t)h, 1},
  };
  vkCmdCopyImageToBuffer(ctx.cmd, im->img, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL,
                         req->buf, 1, &region);
  VkImageLayout rest = prev == VK_IMAGE_LAYOUT_UNDEFINED
                           ? VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL
                           : prev;
  vkb_image_barrier(ctx.cmd, im->img, VK_IMAGE_ASPECT_COLOR_BIT,
                    VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, rest);
  im->layout = rest;
  VkMemoryBarrier2 host = {
      .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER_2,
      .srcStageMask = VK_PIPELINE_STAGE_2_COPY_BIT,
      .srcAccessMask = VK_ACCESS_2_TRANSFER_WRITE_BIT,
      .dstStageMask = VK_PIPELINE_STAGE_2_HOST_BIT,
      .dstAccessMask = VK_ACCESS_2_HOST_READ_BIT,
  };
  VkDependencyInfo di = {
      .sType = VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
      .memoryBarrierCount = 1,
      .pMemoryBarriers = &host,
  };
  vkCmdPipelineBarrier2(ctx.cmd, &di);
  if (ctx.used_oneshot) {
    vkb_record_end(&ctx); // submits and waits
    req->fence_value = g.last_submit_value;
  } else {
    vkb_record_end(&ctx);
    req->next = g_frame_readbacks;
    g_frame_readbacks = req;
  }
  *out = (BackendReadback)req;
  return true;
}

static ReadbackPollStatus vkb_poll_readback(BackendReadback h, bool wait,
                                            ReadbackResult *out) {
  if (!h || !out)
    return READBACK_POLL_ERROR;
  VkbReadbackRequest *req = (VkbReadbackRequest *)h;
  if (!req->buf)
    return READBACK_POLL_ERROR;
  if (req->fence_value == 0)
    return READBACK_POLL_PENDING;
  uint64_t done = 0;
  vkGetSemaphoreCounterValue(g.device, g.timeline, &done);
  if (done < req->fence_value) {
    if (!wait)
      return READBACK_POLL_PENDING;
    vkb_wait_for_fence(req->fence_value);
  }

  int w = req->w, h_ = req->h;
  size_t src_pitch = (size_t)w * pixel_format_readback_bytes(req->src_fmt);
  size_t dst_stride = (size_t)w * 4;
  uint8_t *rgba = (uint8_t *)malloc(dst_stride * h_);
  if (rgba) {
    pixel_format_to_rgba8(req->src_fmt, req->mem.map, src_pitch, w, h_, rgba);
  } else {
    log_error("vk: readback: out of memory");
  }
  vkDestroyBuffer(g.device, req->buf, NULL);
  vkb_memory_free(req->mem);
  req->buf = VK_NULL_HANDLE;
  if (!rgba)
    return READBACK_POLL_ERROR;
  out->w = w;
  out->h = h_;
  out->stride = (int)dst_stride;
  out->fmt = SGL_PF_RGBA8;
  out->data = rgba;
  out->data_bytes = dst_stride * h_;
  return READBACK_POLL_READY;
}

static void vkb_destroy_readback(BackendReadback h) {
  if (!h)
    return;
  VkbReadbackRequest *req = (VkbReadbackRequest *)h;
  for (VkbReadbackRequest **p = &g_frame_readbacks; *p; p = &(*p)->next) {
    if (*p == req) {
      *p = req->next;
      break;
    }
  }
  if (req->buf) {
    // The copy may still be recorded or running.
    Zombie z = {.buf = req->buf, .mem = req->mem};
    vkb_zombie_push(&z);
  }
  free(req);
}

// --- capture
// -----------------------------------------------------------------------

#if defined(LUB_HAS_OPENXR)
// The eyes side by side, copied into one readback like
// vkb_request_readback_image does with an image.
static XrCapture vkb_request_xr_capture(Process *proc, BackendReadback *out) {
  (void)proc;
  *out = 0;
  if (!g.xr)
    return XR_CAPTURE_NONE;
  XrEyeImage eyes[2];
  if (!g.recording || !lubxr_rendered() || !lubxr_eye_image(0, &eyes[0]) ||
      !lubxr_eye_image(1, &eyes[1]))
    return XR_CAPTURE_LATER;
  int w = g.sw_w, h = g.sw_h;
  VkbReadbackRequest *req =
      (VkbReadbackRequest *)calloc(1, sizeof(VkbReadbackRequest));
  if (!req)
    return XR_CAPTURE_LATER;
  req->w = w * 2;
  req->h = h;
  req->src_fmt = SGL_PF_RGBA8;
  if (!vkb_alloc_buffer((VkDeviceSize)req->w * 4 * h,
                        VK_BUFFER_USAGE_TRANSFER_DST_BIT,
                        VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT |
                            VK_MEMORY_PROPERTY_HOST_COHERENT_BIT,
                        &req->buf, &req->mem)) {
    log_error("vk: XR capture: readback alloc failed");
    free(req);
    return XR_CAPTURE_LATER;
  }
  VkCommandBuffer cmd = g.frames[g.slot].cmd;
  for (int eye = 0; eye < 2; ++eye) {
    vkb_image_barrier(cmd, eyes[eye].image, VK_IMAGE_ASPECT_COLOR_BIT,
                      VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
                      VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    VkBufferImageCopy region = {
        .bufferOffset = (VkDeviceSize)eye * w * 4,
        .bufferRowLength = (uint32_t)req->w,
        .imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1},
        .imageExtent = {(uint32_t)w, (uint32_t)h, 1},
    };
    vkCmdCopyImageToBuffer(cmd, eyes[eye].image,
                           VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, req->buf, 1,
                           &region);
    vkb_image_barrier(cmd, eyes[eye].image, VK_IMAGE_ASPECT_COLOR_BIT,
                      VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL,
                      VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL);
  }
  VkMemoryBarrier2 host = {
      .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER_2,
      .srcStageMask = VK_PIPELINE_STAGE_2_COPY_BIT,
      .srcAccessMask = VK_ACCESS_2_TRANSFER_WRITE_BIT,
      .dstStageMask = VK_PIPELINE_STAGE_2_HOST_BIT,
      .dstAccessMask = VK_ACCESS_2_HOST_READ_BIT,
  };
  VkDependencyInfo di = {
      .sType = VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
      .memoryBarrierCount = 1,
      .pMemoryBarriers = &host,
  };
  vkCmdPipelineBarrier2(cmd, &di);
  req->next = g_frame_readbacks;
  g_frame_readbacks = req;
  *out = (BackendReadback)req;
  return XR_CAPTURE_STARTED;
}
#endif

const RenderBackend g_backend_vulkan = {
    .name = "vulkan",
    .init = vkb_init,
    .shutdown = vkb_shutdown,
    .begin_frame = vkb_begin_frame,
    .end_frame = vkb_end_frame,
    .make_buffer = vkb_make_buffer,
    .make_image = vkb_make_image,
    .make_shader = vkb_make_shader,
    .make_pipeline = vkb_make_pipeline,
    .destroy_buffer = vkb_destroy_buffer,
    .destroy_image = vkb_destroy_image,
    .destroy_shader = vkb_destroy_shader,
    .destroy_pipeline = vkb_destroy_pipeline,
    .update_buffer = vkb_update_buffer,
    .update_image = vkb_update_image,
    .frame_buffer = vkb_frame_buffer,
    .begin_pass = vkb_begin_pass,
    .end_pass = vkb_end_pass,
    .apply_pipeline = vkb_apply_pipeline,
    .apply_bindings = vkb_apply_bindings,
    .apply_uniforms = vkb_apply_uniforms,
    .draw = vkb_draw,
    .set_scissor = vkb_set_scissor,
    .dispatch = vkb_dispatch,
    .request_readback_image = vkb_request_readback_image,
    .poll_readback = vkb_poll_readback,
    .destroy_readback = vkb_destroy_readback,
    .main_format = SGL_PF_RGBA8,
#if defined(LUB_HAS_OPENXR)
    .request_xr_capture = vkb_request_xr_capture,
#endif
    .timestamp = vkb_timestamp,
};
