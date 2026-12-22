// Runs the program that `tcs c` wrote, from its Main to the end. A bug that
// stops it goes to stderr, and the program ends with 3.
#include "tcs.h"

#include <stdio.h>

int main(void) {
  if (!tcs_has_main(&tcs_program)) {
    fprintf(stderr, "no Main\n");
    return 2;
  }
  TcsHeap *heap = tcs_heap_new(&tcs_program, NULL);
  if (!heap) {
    fprintf(stderr, "out of memory\n");
    return 2;
  }
  bool is_done = tcs_start(heap) && tcs_main(heap);
  fflush(stdout);
  if (!is_done) {
    const TcsStop *stop = tcs_stopped(heap);
    fprintf(stderr, "stopped: %s\n", stop->text);
    for (int32_t i = 0; i < stop->caller_count; i++)
      fprintf(stderr, "  at %s (%s:%d:%d)\n", stop->callers[i].function,
              stop->callers[i].at.path, (int)stop->callers[i].at.line,
              (int)stop->callers[i].at.column);
  }
  tcs_heap_free(heap);
  return is_done ? 0 : 3;
}
