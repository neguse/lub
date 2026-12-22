// The state of a program for tools: kept as bytes, and looked at by name.
//
// The state is what the statics hold and all that can be reached from there.
// Nothing here may be called while the program runs.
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
bool tcs_save(TcsHeap *heap, TcsBytes *into);

// Puts a state that this program has saved, in this heap or another one, in the
// place of the one the heap has. Of the program only the types and the statics
// have to be the same. False when they are not, or when the bytes are damaged:
// then nothing has changed.
bool tcs_load(TcsHeap *heap, const uint8_t *bytes, size_t size);

#ifdef __cplusplus
}
#endif
#endif
