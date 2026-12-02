/* Implementation of tcs_sort.h */
#include "tcs_sort.h"

#include <string.h>

typedef struct TcsSort {
  TcsSortCompare compare;
  void *ctx;
  size_t es;
  unsigned char
      *held; /* pivot, the element being inserted, the DownHeap element */
  unsigned char *tmp; /* for tcs_sort_swap */
  int stop;
  int inconsistent;
} TcsSort;

/* After stopping, returns 0 without calling the comparison. With a comparison
 * that returns only 0, every loop ends after a finite number of iterations */
static int tcs_sort_cmp(TcsSort *s, const void *a, const void *b) {
  if (s->stop || s->inconsistent)
    return 0;
  return s->compare(s->ctx, a, b, &s->stop);
}

static void tcs_sort_swap(TcsSort *s, unsigned char *keys, ptrdiff_t i,
                          ptrdiff_t j) {
  size_t es = s->es;
  memcpy(s->tmp, keys + i * es, es);
  memcpy(keys + i * es, keys + j * es, es);
  memcpy(keys + j * es, s->tmp, es);
}

static void tcs_sort_swap_if_greater(TcsSort *s, unsigned char *keys,
                                     ptrdiff_t i, ptrdiff_t j) {
  if (tcs_sort_cmp(s, keys + i * s->es, keys + j * s->es) > 0)
    tcs_sort_swap(s, keys, i, j);
}

static void tcs_sort_insertion(TcsSort *s, unsigned char *keys, ptrdiff_t n) {
  size_t es = s->es;
  for (ptrdiff_t i = 0; i < n - 1; i++) {
    ptrdiff_t j = i;
    memcpy(s->held, keys + (i + 1) * es, es);
    while (j >= 0 && tcs_sort_cmp(s, s->held, keys + j * es) < 0) {
      memcpy(keys + (j + 1) * es, keys + j * es, es);
      j--;
    }
    memcpy(keys + (j + 1) * es, s->held, es);
  }
}

static void tcs_sort_down_heap(TcsSort *s, unsigned char *keys, ptrdiff_t i,
                               ptrdiff_t n) {
  size_t es = s->es;
  memcpy(s->held, keys + (i - 1) * es, es);
  while (i <= n >> 1) {
    ptrdiff_t child = 2 * i;
    if (child < n &&
        tcs_sort_cmp(s, keys + (child - 1) * es, keys + child * es) < 0)
      child++;
    if (!(tcs_sort_cmp(s, s->held, keys + (child - 1) * es) < 0))
      break;
    memcpy(keys + (i - 1) * es, keys + (child - 1) * es, es);
    i = child;
  }
  memcpy(keys + (i - 1) * es, s->held, es);
}

static void tcs_sort_heap(TcsSort *s, unsigned char *keys, ptrdiff_t n) {
  for (ptrdiff_t i = n >> 1; i >= 1; i--)
    tcs_sort_down_heap(s, keys, i, n);
  for (ptrdiff_t i = n; i > 1; i--) {
    tcs_sort_swap(s, keys, 0, i - 1);
    tcs_sort_down_heap(s, keys, 1, i - 1);
  }
}

static ptrdiff_t tcs_sort_partition(TcsSort *s, unsigned char *keys,
                                    ptrdiff_t n) {
  size_t es = s->es;
  ptrdiff_t hi = n - 1;
  ptrdiff_t middle = hi >> 1;
  ptrdiff_t left = 0;
  ptrdiff_t right = hi - 1;
  tcs_sort_swap_if_greater(s, keys, 0, middle);
  tcs_sort_swap_if_greater(s, keys, 0, hi);
  tcs_sort_swap_if_greater(s, keys, middle, hi);
  memcpy(s->held, keys + middle * es, es);
  tcs_sort_swap(s, keys, middle, hi - 1);
  while (left < right) {
    do {
      if (++left > hi) {
        s->inconsistent = 1;
        return 0;
      }
    } while (tcs_sort_cmp(s, keys + left * es, s->held) < 0);
    do {
      if (--right < 0) {
        s->inconsistent = 1;
        return 0;
      }
    } while (tcs_sort_cmp(s, s->held, keys + right * es) < 0);
    if (left >= right)
      break;
    tcs_sort_swap(s, keys, left, right);
  }
  if (left != hi - 1)
    tcs_sort_swap(s, keys, left, hi - 1);
  return left;
}

static void tcs_sort_intro(TcsSort *s, unsigned char *keys, ptrdiff_t n,
                           int depth) {
  while (n > 1 && !s->stop && !s->inconsistent) {
    if (n <= 16) {
      if (n == 2) {
        tcs_sort_swap_if_greater(s, keys, 0, 1);
      } else if (n == 3) {
        tcs_sort_swap_if_greater(s, keys, 0, 1);
        tcs_sort_swap_if_greater(s, keys, 0, 2);
        tcs_sort_swap_if_greater(s, keys, 1, 2);
      } else {
        tcs_sort_insertion(s, keys, n);
      }
      return;
    }
    if (depth == 0) {
      tcs_sort_heap(s, keys, n);
      return;
    }
    depth--;
    ptrdiff_t p = tcs_sort_partition(s, keys, n);
    if (s->inconsistent)
      return;
    tcs_sort_intro(s, keys + (p + 1) * s->es, n - p - 1, depth);
    n = p;
  }
}

TCS_SORT_API size_t tcs_sort_nans_to_front(float *values, size_t n) {
  size_t left = 0, i;
  for (i = 0; i < n; i++) {
    if (values[i] != values[i]) {
      float t = values[left];
      values[left] = values[i];
      values[i] = t;
      left++;
    }
  }
  return left;
}

TCS_SORT_API TcsSortStatus tcs_sort(void *keys, size_t n, size_t es,
                                    void *scratch, TcsSortCompare compare,
                                    void *ctx) {
  TcsSort s;
  int log2 = 0;
  if (n < 2)
    return TCS_SORT_OK;
  s.compare = compare;
  s.ctx = ctx;
  s.es = es;
  s.held = (unsigned char *)scratch;
  s.tmp = (unsigned char *)scratch + es;
  s.stop = 0;
  s.inconsistent = 0;
  for (size_t m = n; m > 1; m >>= 1)
    log2++;
  tcs_sort_intro(&s, (unsigned char *)keys, (ptrdiff_t)n, 2 * (log2 + 1));
  if (s.stop)
    return TCS_SORT_STOPPED;
  return s.inconsistent ? TCS_SORT_INCONSISTENT : TCS_SORT_OK;
}
