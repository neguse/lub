/* string.Join (tcs_fmt.h) */
#include "tcs_fmt.h"

#include <string.h>

TCS_FMT_API int tcs_join_length(size_t seplen, size_t count, TcsJoinText text,
                                void *ctx, size_t *length) {
  char scratch[TCS_FORMAT_VALUE_MAX];
  const char *piece;
  size_t total = 0, i;
  for (i = 0; i < count; i++) {
    size_t n = text(ctx, i, scratch, &piece);
    if (i > 0) {
      if (seplen > (size_t)INT32_MAX - total)
        return 0;
      total += seplen;
    }
    if (n > (size_t)INT32_MAX - total)
      return 0;
    total += n;
  }
  *length = total;
  return 1;
}

TCS_FMT_API void tcs_join_write(const char *sep, size_t seplen, size_t count,
                                TcsJoinText text, void *ctx, char *out) {
  char scratch[TCS_FORMAT_VALUE_MAX];
  const char *piece;
  size_t at = 0, i;
  for (i = 0; i < count; i++) {
    size_t n = text(ctx, i, scratch, &piece);
    if (i > 0 && seplen != 0) {
      memcpy(out + at, sep, seplen);
      at += seplen;
    }
    if (n != 0) {
      memcpy(out + at, piece, n);
      at += n;
    }
  }
}

TCS_FMT_API size_t tcs_join_value_text(void *ctx, size_t index,
                                       char scratch[TCS_FORMAT_VALUE_MAX],
                                       const char **text) {
  const TcsJoinValues *values = ctx;
  size_t stride = values->kind == TCS_VALUE_BOOL ? 1 : 4;
  *text = scratch;
  return tcs_format_value(values->kind,
                          (const unsigned char *)values->data + index * stride,
                          scratch);
}
