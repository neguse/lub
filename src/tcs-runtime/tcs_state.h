// The state of a program for tools: kept as bytes, and looked at by name.
//
// The state is what the statics hold and all that can be reached from there. It
// is saved and loaded only while the program does not run. Looking at it is
// good from C that the program calls, too.
#ifndef TCS_STATE_H
#define TCS_STATE_H

#include "tcs.h"

#ifdef __cplusplus
extern "C" {
#endif

// Why the last of the functions below that gave false did so.
const char *tcs_why(TcsHeap *heap);

// ---- Keeping it

// Bytes that grow. {0} is an empty one; `bytes` is given back with free.
typedef struct TcsBytes {
  uint8_t *bytes;
  size_t size, space;
} TcsBytes;

// Writes the whole state into `into`, whose room is used again. The bytes say
// nothing about addresses and about how this machine lays out memory. Objects
// keep their ids in them.
//
// A list of numbers that takes TCS_STATE_PART bytes or more begins at a
// multiple of it. So what changes in front of it does not move it, and two
// states of a game can be compared part by part.
bool tcs_save(TcsHeap *heap, TcsBytes *into);
#define TCS_STATE_PART 4096

// Puts a state that this program has saved, in this heap or another one, in the
// place of the one the heap has. Of the program only the types and the statics
// have to be the same. False when they are not, or when the bytes are damaged:
// then nothing has changed.
bool tcs_load(TcsHeap *heap, const uint8_t *bytes, size_t size);

// ---- Looking at it
//
// A path says where a value is, as C# would write it: Cave.Game.score,
// Cave.Game.world.Enemies[2].At.X, Cave.Game.byName["a"]. What a T? holds and
// what a union holds are at the path of the T? and of the union. While the
// program is paused (tcs_vm.h), "0:hero.At" is in the local `hero` of the
// function that was called last, and "1:" stands for the one that called it.

typedef struct TcsNode {
  const char *path;
  const char *name; // the last part of the path: At, [2], ["a"]
  const char *text; // the value, short: 12, "abc", Color.Red, [3],
                    // Pos { X = 6, Y = 0 }, Enemy { Hp = 3, … }
  const char *type; // the whole name. "" for a class whose statics are inside
  uint32_t id;     // of an object: its own as long as it lives, through saving,
                   // loading and a reload. 0 for all else
  int32_t count;   // of what is inside
  bool is_outside; // the object is one of those that the path goes through
  const char *file; // of a class whose statics are inside: where it is, or NULL
} TcsNode;

typedef void (*TcsTakeNode)(void *context, const TcsNode *node);

// Hands over what is inside of `path`, from number `from` on and at most
// `count`. The path "" has the games, and then the classes that have statics
// inside; "0:" has the locals. False when the path leads nowhere.
bool tcs_look(TcsHeap *heap, const char *path, int32_t from, int32_t count,
              TcsTakeNode take, void *context);

// The value at the path alone.
bool tcs_look_at(TcsHeap *heap, const char *path, TcsTakeNode take,
                 void *context);

// Every object once, by the shortest path to it, no more than `depth` steps
// away from a static and among the first `items` of a list. Without `text`. The
// middle of a long path is … and leads nowhere.
bool tcs_objects(TcsHeap *heap, int32_t depth, int32_t items, TcsTakeNode take,
                 void *context);

// Keeps an eye on the object at the path without keeping it alive, and gives
// its id. 0 when no object is there.
uint32_t tcs_watch_at(TcsHeap *heap, const char *path);
void tcs_unwatch(TcsHeap *heap, uint32_t id);
bool tcs_is_alive(TcsHeap *heap, uint32_t id);

// Puts a value where the path leads: a number, true, false, a name of an enum,
// a text in quotes with \\ \" \n in it, null. The program goes on with it.
bool tcs_set(TcsHeap *heap, const char *path, const char *text);

// The value at the path and what is inside of it as JSON, `depth` steps down
// and with the first `items` of each list. The path "" gives all statics. An
// object has "$type" and "$id", a union has "$case", and what stands for a list
// that is deeper down has "$count". An object that is deeper down has nothing
// more than those two, and a union that has itself inside only "$case".
bool tcs_write_json(TcsHeap *heap, const char *path, int32_t depth,
                    int32_t items, TcsBytes *into);

// ---- Memory

typedef struct TcsMemory {
  size_t old_bytes; // of what stays from one call of the host to the next one,
                    // with 16 more bytes for each thing
  size_t old_blocks;
  size_t new_bytes;     // made by the last call of the host
  size_t kept_bytes;    // of these, what was still in use when it returned
  uint32_t returns;     // how often a call of the host has returned
  uint32_t collections; // how often all that stays was looked through
} TcsMemory;

const TcsMemory *tcs_memory(const TcsHeap *heap);

// Is told when the collector begins, and when it has ended. That is after each
// outermost call of the host.
typedef void (*TcsCollects)(void *host, bool begins);
void tcs_on_collect(TcsHeap *heap, TcsCollects collects);

#ifdef __cplusplus
}
#endif
#endif
