// What library_test.c and the C that tests/tcs/library writes share.
#ifndef LIBRARY_TEST_H
#define LIBRARY_TEST_H

#include "tcs_library.h"

typedef struct Call {
  const char *name;
  TcsNative call;
  TcsSignature types;
} Call;

// tcs_string, which makes a string of bytes that may be anything
TcsString *TinySystem_Outside_Scrub(TcsHeap *heap, TcsList *bytes);

extern const TcsType types[];
extern const int32_t type_count;
extern const Call calls[];
extern const int32_t call_count;

#endif
