#include "pixel_format.h"
#include <string.h>

int pixel_format_bytes(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_R8:
    return 1;
  case SGL_PF_RG8:
  case SGL_PF_R16F:
  case SGL_PF_DEPTH16:
    return 2;
  case SGL_PF_RGBA16F:
    return 8;
  case SGL_PF_RGBA32F:
    return 16;
  case SGL_PF_RGBA8:
  case SGL_PF_BGRA8:
  case SGL_PF_RG16F:
  case SGL_PF_R32F:
  case SGL_PF_DEPTH24_STENCIL8:
  case SGL_PF_DEPTH32F:
  default:
    return 4;
  }
}

int pixel_format_readback_bytes(SglPixelFormat fmt) {
  switch (fmt) {
  case SGL_PF_RGBA8:
  case SGL_PF_BGRA8:
  case SGL_PF_R8:
    return pixel_format_bytes(fmt);
  default:
    return 0;
  }
}

void pixel_format_to_rgba8(SglPixelFormat fmt, const uint8_t *src,
                           size_t src_pitch, int w, int h, uint8_t *dst) {
  size_t row = (size_t)w * 4;
  for (int y = 0; y < h; ++y, src += src_pitch, dst += row) {
    switch (fmt) {
    case SGL_PF_RGBA8:
      memcpy(dst, src, row);
      break;
    case SGL_PF_BGRA8:
      for (size_t i = 0; i < row; i += 4) {
        dst[i + 0] = src[i + 2];
        dst[i + 1] = src[i + 1];
        dst[i + 2] = src[i + 0];
        dst[i + 3] = src[i + 3];
      }
      break;
    case SGL_PF_R8:
      for (int x = 0; x < w; ++x) {
        dst[x * 4 + 0] = dst[x * 4 + 1] = dst[x * 4 + 2] = src[x];
        dst[x * 4 + 3] = 255;
      }
      break;
    default:
      break;
    }
  }
}
