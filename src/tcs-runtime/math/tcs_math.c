/* The members of TinyC# Math that are more than one transcendental function
   (tcs_math.h): the handling of NaN and -0, the argument checks, and the forms
   built on tcs_logf / tcs_powf. */
#include "tcs_math.h"

#include <math.h>

TCS_MATH_API int32_t tcs_math_min_i32(int32_t a, int32_t b) {
  return a < b ? a : b;
}

TCS_MATH_API int32_t tcs_math_max_i32(int32_t a, int32_t b) {
  return a > b ? a : b;
}

TCS_MATH_API float tcs_math_min_f32(float a, float b) {
  if (a != b)
    return a != a || a < b ? a : b;
  return signbit(a) ? a : b;
}

TCS_MATH_API float tcs_math_max_f32(float a, float b) {
  if (a != b)
    return a != a || a > b ? a : b;
  return signbit(b) ? a : b;
}

TCS_MATH_API bool tcs_math_clamp_i32(int32_t value, int32_t min, int32_t max,
                                     int32_t *result, TcsFault *fault) {
  if (min > max) {
    *fault = TCS_FAULT_CLAMP_MIN_GREATER_THAN_MAX;
    return false;
  }
  *result = value < min ? min : value > max ? max : value;
  return true;
}

TCS_MATH_API bool tcs_math_clamp_f32(float value, float min, float max,
                                     float *result, TcsFault *fault) {
  if (min > max) {
    *fault = TCS_FAULT_CLAMP_MIN_GREATER_THAN_MAX;
    return false;
  }
  *result = value < min ? min : value > max ? max : value;
  return true;
}

TCS_MATH_API bool tcs_math_abs_i32(int32_t x, int32_t *result,
                                   TcsFault *fault) {
  if (x == INT32_MIN) {
    *fault = TCS_FAULT_ARITHMETIC_OVERFLOW;
    return false;
  }
  *result = x < 0 ? -x : x;
  return true;
}

TCS_MATH_API int32_t tcs_math_sign_i32(int32_t x) { return (x > 0) - (x < 0); }

TCS_MATH_API bool tcs_math_sign_f32(float x, int32_t *result, TcsFault *fault) {
  if (x != x) {
    *fault = TCS_FAULT_SIGN_OF_NAN;
    return false;
  }
  *result = (x > 0) - (x < 0);
  return true;
}

/* Rounds x * 10^digits to an integer with midpoints to even, in double as
   .NET's MathF.Round(float, int) does, and divides it back. With 46 or more
   digits the rounding step is narrower than half of the smallest float spacing
   2^-149, so no float changes */
static float tcs_math_round_scaled(float x, int32_t digits) {
  double scale = 1.0;
  double scaled, fl, diff, rounded;
  int32_t i;
  if (digits > 45)
    return x;
  for (i = 0; i < digits; i++)
    scale *= 10.0;
  scaled = (double)x * scale;
  fl = floor(scaled);
  diff = scaled - fl;
  if (diff > 0.5)
    rounded = fl + 1.0;
  else if (diff < 0.5)
    rounded = fl;
  else if (fmod(fl, 2.0) == 0.0)
    rounded = fl;
  else
    rounded = fl + 1.0;
  rounded = copysign(rounded, (double)x);
  return (float)(rounded / scale);
}

TCS_MATH_API float tcs_math_round(float x) {
  return tcs_math_round_scaled(x, 0);
}

TCS_MATH_API bool tcs_math_round_digits(float x, int32_t digits, float *result,
                                        TcsFault *fault) {
  if (digits < 0) {
    *fault = TCS_FAULT_ROUNDING_DIGITS;
    return false;
  }
  *result = tcs_math_round_scaled(x, digits);
  return true;
}

TCS_MATH_API float tcs_math_log(float x, float base) {
  /* The special values of MathF.Log(x, base), which logf(x) / logf(base) does
     not produce */
  if (base == 1.0f || (x != 1.0f && (base == 0.0f || base == INFINITY)))
    return NAN;
  if (base == 2.0f)
    return tcs_log2f(x);
  if (base == 10.0f)
    return tcs_log10f(x);
  return tcs_logf(x) / tcs_logf(base);
}

TCS_MATH_API float tcs_math_pow(float x, float y) {
  return y == 2.0f ? x * x : tcs_powf(x, y);
}
