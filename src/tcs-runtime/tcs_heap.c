#include "tcs_heap.h"

#include "utf8/tcs_utf8.h"

#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>

enum {
  FIRST_CHUNK = 256 * 1024,
  MOST_CHUNK = 8 * 1024 * 1024,
  // So much stays for the next call to take, at most: as long as the last call
  // needed it too, and otherwise.
  KEPT_USED = 32 * 1024 * 1024,
  KEPT_UNUSED = 4 * 1024 * 1024,
  LARGE = 32 * 1024, // from here on a thing has memory of its own
  PAGE = 32 * 1024,
  LEAST_ENOUGH = 1024 * 1024,
  POISON = 0xA5,
  WHY = 1024
};

struct TcsChunk {
  TcsChunk *next;
  size_t size, used; // `used` once another one is in use
  uint64_t bytes[];
};

struct TcsLarge {
  TcsLarge *next;
  size_t size, space; // what was asked for, and what there is
  TcsBlock block;
};

// Cells of one size, one behind the other. A cell that is free has no flags.
struct TcsPage {
  TcsPage *next;
  uint32_t cell, count;
  uint64_t cells[];
};

// The collector itself has run out of memory half way: there is nothing to go
// back to.
TCS_COLD static void die(void) {
  fputs("tcs: out of memory\n", stderr);
  abort();
}

static void *grown(void *array, int32_t *space, size_t item) {
  *space = *space ? *space * 2 : 256;
  array = realloc(array, (size_t)*space * item);
  if (!array)
    die();
  return array;
}

// ---- New things

static size_t whole_size(size_t size) {
  return (sizeof(TcsBlock) + size + 7) & ~(size_t)7;
}

static bool next_chunk(TcsHeap *heap) {
  TcsChunk *chunk = heap->chunk ? heap->chunk->next : heap->chunks;
  if (!chunk) {
    size_t size = heap->new_in_full / 4;
    if (size < FIRST_CHUNK)
      size = FIRST_CHUNK;
    if (size > MOST_CHUNK)
      size = MOST_CHUNK;
    chunk = malloc(sizeof(TcsChunk) + size);
    if (!chunk)
      return false;
    chunk->next = NULL;
    chunk->size = size;
    if (heap->chunk)
      heap->chunk->next = chunk;
    else
      heap->chunks = chunk;
  }
  if (heap->chunk) {
    heap->chunk->used = (size_t)(heap->room - (char *)heap->chunk->bytes);
    heap->new_in_full += heap->chunk->used;
  }
  heap->chunk = chunk;
  heap->room = (char *)chunk->bytes;
  heap->room_end = heap->room + chunk->size;
  return true;
}

static size_t new_bytes(const TcsHeap *heap) {
  return heap->new_in_full +
         (heap->chunk ? (size_t)(heap->room - (char *)heap->chunk->bytes) : 0);
}

// The spare ones of about this size.
static TcsLarge **spare_large(TcsHeap *heap, size_t whole) {
  int32_t kind = 0;
  for (size_t size = whole / LARGE; size > 1 && kind < TCS_LARGE_SIZES - 1;
       size /= 2)
    kind++;
  return &heap->spare_large[kind];
}

static TcsBlock *new_large(TcsHeap *heap, size_t whole) {
  TcsLarge **spare = spare_large(heap, whole);
  TcsLarge *large = *spare;
  if (large && large->space >= whole && large->space / 2 <= whole) {
    *spare = large->next;
  } else {
    large = malloc(offsetof(TcsLarge, block) + whole);
    if (!large)
      return NULL;
    large->space = whole;
  }
  large->size = whole;
  return &large->block;
}

static void free_large(TcsLarge *large) {
  for (TcsLarge *next; large; large = next) {
    next = large->next;
    free(large);
  }
}

static TcsLarge *large_of(TcsBlock *block) {
  return (TcsLarge *)(void *)((char *)block - offsetof(TcsLarge, block));
}

TCS_COLD void *tcs_take_slowly(TcsHeap *heap, const TcsType *type,
                               size_t size) {
  if (size > (size_t)PTRDIFF_MAX - 64)
    tcs_stop(heap, "out of memory");
  size_t whole = whole_size(size);
  if (heap->new_most && new_bytes(heap) + whole > heap->new_most)
    tcs_stop(heap, "out of memory");
  if (whole < LARGE) {
    if (!next_chunk(heap))
      tcs_stop(heap, "out of memory");
    return tcs_take(heap, type, size);
  }
  TcsBlock *block = new_large(heap, whole);
  if (!block)
    tcs_stop(heap, "out of memory");
  block->of.type = type;
  block->id = 0;
  block->flags = TCS_LARGE;
  large_of(block)->next = heap->new_large;
  heap->new_large = large_of(block);
  heap->new_in_full += whole;
  return block + 1;
}

// ---- Old things

static TcsBlock *cell_at(TcsPage *page, uint32_t at) {
  return (TcsBlock *)(void *)((char *)page->cells + (size_t)at * page->cell);
}

static bool new_page(TcsHeap *heap, int32_t kind) {
  TcsPage *page = malloc(PAGE);
  if (!page)
    return false;
  page->cell = (uint32_t)(kind + 1) * TCS_CELL;
  page->count = (uint32_t)((PAGE - sizeof(TcsPage)) / page->cell);
  page->next = heap->pages[kind];
  heap->pages[kind] = page;
  for (uint32_t i = page->count; i-- > 0;) {
    TcsBlock *cell = cell_at(page, i);
    cell->flags = 0;
    cell->of.moved = heap->free_cells[kind];
    heap->free_cells[kind] = cell;
  }
  return true;
}

void *tcs_take_old(TcsHeap *heap, const TcsType *type, size_t size,
                   uint32_t flags) {
  if (size > (size_t)PTRDIFF_MAX - 64)
    return NULL;
  size_t whole = whole_size(size);
  TcsBlock *block;
  if (whole <= TCS_CELL * TCS_CELL_SIZES) {
    int32_t kind = (int32_t)((whole - 1) / TCS_CELL);
    if (!heap->free_cells[kind] && !new_page(heap, kind))
      return NULL;
    block = heap->free_cells[kind];
    heap->free_cells[kind] = block->of.moved;
    whole = (size_t)(kind + 1) * TCS_CELL;
    block->flags = TCS_OLD | flags;
  } else {
    block = new_large(heap, whole);
    if (!block)
      return NULL;
    large_of(block)->next = heap->old_large;
    heap->old_large = large_of(block);
    block->flags = TCS_OLD | TCS_LARGE | flags;
  }
  block->of.type = type;
  block->id = 0;
  heap->old_added += whole;
  heap->memory.old_bytes += whole;
  heap->memory.old_blocks++;
  return block + 1;
}

// ---- Collecting. Both walks, the one that copies what is new and the one that
// marks what is old, follow the same pointers.

typedef enum Walk { COPY, MARK } Walk;

static void look_into(TcsHeap *heap, TcsBlock *block) {
  if (heap->pending_count == heap->pending_space)
    heap->pending =
        grown(heap->pending, &heap->pending_space, sizeof(TcsBlock *));
  heap->pending[heap->pending_count++] = block;
}

// The bytes of a block that is not the items of a list.
static size_t size_of(const TcsBlock *block) {
  const TcsType *type = block->of.type;
  switch (type->kind) {
  case TCS_STRING:
    return sizeof(TcsString) +
           (size_t)((const TcsString *)(const void *)(block + 1))->count + 1;
  case TCS_LIST:
    return sizeof(TcsList);
  case TCS_CLASS:
    return type->object_size;
  default:
    return type->size;
  }
}

static void *copied(TcsHeap *heap, TcsBlock *block, size_t size) {
  if (block->flags & (TCS_OLD | TCS_CONSTANT))
    return block + 1;
  if (block->flags & TCS_MOVED)
    return block->of.moved;
  if (block->flags & TCS_LARGE) {
    // It goes over to the old ones as it is. The list of the large ones is
    // sorted out in the end.
    block->flags |= TCS_OLD;
    size_t whole = large_of(block)->size;
    heap->old_added += whole;
    heap->memory.old_bytes += whole;
    heap->memory.old_blocks++;
    heap->memory.kept_bytes += whole;
    return block + 1;
  }
  void *to = tcs_take_old(heap, block->of.type, size, block->flags);
  if (!to)
    die();
  memcpy(to, block + 1, size);
  TCS_BLOCK(to)->id = block->id;
  heap->memory.kept_bytes += whole_size(size);
  block->of.moved = to;
  block->flags |= TCS_MOVED;
  return to;
}

static inline void follow(TcsHeap *heap, char *at, Walk walk) {
  void *pointer;
  memcpy(&pointer, at, sizeof pointer);
  if (!pointer)
    return;
  TcsBlock *block = TCS_BLOCK(pointer);
  if (walk == COPY) {
    if (block->flags & (TCS_OLD | TCS_CONSTANT))
      return;
    if (block->flags & TCS_MOVED) {
      memcpy(at, &block->of.moved, sizeof pointer);
      return;
    }
    bool is_leaf = block->of.type->kind == TCS_STRING;
    pointer = copied(heap, block, size_of(block));
    memcpy(at, &pointer, sizeof pointer);
    if (!is_leaf)
      look_into(heap, TCS_BLOCK(pointer));
  } else {
    if (block->flags & (TCS_MARKED | TCS_CONSTANT))
      return;
    block->flags |= TCS_MARKED;
    if (block->of.type->kind != TCS_STRING)
      look_into(heap, block);
  }
}

static void walk_value(TcsHeap *heap, const TcsType *type, char *at,
                       Walk walk) {
  if (!type->has_pointers)
    return;
  switch (type->kind) {
  case TCS_STRING:
  case TCS_CLASS:
  case TCS_INTERFACE:
  case TCS_LIST:
    follow(heap, at, walk);
    return;
  case TCS_VALUE:
    for (int32_t i = 0; i < type->member_count; i++)
      walk_value(heap, type->members[i].type, at + type->members[i].offset,
                 walk);
    return;
  case TCS_MAYBE:
    if (tcs_is_pointer(type->of))
      follow(heap, at, walk);
    else if (*(int32_t *)(void *)at)
      walk_value(heap, type->of, at + type->members[0].offset, walk);
    return;
  case TCS_UNION: {
    const TcsMember *member = &type->members[*(int32_t *)(void *)at];
    if (member->is_boxed)
      follow(heap, at + member->offset, walk);
    else
      walk_value(heap, member->type, at + member->offset, walk);
    return;
  }
  default:
    return;
  }
}

static void walk_block(TcsHeap *heap, TcsBlock *block, Walk walk) {
  const TcsType *type = block->of.type;
  char *at = (char *)(block + 1);
  if (type->kind == TCS_CLASS) {
    for (int32_t i = 0; i < type->member_count; i++)
      walk_value(heap, type->members[i].type, at + type->members[i].offset,
                 walk);
  } else if (type->kind == TCS_LIST) {
    TcsList *list = (TcsList *)(void *)at;
    if (!list->items)
      return;
    size_t item = type->of->size;
    TcsBlock *items = TCS_BLOCK(list->items);
    if (walk == COPY) {
      if (!(items->flags & (TCS_OLD | TCS_LARGE))) {
        // Only what is there is copied, but the room behind it stays: the next
        // Add of a list that grows needs it.
        void *to =
            tcs_take_old(heap, type, item * (size_t)list->space, TCS_ITEMS);
        if (!to)
          die();
        memcpy(to, list->items, item * (size_t)list->count);
        heap->memory.kept_bytes += whole_size(item * (size_t)list->space);
        list->items = to;
      } else {
        copied(heap, items, 0);
      }
    } else {
      items->flags |= TCS_MARKED;
    }
    if (type->of->has_pointers)
      for (int32_t i = 0; i < list->count; i++)
        walk_value(heap, type->of, (char *)list->items + item * (size_t)i,
                   walk);
  } else {
    walk_value(heap, type, at, walk);
  }
}

static void walk_statics(TcsHeap *heap, Walk walk) {
  const TcsProgram *program = heap->program;
  for (int32_t i = 0; i < program->static_count; i++)
    walk_value(heap, program->statics[i].type,
               heap->statics + program->statics[i].offset, walk);
}

static void walk_pending(TcsHeap *heap, Walk walk) {
  while (heap->pending_count > 0)
    walk_block(heap, heap->pending[--heap->pending_count], walk);
}

// Copies out what the statics and the old things that were written to still
// reach, and makes the chunks empty.
static void collect_new(TcsHeap *heap) {
  walk_statics(heap, COPY);
  for (int32_t i = 0; i < heap->dirty_count; i++) {
    heap->dirty[i]->flags &= ~(uint32_t)TCS_DIRTY;
    walk_block(heap, heap->dirty[i], COPY);
  }
  heap->dirty_count = 0;
  walk_pending(heap, COPY);

  int32_t alive = 0;
  for (int32_t i = 0; i < heap->watched_count; i++) {
    TcsBlock *block = heap->watched_blocks[i];
    if (block->flags & TCS_MOVED)
      block = TCS_BLOCK(block->of.moved);
    if (!(block->flags & TCS_OLD))
      continue;
    heap->watched[alive] = heap->watched[i];
    heap->watched_blocks[alive++] = block;
  }
  heap->watched_count = alive;

  size_t kept = 0;
  bool is_used = heap->chunk != NULL;
  TcsChunk **link = &heap->chunks;
  while (*link) {
    TcsChunk *chunk = *link;
    size_t most = heap->stress ? 0 : is_used ? KEPT_USED : KEPT_UNUSED;
    if (chunk == heap->chunk)
      is_used = false;
    if (kept + chunk->size <= most) {
      kept += chunk->size;
      link = &chunk->next;
    } else {
      *link = chunk->next;
      free(chunk);
    }
  }

  for (int32_t kind = 0; kind < TCS_LARGE_SIZES; kind++) {
    free_large(heap->spare_large[kind]);
    heap->spare_large[kind] = NULL;
  }
  for (TcsLarge *large = heap->new_large, *next; large; large = next) {
    next = large->next;
    TcsLarge **list;
    if (large->block.flags & TCS_OLD) {
      list = &heap->old_large;
    } else if (!heap->stress && kept + large->space <= KEPT_USED) {
      kept += large->space;
      list = spare_large(heap, large->space);
    } else {
      free(large);
      continue;
    }
    large->next = *list;
    *list = large;
  }
  heap->new_large = NULL;
  heap->chunk = NULL;
  heap->new_in_full = 0;
  if (heap->chunks)
    next_chunk(heap);
  else
    heap->room = heap->room_end = NULL;
}

// All that is old now is taken for alive.
static void set_enough(TcsHeap *heap) {
  size_t bytes = heap->memory.old_bytes;
  heap->old_added = 0;
  heap->old_enough = bytes > LEAST_ENOUGH ? bytes : LEAST_ENOUGH;
}

static void collect_old(TcsHeap *heap) {
  walk_statics(heap, MARK);
  walk_pending(heap, MARK);

  int32_t alive = 0;
  for (int32_t i = 0; i < heap->watched_count; i++) {
    if (!(heap->watched_blocks[i]->flags & TCS_MARKED))
      continue;
    heap->watched[alive] = heap->watched[i];
    heap->watched_blocks[alive++] = heap->watched_blocks[i];
  }
  heap->watched_count = alive;

  size_t bytes = 0, blocks = 0;
  for (int32_t kind = 0; kind < TCS_CELL_SIZES; kind++) {
    heap->free_cells[kind] = NULL;
    TcsPage **link = &heap->pages[kind];
    while (*link) {
      TcsPage *page = *link;
      TcsBlock *free_before = heap->free_cells[kind];
      uint32_t used = 0;
      for (uint32_t i = page->count; i-- > 0;) {
        TcsBlock *cell = cell_at(page, i);
        if (cell->flags & TCS_MARKED) {
          cell->flags &= ~(uint32_t)TCS_MARKED;
          used++;
          continue;
        }
        if (heap->stress)
          memset(cell, POISON, page->cell);
        cell->flags = 0;
        cell->of.moved = heap->free_cells[kind];
        heap->free_cells[kind] = cell;
      }
      if (used == 0) {
        heap->free_cells[kind] = free_before;
        *link = page->next;
        free(page);
        continue;
      }
      bytes += (size_t)used * page->cell;
      blocks += used;
      link = &page->next;
    }
  }
  for (TcsLarge **link = &heap->old_large; *link;) {
    TcsLarge *large = *link;
    if (large->block.flags & TCS_MARKED) {
      large->block.flags &= ~(uint32_t)TCS_MARKED;
      bytes += large->size;
      blocks++;
      link = &large->next;
    } else {
      *link = large->next;
      free(large);
    }
  }
  heap->memory.old_bytes = bytes;
  heap->memory.old_blocks = blocks;
  heap->memory.collections++;
  set_enough(heap);
}

void tcs_collect(TcsHeap *heap, bool all) {
  if (heap->collects)
    heap->collects(heap->host, true);
  heap->memory.new_bytes = new_bytes(heap);
  heap->memory.kept_bytes = 0;
  heap->memory.returns++;
  size_t before = heap->memory.old_bytes;
  collect_new(heap);
  bool is_due = heap->old_added >= heap->old_enough;
  // What has become old just now is alive. When it is most of all, there is
  // little to be found.
  if (is_due && before < heap->memory.old_bytes / 2)
    set_enough(heap);
  else if (is_due)
    all = true;
  if (all || heap->stress)
    collect_old(heap);
  if (heap->collects)
    heap->collects(heap->host, false);
}

size_t tcs_block_size(const TcsBlock *block) {
  return whole_size(block->flags & TCS_ITEMS
                        ? (size_t)block->id * block->of.type->of->size
                        : size_of(block));
}

void tcs_each_new(TcsHeap *heap, TcsNewAt from,
                  void (*take)(void *context, TcsBlock *block, size_t size),
                  void *context) {
  for (TcsLarge *large = heap->new_large; large != from.large;
       large = large->next)
    take(context, &large->block, large->size);
  TcsChunk *chunk = from.chunk ? from.chunk : heap->chunks;
  char *at = from.chunk ? from.room : NULL;
  for (; chunk; chunk = chunk->next, at = NULL) {
    if (!at)
      at = (char *)chunk->bytes;
    const char *end = chunk == heap->chunk
                          ? heap->room
                          : (const char *)chunk->bytes + chunk->used;
    while (at < end) {
      TcsBlock *block = (TcsBlock *)(void *)at;
      size_t size = tcs_block_size(block);
      take(context, block, size);
      at += size;
    }
    if (chunk == heap->chunk)
      break;
  }
}

const TcsMemory *tcs_memory(const TcsHeap *heap) { return &heap->memory; }

void tcs_on_collect(TcsHeap *heap, TcsCollects collects) {
  heap->collects = collects;
}

void tcs_stress(TcsHeap *heap, bool on) { heap->stress = on; }

TCS_COLD void tcs_dirty(TcsHeap *heap, TcsBlock *block) {
  if (heap->dirty_count == heap->dirty_space)
    heap->dirty = grown(heap->dirty, &heap->dirty_space, sizeof(TcsBlock *));
  heap->dirty[heap->dirty_count++] = block;
  block->flags |= TCS_DIRTY;
}

void tcs_stored(TcsHeap *heap, void *object_or_list) {
  tcs_wrote(heap, object_or_list);
}

// ---- Watching

void tcs_watch(TcsHeap *heap, uint32_t id, void *object) {
  tcs_unwatch(heap, id);
  if (heap->watched_count == heap->watched_space) {
    int32_t space = heap->watched_space;
    heap->watched = grown(heap->watched, &space, sizeof(uint32_t));
    heap->watched_blocks =
        grown(heap->watched_blocks, &heap->watched_space, sizeof(TcsBlock *));
  }
  heap->watched[heap->watched_count] = id;
  heap->watched_blocks[heap->watched_count++] = TCS_BLOCK(object);
}

void tcs_unwatch(TcsHeap *heap, uint32_t id) {
  for (int32_t i = 0; i < heap->watched_count; i++) {
    if (heap->watched[i] != id)
      continue;
    heap->watched_count--;
    heap->watched[i] = heap->watched[heap->watched_count];
    heap->watched_blocks[i] = heap->watched_blocks[heap->watched_count];
    return;
  }
}

void *tcs_watched(TcsHeap *heap, uint32_t id) {
  for (int32_t i = 0; i < heap->watched_count; i++)
    if (heap->watched[i] == id)
      return heap->watched_blocks[i] + 1;
  return NULL;
}

// ---- Strings, objects and lists

TcsString *tcs_string_space(TcsHeap *heap, size_t count) {
  if (count > INT32_MAX - 1)
    tcs_stop(heap, "a string of more than 2147483646 bytes");
  TcsString *string =
      tcs_take(heap, tcs_string_type(heap), sizeof(TcsString) + count + 1);
  string->count = (int32_t)count;
  string->bytes[count] = 0;
  return string;
}

TcsString *tcs_string(TcsHeap *heap, const char *bytes, int32_t count) {
  const unsigned char *from = (const unsigned char *)bytes;
  size_t length = count > 0 ? (size_t)count : 0;
  if (length == 0)
    return tcs_string_space(heap, 0);
  if (!tcs_utf8_is_valid(from, length)) {
    TcsString *string =
        tcs_string_space(heap, tcs_utf8_scrub_length(from, length));
    tcs_utf8_scrub(from, length, (unsigned char *)string->bytes);
    return string;
  }
  TcsString *string = tcs_string_space(heap, length);
  memcpy(string->bytes, bytes, length);
  return string;
}

TcsString *tcs_string_z(TcsHeap *heap, const char *text) {
  size_t count = strlen(text);
  if (count > INT32_MAX - 1)
    tcs_stop(heap, "a string of more than 2147483646 bytes");
  return tcs_string(heap, text, (int32_t)count);
}

void *tcs_object(TcsHeap *heap, const TcsType *type) {
  void *object = tcs_take(heap, type, type->object_size);
  memset(object, 0, type->object_size);
  return object;
}

static void *items_space(TcsHeap *heap, const TcsType *type, int32_t space) {
  uint64_t size = (uint64_t)space * type->of->size;
  if (size > (uint64_t)PTRDIFF_MAX - 64)
    tcs_stop(heap, "out of memory");
  void *items = tcs_take(heap, type, (size_t)size);
  TCS_BLOCK(items)->flags |= TCS_ITEMS;
  TCS_BLOCK(items)->id = (uint32_t)space;
  return items;
}

TcsList *tcs_list_space(TcsHeap *heap, const TcsType *type, int32_t space) {
  TcsList *list = tcs_take(heap, type, sizeof(TcsList));
  list->count = 0;
  list->space = 0;
  list->items = NULL;
  if (space > 0) {
    list->items = items_space(heap, type, space);
    list->space = space;
  }
  return list;
}

TcsList *tcs_list(TcsHeap *heap, const TcsType *type, int32_t count) {
  TcsList *list = tcs_list_space(heap, type, count);
  if (count > 0) {
    memset(list->items, 0, (size_t)count * type->of->size);
    list->count = count;
  }
  return list;
}

void tcs_fill(void *space, const void *item, size_t size, int32_t count) {
  size_t all = (size_t)count * size;
  char *items = space;
  // A size that is a constant lets the C compiler write many at once.
  switch (size) {
  case 1:
    memset(items, *(const unsigned char *)item, all);
    break;
  case 4:
    for (size_t at = 0; at < all; at += 4)
      memcpy(items + at, item, 4);
    break;
  case 8:
    for (size_t at = 0; at < all; at += 8)
      memcpy(items + at, item, 8);
    break;
  default:
    for (size_t at = 0; at < all; at += size)
      memcpy(items + at, item, size);
  }
}

void tcs_list_grow(TcsHeap *heap, TcsList *list, int32_t more) {
  if (more <= list->space - list->count)
    return;
  if (more > INT32_MAX - list->count)
    tcs_stop(heap, "a list of more than 2147483647 items");
  const TcsType *type = tcs_type_of(list);
  size_t item = type->of->size;
  int32_t need = list->count + more;
  int32_t space = list->space > INT32_MAX / 2 ? INT32_MAX : list->space * 2;
  // Most lists stay short, and room for large items that never come costs more
  // than another step.
  int32_t least = item <= 16 ? 4 : item <= 32 ? 2 : 1;
  if (space < least)
    space = least;
  if (space < need)
    space = need;
  if (list->items) {
    // The last thing that was made can become longer where it stands.
    char *end =
        (char *)TCS_BLOCK(list->items) + whole_size(item * (size_t)list->space);
    uint64_t longer = (uint64_t)item * (uint32_t)space;
    if (end == heap->room && end != heap->looked_at && longer < LARGE &&
        whole_size((size_t)longer) - whole_size(item * (size_t)list->space) <=
            (size_t)(heap->room_end - heap->room)) {
      heap->room = (char *)TCS_BLOCK(list->items) + whole_size((size_t)longer);
      TCS_BLOCK(list->items)->id = (uint32_t)space;
      list->space = space;
      return;
    }
  }
  void *items = items_space(heap, type, space);
  if (list->count > 0)
    memcpy(items, list->items, item * (size_t)list->count);
  list->items = items;
  list->space = space;
  tcs_wrote(heap, list);
}

void *tcs_list_gap(TcsHeap *heap, TcsList *list, int32_t at) {
  if (list->count == list->space)
    tcs_list_grow(heap, list, 1);
  size_t item = tcs_type_of(list)->of->size;
  char *gap = (char *)list->items + item * (size_t)at;
  memmove(gap + item, gap, item * (size_t)(list->count - at));
  list->count++;
  return gap;
}

void tcs_list_close(TcsList *list, int32_t at) {
  size_t item = tcs_type_of(list)->of->size;
  char *gap = (char *)list->items + item * (size_t)at;
  list->count--;
  memmove(gap, gap + item, item * (size_t)(list->count - at));
}

void tcs_list_append(TcsHeap *heap, TcsList *list, const TcsList *from) {
  int32_t count = from->count;
  if (count == 0)
    return;
  tcs_list_grow(heap, list, count);
  const TcsType *type = tcs_type_of(list)->of;
  memcpy((char *)list->items + type->size * (size_t)list->count, from->items,
         type->size * (size_t)count);
  list->count += count;
  if (type->has_pointers)
    tcs_wrote(heap, list);
}

void tcs_list_append_memory(TcsHeap *heap, TcsList *floats,
                            const TcsList *from) {
  uint64_t count =
      (uint64_t)from->count * (tcs_type_of(from)->of->size / sizeof(float));
  if (count == 0)
    return;
  if (count > INT32_MAX)
    tcs_stop(heap, "a list of more than 2147483647 items");
  tcs_list_grow(heap, floats, (int32_t)count);
  memcpy((float *)floats->items + floats->count, from->items,
         sizeof(float) * (size_t)count);
  floats->count += (int32_t)count;
}

// ---- Calls and stops

void tcs_finish(TcsHeap *heap) {
  if (heap->entry || heap->paused)
    return;
  if (heap->program->ended)
    heap->program->ended(heap);
  if (!heap->clears_later)
    tcs_collect(heap, false);
}

void tcs_clear_later(TcsHeap *heap) { heap->clears_later = true; }

void tcs_clear(TcsHeap *heap) { tcs_collect(heap, false); }

bool tcs_try(TcsHeap *heap, TcsBody *body, void *context, void *into,
             void *const *arguments) {
  TcsEntry entry;
  entry.outer = heap->entry;
  if (!entry.outer)
    heap->has_stopped = false;
  heap->entry = &entry;
  if (setjmp(entry.back) != 0) {
    heap->entry = heap->entry->outer;
    return false;
  }
  body(heap, context, into, arguments);
  heap->entry = entry.outer;
  return true;
}

bool tcs_enter(TcsHeap *heap, TcsBody *body, void *context, void *into,
               void *const *arguments) {
  bool is_good = tcs_try(heap, body, context, into, arguments);
  tcs_finish(heap);
  return is_good;
}

static void run_func(TcsHeap *heap, void *func, void *into,
                     void *const *arguments) {
  ((TcsFunc *)func)->call(heap, func, into, arguments);
}

bool tcs_call_func(TcsHeap *heap, TcsFunc *func, void *into,
                   void *const *arguments) {
  if (!heap->stopping && tcs_enter(heap, run_func, func, into, arguments))
    return true;
  heap->stopping = true;
  if (func->result_size)
    memset(into, 0, func->result_size);
  return false;
}

void tcs_stop(TcsHeap *heap, const char *format, ...) {
  // A function of the engine that was told of a stop and gives up as well: the
  // first one is the one to report.
  if (heap->stopping)
    tcs_stop_on(heap);
  va_list values;
  va_start(values, format);
  int length = vsnprintf(NULL, 0, format, values);
  va_end(values);
  if (length < 0)
    length = 0;
  if ((size_t)length + 1 > heap->stop_space) {
    char *text = realloc(heap->stop_text, (size_t)length + 1);
    if (text) {
      heap->stop_text = text;
      heap->stop_space = (size_t)length + 1;
    }
  }
  if (heap->stop_text) {
    va_start(values, format);
    vsnprintf(heap->stop_text, heap->stop_space, format, values);
    va_end(values);
  }
  heap->stop.text = heap->stop_text ? heap->stop_text : "out of memory";
  heap->stop.callers = NULL;
  heap->stop.caller_count = 0;
  if (!heap->entry) {
    fprintf(stderr, "tcs: stopped outside of a program: %s\n", heap->stop.text);
    abort();
  }
  if (heap->program->callers) {
    heap->program->callers(heap, &heap->stop);
  } else if (heap->program->places) {
    heap->stop.callers = &heap->program->places[heap->place];
    heap->stop.caller_count = 1;
  }
  heap->has_stopped = true;
  longjmp(heap->entry->back, 1);
}

void tcs_stop_on(TcsHeap *heap) {
  heap->stopping = false;
  longjmp(heap->entry->back, 1);
}

void tcs_because(TcsHeap *heap, const char *format, ...) {
  if (!heap->why && !(heap->why = malloc(WHY)))
    return;
  va_list values;
  va_start(values, format);
  vsnprintf(heap->why, WHY, format, values);
  va_end(values);
}

const TcsStop *tcs_stopped(TcsHeap *heap) {
  return heap->has_stopped ? &heap->stop : NULL;
}

// ---- The host

static TcsHeap *empty_heap(const TcsProgram *program) {
  TcsHeap *heap = calloc(1, sizeof *heap);
  if (!heap)
    return NULL;
  heap->program = program;
  heap->old_enough = LEAST_ENOUGH;
  heap->statics = calloc(1, program->statics_size + 1u);
  if (!heap->statics) {
    free(heap);
    return NULL;
  }
  return heap;
}

TcsHeap *tcs_heap_aside(const TcsHeap *heap, const TcsProgram *program) {
  TcsHeap *aside = empty_heap(program);
  if (aside) {
    aside->host = heap->host;
    aside->write = heap->write;
    aside->new_most = heap->new_most;
  }
  return aside;
}

TcsHeap *tcs_heap_new(const TcsProgram *program, void *host) {
  TcsHeap *heap = empty_heap(program);
  if (!heap)
    return NULL;
  heap->host = host;
  if (program->attach && !program->attach(heap)) {
    free(heap->statics);
    free(heap);
    return NULL;
  }
  return heap;
}

// Everything that the program has made, and its statics.
static void free_contents(TcsHeap *heap) {
  for (TcsChunk *chunk = heap->chunks, *next; chunk; chunk = next) {
    next = chunk->next;
    free(chunk);
  }
  free_large(heap->new_large);
  free_large(heap->old_large);
  for (int32_t kind = 0; kind < TCS_LARGE_SIZES; kind++)
    free_large(heap->spare_large[kind]);
  for (int32_t kind = 0; kind < TCS_CELL_SIZES; kind++)
    for (TcsPage *page = heap->pages[kind], *next; page; page = next) {
      next = page->next;
      free(page);
    }
  free(heap->statics);
  free(heap->dirty);
  free(heap->watched);
  free(heap->watched_blocks);
  free(heap->forms);
}

void tcs_heap_replace(TcsHeap *heap, TcsHeap *from) {
  if (from->runner && from->program->detach)
    from->program->detach(from);
  free_contents(heap);
  heap->room = from->room;
  heap->room_end = from->room_end;
  heap->statics = from->statics;
  heap->program = from->program;
  heap->last_id = from->last_id;
  heap->chunks = from->chunks;
  heap->chunk = from->chunk;
  heap->new_large = from->new_large;
  heap->old_large = from->old_large;
  memcpy(heap->spare_large, from->spare_large, sizeof heap->spare_large);
  memcpy(heap->pages, from->pages, sizeof heap->pages);
  memcpy(heap->free_cells, from->free_cells, sizeof heap->free_cells);
  heap->dirty = from->dirty;
  heap->dirty_count = from->dirty_count;
  heap->dirty_space = from->dirty_space;
  heap->watched = from->watched;
  heap->watched_blocks = from->watched_blocks;
  heap->watched_count = from->watched_count;
  heap->watched_space = from->watched_space;
  heap->new_in_full = from->new_in_full;
  heap->memory.old_bytes = from->memory.old_bytes;
  heap->memory.old_blocks = from->memory.old_blocks;
  set_enough(heap);
  heap->started = from->started;
  heap->has_stopped = false;
  heap->forms = from->forms;
  heap->fingerprint = from->fingerprint;
  free(from->pending);
  free(from->stop_text);
  free(from->why);
  free(from);
}

void tcs_heap_free(TcsHeap *heap) {
  if (!heap)
    return;
  if (heap->runner && heap->program->detach)
    heap->program->detach(heap);
  free_contents(heap);
  free(heap->pending);
  free(heap->why);
  free(heap->stop_text);
  free(heap);
}

void *tcs_host(TcsHeap *heap) { return heap->host; }

void tcs_on_write(TcsHeap *heap, TcsWriter write) { heap->write = write; }

const TcsGame *tcs_games(const TcsProgram *program, int32_t *count) {
  *count = program->game_count;
  return program->games;
}

bool tcs_has_main(const TcsProgram *program) { return program->main >= 0; }

static void run_start(TcsHeap *heap, void *context, void *into,
                      void *const *arguments) {
  (void)context;
  (void)into;
  (void)arguments;
  heap->program->start(heap);
}

static void run_function(TcsHeap *heap, void *function, void *into,
                         void *const *arguments) {
  heap->program->call(heap, *(int32_t *)function, into, arguments);
}

static void refuse(TcsHeap *heap, void *context, void *into,
                   void *const *arguments) {
  (void)context;
  (void)into;
  (void)arguments;
  tcs_stop(heap, "%s",
           heap->paused ? "the program is paused"
                        : "the program has not been started");
}

// The functions of a TcsGame and `main` have no result: one byte that nobody
// reads.
static bool call_function(TcsHeap *heap, int32_t function,
                          void *const *arguments) {
  uint64_t none;
  return tcs_enter(heap, heap->started && !heap->paused ? run_function : refuse,
                   &function, &none, arguments);
}

bool tcs_start(TcsHeap *heap) {
  if (!tcs_enter(heap, run_start, NULL, NULL, NULL))
    return false;
  heap->started = true;
  return true;
}

bool tcs_game_make(TcsHeap *heap, const TcsGame *game) {
  return call_function(heap, game->make, NULL);
}

bool tcs_game_init(TcsHeap *heap, const TcsGame *game) {
  return call_function(heap, game->init, NULL);
}

bool tcs_game_frame(TcsHeap *heap, const TcsGame *game, float dt) {
  void *arguments[] = {&dt};
  return call_function(heap, game->frame, arguments);
}

bool tcs_main(TcsHeap *heap) {
  return call_function(heap, heap->program->main, NULL);
}

// ---- Checking, for tests

static bool check_value(const TcsType *type, const char *at);

static bool check_block(const TcsType *type, const void *pointer) {
  if (!pointer)
    return true;
  const TcsBlock *block = (const TcsBlock *)pointer - 1;
  if (block->flags & TCS_CONSTANT)
    return type->kind == TCS_STRING;
  if (!(block->flags & TCS_OLD) ||
      (block->flags & (TCS_DIRTY | TCS_MARKED | TCS_MOVED | TCS_ITEMS)) ||
      block->flags >> TCS_NUMBER)
    return false;
  return type->kind == TCS_INTERFACE ? block->of.type->kind == TCS_CLASS
                                     : block->of.type == type;
}

static bool check_value(const TcsType *type, const char *at) {
  if (!type->has_pointers)
    return true;
  switch (type->kind) {
  case TCS_VALUE:
    for (int32_t i = 0; i < type->member_count; i++)
      if (!check_value(type->members[i].type, at + type->members[i].offset))
        return false;
    return true;
  case TCS_MAYBE:
    if (tcs_is_pointer(type->of))
      return check_block(type->of, *(void *const *)(const void *)at);
    return !*(const int32_t *)(const void *)at ||
           check_value(type->of, at + type->members[0].offset);
  case TCS_UNION: {
    int32_t which = *(const int32_t *)(const void *)at;
    if (which < 0 || which >= type->member_count)
      return false;
    const TcsMember *member = &type->members[which];
    at += member->offset;
    return member->is_boxed
               ? check_block(member->type, *(void *const *)(const void *)at)
               : check_value(member->type, at);
  }
  default:
    return check_block(type, *(void *const *)(const void *)at);
  }
}

static bool check_contents(const TcsBlock *block) {
  const TcsType *type = block->of.type;
  const char *at = (const char *)(block + 1);
  if (block->flags & TCS_ITEMS || type->kind == TCS_STRING)
    return true;
  if (type->kind == TCS_CLASS) {
    for (int32_t i = 0; i < type->member_count; i++)
      if (!check_value(type->members[i].type, at + type->members[i].offset))
        return false;
    return true;
  }
  if (type->kind != TCS_LIST)
    return check_value(type, at);
  const TcsList *list = (const TcsList *)(const void *)at;
  if (list->count < 0 || list->count > list->space ||
      (list->space > 0) != (list->items != NULL))
    return false;
  if (!list->items)
    return true;
  const TcsBlock *items = (const TcsBlock *)list->items - 1;
  if (!(items->flags & TCS_OLD) || !(items->flags & TCS_ITEMS) ||
      items->of.type != type)
    return false;
  for (int32_t i = 0; i < list->count; i++)
    if (!check_value(type->of,
                     (const char *)list->items + (size_t)i * type->of->size))
      return false;
  return true;
}

bool tcs_heap_check(TcsHeap *heap) {
  // What is in use after a collection of everything is all there is, so no walk
  // is needed.
  tcs_collect(heap, true);
  const TcsProgram *program = heap->program;
  for (int32_t i = 0; i < program->static_count; i++)
    if (!check_value(program->statics[i].type,
                     heap->statics + program->statics[i].offset))
      return false;
  for (int32_t kind = 0; kind < TCS_CELL_SIZES; kind++)
    for (TcsPage *page = heap->pages[kind]; page; page = page->next)
      for (uint32_t i = 0; i < page->count; i++)
        if (cell_at(page, i)->flags && !check_contents(cell_at(page, i)))
          return false;
  for (TcsLarge *large = heap->old_large; large; large = large->next)
    if (!check_contents(&large->block))
      return false;
  return true;
}
