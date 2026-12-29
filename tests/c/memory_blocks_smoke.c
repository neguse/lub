// memory_blocks smoke: takes parts of blocks and gives them back in a random
// order (the same in every run), and checks after each step that
// - a part lies inside its block, at a multiple of its alignment, and overlaps
//   no other part,
// - all of the free space can be used: after everything is given back, a part
//   as large as the block fits again,
// - the pool lets go of the blocks without parts except one.
#include "memory_blocks.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define BLOCK_SIZE 65536u
#define MAX_PARTS 600
#define STEPS 200000

typedef struct Part {
  MemoryBlock *block;
  uint64_t offset, size;
} Part;

typedef struct Owned {
  MemoryBlock block;
  uint8_t used[BLOCK_SIZE]; // 1 where a part is
} Owned;

static uint32_t g_seed = 1;
static uint32_t next_random(uint32_t below) {
  g_seed = g_seed * 1664525u + 1013904223u;
  return (g_seed >> 8) % below;
}

static int g_blocks; // made and not freed

static int fail(const char *msg) {
  fprintf(stderr, "memory_blocks smoke FAILED: %s\n", msg);
  return 1;
}

static MemoryBlock *add_block(MemoryPool *pool) {
  Owned *o = (Owned *)calloc(1, sizeof(Owned));
  if (!o || !memory_block_init(&o->block, BLOCK_SIZE) ||
      !memory_pool_add(pool, &o->block))
    exit(fail("out of memory"));
  g_blocks++;
  return &o->block;
}

static void free_block(MemoryBlock *b) {
  if (!b)
    return;
  memory_block_shutdown(b);
  free(b);
  g_blocks--;
}

static void check_free_ranges(const MemoryBlock *b) {
  uint64_t sum = 0, end = 0;
  for (int i = 0; i < b->free_count; ++i) {
    const MemoryRange *r = &b->free[i];
    if (r->size == 0 || r->offset + r->size > b->size)
      exit(fail("a free range is empty or outside its block"));
    if (i > 0 && r->offset <= end)
      exit(fail("free ranges are out of order or touch"));
    for (uint64_t k = r->offset; k < r->offset + r->size; ++k)
      if (((const Owned *)b)->used[k])
        exit(fail("a free range covers a part"));
    end = r->offset + r->size;
    sum += r->size;
  }
  if (sum != b->free_size)
    exit(fail("free_size is not the sum of the free ranges"));
}

static Part take(MemoryPool *pool, uint64_t size, uint64_t align) {
  Part p = {.size = size};
  p.block = memory_pool_take(pool, size, align, &p.offset);
  if (!p.block) {
    add_block(pool);
    p.block = memory_pool_take(pool, size, align, &p.offset);
  }
  if (!p.block)
    exit(fail("a new block has no room"));
  if (p.offset % align)
    exit(fail("a part is not aligned"));
  if (p.offset + size > p.block->size)
    exit(fail("a part ends outside its block"));
  uint8_t *used = ((Owned *)p.block)->used;
  for (uint64_t k = p.offset; k < p.offset + size; ++k) {
    if (used[k])
      exit(fail("two parts overlap"));
    used[k] = 1;
  }
  return p;
}

static void give(MemoryPool *pool, Part p) {
  memset(((Owned *)p.block)->used + p.offset, 0, (size_t)p.size);
  free_block(memory_pool_give(pool, p.block, p.offset, p.size));
}

static int empty_blocks(const MemoryPool *pool) {
  int n = 0;
  for (int i = 0; i < pool->count; ++i)
    n += pool->blocks[i]->parts == 0;
  return n;
}

int main(void) {
  MemoryPool pool = {0};
  static Part parts[MAX_PARTS];
  int count = 0, most_blocks = 0;
  for (int step = 0; step < STEPS; ++step) {
    // The number of parts swings, so that blocks come and go
    int want = (step / 5000) % 2 ? 20 : MAX_PARTS;
    bool more = count < want ? next_random(4) != 0 : next_random(4) == 0;
    if (count == 0 || (more && count < MAX_PARTS)) {
      uint64_t size = next_random(8) ? 1 + next_random(300)
                                     : 1 + next_random(BLOCK_SIZE / 4);
      parts[count++] = take(&pool, size, 1ull << next_random(13));
    } else {
      int i = (int)next_random((uint32_t)count);
      give(&pool, parts[i]);
      parts[i] = parts[--count];
    }
    if (empty_blocks(&pool) > 1)
      return fail("more than one block without parts is kept");
    if (pool.count != g_blocks)
      return fail("the pool lost a block");
    if (pool.count > most_blocks)
      most_blocks = pool.count;
    if (step % 100 == 0)
      for (int i = 0; i < pool.count; ++i)
        check_free_ranges(pool.blocks[i]);
  }
  if (most_blocks < 3)
    return fail("the run never needed several blocks");
  while (count) {
    int i = (int)next_random((uint32_t)count);
    give(&pool, parts[i]);
    parts[i] = parts[--count];
  }
  if (pool.count != 1 || pool.blocks[0]->parts)
    return fail("not exactly one block without parts is left");
  Part all = take(&pool, BLOCK_SIZE, 4096);
  if (g_blocks != 1)
    return fail("the block that is left does not hold a part of its size");
  // Nothing fits beside it, and the pool stays as it is
  uint64_t offset;
  if (memory_pool_take(&pool, 1, 1, &offset) || pool.count != 1)
    return fail("a full block gave a part");
  give(&pool, all);
  // A resource made and destroyed in turn keeps its block
  for (int i = 0; i < 10; ++i) {
    MemoryBlock *before = pool.blocks[0];
    give(&pool, take(&pool, 100, 16));
    if (pool.count != 1 || pool.blocks[0] != before)
      return fail("the last block did not stay");
  }
  free_block(memory_pool_pop(&pool));
  if (memory_pool_pop(&pool) || g_blocks)
    return fail("a block is left at the end");
  memory_pool_shutdown(&pool);
  printf("memory_blocks smoke OK (%d blocks at the most)\n", most_blocks);
  return 0;
}
