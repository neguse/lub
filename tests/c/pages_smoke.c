// pages smoke: keeps states that differ little from each other, as App.Save
// does for the frames of a game, and checks that
// - each one reads back as it was given, whatever was freed or written over,
// - what is the same as before takes no memory again,
// - no memory is left when all are freed.
#include "pages.h"

#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define CHECK(condition)                                                       \
  do {                                                                         \
    if (!(condition)) {                                                        \
      fprintf(stderr, "pages smoke FAILED at %d: %s\n", __LINE__, #condition); \
      exit(1);                                                                 \
    }                                                                          \
  } while (0)

static uint32_t g_seed = 1;
static uint32_t next_random(uint32_t below) {
  g_seed = g_seed * 1664525u + 1013904223u;
  return (g_seed >> 8) % below;
}

static void check_same(const Pages *p, const uint8_t *want, size_t size) {
  // Of exactly the size, so that a sanitizer sees a byte too many
  uint8_t *got = (uint8_t *)malloc(size ? size : 1);
  CHECK(got && p->size == size);
  pages_read(p, got);
  CHECK(memcmp(got, want, size) == 0);
  free(got);
}

// Frames in a row, in each of which one byte changes
static void test_row(void) {
  enum { SIZE = 1000003, FRAMES = 100 };
  static uint8_t now[SIZE], were[FRAMES][SIZE];
  static Pages row[FRAMES];
  const size_t pointers = (SIZE + PAGE_BYTES - 1) / PAGE_BYTES * sizeof(void *);
  size_t held = 0;
  for (int i = 0; i < SIZE; ++i)
    now[i] = (uint8_t)next_random(256);
  for (int i = 0; i < FRAMES; ++i) {
    now[next_random(SIZE)]++;
    memcpy(were[i], now, SIZE);
    size_t before = held;
    CHECK(pages_set(&row[i], now, SIZE, i ? &row[i - 1] : NULL, &held));
    if (i == 0)
      CHECK(held >= SIZE && held < SIZE + SIZE / 50);
    else
      CHECK(held - before < PAGE_BYTES + 64 + pointers);
  }
  // The same bytes again take nothing at all
  size_t before = held;
  CHECK(pages_set(&row[7], were[7], SIZE, &row[7], &held));
  CHECK(held == before);
  // The oldest go first, and those behind them stay whole
  for (int i = 0; i < FRAMES; ++i) {
    check_same(&row[i], were[i], SIZE);
    before = held;
    pages_free(&row[i], &held);
    CHECK(held < before);
    if (i + 1 < FRAMES)
      check_same(&row[FRAMES - 1], were[FRAMES - 1], SIZE);
  }
  CHECK(held == 0);
}

// States of any size, each like any other or like none, in any order
static void test_churn(void) {
  enum { MOST = PAGE_BYTES * 5, KEPT = 12, STEPS = 40000 };
  static uint8_t now[MOST], were[KEPT][MOST];
  static size_t sizes[KEPT];
  static Pages kept[KEPT];
  size_t held = 0, size = MOST / 2;
  int empty = 0, whole = 0;
  for (int step = 0; step < STEPS; ++step) {
    for (uint32_t i = next_random(4); i > 0; --i)
      now[next_random(MOST)] = (uint8_t)next_random(256);
    if (next_random(8) == 0)
      size =
          next_random(3) ? next_random(MOST + 1) : next_random(6) * PAGE_BYTES;
    empty += size == 0;
    whole += size > 0 && size % PAGE_BYTES == 0;
    uint32_t at = next_random(KEPT), like = next_random(KEPT + 1);
    if (next_random(5) == 0) {
      pages_free(&kept[at], &held);
      CHECK(kept[at].size == 0);
      sizes[at] = 0;
    } else {
      CHECK(pages_set(&kept[at], now, size, like < KEPT ? &kept[like] : NULL,
                      &held));
      memcpy(were[at], now, size);
      sizes[at] = size;
    }
    size_t sum = 0;
    for (int i = 0; i < KEPT; ++i) {
      sum += sizes[i];
      if (i == (int)at || step % 50 == 0)
        check_same(&kept[i], were[i], sizes[i]);
    }
    // A header and a pointer for each page, and the pages themselves
    CHECK(held <= sum + (sum / PAGE_BYTES + KEPT) * 64);
  }
  CHECK(empty > 0 && whole > 0);
  for (int i = 0; i < KEPT; ++i)
    pages_free(&kept[i], &held);
  CHECK(held == 0);
}

int main(void) {
  test_row();
  test_churn();
  printf("pages smoke ok\n");
  return 0;
}
