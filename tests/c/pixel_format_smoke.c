// pixel_format smoke: the sizes of the pixels, and what a readback turns into.
// The rows of the source are longer than their pixels, like a GPU copy that
// aligns its rows, and the bytes between them must not show up in the result.
#include "pixel_format.h"

#include <stdio.h>
#include <string.h>

static int fail(const char *msg, int fmt) {
  fprintf(stderr, "pixel_format smoke FAILED: %s (format %d)\n", msg, fmt);
  return 1;
}

typedef struct Size {
  SglPixelFormat fmt;
  int bytes;
  int readback; // 0: a readback does not take it
} Size;

static const Size g_sizes[] = {
    {SGL_PF_RGBA8, 4, 4},    {SGL_PF_BGRA8, 4, 4},
    {SGL_PF_R8, 1, 1},       {SGL_PF_RG8, 2, 0},
    {SGL_PF_R16F, 2, 0},     {SGL_PF_RG16F, 4, 0},
    {SGL_PF_R32F, 4, 0},     {SGL_PF_RGBA16F, 8, 0},
    {SGL_PF_RGBA32F, 16, 0}, {SGL_PF_DEPTH16, 2, 0},
    {SGL_PF_DEPTH32F, 4, 0}, {SGL_PF_DEPTH24_STENCIL8, 4, 0},
};

int main(void) {
  for (size_t i = 0; i < sizeof(g_sizes) / sizeof(g_sizes[0]); ++i) {
    const Size *s = &g_sizes[i];
    if (pixel_format_bytes(s->fmt) != s->bytes)
      return fail("wrong size of a pixel", s->fmt);
    if (pixel_format_readback_bytes(s->fmt) != s->readback)
      return fail("wrong size of a pixel of a readback", s->fmt);
  }

  // 2 x 2 pixels, rows 12 bytes apart
  static const uint8_t src[24] = {1,  2,  3,  4,  5,  6,  7,  8,
                                  90, 91, 92, 93, 11, 12, 13, 14,
                                  15, 16, 17, 18, 94, 95, 96, 97};
  static const uint8_t rgba[16] = {1,  2,  3,  4,  5,  6,  7,  8,
                                   11, 12, 13, 14, 15, 16, 17, 18};
  static const uint8_t bgra[16] = {3,  2,  1,  4,  7,  6,  5,  8,
                                   13, 12, 11, 14, 17, 16, 15, 18};
  static const uint8_t gray[16] = {1,  1,  1,  255, 2,  2,  2,  255,
                                   11, 11, 11, 255, 12, 12, 12, 255};
  uint8_t dst[17];
  const struct {
    SglPixelFormat fmt;
    const uint8_t *want;
  } cases[] = {{SGL_PF_RGBA8, rgba}, {SGL_PF_BGRA8, bgra}, {SGL_PF_R8, gray}};
  for (int i = 0; i < 3; ++i) {
    memset(dst, 200, sizeof(dst));
    pixel_format_to_rgba8(cases[i].fmt, src, 12, 2, 2, dst);
    if (memcmp(dst, cases[i].want, 16) != 0)
      return fail("wrong pixels", cases[i].fmt);
    if (dst[16] != 200)
      return fail("wrote past the pixels", cases[i].fmt);
  }
  printf("pixel_format smoke OK\n");
  return 0;
}
