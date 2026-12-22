// Runs the program that `tcs c` wrote: `program [times]`. Main runs that many
// times, one after the other with the same statics, and with more than one run
// everything that is not in use is given back in between. Of a game it is that
// many calls of Frame, behind the one of Init. A bug ends only the call that it
// is in. Its text and its place go to stderr, and the program ends with 3.
#include "tcs_heap.h"

#include <stdio.h>
#include <stdlib.h>

static void say(const TcsStop *stop) {
  fflush(stdout);
  fprintf(stderr, "stopped: %s\n", stop->text);
  if (stop->caller_count == 0)
    return;
  const char *file = strrchr(stop->callers[0].at.path, '/');
  fprintf(stderr, "  at %s:%d\n", file ? file + 1 : stop->callers[0].at.path,
          (int)stop->callers[0].at.line);
}

int main(int argc, char **argv) {
  int32_t games = 0;
  const TcsGame *game = tcs_games(&tcs_program, &games);
  if (!tcs_has_main(&tcs_program) && games != 1) {
    fprintf(stderr, "no Main and no game\n");
    return 2;
  }
  int calls = 0; // for engine.c
  TcsHeap *heap = tcs_heap_new(&tcs_program, &calls);
  if (!heap) {
    fprintf(stderr, "out of memory\n");
    return 2;
  }
  int times = argc > 1 ? atoi(argv[1]) : 1;
  tcs_stress(heap, times > 1);
  int end = 0;
  if (!tcs_start(heap) || (games == 1 && !tcs_game_start(heap, game))) {
    say(tcs_stopped(heap));
    times = 0;
    end = 3;
  }
  for (int i = 0; i < times; i++) {
    if (!(games == 1 ? tcs_game_frame(heap, game, 0.125f) : tcs_main(heap))) {
      say(tcs_stopped(heap));
      end = 3;
    }
    if (times > 1 && !tcs_heap_check(heap)) {
      fprintf(stderr, "the heap is broken\n");
      return 4;
    }
  }
  tcs_heap_free(heap);
  return end;
}
