// What the C that `tcs c` writes takes for granted beyond the heap: arithmetic
// that is the same on every machine, quick ways to new memory and into lists,
// and the stops, which stand aside so that the way past them stays short.
#ifndef TCS_C_H
#define TCS_C_H

#include "tcs_heap.h"
#include "tcs_library.h"

#include <math.h>

#if defined(__GNUC__) || defined(__clang__)
#define TCS_STOPS __attribute__((noreturn, cold, noinline))
#elif defined(_MSC_VER)
#define TCS_STOPS __declspec(noreturn)
#else
#define TCS_STOPS
#endif

#ifdef __cplusplus
extern "C" {
#endif

// ---- Stops. `place` is the number of the statement in TcsProgram.places.

TCS_STOPS void tcs_stop_text(TcsHeap *heap, int32_t place,
                             const TcsString *text);
TCS_STOPS void tcs_stop_outside(TcsHeap *heap, int32_t place, int32_t at,
                                int32_t count);
TCS_STOPS void tcs_stop_divide(TcsHeap *heap, int32_t place, bool by_zero);

// ---- New things

void *tcs_new_slowly(TcsHeap *heap, const TcsType *type, size_t size,
                     int32_t place);

static inline void *tcs_new(TcsHeap *heap, const TcsType *type, size_t size,
                            int32_t place) {
  size_t whole = (sizeof(TcsBlock) + size + 7) & ~(size_t)7;
  if (TCS_UNLIKELY(whole > (size_t)(heap->room_end - heap->room)))
    return tcs_new_slowly(heap, type, size, place);
  return tcs_take(heap, type, size);
}

static inline TcsList *tcs_new_list(TcsHeap *heap, const TcsType *type,
                                    int32_t place) {
  TcsList *list = (TcsList *)tcs_new(heap, type, sizeof(TcsList), place);
  list->count = 0;
  list->space = 0;
  list->items = NULL;
  return list;
}

// Room for one more item behind the last one.
static inline void tcs_room(TcsHeap *heap, TcsList *list, int32_t place) {
  if (TCS_UNLIKELY(list->count == list->space)) {
    heap->place = place;
    tcs_list_grow(heap, list, 1);
  }
}

static inline void tcs_room_for(TcsHeap *heap, TcsList *list, int32_t more,
                                int32_t place) {
  heap->place = place;
  tcs_list_grow(heap, list, more);
}

// How often a loop still runs that counts up to `end` and is in its body, as
// far as an int can say.
static inline int32_t tcs_rounds(int32_t index, int32_t end) {
  uint32_t rounds = index < end ? (uint32_t)end - (uint32_t)index : 1;
  return rounds < INT32_MAX ? (int32_t)rounds : INT32_MAX;
}

// All pieces, one behind the other.
TcsString *tcs_join(TcsHeap *heap, int32_t place, TcsString *const *pieces,
                    int32_t count);

// A string of the program itself: a TcsBlock, the count, the bytes.
#define TCS_CONSTANT_BLOCK {{NULL}, 0, TCS_CONSTANT}
#define TCS_CONSTANT_STRING(constant)                                          \
  ((TcsString *)(void *)((char *)(uintptr_t)&(constant) + sizeof(TcsBlock)))

static inline bool tcs_same_string(const TcsString *a, const TcsString *b) {
  return a == b || (a->count == b->count &&
                    memcmp(a->bytes, b->bytes, (size_t)a->count) == 0);
}

// ---- A Func of the program: what C calls, and behind it what the program
// calls, with the types of its own. The values that it keeps follow.

typedef struct TcsCode {
  TcsFunc head;
  void (*code)(void);
} TcsCode;

// ---- Whole numbers wrap around

static inline int32_t tcs_add_int(int32_t a, int32_t b) {
  return (int32_t)((uint32_t)a + (uint32_t)b);
}
static inline int32_t tcs_subtract_int(int32_t a, int32_t b) {
  return (int32_t)((uint32_t)a - (uint32_t)b);
}
static inline int32_t tcs_multiply_int(int32_t a, int32_t b) {
  return (int32_t)((uint32_t)a * (uint32_t)b);
}
static inline int32_t tcs_negate_int(int32_t a) {
  return (int32_t)(0u - (uint32_t)a);
}
static inline int64_t tcs_add_long(int64_t a, int64_t b) {
  return (int64_t)((uint64_t)a + (uint64_t)b);
}
static inline int64_t tcs_subtract_long(int64_t a, int64_t b) {
  return (int64_t)((uint64_t)a - (uint64_t)b);
}
static inline int64_t tcs_multiply_long(int64_t a, int64_t b) {
  return (int64_t)((uint64_t)a * (uint64_t)b);
}
static inline int64_t tcs_negate_long(int64_t a) {
  return (int64_t)(UINT64_C(0) - (uint64_t)a);
}

// Dividing by 0 is a bug, and so is what does not fit: the lowest number by -1.
static inline void tcs_can_divide_int(TcsHeap *heap, int32_t place, int32_t a,
                                      int32_t b) {
  if (TCS_UNLIKELY(b == 0 || (b == -1 && a == INT32_MIN)))
    tcs_stop_divide(heap, place, b == 0);
}
static inline void tcs_can_divide_long(TcsHeap *heap, int32_t place, int64_t a,
                                       int64_t b) {
  if (TCS_UNLIKELY(b == 0 || (b == -1 && a == INT64_MIN)))
    tcs_stop_divide(heap, place, b == 0);
}
static inline int32_t tcs_divide_int(TcsHeap *heap, int32_t place, int32_t a,
                                     int32_t b) {
  tcs_can_divide_int(heap, place, a, b);
  return a / b;
}
static inline int32_t tcs_remainder_int(TcsHeap *heap, int32_t place, int32_t a,
                                        int32_t b) {
  tcs_can_divide_int(heap, place, a, b);
  return a % b;
}
static inline int64_t tcs_divide_long(TcsHeap *heap, int32_t place, int64_t a,
                                      int64_t b) {
  tcs_can_divide_long(heap, place, a, b);
  return a / b;
}
static inline int64_t tcs_remainder_long(TcsHeap *heap, int32_t place,
                                         int64_t a, int64_t b) {
  tcs_can_divide_long(heap, place, a, b);
  return a % b;
}

// Only the low bits of the amount count.
static inline int32_t tcs_shift_left_int(int32_t a, int32_t by) {
  return (int32_t)((uint32_t)a << (by & 31));
}
static inline int32_t tcs_shift_right_int(int32_t a, int32_t by) {
  by &= 31;
  return a < 0 ? (int32_t)~(~(uint32_t)a >> by) : (int32_t)((uint32_t)a >> by);
}
static inline int32_t tcs_shift_right_unsigned_int(int32_t a, int32_t by) {
  return (int32_t)((uint32_t)a >> (by & 31));
}
static inline int64_t tcs_shift_left_long(int64_t a, int32_t by) {
  return (int64_t)((uint64_t)a << (by & 63));
}
static inline int64_t tcs_shift_right_long(int64_t a, int32_t by) {
  by &= 63;
  return a < 0 ? (int64_t)~(~(uint64_t)a >> by) : (int64_t)((uint64_t)a >> by);
}
static inline int64_t tcs_shift_right_unsigned_long(int64_t a, int32_t by) {
  return (int64_t)((uint64_t)a >> (by & 63));
}

// ---- <= and >= of real numbers. Where gcc 16 has seen both of them fail for
// two values, it takes the two to be equal, though one of them is not a number.
// It does not do so with these, which come to the same instructions.
#if defined(__GNUC__) && !defined(__clang__)
#define TCS_AT_MOST(a, b) __builtin_islessequal(a, b)
#define TCS_AT_LEAST(a, b) __builtin_isgreaterequal(a, b)
#else
#define TCS_AT_MOST(a, b) ((a) <= (b))
#define TCS_AT_LEAST(a, b) ((a) >= (b))
#endif

// ---- From real numbers to whole ones: towards 0, the nearest one that there
// is, and 0 for what is not a number. Of the values that C converts, only the
// lowest number itself goes the long way.

static inline int32_t tcs_double_to_int(double x) {
  if (TCS_LIKELY(fabs(x) < 2147483648.0))
    return (int32_t)x;
  return x > 0 ? INT32_MAX : x < 0 ? INT32_MIN : 0;
}
static inline int32_t tcs_float_to_int(float x) {
  if (TCS_LIKELY(fabsf(x) < 2147483648.0f))
    return (int32_t)x;
  return x > 0 ? INT32_MAX : x < 0 ? INT32_MIN : 0;
}
static inline int64_t tcs_double_to_long(double x) {
  if (TCS_LIKELY(fabs(x) < 9223372036854775808.0))
    return (int64_t)x;
  return x > 0 ? INT64_MAX : x < 0 ? INT64_MIN : 0;
}
static inline int64_t tcs_float_to_long(float x) {
  if (TCS_LIKELY(fabsf(x) < 9223372036854775808.0f))
    return (int64_t)x;
  return x > 0 ? INT64_MAX : x < 0 ? INT64_MIN : 0;
}
static inline uint8_t tcs_double_to_byte(double x) {
  int32_t whole = tcs_double_to_int(x);
  return (uint8_t)(whole < 0 ? 0 : whole > 255 ? 255 : whole);
}
static inline uint8_t tcs_float_to_byte(float x) {
  int32_t whole = tcs_float_to_int(x);
  return (uint8_t)(whole < 0 ? 0 : whole > 255 ? 255 : whole);
}

#ifdef __cplusplus
}
#endif
#endif
