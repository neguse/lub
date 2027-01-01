#pragma once
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#include "enums.h"

#ifdef __cplusplus
extern "C" {
#endif

#define SGL_MAX_UB_MEMBERS 32
#define SGL_MAX_TEXTURES 8
#define SGL_MAX_UNIFORM_BLOCKS 2
// The most floats of one uniform block
#define SGL_MAX_UNIFORM_FLOATS 512
#define SGL_MAX_STORAGE_BUFS 4
#define SGL_MAX_STORAGE_TEXTURES 4

// The registers of D3D12 are those of a whole draw. tcs writes its corners and
// its pixels without knowing which go together, so the pixels count theirs from
// behind the most that corners may have. The HLSL of tcs has the same numbers
// (FirstT and FirstS in src/tcs/Split/TextWriter.cs). Each has one block of
// slots: b0 for the pixels and b1 for the corners. Slang puts the block of a
// fragment shader that it compiles alone in b0, and that of Gfx.Pick goes with
// the corners of tcs (src/pick.c).
#define TCS_PIXEL_T (SGL_MAX_TEXTURES + SGL_MAX_STORAGE_BUFS)
#define TCS_PIXEL_S SGL_MAX_TEXTURES

typedef enum SglShaderStage {
  SGL_STAGE_NONE = 0,
  SGL_STAGE_VERTEX = 1,
  SGL_STAGE_FRAGMENT = 2,
  SGL_STAGE_COMPUTE = 3,
} SglShaderStage;

typedef struct ShaderUniformMember {
  char name[32];
  int offset_floats;
  int comp_count; // mat4 = 16, vec3 = 3, vec4 = 4, etc.
  // The values lie in runs of run_floats, and a run begins every stride_floats.
  // A run is a row of a matrix or an element of an array, or all the values
  // when there is no gap between them.
  int run_floats;
  int stride_floats;
} ShaderUniformMember;

typedef struct ShaderUniformBlock {
  char name[32];
  int slot;
  SglShaderStage stage;
  int size_floats;
  int member_count;
  ShaderUniformMember members[SGL_MAX_UB_MEMBERS];
} ShaderUniformBlock;

typedef struct ShaderTexture {
  char name[32];
  // Variable name of the separate SamplerState paired with this texture;
  // empty for a combined Sampler2D or a texture without a sampler.
  char smp_name[32];
  int img_slot;
  int smp_slot;
  SglShaderStage stage;
} ShaderTexture;

typedef struct ShaderStorageBuf {
  char name[32];
  int slot;
  SglShaderStage stage;
  bool readonly;
  // Element size in bytes of StructuredBuffer<T>. The d3d12 backend needs it
  // for D3D12_BUFFER_SRV/UAV StructureByteStride; 0 when unknown (an element
  // type the WGSL target's reflection JSON does not describe).
  int elem_stride;
} ShaderStorageBuf;

typedef struct ShaderStorageTexture {
  char name[32];
  int slot;
  SglShaderStage stage;
  SglPixelFormat access_format;
  bool readonly;
} ShaderStorageTexture;

typedef struct ShaderReflection {
  int ub_count;
  ShaderUniformBlock ubs[SGL_MAX_UNIFORM_BLOCKS];
  int tex_count;
  ShaderTexture texs[SGL_MAX_TEXTURES];
  // Compute-only reflection. is_compute=true for compute shaders compiled via
  // shader_compile_compute; ubs/texs/storage_bufs may still be populated for
  // graphics shaders that use those resources.
  bool is_compute;
  int workgroup[3]; // [numthreads(x,y,z)] from cs entry point
  int storage_buf_count;
  ShaderStorageBuf storage_bufs[SGL_MAX_STORAGE_BUFS];
  int storage_tex_count;
  ShaderStorageTexture storage_texs[SGL_MAX_STORAGE_TEXTURES];
} ShaderReflection;

// Opaque shader byte-blob, owner = caller (free with shader_blob_free).
//
// On native builds this is the SPIR-V module bytes produced by Slang
// (DXIL bytecode for the d3d12 target), hence the historical field name
// `spirv`. The WGSL target (the wasm build's only one) stashes WGSL source
// bytes into the same buffer, and the metal target stores MSL source the
// same way. The field stays a generic byte container
// so the same struct serves every target.
typedef struct ShaderBlob {
  uint32_t *spirv;
  size_t bytes;
} ShaderBlob;

// Target backend for shader codegen. SDL_GPU expects a per-stage Vulkan
// descriptor-set layout (vs textures=0/UB=1, fs textures=2/UB=3) so the
// SPIR-V emitted by Slang has to be rewritten to match. D3D12 emits DXIL
// instead; no patching, the reflection slots are the HLSL register indices per
// register class (b/t/s/u). WGSL is what the webgpu backend
// runs: the wasm build compiles it with slang-wasm in the page, native
// builds with Slang to export a web package; bind groups follow
// backend_webgpu.c's layout. Metal emits MSL source text (NUL-terminated, like
// WGSL); the reflection slots are the [[buffer]] / [[texture]] / [[sampler]]
// indices of the text, counted per stage. A stage of tcs comes in the form of
// the target (shader_form).
typedef enum ShaderTargetBackend {
  SHADER_TARGET_WGSL = 0,
  SHADER_TARGET_SDLGPU = 1,
  SHADER_TARGET_D3D12 = 2,
  SHADER_TARGET_METAL = 3,
} ShaderTargetBackend;

// The form in which tcs writes a stage for this target, by the name that tcs
// has for it (src/tcs/Split/Form.cs). NULL: it writes none for it.
const char *shader_form(ShaderTargetBackend target);

// A source is Slang, or a stage that tcs wrote (Form.cs says how the text
// looks).
bool shader_compile(const char *vs_src, const char *fs_src,
                    ShaderTargetBackend target, ShaderBlob *out_vs,
                    ShaderBlob *out_fs, ShaderReflection *out_refl,
                    char *err_buf, size_t err_buf_size);

bool shader_compile_compute(const char *cs_src, ShaderTargetBackend target,
                            ShaderBlob *out_cs, ShaderReflection *out_refl,
                            char *err_buf, size_t err_buf_size);

void shader_blob_free(ShaderBlob *b);

#ifdef __cplusplus
}
#endif
