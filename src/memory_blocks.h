#pragma once
#include <stdbool.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

// Parts of large blocks of memory, for an API that takes long to give memory or
// gives it only a limited number of times: it is asked for blocks, and each
// resource gets a part of one.
// Only the arithmetic is here. The owner makes and frees the memory of a block.

typedef struct MemoryRange {
  uint64_t offset, size;
} MemoryRange;

typedef struct MemoryBlock {
  uint64_t size, free_size;
  // The free ranges in the order of their offsets. No two of them touch, so a
  // block without parts has one range of its whole size.
  MemoryRange *free;
  int free_count, free_cap;
  int parts;
} MemoryBlock;

bool memory_block_init(MemoryBlock *b, uint64_t size);
void memory_block_shutdown(MemoryBlock *b);

typedef struct MemoryPool {
  MemoryBlock **blocks;
  int count, cap;
} MemoryPool;

// The block of a part of size bytes (not 0) at a multiple of align (a power of
// 2). NULL when no block has room; the owner then adds one.
MemoryBlock *memory_pool_take(MemoryPool *p, uint64_t size, uint64_t align,
                              uint64_t *out_offset);
bool memory_pool_add(MemoryPool *p, MemoryBlock *b);
// offset and size are those of the take.
// Returns a block that left the pool, whose memory the owner frees, or NULL.
// One block without parts stays, so a resource that is made and destroyed over
// and over does not ask for memory each time.
MemoryBlock *memory_pool_give(MemoryPool *p, MemoryBlock *b, uint64_t offset,
                              uint64_t size);
// Any block, taken out of the pool with the parts it has. NULL when there is
// none left.
MemoryBlock *memory_pool_pop(MemoryPool *p);
void memory_pool_shutdown(MemoryPool *p);

#ifdef __cplusplus
}
#endif
