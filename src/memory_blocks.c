#include "memory_blocks.h"
#include <stdlib.h>
#include <string.h>

// A part splits at most one free range in two, so a block with n parts has at
// most n + 1 free ranges. The room for them is made when a part is taken:
// giving one back cannot fail.
static bool block_reserve(MemoryBlock *b, int count) {
  if (count <= b->free_cap)
    return true;
  int cap = b->free_cap ? b->free_cap * 2 : 16;
  MemoryRange *grown =
      (MemoryRange *)realloc(b->free, (size_t)cap * sizeof(*grown));
  if (!grown)
    return false;
  b->free = grown;
  b->free_cap = cap;
  return true;
}

bool memory_block_init(MemoryBlock *b, uint64_t size) {
  *b = (MemoryBlock){.size = size, .free_size = size};
  if (!block_reserve(b, 1))
    return false;
  b->free[b->free_count++] = (MemoryRange){0, size};
  return true;
}

void memory_block_shutdown(MemoryBlock *b) {
  free(b->free);
  *b = (MemoryBlock){0};
}

static void block_insert(MemoryBlock *b, int at, MemoryRange r) {
  memmove(&b->free[at + 1], &b->free[at],
          (size_t)(b->free_count - at) * sizeof(r));
  b->free[at] = r;
  b->free_count++;
}

static void block_remove(MemoryBlock *b, int at) {
  b->free_count--;
  memmove(&b->free[at], &b->free[at + 1],
          (size_t)(b->free_count - at) * sizeof(b->free[0]));
}

static bool block_take(MemoryBlock *b, uint64_t size, uint64_t align,
                       uint64_t *out_offset) {
  if (b->free_size < size)
    return false;
  for (int i = 0; i < b->free_count; ++i) {
    MemoryRange r = b->free[i];
    uint64_t at = (r.offset + align - 1) & ~(align - 1);
    uint64_t before = at - r.offset;
    if (r.size < before || r.size - before < size)
      continue;
    if (!block_reserve(b, b->parts + 2))
      return false;
    MemoryRange after = {at + size, r.size - before - size};
    if (before) {
      b->free[i].size = before;
      if (after.size)
        block_insert(b, i + 1, after);
    } else if (after.size) {
      b->free[i] = after;
    } else {
      block_remove(b, i);
    }
    b->free_size -= size;
    b->parts++;
    *out_offset = at;
    return true;
  }
  return false;
}

static void block_give(MemoryBlock *b, uint64_t offset, uint64_t size) {
  int lo = 0, hi = b->free_count; // the first free range after the part
  while (lo < hi) {
    int mid = (lo + hi) / 2;
    if (b->free[mid].offset < offset)
      lo = mid + 1;
    else
      hi = mid;
  }
  MemoryRange *prev = lo > 0 ? &b->free[lo - 1] : NULL;
  MemoryRange *next = lo < b->free_count ? &b->free[lo] : NULL;
  bool joins_prev = prev && prev->offset + prev->size == offset;
  bool joins_next = next && offset + size == next->offset;
  if (joins_prev && joins_next) {
    prev->size += size + next->size;
    block_remove(b, lo);
  } else if (joins_prev) {
    prev->size += size;
  } else if (joins_next) {
    next->offset = offset;
    next->size += size;
  } else {
    block_insert(b, lo, (MemoryRange){offset, size});
  }
  b->free_size += size;
  b->parts--;
}

MemoryBlock *memory_pool_take(MemoryPool *p, uint64_t size, uint64_t align,
                              uint64_t *out_offset) {
  // The first blocks are filled first, so that the last ones empty out
  for (int i = 0; i < p->count; ++i)
    if (block_take(p->blocks[i], size, align, out_offset))
      return p->blocks[i];
  return NULL;
}

bool memory_pool_add(MemoryPool *p, MemoryBlock *b) {
  if (p->count == p->cap) {
    int cap = p->cap ? p->cap * 2 : 8;
    MemoryBlock **grown =
        (MemoryBlock **)realloc(p->blocks, (size_t)cap * sizeof(*grown));
    if (!grown)
      return false;
    p->blocks = grown;
    p->cap = cap;
  }
  p->blocks[p->count++] = b;
  return true;
}

MemoryBlock *memory_pool_give(MemoryPool *p, MemoryBlock *b, uint64_t offset,
                              uint64_t size) {
  block_give(b, offset, size);
  if (b->parts)
    return NULL;
  int empty = 0, last = 0;
  for (int i = 0; i < p->count; ++i) {
    if (p->blocks[i]->parts)
      continue;
    empty++;
    last = i;
  }
  if (empty < 2)
    return NULL;
  MemoryBlock *out = p->blocks[last];
  p->count--;
  memmove(&p->blocks[last], &p->blocks[last + 1],
          (size_t)(p->count - last) * sizeof(p->blocks[0]));
  return out;
}

MemoryBlock *memory_pool_pop(MemoryPool *p) {
  return p->count ? p->blocks[--p->count] : NULL;
}

void memory_pool_shutdown(MemoryPool *p) {
  free(p->blocks);
  *p = (MemoryPool){0};
}
