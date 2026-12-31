// The inside of a heap: what the runtime, the tcs VM and the C of `tcs c`
// share. The engine and extensions get by with tcs.h.
//
// Everything new is put one behind the other into chunks. When the outermost
// call of the host has returned, what the statics still reach is copied out
// into the old generation, and the chunks are used again. So nothing moves and
// nothing goes away while the program runs, and no one has to say which
// registers hold pointers. What is old stays where it is; it is marked and
// swept when enough was added to it.
#ifndef TCS_HEAP_H
#define TCS_HEAP_H

#include "tcs.h"
#include "tcs_state.h"

#include <setjmp.h>
#include <string.h>

#if defined(__GNUC__) || defined(__clang__)
#define TCS_COLD __attribute__((noinline, cold))
#define TCS_LIKELY(x) __builtin_expect(!!(x), 1)
#define TCS_UNLIKELY(x) __builtin_expect(!!(x), 0)
#else
#define TCS_COLD
#define TCS_LIKELY(x) (x)
#define TCS_UNLIKELY(x) (x)
#endif

#ifdef __cplusplus
extern "C" {
#endif

// ---- What stands before everything in the heap: before an object, a list, the
// items of a list, a string, and the value of a boxed case.

enum {
  TCS_OLD = 1,       // in the old generation
  TCS_DIRTY = 2,     // old, and written to since the last call of the host
  TCS_MARKED = 4,    // reached by the collection under way
  TCS_MOVED = 8,     // copied out: `moved` is where to
  TCS_LARGE = 16,    // has memory of its own, and so never moves
  TCS_ITEMS = 32,    // the items of a list; `type` is that of the list
  TCS_CONSTANT = 64, // a string of the program itself, outside the heap
  TCS_NUMBER = 8     // above these bits a walk keeps a number, 0 between walks
};

typedef struct TcsBlock {
  union {
    const TcsType *type; // NULL for a constant string
    void *moved;
    uint64_t align;
  } of;
  uint32_t id; // of an object: 0 until someone asks
  uint32_t flags;
} TcsBlock;

#define TCS_BLOCK(pointer) ((TcsBlock *)(void *)(pointer) - 1)

// ---- The program, as `tcs c` writes it out and as the VM makes it from a
// module

typedef struct TcsStatic {
  const char *name; // whole: "Cave.Game.score"
  const TcsType *type;
  uint32_t offset; // in TcsHeap.statics
  bool is_readonly;
  const char *file; // where it is declared. The C of `tcs c` does not say it
} TcsStatic;

struct TcsProgram {
  const TcsType *types; // by their numbers; those of Plain stand first
  int32_t type_count;
  const TcsStatic *statics;
  int32_t static_count;
  uint32_t statics_size;
  const TcsGame *games;
  int32_t game_count;
  int32_t main; // -1 without one
  // Gives every static its initial value, in their order.
  void (*start)(TcsHeap *heap);
  // Runs a function to its end: one that a TcsGame names, or `main`.
  void (*call)(TcsHeap *heap, int32_t function, void *into,
               void *const *arguments);
  // Where a stop can happen, by TcsHeap.place. NULL for the VM, which has
  // `callers`.
  const TcsCaller *places;
  // Fills in TcsStop.callers when the program stops. NULL for the C of `tcs c`.
  void (*callers)(TcsHeap *heap, TcsStop *stop);
  // Register number `local` of the function that was called `frame` calls
  // before the last one. NULL behind the last.
  char *(*local)(TcsHeap *heap, int32_t frame, int32_t local, const char **name,
                 const TcsType **type);
  // The outermost call of the host is over, and what is new is still where it
  // was. May be NULL.
  void (*ended)(TcsHeap *heap);
  // What the VM keeps for one heap: made and given back together with it.
  bool (*attach)(TcsHeap *heap);
  void (*detach)(TcsHeap *heap);
};

// A Func. It lives where the call it is handed to was made from, never in the
// heap. What stands behind these two is the business of whoever made it.
struct TcsFunc {
  void (*call)(TcsHeap *heap, TcsFunc *func, void *into,
               void *const *arguments);
  uint32_t result_size;
};

// ---- The heap

// A way back out of the program: to the host, or to a function of the engine
// that called a Func.
typedef struct TcsEntry {
  jmp_buf back;
  struct TcsEntry *outer;
} TcsEntry;

typedef struct TcsChunk TcsChunk;
typedef struct TcsLarge TcsLarge;
typedef struct TcsPage TcsPage;

enum { TCS_CELL = 16, TCS_CELL_SIZES = 32 }; // cells of 16, 32, ... 512 bytes
enum { TCS_LARGE_SIZES = 16 }; // from 32 KB on, each twice the one before

struct TcsHeap {
  char *room, *room_end; // the next new thing goes here
  char *looked_at; // `room` at the last tcs_new_at. What ends there does not
                   // become longer where it stands
  char *statics;   // laid out as TcsProgram.statics says
  int32_t place;   // where the C of `tcs c` stands, set before it calls C that
                   // may stop
  bool stopping; // a Func that C called has stopped. Whoever called that C goes
                 // on with tcs_stop_on
  const TcsProgram *program;
  void *host;
  TcsWriter write; // NULL: to the standard output
  void *runner;    // what the VM keeps for this heap
  TcsEntry *entry;

  uint32_t last_id;
  TcsChunk *chunks, *chunk; // all, and the one that `room` is in
  TcsLarge *new_large, *old_large;
  TcsLarge *spare_large[TCS_LARGE_SIZES]; // by the last call, for the next one
  TcsPage *pages[TCS_CELL_SIZES];
  TcsBlock *free_cells[TCS_CELL_SIZES];
  TcsBlock **dirty;
  int32_t dirty_count, dirty_space;
  TcsBlock **pending; // copied or marked, not yet looked into
  int32_t pending_count, pending_space;
  uint32_t *watched; // ids
  TcsBlock **watched_blocks;
  int32_t watched_count, watched_space;
  size_t new_in_full;           // in the chunks before `chunk` and in new_large
  size_t old_added, old_enough; // collect the old generation when the first
                                // reaches the second
  size_t new_most; // more than this in one call is a stop. 0: no limit
  TcsMemory memory;
  bool stress;
  bool started; // the statics have values
  bool clears_later;
  bool paused; // the call of the host is not over yet (tcs_vm.h). What is new
               // stays where it is
  TcsCollects collects; // of tcs_on_collect

  // What tcs_save works out about the program the first time.
  void *forms;
  uint64_t fingerprint;

  char *why; // of tcs_why
  TcsStop stop;
  bool has_stopped;
  char *stop_text;
  size_t stop_space;
};

// The slow way to new memory: the current chunk is full, or the thing is large.
void *tcs_take_slowly(TcsHeap *heap, const TcsType *type, size_t size);

// Memory for something new, with what was in it before. `type` is that of the
// object, the list, the string or the boxed value.
static inline void *tcs_take(TcsHeap *heap, const TcsType *type, size_t size) {
  size_t whole = (sizeof(TcsBlock) + size + 7) & ~(size_t)7;
  if (TCS_UNLIKELY(whole > (size_t)(heap->room_end - heap->room)))
    return tcs_take_slowly(heap, type, size);
  TcsBlock *block = (TcsBlock *)(void *)heap->room;
  heap->room += whole;
  block->of.type = type;
  block->id = 0;
  block->flags = 0;
  return block + 1;
}

// Remembers an old object or list that was written to.
void tcs_dirty(TcsHeap *heap, TcsBlock *block);

// tcs_stored, for where it has to be fast.
static inline void tcs_wrote(TcsHeap *heap, void *object_or_list) {
  TcsBlock *block = TCS_BLOCK(object_or_list);
  if (TCS_UNLIKELY((block->flags & (TCS_OLD | TCS_DIRTY)) == TCS_OLD))
    tcs_dirty(heap, block);
}

static inline const TcsType *tcs_type_of(const void *object) {
  return TCS_BLOCK(object)->of.type;
}

static inline const TcsType *tcs_string_type(const TcsHeap *heap) {
  return &heap->program->types[TCS_STRING];
}

// A number for an object that is its own as long as it lives, through a reload
// and a saved state too. Never 0.
static inline uint32_t tcs_id(TcsHeap *heap, void *object) {
  TcsBlock *block = TCS_BLOCK(object);
  if (block->id == 0)
    block->id = ++heap->last_id;
  return block->id;
}

// ---- Lists

// A place in what is new, and what was made behind it: each block with its
// header, in the order in which they were made. Only before the collection that
// the end of the call brings. The items of a list have in `id` for how many
// there is room.
typedef struct TcsNewAt {
  TcsChunk *chunk;
  char *room;
  TcsLarge *large;
} TcsNewAt;
static inline TcsNewAt tcs_new_at(TcsHeap *heap) {
  heap->looked_at = heap->room;
  return (TcsNewAt){heap->chunk, heap->room, heap->new_large};
}
// The bytes of a block that is new, with its header.
size_t tcs_block_size(const TcsBlock *block);
void tcs_each_new(TcsHeap *heap, TcsNewAt from,
                  void (*take)(void *context, TcsBlock *block, size_t size),
                  void *context);

// A string of `count` bytes for the caller to write. The NUL behind them stands
// already.
TcsString *tcs_string_space(TcsHeap *heap, size_t count);
// A list with room for `space` items, none of them there yet.
TcsList *tcs_list_space(TcsHeap *heap, const TcsType *type, int32_t space);
// Writes the item of `size` bytes `count` times, which is above 0.
void tcs_fill(void *items, const void *item, size_t size, int32_t count);

// A list of `count` times the item, without items when `count` is not above 0.
// It is here so that a C compiler that knows the count knows it of the list.
static inline TcsList *tcs_list_filled(TcsHeap *heap, const TcsType *type,
                                       const void *item, int32_t count) {
  TcsList *list = tcs_list_space(heap, type, count);
  if (count > 0) {
    tcs_fill(list->items, item, type->of->size, count);
    list->count = count;
  }
  return list;
}

// Makes room for `more` items behind the last one.
void tcs_list_grow(TcsHeap *heap, TcsList *list, int32_t more);
// Opens a gap at `at`, which is not checked, and gives its place. The caller
// fills it, and calls tcs_wrote.
void *tcs_list_gap(TcsHeap *heap, TcsList *list, int32_t at);
// Takes the item number `at` out, which is not checked.
void tcs_list_close(TcsList *list, int32_t at);
// All items of `from`, as many as it has now, behind those of `list`.
void tcs_list_append(TcsHeap *heap, TcsList *list, const TcsList *from);
// The memory of all items of `from` behind the items of a list of float, one
// for each 4 bytes. An item of `from` takes whole words and holds no pointer.
void tcs_list_append_memory(TcsHeap *heap, TcsList *floats,
                            const TcsList *from);

// ---- Calls and stops

typedef void TcsBody(TcsHeap *heap, void *context, void *into,
                     void *const *arguments);

// Calls the program from the outside. False when a bug stopped it.
bool tcs_enter(TcsHeap *heap, TcsBody *body, void *context, void *into,
               void *const *arguments);

// The two halves of it, for who has to put things in order before what nobody
// holds goes away.
bool tcs_try(TcsHeap *heap, TcsBody *body, void *context, void *into,
             void *const *arguments);
void tcs_finish(TcsHeap *heap);

// Goes on with a stop that a function of the engine lay in between of. To be
// called when `stopping` is set behind a call of such a function.
#if defined(__GNUC__) || defined(__clang__)
__attribute__((noreturn, cold))
#elif defined(_MSC_VER)
__declspec(noreturn)
#endif
void tcs_stop_on(TcsHeap *heap);

// ---- Collecting

// What happens after the outermost call. Only for a heap that nothing runs in.
void tcs_collect(TcsHeap *heap, bool all);
// Collects everything after each call and gives all memory back that is not in
// use, so that a pointer nobody knew of shows at once.
void tcs_stress(TcsHeap *heap, bool on);
// For tests: false when something that is in use lies where nothing in use may
// lie.
bool tcs_heap_check(TcsHeap *heap);

// Copies a block out of the new things or takes a new one, straight into the
// old generation. For a reload and for loading a state, which build what will
// be old anyway. NULL when there is no memory.
void *tcs_take_old(TcsHeap *heap, const TcsType *type, size_t size,
                   uint32_t flags);

// A heap that nothing can run in, to put things into that are for `heap`. It
// has the host of `heap`, and the same limit for what is new.
TcsHeap *tcs_heap_aside(const TcsHeap *heap, const TcsProgram *program);

// A state that tcs_save wrote under `program`, in a heap aside, with an eye on
// what `heap` keeps one on. NULL when the bytes are none; then tcs_why of
// `heap` says why.
TcsHeap *tcs_load_aside(TcsHeap *heap, const TcsProgram *program,
                        const uint8_t *bytes, size_t size);

// Puts everything that `from` holds, its program too, in the place of what
// `heap` holds, and gives `from` back. What the host set stays: `host`,
// `write`, and what the VM keeps in `runner`.
void tcs_heap_replace(TcsHeap *heap, TcsHeap *from);

// The text of tcs_why.
#if defined(__GNUC__) || defined(__clang__)
__attribute__((cold, format(printf, 2, 3)))
#endif
void tcs_because(TcsHeap *heap, const char *format, ...);

// Keeps an eye on an object without keeping it alive: tcs_watched gives it as
// long as it lives, and NULL after that.
void tcs_watch(TcsHeap *heap, uint32_t id, void *object);
void tcs_unwatch(TcsHeap *heap, uint32_t id);
void *tcs_watched(TcsHeap *heap, uint32_t id);

// ---- Walking over all that is alive

// A thing, and the place that led to it first: in the thing number `holder`, or
// in the static number -1 - `holder`. In a list the offset counts from the
// first item.
typedef struct TcsFound {
  TcsBlock *block;
  size_t offset;
  int32_t holder;
  int32_t depth; // 1 in a static
} TcsFound;

typedef struct TcsWalk {
  TcsHeap *heap;
  TcsFound *found;
  int32_t count, space;
} TcsWalk;

// Finds every thing once, the ones nearest to a static first, no further away
// than `depth` and among the first `items` of a list. Strings only when they
// are asked for. What only a container of the library still holds on to, though
// it was taken out, is not found. Until tcs_walk_end, the number of a thing
// plus 1 stands in its block (TCS_NUMBER). False without memory; then nothing
// is to be ended.
bool tcs_walk(TcsHeap *heap, TcsWalk *walk, int32_t depth, int32_t items,
              bool strings);
void tcs_walk_end(TcsWalk *walk);
// A container of the library can hold on to what was taken out of it for a
// while. This gives that up. Nobody who uses the container sees a difference,
// but a method of it that is under way does.
void tcs_tidy(void *object);
// The path of a place in `holder`, behind what `into` holds. It ends with a NUL
// that `size` does not count. A value and its first part lie at the same
// offset: `type` says which one is meant, NULL the innermost one. Of a long
// path it writes the start and the end, with … in between.
void tcs_write_path(const TcsWalk *walk, int32_t holder, size_t offset,
                    const TcsType *type, TcsBytes *into);
// The value as TcsNode.text has it, in the same way.
void tcs_write_value(const TcsType *type, const char *at, TcsBytes *into);

#ifdef __cplusplus
}
#endif
#endif
