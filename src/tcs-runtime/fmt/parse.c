/* Text to numbers (tcs_fmt.h) */
#include "tcs_fmt.h"

#include <string.h>

static bool is_digit(char c) { return c >= '0' && c <= '9'; }

bool tcs_parse_long(const char *text, size_t length, int64_t low, int64_t high,
                    int64_t *out) {
  size_t i = 0;
  bool is_negative = length > 0 && text[0] == '-';
  if (length > 0 && (text[0] == '-' || text[0] == '+'))
    i++;
  if (i == length)
    return false;
  uint64_t most = is_negative ? 0 - (uint64_t)low : (uint64_t)high;
  uint64_t value = 0;
  for (; i < length; i++) {
    if (!is_digit(text[i]))
      return false;
    uint64_t digit = (uint64_t)(text[i] - '0');
    if (value > (most - digit) / 10)
      return false;
    value = value * 10 + digit;
  }
  *out = is_negative ? (int64_t)(0 - value) : (int64_t)value;
  return true;
}

/* ---- Reals

   The number is 0.digits * 10^point. Where to round a double depends on at most
   768 digits; `is_more` says that more came behind the ones kept here, and not
   all of them were 0. */

enum { KEPT = 800, MOST_BITS = 60 };

typedef struct Digits {
  unsigned char digit[KEPT]; /* neither the first nor the last is 0 */
  int32_t count;
  int32_t point;
  bool is_more;
} Digits;

static void trim(Digits *a) {
  while (a->count > 0 && a->digit[a->count - 1] == 0)
    a->count--;
  if (a->count == 0)
    a->point = 0;
}

/* a * 2^bits, from the last digit to the first */
static void double_by(Digits *a, int32_t bits) {
  unsigned char out[KEPT + 20]; /* 2^60 has 19 digits */
  int32_t at = (int32_t)sizeof out;
  uint64_t carry = 0;
  for (int32_t i = a->count - 1; i >= 0; i--) {
    carry += (uint64_t)a->digit[i] << bits;
    out[--at] = (unsigned char)(carry % 10);
    carry /= 10;
  }
  for (; carry > 0; carry /= 10)
    out[--at] = (unsigned char)(carry % 10);
  int32_t count = (int32_t)sizeof out - at;
  a->point += count - a->count;
  for (int32_t i = KEPT; i < count; i++)
    a->is_more = a->is_more || out[at + i] != 0;
  a->count = count < KEPT ? count : KEPT;
  memcpy(a->digit, out + at, (size_t)a->count);
  trim(a);
}

/* a / 2^bits, from the first digit to the last. It writes behind where it
   reads. */
static void halve_by(Digits *a, int32_t bits) {
  uint64_t rest = 0;
  int32_t from = 0, to = 0;
  while (from < a->count || rest != 0) {
    rest = rest * 10 + (from < a->count ? a->digit[from] : 0);
    unsigned char digit = (unsigned char)(rest >> bits);
    rest &= ((uint64_t)1 << bits) - 1;
    from++;
    if (to == 0 && digit == 0)
      a->point--;
    else if (to < KEPT)
      a->digit[to++] = digit;
    else
      a->is_more = a->is_more || digit != 0;
  }
  a->count = to;
  trim(a);
}

static void scale_by(Digits *a, int32_t bits) {
  for (; a->count > 0 && bits > 0; bits -= MOST_BITS)
    double_by(a, bits < MOST_BITS ? bits : MOST_BITS);
  for (; a->count > 0 && bits < 0; bits += MOST_BITS)
    halve_by(a, -bits < MOST_BITS ? -bits : MOST_BITS);
}

/* The nearest whole number, from the middle the even one */
static uint64_t rounded(const Digits *a) {
  uint64_t whole = 0;
  for (int32_t i = 0; i < a->point; i++)
    whole = whole * 10 + (i < a->count ? a->digit[i] : 0);
  if (a->point < 0 || a->point >= a->count)
    return whole;
  unsigned char next = a->digit[a->point];
  bool is_middle = next == 5 && a->count == a->point + 1 && !a->is_more;
  return whole + (is_middle ? whole & 1 : next >= 5);
}

/* What the kind of number looks like: the bits of the mantissa that are stored,
   and the largest exponent */
typedef struct Kind {
  int32_t mantissa_bits, most;
} Kind;
static const Kind float_kind = {23, 127}, double_kind = {52, 1023};

static uint64_t bits_of(Digits *a, Kind kind) {
  uint64_t infinity = (uint64_t)(2 * kind.most + 1) << kind.mantissa_bits;
  if (a->count == 0 || a->point < -400)
    return 0;
  if (a->point > 400)
    return infinity;
  /* Bring it into 1/2 <= a < 1. 8^n never overshoots 10^n. */
  int32_t exponent = 0;
  while (a->point > 0 || a->digit[0] < 5 || a->point < 0) {
    int32_t bits = a->point > 0   ? -3 * a->point
                   : a->point < 0 ? -3 * a->point
                                  : 1;
    bits = bits > MOST_BITS ? MOST_BITS : bits < -MOST_BITS ? -MOST_BITS : bits;
    scale_by(a, bits);
    exponent -= bits;
  }
  /* 2a is the mantissa, from 1 up to 2 */
  exponent--;
  int32_t least = 1 - kind.most;
  if (exponent < least) {
    scale_by(a, exponent - least);
    exponent = least;
  }
  scale_by(a, kind.mantissa_bits + 1);
  uint64_t mantissa = rounded(a), one = (uint64_t)1 << kind.mantissa_bits;
  if (mantissa == 2 * one) {
    mantissa = one;
    exponent++;
  }
  if (exponent > kind.most)
    return infinity;
  if (mantissa < one)
    return mantissa; /* too small for the leading 1 that is not stored */
  return ((uint64_t)(exponent + kind.most) << kind.mantissa_bits) +
         (mantissa - one);
}

/* The grammar: a sign or none, digits with at most one point among them, and an
   exponent or none. False for anything else. */
static bool read_digits(const char *text, size_t length, bool *is_negative,
                        Digits *a) {
  size_t i = 0;
  bool has_digit = false, has_point = false;
  int64_t point = 0;
  a->count = 0;
  a->is_more = false;
  *is_negative = length > 0 && text[0] == '-';
  if (length > 0 && (text[0] == '-' || text[0] == '+'))
    i++;
  for (; i < length; i++) {
    if (text[i] == '.' && !has_point) {
      has_point = true;
      continue;
    }
    if (!is_digit(text[i]))
      break;
    has_digit = true;
    if (a->count > 0 || text[i] != '0') {
      if (a->count < KEPT)
        a->digit[a->count++] = (unsigned char)(text[i] - '0');
      else
        a->is_more = a->is_more || text[i] != '0';
      point += !has_point;
    } else {
      point -= has_point;
    }
  }
  if (!has_digit)
    return false;
  if (i < length && (text[i] == 'e' || text[i] == 'E')) {
    i++;
    bool is_down = i < length && text[i] == '-';
    if (i < length && (text[i] == '-' || text[i] == '+'))
      i++;
    if (i == length)
      return false;
    int64_t exponent = 0;
    for (; i < length && is_digit(text[i]); i++)
      if (exponent < (int64_t)1 << 40)
        exponent = exponent * 10 + (text[i] - '0');
    point += is_down ? -exponent : exponent;
  }
  if (i != length)
    return false;
  a->point = (int32_t)(point > 1000 ? 1000 : point < -1000 ? -1000 : point);
  trim(a);
  return true;
}

/* A number of few digits is one whole number times or by a power of ten, both
   of which a double holds exactly, so the one operation rounds once. */
static bool is_short(const Digits *a, double *value) {
  static const double power[] = {1e0,  1e1,  1e2,  1e3,  1e4,  1e5,  1e6,  1e7,
                                 1e8,  1e9,  1e10, 1e11, 1e12, 1e13, 1e14, 1e15,
                                 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22};
  int32_t exponent = a->point - a->count;
  if (a->count > 15 || exponent < -22 || exponent > 22)
    return false;
  int64_t whole = 0;
  for (int32_t i = 0; i < a->count; i++)
    whole = whole * 10 + a->digit[i];
  *value = exponent < 0 ? (double)whole / power[-exponent]
                        : (double)whole * power[exponent];
  return true;
}

static bool is_name(const char *text, size_t length, const char *name) {
  return length == strlen(name) && memcmp(text, name, length) == 0;
}

/* What $"{x}" writes for a real without digits */
static bool read_name(const char *text, size_t length, double *out) {
  uint64_t bits;
  if (is_name(text, length, "NaN"))
    bits = 0x7FF8000000000000u;
  else if (is_name(text, length, "Infinity"))
    bits = 0x7FF0000000000000u;
  else if (is_name(text, length, "-Infinity"))
    bits = 0xFFF0000000000000u;
  else
    return false;
  memcpy(out, &bits, sizeof bits);
  return true;
}

bool tcs_parse_double(const char *text, size_t length, double *out) {
  Digits a;
  bool is_negative;
  if (!read_digits(text, length, &is_negative, &a))
    return read_name(text, length, out);
  if (!is_short(&a, out)) {
    uint64_t bits = bits_of(&a, double_kind);
    memcpy(out, &bits, sizeof bits);
  }
  if (is_negative)
    *out = -*out;
  return true;
}

bool tcs_parse_float(const char *text, size_t length, float *out) {
  Digits a;
  bool is_negative;
  double wide = 0;
  if (!read_digits(text, length, &is_negative, &a)) {
    if (!read_name(text, length, &wide))
      return false;
    *out = (float)wide;
    return true;
  }
  uint64_t wide_bits;
  bool is_done = is_short(&a, &wide);
  memcpy(&wide_bits, &wide, sizeof wide_bits);
  /* Rounding to a double and then to a float goes wrong only where the double
     lies in the middle of two floats. The smallest floats have other middles.
   */
  if (is_done && (wide == 0 || (wide >= 0x1p-126 && wide <= 0x1p127 &&
                                (wide_bits & 0x1FFFFFFFu) != 0x10000000u))) {
    *out = (float)wide;
  } else {
    uint32_t bits = (uint32_t)bits_of(&a, float_kind);
    memcpy(out, &bits, sizeof bits);
  }
  if (is_negative)
    *out = -*out;
  return true;
}
