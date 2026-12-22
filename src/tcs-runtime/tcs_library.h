// The methods that src/tcs-system declares without writing them, as C
// functions. docs/tcs/design.md, chapter 6, says how a declaration becomes a
// name and a signature here.
//
// The program has checked what can be checked. So none of these stops, except
// for want of memory.
#ifndef TCS_LIBRARY_H
#define TCS_LIBRARY_H

#include "math/tcs_math.h"
#include "tcs.h"

#include <math.h>
#include <string.h>

#ifdef __cplusplus
extern "C" {
#endif

// ---- Math

static inline float TinySystem_Math_Abs_float(TcsHeap *heap, float x) {
  (void)heap;
  return fabsf(x);
}
static inline double TinySystem_Math_Abs_double(TcsHeap *heap, double x) {
  (void)heap;
  return fabs(x);
}

static inline int32_t TinySystem_Math_Min_int(TcsHeap *heap, int32_t a,
                                              int32_t b) {
  (void)heap;
  return a < b ? a : b;
}
static inline int64_t TinySystem_Math_Min_long(TcsHeap *heap, int64_t a,
                                               int64_t b) {
  (void)heap;
  return a < b ? a : b;
}
static inline int32_t TinySystem_Math_Max_int(TcsHeap *heap, int32_t a,
                                              int32_t b) {
  (void)heap;
  return a > b ? a : b;
}
static inline int64_t TinySystem_Math_Max_long(TcsHeap *heap, int64_t a,
                                               int64_t b) {
  (void)heap;
  return a > b ? a : b;
}

// NaN wins, and -0 is less than 0. The first comparison settles all but these.
static inline float TinySystem_Math_Min_float(TcsHeap *heap, float a, float b) {
  (void)heap;
  if (a < b)
    return a;
  if (b < a)
    return b;
  return a != a ? a : b != b ? b : signbit(a) ? a : b;
}
static inline double TinySystem_Math_Min_double(TcsHeap *heap, double a,
                                                double b) {
  (void)heap;
  if (a < b)
    return a;
  if (b < a)
    return b;
  return a != a ? a : b != b ? b : signbit(a) ? a : b;
}
static inline float TinySystem_Math_Max_float(TcsHeap *heap, float a, float b) {
  (void)heap;
  if (a > b)
    return a;
  if (b > a)
    return b;
  return a != a ? a : b != b ? b : signbit(a) ? b : a;
}
static inline double TinySystem_Math_Max_double(TcsHeap *heap, double a,
                                                double b) {
  (void)heap;
  if (a > b)
    return a;
  if (b > a)
    return b;
  return a != a ? a : b != b ? b : signbit(a) ? b : a;
}

static inline float TinySystem_Math_Sqrt_float(TcsHeap *heap, float x) {
  (void)heap;
  return sqrtf(x);
}
static inline double TinySystem_Math_Sqrt_double(TcsHeap *heap, double x) {
  (void)heap;
  return sqrt(x);
}
static inline float TinySystem_Math_Floor_float(TcsHeap *heap, float x) {
  (void)heap;
  return floorf(x);
}
static inline double TinySystem_Math_Floor_double(TcsHeap *heap, double x) {
  (void)heap;
  return floor(x);
}
static inline float TinySystem_Math_Ceiling_float(TcsHeap *heap, float x) {
  (void)heap;
  return ceilf(x);
}
static inline double TinySystem_Math_Ceiling_double(TcsHeap *heap, double x) {
  (void)heap;
  return ceil(x);
}
// To the nearest, and from the middle to the even one: the rounding that every
// machine starts with, and that nothing here changes.
static inline float TinySystem_Math_Round_float(TcsHeap *heap, float x) {
  (void)heap;
  return rintf(x);
}
static inline double TinySystem_Math_Round_double(TcsHeap *heap, double x) {
  (void)heap;
  return rint(x);
}

static inline float TinySystem_Math_Sin(TcsHeap *heap, float x) {
  (void)heap;
  return tcs_sinf(x);
}
static inline float TinySystem_Math_Cos(TcsHeap *heap, float x) {
  (void)heap;
  return tcs_cosf(x);
}
static inline float TinySystem_Math_Tan(TcsHeap *heap, float x) {
  (void)heap;
  return tcs_tanf(x);
}
static inline float TinySystem_Math_Atan2(TcsHeap *heap, float y, float x) {
  (void)heap;
  return tcs_atan2f(y, x);
}
static inline float TinySystem_Math_Pow(TcsHeap *heap, float x, float y) {
  (void)heap;
  return y == 2.0f ? x * x : tcs_powf(x, y);
}
static inline float TinySystem_Math_Exp(TcsHeap *heap, float x) {
  (void)heap;
  return tcs_expf(x);
}
static inline float TinySystem_Math_Log(TcsHeap *heap, float x) {
  (void)heap;
  return tcs_logf(x);
}

// ---- Bits

static inline int32_t TinySystem_Bits_OfFloat(TcsHeap *heap, float value) {
  (void)heap;
  int32_t bits;
  memcpy(&bits, &value, sizeof bits);
  return value != value ? 0x7FC00000 : bits;
}
static inline float TinySystem_Bits_ToFloat(TcsHeap *heap, int32_t bits) {
  (void)heap;
  float value;
  memcpy(&value, &bits, sizeof value);
  return value;
}
static inline int64_t TinySystem_Bits_OfDouble(TcsHeap *heap, double value) {
  (void)heap;
  int64_t bits;
  memcpy(&bits, &value, sizeof bits);
  return value != value ? 0x7FF8000000000000 : bits;
}
static inline double TinySystem_Bits_ToDouble(TcsHeap *heap, int64_t bits) {
  (void)heap;
  double value;
  memcpy(&value, &bits, sizeof value);
  return value;
}

// ---- Texts

static inline int32_t TinySystem_Texts_ByteCount(TcsHeap *heap,
                                                 TcsString *text) {
  (void)heap;
  return text->count;
}
static inline uint8_t TinySystem_Texts_Byte(TcsHeap *heap, TcsString *text,
                                            int32_t at) {
  (void)heap;
  return (uint8_t)text->bytes[at];
}
static inline bool TinySystem_Texts_StartsWith(TcsHeap *heap, TcsString *text,
                                               TcsString *part) {
  (void)heap;
  return part->count <= text->count &&
         memcmp(text->bytes, part->bytes, (size_t)part->count) == 0;
}
static inline bool TinySystem_Texts_EndsWith(TcsHeap *heap, TcsString *text,
                                             TcsString *part) {
  (void)heap;
  return part->count <= text->count &&
         memcmp(text->bytes + (text->count - part->count), part->bytes,
                (size_t)part->count) == 0;
}

int32_t TinySystem_Texts_Code(TcsHeap *heap, TcsString *text, int32_t at);
int32_t TinySystem_Texts_Find(TcsHeap *heap, TcsString *text, TcsString *part,
                              int32_t from);
int32_t TinySystem_Texts_FindLast(TcsHeap *heap, TcsString *text,
                                  TcsString *part);
bool TinySystem_Texts_Contains(TcsHeap *heap, TcsString *text, TcsString *part);

TcsList *TinySystem_Texts_Chars(TcsHeap *heap, const TcsType *type,
                                TcsString *text);
TcsList *TinySystem_Texts_Utf8(TcsHeap *heap, const TcsType *type,
                               TcsString *text);
TcsString *TinySystem_Texts_ToTextOrNull(TcsHeap *heap, TcsList *utf8);
TcsString *TinySystem_Texts_OfCode(TcsHeap *heap, int32_t code);

TcsString *TinySystem_Texts_Part(TcsHeap *heap, TcsString *text, int32_t from,
                                 int32_t count);
TcsString *TinySystem_Texts_Replaced(TcsHeap *heap, TcsString *text,
                                     TcsString *part, TcsString *other);
TcsString *TinySystem_Texts_Trim(TcsHeap *heap, TcsString *text);
TcsString *TinySystem_Texts_ToLowerAscii(TcsHeap *heap, TcsString *text);
TcsString *TinySystem_Texts_ToUpperAscii(TcsHeap *heap, TcsString *text);
TcsList *TinySystem_Texts_SplitBy(TcsHeap *heap, const TcsType *type,
                                  TcsString *text, TcsString *mark);
void TinySystem_Texts_Cut(TcsHeap *heap, void *into, TcsString *text,
                          TcsString *mark);
TcsString *TinySystem_Texts_Join(TcsHeap *heap, TcsList *parts,
                                 TcsString *between);

void TinySystem_Texts_ToIntOrNull(TcsHeap *heap, void *into, TcsString *text);
void TinySystem_Texts_ToLongOrNull(TcsHeap *heap, void *into, TcsString *text);
void TinySystem_Texts_ToFloatOrNull(TcsHeap *heap, void *into, TcsString *text);
void TinySystem_Texts_ToDoubleOrNull(TcsHeap *heap, void *into,
                                     TcsString *text);

// ---- What $"..." and Keys need

TcsString *TinyInside_Show_Int(TcsHeap *heap, int32_t value);
TcsString *TinyInside_Show_Long(TcsHeap *heap, int64_t value);
TcsString *TinyInside_Show_Float(TcsHeap *heap, float value);
TcsString *TinyInside_Show_Double(TcsHeap *heap, double value);
TcsString *TinyInside_Show_FloatFixed(TcsHeap *heap, float value,
                                      int32_t digits);
TcsString *TinyInside_Show_DoubleFixed(TcsHeap *heap, double value,
                                       int32_t digits);
TcsString *TinyInside_Show_LongDecimal(TcsHeap *heap, int64_t value,
                                       int32_t digits);
TcsString *TinyInside_Show_IntHex(TcsHeap *heap, int32_t value, int32_t digits);
TcsString *TinyInside_Show_LongHex(TcsHeap *heap, int64_t value,
                                   int32_t digits);

// The same on every machine and in every run: a saved state holds them.
int32_t TinyInside_Primitives_HashString(TcsHeap *heap, TcsString *value);
int32_t TinyInside_Primitives_HashObject(TcsHeap *heap, void *value);
int32_t TinyInside_Primitives_OrderString(TcsHeap *heap, TcsString *a,
                                          TcsString *b);

// ---- Console

void TinySystem_Console_WriteLine(TcsHeap *heap, TcsString *text);

#ifdef __cplusplus
}
#endif
#endif
