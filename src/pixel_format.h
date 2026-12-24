#pragma once
#include "enums.h"
#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

// Bytes of a pixel of a texture.
int pixel_format_bytes(SglPixelFormat fmt);

// Bytes of a pixel that a readback copies out of a texture. 0 when
// pixel_format_to_rgba8 does not take the format.
int pixel_format_readback_bytes(SglPixelFormat fmt);

// Turns the pixels of a readback into tightly packed RGBA8: BGRA8 is reordered,
// and R8 becomes an opaque gray. The rows of src begin src_pitch bytes apart.
void pixel_format_to_rgba8(SglPixelFormat fmt, const uint8_t *src,
                           size_t src_pitch, int w, int h, uint8_t *dst);

#ifdef __cplusplus
}
#endif
