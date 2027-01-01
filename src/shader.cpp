// Slang shader compile + reflection -> SPIR-V blob + ShaderReflection
//
// Compiles Slang source (a vertex + fragment pair, or one compute shader)
// to the target's code (SPIR-V, DXIL, MSL or WGSL), and returns the byte
// blobs plus a small ShaderReflection struct to the caller. The actual GPU
// shader object construction (sg_make_shader / SDL_CreateGPUShader / etc.)
// lives in the backend. This file is C++ because the Slang public API uses
// COM-like C++ interfaces; the exposed interface (shader.h) is pure C.
//
// Emscripten calls slang-wasm via EM_JS; native uses the C++ Slang API.
// On wasm the JS bridge returns WGSL bytes (stashed into ShaderBlob.spirv)
// plus a reflection JSON blob — see the EM_JS section below.
#include "shader.h"
#ifdef LUB_HAS_DXC
#include "dxc.h"
#endif

// Native builds link Slang unless LUB_NO_SLANG is set (iOS: no Slang there).
// Such a player can only use shaders from the shader cache — see the public
// entry points at the end of this file.
#if !defined(__EMSCRIPTEN__) && !defined(LUB_NO_SLANG)
#define LUB_HAS_SLANG 1
#include <slang-com-ptr.h>
#include <slang.h>
#endif
#include "shader_cache.h"
#include "spirv_layout.h"

#include <regex>
#include <set>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <string>
#include <unordered_map>
#include <vector>

// Per-target shader prelude. SDL_GPU wants textures and samplers as
// VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER at a single binding; D3D12,
// Metal and WGSL use separate texture + sampler declarations. The macros let
// one shader source compile to both layouts without per-target #ifdef.
//
//   LUB_TEXTURE2D(diffuse);          // others: Texture2D + SamplerState
//                                    // pair; sdlgpu: Sampler2D<float4>.
//   color = LUB_SAMPLE(diffuse, uv); // expands to the right Sample() call.
//
// Wasm (WGSL via slang-wasm) uses the separate form: Slang auto-lowers it
// for WGSL and the declaration shape stays consistent across native + wasm
// reflection output.
[[maybe_unused]] static const char *
prelude_for_target(ShaderTargetBackend target) {
  // LUB_SAMPLE_LOD is an explicit-LOD (level 0) sample. Textures here are never
  // mipmapped so it's equivalent to LUB_SAMPLE, but unlike implicit-LOD Sample
  // it is legal in non-uniform control flow — WGSL (WebGPU) rejects an
  // implicit-LOD textureSample after a data-dependent branch/loop, which the
  // post passes (SSAO/outline/water) hit when they sample after an early-out.
  // Native SDL_GPU/Vulkan tolerates implicit-LOD there, so a native-only run
  // passes and the pipeline only turns up invalid (black screen) on web: use
  // LUB_SAMPLE_LOD for any sample reached after a branch/loop.
  //
  // LUB_VERTEX_ID / LUB_INSTANCE_ID are the per-draw vertex and instance
  // index (vertex pulling). On SPIR-V Slang lowers SV_VertexID to
  // VertexIndex - BaseVertex, which needs the DrawParameters capability that
  // SDL_GPU never enables, so that target uses the raw builtin instead; lub
  // always draws from base 0, so both mean the same thing. DXC rejects the
  // Vulkan-only semantic names, hence the per-target spelling.
  if (target == SHADER_TARGET_SDLGPU) {
    return "#define LUB_TEXTURE2D(n) Sampler2D<float4> n\n"
           "#define LUB_SAMPLE(t, uv) t.Sample(uv)\n"
           "#define LUB_SAMPLE_LOD(t, uv) t.SampleLevel(uv, 0.0)\n"
           "#define LUB_VERTEX_ID SV_VulkanVertexID\n"
           "#define LUB_INSTANCE_ID SV_VulkanInstanceID\n";
  }
  // WGSL, d3d12 and metal use the separate texture+sampler form (D3D12 has
  // no combined image samplers; t/s registers are distinct classes).
  return "#define LUB_TEXTURE2D(n) Texture2D n; SamplerState n##_smp\n"
         "#define LUB_SAMPLE(t, uv) t.Sample(t##_smp, uv)\n"
         "#define LUB_SAMPLE_LOD(t, uv) t.SampleLevel(t##_smp, uv, 0.0)\n"
         "#define LUB_VERTEX_ID SV_VertexID\n"
         "#define LUB_INSTANCE_ID SV_InstanceID\n";
}

[[maybe_unused]] static const char *stage_label(SglShaderStage stage) {
  switch (stage) {
  case SGL_STAGE_VERTEX:
    return "vertex";
  case SGL_STAGE_FRAGMENT:
    return "fragment";
  case SGL_STAGE_COMPUTE:
    return "compute";
  default:
    return "?";
  }
}

// The end of the message for a resource that has no place in the layout.
[[maybe_unused]] static const char kWhatLubBinds[] =
    "lub binds textures declared with LUB_TEXTURE2D(name), StructuredBuffer / "
    "RWStructuredBuffer / RWTexture2D, and cbuffer blocks; a global outside a "
    "cbuffer is not bound";

// For a stage that uses something that lub binds nothing to: the reason in err,
// and false.
[[maybe_unused]] static bool nothing_to_bind(const char *what,
                                             SglShaderStage stage, char *err,
                                             size_t errsz) {
  if (err && errsz)
    snprintf(err, errsz,
             "descriptor layout: lub has no place for `%s` of the %s shader. "
             "%s",
             what, stage_label(stage), kWhatLubBinds);
  return false;
}

// draw and dispatch match uniforms by field name, so a name that does not fit
// in the reflection fails the compile instead of being truncated.
[[maybe_unused]] static bool check_uniform_field_name(const char *name,
                                                      const char *block,
                                                      SglShaderStage stage,
                                                      char *err, size_t errsz) {
  size_t n = name ? strlen(name) : 0;
  if (n < sizeof(((ShaderUniformMember *)0)->name))
    return true;
  if (err && errsz)
    snprintf(err, errsz,
             "%s uniform field '%s' in '%s' is %zu characters; the limit is "
             "%zu",
             stage_label(stage), name, block, n,
             sizeof(((ShaderUniformMember *)0)->name) - 1);
  return false;
}

// A stage's separate SamplerStates, in declaration order, and the names of
// its textures the compiled code never reads, gathered for pair_samplers.
struct ReflSampler {
  std::string name;
  int slot;
  bool used;
};
struct StageSamplers {
  std::vector<ReflSampler> samplers;
  std::vector<std::string> unused_textures;
};

// Pair a stage's separate samplers with its textures. Every backend binds the
// sampler that comes with the bound texture (one sampler per texture, a
// combined descriptor on SPIR-V), so each sampler must belong to exactly one
// texture. A sampler pairs, in this order of preference:
//   1. n_smp with n (the pair LUB_TEXTURE2D(n) declares);
//   2. with the texture whose name starts its own name (tex_sampler, texS),
//      longest texture name first;
//   3. with the next used texture still lacking one, in declaration order.
// A texture may stay without a sampler (read only with Load), and an unused
// sampler may stay without a texture. A used sampler left without a texture
// can't be bound. When an order-paired sampler leaves a used texture without
// one, the shader may share that sampler between the textures, which lub
// can't bind, so that is an error too. `refl` must already hold all of the
// stage's textures.
[[maybe_unused]] static bool pair_samplers(ShaderReflection *refl,
                                           SglShaderStage stage,
                                           const StageSamplers &ss, char *err,
                                           size_t errsz) {
  const std::vector<ReflSampler> &smps = ss.samplers;
  auto open = [&](const ShaderTexture *t) {
    return t->stage == stage && t->smp_slot < 0;
  };
  auto used = [&](const ShaderTexture *t) {
    for (const auto &n : ss.unused_textures)
      if (n == t->name)
        return false;
    return true;
  };
  auto assign = [](ShaderTexture *t, const ReflSampler &s) {
    snprintf(t->smp_name, sizeof(t->smp_name), "%s", s.name.c_str());
    t->smp_slot = s.slot;
  };
  std::vector<bool> paired(smps.size(), false);
  for (size_t i = 0; i < smps.size(); ++i) {
    for (int k = 0; k < refl->tex_count && !paired[i]; ++k) {
      ShaderTexture *t = &refl->texs[k];
      if (open(t) && smps[i].name == std::string(t->name) + "_smp") {
        assign(t, smps[i]);
        paired[i] = true;
      }
    }
  }
  for (;;) {
    size_t best_i = 0;
    ShaderTexture *best = nullptr;
    for (size_t i = 0; i < smps.size(); ++i) {
      if (paired[i])
        continue;
      for (int k = 0; k < refl->tex_count; ++k) {
        ShaderTexture *t = &refl->texs[k];
        size_t n = strlen(t->name);
        if (open(t) && n > 0 && smps[i].name.compare(0, n, t->name) == 0 &&
            (!best || n > strlen(best->name))) {
          best = t;
          best_i = i;
        }
      }
    }
    if (!best)
      break;
    assign(best, smps[best_i]);
    paired[best_i] = true;
  }
  const ShaderTexture *by_order = nullptr;
  for (size_t i = 0; i < smps.size(); ++i) {
    if (paired[i] || !smps[i].used)
      continue;
    ShaderTexture *t = nullptr;
    for (int k = 0; k < refl->tex_count && !t; ++k) {
      if (open(&refl->texs[k]) && used(&refl->texs[k]))
        t = &refl->texs[k];
    }
    if (!t) {
      if (err && errsz)
        snprintf(err, errsz,
                 "sampler: %s sampler '%s' has no texture of its own to pair "
                 "with; lub binds the sampler that comes with each texture, "
                 "one per texture. Declare textures with LUB_TEXTURE2D(name) "
                 "and sample with LUB_SAMPLE",
                 stage_label(stage), smps[i].name.c_str());
      return false;
    }
    assign(t, smps[i]);
    if (!by_order)
      by_order = t;
  }
  if (!by_order)
    return true;
  for (int k = 0; k < refl->tex_count; ++k) {
    const ShaderTexture *t = &refl->texs[k];
    if (!open(t) || !used(t))
      continue;
    if (err && errsz)
      snprintf(err, errsz,
               "sampler: %s sampler '%s' pairs with texture '%s' by "
               "declaration order, which leaves texture '%s' without a "
               "sampler. lub binds one sampler per texture, so a sampler "
               "can't be shared; if '%s' is only read with Load, name each "
               "sampler after its texture (%s_sampler). Or declare textures "
               "with LUB_TEXTURE2D(name) and sample with LUB_SAMPLE",
               stage_label(stage), by_order->smp_name, by_order->name, t->name,
               t->name, by_order->name);
    return false;
  }
  return true;
}

#if defined(__EMSCRIPTEN__) || defined(LUB_HAS_SLANG)
// Format of a storage texture without [format].
// Decided by the element type, the same as the format Slang emits for WGSL
// (float4 = rgba32f, float = r32f). false for element types that the lub
// PixelFormat does not have.
static bool storage_format_of_element(bool float32, int components,
                                      SglPixelFormat *out) {
  if (float32 && components == 4)
    *out = SGL_PF_RGBA32F;
  else if (float32 && components == 1)
    *out = SGL_PF_R32F;
  else
    return false;
  return true;
}

// The element of a StructuredBuffer<T> or a part of it, as both readers of the
// reflection give it.
struct BufferType {
  enum class Kind {
    Other,   // what a buffer does not hold
    Numbers, // 1 to 4 of 32 bits
    Array,   // of parts[0]
    Struct,  // of the parts. What it has from its base is the first of them
  };
  Kind kind = Kind::Other;
  std::string name; // of the field
  size_t count = 0; // of the numbers, of the elements
  const char *elements = "elements";
  std::vector<BufferType> parts;
};

static BufferType buffer_numbers(bool of_32_bits, size_t count) {
  BufferType out;
  if (of_32_bits) {
    out.kind = BufferType::Kind::Numbers;
    out.count = count;
  }
  return out;
}

static BufferType buffer_array(BufferType element, size_t count) {
  BufferType out;
  out.kind = BufferType::Kind::Array;
  out.count = count;
  out.parts.push_back(std::move(element));
  return out;
}

// A matrix lies as an array of its rows, a column_major one of its columns.
static BufferType buffer_matrix(bool of_32_bits, size_t rows, size_t columns,
                                bool column_major) {
  BufferType out =
      buffer_array(buffer_numbers(of_32_bits, column_major ? rows : columns),
                   column_major ? columns : rows);
  out.elements = column_major ? "columns" : "rows";
  return out;
}

static bool buffer_layout_error(char *err, size_t errsz, const char *format,
                                ...) {
  int n = snprintf(err, errsz, "buffer layout: ");
  va_list args;
  va_start(args, format);
  if (n >= 0 && (size_t)n < errsz)
    vsnprintf(err + n, errsz - (size_t)n, format, args);
  va_end(args);
  return false;
}

static size_t round_up(size_t n, size_t to) { return (n + to - 1) / to * to; }

// Where SPIR-V and WGSL place so many numbers: at a multiple of this.
static size_t numbers_align(size_t count) {
  return count == 1 ? 4 : count == 2 ? 8 : 16;
}

// A game gives the elements of a buffer as numbers of 4 bytes with nothing
// between them, the same on every target. DXIL and MSL read them so. SPIR-V and
// WGSL place them by the rules of std430: a float2 at a multiple of 8, a float3
// and a float4 at one of 16, and the size of a struct is a multiple of the
// largest of these in it. So a T must come out the same by both. What Slang
// says of a layout shows that only for the target that it compiles for, so
// this works it out from the type, and every target gives the same answer.
static bool check_layout(const BufferType &t, const std::string &path,
                         size_t *size, size_t *align, char *err, size_t errsz) {
  if (t.kind == BufferType::Kind::Other)
    return buffer_layout_error(
        err, errsz,
        "%s is not made of 32-bit numbers (float, int, uint), which is all "
        "that a buffer holds; use uint for a bool",
        path.c_str());
  if (t.kind == BufferType::Kind::Numbers) {
    *size = 4 * t.count;
    *align = numbers_align(t.count);
    return true;
  }
  if (t.kind == BufferType::Kind::Array) {
    size_t element = 0;
    if (!check_layout(t.parts[0], path, &element, align, err, errsz))
      return false;
    if (element % *align != 0)
      return buffer_layout_error(
          err, errsz,
          "the %s of %s are %zu bytes, but SPIR-V and WGSL read them with a "
          "stride of %zu; use float4, or a struct with a float behind the "
          "float3",
          t.elements, path.c_str(), element, round_up(element, *align));
    *size = t.count * element;
    return true;
  }
  *size = 0;
  *align = 4;
  for (const BufferType &f : t.parts) {
    std::string at = path + "." + f.name;
    size_t field = 0, field_align = 4;
    if (!check_layout(f, at, &field, &field_align, err, errsz))
      return false;
    if (*size % field_align != 0)
      return buffer_layout_error(
          err, errsz,
          "%s comes at byte %zu, but SPIR-V and WGSL read it at byte %zu; pad "
          "the member before it (a float3 is followed by a float)",
          at.c_str(), *size, round_up(*size, field_align));
    *size += field;
    if (field_align > *align)
      *align = field_align;
  }
  if (*size % *align != 0)
    return buffer_layout_error(
        err, errsz,
        "%s is %zu bytes, but SPIR-V and WGSL read it as %zu; pad it to a "
        "multiple of %zu%s",
        path.c_str(), *size, round_up(*size, *align), *align,
        *align == 16 ? " (it has a float3 or float4)" : "");
  return true;
}

// Fills in the stride of the elements. `buffer` is what the shader calls it,
// and `reads` the stride that Slang gives it on this target. That is the same
// number, or what is worked out here is not what the shader does.
static bool check_element_layout(BufferType element, const char *buffer,
                                 size_t reads, int *stride, char *err,
                                 size_t errsz) {
  if (!buffer)
    buffer = "?";
  size_t size = 0, align = 0;
  if (!check_layout(buffer_array(std::move(element), 1), buffer, &size, &align,
                    err, errsz))
    return false;
  if (size == 0)
    return buffer_layout_error(err, errsz, "%s holds nothing", buffer);
  if (size != reads)
    return buffer_layout_error(
        err, errsz,
        "%s is %zu bytes by its fields, but the shader reads it with a stride "
        "of %zu",
        buffer, size, reads);
  *stride = (int)size;
  return true;
}

static const char kStorageFormatUnknown[] =
    "storage texture: %s shader variable '%s' has no format lub can bind; "
    "declare one with [format(\"rgba16f\")] (rgba8, r8, rg8, r16f, rg16f, "
    "r32f, "
    "rgba16f, rgba32f), or use float4 (rgba32f) or float (r32f) without it";

// Error for a declaration that exceeds the limit on how many lub binds to one
// shader (SGL_MAX_* in shader.h). Vertex and fragment entries go into one
// table, so the limit is the total of the two stages.
static bool resource_limit_error(const char *what, int max,
                                 SglShaderStage stage, const char *name,
                                 char *err, size_t errsz) {
  if (err && errsz)
    snprintf(err, errsz,
             "too many %s: a shader binds at most %d %s%s; %s shader variable "
             "'%s' is past the limit",
             what, max, what,
             stage == SGL_STAGE_COMPUTE
                 ? ""
                 : " (vertex and fragment stages together)",
             stage_label(stage), name && *name ? name : "?");
  return false;
}

static const char kLimitUniformBlocks[] = "uniform blocks";
static const char kLimitTextures[] = "textures";
static const char kLimitStorageBufs[] = "storage buffers";
static const char kLimitStorageTextures[] = "storage textures";

// Whether adding the reflection of one stage to dst still fits within the
// limits (SGL_MAX_*). If not, writes an error naming the first declaration that
// overflowed.
static bool merge_fits(const ShaderReflection *dst, const ShaderReflection *src,
                       char *err, size_t errsz) {
  if (dst->ub_count + src->ub_count > SGL_MAX_UNIFORM_BLOCKS) {
    const ShaderUniformBlock *u =
        &src->ubs[SGL_MAX_UNIFORM_BLOCKS - dst->ub_count];
    return resource_limit_error(kLimitUniformBlocks, SGL_MAX_UNIFORM_BLOCKS,
                                u->stage, u->name, err, errsz);
  }
  if (dst->tex_count + src->tex_count > SGL_MAX_TEXTURES) {
    const ShaderTexture *t = &src->texs[SGL_MAX_TEXTURES - dst->tex_count];
    return resource_limit_error(kLimitTextures, SGL_MAX_TEXTURES, t->stage,
                                t->name, err, errsz);
  }
  if (dst->storage_buf_count + src->storage_buf_count > SGL_MAX_STORAGE_BUFS) {
    const ShaderStorageBuf *b =
        &src->storage_bufs[SGL_MAX_STORAGE_BUFS - dst->storage_buf_count];
    return resource_limit_error(kLimitStorageBufs, SGL_MAX_STORAGE_BUFS,
                                b->stage, b->name, err, errsz);
  }
  if (dst->storage_tex_count + src->storage_tex_count >
      SGL_MAX_STORAGE_TEXTURES) {
    const ShaderStorageTexture *t =
        &src->storage_texs[SGL_MAX_STORAGE_TEXTURES - dst->storage_tex_count];
    return resource_limit_error(kLimitStorageTextures, SGL_MAX_STORAGE_TEXTURES,
                                t->stage, t->name, err, errsz);
  }
  return true;
}

// One stage as it comes out of the compiler. A shader is made of its stages by
// giving what they declare the slots of one table.
struct CompiledStage {
  std::string code;      // SPIR-V or DXIL, or the text of WGSL or MSL
  ShaderReflection refl; // in the slots that the compiler gave
};

// The stages of a shader in their order: a vertex and a fragment stage, or a
// compute stage alone.
static SglShaderStage stage_at(int count, int i) {
  return count == 1 ? SGL_STAGE_COMPUTE
         : i == 0   ? SGL_STAGE_VERTEX
                    : SGL_STAGE_FRAGMENT;
}

static const char *entry_name(SglShaderStage stage) {
  return stage == SGL_STAGE_VERTEX     ? "vs_main"
         : stage == SGL_STAGE_FRAGMENT ? "fs_main"
                                       : "cs_main";
}

static bool compile_stage(ShaderTargetBackend target, SglShaderStage stage,
                          const char *src, CompiledStage *out, char *err_buf,
                          size_t err_buf_size);

// A stage that tcs wrote by itself, in the forms that it was asked for
// (src/tcs/Split/Form.cs has the text). Slang has no part in it.
static bool is_tcs_stage(const char *src) {
  return strncmp(src, "//tcs ", 6) == 0;
}

// What the shader binds for a stage of tcs. The names are those of Stage
// (src/tcs/Split/Values.cs), and Gpu.cs has those of the words. The slots are
// those of the text (TextureAt, BufferAt and BlockAt in
// src/tcs/Split/TextWriter.cs). For SPIR-V and WGSL, join_stages gives others,
// and what comes in must only differ. `block` is how many rows of four numbers
// the stage reads as a uniform block, which is one field with its name.
static bool reflect_tcs_stage(ShaderTargetBackend target, SglShaderStage stage,
                              int block, bool words, int textures, int lists,
                              ShaderReflection *refl, char *err_buf,
                              size_t err_buf_size) {
  const char *whose = stage == SGL_STAGE_VERTEX     ? "corner"
                      : stage == SGL_STAGE_FRAGMENT ? "pixel"
                                                    : "item";
  char name[32];
  // Metal counts textures, samplers and buffers apart, and HLSL the samplers
  // and what is written
  bool is_metal = target == SHADER_TARGET_METAL,
       is_hlsl = target == SHADER_TARGET_D3D12,
       is_behind = is_hlsl && stage == SGL_STAGE_FRAGMENT;
  int next[3] = {is_behind ? TCS_PIXEL_T : 0, is_behind ? TCS_PIXEL_S : 0, 0};
  int &next_image = next[0], &next_sampler = next[is_metal || is_hlsl ? 1 : 0],
      &next_buffer = next[is_metal ? 2 : 0];
  for (int i = 0; i < textures; ++i) {
    snprintf(name, sizeof(name), "%s_texture_%d", whose, i);
    if (refl->tex_count == SGL_MAX_TEXTURES)
      return resource_limit_error(kLimitTextures, SGL_MAX_TEXTURES, stage, name,
                                  err_buf, err_buf_size);
    ShaderTexture *t = &refl->texs[refl->tex_count++];
    memcpy(t->name, name, sizeof(name));
    t->img_slot = next_image++;
    t->smp_slot = next_sampler++;
    t->stage = stage;
  }
  auto add = [&](int elem_stride, bool readonly) {
    if (refl->storage_buf_count == SGL_MAX_STORAGE_BUFS)
      return resource_limit_error(kLimitStorageBufs, SGL_MAX_STORAGE_BUFS,
                                  stage, name, err_buf, err_buf_size);
    ShaderStorageBuf *b = &refl->storage_bufs[refl->storage_buf_count++];
    memcpy(b->name, name, sizeof(name));
    b->slot = is_hlsl && !readonly ? 0 : next_buffer++;
    b->stage = stage;
    b->readonly = readonly;
    b->elem_stride = elem_stride;
    return true;
  };
  snprintf(name, sizeof(name), "%s_words", whose);
  if (words && !add(4, true))
    return false;
  for (int i = 0; i < lists; ++i) {
    snprintf(name, sizeof(name), "%s_list_%d", whose, i);
    if (!add(4, true))
      return false;
  }
  if (block * 4 > SGL_MAX_UNIFORM_FLOATS) {
    if (err_buf && err_buf_size)
      snprintf(err_buf, err_buf_size,
               "the %ss of this draw read %d numbers outside of lists, and at "
               "most %d go with a draw",
               whose, block * 4, SGL_MAX_UNIFORM_FLOATS);
    return false;
  }
  if (block > 0) {
    ShaderUniformBlock *u = &refl->ubs[refl->ub_count++];
    snprintf(u->name, sizeof(u->name), "%s_slots", whose);
    // Metal has it among the buffers, and in HLSL the corners see the register
    // of the pixels
    u->slot = is_metal ? next_buffer++ : is_hlsl && !is_behind ? 1 : 0;
    u->stage = stage;
    u->size_floats = block * 4;
    u->member_count = 1;
    ShaderUniformMember *m = &u->members[0];
    memcpy(m->name, u->name, sizeof(u->name));
    m->offset_floats = 0;
    m->comp_count = m->run_floats = m->stride_floats = block * 4;
  }
  if (stage != SGL_STAGE_COMPUTE)
    return true;
  snprintf(name, sizeof(name), "items");
  refl->is_compute = true;
  refl->workgroup[0] = 64;
  refl->workgroup[1] = refl->workgroup[2] = 1;
  return add(4, false);
}

static bool refl_ub_exists(const ShaderReflection *refl, SglShaderStage stage,
                           int slot, const char *name) {
  for (int i = 0; i < refl->ub_count; ++i) {
    const ShaderUniformBlock *u = &refl->ubs[i];
    if (u->stage == stage && u->slot == slot &&
        (!name || strcmp(u->name, name) == 0))
      return true;
  }
  return false;
}

static bool refl_tex_exists(const ShaderReflection *refl, SglShaderStage stage,
                            int slot, const char *name) {
  for (int i = 0; i < refl->tex_count; ++i) {
    const ShaderTexture *t = &refl->texs[i];
    if (t->stage == stage && t->img_slot == slot &&
        (!name || strcmp(t->name, name) == 0))
      return true;
  }
  return false;
}

static bool refl_sbuf_exists(const ShaderReflection *refl, SglShaderStage stage,
                             int slot, const char *name) {
  for (int i = 0; i < refl->storage_buf_count; ++i) {
    const ShaderStorageBuf *b = &refl->storage_bufs[i];
    if (b->stage == stage && b->slot == slot &&
        (!name || strcmp(b->name, name) == 0))
      return true;
  }
  return false;
}

static bool refl_stex_exists(const ShaderReflection *refl, SglShaderStage stage,
                             int slot, const char *name) {
  for (int i = 0; i < refl->storage_tex_count; ++i) {
    const ShaderStorageTexture *t = &refl->storage_texs[i];
    if (t->stage == stage && t->slot == slot &&
        (!name || strcmp(t->name, name) == 0))
      return true;
  }
  return false;
}

static bool refl_smp_exists(const ShaderReflection *refl, SglShaderStage stage,
                            int slot) {
  for (int i = 0; i < refl->tex_count; ++i)
    if (refl->texs[i].stage == stage && refl->texs[i].smp_slot == slot)
      return true;
  return false;
}

// Whether the metal backend binds something at an index of a stage. `space` is
// what the attribute of the MSL calls it.
static bool metal_binds(const ShaderReflection *refl, SglShaderStage stage,
                        const std::string &space, int index) {
  if (space == "buffer")
    return refl_ub_exists(refl, stage, index, nullptr) ||
           refl_sbuf_exists(refl, stage, index, nullptr);
  if (space == "texture")
    return refl_tex_exists(refl, stage, index, nullptr) ||
           refl_stex_exists(refl, stage, index, nullptr);
  return refl_smp_exists(refl, stage, index);
}

// Every buffer, texture and sampler that the MSL of a stage takes must be where
// the metal backend binds one. Metal reads the rest from nothing, and says so
// only with its validation layer.
static bool check_msl_layout(const std::string &msl, SglShaderStage stage,
                             const ShaderReflection *refl, char *err,
                             size_t errsz) {
  for (const char *space : {"buffer", "texture", "sampler"}) {
    std::string attribute = std::string(" [[") + space + "(";
    for (size_t at = msl.find(attribute); at != std::string::npos;
         at = msl.find(attribute, at + 1)) {
      int index = atoi(msl.c_str() + at + attribute.size());
      if (metal_binds(refl, stage, space, index))
        continue;
      size_t name = msl.find_last_of(" *&", at - 1) + 1;
      return nothing_to_bind(msl.substr(name, at - name).c_str(), stage, err,
                             errsz);
    }
  }
  return true;
}

// The same for the HLSL that tcs writes: every register that it names must be
// one that the d3d12 backend fills. D3D12 has the rest empty, or no place for
// it, and then it is the pipeline that fails.
static bool check_hlsl_layout(const std::string &hlsl, SglShaderStage stage,
                              const ShaderReflection *refl, char *err,
                              size_t errsz) {
  static const std::string kPlace = " : register(";
  for (size_t at = hlsl.find(kPlace); at != std::string::npos;
       at = hlsl.find(kPlace, at + 1)) {
    char kind = hlsl[at + kPlace.size()];
    int index = atoi(hlsl.c_str() + at + kPlace.size() + 1);
    bool is_there =
        kind == 's' ? refl_smp_exists(refl, stage, index)
        : kind == 'b'
            ? refl_ub_exists(refl, stage, index, nullptr)
            : kind == 't' && refl_tex_exists(refl, stage, index, nullptr);
    for (int i = 0; i < refl->storage_buf_count; ++i) {
      const ShaderStorageBuf *b = &refl->storage_bufs[i];
      is_there |= b->stage == stage && b->slot == index &&
                  kind == (b->readonly ? 't' : 'u');
    }
    if (is_there)
      continue;
    size_t name = hlsl.rfind(' ', at - 1) + 1;
    return nothing_to_bind(hlsl.substr(name, at - name).c_str(), stage, err,
                           errsz);
  }
  return true;
}

// Has dxc make DXIL of the HLSL in code.
static bool dxil_of_hlsl(SglShaderStage stage, std::string *code, char *err_buf,
                         size_t err_buf_size) {
#ifdef LUB_HAS_DXC
  ShaderBlob dxil = {};
  if (!dxc_compile(code->c_str(), stage, &dxil, err_buf, err_buf_size))
    return false;
  code->assign((const char *)dxil.spirv, dxil.bytes);
  shader_blob_free(&dxil);
  return true;
#else
  (void)stage;
  (void)code;
  snprintf(err_buf, err_buf_size,
           "HLSL becomes DXIL with dxcompiler, which only the Windows build of "
           "lub has");
  return false;
#endif
}

// The words of a SPIR-V module from their hexadecimal digits.
static std::string spirv_of_digits(const std::string &digits) {
  std::string code(digits.size() / 8 * 4, '\0');
  for (size_t i = 0; i < code.size() / 4; ++i) {
    uint32_t word =
        (uint32_t)strtoul(digits.substr(i * 8, 8).c_str(), nullptr, 16);
    memcpy(&code[i * 4], &word, 4);
  }
  return code;
}

static bool take_tcs_stage(ShaderTargetBackend target, SglShaderStage stage,
                           const char *src, CompiledStage *out, char *err_buf,
                           size_t err_buf_size) {
  int block = 0, words = 0, textures = 0, lists = 0;
  sscanf(src, "//tcs %d %d %d %d", &block, &words, &textures, &lists);
  // The sections, each behind a line of its own with the name of its form
  const char *form = shader_form(target);
  std::string text = src, forms;
  bool is_there = false;
  size_t at = text.find("\n//");
  while (at != std::string::npos) {
    size_t line = at + 3, begin = text.find('\n', line);
    if (begin == std::string::npos)
      break;
    std::string name = text.substr(line, begin - line);
    begin++;
    at = text.find("\n//", begin);
    forms += (forms.empty() ? "" : " and ") + name;
    if (form && name == form) {
      is_there = true;
      out->code = text.substr(begin, at == std::string::npos ? at : at - begin);
    }
  }
  if (!is_there) {
    snprintf(err_buf, err_buf_size,
             "tcs wrote this %s stage as %s, and this backend needs %s",
             stage_label(stage), forms.empty() ? "nothing" : forms.c_str(),
             form ? form : "a form that tcs does not write yet");
    return false;
  }
  if (target == SHADER_TARGET_SDLGPU)
    out->code = spirv_of_digits(out->code);
  if (!reflect_tcs_stage(target, stage, block, words != 0, textures, lists,
                         &out->refl, err_buf, err_buf_size))
    return false;
  if (target == SHADER_TARGET_METAL)
    return check_msl_layout(out->code, stage, &out->refl, err_buf,
                            err_buf_size);
  if (target == SHADER_TARGET_D3D12)
    return check_hlsl_layout(out->code, stage, &out->refl, err_buf,
                             err_buf_size) &&
           dxil_of_hlsl(stage, &out->code, err_buf, err_buf_size);
  return true;
}

// The stages that were compiled, by target, stage and source.
static std::unordered_map<std::string, CompiledStage> g_stages;

// The stage of this source, nullptr with the reason in err_buf. It follows from
// the target, the stage and the source alone, so it is compiled once: when a
// fragment shader is edited the vertex shader stays, and a stage that several
// shaders share is compiled for the first of them.
static const CompiledStage *stage_of(ShaderTargetBackend target,
                                     SglShaderStage stage, const char *src,
                                     char *err_buf, size_t err_buf_size) {
  std::string key = std::to_string(target) + entry_name(stage) + src;
  auto at = g_stages.find(key);
  if (at != g_stages.end())
    return &at->second;
  CompiledStage made = {};
  bool is_made =
      is_tcs_stage(src)
          ? take_tcs_stage(target, stage, src, &made, err_buf, err_buf_size)
          : compile_stage(target, stage, src, &made, err_buf, err_buf_size);
  if (!is_made)
    return nullptr;
  return &g_stages.emplace(std::move(key), std::move(made)).first->second;
}

// A copy of the code for the caller, with a NUL behind it for those that read
// it as text.
static bool copy_code(const std::string &code, ShaderBlob *out, char *err_buf,
                      size_t err_buf_size) {
  out->spirv = (uint32_t *)malloc(code.size() + 1);
  if (!out->spirv) {
    if (err_buf && err_buf_size)
      snprintf(err_buf, err_buf_size, "out of memory (%zu bytes of code)",
               code.size());
    return false;
  }
  memcpy(out->spirv, code.c_str(), code.size() + 1);
  out->bytes = code.size();
  return true;
}

// WGSL target. The wasm build compiles in the page with slang-wasm (the
// EM_JS bridge below); native builds compile with Slang to export a
// web package. Both hand Slang's raw WGSL and reflection JSON for one entry
// point to the WGSL section below, so the blobs and reflection come out the
// same.

// Compiles one entry point of `src` (prelude included) to Slang's raw WGSL
// and reflection JSON.
typedef bool (*WgslStageCompiler)(const char *src, const char *entry,
                                  SglShaderStage stage, std::string &wgsl,
                                  std::string &refl_json, char *err_buf,
                                  size_t err_buf_size);
namespace {
bool wgsl_compile_stage(WgslStageCompiler cc, const char *src,
                        SglShaderStage stage, CompiledStage *out, char *err_buf,
                        size_t err_buf_size);
bool wgsl_join_stages(const CompiledStage *const *stages, int count,
                      ShaderBlob *const *blobs, ShaderReflection *out_refl,
                      char *err_buf, size_t err_buf_size);
} // namespace
#endif

#ifdef LUB_HAS_SLANG
using Slang::ComPtr;
using slang::EntryPointReflection;
using slang::IBlob;
using slang::IComponentType;
using slang::IEntryPoint;
using slang::IGlobalSession;
using slang::IModule;
using slang::ISession;
using slang::ProgramLayout;
using slang::SessionDesc;
using slang::TargetDesc;
using slang::TypeLayoutReflection;
using slang::TypeReflection;
using slang::VariableLayoutReflection;

namespace {

// Lazy global session, reused across compiles. Never released: a ComPtr here
// would release it from a static destructor inside exit(), calling into
// libslang while the process tears down. The process
// exit reclaims it.
struct GlobalSlangCtx {
  IGlobalSession *g = nullptr;
  SlangProfileID spirv_profile = SLANG_PROFILE_UNKNOWN;
  SlangProfileID dxil_profile = SLANG_PROFILE_UNKNOWN;
};

GlobalSlangCtx g_slang;

static void configure_spirv_target(TargetDesc *target) {
  static const slang::CompilerOptionEntry opts[] = {{
      slang::CompilerOptionName::DefaultImageFormatUnknown,
      {slang::CompilerOptionValueKind::Int, 0, 0, nullptr, nullptr},
  }};
  target->format = SLANG_SPIRV;
  target->profile = g_slang.spirv_profile;
  target->compilerOptionEntries = opts;
  target->compilerOptionEntryCount = sizeof(opts) / sizeof(opts[0]);
}

// DXIL emission goes through dxcompiler.dll (shipped next to the slang DLLs;
// see the DXC fetch in CMakeLists). dxcompiler >= 1.8.2502 signs the DXIL
// itself, so no dxil.dll is needed.
static void configure_target(TargetDesc *target, ShaderTargetBackend backend) {
  if (backend == SHADER_TARGET_D3D12) {
    target->format = SLANG_DXIL;
    target->profile = g_slang.dxil_profile;
    return;
  }
  if (backend == SHADER_TARGET_METAL) {
    target->format = SLANG_METAL;
    target->lineDirectiveMode = SLANG_LINE_DIRECTIVE_MODE_NONE;
    return;
  }
  configure_spirv_target(target);
}

bool ensure_global_session(char *err_buf, size_t err_buf_size) {
  if (g_slang.g)
    return true;
  if (SLANG_FAILED(slang::createGlobalSession(&g_slang.g))) {
    if (err_buf && err_buf_size)
      snprintf(err_buf, err_buf_size, "createGlobalSession failed");
    return false;
  }
  // Target spirv_1_0 to match SDL_GPU's Vulkan 1.0 target-env (silences
  // VUID-VkShaderModuleCreateInfo-pCode-08737). Fallbacks for older Slang.
  g_slang.spirv_profile = g_slang.g->findProfile("spirv_1_0");
  if (g_slang.spirv_profile == SLANG_PROFILE_UNKNOWN) {
    g_slang.spirv_profile = g_slang.g->findProfile("spirv_1_5");
  }
  if (g_slang.spirv_profile == SLANG_PROFILE_UNKNOWN) {
    g_slang.spirv_profile = g_slang.g->findProfile("glsl_450");
  }
  g_slang.dxil_profile = g_slang.g->findProfile("sm_6_0");
  return true;
}

// Copy a diagnostic blob into a caller-supplied buffer (truncating).
void copy_diag(IBlob *diag, char *err_buf, size_t err_buf_size) {
  if (!err_buf || err_buf_size == 0)
    return;
  if (!diag) {
    snprintf(err_buf, err_buf_size, "(no diagnostic available)");
    return;
  }
  size_t n = diag->getBufferSize();
  if (n >= err_buf_size)
    n = err_buf_size - 1;
  memcpy(err_buf, diag->getBufferPointer(), n);
  err_buf[n] = '\0';
}

void copy_name(char *dst, size_t cap, const char *src) {
  if (cap == 0)
    return;
  if (!src) {
    dst[0] = '\0';
    return;
  }
  size_t n = strlen(src);
  if (n >= cap)
    n = cap - 1;
  memcpy(dst, src, n);
  dst[n] = '\0';
}

static bool image_format_to_sgl(SlangImageFormat fmt, SglPixelFormat *out) {
  switch (fmt) {
  case SLANG_IMAGE_FORMAT_rgba32f:
    *out = SGL_PF_RGBA32F;
    return true;
  case SLANG_IMAGE_FORMAT_rgba16f:
    *out = SGL_PF_RGBA16F;
    return true;
  case SLANG_IMAGE_FORMAT_rg16f:
    *out = SGL_PF_RG16F;
    return true;
  case SLANG_IMAGE_FORMAT_r32f:
    *out = SGL_PF_R32F;
    return true;
  case SLANG_IMAGE_FORMAT_r16f:
    *out = SGL_PF_R16F;
    return true;
  case SLANG_IMAGE_FORMAT_rg8:
    *out = SGL_PF_RG8;
    return true;
  case SLANG_IMAGE_FORMAT_r8:
    *out = SGL_PF_R8;
    return true;
  case SLANG_IMAGE_FORMAT_rgba8:
    *out = SGL_PF_RGBA8;
    return true;
  default:
    return false;
  }
}

static uint32_t sgl_to_spv_image_format(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_RGBA32F:
    return 1; // Rgba32f
  case SGL_PF_RGBA16F:
    return 2; // Rgba16f
  case SGL_PF_R32F:
    return 3; // R32f
  case SGL_PF_RG16F:
    return 7; // Rg16f
  case SGL_PF_R16F:
    return 9; // R16f
  case SGL_PF_RG8:
    return 13; // Rg8
  case SGL_PF_R8:
    return 15; // R8
  case SGL_PF_RGBA8:
    return 4; // Rgba8
  default:
    return 2; // Rgba16f
  }
}

// Map a slang TypeReflection (vector or scalar) to GLSL component count.
int component_count_of(TypeReflection *t) {
  if (!t)
    return 0;
  auto kind = t->getKind();
  if (kind == TypeReflection::Kind::Scalar)
    return 1;
  if (kind == TypeReflection::Kind::Vector)
    return (int)t->getElementCount();
  if (kind == TypeReflection::Kind::Matrix) {
    return (int)(t->getRowCount() * t->getColumnCount());
  }
  if (kind == TypeReflection::Kind::Array) // float4x4 bones[8] = 128 floats
    return (int)t->getElementCount() * component_count_of(t->getElementType());
  return 0;
}

// Where the values of a uniform lie (the runs of ShaderUniformMember).
static void find_runs(TypeLayoutReflection *l, ShaderUniformMember *m) {
  TypeReflection *t = l->getType();
  int count = component_count_of(t);
  m->run_floats = m->stride_floats = 1;
  if (count <= 0)
    return;
  size_t runs = 1, stride = 0;
  if (l->getKind() == TypeReflection::Kind::Array) {
    TypeLayoutReflection *element = l->getElementTypeLayout();
    find_runs(element, m);
    if (m->run_floats < component_count_of(element->getType()))
      return; // There are gaps inside the elements, as wide as those between
    runs = t->getElementCount();
    stride = l->getElementStride(SLANG_PARAMETER_CATEGORY_UNIFORM);
  } else if (l->getKind() == TypeReflection::Kind::Matrix) {
    runs = l->getMatrixLayoutMode() == SLANG_MATRIX_LAYOUT_COLUMN_MAJOR
               ? t->getColumnCount()
               : t->getRowCount();
    // The last run may end before its stride
    size_t bytes = l->getSize(SLANG_PARAMETER_CATEGORY_UNIFORM);
    size_t align = l->getAlignment(SLANG_PARAMETER_CATEGORY_UNIFORM);
    stride = ((bytes + runs - 1) / runs + align - 1) / align * align;
  }
  bool has_gaps = runs > 1 && stride != count / runs * 4;
  m->run_floats = has_gaps ? count / (int)runs : count;
  m->stride_floats = has_gaps ? (int)(stride / 4) : count;
}

// false means a field name that does not fit in the reflection (reason in err).
// Blocks whose layout cannot be read are kept without fields.
bool fill_uniform_block(VariableLayoutReflection *p, SglShaderStage stage,
                        ShaderUniformBlock *ub, char *err, size_t errsz) {
  copy_name(ub->name, sizeof(ub->name), p->getName());
  ub->slot = (int)p->getBindingIndex();
  ub->stage = stage;
  ub->size_floats = 0;
  ub->member_count = 0;

  TypeLayoutReflection *tl = p->getTypeLayout();
  if (!tl)
    return true;
  TypeReflection *t = tl->getType();
  if (!t)
    return true;

  // For a ConstantBuffer<T>, walk into its element layout.
  TypeLayoutReflection *element = tl;
  if (t->getKind() == TypeReflection::Kind::ConstantBuffer) {
    element = tl->getElementTypeLayout();
    t = element ? element->getType() : nullptr;
  }
  if (!element || !t)
    return true;

  size_t total_bytes = element->getSize(SLANG_PARAMETER_CATEGORY_UNIFORM);
  ub->size_floats = (int)((total_bytes + 3) / 4);

  if (t->getKind() != TypeReflection::Kind::Struct)
    return true;

  unsigned fc = element->getFieldCount();
  for (unsigned f = 0; f < fc && ub->member_count < SGL_MAX_UB_MEMBERS; ++f) {
    VariableLayoutReflection *fl = element->getFieldByIndex(f);
    if (!fl)
      continue;
    if (!check_uniform_field_name(fl->getName(), ub->name, stage, err, errsz))
      return false;
    ShaderUniformMember *m = &ub->members[ub->member_count++];
    copy_name(m->name, sizeof(m->name), fl->getName());
    size_t off_bytes = fl->getOffset(SLANG_PARAMETER_CATEGORY_UNIFORM);
    m->offset_floats = (int)(off_bytes / 4);
    TypeReflection *mt = fl->getTypeLayout()->getType();
    m->comp_count = component_count_of(mt);
    if (m->comp_count <= 0)
      m->comp_count = 1;
    find_runs(fl->getTypeLayout(), m);
  }
  return true;
}

static bool is_32_bits(TypeReflection *t) {
  if (!t || t->getKind() != TypeReflection::Kind::Scalar)
    return false;
  TypeReflection::ScalarType s = t->getScalarType();
  return s == TypeReflection::ScalarType::Float32 ||
         s == TypeReflection::ScalarType::Int32 ||
         s == TypeReflection::ScalarType::UInt32;
}

// An element of a buffer for check_element_layout. This reads the layout, as
// the type alone leaves out the fields of a base, what numbers an enum is, and
// that a matrix is column_major.
static BufferType buffer_type_of(TypeLayoutReflection *l) {
  TypeReflection *t = l ? l->getType() : nullptr;
  switch (t ? t->getKind() : TypeReflection::Kind::None) {
  case TypeReflection::Kind::Scalar:
    return buffer_numbers(is_32_bits(t), 1);
  case TypeReflection::Kind::Vector:
    return buffer_numbers(is_32_bits(t->getElementType()),
                          t->getElementCount());
  case TypeReflection::Kind::Matrix:
    return buffer_matrix(
        is_32_bits(t->getElementType()), t->getRowCount(), t->getColumnCount(),
        l->getMatrixLayoutMode() == SLANG_MATRIX_LAYOUT_COLUMN_MAJOR);
  case TypeReflection::Kind::Array:
    return buffer_array(buffer_type_of(l->getElementTypeLayout()),
                        t->getElementCount());
  case TypeReflection::Kind::Struct: {
    BufferType out;
    out.kind = BufferType::Kind::Struct;
    for (unsigned i = 0; i < l->getFieldCount(); ++i) {
      VariableLayoutReflection *f = l->getFieldByIndex(i);
      out.parts.push_back(buffer_type_of(f->getTypeLayout()));
      out.parts.back().name = f->getName() ? f->getName() : "?";
    }
    return out;
  }
  default:
    return BufferType();
  }
}

// Whether the entry point that `md` describes reads parameter `p`. Reflection
// keeps every declared global, used or not; when Slang can't say, assume used.
static bool param_used(slang::IMetadata *md, VariableLayoutReflection *p) {
  if (!md)
    return true;
  SlangParameterCategory cat = (SlangParameterCategory)p->getCategory();
  if (cat == SLANG_PARAMETER_CATEGORY_MIXED ||
      cat == SLANG_PARAMETER_CATEGORY_NONE)
    return true;
  bool used = true;
  if (SLANG_FAILED(md->isParameterLocationUsed(cat, p->getBindingSpace(cat),
                                               p->getOffset(cat), used)))
    return true;
  return used;
}

// The number of a parameter among those of its kind. A Sampler2D has two where
// the target counts textures and samplers apart, and one where it doesn't.
static int slot_among(VariableLayoutReflection *p,
                      SlangParameterCategory kind) {
  for (unsigned i = 0; i < p->getCategoryCount(); ++i)
    if ((SlangParameterCategory)p->getCategoryByIndex(i) == kind)
      return (int)p->getOffset(kind);
  return (int)p->getBindingIndex();
}

// Record one global (module-scope) shader parameter into the reflection,
// attributed to `stage`. Separate sampler states and unused textures go to
// `ss` for pair_samplers, so callers must feed a stage's parameters in
// declaration order. `md` is the stage's entry-point metadata (may be null).
// What lub binds nothing to is an error in a stage that uses it. For what is
// left out here (a global outside a cbuffer, a struct with textures, a
// ParameterBlock) the code that comes out tells whether it does.
bool fill_global_param(VariableLayoutReflection *p, ShaderReflection *out,
                       SglShaderStage stage, StageSamplers *ss,
                       slang::IMetadata *md, char *err, size_t errsz) {
  {
    TypeReflection *t =
        p->getTypeLayout() ? p->getTypeLayout()->getType() : nullptr;

    // Arrays of textures or samplers have no place in lub's layout (one
    // descriptor per name).
    if (t && t->getKind() == TypeReflection::Kind::Array) {
      TypeReflection *el = t->getElementType();
      if (el && (el->getKind() == TypeReflection::Kind::Resource ||
                 el->getKind() == TypeReflection::Kind::ConstantBuffer ||
                 el->getKind() == TypeReflection::Kind::SamplerState)) {
        if (err && errsz)
          snprintf(err, errsz,
                   "texture arrays are not supported: %s '%s' is an array of "
                   "textures, buffers or samplers; declare each on its own "
                   "(a texture with LUB_TEXTURE2D(name))",
                   stage_label(stage), p->getName() ? p->getName() : "?");
        return false;
      }
    }

    // Structured / RW structured buffers. Slang reports StructuredBuffer<T>
    // under SHADER_RESOURCE (resource shape == STRUCTURED_BUFFER) and
    // RWStructuredBuffer<T> under UNORDERED_ACCESS. Both feed the same
    // storage-buffer plumbing on our backends, distinguished by `readonly`.
    bool is_structured_buf = false;
    bool readonly = true;
    if (t && t->getKind() == TypeReflection::Kind::Resource) {
      SlangResourceShape shape =
          (SlangResourceShape)(t->getResourceShape() &
                               SLANG_RESOURCE_BASE_SHAPE_MASK);
      if (shape == SLANG_STRUCTURED_BUFFER ||
          shape == SLANG_BYTE_ADDRESS_BUFFER) {
        is_structured_buf = true;
        SlangResourceAccess acc = t->getResourceAccess();
        readonly = (acc == SLANG_RESOURCE_ACCESS_READ);
      }
    }
    if (is_structured_buf) {
      bool known_sbuf =
          refl_sbuf_exists(out, stage, (int)p->getBindingIndex(), p->getName());
      if (!known_sbuf && out->storage_buf_count >= SGL_MAX_STORAGE_BUFS)
        return resource_limit_error(kLimitStorageBufs, SGL_MAX_STORAGE_BUFS,
                                    stage, p->getName(), err, errsz);
      if (!known_sbuf) {
        ShaderStorageBuf *sb = &out->storage_bufs[out->storage_buf_count++];
        copy_name(sb->name, sizeof(sb->name), p->getName());
        sb->slot = (int)p->getBindingIndex();
        sb->stage = stage;
        sb->readonly = readonly;
        sb->elem_stride = 0;
        TypeLayoutReflection *element =
            p->getTypeLayout()->getElementTypeLayout();
        if (element && !check_element_layout(buffer_type_of(element),
                                             p->getName(), element->getStride(),
                                             &sb->elem_stride, err, errsz))
          return false;
      }
      return true;
    }

    // Constant buffers / uniform blocks
    if (t && t->getKind() == TypeReflection::Kind::ConstantBuffer) {
      bool known_ub =
          refl_ub_exists(out, stage, (int)p->getBindingIndex(), p->getName());
      if (!known_ub && out->ub_count >= SGL_MAX_UNIFORM_BLOCKS)
        return resource_limit_error(kLimitUniformBlocks, SGL_MAX_UNIFORM_BLOCKS,
                                    stage, p->getName(), err, errsz);
      if (!known_ub) {
        if (!fill_uniform_block(p, stage, &out->ubs[out->ub_count], err, errsz))
          return false;
        out->ub_count++;
      }
      return true;
    }

    // Texture resources. Read-write textures become storage textures;
    // sampled textures keep the existing texture+sampler reflection path.
    if (t && t->getKind() == TypeReflection::Kind::Resource) {
      unsigned shape = (unsigned)t->getResourceShape();
      bool combined = shape & SLANG_TEXTURE_COMBINED_FLAG;
      bool storage_tex = t->getResourceAccess() != SLANG_RESOURCE_ACCESS_READ;
      // lub makes no cubes, arrays or volumes, and no textures with several
      // samples in a pixel or with numbers that a shader reads as integers
      TypeReflection::ScalarType number =
          t->getResourceResultType()->getScalarType();
      if ((shape & ~SLANG_TEXTURE_COMBINED_FLAG) != SLANG_TEXTURE_2D ||
          (!storage_tex && number != TypeReflection::Float32 &&
           number != TypeReflection::Float16))
        return !param_used(md, p) ||
               nothing_to_bind(p->getName(), stage, err, errsz);
      int img_slot = slot_among(p, SLANG_PARAMETER_CATEGORY_SHADER_RESOURCE);
      bool seen = storage_tex
                      ? refl_stex_exists(out, stage, (int)p->getBindingIndex(),
                                         p->getName())
                      : refl_tex_exists(out, stage, img_slot, p->getName());
      if (!seen && storage_tex &&
          out->storage_tex_count >= SGL_MAX_STORAGE_TEXTURES)
        return resource_limit_error(kLimitStorageTextures,
                                    SGL_MAX_STORAGE_TEXTURES, stage,
                                    p->getName(), err, errsz);
      if (!seen && !storage_tex && out->tex_count >= SGL_MAX_TEXTURES)
        return resource_limit_error(kLimitTextures, SGL_MAX_TEXTURES, stage,
                                    p->getName(), err, errsz);
      if (storage_tex) {
        if (!seen) {
          ShaderStorageTexture *st =
              &out->storage_texs[out->storage_tex_count++];
          copy_name(st->name, sizeof(st->name), p->getName());
          st->slot = (int)p->getBindingIndex();
          st->stage = stage;
          SlangImageFormat declared = p->getImageFormat();
          TypeReflection *element = t->getResourceResultType();
          bool known =
              declared != SLANG_IMAGE_FORMAT_unknown
                  ? image_format_to_sgl(declared, &st->access_format)
                  : storage_format_of_element(
                        element->getScalarType() == TypeReflection::Float32,
                        element->getKind() == TypeReflection::Kind::Scalar
                            ? 1
                            : (int)element->getElementCount(),
                        &st->access_format);
          if (!known) {
            if (err && errsz)
              snprintf(err, errsz, kStorageFormatUnknown, stage_label(stage),
                       p->getName());
            return false;
          }
          st->readonly = false;
        }
      } else if (!seen) {
        ShaderTexture *tx = &out->texs[out->tex_count++];
        copy_name(tx->name, sizeof(tx->name), p->getName());
        tx->img_slot = img_slot;
        tx->stage = stage;
        // A `Sampler2D<>` has its sampler with it; a separate `Texture2D` waits
        // for pair_samplers.
        tx->smp_name[0] = '\0';
        tx->smp_slot =
            combined ? slot_among(p, SLANG_PARAMETER_CATEGORY_SAMPLER_STATE)
                     : -1;
        if (!param_used(md, p))
          ss->unused_textures.push_back(tx->name);
      }
      return true;
    }

    // Sampler states are paired once all of the stage's textures are known
    // (pair_samplers).
    if (t && t->getKind() == TypeReflection::Kind::SamplerState) {
      if (strcmp(t->getName(), "SamplerComparisonState") == 0)
        return !param_used(md, p) ||
               nothing_to_bind(p->getName(), stage, err, errsz);
      ss->samplers.push_back({p->getName() ? p->getName() : "",
                              (int)p->getBindingIndex(), param_used(md, p)});
      return true;
    }
  }
  return true;
}

bool fill_global_reflection(ProgramLayout *layout, ShaderReflection *out,
                            SglShaderStage stage, slang::IMetadata *md,
                            char *err, size_t errsz) {
  if (!layout)
    return false;
  StageSamplers ss;
  unsigned gpc = layout->getParameterCount();
  for (unsigned i = 0; i < gpc; ++i) {
    VariableLayoutReflection *p = layout->getParameterByIndex(i);
    if (!p)
      continue;
    if (!fill_global_param(p, out, stage, &ss, md, err, errsz))
      return false;
  }
  return pair_samplers(out, stage, ss, err, errsz);
}

// A texture and its paired sampler share one combined image-sampler binding:
// SPIR-V may read a combined descriptor through separate image and sampler
// variables decorated with the same set and binding.
static bool reflected_binding_for_name(const ShaderReflection *refl,
                                       SglShaderStage stage, const char *name,
                                       int *out_set, int *out_binding) {
  if (!refl || !name || !out_set || !out_binding)
    return false;
  SpirvBinding b = {-1, -1};
  for (int i = 0; i < refl->ub_count && b.set < 0; ++i) {
    const ShaderUniformBlock *u = &refl->ubs[i];
    if (u->stage == stage && strcmp(u->name, name) == 0)
      b = spirv_binding(refl, SPIRV_UNIFORM_BLOCK, i);
  }
  for (int i = 0; i < refl->tex_count && b.set < 0; ++i) {
    const ShaderTexture *t = &refl->texs[i];
    if (t->stage == stage &&
        (strcmp(t->name, name) == 0 ||
         (t->smp_name[0] && strcmp(t->smp_name, name) == 0)))
      b = spirv_binding(refl, SPIRV_TEXTURE, i);
  }
  for (int i = 0; i < refl->storage_buf_count && b.set < 0; ++i) {
    const ShaderStorageBuf *sb = &refl->storage_bufs[i];
    if (sb->stage == stage && strcmp(sb->name, name) == 0)
      b = spirv_binding(refl, SPIRV_STORAGE_BUF, i);
  }
  for (int i = 0; i < refl->storage_tex_count && b.set < 0; ++i) {
    const ShaderStorageTexture *t = &refl->storage_texs[i];
    if (t->stage == stage && strcmp(t->name, name) == 0)
      b = spirv_binding(refl, SPIRV_STORAGE_TEX, i);
  }
  if (b.set < 0)
    return false;
  *out_set = b.set;
  *out_binding = b.binding;
  return true;
}

// Slang puts everything in set 0 by default, and strict drivers crash because
// the VkPipelineLayout and the SPIR-V disagree. This rewrites the decorations
// to the set and binding of spirv_layout.h.
void patch_spirv_bindings_from_reflection(void *spv, size_t size_bytes,
                                          SglShaderStage stage,
                                          const ShaderReflection *refl) {
  if (!spv || size_bytes < 20 || !refl)
    return;
  uint32_t *words = (uint32_t *)spv;
  size_t nwords = size_bytes / 4;
  if (words[0] != 0x07230203u)
    return;

  constexpr uint32_t kOpName = 5;
  constexpr uint32_t kOpDecorate = 71;
  constexpr uint32_t kDecBinding = 33;
  constexpr uint32_t kDecDescriptorSet = 34;

  struct SpvNamedId {
    uint32_t id;
    std::string name;
  };
  std::vector<SpvNamedId> names;

  size_t i = 5;
  while (i < nwords) {
    uint32_t hdr = words[i];
    uint32_t wc = hdr >> 16;
    uint32_t op = hdr & 0xffff;
    if (wc == 0 || i + wc > nwords)
      break;
    if (op == kOpName && wc >= 3) {
      uint32_t id = words[i + 1];
      const char *name = (const char *)&words[i + 2];
      names.push_back({id, name ? name : ""});
    }
    i += wc;
  }

  auto name_of = [&](uint32_t id) -> const char * {
    for (const auto &n : names) {
      if (n.id == id)
        return n.name.c_str();
    }
    return nullptr;
  };

  i = 5;
  while (i < nwords) {
    uint32_t hdr = words[i];
    uint32_t wc = hdr >> 16;
    uint32_t op = hdr & 0xffff;
    if (wc == 0 || i + wc > nwords)
      break;
    if (op == kOpDecorate && wc >= 4) {
      uint32_t id = words[i + 1];
      uint32_t deco = words[i + 2];
      const char *name = name_of(id);
      int set = -1;
      int binding = -1;
      if (reflected_binding_for_name(refl, stage, name, &set, &binding)) {
        if (deco == kDecDescriptorSet && set >= 0) {
          words[i + 3] = (uint32_t)set;
        } else if (deco == kDecBinding && binding >= 0) {
          words[i + 3] = (uint32_t)binding;
        }
      }
    }
    i += wc;
  }
}

// After patch_spirv_bindings_from_reflection: every descriptor variable must
// sit where the reflection (and so the backend's layout) puts it. One that
// was left at Slang's own numbering reads a descriptor the pipeline layout
// doesn't have, which is undefined behavior on the GPU instead of an error.
bool check_spirv_layout(const void *spv, size_t size_bytes,
                        SglShaderStage stage, const ShaderReflection *refl,
                        char *err, size_t errsz) {
  if (!spv || size_bytes < 20 || !refl)
    return true;
  const uint32_t *words = (const uint32_t *)spv;
  size_t nwords = size_bytes / 4;
  if (words[0] != 0x07230203u)
    return true;

  constexpr uint32_t kOpName = 5;
  constexpr uint32_t kOpVariable = 59;
  constexpr uint32_t kOpDecorate = 71;
  constexpr uint32_t kDecBinding = 33;
  constexpr uint32_t kDecDescriptorSet = 34;
  constexpr uint32_t kStorageUniformConstant = 0;
  constexpr uint32_t kStorageUniform = 2;
  constexpr uint32_t kStorageStorageBuffer = 12;

  struct Var {
    uint32_t id;
    std::string name;
    int set = -1;
    int binding = -1;
  };
  std::vector<Var> vars;
  auto find = [&](uint32_t id) -> Var * {
    for (auto &v : vars)
      if (v.id == id)
        return &v;
    return nullptr;
  };
  for (int pass = 0; pass < 2; ++pass) {
    size_t i = 5;
    while (i < nwords) {
      uint32_t wc = words[i] >> 16;
      uint32_t op = words[i] & 0xffff;
      if (wc == 0 || i + wc > nwords)
        break;
      if (pass == 0 && op == kOpVariable && wc >= 4 &&
          (words[i + 3] == kStorageUniformConstant ||
           words[i + 3] == kStorageUniform ||
           words[i + 3] == kStorageStorageBuffer)) {
        vars.push_back({words[i + 2], ""});
      } else if (pass == 1 && op == kOpName && wc >= 3) {
        if (Var *v = find(words[i + 1]))
          v->name.assign((const char *)&words[i + 2],
                         strnlen((const char *)&words[i + 2], (wc - 2) * 4));
      } else if (pass == 1 && op == kOpDecorate && wc >= 4) {
        Var *v = find(words[i + 1]);
        if (v && words[i + 2] == kDecDescriptorSet)
          v->set = (int)words[i + 3];
        else if (v && words[i + 2] == kDecBinding)
          v->binding = (int)words[i + 3];
      }
      i += wc;
    }
  }

  for (const Var &v : vars) {
    if (v.set < 0 && v.binding < 0)
      continue;
    int set = -1, binding = -1;
    if (reflected_binding_for_name(refl, stage, v.name.c_str(), &set,
                                   &binding) &&
        set == v.set && binding == v.binding && binding >= 0)
      continue;
    if (err && errsz)
      snprintf(err, errsz,
               "descriptor layout: %s shader variable '%s' sits at set %d "
               "binding %d, outside the layout lub builds for this shader. %s",
               stage_label(stage), v.name.empty() ? "?" : v.name.c_str(), v.set,
               v.binding, kWhatLubBinds);
    return false;
  }
  return true;
}

void patch_spirv_storage_image_formats(void *spv, size_t size_bytes,
                                       SglShaderStage stage,
                                       const ShaderReflection *refl) {
  if (!spv || size_bytes < 20 || !refl)
    return;
  uint32_t *words = (uint32_t *)spv;
  size_t nwords = size_bytes / 4;
  if (words[0] != 0x07230203u)
    return;

  constexpr uint32_t kOpCapability = 17;
  constexpr uint32_t kOpTypeImage = 25;
  constexpr uint32_t kOpTypePointer = 32;
  constexpr uint32_t kOpVariable = 59;
  constexpr uint32_t kOpName = 5;
  constexpr uint32_t kCapabilityShader = 1;
  constexpr uint32_t kCapabilityStorageImageReadWithoutFormat = 55;
  constexpr uint32_t kCapabilityStorageImageWriteWithoutFormat = 56;
  constexpr uint32_t kStorageUniformConstant = 0;
  constexpr uint32_t kImageFormatUnknown = 0;
  constexpr uint32_t kSampledStorageImage = 2;

  struct NamedId {
    uint32_t id;
    std::string name;
  };
  struct PointerType {
    uint32_t id;
    uint32_t pointee;
  };
  struct Variable {
    uint32_t id;
    uint32_t type_id;
  };
  std::vector<NamedId> names;
  std::vector<PointerType> pointers;
  std::vector<Variable> vars;
  std::vector<std::pair<uint32_t, uint32_t>> image_type_to_format;

  size_t i = 5;
  while (i < nwords) {
    uint32_t hdr = words[i];
    uint32_t wc = hdr >> 16;
    uint32_t op = hdr & 0xffff;
    if (wc == 0 || i + wc > nwords)
      break;
    if (op == kOpName && wc >= 3) {
      uint32_t id = words[i + 1];
      const char *name = (const char *)&words[i + 2];
      names.push_back({id, name ? name : ""});
    } else if (op == kOpTypePointer && wc >= 4) {
      pointers.push_back({words[i + 1], words[i + 3]});
    } else if (op == kOpVariable && wc >= 4 &&
               words[i + 3] == kStorageUniformConstant) {
      vars.push_back({words[i + 2], words[i + 1]});
    }
    i += wc;
  }

  auto name_of = [&](uint32_t id) -> const char * {
    for (const auto &n : names) {
      if (n.id == id)
        return n.name.c_str();
    }
    return nullptr;
  };
  auto pointee_of = [&](uint32_t ptr_type) -> uint32_t {
    for (const auto &p : pointers) {
      if (p.id == ptr_type)
        return p.pointee;
    }
    return 0;
  };
  auto image_format_for_name = [&](const char *name, uint32_t *out) -> bool {
    if (!name || !out)
      return false;
    for (int k = 0; k < refl->storage_tex_count; ++k) {
      const ShaderStorageTexture *st = &refl->storage_texs[k];
      if (st->stage == stage && strcmp(st->name, name) == 0) {
        *out = sgl_to_spv_image_format(st->access_format);
        return true;
      }
    }
    return false;
  };
  auto set_image_type_format = [&](uint32_t image_type, uint32_t fmt) {
    if (image_type == 0 || fmt == kImageFormatUnknown)
      return;
    for (auto &p : image_type_to_format) {
      if (p.first == image_type) {
        if (p.second == kImageFormatUnknown)
          p.second = fmt;
        return;
      }
    }
    image_type_to_format.push_back({image_type, fmt});
  };
  auto format_for_image_type = [&](uint32_t image_type) -> uint32_t {
    for (const auto &p : image_type_to_format) {
      if (p.first == image_type)
        return p.second;
    }
    return sgl_to_spv_image_format(SGL_PF_RGBA16F);
  };

  for (const auto &v : vars) {
    uint32_t fmt = kImageFormatUnknown;
    if (image_format_for_name(name_of(v.id), &fmt))
      set_image_type_format(pointee_of(v.type_id), fmt);
  }

  i = 5;
  while (i < nwords) {
    uint32_t hdr = words[i];
    uint32_t wc = hdr >> 16;
    uint32_t op = hdr & 0xffff;
    if (wc == 0 || i + wc > nwords)
      break;
    if (op == kOpCapability && wc >= 2 &&
        (words[i + 1] == kCapabilityStorageImageReadWithoutFormat ||
         words[i + 1] == kCapabilityStorageImageWriteWithoutFormat)) {
      words[i + 1] = kCapabilityShader;
    } else if (op == kOpTypeImage && wc >= 9 &&
               words[i + 7] == kSampledStorageImage &&
               words[i + 8] == kImageFormatUnknown) {
      words[i + 8] = format_for_image_type(words[i + 1]);
    }
    i += wc;
  }
}

static void remap_stage_for_sdlgpu(ShaderReflection *stage) {
  for (int i = 0; i < stage->ub_count; ++i) {
    stage->ubs[i].slot = i;
  }
  for (int i = 0; i < stage->tex_count; ++i) {
    stage->texs[i].img_slot = i;
    stage->texs[i].smp_slot = i;
  }

  int ro_stex = 0;
  int rw_stex = 0;
  for (int i = 0; i < stage->storage_tex_count; ++i) {
    stage->storage_texs[i].slot =
        stage->storage_texs[i].readonly ? ro_stex++ : rw_stex++;
  }

  int ro_sbuf = 0;
  int rw_sbuf = 0;
  for (int i = 0; i < stage->storage_buf_count; ++i) {
    stage->storage_bufs[i].slot =
        stage->storage_bufs[i].readonly ? ro_sbuf++ : rw_sbuf++;
  }
}

static void merge_stage_reflection(ShaderReflection *dst,
                                   const ShaderReflection *src,
                                   ShaderTargetBackend target) {
  ShaderReflection stage = *src;
  if (target == SHADER_TARGET_SDLGPU) {
    remap_stage_for_sdlgpu(&stage);
  }
  // D3D12: no remap. The slots are HLSL register indices and the DXIL blob
  // can't be re-numbered after the fact; the backend builds its root signature
  // from these values instead.
  // Metal: no remap either. The slots are the per-stage [[buffer]] /
  // [[texture]] / [[sampler]] indices in the MSL, and the backend binds to
  // them directly.

  for (int i = 0; i < stage.ub_count && dst->ub_count < SGL_MAX_UNIFORM_BLOCKS;
       ++i) {
    dst->ubs[dst->ub_count++] = stage.ubs[i];
  }
  for (int i = 0; i < stage.tex_count && dst->tex_count < SGL_MAX_TEXTURES;
       ++i) {
    dst->texs[dst->tex_count++] = stage.texs[i];
  }
  for (int i = 0; i < stage.storage_buf_count &&
                  dst->storage_buf_count < SGL_MAX_STORAGE_BUFS;
       ++i) {
    dst->storage_bufs[dst->storage_buf_count++] = stage.storage_bufs[i];
  }
  for (int i = 0; i < stage.storage_tex_count &&
                  dst->storage_tex_count < SGL_MAX_STORAGE_TEXTURES;
       ++i) {
    dst->storage_texs[dst->storage_tex_count++] = stage.storage_texs[i];
  }
  if (stage.is_compute) {
    dst->is_compute = true;
    dst->workgroup[0] = stage.workgroup[0];
    dst->workgroup[1] = stage.workgroup[1];
    dst->workgroup[2] = stage.workgroup[2];
  }
}

// D3D12 graphics path: VS+FS must be linked into ONE slang program. DXIL
// matches varyings between stages by hardware register (not by location as
// SPIR-V/Vulkan does), and separately-compiled programs pack their varying
// signatures independently — e.g. VS emits SV_Position at o0 pushing COLOR
// to o1 while the FS expects COLOR at v0. Linking both entry points lets
// Slang lay out one consistent inter-stage signature. Side effect: b/t/s/u
// registers become program-unique across stages, which the d3d12 backend
// relies on (single root-signature tables with SHADER_VISIBILITY_ALL).
bool compile_d3d12_graphics(const char *vs_src, const char *fs_src,
                            ShaderBlob *out_vs, ShaderBlob *out_fs,
                            ShaderReflection *out_refl, char *err_buf,
                            size_t err_buf_size) {
  if (!ensure_global_session(err_buf, err_buf_size))
    return false;
  TargetDesc slang_target = {};
  configure_target(&slang_target, SHADER_TARGET_D3D12);
  SessionDesc sd = {};
  sd.targets = &slang_target;
  sd.targetCount = 1;
  sd.defaultMatrixLayoutMode = SLANG_MATRIX_LAYOUT_ROW_MAJOR;
  ComPtr<ISession> session;
  if (SLANG_FAILED(g_slang.g->createSession(sd, session.writeRef()))) {
    if (err_buf && err_buf_size)
      snprintf(err_buf, err_buf_size, "createSession failed");
    return false;
  }

  const char *prelude = prelude_for_target(SHADER_TARGET_D3D12);
  auto load = [&](const char *src, const char *mod_name, const char *entry,
                  ComPtr<IModule> &mod, ComPtr<IEntryPoint> &ep) -> bool {
    std::string full(prelude);
    full += src;
    ComPtr<IBlob> diag;
    IModule *raw = session->loadModuleFromSourceString(
        mod_name, (std::string(mod_name) + ".slang").c_str(), full.c_str(),
        diag.writeRef());
    if (!raw) {
      copy_diag(diag.get(), err_buf, err_buf_size);
      return false;
    }
    mod = ComPtr<IModule>(raw);
    if (SLANG_FAILED(mod->findEntryPointByName(entry, ep.writeRef())) || !ep) {
      if (err_buf && err_buf_size)
        snprintf(err_buf, err_buf_size, "%s entry point not found", entry);
      return false;
    }
    return true;
  };
  ComPtr<IModule> vs_mod, fs_mod;
  ComPtr<IEntryPoint> vs_ep, fs_ep;
  if (!load(vs_src, "user_vs", "vs_main", vs_mod, vs_ep))
    return false;
  if (!load(fs_src, "user_fs", "fs_main", fs_mod, fs_ep))
    return false;

  IComponentType *components[] = {vs_mod.get(), vs_ep.get(), fs_mod.get(),
                                  fs_ep.get()};
  ComPtr<IBlob> diag;
  ComPtr<IComponentType> composite;
  if (SLANG_FAILED(session->createCompositeComponentType(
          components, 4, composite.writeRef(), diag.writeRef()))) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  ComPtr<IComponentType> linked;
  if (SLANG_FAILED(composite->link(linked.writeRef(), diag.writeRef()))) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }

  // Entry point indices follow composition order: 0 = vs, 1 = fs.
  ComPtr<IBlob> vs_code, fs_code;
  if (SLANG_FAILED(linked->getEntryPointCode(0, 0, vs_code.writeRef(),
                                             diag.writeRef()))) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  if (SLANG_FAILED(linked->getEntryPointCode(1, 0, fs_code.writeRef(),
                                             diag.writeRef()))) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }

  ProgramLayout *layout = linked->getLayout(0, diag.writeRef());
  if (!layout) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }

  // Stage attribution. The linked layout's registers are what the DXIL uses,
  // but it doesn't say which stage consumes a parameter. Its parameters follow
  // composition order — the vs module's globals, then the fs module's — and a
  // name declared in both modules appears once per module, so attribute by
  // position (by name, a global of the other stage with the same name would
  // be counted in both).
  auto collect_names = [&](IModule *mod, std::vector<std::string> *names) {
    ComPtr<IComponentType> ml;
    ComPtr<IBlob> d2;
    if (SLANG_FAILED(mod->link(ml.writeRef(), d2.writeRef())) || !ml)
      return;
    ProgramLayout *l = ml->getLayout(0, d2.writeRef());
    if (!l)
      return;
    unsigned n = l->getParameterCount();
    for (unsigned i = 0; i < n; ++i) {
      VariableLayoutReflection *p = l->getParameterByIndex(i);
      names->push_back(p && p->getName() ? p->getName() : "");
    }
  };
  std::vector<std::string> vs_names, fs_names;
  collect_names(vs_mod.get(), &vs_names);
  collect_names(fs_mod.get(), &fs_names);
  unsigned gpc = layout->getParameterCount();
  bool positional = gpc == vs_names.size() + fs_names.size();
  for (unsigned i = 0; positional && i < gpc; ++i) {
    VariableLayoutReflection *p = layout->getParameterByIndex(i);
    const std::string &want =
        i < vs_names.size() ? vs_names[i] : fs_names[i - vs_names.size()];
    positional = p && want == (p->getName() ? p->getName() : "");
  }
  if (!positional) {
    if (err_buf && err_buf_size)
      snprintf(err_buf, err_buf_size,
               "d3d12: the linked program's parameters don't follow the "
               "vertex then fragment module order; can't tell which stage "
               "uses each resource");
    return false;
  }
  for (int pass = 0; pass < 2; ++pass) {
    SglShaderStage stage = pass == 0 ? SGL_STAGE_VERTEX : SGL_STAGE_FRAGMENT;
    unsigned begin = pass == 0 ? 0 : (unsigned)vs_names.size();
    unsigned end = pass == 0 ? (unsigned)vs_names.size() : gpc;
    ComPtr<slang::IMetadata> md;
    linked->getEntryPointMetadata(pass, 0, md.writeRef(), diag.writeRef());
    StageSamplers ss;
    for (unsigned i = begin; i < end; ++i) {
      VariableLayoutReflection *p = layout->getParameterByIndex(i);
      if (!p || !p->getName())
        continue;
      if (!fill_global_param(p, out_refl, stage, &ss, md.get(), err_buf,
                             err_buf_size))
        return false;
    }
    if (!pair_samplers(out_refl, stage, ss, err_buf, err_buf_size))
      return false;
  }

  auto copy_code = [&](IBlob *code, ShaderBlob *out) -> bool {
    size_t size = code->getBufferSize();
    out->spirv = (uint32_t *)malloc(size);
    if (!out->spirv)
      return false;
    memcpy(out->spirv, code->getBufferPointer(), size);
    out->bytes = size;
    return true;
  };
  if (!copy_code(vs_code.get(), out_vs) || !copy_code(fs_code.get(), out_fs)) {
    if (err_buf && err_buf_size)
      snprintf(err_buf, err_buf_size, "OOM (d3d12 blobs)");
    return false;
  }
  return true;
}

} // anonymous namespace

// WgslStageCompiler over native Slang, with the session slang-wasm's
// createSession(WGSL) makes on the web (no other options), so the export
// gives the same WGSL the page would.
static bool compile_wgsl_stage_native(const char *src, const char *entry,
                                      SglShaderStage stage, std::string &wgsl,
                                      std::string &refl_json, char *err_buf,
                                      size_t err_buf_size) {
  TargetDesc slang_target = {};
  slang_target.format = SLANG_WGSL;
  SessionDesc sd = {};
  sd.targets = &slang_target;
  sd.targetCount = 1;
  ComPtr<ISession> session;
  if (SLANG_FAILED(g_slang.g->createSession(sd, session.writeRef()))) {
    if (err_buf && err_buf_size)
      snprintf(err_buf, err_buf_size, "createSession failed");
    return false;
  }
  ComPtr<IBlob> diag;
  IModule *modRaw = session->loadModuleFromSourceString("user", "user.slang",
                                                        src, diag.writeRef());
  if (!modRaw) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  ComPtr<IModule> module(modRaw);
  SlangStage slang_stage = stage == SGL_STAGE_VERTEX     ? SLANG_STAGE_VERTEX
                           : stage == SGL_STAGE_FRAGMENT ? SLANG_STAGE_FRAGMENT
                                                         : SLANG_STAGE_COMPUTE;
  ComPtr<IEntryPoint> ep;
  if (SLANG_FAILED(module->findAndCheckEntryPoint(
          entry, slang_stage, ep.writeRef(), diag.writeRef())) ||
      !ep) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  IComponentType *components[] = {module.get(), ep.get()};
  ComPtr<IComponentType> composite;
  if (SLANG_FAILED(session->createCompositeComponentType(
          components, 2, composite.writeRef(), diag.writeRef()))) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  ComPtr<IComponentType> linked;
  if (SLANG_FAILED(composite->link(linked.writeRef(), diag.writeRef()))) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  ComPtr<IBlob> code;
  if (SLANG_FAILED(
          linked->getEntryPointCode(0, 0, code.writeRef(), diag.writeRef()))) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  ProgramLayout *layout = linked->getLayout(0, diag.writeRef());
  ComPtr<IBlob> json_blob;
  if (!layout || SLANG_FAILED(layout->toJson(json_blob.writeRef()))) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  wgsl.assign((const char *)code->getBufferPointer(), code->getBufferSize());
  refl_json.assign((const char *)json_blob->getBufferPointer(),
                   json_blob->getBufferSize());
  return true;
}

// What Slang makes of one stage. The session has to outlive the rest.
struct LinkedStage {
  ComPtr<ISession> session;
  ComPtr<IComponentType> linked;
  ComPtr<IBlob> code;
};

// Has Slang compile one stage. `capabilities` is whether Slang works out what
// every function needs: with it, a function that the stage doesn't have is an
// error, and the code asks for all that the functions need.
static bool link_native_stage(ShaderTargetBackend target, SglShaderStage stage,
                              const std::string &source, bool capabilities,
                              LinkedStage *out, char *err_buf,
                              size_t err_buf_size) {
  TargetDesc slang_target = {};
  configure_target(&slang_target, target);
  slang::CompilerOptionEntry ignore = {
      slang::CompilerOptionName::IgnoreCapabilities,
      {slang::CompilerOptionValueKind::Int, !capabilities, 0, nullptr, nullptr},
  };
  SessionDesc sd = {};
  sd.targets = &slang_target;
  sd.targetCount = 1;
  sd.defaultMatrixLayoutMode = SLANG_MATRIX_LAYOUT_ROW_MAJOR;
  sd.compilerOptionEntries = &ignore;
  sd.compilerOptionEntryCount = 1;
  if (SLANG_FAILED(g_slang.g->createSession(sd, out->session.writeRef()))) {
    if (err_buf && err_buf_size)
      snprintf(err_buf, err_buf_size, "createSession failed");
    return false;
  }

  // What the messages of the compiler call the source
  std::string name = stage == SGL_STAGE_VERTEX     ? "user_vs"
                     : stage == SGL_STAGE_FRAGMENT ? "user_fs"
                                                   : "user_cs";
  ComPtr<IBlob> diag;
  IModule *modRaw = out->session->loadModuleFromSourceString(
      name.c_str(), (name + ".slang").c_str(), source.c_str(), diag.writeRef());
  if (!modRaw) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  ComPtr<IModule> module(modRaw);

  ComPtr<IEntryPoint> ep;
  if (SLANG_FAILED(
          module->findEntryPointByName(entry_name(stage), ep.writeRef())) ||
      !ep) {
    if (err_buf && err_buf_size)
      snprintf(err_buf, err_buf_size, "%s entry point not found",
               entry_name(stage));
    return false;
  }

  IComponentType *components[] = {module.get(), ep.get()};
  ComPtr<IComponentType> composite;
  if (SLANG_FAILED(out->session->createCompositeComponentType(
          components, 2, composite.writeRef(), diag.writeRef())) ||
      SLANG_FAILED(composite->link(out->linked.writeRef(), diag.writeRef())) ||
      SLANG_FAILED(out->linked->getEntryPointCode(0, 0, out->code.writeRef(),
                                                  diag.writeRef()))) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }
  return true;
}

// Compiles one stage for every target but WGSL.
static bool compile_native_stage(ShaderTargetBackend target,
                                 SglShaderStage stage, const char *src,
                                 CompiledStage *out, char *err_buf,
                                 size_t err_buf_size) {
  std::string source = std::string(prelude_for_target(target)) + src;
  LinkedStage checked, plain;
  if (!link_native_stage(target, stage, source, true, &checked, err_buf,
                         err_buf_size))
    return false;
  // SDL_GPU runs on Vulkan 1.0, which takes SPIR-V 1.0. Slang writes the newest
  // version that a function needs in any stage: ddx is made for the ray tracing
  // stages too, and those need 1.4. Without the capabilities Slang keeps to the
  // version of the profile. The errors they give are out of the way by then.
  static const uint32_t kSpirv1_0 = 0x00010000;
  bool too_new =
      target == SHADER_TARGET_SDLGPU &&
      ((const uint32_t *)checked.code->getBufferPointer())[1] > kSpirv1_0;
  if (too_new && !link_native_stage(target, stage, source, false, &plain,
                                    err_buf, err_buf_size))
    return false;
  const LinkedStage &made = too_new ? plain : checked;
  ComPtr<IBlob> diag;
  ProgramLayout *layout = made.linked->getLayout(0, diag.writeRef());
  if (!layout) {
    copy_diag(diag.get(), err_buf, err_buf_size);
    return false;
  }

  if (stage == SGL_STAGE_COMPUTE) {
    SlangUInt sizes[3] = {1, 1, 1};
    layout->getEntryPointByIndex(0)->getComputeThreadGroupSize(3, sizes);
    out->refl.is_compute = true;
    for (int i = 0; i < 3; ++i)
      out->refl.workgroup[i] = (int)sizes[i];
  }
  ComPtr<slang::IMetadata> md;
  made.linked->getEntryPointMetadata(0, 0, md.writeRef(), diag.writeRef());
  if (!fill_global_reflection(layout, &out->refl, stage, md.get(), err_buf,
                              err_buf_size))
    return false;

  out->code.assign((const char *)made.code->getBufferPointer(),
                   made.code->getBufferSize());
  return target != SHADER_TARGET_METAL ||
         check_msl_layout(out->code, stage, &out->refl, err_buf, err_buf_size);
}

static bool compile_stage(ShaderTargetBackend target, SglShaderStage stage,
                          const char *src, CompiledStage *out, char *err_buf,
                          size_t err_buf_size) {
  if (!ensure_global_session(err_buf, err_buf_size))
    return false;
  if (target == SHADER_TARGET_WGSL)
    return wgsl_compile_stage(compile_wgsl_stage_native, src, stage, out,
                              err_buf, err_buf_size);
  return compile_native_stage(target, stage, src, out, err_buf, err_buf_size);
}

static bool join_stages(ShaderTargetBackend target,
                        const CompiledStage *const *stages, int count,
                        ShaderBlob *const *blobs, ShaderReflection *out_refl,
                        char *err_buf, size_t err_buf_size) {
  if (target == SHADER_TARGET_WGSL)
    return wgsl_join_stages(stages, count, blobs, out_refl, err_buf,
                            err_buf_size);
  for (int i = 0; i < count; ++i) {
    if (!merge_fits(out_refl, &stages[i]->refl, err_buf, err_buf_size) ||
        !copy_code(stages[i]->code, blobs[i], err_buf, err_buf_size))
      return false;
    merge_stage_reflection(out_refl, &stages[i]->refl, target);
  }
  if (target != SHADER_TARGET_SDLGPU)
    return true;
  for (int i = 0; i < count; ++i) {
    SglShaderStage stage = stage_at(count, i);
    patch_spirv_bindings_from_reflection(blobs[i]->spirv, blobs[i]->bytes,
                                         stage, out_refl);
    patch_spirv_storage_image_formats(blobs[i]->spirv, blobs[i]->bytes, stage,
                                      out_refl);
    if (!check_spirv_layout(blobs[i]->spirv, blobs[i]->bytes, stage, out_refl,
                            err_buf, err_buf_size))
      return false;
  }
  return true;
}

#endif // LUB_HAS_SLANG

#ifdef __EMSCRIPTEN__
// -------------------------------------------------------------------------
// Emscripten Slang bridge.
//
// We delegate Slang compilation to the JS side via EM_JS. The JS glue
// (`window.slangCompile`, defined in web/lib/slang-bridge.ts)
// runs slang-wasm in-page and returns `{wgsl, reflectJson}` (or `{error}`).
// The call is synchronous: the page loads slang-wasm (the only async part)
// before it starts lub.js, so the wasm side never has to suspend.
//
// The bridge returns Slang's raw WGSL and reflection JSON for one entry
// point; the WGSL section below finishes them, as it does for native Slang.

#include <emscripten.h>

// Stage codes passed across the JS bridge to window.slangCompile.
// Must match what web/lib/slang-bridge.ts expects.
enum SlangBridgeStage {
  SLANG_BRIDGE_STAGE_VS = 0,
  SLANG_BRIDGE_STAGE_FS = 1,
  SLANG_BRIDGE_STAGE_CS = 2,
};

// JS bridge into window.slangCompile().
//
// Contract:
//   * `src`   — Slang source string (UTF-8).
//   * `entry` — entry-point name (e.g. "vs_main", "fs_main", "cs_main").
//   * `stage` — SlangBridgeStage (0=vertex, 1=fragment, 2=compute). The JS
//                side maps it to slang-wasm's stage enum.
//
// Return value (malloc'd UTF-8 char*, caller frees with free()):
//   * Success: `wgsl + '\x01' + reflectJson` — leading byte is the first byte
//     of valid WGSL source (never 0x02). The 0x01 separator cannot appear in
//     valid WGSL or JSON.
//   * Failure (diagnostic available): `'\x02' + errorString`. The leading 0x02
//     byte signals that the rest is a human-readable Slang diagnostic to be
//     surfaced in `err_buf`.
//   * NULL: only for genuinely unrecoverable cases (malloc failure inside the
//     JS shim). Everything else — including "slang-wasm not loaded yet" — uses
//     the 0x02-prefixed error form so the diagnostic reaches the user.
// EM_JS body below is JavaScript, not C++. clang-format mangles JS
// operators (=== becomes "== =", !== becomes "!= =") and breaks the generated
// lub.js WASM glue, so disable formatting for this region. The native build
// drops this block via #ifdef __EMSCRIPTEN__, so a reformat only breaks web
// and native build/golden won't catch it — keep the clang-format off guard.
// clang-format off
EM_JS(
    char *, lub_slang_compile_js,
    (const char *src, const char *entry, int stage), {
      const srcStr = UTF8ToString(src);
      const entryStr = UTF8ToString(entry);
      const packError = (msg) => {
        const errMsg = '\x02' + msg;
        const len = lengthBytesUTF8(errMsg) + 1;
        const ptr = _malloc(len);
        if (!ptr)
          return 0;
        stringToUTF8(errMsg, ptr, len);
        return ptr;
      };
      if (typeof window === 'undefined' ||
          typeof window.slangCompile !== 'function') {
        console.error('[lub] window.slangCompile not exposed by the host; ' +
                      'slang-wasm bridge not loaded. entry=' + entryStr);
        return packError(
            'slang-wasm bridge not loaded (window.slangCompile undefined)');
      }
      try {
        const result = window.slangCompile(srcStr, entryStr, stage);
        if (result && typeof result.then === 'function') {
          console.error('[lub] window.slangCompile returned a Promise');
          return packError(
              'window.slangCompile must return synchronously, not a Promise');
        }
        if (!result || result.error) {
          const msg = (result && result.error)
                          ? result.error
                          : 'slang compile returned no result';
          console.error('[lub] slang compile error:', msg);
          return packError(msg);
        }
        // Pack {wgsl, reflectJson} into a single \x01-separated UTF-8 string.
        const blob = result.wgsl + '\x01' + (result.reflectJson || '{}');
        const len = lengthBytesUTF8(blob) + 1;
        const ptr = _malloc(len);
        if (!ptr)
          return 0;
        stringToUTF8(blob, ptr, len);
        return ptr;
      } catch (e) {
        const msg = (e && e.message) ? e.message : String(e);
        console.error('[lub] slangCompile threw:', msg);
        return packError(msg);
      }
    });
// clang-format on
#endif // __EMSCRIPTEN__

#if defined(__EMSCRIPTEN__) || defined(LUB_HAS_SLANG)
// -------------------------------------------------------------------------
// WGSL section: finish Slang's raw WGSL and reflection JSON into the blobs
// and ShaderReflection the webgpu backend takes.

#include "../third_party/nlohmann/json.hpp"

namespace {

using json = nlohmann::json;

void copy_name_capped(char *dst, size_t cap, const std::string &src) {
  if (cap == 0)
    return;
  size_t n = src.size();
  if (n >= cap)
    n = cap - 1;
  memcpy(dst, src.data(), n);
  dst[n] = '\0';
}

// Dedup helpers. reflect_from_slang_json fills one stage's ShaderReflection
// (wgsl_merge_stage_reflection merges the stages afterwards) and guards each
// append with a slot-existence check within that stage.
bool ub_slot_exists(const ShaderReflection *refl, SglShaderStage stage,
                    int slot) {
  for (int i = 0; i < refl->ub_count; ++i) {
    if (refl->ubs[i].stage == stage && refl->ubs[i].slot == slot)
      return true;
  }
  return false;
}
bool tex_slot_exists(const ShaderReflection *refl, SglShaderStage stage,
                     int img_slot) {
  for (int i = 0; i < refl->tex_count; ++i) {
    if (refl->texs[i].stage == stage && refl->texs[i].img_slot == img_slot)
      return true;
  }
  return false;
}
// Used by the storage-buffer dedup path in reflect_from_slang_json.
bool sbuf_slot_exists(const ShaderReflection *refl, SglShaderStage stage,
                      int slot) {
  for (int i = 0; i < refl->storage_buf_count; ++i) {
    if (refl->storage_bufs[i].stage == stage &&
        refl->storage_bufs[i].slot == slot)
      return true;
  }
  return false;
}
bool stex_slot_exists(const ShaderReflection *refl, SglShaderStage stage,
                      int slot) {
  for (int i = 0; i < refl->storage_tex_count; ++i) {
    if (refl->storage_texs[i].stage == stage &&
        refl->storage_texs[i].slot == slot)
      return true;
  }
  return false;
}

// ---------------------------------------------------------------------------
// clang-format off
// Reflection schema reference:
//
// Top-level object from ProgramLayout::toJsonObject():
// {
//   "parameters": [           // global parameters (UBs, textures, samplers, storage)
//     {
//       "name": "...",
//       "binding": { "kind": "descriptorTableSlot", "index": N },
//       "type": {
//         "kind": "constantBuffer" | "resource" | "samplerState" | ...,
//         // ConstantBuffer<T>:
//         "elementType": { "kind": "struct", "name": "...", "fields": [
//             { "name": "...", "type": { "kind": "vector"|"scalar"|"matrix", ... },
//               "binding": { "kind": "uniform", "offset": N_bytes, "size": M_bytes } }
//         ] },
//         // Resource (texture or structured buffer):
//         "baseShape": "texture2D" | "structuredBuffer" | "byteAddressBuffer" | ...,
//         "access": "readWrite" | "read" | ...,  // omitted for read-only
//         "resultType": { kind: "vector"|"scalar", ... },
//       }
//     }
//   ],
//   "entryPoints": [
//     {
//       "name": "...",
//       "stage": "vertex" | "fragment" | "compute",
//       "parameters": [        // varying inputs
//         {
//           "name": "...",
//           "binding": { "kind": "varyingInput", "index": N, "count"?: K },
//           "type": { "kind": "struct", "fields": [
//               { "name": "...", "type": {kind:"vector"|"scalar", elementCount?: 2|3|4},
//                 "binding": { "kind": "varyingInput", "index": N },
//                 "semanticName": "POSITION" }
//           ] }
//         }
//       ],
//       "threadGroupSize": [x, y, z],   // compute only
//       "result": { ... varying outputs ... }
//     }
//   ]
// }
//
// Notes:
//  * Vertex inputs live under entryPoints[].parameters[] — NOT under the
//    top-level parameters[]. The latter only holds resources / UBs.
//  * The top-level parameter for a ConstantBuffer<T> has
//    binding.kind = "descriptorTableSlot" and type.kind = "constantBuffer".
//    We pull UB member layout out of type.elementType.fields[].
//  * For a Texture2D the param is descriptorTableSlot + type.kind=resource,
//    baseShape=texture2D. SamplerState gets its own descriptorTableSlot
//    entry with type.kind=samplerState.
//  * For RWStructuredBuffer<T>: type.kind=resource, baseShape=structuredBuffer,
//    access="readWrite". Read-only StructuredBuffer<T> omits the access key.
// clang-format on

// Map a "type" node from the Slang reflection JSON to a float-component
// count (mat4 = 16, vec3 = 3, scalar = 1). Returns 0 for unrecognised
// shapes; caller may default to 4.
int comp_count_of_type_json(const json &t) {
  if (!t.is_object())
    return 0;
  std::string kind = t.value("kind", std::string(""));
  if (kind == "scalar")
    return 1;
  if (kind == "vector")
    return t.value("elementCount", 0);
  if (kind == "matrix") {
    int rc = t.value("rowCount", 0);
    int cc = t.value("columnCount", 0);
    return rc * cc;
  }
  if (kind == "array") {
    int ec = t.value("elementCount", 0);
    int inner = t.contains("elementType")
                    ? comp_count_of_type_json(t["elementType"])
                    : 0;
    return ec * inner;
  }
  return 0;
}

// Populate a ShaderUniformBlock from a top-level parameter whose type is
// a ConstantBuffer<T>. Reads members from type.elementType.fields[].
// false means a field name that does not fit in the reflection (reason in err).
bool fill_uniform_block_from_json(const json &p, int slot, SglShaderStage stage,
                                  ShaderUniformBlock *u, char *err,
                                  size_t errsz) {
  u->slot = slot;
  u->stage = stage;
  u->size_floats = 0;
  u->member_count = 0;
  copy_name_capped(u->name, sizeof(u->name), p.value("name", std::string("")));

  if (!p.contains("type") || !p["type"].is_object())
    return true;
  const json &t = p["type"];
  if (!t.contains("elementType") || !t["elementType"].is_object())
    return true;
  const json &el = t["elementType"];
  if (el.value("kind", std::string("")) != "struct")
    return true;
  if (!el.contains("fields") || !el["fields"].is_array())
    return true;

  int total_bytes = 0;
  for (const auto &f : el["fields"]) {
    if (u->member_count >= SGL_MAX_UB_MEMBERS)
      break;
    if (!f.is_object())
      continue;
    std::string fname = f.value("name", std::string(""));
    if (!check_uniform_field_name(fname.c_str(), u->name, stage, err, errsz))
      return false;
    ShaderUniformMember *m = &u->members[u->member_count++];
    copy_name_capped(m->name, sizeof(m->name), fname);
    int off_bytes = 0;
    int size_bytes = 0;
    if (f.contains("binding") && f["binding"].is_object()) {
      off_bytes = f["binding"].value("offset", 0);
      size_bytes = f["binding"].value("size", 0);
    }
    m->offset_floats = off_bytes / 4;
    int cc = f.contains("type") ? comp_count_of_type_json(f["type"]) : 0;
    // In WGSL every row and every element takes 16 bytes
    int run = cc > 0 && size_bytes > 16 ? cc / ((size_bytes + 15) / 16) : 4;
    if (cc <= 0)
      cc = (size_bytes + 3) / 4;
    m->comp_count = cc;
    m->run_floats = run < 4 ? run : cc;
    m->stride_floats = run < 4 ? 4 : cc;
    int end_bytes = off_bytes + size_bytes;
    if (end_bytes > total_bytes)
      total_bytes = end_bytes;
  }
  u->size_floats = (total_bytes + 3) / 4;
  return true;
}

static bool wgsl_name_matches(const std::string &wgsl_name,
                              const char *refl_name);
static std::string wgsl_extract_var_name(const std::string &line);

static bool storage_format_from_json(const json &param, const json &type,
                                     SglPixelFormat *out) {
  if (param.contains("format")) {
    static const struct {
      const char *name;
      SglPixelFormat fmt;
    } kFormats[] = {
        {"rgba8", SGL_PF_RGBA8},     {"r8", SGL_PF_R8},
        {"rg8", SGL_PF_RG8},         {"r16f", SGL_PF_R16F},
        {"rg16f", SGL_PF_RG16F},     {"r32f", SGL_PF_R32F},
        {"rgba16f", SGL_PF_RGBA16F}, {"rgba32f", SGL_PF_RGBA32F},
    };
    std::string name = param.value("format", std::string(""));
    for (const auto &f : kFormats) {
      if (name == f.name) {
        *out = f.fmt;
        return true;
      }
    }
    return false;
  }
  if (!type.contains("resultType") || !type["resultType"].is_object())
    return false;
  const json &rt = type["resultType"];
  bool vector = rt.value("kind", std::string("")) == "vector";
  const json &scalar =
      vector && rt.contains("elementType") ? rt["elementType"] : rt;
  return storage_format_of_element(
      scalar.value("scalarType", std::string("")) == "float32",
      vector ? rt.value("elementCount", 1) : 1, out);
}

// What the reflection JSON says of the bytes of a type: its size ("value") or
// its "alignment".
static size_t json_bytes(const json &t, const char *what) {
  for (const auto &s : t.value("sizes", json::array()))
    if (s.value("kind", std::string("")) == "uniform")
      return s.value(what, (size_t)0);
  return 0;
}

// The same as buffer_type_of, from the reflection JSON.
BufferType buffer_type_from_json(const json &t) {
  std::string kind = t.value("kind", std::string(""));
  json element = t.value("elementType", json::object());
  auto is_32_bits = [](const json &scalar) {
    std::string s = scalar.value("scalarType", std::string(""));
    return s == "float32" || s == "int32" || s == "uint32";
  };
  if (kind == "scalar")
    return buffer_numbers(is_32_bits(t), 1);
  if (kind == "vector")
    return buffer_numbers(is_32_bits(element), t.value("elementCount", 0));
  if (kind == "matrix") {
    // The JSON leaves out which way the matrix lies. In WGSL its size tells,
    // but for a square, which is as large both ways
    size_t rows = t.value("rowCount", 0), columns = t.value("columnCount", 0);
    size_t align = numbers_align(rows);
    bool column_major =
        rows != columns && json_bytes(t, "alignment") == align &&
        json_bytes(t, "value") == columns * round_up(4 * rows, align);
    return buffer_matrix(is_32_bits(element), rows, columns, column_major);
  }
  if (kind == "array")
    return buffer_array(buffer_type_from_json(element),
                        t.value("elementCount", 0));
  BufferType out;
  if (kind == "struct") {
    out.kind = BufferType::Kind::Struct;
    for (const auto &f : t.value("fields", json::array())) {
      out.parts.push_back(
          buffer_type_from_json(f.value("type", json::object())));
      out.parts.back().name = f.value("name", std::string("?"));
    }
  }
  return out;
}

// Top-level parameters[] walker. Each entry is either a UB, a texture, a
// sampler, or a storage buffer. We dedup by slot within the stage.
// Samplers and unused textures go to `ss` for
// pair_samplers; `used` says whether the stage's code reads a global.
template <typename Used>
bool process_global_parameter(const json &p, ShaderReflection *out,
                              SglShaderStage stage, StageSamplers *ss,
                              Used used, char *err, size_t errsz) {
  if (!p.is_object())
    return true;
  if (p.contains("type") && p["type"].is_object() &&
      p["type"].value("kind", std::string("")) == "array" &&
      p["type"].contains("elementType") &&
      p["type"]["elementType"].is_object()) {
    std::string ek = p["type"]["elementType"].value("kind", std::string(""));
    if (ek == "resource" || ek == "constantBuffer" || ek == "samplerState") {
      if (err && errsz)
        snprintf(err, errsz,
                 "texture arrays are not supported: %s '%s' is an array of "
                 "textures, buffers or samplers; declare each on its own "
                 "(a texture with LUB_TEXTURE2D(name))",
                 stage_label(stage), p.value("name", std::string("?")).c_str());
      return false;
    }
  }
  if (!p.contains("binding") || !p["binding"].is_object())
    return true;
  std::string bkind = p["binding"].value("kind", std::string(""));
  // Only descriptorTableSlot bindings are for resources; uniform/varyingInput
  // appear nested inside fields. Other bindings (rootConstant, etc.) are
  // outside current scope.
  if (bkind != "descriptorTableSlot")
    return true;
  int slot = p["binding"].value("index", 0);

  const json *t = nullptr;
  if (p.contains("type") && p["type"].is_object())
    t = &p["type"];
  std::string tkind = t ? t->value("kind", std::string("")) : "";

  if (tkind == "constantBuffer") {
    if (ub_slot_exists(out, stage, slot))
      return true;
    if (out->ub_count >= SGL_MAX_UNIFORM_BLOCKS)
      return resource_limit_error(
          kLimitUniformBlocks, SGL_MAX_UNIFORM_BLOCKS, stage,
          p.value("name", std::string("")).c_str(), err, errsz);
    return fill_uniform_block_from_json(p, slot, stage,
                                        &out->ubs[out->ub_count++], err, errsz);
  }
  if (tkind == "resource") {
    std::string shape = t->value("baseShape", std::string(""));
    if (shape == "structuredBuffer" || shape == "byteAddressBuffer") {
      if (sbuf_slot_exists(out, stage, slot))
        return true;
      if (out->storage_buf_count >= SGL_MAX_STORAGE_BUFS)
        return resource_limit_error(
            kLimitStorageBufs, SGL_MAX_STORAGE_BUFS, stage,
            p.value("name", std::string("")).c_str(), err, errsz);
      ShaderStorageBuf *sb = &out->storage_bufs[out->storage_buf_count++];
      copy_name_capped(sb->name, sizeof(sb->name),
                       p.value("name", std::string("")));
      sb->slot = slot;
      sb->stage = stage;
      // access="readWrite" => writable; absent or "read" => readonly.
      sb->readonly = (t->value("access", std::string("")) != "readWrite");
      sb->elem_stride = 0;
      if (t->contains("resultType") && (*t)["resultType"].is_object()) {
        const json &element = (*t)["resultType"];
        if (!check_element_layout(buffer_type_from_json(element), sb->name,
                                  json_bytes(element, "value"),
                                  &sb->elem_stride, err, errsz))
          return false;
      }
      return true;
    }
    std::string access = t->value("access", std::string(""));
    if (access == "readWrite" || access == "write" || access == "writeOnly") {
      if (stex_slot_exists(out, stage, slot))
        return true;
      if (out->storage_tex_count >= SGL_MAX_STORAGE_TEXTURES)
        return resource_limit_error(
            kLimitStorageTextures, SGL_MAX_STORAGE_TEXTURES, stage,
            p.value("name", std::string("")).c_str(), err, errsz);
      ShaderStorageTexture *st = &out->storage_texs[out->storage_tex_count++];
      copy_name_capped(st->name, sizeof(st->name),
                       p.value("name", std::string("")));
      st->slot = slot;
      st->stage = stage;
      if (!storage_format_from_json(p, *t, &st->access_format)) {
        if (err && errsz)
          snprintf(err, errsz, kStorageFormatUnknown, stage_label(stage),
                   st->name);
        return false;
      }
      st->readonly = false;
      return true;
    }
    // Texture (baseShape="texture2D"/"texture3D"/...). Sampler usually
    // comes via a separate parameter with type.kind="samplerState", but a
    // combined `Sampler2D<>` source has Slang emit "combined": true and
    // serves both image and sampler from a single descriptor slot.
    if (tex_slot_exists(out, stage, slot))
      return true;
    if (out->tex_count >= SGL_MAX_TEXTURES)
      return resource_limit_error(kLimitTextures, SGL_MAX_TEXTURES, stage,
                                  p.value("name", std::string("")).c_str(), err,
                                  errsz);
    ShaderTexture *tx = &out->texs[out->tex_count++];
    copy_name_capped(tx->name, sizeof(tx->name),
                     p.value("name", std::string("")));
    tx->smp_name[0] = '\0';
    tx->img_slot = slot;
    tx->stage = stage;
    bool combined = t->value("combined", false);
    tx->smp_slot = combined ? slot : -1;
    if (!used(tx->name))
      ss->unused_textures.push_back(tx->name);
    return true;
  }
  if (tkind == "samplerState") {
    std::string name = p.value("name", std::string(""));
    ss->samplers.push_back({name, slot, used(name.c_str())});
  }
  return true;
}

// Populate ShaderReflection from a Slang reflection JSON document.
//
// Slang WGSL emit puts UBs / textures / samplers / storage in @group(0).
// The webgpu backend expects UBs in @group(0) and the rest in @group(1).
// The slots here start from Slang's descriptorTableSlot index and are
// compacted per group at the end; wgsl_place_resources rewrites the @group
// and @binding numbers of the WGSL to match.
bool reflect_from_slang_json(const char *json_text, const std::string &wgsl,
                             ShaderReflection *out,
                             SglShaderStage reflect_stage, char *err,
                             size_t errsz) {
  if (!out)
    return false;
  if (!json_text || !*json_text)
    return true; // empty JSON -> nothing to merge

  json j = json::parse(json_text, nullptr, false);
  if (j.is_discarded()) {
    if (err && errsz)
      snprintf(err, errsz, "slang reflection parse failed");
    return false;
  }

  // 1. Top-level parameters[]: UBs, textures, samplers, storage buffers.
  if (j.contains("parameters") && j["parameters"].is_array()) {
    // Slang leaves the globals an entry point never reads out of the WGSL,
    // so a global is used when the WGSL declares its binding.
    std::vector<std::string> vars;
    size_t pos = 0;
    while (pos < wgsl.size()) {
      size_t end = wgsl.find('\n', pos);
      if (end == std::string::npos)
        end = wgsl.size();
      std::string line = wgsl.substr(pos, end - pos);
      if (line.find("@binding(") != std::string::npos)
        vars.push_back(wgsl_extract_var_name(line));
      pos = end + 1;
    }
    auto used = [&](const char *name) {
      for (const auto &v : vars)
        if (wgsl_name_matches(v, name))
          return true;
      return false;
    };
    StageSamplers ss;
    for (const auto &p : j["parameters"])
      if (!process_global_parameter(p, out, reflect_stage, &ss, used, err,
                                    errsz))
        return false;
    if (!pair_samplers(out, reflect_stage, ss, err, errsz))
      return false;
  }

  // 2. entryPoints[]: varying inputs (vertex only) and threadGroupSize
  //    (compute only).
  if (j.contains("entryPoints") && j["entryPoints"].is_array()) {
    for (const auto &ep : j["entryPoints"]) {
      if (!ep.is_object())
        continue;
      std::string stage = ep.value("stage", std::string(""));

      // Compute work-group size.
      if (stage == "compute" && ep.contains("threadGroupSize") &&
          ep["threadGroupSize"].is_array() &&
          ep["threadGroupSize"].size() == 3) {
        out->is_compute = true;
        for (int k = 0; k < 3; ++k) {
          out->workgroup[k] = ep["threadGroupSize"][k].get<int>();
        }
      }
    }
  }
  // Slang assigns a single contiguous binding index across ALL resource types
  // (textures, samplers, UBs share one counter). UBs go to @group(0) and
  // textures/samplers/storage to @group(1), so the binding indices within each
  // group must be compacted to 0, 1, 2, ... Otherwise a shader with 4 textures
  // and 1 UB ends up with UB @binding(4).
  for (int i = 0; i < out->ub_count; ++i)
    out->ubs[i].slot = i;
  {
    int next = 0;
    for (int i = 0; i < out->tex_count; ++i) {
      out->texs[i].img_slot = next++;
      if (out->texs[i].smp_slot >= 0)
        out->texs[i].smp_slot = next++;
    }
    for (int i = 0; i < out->storage_buf_count; ++i)
      out->storage_bufs[i].slot = next++;
    for (int i = 0; i < out->storage_tex_count; ++i)
      out->storage_texs[i].slot = next++;
  }
  return true;
}

static bool wgsl_ub_slot_used(const ShaderReflection *refl, int slot) {
  for (int i = 0; i < refl->ub_count; ++i) {
    if (refl->ubs[i].slot == slot)
      return true;
  }
  return false;
}

static bool wgsl_binding_used(const ShaderReflection *refl, int slot) {
  for (int i = 0; i < refl->tex_count; ++i) {
    if (refl->texs[i].img_slot == slot || refl->texs[i].smp_slot == slot)
      return true;
  }
  for (int i = 0; i < refl->storage_buf_count; ++i) {
    if (refl->storage_bufs[i].slot == slot)
      return true;
  }
  for (int i = 0; i < refl->storage_tex_count; ++i) {
    if (refl->storage_texs[i].slot == slot)
      return true;
  }
  return false;
}

static int wgsl_next_free_ub_slot(const ShaderReflection *dst,
                                  const ShaderReflection *stage, int upto) {
  for (int s = 0; s < SGL_MAX_UNIFORM_BLOCKS; ++s) {
    bool used = wgsl_ub_slot_used(dst, s);
    for (int i = 0; i < upto && !used; ++i)
      used = stage->ubs[i].slot == s;
    if (!used)
      return s;
  }
  return -1;
}

// Group 1 is shared by every stage's textures, samplers, storage buffers and
// storage textures, so the free-slot search must cover their sum, not one
// resource type's cap (a post pass with four textures plus the vertex
// stage's storage buffer already needs nine slots).
#define WGSL_MAX_GROUP1_BINDINGS 64

static int wgsl_next_free_binding(const ShaderReflection *dst,
                                  const ShaderReflection *stage) {
  for (int s = 0; s < WGSL_MAX_GROUP1_BINDINGS; ++s) {
    if (!wgsl_binding_used(dst, s) && !wgsl_binding_used(stage, s))
      return s;
  }
  return -1;
}

// WGSL bind-slot remap: keep module-wide ub/texture/sampler bindings unique
// across the merged VS+FS reflection. The convention originates from
// sokol-gfx's WGPU backend and is mirrored by wgsl_place_for_name and
// backend_webgpu.c's bind group layout.
static void wgsl_remap_stage(const ShaderReflection *dst,
                             ShaderReflection *stage) {
  for (int i = 0; i < stage->ub_count; ++i) {
    if (wgsl_ub_slot_used(dst, stage->ubs[i].slot)) {
      int slot = wgsl_next_free_ub_slot(dst, stage, i);
      if (slot >= 0)
        stage->ubs[i].slot = slot;
    }
  }
  for (int i = 0; i < stage->tex_count; ++i) {
    if (wgsl_binding_used(dst, stage->texs[i].img_slot)) {
      int slot = wgsl_next_free_binding(dst, stage);
      if (slot >= 0)
        stage->texs[i].img_slot = slot;
    }
    if (stage->texs[i].smp_slot >= 0 &&
        (wgsl_binding_used(dst, stage->texs[i].smp_slot) ||
         stage->texs[i].smp_slot == stage->texs[i].img_slot)) {
      int slot = wgsl_next_free_binding(dst, stage);
      if (slot >= 0)
        stage->texs[i].smp_slot = slot;
    }
  }
  for (int i = 0; i < stage->storage_buf_count; ++i) {
    if (wgsl_binding_used(dst, stage->storage_bufs[i].slot)) {
      int slot = wgsl_next_free_binding(dst, stage);
      if (slot >= 0)
        stage->storage_bufs[i].slot = slot;
    }
  }
  for (int i = 0; i < stage->storage_tex_count; ++i) {
    if (wgsl_binding_used(dst, stage->storage_texs[i].slot)) {
      int slot = wgsl_next_free_binding(dst, stage);
      if (slot >= 0)
        stage->storage_texs[i].slot = slot;
    }
  }
}

static void wgsl_merge_stage_reflection(ShaderReflection *dst,
                                        const ShaderReflection *src) {
  ShaderReflection stage = *src;
  wgsl_remap_stage(dst, &stage);
  for (int i = 0; i < stage.ub_count && dst->ub_count < SGL_MAX_UNIFORM_BLOCKS;
       ++i)
    dst->ubs[dst->ub_count++] = stage.ubs[i];
  for (int i = 0; i < stage.tex_count && dst->tex_count < SGL_MAX_TEXTURES; ++i)
    dst->texs[dst->tex_count++] = stage.texs[i];
  for (int i = 0; i < stage.storage_buf_count &&
                  dst->storage_buf_count < SGL_MAX_STORAGE_BUFS;
       ++i)
    dst->storage_bufs[dst->storage_buf_count++] = stage.storage_bufs[i];
  for (int i = 0; i < stage.storage_tex_count &&
                  dst->storage_tex_count < SGL_MAX_STORAGE_TEXTURES;
       ++i)
    dst->storage_texs[dst->storage_tex_count++] = stage.storage_texs[i];
  if (stage.is_compute) {
    dst->is_compute = true;
    dst->workgroup[0] = stage.workgroup[0];
    dst->workgroup[1] = stage.workgroup[1];
    dst->workgroup[2] = stage.workgroup[2];
  }
}

// Slang appends _0, _1, ... suffixes to WGSL identifiers to avoid
// collisions, but reflection JSON keeps the original source names.  Strip
// a single trailing _\d+ so the WGSL name `scene_0` matches reflection
// name `scene`, while a user-defined `pos_1` still matches `pos_1` first.
static bool wgsl_name_matches(const std::string &wgsl_name,
                              const char *refl_name) {
  if (wgsl_name == refl_name)
    return true;
  size_t last_us = wgsl_name.rfind('_');
  if (last_us == std::string::npos || last_us == 0 ||
      last_us + 1 >= wgsl_name.size())
    return false;
  bool all_digits = true;
  for (size_t i = last_us + 1; i < wgsl_name.size(); ++i)
    if (wgsl_name[i] < '0' || wgsl_name[i] > '9')
      all_digits = false;
  return all_digits && wgsl_name.substr(0, last_us) == refl_name;
}

// Where the webgpu backend binds a resource from: a uniform block from
// @group(0), the rest from @group(1).
struct WgslPlace {
  int group, binding;
};

static bool wgsl_place_for_name(const ShaderReflection *refl,
                                SglShaderStage stage, const std::string &name,
                                WgslPlace *out) {
  for (int i = 0; i < refl->ub_count; ++i) {
    const ShaderUniformBlock *u = &refl->ubs[i];
    if (u->stage == stage && wgsl_name_matches(name, u->name)) {
      *out = {0, u->slot};
      return true;
    }
  }
  for (int i = 0; i < refl->tex_count; ++i) {
    const ShaderTexture *t = &refl->texs[i];
    if (t->stage != stage)
      continue;
    std::string img = t->name, smp = t->smp_name;
    // A Sampler2D has no sampler of its own to name: Slang makes two of it, and
    // tcs writes a texture as the same two
    if (t->smp_slot >= 0 && smp.empty()) {
      smp = img + "_sampler";
      img += "_texture";
    }
    if (wgsl_name_matches(name, img.c_str())) {
      *out = {1, t->img_slot};
      return true;
    }
    if (!smp.empty() && wgsl_name_matches(name, smp.c_str())) {
      *out = {1, t->smp_slot};
      return true;
    }
  }
  for (int i = 0; i < refl->storage_buf_count; ++i) {
    const ShaderStorageBuf *b = &refl->storage_bufs[i];
    if (b->stage == stage && wgsl_name_matches(name, b->name)) {
      *out = {1, b->slot};
      return true;
    }
  }
  for (int i = 0; i < refl->storage_tex_count; ++i) {
    const ShaderStorageTexture *t = &refl->storage_texs[i];
    if (t->stage == stage && wgsl_name_matches(name, t->name)) {
      *out = {1, t->slot};
      return true;
    }
  }
  return false;
}

static std::string wgsl_extract_var_name(const std::string &line) {
  size_t p = line.find(" var");
  if (p == std::string::npos)
    return "";
  p += 4;
  if (p < line.size() && line[p] == '<') {
    size_t e = line.find('>', p);
    if (e == std::string::npos)
      return "";
    p = e + 1;
  }
  while (p < line.size() && (line[p] == ' ' || line[p] == '\t'))
    p++;
  size_t start = p;
  while (p < line.size() &&
         ((line[p] >= 'A' && line[p] <= 'Z') ||
          (line[p] >= 'a' && line[p] <= 'z') ||
          (line[p] >= '0' && line[p] <= '9') || line[p] == '_')) {
    p++;
  }
  return p > start ? line.substr(start, p - start) : "";
}

// Puts every resource that the code of a stage declares where the webgpu
// backend binds it from. Slang numbers all of them in @group(0), as tcs does,
// and both write each on a line `@binding(B) @group(G) var<...> name : type`.
// Nothing would be bound to a declaration that this doesn't find in the
// reflection, or in a form it doesn't know, so that fails the compile. So does
// a texture or sampler of a kind that lub doesn't make, such as
// texture_cube<f32>.
static bool wgsl_place_resources(std::string *code, SglShaderStage stage,
                                 const ShaderReflection *refl, char *err_buf,
                                 size_t err_buf_size) {
  std::string out;
  out.reserve(code->size());
  size_t pos = 0;
  while (pos < code->size()) {
    size_t end = code->find('\n', pos);
    if (end == std::string::npos)
      end = code->size();
    std::string line = code->substr(pos, end - pos);
    if (line.find("@binding(") != std::string::npos ||
        line.find("@group(") != std::string::npos) {
      WgslPlace place;
      int rest = 0;
      sscanf(line.c_str(), "@binding(%*d) @group(%*d) %n", &rest);
      bool made = false;
      for (const char *type : {"var<", " : texture_2d<f32>;", " : sampler;",
                               " : texture_storage_2d<"})
        made |= line.find(type) != std::string::npos;
      if (rest == 0 || !made ||
          !wgsl_place_for_name(refl, stage, wgsl_extract_var_name(line),
                               &place))
        return nothing_to_bind(line.c_str(), stage, err_buf, err_buf_size);
      line = "@binding(" + std::to_string(place.binding) + ") @group(" +
             std::to_string(place.group) + ") " + line.substr(rest);
    }
    out.append(line);
    if (end < code->size())
      out.push_back('\n');
    pos = end + 1;
  }
  *code = out;
  return true;
}

// WebGPU core only has write-only storage textures, and the webgpu backend
// binds them so. An RWTexture2D therefore becomes Slang's own write-only type,
// and the extension gives that type the `dst[xy] = color` it lacks.
static const char kWriteOnlyTexture[] = "#define RWTexture2D WTexture2D\n";
// Behind the source of the shader, where it shifts no line that a message names
static const char kWriteOnlyTextureStore[] = R"(
extension<T : ITexelElement, let samples : int, let format : int>
WTexture2D<T, samples, format> {
  __subscript(uint2 at) -> T {
    get {
      static_assert(false, "WebGPU can only write an RWTexture2D; "
                           "read it as a texture in a later pass");
      T none = {};
      return none;
    }
    [nonmutating] set { Store(at, newValue); }
  }
}
)";

bool wgsl_compile_stage(WgslStageCompiler cc, const char *src,
                        SglShaderStage stage, CompiledStage *out, char *err_buf,
                        size_t err_buf_size) {
  std::string source = std::string(prelude_for_target(SHADER_TARGET_WGSL)) +
                       kWriteOnlyTexture + src + kWriteOnlyTextureStore;
  std::string refl_json;
  if (!cc(source.c_str(), entry_name(stage), stage, out->code, refl_json,
          err_buf, err_buf_size))
    return false;
  if (stage == SGL_STAGE_COMPUTE) {
    out->refl.is_compute = true;
    out->refl.workgroup[0] = out->refl.workgroup[1] = out->refl.workgroup[2] =
        1;
  }
  return reflect_from_slang_json(refl_json.c_str(), out->code, &out->refl,
                                 stage, err_buf, err_buf_size);
}

bool wgsl_join_stages(const CompiledStage *const *stages, int count,
                      ShaderBlob *const *blobs, ShaderReflection *out_refl,
                      char *err_buf, size_t err_buf_size) {
  for (int i = 0; i < count; ++i) {
    if (!merge_fits(out_refl, &stages[i]->refl, err_buf, err_buf_size))
      return false;
    wgsl_merge_stage_reflection(out_refl, &stages[i]->refl);
  }
  for (int i = 0; i < count; ++i) {
    std::string code = stages[i]->code;
    if (!wgsl_place_resources(&code, stage_at(count, i), out_refl, err_buf,
                              err_buf_size) ||
        !copy_code(code, blobs[i], err_buf, err_buf_size))
      return false;
  }
  return true;
}

} // anonymous namespace
#endif // __EMSCRIPTEN__ || LUB_HAS_SLANG

#ifdef __EMSCRIPTEN__
namespace {

// Split "wgsl\x01reflectJson" on the first 0x01 byte. Returns false if no sep.
bool split_blob(const char *blob, std::string &out_wgsl,
                std::string &out_refl_json) {
  if (!blob)
    return false;
  const char *sep = strchr(blob, '\x01');
  if (!sep)
    return false;
  out_wgsl.assign(blob, (size_t)(sep - blob));
  out_refl_json.assign(sep + 1);
  return true;
}

// WgslStageCompiler over the JS bridge.
bool compile_one(const char *src, const char *entry, SglShaderStage stage,
                 std::string &out_wgsl, std::string &out_refl_json,
                 char *err_buf, size_t err_buf_size) {
  int bridge_stage = stage == SGL_STAGE_VERTEX     ? SLANG_BRIDGE_STAGE_VS
                     : stage == SGL_STAGE_FRAGMENT ? SLANG_BRIDGE_STAGE_FS
                                                   : SLANG_BRIDGE_STAGE_CS;
  char *blob = lub_slang_compile_js(src, entry, bridge_stage);
  if (!blob) {
    // NULL is reserved for alloc failure inside the JS shim. Anything else
    // (slang-wasm not loaded included) comes back as a 0x02-prefixed error
    // payload — see the EM_JS contract.
    if (err_buf && err_buf_size) {
      snprintf(err_buf, err_buf_size, "slang(%s) compile: out of memory",
               entry);
    }
    return false;
  }
  // 0x02 leading byte signals a Slang diagnostic; the rest is the message.
  if (blob[0] == '\x02') {
    if (err_buf && err_buf_size) {
      snprintf(err_buf, err_buf_size, "slang(%s) %s", entry, blob + 1);
    }
    free(blob);
    return false;
  }
  bool ok = split_blob(blob, out_wgsl, out_refl_json);
  free(blob);
  if (!ok && err_buf && err_buf_size)
    snprintf(err_buf, err_buf_size, "slang(%s) returned malformed blob", entry);
  return ok;
}

} // anonymous namespace

// The page loads slang-wasm only where it compiles (the site's pages); a
// packed page has none and uses the shader cache alone.
// clang-format off
EM_JS(int, lub_slang_available_js, (void), {
  return typeof window !== 'undefined' &&
         typeof window.slangCompile === 'function';
});
// clang-format on

static bool have_compiler() { return lub_slang_available_js(); }

static bool compile_stage(ShaderTargetBackend target, SglShaderStage stage,
                          const char *src, CompiledStage *out, char *err_buf,
                          size_t err_buf_size) {
  (void)target;
  return wgsl_compile_stage(compile_one, src, stage, out, err_buf,
                            err_buf_size);
}

static bool join_stages(ShaderTargetBackend target,
                        const CompiledStage *const *stages, int count,
                        ShaderBlob *const *blobs, ShaderReflection *out_refl,
                        char *err_buf, size_t err_buf_size) {
  (void)target;
  return wgsl_join_stages(stages, count, blobs, out_refl, err_buf,
                          err_buf_size);
}
#elif defined(LUB_HAS_SLANG)
static bool have_compiler() { return true; }
#endif

#if defined(__EMSCRIPTEN__) || defined(LUB_HAS_SLANG)
static bool compile_stages(ShaderTargetBackend target, const char *const *srcs,
                           int count, ShaderBlob *const *blobs,
                           ShaderReflection *out_refl, char *err_buf,
                           size_t err_buf_size) {
#ifdef LUB_HAS_SLANG
  if (target == SHADER_TARGET_D3D12 && count == 2 && !is_tcs_stage(srcs[0]) &&
      !is_tcs_stage(srcs[1]))
    return compile_d3d12_graphics(srcs[0], srcs[1], blobs[0], blobs[1],
                                  out_refl, err_buf, err_buf_size);
#endif
  // Every edit of a shader leaves a stage behind
  if (g_stages.size() > 1000)
    g_stages.clear();
  const CompiledStage *stages[2];
  for (int i = 0; i < count; ++i) {
    stages[i] =
        stage_of(target, stage_at(count, i), srcs[i], err_buf, err_buf_size);
    if (!stages[i])
      return false;
  }
  return join_stages(target, stages, count, blobs, out_refl, err_buf,
                     err_buf_size);
}
#endif

extern "C" const char *shader_form(ShaderTargetBackend target) {
  return target == SHADER_TARGET_SDLGPU  ? "spirv"
         : target == SHADER_TARGET_WGSL  ? "wgsl"
         : target == SHADER_TARGET_METAL ? "msl"
         : target == SHADER_TARGET_D3D12 ? "hlsl"
                                         : nullptr;
}

// Entry points: shader cache first, then the compiler this player has. A
// cache directory that shader_cache.h writes to is written through.
extern "C" void shader_blob_free(ShaderBlob *b) {
  if (!b)
    return;
  if (b->spirv) {
    free(b->spirv);
    b->spirv = nullptr;
  }
  b->bytes = 0;
}

static bool cache_miss(const char *key, char *err_buf, size_t err_buf_size) {
  if (err_buf && err_buf_size)
    snprintf(err_buf, err_buf_size,
             "this player has no shader compiler and cache/shader/%s.lubshader "
             "is missing; export the game with `lub export` and have it use "
             "this shader when App.Exporting() is true",
             key);
  return false;
}

// The shader of these stages: a vertex and a fragment source, or a compute
// source.
static bool compile_shader(ShaderTargetBackend target, const char *const *srcs,
                           int count, ShaderBlob *const *blobs,
                           ShaderReflection *out_refl, char *err_buf,
                           size_t err_buf_size) {
  for (int i = 0; i < count; ++i)
    *blobs[i] = {};
  memset(out_refl, 0, sizeof(*out_refl));
  char key[SHADER_CACHE_KEY_CHARS];
  shader_cache_key(target, srcs, count, key);
  if (shader_cache_load(key, blobs, count, out_refl))
    return true;
#if defined(__EMSCRIPTEN__) || defined(LUB_HAS_SLANG)
  if (have_compiler()) {
    if (compile_stages(target, srcs, count, blobs, out_refl, err_buf,
                       err_buf_size)) {
      shader_cache_store(key, blobs, count, out_refl);
      return true;
    }
    for (int i = 0; i < count; ++i)
      shader_blob_free(blobs[i]);
    return false;
  }
#endif
  return cache_miss(key, err_buf, err_buf_size);
}

extern "C" bool shader_compile(const char *vs_src, const char *fs_src,
                               ShaderTargetBackend target, ShaderBlob *out_vs,
                               ShaderBlob *out_fs, ShaderReflection *out_refl,
                               char *err_buf, size_t err_buf_size) {
  const char *srcs[] = {vs_src, fs_src};
  ShaderBlob *blobs[] = {out_vs, out_fs};
  return compile_shader(target, srcs, 2, blobs, out_refl, err_buf,
                        err_buf_size);
}

extern "C" bool shader_compile_compute(const char *cs_src,
                                       ShaderTargetBackend target,
                                       ShaderBlob *out_cs,
                                       ShaderReflection *out_refl,
                                       char *err_buf, size_t err_buf_size) {
  return compile_shader(target, &cs_src, 1, &out_cs, out_refl, err_buf,
                        err_buf_size);
}
