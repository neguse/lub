// D3D12 backend (Windows default, C++ because D3D12 is a COM API; the vtable
// g_backend_d3d12 is extern "C").
//
// Implements the RenderBackend vtable directly on D3D12 with no wrapper lib;
// explicit synchronization, descriptor heaps, and resource layouts stay inside
// this file.
//
//   * Runtime: DirectX 12 Agility SDK (NuGet Microsoft.Direct3D.D3D12 fetched
//     into third_party/d3d12agility/ by CMake). The executable exports
//     D3D12SDKVersion / D3D12SDKPath and ships D3D12/D3D12Core.dll beside it;
//     hosts without those exports (.NET execution) request the same SDK via
//     ID3D12SDKConfiguration1::CreateDeviceFactory and fall back to inbox
//     D3D12 if unavailable (Windows 10 1909+). -DLUB_FETCH_WARP=ON copies
//     NuGet d3d10warp.dll next to the exe for testing newer WARP (CI golden
//     uses inbox WARP). Debug builds or LUB_D3D12_DEBUG=1 enable the debug
//     layer and drain ID3D12InfoQueue warnings/errors to SDL_Log each frame
//     and at shutdown.
//   * Shaders (SHADER_TARGET_D3D12): Slang compiles VS+FS linked into one
//     program as DXIL (sm_6_0 via dxcompiler.dll; DXC 1.8.2502+ signs DXIL
//     without dxil.dll) so inter-stage varyings match by register position
//     (SV_Position must be last in VS output) and b/t/s/u registers are unique
//     across the program. Reflection slots are HLSL register indices as-is.
//   * Frame model: single direct queue, kFramesInFlight = 2, DXGI flip-discard
//     swapchain (3 buffers, R8G8B8A8_UNORM) + default D24_UNORM_S8_UINT depth.
//     One graphics command list stays open from begin_frame to end_frame;
//     passes, copies, and compute all record into it so in-order execution
//     reproduces SDL_GPU "cycle" semantics for mid-frame updates.
//     pending_resize drains all in-flight frames at the start of begin_frame.
//   * Binding model: uniforms are 256B-aligned suballocations from the
//     per-frame upload arena bound as root CBVs (GPU VA). Root signatures are
//     built per shader from ShaderReflection (root CBVs + SRV table t0..N +
//     one sampler table per s register from a 4-entry (filter, wrap) heap +
//     UAV table u0..N for compute, all SHADER_VISIBILITY_ALL). Draw SRV tables
//     are deduplicated per frame slot by the sequence of (gen, range) views;
//     the shader-visible CBV_SRV_UAV heap doubles on overflow while keeping
//     the previous heap alive until frame completion. PSO, root signature,
//     topology, index buffer, and descriptor tables are skipped when unchanged.
//     Depth formats use typeless resources with separate DSV/SRV views so
//     shadow maps can be sampled.
//   * Resources & sync: Enhanced Barriers via CreateCommittedResource3
//     (ID3D12Device10; init fails without EnhancedBarriersSupported and falls
//     back to sdlgpu). Buffers have no layout and are ordered by global
//     barriers (SYNC_ALL / ACCESS_COMMON). Textures rest in
//     DIRECT_QUEUE_COMMON for sampling, storage, and copies, transitioning to
//     RENDER_TARGET / DEPTH_STENCIL_WRITE only inside a pass (swapchain
//     buffers rest in PRESENT; default depth stays in DEPTH_STENCIL_WRITE).
//     Destroys are deferred by fence value and drained in begin_frame.
//   * Readback, capture & GPU timestamps: readback records copies into the
//     frame list and polls the end_frame fence (waiting only at frame N+2 in
//     fixed-latency mode; outside a frame uses a one-shot submit). Capture
//     copies the backbuffer and flushes before present
//     (capture_before_end_frame = true). Pass timings (Sys.TakeGpuPasses)
//     bracket passes with timestamp EndQuery, resolve before closing the list,
//     and read back once begin_frame waits on that slot's fence.
#include "app.h"
#include "backend.h"
#include "gpu_stats.h"
#include "gpu_time.h"
#include "stb_image_write.h"

#include <SDL3/SDL.h>

// initguid.h must come before the D3D headers so the CLSID / IID constants
// they declare (CLSID_D3D12SDKConfiguration and friends) get storage here.
#include <initguid.h>

#include <d3d12.h>
#include <d3d12sdklayers.h>
#include <dxgi1_6.h>
#include <wrl/client.h>

#include <limits.h>
#include <memory>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <utility>
#include <vector>

// Agility SDK opt-in. D3D12 reads these two exports from the process
// executable and, when they name an SDK it can find, loads D3D12/D3D12Core.dll
// from next to the exe instead of the inbox runtime (CMake stages the DLL
// there). lub_objs is linked into lub.exe, where the exports matter, and
// into lub.dll, where D3D12 ignores them; that host goes through
// dx_create_device below instead.
extern "C" {
__declspec(dllexport) extern const UINT D3D12SDKVersion = D3D12_SDK_VERSION;
__declspec(dllexport) extern const char *D3D12SDKPath = ".\\D3D12\\";
}

using Microsoft::WRL::ComPtr;

namespace {

constexpr int kFramesInFlight = 2;
constexpr int kSwapchainBuffers = 3;
constexpr DXGI_FORMAT kSwapchainFormat = DXGI_FORMAT_R8G8B8A8_UNORM;
// pass.c reports SGL_PF_DEPTH24_STENCIL8 as the swapchain pass depth format
// (pipeline cache key), so the default depth buffer has to match it.
constexpr DXGI_FORMAT kDefaultDepthFormat = DXGI_FORMAT_D24_UNORM_S8_UINT;
constexpr UINT kRtvHeapCap = 256;
constexpr UINT kDsvHeapCap = 64;
// Shader-visible CBV_SRV_UAV heap per frame slot: starts at kSrvHeapInitial
// and doubles when a frame needs more, up to the tier-1 limit.
constexpr UINT kSrvHeapInitial = 4096;
constexpr UINT kSrvHeapMax = 1000000;
// Each sampler register is its own one-descriptor table pointing at one of
// the four (filter, wrap) samplers written once at init.
constexpr int kMaxSamplerRegs = 16;
constexpr UINT kSamplerCount = 4;
constexpr int kMaxRootParams = SGL_MAX_UNIFORM_BLOCKS + 2 + kMaxSamplerRegs;
// Upper limit on the number of t registers in an SRV table (t0..t127 in D3D).
constexpr int kMaxSrvSlots = D3D12_COMMONSHADER_INPUT_RESOURCE_SLOT_COUNT;
constexpr size_t kTableCacheMin = 256; // Power of 2

// --- upload arena -----------------------------------------------------------
// Per-frame transient upload memory (uniforms, buffer/texture updates).
// Chunked linear allocator over UPLOAD-heap resources; reset when the frame
// slot's fence has passed. Oversized requests get a dedicated chunk. Chunks the
// slot's previous frame did not use are released on reset so a one-off spike
// (initial texture uploads) doesn't pin memory forever.
struct DxBuffer {
  ComPtr<ID3D12Resource> res;
  uint64_t gen = 0;
  size_t bytes = 0;
  SglBufferType type = SGL_BUFFER_STORAGE;
};

struct UploadAlloc {
  ID3D12Resource *res;
  size_t offset;
  uint8_t *cpu;
  D3D12_GPU_VIRTUAL_ADDRESS gpu;
  DxBuffer *whole;
};

struct UploadChunk {
  ComPtr<ID3D12Resource> res;
  uint8_t *map = nullptr;
  size_t cap = 0;
  size_t off = 0;
  // What frame_buffer ranges point to. Does not move when chunks grows.
  std::unique_ptr<DxBuffer> whole;
};

struct UploadArena {
  std::vector<UploadChunk> chunks;
  size_t base_chunk_size = 4 * 1024 * 1024;

  void reset() {
    size_t kept = 0;
    for (size_t i = 0; i < chunks.size(); ++i) {
      if (i > 0 && chunks[i].off == 0)
        continue; // ComPtr releases it below
      chunks[i].off = 0;
      if (kept != i)
        std::swap(chunks[kept], chunks[i]);
      ++kept;
    }
    chunks.resize(kept);
  }
  void release_all() { chunks.clear(); }
};

// --- descriptor free-list heap ----------------------------------------------
struct CpuDescHeap {
  ComPtr<ID3D12DescriptorHeap> heap;
  UINT stride = 0;
  UINT cap = 0;
  std::vector<UINT> free_list;
  UINT next = 0;

  bool init(ID3D12Device *dev, D3D12_DESCRIPTOR_HEAP_TYPE type, UINT capacity) {
    D3D12_DESCRIPTOR_HEAP_DESC d = {};
    d.Type = type;
    d.NumDescriptors = capacity;
    if (FAILED(dev->CreateDescriptorHeap(&d, IID_PPV_ARGS(&heap))))
      return false;
    stride = dev->GetDescriptorHandleIncrementSize(type);
    cap = capacity;
    return true;
  }
  // Returns descriptor index or UINT_MAX when full.
  UINT alloc() {
    if (!free_list.empty()) {
      UINT i = free_list.back();
      free_list.pop_back();
      return i;
    }
    if (next < cap)
      return next++;
    return UINT_MAX;
  }
  void free(UINT idx) {
    if (idx != UINT_MAX)
      free_list.push_back(idx);
  }
  D3D12_CPU_DESCRIPTOR_HANDLE cpu(UINT idx) const {
    D3D12_CPU_DESCRIPTOR_HANDLE h = heap->GetCPUDescriptorHandleForHeapStart();
    h.ptr += (SIZE_T)idx * stride;
    return h;
  }
};

// --- per-frame context -------------------------------------------------------

// The view written to one t register of an SRV table.
// id is the generation of the underlying object; DxImage / DxBuffer addresses
// cannot be keys because another object reuses them after release.
struct SrvSlotKey {
  uint64_t id;     // 0 is the null descriptor
  uint64_t first;  // FirstElement of the buffer
  uint64_t layout; // For buffers NumElements << 32 | StructureByteStride, 0 for
                   // images
};

// One entry in the map of SRV tables written to the frame slot's heap.
// keys are the n items from key_off in TableCache::keys.
struct TableCacheEntry {
  uint32_t epoch = 0; // In use only when equal to TableCache::epoch
  int n = 0;
  uint64_t hash = 0;
  size_t key_off = 0;
  UINT64 gpu = 0;
};

// Reuse SRV tables with the same sequence of views within a single frame (open
// addressing). The tables live in the frame slot's heap, so empty this when the
// heap is reset or switched.
struct TableCache {
  std::vector<TableCacheEntry> entries;
  std::vector<SrvSlotKey> keys;
  size_t count = 0;
  uint32_t epoch = 1;
};

struct FrameCtx {
  ComPtr<ID3D12CommandAllocator> alloc;
  uint64_t fence_value = 0;
  UploadArena upload;
  ComPtr<ID3D12DescriptorHeap> srv_heap;
  UINT srv_cap = 0;
  UINT srv_used = 0;
  TableCache tables;
  // GPU timestamps (gpu_time.h): this slot's frame, the count of written
  // indices and their marks, whether to write timestamps, and whether they were
  // copied to the readback buffer
  uint64_t ts_frame = 0;
  uint32_t ts_count = 0;
  uint8_t ts_written[GPU_TIME_STAMPS] = {};
  bool ts_on = false;
  bool ts_resolved = false;
};

// --- resource wrappers -------------------------------------------------------
struct DxImage {
  ComPtr<ID3D12Resource> res;
  uint64_t gen = 0;
  int w = 0, h = 0;
  SglPixelFormat fmt = SGL_PF_RGBA8;
  DXGI_FORMAT dxgi = DXGI_FORMAT_R8G8B8A8_UNORM;
  SglFilter filter = SGL_FILTER_LINEAR;
  SglWrap wrap = SGL_WRAP_REPEAT;
  bool render_target = false;
  bool storage = false;
  bool is_depth = false;
  UINT rtv = UINT_MAX; // index into rtv heap (render targets)
  UINT dsv = UINT_MAX; // index into dsv heap (depth targets)
};

// --- global state ------------------------------------------------------------
struct Dx12State {
  Process *proc = nullptr;
  ComPtr<IDXGIFactory4> factory;
  ComPtr<ID3D12Device> device;
  ComPtr<ID3D12Device10> device10; // CreateCommittedResource3 (layouts)
  ComPtr<ID3D12CommandQueue> queue;
  ComPtr<IDXGISwapChain3> swapchain;
  ComPtr<ID3D12GraphicsCommandList7> cl;
  bool recording = false;
  uint64_t last_gen = 0; // Advanced each time an object is created

  ComPtr<ID3D12Fence> fence;
  uint64_t fence_next = 1;
  HANDLE fence_event = nullptr;

  // GPU timestamp queries (GPU_TIME_STAMPS per slot) and the per-slot readback
  // destinations. Empty if the queue has no timestamps
  ComPtr<ID3D12QueryHeap> ts_heap;
  ComPtr<ID3D12Resource> ts_readback[kFramesInFlight];
  double ts_ns_per_tick = 0;

  FrameCtx frames[kFramesInFlight];
  int slot = 0;

  ComPtr<ID3D12Resource> backbuffers[kSwapchainBuffers];
  UINT bb_rtv[kSwapchainBuffers] = {};
  UINT bb_index = 0;
  int sw_w = 0, sw_h = 0;

  ComPtr<ID3D12Resource> depth;
  UINT depth_dsv = UINT_MAX;
  int depth_w = 0, depth_h = 0;

  CpuDescHeap rtv_heap;
  CpuDescHeap dsv_heap;

  UINT srv_stride = 0;
  ComPtr<ID3D12DescriptorHeap> smp_heap; // kSamplerCount fixed samplers
  UINT smp_stride = 0;

  // Current pass state.
  bool in_pass = false;
  int pass_w = 0, pass_h = 0;
  // Attachments of the open pass; end_pass moves them back to their
  // resting layout.
  bool pass_swapchain = false;
  DxImage *pass_colors[SGL_MAX_COLOR_TARGETS] = {};
  int pass_n_colors = 0;
  DxImage *pass_depth = nullptr;

  // Set when capture already closed+executed this frame's list; end_frame
  // then only presents and signals.
  bool submitted_before_present = false;

  // Non-null when the debug layer is on; drained into SDL_Log every frame,
  // at shutdown and after failures.
  ComPtr<ID3D12InfoQueue> info_queue;
};

Dx12State g;

void dx_drain_zombies();
void dx_readbacks_submitted(uint64_t fence_value);
void dx_end_pass(Process *proc);
bool dx_init_descriptor_heaps();
void dx_set_descriptor_heaps();
void dx_reset_bound_state();
void dx_table_cache_reset(TableCache &c, bool shrink);

// Dump pending debug-layer messages (no-op without LUB_D3D12_DEBUG), each
// with its severity.
void dx_log_debug_messages(const char *context) {
  static const char *const kSeverity[] = {"CORRUPTION", "ERROR", "WARNING",
                                          "INFO", "MESSAGE"};
  if (!g.info_queue)
    return;
  UINT64 n = g.info_queue->GetNumStoredMessages();
  for (UINT64 i = 0; i < n; ++i) {
    SIZE_T len = 0;
    g.info_queue->GetMessage(i, nullptr, &len);
    if (!len)
      continue;
    D3D12_MESSAGE *m = (D3D12_MESSAGE *)malloc(len);
    if (!m)
      break;
    if (SUCCEEDED(g.info_queue->GetMessage(i, m, &len))) {
      unsigned sev = (unsigned)m->Severity;
      SDL_Log("d3d12[%s] %s: %s", context, sev < 5 ? kSeverity[sev] : "?",
              m->pDescription);
    }
    free(m);
  }
  g.info_queue->ClearStoredMessages();
}

// Draws and dispatches skipped this frame because their descriptors or
// uniforms could not be allocated; dx_end_frame logs one line for a frame
// that skipped any.
int g_skipped_draws = 0;
int g_skipped_dispatches = 0;

// -----------------------------------------------------------------------------

void dx_wait_for_fence(uint64_t value) {
  if (g.fence->GetCompletedValue() >= value)
    return;
  g.fence->SetEventOnCompletion(value, g.fence_event);
  WaitForSingleObject(g.fence_event, INFINITE);
}

void dx_wait_idle() {
  if (!g.queue || !g.fence)
    return;
  uint64_t v = g.fence_next++;
  g.queue->Signal(g.fence.Get(), v);
  dx_wait_for_fence(v);
}

// Enhanced barriers. Buffers have no layout, so ordering them is one global
// barrier. Textures rest in DIRECT_QUEUE_COMMON, where sampling, storage
// (UAV) and copies are all allowed, and only change layout while they are
// bound as an attachment; the swapchain buffer rests in PRESENT.
void dx_global_barrier(ID3D12GraphicsCommandList7 *cl) {
  D3D12_GLOBAL_BARRIER gb = {};
  gb.SyncBefore = D3D12_BARRIER_SYNC_ALL;
  gb.SyncAfter = D3D12_BARRIER_SYNC_ALL;
  gb.AccessBefore = D3D12_BARRIER_ACCESS_COMMON;
  gb.AccessAfter = D3D12_BARRIER_ACCESS_COMMON;
  D3D12_BARRIER_GROUP grp = {};
  grp.Type = D3D12_BARRIER_TYPE_GLOBAL;
  grp.NumBarriers = 1;
  grp.pGlobalBarriers = &gb;
  cl->Barrier(1, &grp);
}

void dx_texture_barrier(ID3D12GraphicsCommandList7 *cl, ID3D12Resource *res,
                        D3D12_BARRIER_SYNC sync_before,
                        D3D12_BARRIER_ACCESS access_before,
                        D3D12_BARRIER_LAYOUT layout_before,
                        D3D12_BARRIER_SYNC sync_after,
                        D3D12_BARRIER_ACCESS access_after,
                        D3D12_BARRIER_LAYOUT layout_after) {
  D3D12_TEXTURE_BARRIER tb = {};
  tb.SyncBefore = sync_before;
  tb.SyncAfter = sync_after;
  tb.AccessBefore = access_before;
  tb.AccessAfter = access_after;
  tb.LayoutBefore = layout_before;
  tb.LayoutAfter = layout_after;
  tb.pResource = res;
  tb.Subresources.IndexOrFirstMipLevel = 0xffffffffu; // every subresource
  tb.Flags = D3D12_TEXTURE_BARRIER_FLAG_NONE;
  D3D12_BARRIER_GROUP grp = {};
  grp.Type = D3D12_BARRIER_TYPE_TEXTURE;
  grp.NumBarriers = 1;
  grp.pTextureBarriers = &tb;
  cl->Barrier(1, &grp);
}

// Attachment entry / exit. The resting side is "everything before / after"
// so the layout change also orders the pass against surrounding work.
void dx_to_render_target(ID3D12Resource *res) {
  dx_texture_barrier(
      g.cl.Get(), res, D3D12_BARRIER_SYNC_ALL, D3D12_BARRIER_ACCESS_COMMON,
      D3D12_BARRIER_LAYOUT_DIRECT_QUEUE_COMMON,
      D3D12_BARRIER_SYNC_RENDER_TARGET, D3D12_BARRIER_ACCESS_RENDER_TARGET,
      D3D12_BARRIER_LAYOUT_RENDER_TARGET);
}

void dx_from_render_target(ID3D12Resource *res) {
  dx_texture_barrier(g.cl.Get(), res, D3D12_BARRIER_SYNC_RENDER_TARGET,
                     D3D12_BARRIER_ACCESS_RENDER_TARGET,
                     D3D12_BARRIER_LAYOUT_RENDER_TARGET, D3D12_BARRIER_SYNC_ALL,
                     D3D12_BARRIER_ACCESS_COMMON,
                     D3D12_BARRIER_LAYOUT_DIRECT_QUEUE_COMMON);
}

void dx_to_depth_write(ID3D12Resource *res) {
  dx_texture_barrier(g.cl.Get(), res, D3D12_BARRIER_SYNC_ALL,
                     D3D12_BARRIER_ACCESS_COMMON,
                     D3D12_BARRIER_LAYOUT_DIRECT_QUEUE_COMMON,
                     D3D12_BARRIER_SYNC_DEPTH_STENCIL,
                     D3D12_BARRIER_ACCESS_DEPTH_STENCIL_WRITE,
                     D3D12_BARRIER_LAYOUT_DEPTH_STENCIL_WRITE);
}

void dx_from_depth_write(ID3D12Resource *res) {
  dx_texture_barrier(g.cl.Get(), res, D3D12_BARRIER_SYNC_DEPTH_STENCIL,
                     D3D12_BARRIER_ACCESS_DEPTH_STENCIL_WRITE,
                     D3D12_BARRIER_LAYOUT_DEPTH_STENCIL_WRITE,
                     D3D12_BARRIER_SYNC_ALL, D3D12_BARRIER_ACCESS_COMMON,
                     D3D12_BARRIER_LAYOUT_DIRECT_QUEUE_COMMON);
}

// Swapchain buffer: PRESENT (also its copy-source layout for capture) while
// not being rendered to.
// With multiple swapchain passes in one frame, the same list transitions in and
// out several times, so NONE cannot be used for SyncBefore (it is invalid for a
// subresource with a prior access).
void dx_swapchain_to_render_target(ID3D12Resource *res) {
  dx_texture_barrier(
      g.cl.Get(), res, D3D12_BARRIER_SYNC_ALL, D3D12_BARRIER_ACCESS_COMMON,
      D3D12_BARRIER_LAYOUT_PRESENT, D3D12_BARRIER_SYNC_RENDER_TARGET,
      D3D12_BARRIER_ACCESS_RENDER_TARGET, D3D12_BARRIER_LAYOUT_RENDER_TARGET);
}

void dx_swapchain_to_present(ID3D12Resource *res) {
  dx_texture_barrier(g.cl.Get(), res, D3D12_BARRIER_SYNC_RENDER_TARGET,
                     D3D12_BARRIER_ACCESS_RENDER_TARGET,
                     D3D12_BARRIER_LAYOUT_RENDER_TARGET, D3D12_BARRIER_SYNC_ALL,
                     D3D12_BARRIER_ACCESS_COMMON, D3D12_BARRIER_LAYOUT_PRESENT);
}

// Allocate transient upload memory valid until this frame slot's fence.
bool dx_upload_alloc(size_t bytes, size_t align, UploadAlloc *out) {
  UploadArena &a = g.frames[g.slot].upload;
  for (UploadChunk &c : a.chunks) {
    size_t off = (c.off + align - 1) / align * align;
    if (off + bytes <= c.cap) {
      c.off = off + bytes;
      out->res = c.res.Get();
      out->offset = off;
      out->cpu = c.map + off;
      out->gpu = c.res->GetGPUVirtualAddress() + off;
      out->whole = c.whole.get();
      return true;
    }
  }
  size_t cap = bytes > a.base_chunk_size ? bytes : a.base_chunk_size;
  cap = (cap + 65535) & ~(size_t)65535;
  UploadChunk c;
  D3D12_HEAP_PROPERTIES hp = {};
  hp.Type = D3D12_HEAP_TYPE_UPLOAD;
  D3D12_RESOURCE_DESC1 rd = {};
  rd.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
  rd.Width = cap;
  rd.Height = 1;
  rd.DepthOrArraySize = 1;
  rd.MipLevels = 1;
  rd.SampleDesc.Count = 1;
  rd.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
  if (FAILED(g.device10->CreateCommittedResource3(
          &hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_BARRIER_LAYOUT_UNDEFINED,
          nullptr, nullptr, 0, nullptr, IID_PPV_ARGS(&c.res)))) {
    SDL_Log("d3d12: upload chunk alloc failed (%zu bytes)", cap);
    return false;
  }
  D3D12_RANGE no_read = {0, 0};
  if (FAILED(c.res->Map(0, &no_read, (void **)&c.map))) {
    SDL_Log("d3d12: upload chunk map failed");
    return false;
  }
  c.cap = cap;
  c.off = bytes;
  c.whole = std::make_unique<DxBuffer>();
  c.whole->res = c.res;
  c.whole->gen = ++g.last_gen;
  c.whole->bytes = cap;
  g.frames[g.slot].upload.chunks.push_back(std::move(c));
  UploadChunk &back = g.frames[g.slot].upload.chunks.back();
  out->res = back.res.Get();
  out->offset = 0;
  out->cpu = back.map;
  out->gpu = back.res->GetGPUVirtualAddress();
  out->whole = back.whole.get();
  return true;
}

DXGI_FORMAT dx_format(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_R8:
    return DXGI_FORMAT_R8_UNORM;
  case SGL_PF_RG8:
    return DXGI_FORMAT_R8G8_UNORM;
  case SGL_PF_R16F:
    return DXGI_FORMAT_R16_FLOAT;
  case SGL_PF_RG16F:
    return DXGI_FORMAT_R16G16_FLOAT;
  case SGL_PF_R32F:
    return DXGI_FORMAT_R32_FLOAT;
  case SGL_PF_RGBA16F:
    return DXGI_FORMAT_R16G16B16A16_FLOAT;
  case SGL_PF_RGBA32F:
    return DXGI_FORMAT_R32G32B32A32_FLOAT;
  case SGL_PF_DEPTH16:
    return DXGI_FORMAT_D16_UNORM;
  case SGL_PF_DEPTH32F:
    return DXGI_FORMAT_D32_FLOAT;
  case SGL_PF_DEPTH24_STENCIL8:
    return DXGI_FORMAT_D24_UNORM_S8_UINT;
  case SGL_PF_BGRA8:
    return DXGI_FORMAT_B8G8R8A8_UNORM;
  case SGL_PF_RGBA8:
  default:
    return DXGI_FORMAT_R8G8B8A8_UNORM;
  }
}

bool sgl_is_depth(SglPixelFormat fmt) {
  return fmt == SGL_PF_DEPTH16 || fmt == SGL_PF_DEPTH24_STENCIL8 ||
         fmt == SGL_PF_DEPTH32F;
}

// --- swapchain / default depth ----------------------------------------------

void dx_release_swapchain_views() {
  for (int i = 0; i < kSwapchainBuffers; ++i) {
    if (g.backbuffers[i] && g.bb_rtv[i] != UINT_MAX)
      g.rtv_heap.free(g.bb_rtv[i]);
    g.backbuffers[i].Reset();
    g.bb_rtv[i] = UINT_MAX;
  }
}

bool dx_create_swapchain_views() {
  for (int i = 0; i < kSwapchainBuffers; ++i) {
    if (FAILED(g.swapchain->GetBuffer(i, IID_PPV_ARGS(&g.backbuffers[i])))) {
      SDL_Log("d3d12: GetBuffer(%d) failed", i);
      return false;
    }
    g.bb_rtv[i] = g.rtv_heap.alloc();
    g.device->CreateRenderTargetView(g.backbuffers[i].Get(), nullptr,
                                     g.rtv_heap.cpu(g.bb_rtv[i]));
  }
  DXGI_SWAP_CHAIN_DESC1 d = {};
  g.swapchain->GetDesc1(&d);
  g.sw_w = (int)d.Width;
  g.sw_h = (int)d.Height;
  return true;
}

bool dx_ensure_default_depth(int w, int h) {
  if (g.depth && g.depth_w == w && g.depth_h == h)
    return true;
  if (g.depth && g.depth_dsv != UINT_MAX)
    g.dsv_heap.free(g.depth_dsv);
  g.depth.Reset();
  g.depth_dsv = UINT_MAX;

  D3D12_HEAP_PROPERTIES hp = {};
  hp.Type = D3D12_HEAP_TYPE_DEFAULT;
  D3D12_RESOURCE_DESC1 rd = {};
  rd.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D;
  rd.Width = (UINT64)w;
  rd.Height = (UINT)h;
  rd.DepthOrArraySize = 1;
  rd.MipLevels = 1;
  rd.Format = kDefaultDepthFormat;
  rd.SampleDesc.Count = 1;
  rd.Flags = D3D12_RESOURCE_FLAG_ALLOW_DEPTH_STENCIL;
  D3D12_CLEAR_VALUE cv = {};
  cv.Format = kDefaultDepthFormat;
  cv.DepthStencil.Depth = 1.0f;
  // Never sampled, so it lives in the depth-write layout for good.
  if (FAILED(g.device10->CreateCommittedResource3(
          &hp, D3D12_HEAP_FLAG_NONE, &rd,
          D3D12_BARRIER_LAYOUT_DEPTH_STENCIL_WRITE, &cv, nullptr, 0, nullptr,
          IID_PPV_ARGS(&g.depth)))) {
    SDL_Log("d3d12: default depth create failed (%dx%d)", w, h);
    return false;
  }
  g.depth_dsv = g.dsv_heap.alloc();
  g.device->CreateDepthStencilView(g.depth.Get(), nullptr,
                                   g.dsv_heap.cpu(g.depth_dsv));
  g.depth_w = w;
  g.depth_h = h;
  return true;
}

bool dx_resize_swapchain() {
  dx_wait_idle();
  dx_release_swapchain_views();
  if (FAILED(g.swapchain->ResizeBuffers(kSwapchainBuffers, 0, 0,
                                        kSwapchainFormat, 0))) {
    SDL_Log("d3d12: ResizeBuffers failed");
    return false;
  }
  if (!dx_create_swapchain_views())
    return false;
  return dx_ensure_default_depth(g.sw_w, g.sw_h);
}

// --- vtable: lifecycle ------------------------------------------------------

// Create the device on the Agility SDK runtime. lub.exe already selected it
// through the exports above; a host without them (the .NET runner loading
// lub.dll) asks for the same SDK here. The SDK directory is D3D12/ next to
// this module (an absolute path, which the factory accepts), with the
// exe-relative path of the export as the second candidate. Older Windows
// (before build 20348) has no SDK configuration interface: fall back to
// whatever D3D12CreateDevice gives. A device factory does not see the global
// debug layer switch, so `debug` enables it on the factory as well.
static bool dx_create_device(IDXGIAdapter1 *adapter, bool debug) {
  ComPtr<ID3D12SDKConfiguration1> cfg;
  if (SUCCEEDED(
          D3D12GetInterface(CLSID_D3D12SDKConfiguration, IID_PPV_ARGS(&cfg)))) {
    char module_dir[MAX_PATH] = {0};
    HMODULE self = nullptr;
    if (GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
                               GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                           (LPCSTR)&dx_create_device, &self) &&
        GetModuleFileNameA(self, module_dir, MAX_PATH)) {
      char *slash = strrchr(module_dir, '\\');
      if (slash)
        strcpy_s(slash + 1, MAX_PATH - (slash + 1 - module_dir), "D3D12\\");
    }
    const char *candidates[2] = {module_dir, D3D12SDKPath};
    for (const char *path : candidates) {
      if (!path[0])
        continue;
      ComPtr<ID3D12DeviceFactory> factory;
      HRESULT hr = cfg->CreateDeviceFactory(D3D12_SDK_VERSION, path,
                                            IID_PPV_ARGS(&factory));
      if (FAILED(hr)) {
        SDL_Log("d3d12: CreateDeviceFactory(%u, %s) failed: 0x%08lx",
                (unsigned)D3D12_SDK_VERSION, path, (unsigned long)hr);
        continue;
      }
      if (debug) {
        ComPtr<ID3D12Debug> dbg;
        if (SUCCEEDED(factory->GetConfigurationInterface(CLSID_D3D12Debug,
                                                         IID_PPV_ARGS(&dbg))))
          dbg->EnableDebugLayer();
      }
      if (SUCCEEDED(factory->CreateDevice(adapter, D3D_FEATURE_LEVEL_11_0,
                                          IID_PPV_ARGS(&g.device)))) {
        SDL_Log("d3d12: device via Agility SDK device factory (sdk %u, %s)",
                (unsigned)D3D12_SDK_VERSION, path);
        return true;
      }
      SDL_Log("d3d12: device factory CreateDevice failed for %s", path);
    }
  }
  if (FAILED(D3D12CreateDevice(adapter, D3D_FEATURE_LEVEL_11_0,
                               IID_PPV_ARGS(&g.device)))) {
    SDL_Log("d3d12: D3D12CreateDevice failed");
    return false;
  }
  return true;
}

// Which runtime actually got loaded, and the feature bits the backend cares
// about. D3D12Core.dll is the inbox core under System32 or the Agility copy
// next to the exe.
static void dx_log_runtime(void) {
  char path[MAX_PATH] = {0};
  HMODULE core = GetModuleHandleA("D3D12Core.dll");
  if (core && GetModuleFileNameA(core, path, MAX_PATH))
    SDL_Log("d3d12: runtime: %s", path);
  else
    SDL_Log("d3d12: runtime: D3D12Core.dll not loaded");
  HMODULE warp = GetModuleHandleA("d3d10warp.dll");
  if (warp && GetModuleFileNameA(warp, path, MAX_PATH))
    SDL_Log("d3d12: warp: %s", path);
  D3D12_FEATURE_DATA_D3D12_OPTIONS12 o12 = {};
  bool ok = SUCCEEDED(g.device->CheckFeatureSupport(
      D3D12_FEATURE_D3D12_OPTIONS12, &o12, sizeof(o12)));
  SDL_Log("d3d12: enhanced barriers: %s",
          ok && o12.EnhancedBarriersSupported ? "yes" : "no");
}

bool dx_init(Process *proc) {
  g.proc = proc;

  UINT factory_flags = 0;
  bool want_debug = getenv("LUB_D3D12_DEBUG") != nullptr;
#if !defined(NDEBUG)
  want_debug = true;
#endif
  if (want_debug) {
    ComPtr<ID3D12Debug> dbg;
    if (SUCCEEDED(D3D12GetDebugInterface(IID_PPV_ARGS(&dbg)))) {
      dbg->EnableDebugLayer();
      factory_flags |= DXGI_CREATE_FACTORY_DEBUG;
      SDL_Log("d3d12: debug layer enabled");
    }
  }

  if (FAILED(CreateDXGIFactory2(factory_flags, IID_PPV_ARGS(&g.factory)))) {
    SDL_Log("d3d12: CreateDXGIFactory2 failed");
    return false;
  }

  // Prefer the high-performance adapter when the OS knows the difference.
  // The device warp (LUB_BACKEND=d3d12:warp) is the WARP software rasterizer —
  // deterministic CPU rendering for golden image tests (the lavapipe of D3D12).
  ComPtr<IDXGIAdapter1> adapter;
  if (proc->backend.device == BACKEND_DEVICE_WARP) {
    if (FAILED(g.factory->EnumWarpAdapter(IID_PPV_ARGS(&adapter)))) {
      SDL_Log("d3d12: EnumWarpAdapter failed");
      return false;
    }
  } else {
    ComPtr<IDXGIFactory6> f6;
    if (SUCCEEDED(g.factory.As(&f6))) {
      f6->EnumAdapterByGpuPreference(0, DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE,
                                     IID_PPV_ARGS(&adapter));
    }
    if (!adapter)
      g.factory->EnumAdapters1(0, &adapter);
  }
  if (!dx_create_device(adapter.Get(), want_debug))
    return false;
  if (want_debug) {
    // best effort; null when the debug layer did not load
    if (SUCCEEDED(g.device.As(&g.info_queue))) {
      D3D12_MESSAGE_SEVERITY deny[] = {D3D12_MESSAGE_SEVERITY_INFO,
                                       D3D12_MESSAGE_SEVERITY_MESSAGE};
      D3D12_INFO_QUEUE_FILTER filter = {};
      filter.DenyList.NumSeverities = 2;
      filter.DenyList.pSeverityList = deny;
      g.info_queue->PushStorageFilter(&filter);
      SDL_Log("d3d12: debug layer messages: on");
    } else {
      SDL_Log("d3d12: debug layer messages: unavailable");
    }
  }
  {
    DXGI_ADAPTER_DESC1 ad = {};
    adapter->GetDesc1(&ad);
    char name[128] = {0};
    WideCharToMultiByte(CP_UTF8, 0, ad.Description, -1, name, sizeof(name) - 1,
                        nullptr, nullptr);
    SDL_Log("d3d12: adapter: %s", name);
  }
  dx_log_runtime();
  {
    D3D12_FEATURE_DATA_D3D12_OPTIONS12 o12 = {};
    bool eb = SUCCEEDED(g.device->CheckFeatureSupport(
                  D3D12_FEATURE_D3D12_OPTIONS12, &o12, sizeof(o12))) &&
              o12.EnhancedBarriersSupported;
    if (!eb || FAILED(g.device.As(&g.device10))) {
      SDL_Log("d3d12: enhanced barriers are required (Agility SDK runtime + a "
              "driver that supports them); use backend=sdlgpu otherwise");
      return false;
    }
  }

  D3D12_COMMAND_QUEUE_DESC qd = {};
  qd.Type = D3D12_COMMAND_LIST_TYPE_DIRECT;
  if (FAILED(g.device->CreateCommandQueue(&qd, IID_PPV_ARGS(&g.queue)))) {
    SDL_Log("d3d12: CreateCommandQueue failed");
    return false;
  }

  if (FAILED(g.device->CreateFence(0, D3D12_FENCE_FLAG_NONE,
                                   IID_PPV_ARGS(&g.fence)))) {
    SDL_Log("d3d12: CreateFence failed");
    return false;
  }
  g.fence_event = CreateEventW(nullptr, FALSE, FALSE, nullptr);
  if (!g.fence_event) {
    SDL_Log("d3d12: CreateEvent failed");
    return false;
  }

  for (int i = 0; i < kFramesInFlight; ++i) {
    if (FAILED(g.device->CreateCommandAllocator(
            D3D12_COMMAND_LIST_TYPE_DIRECT,
            IID_PPV_ARGS(&g.frames[i].alloc)))) {
      SDL_Log("d3d12: CreateCommandAllocator failed");
      return false;
    }
  }
  if (FAILED(g.device->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT,
                                         g.frames[0].alloc.Get(), nullptr,
                                         IID_PPV_ARGS(&g.cl)))) {
    SDL_Log("d3d12: CreateCommandList failed");
    return false;
  }
  g.cl->Close();
  g.recording = false;

  UINT64 ts_freq = 0;
  if (SUCCEEDED(g.queue->GetTimestampFrequency(&ts_freq)) && ts_freq) {
    D3D12_QUERY_HEAP_DESC qh = {};
    qh.Type = D3D12_QUERY_HEAP_TYPE_TIMESTAMP;
    qh.Count = kFramesInFlight * GPU_TIME_STAMPS;
    bool ok =
        SUCCEEDED(g.device->CreateQueryHeap(&qh, IID_PPV_ARGS(&g.ts_heap)));
    for (int i = 0; ok && i < kFramesInFlight; ++i) {
      D3D12_HEAP_PROPERTIES hp = {};
      hp.Type = D3D12_HEAP_TYPE_READBACK;
      D3D12_RESOURCE_DESC1 rd = {};
      rd.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
      rd.Width = GPU_TIME_STAMPS * sizeof(uint64_t);
      rd.Height = 1;
      rd.DepthOrArraySize = 1;
      rd.MipLevels = 1;
      rd.SampleDesc.Count = 1;
      rd.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
      ok = SUCCEEDED(g.device10->CreateCommittedResource3(
          &hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_BARRIER_LAYOUT_UNDEFINED,
          nullptr, nullptr, 0, nullptr, IID_PPV_ARGS(&g.ts_readback[i])));
    }
    if (ok) {
      g.ts_ns_per_tick = 1e9 / (double)ts_freq;
    } else {
      SDL_Log("d3d12: timestamp query heap create failed; no GPU pass times");
      g.ts_heap.Reset();
    }
  }

  if (!g.rtv_heap.init(g.device.Get(), D3D12_DESCRIPTOR_HEAP_TYPE_RTV,
                       kRtvHeapCap) ||
      !g.dsv_heap.init(g.device.Get(), D3D12_DESCRIPTOR_HEAP_TYPE_DSV,
                       kDsvHeapCap)) {
    SDL_Log("d3d12: rtv/dsv heap create failed");
    return false;
  }
  if (!dx_init_descriptor_heaps())
    return false;

  HWND hwnd =
      (HWND)SDL_GetPointerProperty(SDL_GetWindowProperties(proc->window),
                                   SDL_PROP_WINDOW_WIN32_HWND_POINTER, nullptr);
  if (!hwnd) {
    SDL_Log("d3d12: no HWND from SDL window");
    return false;
  }
  DXGI_SWAP_CHAIN_DESC1 scd = {};
  scd.Format = kSwapchainFormat;
  scd.SampleDesc.Count = 1;
  scd.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
  scd.BufferCount = kSwapchainBuffers;
  scd.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
  ComPtr<IDXGISwapChain1> sc1;
  if (FAILED(g.factory->CreateSwapChainForHwnd(g.queue.Get(), hwnd, &scd,
                                               nullptr, nullptr, &sc1)) ||
      FAILED(sc1.As(&g.swapchain))) {
    SDL_Log("d3d12: CreateSwapChainForHwnd failed");
    return false;
  }
  g.factory->MakeWindowAssociation(hwnd, DXGI_MWA_NO_ALT_ENTER);

  if (!dx_create_swapchain_views())
    return false;
  if (!dx_ensure_default_depth(g.sw_w, g.sw_h))
    return false;

  SDL_Log("d3d12: initialized (%dx%d, %d frames in flight)", g.sw_w, g.sw_h,
          kFramesInFlight);
  return true;
}

void dx_free_zombies_now();

void dx_shutdown(Process *proc) {
  (void)proc;
  dx_wait_idle();
  dx_log_debug_messages("shutdown");
  dx_free_zombies_now();
  for (int i = 0; i < kFramesInFlight; ++i)
    g.frames[i].upload.release_all();
  if (g.fence_event) {
    CloseHandle(g.fence_event);
    g.fence_event = nullptr;
  }
  g = Dx12State{};
}

// --- vtable: frame ----------------------------------------------------------

// Read and return the timestamps of the slot's previous frame (call after
// waiting on the slot's fence)
static void dx_timestamps_read(int slot) {
  FrameCtx &f = g.frames[slot];
  if (!f.ts_count)
    return;
  uint64_t ns[GPU_TIME_STAMPS];
  for (uint32_t i = 0; i < f.ts_count; i++)
    ns[i] = GPU_TIME_NONE;
  uint64_t *ticks = nullptr;
  D3D12_RANGE range = {0, f.ts_count * sizeof(uint64_t)};
  if (f.ts_resolved &&
      SUCCEEDED(g.ts_readback[slot]->Map(0, &range, (void **)&ticks))) {
    for (uint32_t i = 0; i < f.ts_count; i++)
      if (f.ts_written[i])
        ns[i] = (uint64_t)((double)ticks[i] * g.ts_ns_per_tick);
    D3D12_RANGE none = {0, 0};
    g.ts_readback[slot]->Unmap(0, &none);
  }
  gpu_time_resolved(f.ts_frame, ns, f.ts_count);
  memset(f.ts_written, 0, f.ts_count);
  f.ts_count = 0;
}

// Copy the written timestamps to the slot's readback buffer (call before
// closing the command list)
static void dx_timestamps_resolve() {
  FrameCtx &f = g.frames[g.slot];
  if (!f.ts_count || !g.recording)
    return;
  g.cl->ResolveQueryData(g.ts_heap.Get(), D3D12_QUERY_TYPE_TIMESTAMP,
                         (UINT)g.slot * GPU_TIME_STAMPS, f.ts_count,
                         g.ts_readback[g.slot].Get(), 0);
  f.ts_resolved = true;
}

bool dx_timestamp(Process *proc, uint32_t index) {
  (void)proc;
  FrameCtx &f = g.frames[g.slot];
  if (!g.ts_heap || !g.recording || !f.ts_on || index >= GPU_TIME_STAMPS)
    return false;
  g.cl->EndQuery(g.ts_heap.Get(), D3D12_QUERY_TYPE_TIMESTAMP,
                 (UINT)g.slot * GPU_TIME_STAMPS + index);
  f.ts_written[index] = 1;
  if (index + 1 > f.ts_count)
    f.ts_count = index + 1;
  return true;
}

void dx_begin_frame(Process *proc, int *out_w, int *out_h) {
  if (proc->pending_resize) {
    proc->pending_resize = false;
    dx_resize_swapchain();
  }

  FrameCtx &f = g.frames[g.slot];
  dx_wait_for_fence(f.fence_value);
  dx_timestamps_read(g.slot);
  f.ts_frame = proc->frame_index;
  f.ts_on = g.ts_heap && gpu_time_enabled();
  f.ts_resolved = false;
  dx_drain_zombies();
  f.upload.reset();
  f.srv_used = 0;
  dx_table_cache_reset(f.tables, /*shrink=*/true);

  f.alloc->Reset();
  g.cl->Reset(f.alloc.Get(), nullptr);
  g.recording = true;
  dx_reset_bound_state();
  dx_set_descriptor_heaps();

  g.bb_index = g.swapchain->GetCurrentBackBufferIndex();
  if (out_w)
    *out_w = g.sw_w;
  if (out_h)
    *out_h = g.sw_h;
}

void dx_end_frame(Process *proc) {
  (void)proc;
  if (g.recording) {
    dx_timestamps_resolve();
    g.cl->Close();
    g.recording = false;
    ID3D12CommandList *lists[] = {g.cl.Get()};
    g.queue->ExecuteCommandLists(1, lists);
    dx_log_debug_messages("frame");
  } else if (!g.submitted_before_present) {
    return;
  }
  if (g_skipped_draws || g_skipped_dispatches) {
    SDL_Log("d3d12: skipped %d draws and %d dispatches this frame: "
            "descriptors or uniforms could not be allocated",
            g_skipped_draws, g_skipped_dispatches);
    g_skipped_draws = g_skipped_dispatches = 0;
  }
  g.submitted_before_present = false;
  g.swapchain->Present(1, 0);

  uint64_t v = g.fence_next++;
  g.queue->Signal(g.fence.Get(), v);
  g.frames[g.slot].fence_value = v;
  dx_readbacks_submitted(v);
  g.slot = (g.slot + 1) % kFramesInFlight;
}

// --- vtable: passes ---------------------------------------------------------

void dx_set_viewport_scissor(int w, int h) {
  D3D12_VIEWPORT vp = {0.0f, 0.0f, (float)w, (float)h, 0.0f, 1.0f};
  D3D12_RECT sc = {0, 0, (LONG)w, (LONG)h};
  g.cl->RSSetViewports(1, &vp);
  g.cl->RSSetScissorRects(1, &sc);
}

void dx_begin_pass(Process *proc, const PassBeginDesc *d) {
  (void)proc;
  if (!g.recording)
    return;
  // D3D12 has no load op; LOAD just skips the explicit clears (contents are
  // preserved by the resource transitions).
  bool do_clear = (d->load != SGL_LOAD_LOAD);
  g.pass_swapchain = false;
  g.pass_n_colors = 0;
  g.pass_depth = nullptr;

  D3D12_CPU_DESCRIPTOR_HANDLE rtvs[SGL_MAX_COLOR_TARGETS];
  int nct = d->n_color_targets;
  if (nct > SGL_MAX_COLOR_TARGETS)
    nct = SGL_MAX_COLOR_TARGETS;
  D3D12_CPU_DESCRIPTOR_HANDLE dsv = {};
  bool has_dsv = false;
  int w = 0, h = 0;

  if (nct == 1 && d->targets[0] == 0 && !d->depth_target) {
    // Swapchain pass.
    dx_swapchain_to_render_target(g.backbuffers[g.bb_index].Get());
    g.pass_swapchain = true;
    rtvs[0] = g.rtv_heap.cpu(g.bb_rtv[g.bb_index]);
    dsv = g.dsv_heap.cpu(g.depth_dsv);
    has_dsv = true;
    w = g.sw_w;
    h = g.sw_h;
    g.cl->OMSetRenderTargets(1, rtvs, FALSE, &dsv);
    if (do_clear) {
      g.cl->ClearRenderTargetView(rtvs[0], d->clear[0], 0, nullptr);
      g.cl->ClearDepthStencilView(
          dsv, D3D12_CLEAR_FLAG_DEPTH | D3D12_CLEAR_FLAG_STENCIL, 1.0f, 0, 0,
          nullptr);
    }
  } else {
    // Offscreen pass (color targets and/or depth-only).
    for (int i = 0; i < nct; ++i) {
      DxImage *im = (DxImage *)d->targets[i];
      if (!im || !im->res || im->rtv == UINT_MAX)
        return;
      dx_to_render_target(im->res.Get());
      g.pass_colors[g.pass_n_colors++] = im;
      rtvs[i] = g.rtv_heap.cpu(im->rtv);
      w = im->w;
      h = im->h;
    }
    if (d->depth_target) {
      DxImage *di = (DxImage *)d->depth_target;
      if (!di || !di->res || di->dsv == UINT_MAX)
        return;
      dx_to_depth_write(di->res.Get());
      g.pass_depth = di;
      dsv = g.dsv_heap.cpu(di->dsv);
      has_dsv = true;
      if (nct == 0) {
        w = di->w;
        h = di->h;
      }
    }
    g.cl->OMSetRenderTargets((UINT)nct, nct > 0 ? rtvs : nullptr, FALSE,
                             has_dsv ? &dsv : nullptr);
    if (do_clear) {
      for (int i = 0; i < nct; ++i)
        g.cl->ClearRenderTargetView(rtvs[i], d->clear[i], 0, nullptr);
      if (has_dsv)
        g.cl->ClearDepthStencilView(
            dsv, D3D12_CLEAR_FLAG_DEPTH | D3D12_CLEAR_FLAG_STENCIL,
            d->clear_depth, 0, 0, nullptr);
    }
  }

  dx_set_viewport_scissor(w, h);
  g.pass_w = w;
  g.pass_h = h;
  g.in_pass = true;
}

// --- one-shot submit (rare: uploads and readbacks outside a frame)
// ----------------

// A list of its own, executed and waited for at once. Used by uploads and
// readbacks that happen while no frame list is open.
struct OneShotList {
  ComPtr<ID3D12CommandAllocator> alloc;
  ComPtr<ID3D12GraphicsCommandList7> cl;
  bool ok = false;

  OneShotList() {
    if (FAILED(g.device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT,
                                                IID_PPV_ARGS(&alloc))))
      return;
    if (FAILED(g.device->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT,
                                           alloc.Get(), nullptr,
                                           IID_PPV_ARGS(&cl))))
      return;
    ok = true;
  }
  void submit_and_wait() {
    cl->Close();
    ID3D12CommandList *lists[] = {cl.Get()};
    g.queue->ExecuteCommandLists(1, lists);
    dx_wait_idle();
  }
};

// --- buffers
// ------------------------------------------------------------------

// Copy `data` into `buf` through the per-frame upload arena. Records on the
// open frame list when available, else does a one-shot submit.
bool dx_upload_buffer_bytes(DxBuffer *buf, const void *data, size_t bytes) {
  UploadAlloc ua;
  if (!dx_upload_alloc(bytes, 4, &ua))
    return false;
  memcpy(ua.cpu, data, bytes);

  if (g.recording) {
    // Earlier reads of the buffer before the copy, the copy before later
    // reads.
    dx_global_barrier(g.cl.Get());
    g.cl->CopyBufferRegion(buf->res.Get(), 0, ua.res, ua.offset, bytes);
    dx_global_barrier(g.cl.Get());
    return true;
  }
  OneShotList one;
  if (!one.ok)
    return false;
  one.cl->CopyBufferRegion(buf->res.Get(), 0, ua.res, ua.offset, bytes);
  dx_global_barrier(one.cl.Get());
  one.submit_and_wait();
  return true;
}

BackendBuffer dx_make_buffer(SglBufferType type, const void *data,
                             size_t bytes) {
  if (bytes == 0)
    return 0;
  DxBuffer *buf = new DxBuffer();
  buf->gen = ++g.last_gen;
  buf->bytes = bytes;
  buf->type = type;

  D3D12_HEAP_PROPERTIES hp = {};
  hp.Type = D3D12_HEAP_TYPE_DEFAULT;
  D3D12_RESOURCE_DESC1 rd = {};
  rd.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
  rd.Width = (UINT64)bytes;
  rd.Height = 1;
  rd.DepthOrArraySize = 1;
  rd.MipLevels = 1;
  rd.SampleDesc.Count = 1;
  rd.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
  if (type == SGL_BUFFER_STORAGE)
    rd.Flags = D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;
  if (FAILED(g.device10->CreateCommittedResource3(
          &hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_BARRIER_LAYOUT_UNDEFINED,
          nullptr, nullptr, 0, nullptr, IID_PPV_ARGS(&buf->res)))) {
    SDL_Log("d3d12: make_buffer: create failed (%zu bytes)", bytes);
    delete buf;
    return 0;
  }
  if (data && !dx_upload_buffer_bytes(buf, data, bytes)) {
    delete buf;
    return 0;
  }
  gpu_stats_create(GPU_STAT_BUFFER, bytes);
  return (uintptr_t)buf;
}

// A structured view addresses whole elements. The offset is a multiple of the
// range's size, and api_gfx.c requires the size to be a multiple of the element
// size, so the offset is one too.
bool dx_frame_buffer(SglBufferType type, const void *data, size_t bytes,
                     BackendFrameRange *out) {
  (void)type;
  UploadAlloc ua;
  if (!dx_upload_alloc(bytes, bytes, &ua))
    return false;
  memcpy(ua.cpu, data, bytes);
  out->buf = (uintptr_t)ua.whole;
  out->offset = ua.offset;
  out->bytes = bytes;
  return true;
}

void dx_update_buffer(BackendBuffer h, const void *data, size_t bytes) {
  DxBuffer *buf = (DxBuffer *)h;
  if (!buf || !data || bytes == 0)
    return;
  if (bytes > buf->bytes)
    bytes = buf->bytes;
  dx_upload_buffer_bytes(buf, data, bytes);
}

// Deferred destruction: the GPU may still be reading the resource for up to
// kFramesInFlight frames. Park the ComPtr with the fence value that retires
// it; dx_begin_frame drains the list.
struct Zombie {
  ComPtr<ID3D12Resource> res;
  ComPtr<ID3D12PipelineState> pso;
  ComPtr<ID3D12RootSignature> rs;
  ComPtr<ID3D12DescriptorHeap> heap;
  uint64_t fence_value;
};
std::vector<Zombie> g_zombies;

void dx_defer_release(ComPtr<ID3D12Resource> res,
                      ComPtr<ID3D12PipelineState> pso,
                      ComPtr<ID3D12RootSignature> rs) {
  Zombie z;
  z.res = std::move(res);
  z.pso = std::move(pso);
  z.rs = std::move(rs);
  z.fence_value = g.fence_next; // retired once the *next* signal completes
  g_zombies.push_back(std::move(z));
}

void dx_defer_release_heap(ComPtr<ID3D12DescriptorHeap> heap) {
  Zombie z;
  z.heap = std::move(heap);
  z.fence_value = g.fence_next;
  g_zombies.push_back(std::move(z));
}

void dx_drain_zombies() {
  uint64_t done = g.fence->GetCompletedValue();
  size_t w = 0;
  for (size_t i = 0; i < g_zombies.size(); ++i) {
    if (g_zombies[i].fence_value > done)
      g_zombies[w++] = std::move(g_zombies[i]);
  }
  g_zombies.resize(w);
}

void dx_free_zombies_now() { g_zombies.clear(); }

void dx_destroy_buffer(BackendBuffer h) {
  DxBuffer *buf = (DxBuffer *)h;
  if (!buf)
    return;
  gpu_stats_destroy(GPU_STAT_BUFFER, buf->bytes);
  dx_defer_release(std::move(buf->res), nullptr, nullptr);
  delete buf;
}

// --- images
// -------------------------------------------------------------------

int dx_bytes_per_pixel(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_R8:
    return 1;
  case SGL_PF_RG8:
  case SGL_PF_R16F:
  case SGL_PF_DEPTH16:
    return 2;
  case SGL_PF_RG16F:
  case SGL_PF_R32F:
  case SGL_PF_DEPTH24_STENCIL8:
  case SGL_PF_DEPTH32F:
  case SGL_PF_RGBA8:
  case SGL_PF_BGRA8:
    return 4;
  case SGL_PF_RGBA16F:
    return 8;
  case SGL_PF_RGBA32F:
    return 16;
  default:
    return 4;
  }
}

// Depth formats need a typeless resource so they can be both DSV and SRV.
DXGI_FORMAT dx_resource_format(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_DEPTH16:
    return DXGI_FORMAT_R16_TYPELESS;
  case SGL_PF_DEPTH24_STENCIL8:
    return DXGI_FORMAT_R24G8_TYPELESS;
  case SGL_PF_DEPTH32F:
    return DXGI_FORMAT_R32_TYPELESS;
  default:
    return dx_format(fmt);
  }
}

DXGI_FORMAT dx_srv_format(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_DEPTH16:
    return DXGI_FORMAT_R16_UNORM;
  case SGL_PF_DEPTH24_STENCIL8:
    return DXGI_FORMAT_R24_UNORM_X8_TYPELESS;
  case SGL_PF_DEPTH32F:
    return DXGI_FORMAT_R32_FLOAT;
  default:
    return dx_format(fmt);
  }
}

// Copy packed pixel data into `im` via a row-pitch-aligned staging alloc.
bool dx_upload_image_bytes(DxImage *im, const void *data, size_t bytes) {
  int bpp = dx_bytes_per_pixel(im->fmt);
  size_t src_pitch = (size_t)im->w * bpp;
  if (bytes < src_pitch * (size_t)im->h) {
    SDL_Log("d3d12: image upload: %zu bytes < expected %zu", bytes,
            src_pitch * im->h);
    return false;
  }
  size_t dst_pitch = (src_pitch + D3D12_TEXTURE_DATA_PITCH_ALIGNMENT - 1) &
                     ~(size_t)(D3D12_TEXTURE_DATA_PITCH_ALIGNMENT - 1);
  UploadAlloc ua;
  if (!dx_upload_alloc(dst_pitch * im->h,
                       D3D12_TEXTURE_DATA_PLACEMENT_ALIGNMENT, &ua))
    return false;
  for (int y = 0; y < im->h; ++y)
    memcpy(ua.cpu + dst_pitch * y, (const uint8_t *)data + src_pitch * y,
           src_pitch);

  D3D12_TEXTURE_COPY_LOCATION dst = {};
  dst.pResource = im->res.Get();
  dst.Type = D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
  dst.SubresourceIndex = 0;
  D3D12_TEXTURE_COPY_LOCATION src = {};
  src.pResource = ua.res;
  src.Type = D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
  src.PlacedFootprint.Offset = ua.offset;
  src.PlacedFootprint.Footprint.Format = dx_format(im->fmt);
  src.PlacedFootprint.Footprint.Width = (UINT)im->w;
  src.PlacedFootprint.Footprint.Height = (UINT)im->h;
  src.PlacedFootprint.Footprint.Depth = 1;
  src.PlacedFootprint.Footprint.RowPitch = (UINT)dst_pitch;

  if (g.recording) {
    dx_global_barrier(g.cl.Get());
    g.cl->CopyTextureRegion(&dst, 0, 0, 0, &src, nullptr);
    dx_global_barrier(g.cl.Get());
    return true;
  }
  OneShotList one;
  if (!one.ok)
    return false;
  one.cl->CopyTextureRegion(&dst, 0, 0, 0, &src, nullptr);
  dx_global_barrier(one.cl.Get());
  one.submit_and_wait();
  return true;
}

BackendImage dx_make_image(const ImageDesc *d) {
  if (!d || d->w <= 0 || d->h <= 0)
    return 0;
  DxImage *im = new DxImage();
  im->gen = ++g.last_gen;
  im->w = d->w;
  im->h = d->h;
  im->fmt = d->fmt;
  im->dxgi = dx_format(d->fmt);
  im->filter = d->filter ? d->filter : SGL_FILTER_LINEAR;
  im->wrap = d->wrap ? d->wrap : SGL_WRAP_REPEAT;
  im->render_target = d->render_target;
  im->storage = d->storage;
  im->is_depth = sgl_is_depth(d->fmt);

  D3D12_HEAP_PROPERTIES hp = {};
  hp.Type = D3D12_HEAP_TYPE_DEFAULT;
  D3D12_RESOURCE_DESC1 rd = {};
  rd.Dimension = D3D12_RESOURCE_DIMENSION_TEXTURE2D;
  rd.Width = (UINT64)d->w;
  rd.Height = (UINT)d->h;
  rd.DepthOrArraySize = 1;
  rd.MipLevels = 1;
  rd.Format = dx_resource_format(d->fmt);
  rd.SampleDesc.Count = 1;
  D3D12_CLEAR_VALUE cv = {};
  D3D12_CLEAR_VALUE *cvp = nullptr;
  if (d->render_target) {
    if (im->is_depth) {
      rd.Flags |= D3D12_RESOURCE_FLAG_ALLOW_DEPTH_STENCIL;
      cv.Format = dx_format(d->fmt);
      cv.DepthStencil.Depth = 1.0f;
      cvp = &cv;
    } else {
      rd.Flags |= D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET;
      cv.Format = im->dxgi;
      cvp = &cv;
    }
  }
  if (d->storage)
    rd.Flags |= D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;

  if (FAILED(g.device10->CreateCommittedResource3(
          &hp, D3D12_HEAP_FLAG_NONE, &rd,
          D3D12_BARRIER_LAYOUT_DIRECT_QUEUE_COMMON, cvp, nullptr, 0, nullptr,
          IID_PPV_ARGS(&im->res)))) {
    SDL_Log("d3d12: make_image: create failed (%dx%d fmt=%d)", d->w, d->h,
            (int)d->fmt);
    delete im;
    return 0;
  }

  if (d->render_target) {
    if (im->is_depth) {
      im->dsv = g.dsv_heap.alloc();
      D3D12_DEPTH_STENCIL_VIEW_DESC dv = {};
      dv.Format = dx_format(d->fmt);
      dv.ViewDimension = D3D12_DSV_DIMENSION_TEXTURE2D;
      g.device->CreateDepthStencilView(im->res.Get(), &dv,
                                       g.dsv_heap.cpu(im->dsv));
    } else {
      im->rtv = g.rtv_heap.alloc();
      g.device->CreateRenderTargetView(im->res.Get(), nullptr,
                                       g.rtv_heap.cpu(im->rtv));
    }
  }

  if (!d->render_target && d->data && d->data_bytes > 0) {
    if (!dx_upload_image_bytes(im, d->data, d->data_bytes)) {
      if (im->rtv != UINT_MAX)
        g.rtv_heap.free(im->rtv);
      if (im->dsv != UINT_MAX)
        g.dsv_heap.free(im->dsv);
      delete im;
      return 0;
    }
  }
  gpu_stats_create(GPU_STAT_TEXTURE, gpu_stats_image_bytes(d->fmt, d->w, d->h));
  gpu_stats_create(GPU_STAT_SAMPLER, 0); // sampler state lives in DxImage
  return (uintptr_t)im;
}

void dx_update_image(BackendImage h, const void *data, size_t bytes) {
  DxImage *im = (DxImage *)h;
  if (!im || !data || bytes == 0)
    return;
  dx_upload_image_bytes(im, data, bytes);
}

void dx_destroy_image(BackendImage h) {
  DxImage *im = (DxImage *)h;
  if (!im)
    return;
  if (im->rtv != UINT_MAX)
    g.rtv_heap.free(im->rtv);
  if (im->dsv != UINT_MAX)
    g.dsv_heap.free(im->dsv);
  gpu_stats_destroy(GPU_STAT_TEXTURE,
                    gpu_stats_image_bytes(im->fmt, im->w, im->h));
  gpu_stats_destroy(GPU_STAT_SAMPLER, 0);
  dx_defer_release(std::move(im->res), nullptr, nullptr);
  delete im;
}

// --- shaders / root signatures
// ------------------------------------------------

// Register usage derived from reflection. Slots are Slang's HLSL register
// indices; the D3D12 shader-compile path links all stages into one program,
// so registers are program-unique and one table per register class (one
// per register for samplers) suffices (bound with SHADER_VISIBILITY_ALL).
struct StageTables {
  int ub_root[SGL_MAX_UNIFORM_BLOCKS]; // root param index per b register
  int srv_root = -1;                   // descriptor table over t0..srv_count-1
  int smp_root = -1;                   // s0's table; s<i> is smp_root + i
  int uav_root = -1;                   // descriptor table over u0..uav_count-1
  int srv_count = 0;
  int smp_count = 0;
  int uav_count = 0;
  StageTables() {
    for (int i = 0; i < SGL_MAX_UNIFORM_BLOCKS; ++i)
      ub_root[i] = -1;
  }
};

struct DxShaderFull {
  ShaderReflection refl = {};
  ComPtr<ID3D12RootSignature> root_sig;
  std::vector<uint8_t> vs, fs;
  ComPtr<ID3D12PipelineState> compute_pso; // compute collapses shader+pso
  StageTables tables;
};

void dx_collect_counts(const ShaderReflection *refl, StageTables *t) {
  int max_t = -1, max_s = -1, max_u = -1;
  for (int i = 0; i < refl->tex_count; ++i) {
    if (refl->texs[i].img_slot > max_t)
      max_t = refl->texs[i].img_slot;
    if (refl->texs[i].smp_slot > max_s)
      max_s = refl->texs[i].smp_slot;
  }
  for (int i = 0; i < refl->storage_buf_count; ++i) {
    if (refl->storage_bufs[i].readonly) {
      if (refl->storage_bufs[i].slot > max_t)
        max_t = refl->storage_bufs[i].slot;
    } else if (refl->storage_bufs[i].slot > max_u) {
      max_u = refl->storage_bufs[i].slot;
    }
  }
  for (int i = 0; i < refl->storage_tex_count; ++i) {
    if (refl->storage_texs[i].readonly) {
      if (refl->storage_texs[i].slot > max_t)
        max_t = refl->storage_texs[i].slot;
    } else if (refl->storage_texs[i].slot > max_u) {
      max_u = refl->storage_texs[i].slot;
    }
  }
  t->srv_count = max_t + 1;
  t->smp_count = max_s + 1;
  t->uav_count = max_u + 1;
}

// Build a root signature covering the reflection's registers. Uniform blocks
// become root CBVs (bound per draw from the upload arena); textures/samplers
// (and UAVs for writable storage) become descriptor tables.
bool dx_build_root_signature(DxShaderFull *sh, bool compute) {
  D3D12_ROOT_PARAMETER params[SGL_MAX_UNIFORM_BLOCKS + 2 + kMaxSamplerRegs] =
      {};
  D3D12_DESCRIPTOR_RANGE ranges[2 + kMaxSamplerRegs] = {};
  int np = 0, nr = 0;

  StageTables *t = &sh->tables;
  dx_collect_counts(&sh->refl, t);
  if (t->smp_count > kMaxSamplerRegs) {
    SDL_Log("d3d12: sampler register s%d out of range", t->smp_count - 1);
    return false;
  }
  if (!compute && t->srv_count > kMaxSrvSlots) {
    SDL_Log("d3d12: texture register t%d out of range", t->srv_count - 1);
    return false;
  }

  for (int i = 0; i < sh->refl.ub_count; ++i) {
    const ShaderUniformBlock *ub = &sh->refl.ubs[i];
    if (ub->slot < 0 || ub->slot >= SGL_MAX_UNIFORM_BLOCKS) {
      SDL_Log("d3d12: ub '%s' register b%d out of range", ub->name, ub->slot);
      return false;
    }
    if (t->ub_root[ub->slot] >= 0)
      continue; // same register attributed to both stages
    params[np].ParameterType = D3D12_ROOT_PARAMETER_TYPE_CBV;
    params[np].Descriptor.ShaderRegister = (UINT)ub->slot;
    params[np].Descriptor.RegisterSpace = 0;
    params[np].ShaderVisibility = D3D12_SHADER_VISIBILITY_ALL;
    t->ub_root[ub->slot] = np;
    np++;
  }
  if (t->srv_count > 0) {
    ranges[nr] = {D3D12_DESCRIPTOR_RANGE_TYPE_SRV, (UINT)t->srv_count, 0, 0,
                  D3D12_DESCRIPTOR_RANGE_OFFSET_APPEND};
    params[np].ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
    params[np].DescriptorTable.NumDescriptorRanges = 1;
    params[np].DescriptorTable.pDescriptorRanges = &ranges[nr];
    params[np].ShaderVisibility = D3D12_SHADER_VISIBILITY_ALL;
    t->srv_root = np;
    np++;
    nr++;
  }
  if (t->smp_count > 0)
    t->smp_root = np;
  for (int i = 0; i < t->smp_count; ++i) {
    ranges[nr] = {D3D12_DESCRIPTOR_RANGE_TYPE_SAMPLER, 1, (UINT)i, 0,
                  D3D12_DESCRIPTOR_RANGE_OFFSET_APPEND};
    params[np].ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
    params[np].DescriptorTable.NumDescriptorRanges = 1;
    params[np].DescriptorTable.pDescriptorRanges = &ranges[nr];
    params[np].ShaderVisibility = D3D12_SHADER_VISIBILITY_ALL;
    np++;
    nr++;
  }
  if (t->uav_count > 0) {
    ranges[nr] = {D3D12_DESCRIPTOR_RANGE_TYPE_UAV, (UINT)t->uav_count, 0, 0,
                  D3D12_DESCRIPTOR_RANGE_OFFSET_APPEND};
    params[np].ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
    params[np].DescriptorTable.NumDescriptorRanges = 1;
    params[np].DescriptorTable.pDescriptorRanges = &ranges[nr];
    params[np].ShaderVisibility = D3D12_SHADER_VISIBILITY_ALL;
    t->uav_root = np;
    np++;
    nr++;
  }

  D3D12_ROOT_SIGNATURE_DESC rsd = {};
  rsd.NumParameters = (UINT)np;
  rsd.pParameters = params;
  rsd.Flags =
      compute ? D3D12_ROOT_SIGNATURE_FLAG_NONE
              : D3D12_ROOT_SIGNATURE_FLAG_ALLOW_INPUT_ASSEMBLER_INPUT_LAYOUT;

  ComPtr<ID3DBlob> blob, err;
  if (FAILED(D3D12SerializeRootSignature(&rsd, D3D_ROOT_SIGNATURE_VERSION_1,
                                         &blob, &err))) {
    SDL_Log("d3d12: root signature serialize failed: %s",
            err ? (const char *)err->GetBufferPointer() : "(no diag)");
    return false;
  }
  if (FAILED(g.device->CreateRootSignature(0, blob->GetBufferPointer(),
                                           blob->GetBufferSize(),
                                           IID_PPV_ARGS(&sh->root_sig)))) {
    SDL_Log("d3d12: CreateRootSignature failed");
    return false;
  }
  return true;
}

BackendShader dx_make_shader(const ShaderDesc *d) {
  if (!d)
    return 0;
  DxShaderFull *sh = new DxShaderFull();
  if (d->refl)
    sh->refl = *d->refl;

  if (d->cs_spirv) {
    if (!dx_build_root_signature(sh, /*compute=*/true)) {
      delete sh;
      return 0;
    }
    D3D12_COMPUTE_PIPELINE_STATE_DESC pd = {};
    pd.pRootSignature = sh->root_sig.Get();
    pd.CS.pShaderBytecode = d->cs_spirv;
    pd.CS.BytecodeLength = d->cs_bytes;
    if (FAILED(g.device->CreateComputePipelineState(
            &pd, IID_PPV_ARGS(&sh->compute_pso)))) {
      SDL_Log("d3d12: CreateComputePipelineState failed");
      delete sh;
      return 0;
    }
    gpu_stats_create(GPU_STAT_PIPELINE, 0);
    return (uintptr_t)sh;
  }

  if (!d->vs_spirv || !d->fs_spirv) {
    SDL_Log("d3d12: make_shader: missing vs/fs blob");
    delete sh;
    return 0;
  }
  sh->vs.assign((const uint8_t *)d->vs_spirv,
                (const uint8_t *)d->vs_spirv + d->vs_bytes);
  sh->fs.assign((const uint8_t *)d->fs_spirv,
                (const uint8_t *)d->fs_spirv + d->fs_bytes);
  if (!dx_build_root_signature(sh, /*compute=*/false)) {
    delete sh;
    return 0;
  }
  gpu_stats_create(GPU_STAT_SHADER, 0);
  gpu_stats_create(GPU_STAT_SHADER, 0);
  return (uintptr_t)sh;
}

void dx_destroy_shader(BackendShader h) {
  DxShaderFull *sh = (DxShaderFull *)h;
  if (!sh)
    return;
  if (sh->compute_pso) {
    gpu_stats_destroy(GPU_STAT_PIPELINE, 0);
    dx_defer_release(nullptr, std::move(sh->compute_pso),
                     std::move(sh->root_sig));
  } else {
    gpu_stats_destroy(GPU_STAT_SHADER, 0);
    gpu_stats_destroy(GPU_STAT_SHADER, 0);
    dx_defer_release(nullptr, nullptr, std::move(sh->root_sig));
  }
  delete sh;
}

// --- pipelines
// ------------------------------------------------------------------

struct DxPipelineFull {
  ComPtr<ID3D12PipelineState> pso;
  ID3D12PipelineState *compute_pso = nullptr; // weak, owned by DxShaderFull
  ID3D12RootSignature *root_sig = nullptr;    // weak, owned by DxShaderFull
  ShaderReflection refl = {};
  StageTables tables;
  D3D_PRIMITIVE_TOPOLOGY topology = D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST;
  bool is_compute = false;
};

// Indexed by SglBlendFactor / SglBlendOp value.
const D3D12_BLEND kDxBlendFactor[] = {
    D3D12_BLEND_ZERO,
    D3D12_BLEND_ZERO,
    D3D12_BLEND_ONE,
    D3D12_BLEND_SRC_COLOR,
    D3D12_BLEND_INV_SRC_COLOR,
    D3D12_BLEND_SRC_ALPHA,
    D3D12_BLEND_INV_SRC_ALPHA,
    D3D12_BLEND_DEST_COLOR,
    D3D12_BLEND_INV_DEST_COLOR,
    D3D12_BLEND_DEST_ALPHA,
    D3D12_BLEND_INV_DEST_ALPHA,
};
const D3D12_BLEND_OP kDxBlendOp[] = {
    D3D12_BLEND_OP_ADD,          D3D12_BLEND_OP_ADD, D3D12_BLEND_OP_SUBTRACT,
    D3D12_BLEND_OP_REV_SUBTRACT, D3D12_BLEND_OP_MIN, D3D12_BLEND_OP_MAX,
};

D3D12_RENDER_TARGET_BLEND_DESC dx_blend(SglBlend b) {
  D3D12_RENDER_TARGET_BLEND_DESC d = {};
  d.SrcBlend = D3D12_BLEND_ONE;
  d.DestBlend = D3D12_BLEND_ZERO;
  d.BlendOp = D3D12_BLEND_OP_ADD;
  d.SrcBlendAlpha = D3D12_BLEND_ONE;
  d.DestBlendAlpha = D3D12_BLEND_ZERO;
  d.BlendOpAlpha = D3D12_BLEND_OP_ADD;
  d.RenderTargetWriteMask = D3D12_COLOR_WRITE_ENABLE_ALL;
  if (!b.enabled)
    return d;
  d.BlendEnable = TRUE;
  d.SrcBlend = kDxBlendFactor[b.src];
  d.DestBlend = kDxBlendFactor[b.dst];
  d.BlendOp = kDxBlendOp[b.op];
  d.SrcBlendAlpha = kDxBlendFactor[b.src_alpha];
  d.DestBlendAlpha = kDxBlendFactor[b.dst_alpha];
  d.BlendOpAlpha = kDxBlendOp[b.op_alpha];
  return d;
}

BackendPipeline dx_make_pipeline(const PipelineDesc *d) {
  DxShaderFull *sh = (DxShaderFull *)d->shader;
  if (!sh) {
    SDL_Log("d3d12: make_pipeline: null shader");
    return 0;
  }
  DxPipelineFull *p = new DxPipelineFull();
  if (d->refl)
    p->refl = *d->refl;
  p->root_sig = sh->root_sig.Get();
  p->tables = sh->tables;

  if (d->is_compute) {
    if (!sh->compute_pso) {
      SDL_Log("d3d12: make_pipeline: shader is not compute");
      delete p;
      return 0;
    }
    p->compute_pso = sh->compute_pso.Get();
    p->is_compute = true;
    return (uintptr_t)p;
  }

  D3D12_GRAPHICS_PIPELINE_STATE_DESC pd = {};
  pd.pRootSignature = sh->root_sig.Get();
  pd.VS = {sh->vs.data(), sh->vs.size()};
  pd.PS = {sh->fs.data(), sh->fs.size()};
  pd.InputLayout = {nullptr, 0}; // vertex pulling: no vertex input
  pd.BlendState.RenderTarget[0] = dx_blend(d->blend);
  int nct = d->n_color_targets > 0 ? d->n_color_targets : 0;
  if (nct > SGL_MAX_COLOR_TARGETS)
    nct = SGL_MAX_COLOR_TARGETS;
  pd.NumRenderTargets = (UINT)nct;
  for (int i = 0; i < nct; ++i) {
    pd.RTVFormats[i] = dx_format(d->color_fmts[i]);
    pd.BlendState.RenderTarget[i] = pd.BlendState.RenderTarget[0];
  }
  pd.SampleMask = UINT_MAX;
  pd.SampleDesc.Count = 1;

  pd.RasterizerState.FillMode = D3D12_FILL_MODE_SOLID;
  pd.RasterizerState.CullMode =
      (d->cull == SGL_CULL_BACK)    ? D3D12_CULL_MODE_BACK
      : (d->cull == SGL_CULL_FRONT) ? D3D12_CULL_MODE_FRONT
                                    : D3D12_CULL_MODE_NONE;
  // Clockwise front faces in every backend: the D3D convention, used with
  // the left-handed Mat4 (docs/manual/04-coordinates.md).
  pd.RasterizerState.FrontCounterClockwise = FALSE;
  pd.RasterizerState.DepthClipEnable = TRUE;

  if (d->has_depth) {
    pd.DSVFormat = (d->depth_fmt == SGL_PF_DEPTH24_STENCIL8)
                       ? kDefaultDepthFormat
                       : dx_format(d->depth_fmt);
    pd.DepthStencilState.DepthEnable = d->depth_test || d->depth_write;
    pd.DepthStencilState.DepthFunc = d->depth_test
                                         ? D3D12_COMPARISON_FUNC_LESS_EQUAL
                                         : D3D12_COMPARISON_FUNC_ALWAYS;
    pd.DepthStencilState.DepthWriteMask = d->depth_write
                                              ? D3D12_DEPTH_WRITE_MASK_ALL
                                              : D3D12_DEPTH_WRITE_MASK_ZERO;
  }

  switch (d->primitive) {
  case SGL_PRIM_LINES:
    pd.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_LINE;
    p->topology = D3D_PRIMITIVE_TOPOLOGY_LINELIST;
    break;
  case SGL_PRIM_LINE_STRIP:
    pd.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_LINE;
    p->topology = D3D_PRIMITIVE_TOPOLOGY_LINESTRIP;
    break;
  case SGL_PRIM_POINTS:
    pd.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_POINT;
    p->topology = D3D_PRIMITIVE_TOPOLOGY_POINTLIST;
    break;
  case SGL_PRIM_TRIANGLE_STRIP:
    pd.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
    p->topology = D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP;
    break;
  case SGL_PRIM_TRIANGLES:
  default:
    pd.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
    p->topology = D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST;
    break;
  }

  HRESULT hr =
      g.device->CreateGraphicsPipelineState(&pd, IID_PPV_ARGS(&p->pso));
  if (FAILED(hr)) {
    SDL_Log("d3d12: CreateGraphicsPipelineState failed (hr=0x%08x)",
            (unsigned)hr);
    dx_log_debug_messages("make_pipeline");
    delete p;
    return 0;
  }
  gpu_stats_create(GPU_STAT_PIPELINE, 0);
  return (uintptr_t)p;
}

void dx_destroy_pipeline(BackendPipeline h) {
  DxPipelineFull *p = (DxPipelineFull *)h;
  if (!p)
    return;
  if (p->pso) {
    gpu_stats_destroy(GPU_STAT_PIPELINE, 0);
    dx_defer_release(nullptr, std::move(p->pso), nullptr);
  }
  delete p;
}

// --- draw state
// -----------------------------------------------------------------

DxPipelineFull *g_current_pip = nullptr;
bool g_last_indexed = false;
// dx_draw skips a draw whose descriptors or uniforms could not be allocated
// rather than read the previous draw's. Bindings are set per draw; a uniform
// slot stays failed until it uploads again or a pipeline drops its root CBV.
bool g_bindings_ok = true;
unsigned g_uniforms_failed = 0; // bit per uniform slot

// Graphics state already set on the command list being recorded, kept to avoid
// setting the same thing again.
struct BoundState {
  ID3D12PipelineState *pso;
  ID3D12RootSignature *root_sig;
  D3D_PRIMITIVE_TOPOLOGY topology;
  D3D12_INDEX_BUFFER_VIEW ib;
  UINT64 tables[kMaxRootParams]; // GPU descriptor handle per root param, 0 =
                                 // not set
};
BoundState g_bound;

void dx_reset_bound_state() { memset(&g_bound, 0, sizeof(g_bound)); }

// After changing the root signature or switching the descriptor heap, tables
// already set are not guaranteed to be usable.
void dx_forget_bound_tables() {
  memset(g_bound.tables, 0, sizeof(g_bound.tables));
}

void dx_set_graphics_table(int root, D3D12_GPU_DESCRIPTOR_HANDLE h) {
  if (g_bound.tables[root] == h.ptr)
    return;
  g.cl->SetGraphicsRootDescriptorTable((UINT)root, h);
  g_bound.tables[root] = h.ptr;
}

void dx_end_pass(Process *proc) {
  (void)proc;
  if (g.recording && g.in_pass) {
    if (g.pass_swapchain)
      dx_swapchain_to_present(g.backbuffers[g.bb_index].Get());
    for (int i = 0; i < g.pass_n_colors; ++i)
      dx_from_render_target(g.pass_colors[i]->res.Get());
    if (g.pass_depth)
      dx_from_depth_write(g.pass_depth->res.Get());
    dx_global_barrier(g.cl.Get());
  }
  g.pass_swapchain = false;
  g.pass_n_colors = 0;
  g.pass_depth = nullptr;
  g.in_pass = false;
  g_current_pip = nullptr;
}

void dx_apply_pipeline(BackendPipeline h) {
  g_current_pip = (DxPipelineFull *)h;
  g_uniforms_failed = 0;
  if (!g_current_pip || !g.recording || g_current_pip->is_compute)
    return;
  if (g_bound.pso != g_current_pip->pso.Get()) {
    g.cl->SetPipelineState(g_current_pip->pso.Get());
    g_bound.pso = g_current_pip->pso.Get();
  }
  if (g_bound.root_sig != g_current_pip->root_sig) {
    g.cl->SetGraphicsRootSignature(g_current_pip->root_sig);
    g_bound.root_sig = g_current_pip->root_sig;
    dx_forget_bound_tables();
  }
  if (g_bound.topology != g_current_pip->topology) {
    g.cl->IASetPrimitiveTopology(g_current_pip->topology);
    g_bound.topology = g_current_pip->topology;
  }
}

bool dx_create_srv_heap(UINT cap, ComPtr<ID3D12DescriptorHeap> *out) {
  D3D12_DESCRIPTOR_HEAP_DESC d = {};
  d.Type = D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV;
  d.NumDescriptors = cap;
  d.Flags = D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE;
  return SUCCEEDED(g.device->CreateDescriptorHeap(
      &d, IID_PPV_ARGS(out->ReleaseAndGetAddressOf())));
}

UINT dx_sampler_index(SglFilter filter, SglWrap wrap) {
  return (filter == SGL_FILTER_NEAREST ? 2u : 0u) +
         (wrap == SGL_WRAP_CLAMP ? 1u : 0u);
}

bool dx_init_descriptor_heaps() {
  g.srv_stride = g.device->GetDescriptorHandleIncrementSize(
      D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
  for (int i = 0; i < kFramesInFlight; ++i) {
    if (!dx_create_srv_heap(kSrvHeapInitial, &g.frames[i].srv_heap)) {
      SDL_Log("d3d12: srv heap create failed");
      return false;
    }
    g.frames[i].srv_cap = kSrvHeapInitial;
  }
  D3D12_DESCRIPTOR_HEAP_DESC d = {};
  d.Type = D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER;
  d.NumDescriptors = kSamplerCount;
  d.Flags = D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE;
  if (FAILED(g.device->CreateDescriptorHeap(&d, IID_PPV_ARGS(&g.smp_heap)))) {
    SDL_Log("d3d12: sampler heap create failed");
    return false;
  }
  g.smp_stride = g.device->GetDescriptorHandleIncrementSize(
      D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER);
  const SglFilter filters[] = {SGL_FILTER_LINEAR, SGL_FILTER_NEAREST};
  const SglWrap wraps[] = {SGL_WRAP_REPEAT, SGL_WRAP_CLAMP};
  for (SglFilter filter : filters) {
    for (SglWrap wrap : wraps) {
      D3D12_SAMPLER_DESC sd = {};
      sd.Filter = filter == SGL_FILTER_NEAREST
                      ? D3D12_FILTER_MIN_MAG_MIP_POINT
                      : D3D12_FILTER_MIN_MAG_MIP_LINEAR;
      D3D12_TEXTURE_ADDRESS_MODE am = wrap == SGL_WRAP_CLAMP
                                          ? D3D12_TEXTURE_ADDRESS_MODE_CLAMP
                                          : D3D12_TEXTURE_ADDRESS_MODE_WRAP;
      sd.AddressU = sd.AddressV = sd.AddressW = am;
      sd.MaxLOD = D3D12_FLOAT32_MAX;
      sd.ComparisonFunc = D3D12_COMPARISON_FUNC_NONE;
      D3D12_CPU_DESCRIPTOR_HANDLE h =
          g.smp_heap->GetCPUDescriptorHandleForHeapStart();
      h.ptr += (SIZE_T)dx_sampler_index(filter, wrap) * g.smp_stride;
      g.device->CreateSampler(&sd, h);
    }
  }
  return true;
}

void dx_set_descriptor_heaps() {
  ID3D12DescriptorHeap *heaps[] = {g.frames[g.slot].srv_heap.Get(),
                                   g.smp_heap.Get()};
  g.cl->SetDescriptorHeaps(2, heaps);
  dx_forget_bound_tables();
}

// Allocate `count` consecutive descriptors from this frame's shader-visible
// CBV_SRV_UAV heap. A full heap is replaced by one twice the size; draws
// already recorded keep reading the old one, which is released once this
// frame retires. Switching heaps drops the bound tables and the cached ones,
// so a caller allocates everything a draw needs before setting any table.
bool dx_srv_alloc(UINT count, D3D12_CPU_DESCRIPTOR_HANDLE *cpu,
                  D3D12_GPU_DESCRIPTOR_HANDLE *gpu) {
  FrameCtx &f = g.frames[g.slot];
  if (f.srv_used + count > f.srv_cap) {
    UINT cap = f.srv_cap * 2;
    while (cap < count)
      cap *= 2;
    if (cap > kSrvHeapMax)
      cap = kSrvHeapMax;
    ComPtr<ID3D12DescriptorHeap> heap;
    if (count > cap || cap <= f.srv_cap || !dx_create_srv_heap(cap, &heap))
      return false;
    dx_defer_release_heap(std::move(f.srv_heap));
    f.srv_heap = std::move(heap);
    f.srv_cap = cap;
    f.srv_used = 0;
    dx_table_cache_reset(f.tables, /*shrink=*/false);
    dx_set_descriptor_heaps();
  }
  UINT base = f.srv_used;
  f.srv_used += count;
  D3D12_CPU_DESCRIPTOR_HANDLE c =
      f.srv_heap->GetCPUDescriptorHandleForHeapStart();
  c.ptr += (SIZE_T)base * g.srv_stride;
  D3D12_GPU_DESCRIPTOR_HANDLE gp =
      f.srv_heap->GetGPUDescriptorHandleForHeapStart();
  gp.ptr += (UINT64)base * g.srv_stride;
  *cpu = c;
  *gpu = gp;
  return true;
}

// Set the one-sampler table of each s register: the bound texture's
// (filter, wrap), or LINEAR / REPEAT when no bound texture uses it.
template <typename BoundTextures>
void dx_set_sampler_tables(const ShaderReflection *refl,
                           const BoundTextures &texs, int tex_count,
                           const StageTables *t, bool compute) {
  UINT idx[kMaxSamplerRegs] = {};
  for (int i = 0; i < tex_count && refl; ++i) {
    DxImage *im = (DxImage *)texs[i].image;
    if (!texs[i].name || !im || !im->res)
      continue;
    for (int j = 0; j < refl->tex_count; ++j) {
      const ShaderTexture *rt = &refl->texs[j];
      if (rt->smp_slot >= 0 && rt->smp_slot < t->smp_count &&
          strcmp(rt->name, texs[i].name) == 0)
        idx[rt->smp_slot] = dx_sampler_index(im->filter, im->wrap);
    }
  }
  for (int i = 0; i < t->smp_count; ++i) {
    D3D12_GPU_DESCRIPTOR_HANDLE h =
        g.smp_heap->GetGPUDescriptorHandleForHeapStart();
    h.ptr += (UINT64)idx[i] * g.smp_stride;
    if (compute)
      g.cl->SetComputeRootDescriptorTable((UINT)(t->smp_root + i), h);
    else
      dx_set_graphics_table(t->smp_root + i, h);
  }
}

void dx_write_null_srv(D3D12_CPU_DESCRIPTOR_HANDLE at) {
  D3D12_SHADER_RESOURCE_VIEW_DESC sd = {};
  sd.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
  sd.ViewDimension = D3D12_SRV_DIMENSION_TEXTURE2D;
  sd.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
  sd.Texture2D.MipLevels = 1;
  g.device->CreateShaderResourceView(nullptr, &sd, at);
}

void dx_write_image_srv(D3D12_CPU_DESCRIPTOR_HANDLE at, DxImage *im) {
  D3D12_SHADER_RESOURCE_VIEW_DESC sd = {};
  sd.Format = dx_srv_format(im->fmt);
  sd.ViewDimension = D3D12_SRV_DIMENSION_TEXTURE2D;
  sd.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
  sd.Texture2D.MipLevels = 1;
  g.device->CreateShaderResourceView(im->res.Get(), &sd, at);
}

void dx_table_cache_reset(TableCache &c, bool shrink) {
  // Do not keep the size of a single heavy frame.
  if (shrink && c.entries.size() > kTableCacheMin &&
      c.count * 8 < c.entries.size()) {
    std::vector<TableCacheEntry>().swap(c.entries);
    std::vector<SrvSlotKey>().swap(c.keys);
  }
  if (++c.epoch == 0) {
    for (TableCacheEntry &e : c.entries)
      e.epoch = 0;
    c.epoch = 1;
  }
  c.count = 0;
  c.keys.clear();
}

uint64_t dx_table_hash(const SrvSlotKey *keys, int n) {
  uint64_t h = (uint64_t)n;
  for (int i = 0; i < n; ++i) {
    h = (h ^ keys[i].id) * 0x9E3779B97F4A7C15ull;
    h = (h ^ keys[i].first) * 0x9E3779B97F4A7C15ull;
    h = (h ^ keys[i].layout) * 0x9E3779B97F4A7C15ull;
  }
  return h;
}

// Index of the entry with the same sequence as keys, or of the slot to insert
// into if there is none.
size_t dx_table_find(const TableCache &c, uint64_t h, const SrvSlotKey *keys,
                     int n) {
  size_t mask = c.entries.size() - 1;
  for (size_t i = (size_t)(h ^ (h >> 32)) & mask;; i = (i + 1) & mask) {
    const TableCacheEntry &e = c.entries[i];
    if (e.epoch != c.epoch ||
        (e.hash == h && e.n == n &&
         memcmp(&c.keys[e.key_off], keys, (size_t)n * sizeof(*keys)) == 0))
      return i;
  }
}

void dx_table_cache_grow(TableCache &c) {
  size_t cap = c.entries.empty() ? kTableCacheMin : c.entries.size() * 2;
  std::vector<TableCacheEntry> old(cap);
  old.swap(c.entries);
  for (const TableCacheEntry &e : old) {
    if (e.epoch != c.epoch)
      continue;
    size_t mask = cap - 1;
    size_t i = (size_t)(e.hash ^ (e.hash >> 32)) & mask;
    while (c.entries[i].epoch == c.epoch)
      i = (i + 1) & mask;
    c.entries[i] = e;
  }
}

// The SRV table holding `keys`: one written earlier this frame, or a fresh
// one with *fresh set for the caller to fill.
bool dx_srv_table(const SrvSlotKey *keys, int n, bool *fresh,
                  D3D12_CPU_DESCRIPTOR_HANDLE *cpu,
                  D3D12_GPU_DESCRIPTOR_HANDLE *gpu) {
  TableCache &c = g.frames[g.slot].tables;
  uint64_t h = dx_table_hash(keys, n);
  if (!c.entries.empty()) {
    const TableCacheEntry &e = c.entries[dx_table_find(c, h, keys, n)];
    if (e.epoch == c.epoch) {
      *fresh = false;
      gpu->ptr = e.gpu;
      return true;
    }
  }
  // If the allocation switches the heap, the map becomes empty, so look for the
  // insert slot after allocating.
  if (!dx_srv_alloc((UINT)n, cpu, gpu))
    return false;
  *fresh = true;
  if ((c.count + 1) * 2 > c.entries.size())
    dx_table_cache_grow(c);
  TableCacheEntry &e = c.entries[dx_table_find(c, h, keys, n)];
  e.epoch = c.epoch;
  e.n = n;
  e.hash = h;
  e.key_off = c.keys.size();
  e.gpu = gpu->ptr;
  c.keys.insert(c.keys.end(), keys, keys + n);
  c.count++;
  return true;
}

// Bind the graphics texture/sampler tables from a BindingsDesc. Registers
// are program-unique (VS+FS linked as one program) so one SRV table + the
// sampler tables cover both stages. Returns false when no SRV table could be
// allocated.
bool dx_bind_textures(const BindingsDesc *b, const StageTables *t) {
  const ShaderReflection *refl = b->refl;
  int n = t->srv_count;

  if (n > 0) {
    // After deciding the view for each t register, use a table with the same
    // sequence if one was already written this frame.
    SrvSlotKey keys[kMaxSrvSlots];
    DxImage *ims[kMaxSrvSlots];
    DxBuffer *bufs[kMaxSrvSlots];
    for (int i = 0; i < n; ++i) {
      keys[i] = SrvSlotKey{0, 0, 0};
      ims[i] = nullptr;
      bufs[i] = nullptr;
    }
    for (int i = 0; i < b->texture_count && refl; ++i) {
      if (!b->textures[i].name)
        continue;
      for (int j = 0; j < refl->tex_count; ++j) {
        const ShaderTexture *rt = &refl->texs[j];
        if (strcmp(rt->name, b->textures[i].name) != 0)
          continue;
        DxImage *im = (DxImage *)b->textures[i].image;
        if (!im || !im->res)
          continue;
        if (rt->img_slot >= 0 && rt->img_slot < n) {
          keys[rt->img_slot] = SrvSlotKey{im->gen, 0, 0};
          ims[rt->img_slot] = im;
          bufs[rt->img_slot] = nullptr;
        }
        // Keep scanning: the same texture name can be consumed by both stages
        // (two reflection entries pointing at distinct registers).
      }
    }
    // Graphics-stage read-only storage buffers (StructuredBuffer<T>) live in
    // the same t-register table as textures.
    for (int i = 0; i < b->storage_buf_count && refl; ++i) {
      if (!b->storage_bufs[i].name)
        continue;
      for (int j = 0; j < refl->storage_buf_count; ++j) {
        const ShaderStorageBuf *sb = &refl->storage_bufs[j];
        if (!sb->readonly || strcmp(sb->name, b->storage_bufs[i].name) != 0)
          continue;
        DxBuffer *buf = (DxBuffer *)b->storage_bufs[i].buf;
        if (!buf || !buf->res)
          continue;
        if (sb->slot >= 0 && sb->slot < n) {
          UINT stride = sb->elem_stride > 0 ? (UINT)sb->elem_stride : 4;
          size_t bytes =
              b->storage_bufs[i].bytes ? b->storage_bufs[i].bytes : buf->bytes;
          UINT elems = (UINT)(bytes / stride);
          keys[sb->slot] =
              SrvSlotKey{buf->gen, b->storage_bufs[i].offset / stride,
                         (uint64_t)elems << 32 | stride};
          ims[sb->slot] = nullptr;
          bufs[sb->slot] = buf;
        }
      }
    }

    bool fresh;
    D3D12_CPU_DESCRIPTOR_HANDLE srv_cpu = {};
    D3D12_GPU_DESCRIPTOR_HANDLE srv_gpu = {};
    if (!dx_srv_table(keys, n, &fresh, &srv_cpu, &srv_gpu))
      return false;
    for (int i = 0; fresh && i < n; ++i) {
      D3D12_CPU_DESCRIPTOR_HANDLE h = srv_cpu;
      h.ptr += (SIZE_T)i * g.srv_stride;
      if (ims[i]) {
        dx_write_image_srv(h, ims[i]);
      } else if (bufs[i]) {
        D3D12_SHADER_RESOURCE_VIEW_DESC sd = {};
        sd.Format = DXGI_FORMAT_UNKNOWN;
        sd.ViewDimension = D3D12_SRV_DIMENSION_BUFFER;
        sd.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
        sd.Buffer.FirstElement = keys[i].first;
        sd.Buffer.NumElements = (UINT)(keys[i].layout >> 32);
        sd.Buffer.StructureByteStride = (UINT)(keys[i].layout & 0xffffffffu);
        g.device->CreateShaderResourceView(bufs[i]->res.Get(), &sd, h);
      } else {
        dx_write_null_srv(h);
      }
    }
    dx_set_graphics_table(t->srv_root, srv_gpu);
  }
  dx_set_sampler_tables(refl, b->textures, b->texture_count, t,
                        /*compute=*/false);
  return true;
}

void dx_apply_bindings(const BindingsDesc *b) {
  if (!g.recording || !g_current_pip)
    return;
  g_bindings_ok = true;

  if (b->ibuf) {
    DxBuffer *ib = (DxBuffer *)b->ibuf;
    if (ib && ib->res) {
      D3D12_INDEX_BUFFER_VIEW v = {};
      v.BufferLocation = ib->res->GetGPUVirtualAddress() + b->ibuf_offset;
      v.SizeInBytes = (UINT)(b->ibuf_bytes ? b->ibuf_bytes : ib->bytes);
      v.Format = DXGI_FORMAT_R32_UINT;
      if (memcmp(&v, &g_bound.ib, sizeof(v)) != 0) {
        g.cl->IASetIndexBuffer(&v);
        g_bound.ib = v;
      }
      g_last_indexed = true;
    } else {
      g_last_indexed = false;
    }
  } else {
    g_last_indexed = false;
  }

  if (b->refl && !dx_bind_textures(b, &g_current_pip->tables))
    g_bindings_ok = false;
}

void dx_apply_uniforms(SglShaderStage stage, int slot, const void *data,
                       size_t bytes) {
  if (!g.recording || !g_current_pip || !data || bytes == 0)
    return;
  if (stage == SGL_STAGE_COMPUTE)
    return; // compute uniforms flow through dx_dispatch
  if (slot < 0 || slot >= SGL_MAX_UNIFORM_BLOCKS)
    return;
  // Registers are program-unique across stages, so the b register alone
  // identifies the root param.
  int root = g_current_pip->tables.ub_root[slot];
  if (root < 0)
    return;
  UploadAlloc ua;
  if (!dx_upload_alloc(bytes, D3D12_CONSTANT_BUFFER_DATA_PLACEMENT_ALIGNMENT,
                       &ua)) {
    g_uniforms_failed |= 1u << slot;
    return;
  }
  g_uniforms_failed &= ~(1u << slot);
  memcpy(ua.cpu, data, bytes);
  g.cl->SetGraphicsRootConstantBufferView((UINT)root, ua.gpu);
}

void dx_draw(int base, int count, int instance_count) {
  if (!g.recording || !g_current_pip)
    return;
  if (!g_bindings_ok || g_uniforms_failed) {
    g_skipped_draws++;
    return;
  }
  UINT instances = (UINT)(instance_count > 0 ? instance_count : 1);
  if (g_last_indexed) {
    g.cl->DrawIndexedInstanced((UINT)count, instances, (UINT)base, 0, 0);
  } else {
    g.cl->DrawInstanced((UINT)count, instances, (UINT)base, 0);
  }
}

void dx_set_scissor(int x, int y, int w, int h) {
  if (!g.recording || !g.in_pass)
    return;
  D3D12_RECT sc = {(LONG)x, (LONG)y, (LONG)(x + w), (LONG)(y + h)};
  g.cl->RSSetScissorRects(1, &sc);
}

void dx_write_null_uav(D3D12_CPU_DESCRIPTOR_HANDLE at) {
  D3D12_UNORDERED_ACCESS_VIEW_DESC ud = {};
  ud.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
  ud.ViewDimension = D3D12_UAV_DIMENSION_TEXTURE2D;
  g.device->CreateUnorderedAccessView(nullptr, nullptr, &ud, at);
}

void dx_dispatch(Process *proc, const ComputeDispatchDesc *d) {
  (void)proc;
  if (!g.recording) {
    SDL_Log("d3d12: dispatch: no open frame");
    return;
  }
  DxPipelineFull *p = (DxPipelineFull *)d->pipeline;
  if (!p || !p->is_compute || !p->compute_pso) {
    SDL_Log("d3d12: dispatch: not a compute pipeline");
    return;
  }
  const StageTables *t = &p->tables;
  const ShaderReflection *refl = d->refl ? d->refl : &p->refl;

  g.cl->SetPipelineState(p->compute_pso);
  g_bound.pso = nullptr;
  g.cl->SetComputeRootSignature(p->root_sig);

  for (int i = 0; i < d->uniform_count; ++i) {
    int slot = d->uniforms[i].slot;
    if (slot < 0 || slot >= SGL_MAX_UNIFORM_BLOCKS || !d->uniforms[i].data ||
        d->uniforms[i].bytes == 0)
      continue;
    int root = t->ub_root[slot];
    if (root < 0)
      continue;
    UploadAlloc ua;
    if (!dx_upload_alloc(d->uniforms[i].bytes,
                         D3D12_CONSTANT_BUFFER_DATA_PLACEMENT_ALIGNMENT, &ua)) {
      g_skipped_dispatches++;
      return;
    }
    memcpy(ua.cpu, d->uniforms[i].data, d->uniforms[i].bytes);
    g.cl->SetComputeRootConstantBufferView((UINT)root, ua.gpu);
  }

  // SRV table (sampled textures + readonly structured buffers, t registers)
  // followed by the UAV table, allocated together so a heap switch can't
  // separate them.
  D3D12_CPU_DESCRIPTOR_HANDLE srv_cpu = {}, uav_cpu = {};
  D3D12_GPU_DESCRIPTOR_HANDLE srv_gpu = {}, uav_gpu = {};
  if (t->srv_count + t->uav_count > 0) {
    if (!dx_srv_alloc((UINT)(t->srv_count + t->uav_count), &srv_cpu,
                      &srv_gpu)) {
      g_skipped_dispatches++;
      return;
    }
    uav_cpu = srv_cpu;
    uav_cpu.ptr += (SIZE_T)t->srv_count * g.srv_stride;
    uav_gpu = srv_gpu;
    uav_gpu.ptr += (UINT64)t->srv_count * g.srv_stride;
    for (int i = 0; i < t->srv_count; ++i) {
      D3D12_CPU_DESCRIPTOR_HANDLE h = srv_cpu;
      h.ptr += (SIZE_T)i * g.srv_stride;
      dx_write_null_srv(h);
    }
    for (int i = 0; i < t->uav_count; ++i) {
      D3D12_CPU_DESCRIPTOR_HANDLE h = uav_cpu;
      h.ptr += (SIZE_T)i * g.srv_stride;
      dx_write_null_uav(h);
    }
  }

  for (int i = 0; i < d->texture_count; ++i) {
    if (!d->textures[i].name)
      continue;
    for (int k = 0; k < refl->tex_count; ++k) {
      const ShaderTexture *rt = &refl->texs[k];
      if (strcmp(rt->name, d->textures[i].name) != 0)
        continue;
      DxImage *im = (DxImage *)d->textures[i].image;
      if (!im || !im->res)
        break;
      if (rt->img_slot >= 0 && rt->img_slot < t->srv_count) {
        D3D12_CPU_DESCRIPTOR_HANDLE h = srv_cpu;
        h.ptr += (SIZE_T)rt->img_slot * g.srv_stride;
        dx_write_image_srv(h, im);
      }
      break;
    }
  }

  for (int i = 0; i < d->n_storage_bufs; ++i) {
    if (!d->storage_bufs[i].name)
      continue;
    for (int k = 0; k < refl->storage_buf_count; ++k) {
      const ShaderStorageBuf *sb = &refl->storage_bufs[k];
      if (strcmp(sb->name, d->storage_bufs[i].name) != 0)
        continue;
      DxBuffer *buf = (DxBuffer *)d->storage_bufs[i].buf;
      if (!buf || !buf->res)
        break;
      UINT stride = sb->elem_stride > 0 ? (UINT)sb->elem_stride : 4;
      size_t bytes =
          d->storage_bufs[i].bytes ? d->storage_bufs[i].bytes : buf->bytes;
      UINT64 first = d->storage_bufs[i].offset / stride;
      UINT elems = (UINT)(bytes / stride);
      if (sb->readonly) {
        if (sb->slot >= 0 && sb->slot < t->srv_count) {
          D3D12_SHADER_RESOURCE_VIEW_DESC sd = {};
          sd.Format = DXGI_FORMAT_UNKNOWN;
          sd.ViewDimension = D3D12_SRV_DIMENSION_BUFFER;
          sd.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
          sd.Buffer.FirstElement = first;
          sd.Buffer.NumElements = elems;
          sd.Buffer.StructureByteStride = stride;
          D3D12_CPU_DESCRIPTOR_HANDLE h = srv_cpu;
          h.ptr += (SIZE_T)sb->slot * g.srv_stride;
          g.device->CreateShaderResourceView(buf->res.Get(), &sd, h);
        }
      } else {
        if (sb->slot >= 0 && sb->slot < t->uav_count) {
          D3D12_UNORDERED_ACCESS_VIEW_DESC ud = {};
          ud.Format = DXGI_FORMAT_UNKNOWN;
          ud.ViewDimension = D3D12_UAV_DIMENSION_BUFFER;
          ud.Buffer.FirstElement = first;
          ud.Buffer.NumElements = elems;
          ud.Buffer.StructureByteStride = stride;
          D3D12_CPU_DESCRIPTOR_HANDLE h = uav_cpu;
          h.ptr += (SIZE_T)sb->slot * g.srv_stride;
          g.device->CreateUnorderedAccessView(buf->res.Get(), nullptr, &ud, h);
        }
      }
      break;
    }
  }

  for (int i = 0; i < d->n_storage_textures; ++i) {
    if (!d->storage_textures[i].name)
      continue;
    for (int k = 0; k < refl->storage_tex_count; ++k) {
      const ShaderStorageTexture *st = &refl->storage_texs[k];
      if (strcmp(st->name, d->storage_textures[i].name) != 0)
        continue;
      DxImage *im = (DxImage *)d->storage_textures[i].image;
      if (!im || !im->res)
        break;
      if (st->readonly) {
        if (st->slot >= 0 && st->slot < t->srv_count) {
          D3D12_CPU_DESCRIPTOR_HANDLE h = srv_cpu;
          h.ptr += (SIZE_T)st->slot * g.srv_stride;
          dx_write_image_srv(h, im);
        }
      } else {
        if (st->slot >= 0 && st->slot < t->uav_count) {
          D3D12_UNORDERED_ACCESS_VIEW_DESC ud = {};
          ud.Format = im->dxgi;
          ud.ViewDimension = D3D12_UAV_DIMENSION_TEXTURE2D;
          D3D12_CPU_DESCRIPTOR_HANDLE h = uav_cpu;
          h.ptr += (SIZE_T)st->slot * g.srv_stride;
          g.device->CreateUnorderedAccessView(im->res.Get(), nullptr, &ud, h);
        }
      }
      break;
    }
  }

  if (t->srv_root >= 0)
    g.cl->SetComputeRootDescriptorTable((UINT)t->srv_root, srv_gpu);
  dx_set_sampler_tables(refl, d->textures, d->texture_count, t,
                        /*compute=*/true);
  if (t->uav_root >= 0)
    g.cl->SetComputeRootDescriptorTable((UINT)t->uav_root, uav_gpu);

  g.cl->Dispatch((UINT)(d->groups_x > 0 ? d->groups_x : 1),
                 (UINT)(d->groups_y > 0 ? d->groups_y : 1),
                 (UINT)(d->groups_z > 0 ? d->groups_z : 1));

  // Order the storage writes against whatever reads them next.
  dx_global_barrier(g.cl.Get());
}

// --- readback
// -----------------------------------------------------------------

int dx_readback_src_bpp(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_RGBA8:
  case SGL_PF_BGRA8:
    return 4;
  case SGL_PF_R8:
    return 1;
  default:
    return 0;
  }
}

// A readback records its copy into the frame list, so it reads what the
// frame recorded before it, and completes with the fence end_frame signals.
// poll checks that fence and only blocks when asked to wait.
struct DxReadbackRequest {
  ComPtr<ID3D12Resource> rb;
  size_t row_pitch = 0;
  int w = 0, h = 0;
  SglPixelFormat src_fmt = SGL_PF_RGBA8;
  uint64_t fence_value = 0; // 0 until the frame's fence is signaled
};
// Requests recorded into the open frame list.
std::vector<DxReadbackRequest *> g_frame_readbacks;

void dx_readbacks_submitted(uint64_t fence_value) {
  for (DxReadbackRequest *req : g_frame_readbacks)
    req->fence_value = fence_value;
  g_frame_readbacks.clear();
}

bool dx_request_readback_image(Process *proc, BackendImage image, int w, int h,
                               SglPixelFormat src_fmt, BackendReadback *out) {
  (void)proc;
  if (!out)
    return false;
  *out = 0;
  DxImage *im = (DxImage *)image;
  if (!im || !im->res || w <= 0 || h <= 0)
    return false;
  int bpp = dx_readback_src_bpp(src_fmt);
  if (bpp == 0) {
    SDL_Log("d3d12: readback: unsupported format %d", (int)src_fmt);
    return false;
  }
  size_t src_pitch = (size_t)w * bpp;
  size_t row_pitch = (src_pitch + D3D12_TEXTURE_DATA_PITCH_ALIGNMENT - 1) &
                     ~(size_t)(D3D12_TEXTURE_DATA_PITCH_ALIGNMENT - 1);

  ComPtr<ID3D12Resource> rb;
  D3D12_HEAP_PROPERTIES hp = {};
  hp.Type = D3D12_HEAP_TYPE_READBACK;
  D3D12_RESOURCE_DESC1 rd = {};
  rd.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
  rd.Width = row_pitch * h;
  rd.Height = 1;
  rd.DepthOrArraySize = 1;
  rd.MipLevels = 1;
  rd.SampleDesc.Count = 1;
  rd.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
  if (FAILED(g.device10->CreateCommittedResource3(
          &hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_BARRIER_LAYOUT_UNDEFINED,
          nullptr, nullptr, 0, nullptr, IID_PPV_ARGS(&rb)))) {
    SDL_Log("d3d12: readback: alloc failed");
    return false;
  }

  D3D12_TEXTURE_COPY_LOCATION src = {};
  src.pResource = im->res.Get();
  src.Type = D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
  D3D12_TEXTURE_COPY_LOCATION dst = {};
  dst.pResource = rb.Get();
  dst.Type = D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
  dst.PlacedFootprint.Footprint.Format = dx_format(src_fmt);
  dst.PlacedFootprint.Footprint.Width = (UINT)w;
  dst.PlacedFootprint.Footprint.Height = (UINT)h;
  dst.PlacedFootprint.Footprint.Depth = 1;
  dst.PlacedFootprint.Footprint.RowPitch = (UINT)row_pitch;
  D3D12_BOX box = {0, 0, 0, (UINT)w, (UINT)h, 1};
  DxReadbackRequest *req = new DxReadbackRequest();
  req->row_pitch = row_pitch;
  req->w = w;
  req->h = h;
  req->src_fmt = src_fmt;
  if (!g.recording) {
    // Outside a frame no frame submit follows: finish it here.
    OneShotList one;
    if (!one.ok) {
      delete req;
      return false;
    }
    one.cl->CopyTextureRegion(&dst, 0, 0, 0, &src, &box);
    one.submit_and_wait();
    req->fence_value = g.fence_next - 1; // signaled by the wait
  } else {
    dx_global_barrier(g.cl.Get());
    g.cl->CopyTextureRegion(&dst, 0, 0, 0, &src, &box);
    g_frame_readbacks.push_back(req);
  }
  req->rb = std::move(rb);
  *out = (BackendReadback)req;
  return true;
}

ReadbackPollStatus dx_poll_readback(BackendReadback h, bool wait,
                                    ReadbackResult *out) {
  if (!h || !out)
    return READBACK_POLL_ERROR;
  DxReadbackRequest *req = (DxReadbackRequest *)h;
  if (!req->rb)
    return READBACK_POLL_ERROR;
  if (req->fence_value == 0)
    return READBACK_POLL_PENDING;
  if (g.fence->GetCompletedValue() < req->fence_value) {
    if (!wait)
      return READBACK_POLL_PENDING;
    dx_wait_for_fence(req->fence_value);
  }

  int w = req->w, h_ = req->h;
  size_t src_pitch = (size_t)w * dx_readback_src_bpp(req->src_fmt);
  size_t dst_stride = (size_t)w * 4;
  uint8_t *mapped = nullptr;
  D3D12_RANGE range = {0, req->row_pitch * (size_t)h_};
  if (FAILED(req->rb->Map(0, &range, (void **)&mapped))) {
    SDL_Log("d3d12: readback: map failed");
    req->rb.Reset();
    return READBACK_POLL_ERROR;
  }
  uint8_t *rgba = (uint8_t *)malloc(dst_stride * h_);
  if (rgba) {
    for (int y = 0; y < h_; ++y) {
      const uint8_t *srow = mapped + req->row_pitch * y;
      uint8_t *drow = rgba + dst_stride * y;
      if (req->src_fmt == SGL_PF_RGBA8) {
        memcpy(drow, srow, src_pitch);
      } else if (req->src_fmt == SGL_PF_BGRA8) {
        for (int x = 0; x < w; ++x) {
          drow[x * 4 + 0] = srow[x * 4 + 2];
          drow[x * 4 + 1] = srow[x * 4 + 1];
          drow[x * 4 + 2] = srow[x * 4 + 0];
          drow[x * 4 + 3] = srow[x * 4 + 3];
        }
      } else { // R8
        for (int x = 0; x < w; ++x) {
          uint8_t v = srow[x];
          drow[x * 4 + 0] = v;
          drow[x * 4 + 1] = v;
          drow[x * 4 + 2] = v;
          drow[x * 4 + 3] = 255;
        }
      }
    }
  }
  D3D12_RANGE no_write = {0, 0};
  req->rb->Unmap(0, &no_write);
  req->rb.Reset();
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

void dx_destroy_readback(BackendReadback h) {
  if (!h)
    return;
  DxReadbackRequest *req = (DxReadbackRequest *)h;
  for (size_t i = 0; i < g_frame_readbacks.size(); ++i) {
    if (g_frame_readbacks[i] == req) {
      g_frame_readbacks.erase(g_frame_readbacks.begin() + i);
      break;
    }
  }
  // The copy may still be recorded or running.
  if (req->rb)
    dx_defer_release(std::move(req->rb), nullptr, nullptr);
  delete req;
}

// Copy the current backbuffer to a readback buffer, submit the frame list
// (without presenting) and wait, then write the PNG. end_frame sees
// submitted_before_present and only presents + signals.
bool dx_capture(Process *proc, const char *path) {
  (void)proc;
  if (!g.recording) {
    SDL_Log("d3d12: capture: no open frame");
    return false;
  }
  int w = g.sw_w, h = g.sw_h;
  size_t src_pitch = (size_t)w * 4;
  size_t row_pitch = (src_pitch + D3D12_TEXTURE_DATA_PITCH_ALIGNMENT - 1) &
                     ~(size_t)(D3D12_TEXTURE_DATA_PITCH_ALIGNMENT - 1);

  ComPtr<ID3D12Resource> rb;
  D3D12_HEAP_PROPERTIES hp = {};
  hp.Type = D3D12_HEAP_TYPE_READBACK;
  D3D12_RESOURCE_DESC1 rd = {};
  rd.Dimension = D3D12_RESOURCE_DIMENSION_BUFFER;
  rd.Width = row_pitch * h;
  rd.Height = 1;
  rd.DepthOrArraySize = 1;
  rd.MipLevels = 1;
  rd.SampleDesc.Count = 1;
  rd.Layout = D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
  if (FAILED(g.device10->CreateCommittedResource3(
          &hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_BARRIER_LAYOUT_UNDEFINED,
          nullptr, nullptr, 0, nullptr, IID_PPV_ARGS(&rb)))) {
    SDL_Log("d3d12: capture: readback alloc failed");
    return false;
  }

  // The buffer rests in PRESENT after the last pass, and that layout
  // allows copy-source reads; only the ordering is needed.
  dx_global_barrier(g.cl.Get());
  D3D12_TEXTURE_COPY_LOCATION src = {};
  src.pResource = g.backbuffers[g.bb_index].Get();
  src.Type = D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
  src.SubresourceIndex = 0;
  D3D12_TEXTURE_COPY_LOCATION dst = {};
  dst.pResource = rb.Get();
  dst.Type = D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
  dst.PlacedFootprint.Footprint.Format = kSwapchainFormat;
  dst.PlacedFootprint.Footprint.Width = (UINT)w;
  dst.PlacedFootprint.Footprint.Height = (UINT)h;
  dst.PlacedFootprint.Footprint.Depth = 1;
  dst.PlacedFootprint.Footprint.RowPitch = (UINT)row_pitch;
  g.cl->CopyTextureRegion(&dst, 0, 0, 0, &src, nullptr);

  dx_timestamps_resolve();
  g.cl->Close();
  g.recording = false;
  g.submitted_before_present = true;
  ID3D12CommandList *lists[] = {g.cl.Get()};
  g.queue->ExecuteCommandLists(1, lists);
  dx_wait_idle();

  uint8_t *mapped = nullptr;
  D3D12_RANGE range = {0, row_pitch * h};
  if (FAILED(rb->Map(0, &range, (void **)&mapped))) {
    SDL_Log("d3d12: capture: map failed");
    return false;
  }
  uint8_t *rgba = (uint8_t *)malloc(src_pitch * h);
  if (!rgba) {
    rb->Unmap(0, nullptr);
    return false;
  }
  for (int y = 0; y < h; ++y)
    memcpy(rgba + src_pitch * y, mapped + row_pitch * y, src_pitch);
  D3D12_RANGE no_write = {0, 0};
  rb->Unmap(0, &no_write);

  int ok = stbi_write_png(path, w, h, 4, rgba, (int)src_pitch);
  free(rgba);
  if (!ok) {
    SDL_Log("d3d12: capture: stbi_write_png failed");
    return false;
  }
  return true;
}

SglPixelFormat dx_swapchain_color_format(Process *proc) {
  (void)proc;
  return SGL_PF_RGBA8;
}

} // anonymous namespace

extern "C" const RenderBackend g_backend_d3d12 = {
    "d3d12",
    dx_init,
    dx_shutdown,
    dx_begin_frame,
    dx_end_frame,
    dx_make_buffer,
    dx_make_image,
    dx_make_shader,
    dx_make_pipeline,
    dx_destroy_buffer,
    dx_destroy_image,
    dx_destroy_shader,
    dx_destroy_pipeline,
    dx_update_buffer,
    dx_update_image,
    dx_frame_buffer,
    dx_begin_pass,
    dx_end_pass,
    dx_apply_pipeline,
    dx_apply_bindings,
    dx_apply_uniforms,
    dx_draw,
    dx_set_scissor,
    dx_dispatch,
    dx_request_readback_image,
    dx_poll_readback,
    dx_destroy_readback,
    dx_capture,
    /*capture_before_end_frame=*/true,
    dx_swapchain_color_format,
    /*cannot_block_on_gpu=*/false,
    /*request_capture=*/nullptr,
    /*binds_whole_buffers=*/false,
    dx_timestamp,
};
