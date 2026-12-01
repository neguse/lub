/* Alignment of an interpolation hole (tcs_fmt.h) */
#include "tcs_fmt.h"

#include "../utf8/tcs_utf8.h"

#include <string.h>

/* The spaces that pad text to |width| UTF-16 code units */
static size_t tcs_align_pad(const char *text, size_t length, int32_t width) {
  size_t want = width < 0 ? (size_t)(-(int64_t)width) : (size_t)width;
  size_t units = 0, at = 0;
  while (at < length && units < want) {
    uint32_t rune;
    at += tcs_utf8_decode((const unsigned char *)text + at, length - at, &rune);
    units += rune >= 0x10000 ? 2 : 1;
  }
  return units < want ? want - units : 0;
}

TCS_FMT_API int tcs_align_length(const char *text, size_t length, int32_t width,
                                 size_t *out) {
  size_t pad = tcs_align_pad(text, length, width);
  if (length > (size_t)INT32_MAX || pad > (size_t)INT32_MAX - length)
    return 0;
  *out = length + pad;
  return 1;
}

TCS_FMT_API void tcs_align_write(const char *text, size_t length, int32_t width,
                                 char *out) {
  size_t pad = tcs_align_pad(text, length, width);
  char *at = out;
  if (width > 0) {
    memset(at, ' ', pad);
    at += pad;
  }
  if (length != 0)
    memcpy(at, text, length);
  if (width < 0)
    memset(at + length, ' ', pad);
}
