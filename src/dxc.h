#pragma once
#include "shader.h"

#ifdef __cplusplus
extern "C" {
#endif

// The DXIL of one stage of HLSL, whose entry is vs_main, fs_main or cs_main.
// False with the reason in err_buf. The caller frees *out with
// shader_blob_free.
bool dxc_compile(const char *hlsl, SglShaderStage stage, ShaderBlob *out,
                 char *err_buf, size_t err_buf_size);

#ifdef __cplusplus
}
#endif
