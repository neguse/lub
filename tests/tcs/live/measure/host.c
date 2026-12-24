// The C of Host.ref.cs and Clock.ref.cs, and the loop that calls Main until it
// has printed what it measured: `measure <edits of each kind> <files ...>`.
#include "tcs_heap.h"

#include <stdio.h>
#include <stdlib.h>
#include <time.h>

#define NATIVE(name)                                                           \
  void name(TcsHeap *heap, void *into, void *const *arguments,                 \
            const TcsSignature *types);                                        \
  void name(TcsHeap *heap, void *into, void *const *arguments,                 \
            const TcsSignature *types)
#define UNUSED (void)heap, (void)into, (void)arguments, (void)types
#define TEXT(number) ((*(TcsString **)arguments[number])->bytes)

static int count;
static char **words;
static bool done;

NATIVE(Machine_Host_Arguments) {
  UNUSED;
  TcsList *all = tcs_list(heap, types->result, count - 1);
  for (int i = 1; i < count; i++)
    ((TcsString **)all->items)[i - 1] = tcs_string_z(heap, words[i]);
  *(TcsList **)into = all;
}

NATIVE(Machine_Host_ReadOrNull) {
  UNUSED;
  *(TcsList **)into = NULL;
  FILE *file = fopen(TEXT(0), "rb");
  if (!file)
    return;
  fseek(file, 0, SEEK_END);
  long size = ftell(file);
  rewind(file);
  if (size >= 0) {
    TcsList *bytes = tcs_list(heap, types->result->of, (int32_t)size);
    if (fread(bytes->items, 1, (size_t)size, file) == (size_t)size)
      *(TcsList **)into = bytes;
  }
  fclose(file);
}

NATIVE(Machine_Host_Error) {
  UNUSED;
  fprintf(stderr, "%s\n", TEXT(0));
}

NATIVE(Machine_Clock_Now) {
  UNUSED;
  struct timespec now;
  clock_gettime(CLOCK_PROCESS_CPUTIME_ID, &now);
  *(double *)into = (double)now.tv_sec * 1e3 + (double)now.tv_nsec / 1e6;
}

// Only the last call of Main asks for it.
NATIVE(Machine_Clock_Memory) {
  UNUSED;
  *(int32_t *)into = (int32_t)(heap->memory.old_bytes >> 10);
  done = true;
}

int main(int argc, char **argv) {
  count = argc;
  words = argv;
  TcsHeap *heap = tcs_heap_new(&tcs_program, NULL);
  bool runs = heap && tcs_start(heap);
  while (runs && !done)
    runs = tcs_main(heap);
  if (!runs) {
    const TcsStop *stop = heap ? tcs_stopped(heap) : NULL;
    fprintf(stderr, "stopped: %s\n  at %s:%d %s\n",
            stop ? stop->text : "out of memory",
            stop ? stop->callers[0].at.path : "",
            stop ? (int)stop->callers[0].at.line : 0,
            stop ? stop->callers[0].function : "");
    return 3;
  }
  tcs_heap_free(heap);
  return 0;
}
