#include "tcs_c.h"

#include <inttypes.h>

void tcs_stop_text(TcsHeap *heap, int32_t place, const TcsString *text) {
  heap->place = place;
  tcs_stop(heap, "%s", text->bytes);
}

void tcs_stop_outside(TcsHeap *heap, int32_t place, int32_t at, int32_t count) {
  heap->place = place;
  tcs_stop(heap, "index %" PRId32 " is outside a list of %" PRId32, at, count);
}

void tcs_stop_divide(TcsHeap *heap, int32_t place, bool by_zero) {
  heap->place = place;
  tcs_stop(heap, "%s",
           by_zero ? "divided by zero" : "the lowest number divided by -1");
}

void *tcs_new_slowly(TcsHeap *heap, const TcsType *type, size_t size,
                     int32_t place) {
  heap->place = place;
  return tcs_take_slowly(heap, type, size);
}

TcsString *tcs_join(TcsHeap *heap, int32_t place, TcsString *const *pieces,
                    int32_t count) {
  uint64_t whole = 0;
  for (int32_t i = 0; i < count; i++)
    whole += (uint64_t)pieces[i]->count;
  heap->place = place;
  if (whole > INT32_MAX - 1)
    tcs_stop(heap, "a string of more than 2147483646 bytes");
  TcsString *joined = tcs_string_space(heap, (size_t)whole);
  char *to = joined->bytes;
  for (int32_t i = 0; i < count; i++) {
    memcpy(to, pieces[i]->bytes, (size_t)pieces[i]->count);
    to += pieces[i]->count;
  }
  return joined;
}
