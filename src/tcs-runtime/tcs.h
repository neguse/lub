// What a TinyC# program, the tcs VM, the engine and an extension written in C
// know about each other.
//
// A program lies in memory the same way under the VM and as the C of `tcs c`,
// and both reach C through the same functions. So the glue of the engine, an
// extension and the player are written once.
#ifndef TCS_H
#define TCS_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

// ---- Values

// clang-format off
//   bool                         bool
//   byte                         uint8_t
//   int, an enum                 int32_t
//   long                         int64_t
//   float, double                float, double
//   string                       TcsString *, never NULL
//   a class, an interface        a pointer to the object, never NULL
//   List<T>                      TcsList *, never NULL
//   Func<...>                    TcsFunc *, NULL only where the declaration says Func<...>?
//   a record struct, a tuple     a struct with one member for each part, in their order; without parts it holds one unused byte
//   T? where T is a pointer      the pointer, NULL for null
//   T? of anything else          struct { int32_t has; T value; }
//   a union                      struct { int32_t which; union { one member for each case } of; }; a boxed case is a pointer to its value
//
// An object is a struct with one member for each field, in their order.
// clang-format on

typedef struct TcsString {
  int32_t count;
  char bytes[]; // UTF-8, and a NUL behind the last one
} TcsString;

typedef struct TcsList {
  int32_t count, space;
  void *items; // one directly behind the other, each as its type lies in memory
} TcsList;

typedef struct TcsFunc TcsFunc;

// ---- Types as data: for the collector, for looking at a running program, for
// saving its state and for a reload

typedef enum TcsKind {
  TCS_NONE,
  TCS_BOOL,
  TCS_BYTE,
  TCS_INT,
  TCS_LONG,
  TCS_FLOAT,
  TCS_DOUBLE,
  TCS_STRING,
  TCS_ENUM,
  TCS_VALUE,
  TCS_MAYBE,
  TCS_UNION,
  TCS_CLASS,
  TCS_INTERFACE,
  TCS_LIST,
  TCS_FUNC,
} TcsKind;

typedef struct TcsType TcsType;

// A name of an enum, a part of a record struct or a tuple, the value of a T?, a
// case of a union, a field of a class, a class that implements an interface.
typedef struct TcsMember {
  const char *name;    // of a case and of a class, the name of its type
  const TcsType *type; // NULL for a name of an enum
  uint32_t offset;     // from the start of the value or the object
  int32_t number;      // of a name of an enum
  bool is_boxed;       // of a case
} TcsMember;

struct TcsType {
  const char
      *name; // whole: "Cave.Cell", "TinySystem.List<Cave.Cell>", "Cave.Cell?"
  TcsKind kind;
  uint32_t size, align; // of a value where it is kept; for a string, an object,
                        // a list and a Func that is a pointer
  uint32_t object_size; // of a class
  bool has_pointers;    // a value of it can hold a pointer into the heap
  const TcsType *of;    // List<T> and T?: T
  const TcsMember *members;
  int32_t member_count;
};

static inline bool tcs_is_pointer(const TcsType *type) {
  return type->kind == TCS_STRING || type->kind == TCS_CLASS ||
         type->kind == TCS_INTERFACE || type->kind == TCS_LIST ||
         type->kind == TCS_FUNC;
}

// ---- A program that runs: its statics, its objects, and the place where it
// stands. One thread at a time may use it.

typedef struct TcsHeap TcsHeap;

// What the host gave when it made the heap.
void *tcs_host(TcsHeap *heap);

// ---- C that a program calls: a `partial` method of a library file
//
// `into` is where the result goes, unused without one. arguments[i] points to
// argument i. Both are as described above, with the types of the declaration,
// which `types` holds again. An instance method gets its object first.
//
// Nothing is collected while the program runs, only when the call of the host
// has returned. So a pointer stays good through the whole call, and what C
// keeps beyond it, it copies.

typedef struct TcsSignature {
  const TcsType *result;
  const TcsType *const *parameters;
  int32_t parameter_count;
} TcsSignature;

typedef void (*TcsNative)(TcsHeap *heap, void *into, void *const *arguments,
                          const TcsSignature *types);

// The name is the namespace, the type and the method: Lub_Gfx_DrawMesh.
typedef struct TcsExternal {
  const char *name;
  TcsNative call;
} TcsExternal;

// A string of its own from bytes that are UTF-8. What is not becomes U+FFFD.
TcsString *tcs_string(TcsHeap *heap, const char *bytes, int32_t count);
TcsString *tcs_string_z(TcsHeap *heap, const char *text);

// A list with room for `count` items, which the caller fills in. `type` is the
// type of the list.
TcsList *tcs_list(TcsHeap *heap, const TcsType *type, int32_t count);

// An object of a class whose fields the caller fills in, every one of them.
void *tcs_object(TcsHeap *heap, const TcsType *type);

// After a pointer, or a value with one in it, was put into an object or a list
// that was there before this call.
void tcs_stored(TcsHeap *heap, void *object_or_list);

// Calls a Func that the program handed over. It is good until the function that
// got it returns. False when a bug stopped it: then `into` is zero, and the
// program stops as soon as the function that got the Func returns.
bool tcs_call_func(TcsHeap *heap, TcsFunc *func, void *into,
                   void *const *arguments);

// Stops the program for a bug: the call of the host ends at once and gets the
// text and the place. Never returns.
#if defined(__GNUC__) || defined(__clang__)
__attribute__((noreturn, cold, format(printf, 2, 3)))
#elif defined(_MSC_VER)
__declspec(noreturn)
#endif
void tcs_stop(TcsHeap *heap, const char *format, ...);

// ---- The host: whoever starts the program

typedef struct TcsProgram TcsProgram;

typedef struct TcsGame {
  const char *name; // whole: "Cave.Game"
  int32_t make, init, frame;
} TcsGame;

// The program that `tcs c` wrote into the C file that is linked in. The VM
// gives others (tcs_vm.h).
extern const TcsProgram tcs_program;

const TcsGame *tcs_games(const TcsProgram *program, int32_t *count);
bool tcs_has_main(const TcsProgram *program);

// The heap of one run of the program. Its statics have no values yet.
TcsHeap *tcs_heap_new(const TcsProgram *program, void *host);
void tcs_heap_free(TcsHeap *heap);

// Where the lines go that the program writes, each without its end. `host` is
// what tcs_heap_new got. NULL, as in the beginning: to the standard output.
typedef void (*TcsWriter)(void *host, const char *line, int32_t count);
void tcs_on_write(TcsHeap *heap, TcsWriter write);

// Each of these runs the program and comes back when it is done. False when a
// bug stopped it; tcs_stopped says which. The state stays as it was at that
// moment, and the host may go on calling.
//
// tcs_start gives the statics their initial values. Nothing else runs before it
// has gone well once. tcs_game_make makes the object of the game, with the
// initial values of its fields. Its Init and its Frame need it.
bool tcs_start(TcsHeap *heap);
bool tcs_game_make(TcsHeap *heap, const TcsGame *game);
bool tcs_game_init(TcsHeap *heap, const TcsGame *game);
bool tcs_game_frame(TcsHeap *heap, const TcsGame *game, float dt);
bool tcs_main(TcsHeap *heap);

// A stretch of a source file, and the line and column of its first byte,
// from 1.
typedef struct TcsPlace {
  const char *path;
  int32_t start, end, line, column;
} TcsPlace;

typedef struct TcsCaller {
  const char *function; // whole: "Cave.World.Step"
  TcsPlace at;
} TcsCaller;

typedef struct TcsStop {
  const char *text;
  const TcsCaller *callers; // the function that stopped first. The VM knows all
                            // of them, the C of `tcs c` only the first
  int32_t caller_count;
} TcsStop;

// The bug that ended the last call that gave false. Good until the next call.
const TcsStop *tcs_stopped(TcsHeap *heap);

// Every call ends by giving back what the program does not need any more. After
// tcs_clear_later it does not: a host that is waited for calls tcs_clear when
// it has time, on any thread, while nothing else uses the heap. The next call
// may come without it, and needs more memory then.
void tcs_clear_later(TcsHeap *heap);
void tcs_clear(TcsHeap *heap);

#ifdef __cplusplus
}
#endif
#endif
