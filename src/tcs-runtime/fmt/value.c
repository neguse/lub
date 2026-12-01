/* int, uint and bool to string, and a value by its kind (tcs_fmt.h) */
#include "tcs_fmt.h"

#include <string.h>

TCS_FMT_API size_t tcs_format_u32(uint32_t value,
                                  char out[TCS_FORMAT_U32_MAX]) {
  char digits[TCS_FORMAT_U32_MAX];
  size_t n = 0, i;
  do {
    digits[n++] = (char)('0' + value % 10u);
    value /= 10u;
  } while (value != 0);
  for (i = 0; i < n; i++)
    out[i] = digits[n - 1 - i];
  return n;
}

TCS_FMT_API size_t tcs_format_i32(int32_t value, char out[TCS_FORMAT_I32_MAX]) {
  if (value >= 0)
    return tcs_format_u32((uint32_t)value, out);
  out[0] = '-';
  /* The magnitude as unsigned, so that INT32_MIN does not overflow */
  return 1 + tcs_format_u32(0u - (uint32_t)value, out + 1);
}

TCS_FMT_API size_t tcs_format_bool(int value, char out[TCS_FORMAT_BOOL_MAX]) {
  size_t n = value ? 4 : 5;
  memcpy(out, value ? "True" : "False", n);
  return n;
}

TCS_FMT_API size_t tcs_format_value(int kind, const void *value,
                                    char out[TCS_FORMAT_VALUE_MAX]) {
  switch (kind) {
  case TCS_VALUE_I32: {
    int32_t i;
    memcpy(&i, value, sizeof i);
    return tcs_format_i32(i, out);
  }
  case TCS_VALUE_F32: {
    float f;
    memcpy(&f, value, sizeof f);
    return tcs_format_f32(f, out);
  }
  case TCS_VALUE_CHAR: {
    int32_t c;
    memcpy(&c, value, sizeof c);
    out[0] = (char)(unsigned char)c;
    return 1;
  }
  default:
    return tcs_format_bool(*(const unsigned char *)value, out);
  }
}
