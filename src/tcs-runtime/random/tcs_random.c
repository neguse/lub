/* TinySystem.Random (tcs_random.h) */
#include "tcs_random.h"

#include <time.h>

static uint64_t tcs_random_rotl(uint64_t x, int n) {
  return (x << n) | (x >> (64 - n));
}

static uint64_t tcs_random_step(uint64_t *s) {
  uint64_t s0 = s[0];
  uint64_t s1 = s[1];
  uint64_t s2 = s[2] ^ s0;
  uint64_t s3 = s[3] ^ s1;
  uint64_t result = tcs_random_rotl(s1 * 5, 7) * 9;
  s[0] = s0 ^ s3;
  s[1] = s1 ^ s2;
  s[2] = s2 ^ (s1 << 17);
  s[3] = tcs_random_rotl(s3, 45);
  return result;
}

/* The state is { seed, 0xff, 0, 0 }, and the first 16 values are discarded */
TCS_RANDOM_API void tcs_random_seed(uint64_t s[TCS_RANDOM_WORDS],
                                    uint32_t seed) {
  int i;
  s[0] = seed;
  s[1] = 0xff;
  s[2] = 0;
  s[3] = 0;
  for (i = 0; i < 16; i++)
    tcs_random_step(s);
}

TCS_RANDOM_API uint32_t tcs_random_auto_seed(void) {
  static uint32_t counter;
  counter++;
  return (uint32_t)time(NULL) ^ (uint32_t)(uintptr_t)&counter ^
         (counter * UINT32_C(0x9E3779B1));
}

/* From the upper 24 bits */
TCS_RANDOM_API float tcs_random_float(uint64_t s[TCS_RANDOM_WORDS]) {
  uint64_t x = tcs_random_step(s);
  return (float)(x >> 40) * (0.5f / (float)(1 << 23));
}

/* A value in [0, n] from the 32 bits ran: masks to the smallest 2^k - 1 that
   covers n and draws again until it fits (no bias) */
static uint32_t tcs_random_project(uint64_t *s, uint32_t ran, uint32_t n) {
  uint32_t lim = n;
  int sh;
  for (sh = 1; (lim & (lim + 1)) != 0; sh *= 2)
    lim |= (lim >> sh);
  while ((ran &= lim) > n)
    ran = (uint32_t)tcs_random_step(s);
  return ran;
}

TCS_RANDOM_API int tcs_random_range(uint64_t s[TCS_RANDOM_WORDS], int32_t min,
                                    int32_t max, int32_t *out) {
  uint32_t p;
  if (min > max)
    return 0;
  p = tcs_random_project(s, (uint32_t)tcs_random_step(s),
                         (uint32_t)max - (uint32_t)min);
  *out = (int32_t)(p + (uint32_t)min);
  return 1;
}

TCS_RANDOM_API int tcs_random_next(uint64_t s[TCS_RANDOM_WORDS], int32_t min,
                                   int32_t max, int32_t *out) {
  /* max == min is the range [min, min]. For max < min, max goes as the upper
     end unchanged, which is empty (max - 1 overflows when max is INT32_MIN) */
  return tcs_random_range(s, min, max > min ? max - 1 : max, out);
}
