#include "spirv_layout.h"

static int count_textures(const ShaderReflection *r, SglShaderStage stage) {
  int n = 0;
  for (int i = 0; i < r->tex_count; ++i)
    if (r->texs[i].stage == stage)
      n++;
  return n;
}

static int count_storage_texs(const ShaderReflection *r, SglShaderStage stage,
                              bool readonly) {
  int n = 0;
  for (int i = 0; i < r->storage_tex_count; ++i)
    if (r->storage_texs[i].stage == stage &&
        r->storage_texs[i].readonly == readonly)
      n++;
  return n;
}

static int count_storage_bufs(const ShaderReflection *r, SglShaderStage stage,
                              bool readonly) {
  int n = 0;
  for (int i = 0; i < r->storage_buf_count; ++i)
    if (r->storage_bufs[i].stage == stage &&
        r->storage_bufs[i].readonly == readonly)
      n++;
  return n;
}

SpirvBinding spirv_binding(const ShaderReflection *r, SpirvResourceKind kind,
                           int index) {
  SpirvBinding none = {-1, -1};
  SglShaderStage stage;
  int slot;
  bool readonly = true;
  switch (kind) {
  case SPIRV_UNIFORM_BLOCK:
    if (index < 0 || index >= r->ub_count)
      return none;
    stage = r->ubs[index].stage;
    slot = r->ubs[index].slot;
    break;
  case SPIRV_TEXTURE:
    if (index < 0 || index >= r->tex_count)
      return none;
    stage = r->texs[index].stage;
    slot = r->texs[index].smp_slot;
    break;
  case SPIRV_STORAGE_BUF:
    if (index < 0 || index >= r->storage_buf_count)
      return none;
    stage = r->storage_bufs[index].stage;
    slot = r->storage_bufs[index].slot;
    readonly = r->storage_bufs[index].readonly;
    break;
  case SPIRV_STORAGE_TEX:
    if (index < 0 || index >= r->storage_tex_count)
      return none;
    stage = r->storage_texs[index].stage;
    slot = r->storage_texs[index].slot;
    readonly = r->storage_texs[index].readonly;
    break;
  default:
    return none;
  }

  bool compute = stage == SGL_STAGE_COMPUTE;
  bool fragment = stage == SGL_STAGE_FRAGMENT;
  int uniform_set = compute    ? SPIRV_SET_COMPUTE_UNIFORMS
                    : fragment ? SPIRV_SET_FRAGMENT_UNIFORMS
                               : SPIRV_SET_VERTEX_UNIFORMS;
  int read_set = compute    ? SPIRV_SET_COMPUTE_READ
                 : fragment ? SPIRV_SET_FRAGMENT_RESOURCES
                            : SPIRV_SET_VERTEX_RESOURCES;
  int n_tex = count_textures(r, stage);
  int n_ro_stex = count_storage_texs(r, stage, true);
  // Where writable resources start: at the head of its own set for compute,
  // after the read-only resources for graphics.
  int write_set = compute ? SPIRV_SET_COMPUTE_WRITE : read_set;
  int write_base =
      compute ? 0 : n_tex + n_ro_stex + count_storage_bufs(r, stage, true);

  switch (kind) {
  case SPIRV_UNIFORM_BLOCK:
    return (SpirvBinding){uniform_set, slot};
  case SPIRV_TEXTURE:
    return (SpirvBinding){read_set, slot};
  case SPIRV_STORAGE_TEX:
    if (readonly)
      return (SpirvBinding){read_set, n_tex + slot};
    return (SpirvBinding){write_set, write_base + slot};
  case SPIRV_STORAGE_BUF:
    if (readonly)
      return (SpirvBinding){read_set, n_tex + n_ro_stex + slot};
    return (SpirvBinding){
        write_set, write_base + count_storage_texs(r, stage, false) + slot};
  }
  return none;
}
