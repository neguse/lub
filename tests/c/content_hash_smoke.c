// The hash of contents (src/content_hash.c): contents that differ in one bit or
// in their length have different ones, and where they lie does not matter.
#include "content_hash.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define MOST 40 // Bytes: 5 words, and every length that ends within one
#define ALL ((MOST + 1) * (MOST * 4 + 1))

static int compare(const void *a, const void *b) {
  uint64_t x = *(const uint64_t *)a, y = *(const uint64_t *)b;
  return (x > y) - (x < y);
}

int main(void) {
  static uint64_t hashes[ALL];
  int count = 0, failures = 0;
  for (size_t size = 0; size <= MOST; size++) {
    // Zeros only, and then with each one bit set
    for (size_t bit = 0; bit <= size * 8; bit++) {
      uint8_t bytes[MOST + 1] = {0};
      if (bit)
        bytes[(bit - 1) / 8] = (uint8_t)(1u << ((bit - 1) % 8));
      hashes[count] = content_hash(bytes, size);
      memmove(bytes + 1, bytes, size);
      if (content_hash(bytes + 1, size) != hashes[count]) {
        fprintf(stderr, "CONTENT_HASH: %zu bytes, moved: another hash\n", size);
        failures++;
      }
      count++;
    }
  }
  qsort(hashes, (size_t)count, sizeof(hashes[0]), compare);
  for (int i = 1; i < count; i++) {
    if (hashes[i] == hashes[i - 1]) {
      fprintf(stderr, "CONTENT_HASH: %016llx twice\n",
              (unsigned long long)hashes[i]);
      failures++;
    }
  }
  if (count != ALL) {
    fprintf(stderr, "CONTENT_HASH: %d contents, not %d\n", count, ALL);
    failures++;
  }
  if (failures)
    return 1;
  printf("CONTENT_HASH: OK\n");
  return 0;
}
