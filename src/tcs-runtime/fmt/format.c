/* Numbers to text (tcs_fmt.h) */
#include "pow10.h"
#include "tcs_fmt.h"

#include <string.h>

/* ---- The shortest digits

   Schubfach, by Raffaello Giulietti ("The Schubfach way to render doubles").
   c * 2^q is the number. Everything from half way to its lower neighbour up to
   half way to its upper one reads back as the same number, with the two ends
   when c is even. Of the decimals in there with the fewest digits it takes the
   one nearest to the number. */

typedef struct Decimal {
  uint64_t digits; /* the value is digits * 10^exponent */
  int32_t exponent;
} Decimal;

static uint64_t multiply(uint64_t a, uint64_t b, uint64_t *high) {
#ifdef __SIZEOF_INT128__
  unsigned __int128 product = (unsigned __int128)a * b;
  *high = (uint64_t)(product >> 64);
  return (uint64_t)product;
#else
  uint64_t al = (uint32_t)a, ah = a >> 32, bl = (uint32_t)b, bh = b >> 32;
  uint64_t ll = al * bl, lh = al * bh, hl = ah * bl;
  uint64_t middle = (ll >> 32) + (uint32_t)lh + (uint32_t)hl;
  *high = ah * bh + (lh >> 32) + (hl >> 32) + (middle >> 32);
  return (middle << 32) | (uint32_t)ll;
#endif
}

/* power * x / 2^128, with the lowest bit set when something was cut off */
static uint64_t scale(const uint64_t power[2], uint64_t x) {
  uint64_t low_high, high_high;
  multiply(power[1], x, &low_high);
  uint64_t high_low = multiply(power[0], x, &high_high);
  uint64_t middle = high_low + low_high;
  high_high += middle < high_low;
  return high_high | (middle > 1);
}

static Decimal shortest(uint64_t c, int32_t q, bool lower_is_closer) {
  bool is_open = (c & 1) != 0;
  /* floor(log10(2^q)), and floor(log10(3/4 * 2^q)) where the lower neighbour is
     only half as far away */
  int32_t k = (q * 1262611 - (lower_is_closer ? 524031 : 0)) >> 22;
  int32_t shift = q + ((-k * 1741647) >> 19) + 1;
  const uint64_t *power = tcs_pow10[-k - TCS_POW10_FIRST];
  /* All in quarters */
  uint64_t lower =
      scale(power, (4 * c - 2 + lower_is_closer) << shift) + is_open;
  uint64_t middle = scale(power, (4 * c) << shift);
  uint64_t upper = scale(power, (4 * c + 2) << shift) - is_open;
  uint64_t s = middle / 4;
  if (s >= 10) {
    uint64_t t = s / 10;
    bool below = lower <= 40 * t, above = 40 * t + 40 <= upper;
    if (below != above)
      return (Decimal){t + above, k + 1};
  }
  bool below = lower <= 4 * s, above = 4 * s + 4 <= upper;
  if (below != above)
    return (Decimal){s + above, k};
  uint64_t half = 4 * s + 2;
  return (Decimal){s + (middle > half || (middle == half && (s & 1) != 0)), k};
}

/* ---- Writing */

static size_t write_digits(uint64_t value, char out[20]) {
  char reversed[20];
  size_t count = 0;
  do {
    reversed[count++] = (char)('0' + value % 10);
    value /= 10;
  } while (value != 0);
  for (size_t i = 0; i < count; i++)
    out[i] = reversed[count - 1 - i];
  return count;
}

static uint64_t magnitude(int64_t value) {
  return value < 0 ? 0 - (uint64_t)value : (uint64_t)value;
}

size_t tcs_format_long(int64_t value, char out[TCS_NUMBER_MAX]) {
  out[0] = '-';
  return (value < 0) + write_digits(magnitude(value), out + (value < 0));
}

/* .NET writes a real without an exponent from 0.0001 on, up to as many digits
   before the point as always read back: 9 for a float, 17 for a double. */
static size_t write_real(bool is_negative, uint64_t c, int32_t q,
                         bool lower_is_closer, int32_t most, char *out) {
  char digits[20];
  size_t n = 0;
  if (is_negative)
    out[n++] = '-';
  if (c == 0) {
    out[n++] = '0';
    return n;
  }
  Decimal decimal = shortest(c, q, lower_is_closer);
  int32_t count = (int32_t)write_digits(decimal.digits, digits);
  int32_t point = decimal.exponent + count; /* 0.digits * 10^point */
  while (digits[count - 1] == '0')
    count--;
  if (point > most || point < -3) {
    int32_t exponent = point - 1;
    out[n++] = digits[0];
    if (count > 1) {
      out[n++] = '.';
      memcpy(out + n, digits + 1, (size_t)count - 1);
      n += (size_t)count - 1;
    }
    out[n++] = 'E';
    out[n++] = exponent < 0 ? '-' : '+';
    exponent = exponent < 0 ? -exponent : exponent;
    if (exponent < 10)
      out[n++] = '0';
    return n + write_digits((uint64_t)exponent, out + n);
  }
  if (point <= 0) {
    out[n++] = '0';
    out[n++] = '.';
    memset(out + n, '0', (size_t)-point);
    n += (size_t)-point;
    memcpy(out + n, digits, (size_t)count);
    return n + (size_t)count;
  }
  for (int32_t i = 0; i < point || i < count; i++) {
    if (i == point)
      out[n++] = '.';
    out[n++] = i < count ? digits[i] : '0';
  }
  return n;
}

static size_t write_name(const char *name, bool is_negative, char *out) {
  size_t length = strlen(name);
  out[0] = '-';
  memcpy(out + is_negative, name, length);
  return is_negative + length;
}

size_t tcs_format_float(float value, char out[TCS_NUMBER_MAX]) {
  uint32_t bits;
  memcpy(&bits, &value, sizeof bits);
  uint32_t mantissa = bits & 0x7FFFFFu, exponent = (bits >> 23) & 0xFFu;
  bool is_negative = bits >> 31 != 0;
  if (exponent == 0xFFu)
    return mantissa != 0 ? write_name("NaN", false, out)
                         : write_name("Infinity", is_negative, out);
  if (exponent == 0)
    return write_real(is_negative, mantissa, -149, false, 9, out);
  return write_real(is_negative, mantissa | 0x800000u, (int32_t)exponent - 150,
                    mantissa == 0 && exponent > 1, 9, out);
}

size_t tcs_format_double(double value, char out[TCS_NUMBER_MAX]) {
  uint64_t bits;
  memcpy(&bits, &value, sizeof bits);
  uint64_t mantissa = bits & 0xFFFFFFFFFFFFFu;
  int32_t exponent = (int32_t)(bits >> 52 & 0x7FFu);
  bool is_negative = bits >> 63 != 0;
  if (exponent == 0x7FF)
    return mantissa != 0 ? write_name("NaN", false, out)
                         : write_name("Infinity", is_negative, out);
  if (exponent == 0)
    return write_real(is_negative, mantissa, -1074, false, 17, out);
  return write_real(is_negative, mantissa | (uint64_t)1 << 52, exponent - 1075,
                    mantissa == 0 && exponent > 1, 17, out);
}

/* ---- F */

/* A whole number of any size, the lowest 32 bits first. The largest here is
   2^53 * 5^1074, which has 2547 bits. */
typedef struct Large {
  uint32_t part[80];
  int32_t count;
} Large;

static void multiply_large(Large *large, uint32_t by) {
  uint64_t carry = 0;
  for (int32_t i = 0; i < large->count; i++) {
    carry += (uint64_t)large->part[i] * by;
    large->part[i] = (uint32_t)carry;
    carry >>= 32;
  }
  if (carry != 0)
    large->part[large->count++] = (uint32_t)carry;
}

static uint32_t divide_large(Large *large, uint32_t by) {
  uint64_t rest = 0;
  for (int32_t i = large->count - 1; i >= 0; i--) {
    rest = rest << 32 | large->part[i];
    large->part[i] = (uint32_t)(rest / by);
    rest %= by;
  }
  while (large->count > 0 && large->part[large->count - 1] == 0)
    large->count--;
  return (uint32_t)rest;
}

/* The digits of mantissa * 2^exponent, up to the last one that is not 0 */
static void exact_digits(TcsFixed *fixed, uint64_t mantissa, int32_t exponent) {
  Large large = {{(uint32_t)mantissa, (uint32_t)(mantissa >> 32)}, 2};
  /* m * 2^-n is m * 5^n * 10^-n */
  int32_t left = exponent < 0 ? -exponent : exponent;
  uint32_t base = exponent < 0 ? 5 : 2;
  uint32_t whole = exponent < 0 ? 1220703125u /* 5^13 */ : 8192u /* 2^13 */;
  for (; left >= 13; left -= 13)
    multiply_large(&large, whole);
  for (; left > 0; left--)
    multiply_large(&large, base);
  while (large.count > 0 && large.part[large.count - 1] == 0)
    large.count--;
  char reversed[sizeof fixed->digits];
  int32_t count = 0;
  while (large.count > 0) {
    uint32_t nine = divide_large(&large, 1000000000u);
    for (int32_t i = 0; i < 9; i++, nine /= 10)
      reversed[count++] = (char)('0' + nine % 10);
  }
  while (reversed[count - 1] == '0')
    count--;
  fixed->count = count;
  fixed->point = count + (exponent < 0 ? exponent : 0);
  for (int32_t i = 0; i < count; i++)
    fixed->digits[i] = reversed[count - 1 - i];
  /* The rounding asks whether anything stands behind a digit. */
  while (fixed->digits[fixed->count - 1] == '0')
    fixed->count--;
}

void tcs_fix(TcsFixed *fixed, double value, int32_t places) {
  uint64_t bits;
  memcpy(&bits, &value, sizeof bits);
  uint64_t mantissa = bits & 0xFFFFFFFFFFFFFu;
  int32_t exponent = (int32_t)(bits >> 52 & 0x7FFu);
  fixed->count = 0;
  fixed->point = 0;
  fixed->places = places;
  fixed->is_negative = bits >> 63 != 0;
  fixed->name = NULL;
  if (exponent == 0x7FF) {
    fixed->name = mantissa != 0 ? "NaN" : "Infinity";
    fixed->is_negative = fixed->is_negative && mantissa == 0;
    return;
  }
  if (exponent == 0 && mantissa == 0)
    return;
  if (exponent == 0)
    exact_digits(fixed, mantissa, -1074);
  else
    exact_digits(fixed, mantissa | (uint64_t)1 << 52, exponent - 1075);

  /* How many of the digits stay */
  int64_t stay = (int64_t)fixed->point + places;
  if (stay >= fixed->count)
    return;
  if (stay < 0) {
    fixed->count = 0;
    return;
  }
  bool is_odd = stay > 0 && (fixed->digits[stay - 1] - '0') % 2 != 0;
  bool goes_up =
      fixed->digits[stay] > '5' ||
      (fixed->digits[stay] == '5' && (fixed->count > stay + 1 || is_odd));
  fixed->count = (int32_t)stay;
  if (!goes_up)
    return;
  while (fixed->count > 0 && fixed->digits[fixed->count - 1] == '9')
    fixed->count--;
  if (fixed->count == 0) {
    fixed->digits[fixed->count++] = '1';
    fixed->point++;
  } else {
    fixed->digits[fixed->count - 1]++;
  }
}

/* How many digits stand before the point: at least the 0 */
static int32_t before_point(const TcsFixed *fixed) {
  return fixed->count > 0 && fixed->point > 0 ? fixed->point : 1;
}

size_t tcs_fixed_length(const TcsFixed *fixed) {
  if (fixed->name)
    return fixed->is_negative + strlen(fixed->name);
  return fixed->is_negative + (size_t)before_point(fixed) +
         (fixed->places > 0 ? (size_t)fixed->places + 1 : 0);
}

void tcs_fixed_write(const TcsFixed *fixed, char *out) {
  if (fixed->name) {
    write_name(fixed->name, fixed->is_negative, out);
    return;
  }
  if (fixed->is_negative)
    *out++ = '-';
  int32_t before = before_point(fixed);
  /* The digit in front of the point has the number point - 1 */
  int32_t at = fixed->count > 0 ? fixed->point - before : 0;
  for (int64_t i = 0; i < (int64_t)before + fixed->places; i++, at++) {
    if (i == before)
      *out++ = '.';
    *out++ = at >= 0 && at < fixed->count ? fixed->digits[at] : '0';
  }
}

/* ---- D and X */

size_t tcs_decimal_length(int64_t value, int32_t digits) {
  char text[20];
  size_t count = write_digits(magnitude(value), text);
  return (value < 0) + (count < (size_t)digits ? (size_t)digits : count);
}

void tcs_decimal_write(int64_t value, int32_t digits, char *out) {
  char text[20];
  size_t count = write_digits(magnitude(value), text);
  size_t zeros = count < (size_t)digits ? (size_t)digits - count : 0;
  if (value < 0)
    *out++ = '-';
  memset(out, '0', zeros);
  memcpy(out + zeros, text, count);
}

size_t tcs_hex_length(uint64_t bits, int32_t digits) {
  size_t count = 1;
  while (count < 16 && bits >> (4 * count) != 0)
    count++;
  return count < (size_t)digits ? (size_t)digits : count;
}

void tcs_hex_write(uint64_t bits, int32_t digits, char *out) {
  for (size_t i = tcs_hex_length(bits, digits); i-- > 0; bits >>= 4)
    out[i] = "0123456789ABCDEF"[bits & 15];
}
