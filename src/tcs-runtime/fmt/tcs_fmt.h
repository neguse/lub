/* Numbers to text and text to numbers, as .NET does it without any culture.
   Nothing here knows of the heap: the caller gives the room. */
#ifndef TCS_FMT_H
#define TCS_FMT_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

/* Room for the text of any number. The longest is "-1.2345678901234567E-300" */
#define TCS_NUMBER_MAX 32

/* Each writes the text without a NUL and returns its length.
   A real becomes the shortest text that reads back as the same number. */
size_t tcs_format_long(int64_t value, char out[TCS_NUMBER_MAX]);
size_t tcs_format_float(float value, char out[TCS_NUMBER_MAX]);
size_t tcs_format_double(double value, char out[TCS_NUMBER_MAX]);

/* {x:F2}: the exact value of the number, rounded to `places` digits behind the
   point. One that lies in the middle goes to the even digit.
   First comes the rounding, so that the length is known before the room is
   made. A float is its value as a double. */
typedef struct TcsFixed {
  char digits[800]; /* the exact value has at most 767 of them */
  int32_t count;    /* 0 for zero */
  int32_t point;    /* the value is 0.digits * 10^point */
  int32_t places;
  bool is_negative;
  const char *name; /* NaN and Infinity, which have no digits */
} TcsFixed;
void tcs_fix(TcsFixed *fixed, double value, int32_t places);
size_t tcs_fixed_length(const TcsFixed *fixed);
void tcs_fixed_write(const TcsFixed *fixed, char *out);

/* {n:D3}: at least `digits` digits, the sign not counted.
   {n:X2}: `bits` in base 16, at least `digits` digits. */
size_t tcs_decimal_length(int64_t value, int32_t digits);
void tcs_decimal_write(int64_t value, int32_t digits, char *out);
size_t tcs_hex_length(uint64_t bits, int32_t digits);
void tcs_hex_write(uint64_t bits, int32_t digits, char *out);

/* Reading. False when the text is anything but a number from its first byte to
   its last.
   A whole number is a sign, + or - or none, and digits. It has to lie between
   `low` and `high`.
   A real may have a point, with digits on at least one side of it, and an
   exponent. It becomes the nearest number, and Infinity when it is too large.
   NaN, Infinity and -Infinity are read as they are written. */
bool tcs_parse_long(const char *text, size_t length, int64_t low, int64_t high,
                    int64_t *out);
bool tcs_parse_float(const char *text, size_t length, float *out);
bool tcs_parse_double(const char *text, size_t length, double *out);

#endif
