// The table that library.cmake writes.
#ifndef VM_LIBRARY_H
#define VM_LIBRARY_H

#include "tcs.h"

typedef struct LibraryFunction {
  const char *name;
  // The type of the result and those of the parameters, one behind the other: v
  // nothing, b bool, y byte, i int, l long, f float, d double, s string, o an
  // object of any class, L before the type of the items a list, ? before a type
  // a T?, ( ) around the types of its parts a tuple.
  const char *types;
  TcsNative call;
} LibraryFunction;

// Behind the last one stands one without a name.
extern const LibraryFunction library_functions[];

#endif
