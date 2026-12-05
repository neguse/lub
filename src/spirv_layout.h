#pragma once
#include "shader.h"

#ifdef __cplusplus
extern "C" {
#endif

// The descriptor set and binding each shader resource sits at in
// SHADER_TARGET_SDLGPU SPIR-V. shader.cpp rewrites the SPIR-V decorations to
// these numbers, and the sdlgpu backend (SDL_GPU) and the vulkan backend run
// shaders with a layout of these numbers. The sets follow the SDL_GPU rule
// (SDL_CreateGPUShader and SDL_CreateGPUComputePipeline in SDL_gpu.h) and are
// split per stage as SPIRV_SET_* below. In the read-only resource set, textures
// (one descriptor combined with the sampler), storage textures and storage
// buffers come in that order. In the compute writable set, storage textures
// come before storage buffers. SDL_GPU has no storage writable from a graphics
// stage, so lub places it in the stage's resource set after the read-only
// resources, in the same order as the compute writable set. A uniform block's
// binding is its slot. Within each kind, the order is the reflection slot,
// which for SHADER_TARGET_SDLGPU is numbered from 0 per stage, kind and
// read/write (remap_stage_for_sdlgpu in shader.cpp).
enum {
  SPIRV_SET_VERTEX_RESOURCES = 0,
  SPIRV_SET_VERTEX_UNIFORMS = 1,
  SPIRV_SET_FRAGMENT_RESOURCES = 2,
  SPIRV_SET_FRAGMENT_UNIFORMS = 3,
  SPIRV_SET_COMPUTE_READ = 0,
  SPIRV_SET_COMPUTE_WRITE = 1,
  SPIRV_SET_COMPUTE_UNIFORMS = 2,
};

// The kinds of resource arrays in ShaderReflection.
typedef enum SpirvResourceKind {
  SPIRV_UNIFORM_BLOCK, // ubs
  SPIRV_TEXTURE,       // texs
  SPIRV_STORAGE_BUF,   // storage_bufs
  SPIRV_STORAGE_TEX,   // storage_texs
} SpirvResourceKind;

typedef struct SpirvBinding {
  int set;
  int binding;
} SpirvBinding;

// The set and binding of the resource at index in refl's array of kind.
// If index is out of range, set and binding are -1.
SpirvBinding spirv_binding(const ShaderReflection *refl, SpirvResourceKind kind,
                           int index);

#ifdef __cplusplus
}
#endif
