#include "pages.h"
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

typedef struct Page {
  uint32_t uses; // how many Pages have it
  uint32_t size; // PAGE_BYTES, or less for the last one of a Pages
  uint8_t bytes[];
} Page;

static size_t count_of(size_t size) {
  return (size + PAGE_BYTES - 1) / PAGE_BYTES;
}

static void give_back(Page **all, size_t count, size_t *held) {
  for (size_t i = 0; i < count; ++i) {
    Page *page = all[i];
    if (--page->uses > 0)
      continue;
    *held -= sizeof(*page) + page->size;
    free(page);
  }
  free(all);
}

bool pages_set(Pages *p, const void *bytes, size_t size, const Pages *like,
               size_t *held) {
  size_t count = count_of(size);
  size_t likes = like ? count_of(like->size) : 0;
  Page **all = NULL;
  if (count > 0 && !(all = (Page **)malloc(count * sizeof(*all))))
    return false;
  for (size_t i = 0; i < count; ++i) {
    const uint8_t *from = (const uint8_t *)bytes + i * PAGE_BYTES;
    size_t left = size - i * PAGE_BYTES;
    uint32_t n = left < PAGE_BYTES ? (uint32_t)left : PAGE_BYTES;
    Page *page = i < likes ? like->all[i] : NULL;
    if (!page || page->size != n || memcmp(page->bytes, from, n) != 0) {
      page = (Page *)malloc(sizeof(*page) + n);
      if (!page) {
        give_back(all, i, held);
        return false;
      }
      *page = (Page){.size = n};
      memcpy(page->bytes, from, n);
      *held += sizeof(*page) + n;
    }
    ++page->uses;
    all[i] = page;
  }
  // Only now, for p can be the one that it is like
  pages_free(p, held);
  *p = (Pages){all, size};
  *held += count * sizeof(*all);
  return true;
}

void pages_read(const Pages *p, void *to) {
  uint8_t *at = (uint8_t *)to;
  for (size_t i = 0; i < count_of(p->size); ++i) {
    memcpy(at, p->all[i]->bytes, p->all[i]->size);
    at += p->all[i]->size;
  }
}

void pages_free(Pages *p, size_t *held) {
  size_t count = count_of(p->size);
  *held -= count * sizeof(*p->all);
  give_back(p->all, count, held);
  *p = (Pages){0};
}
