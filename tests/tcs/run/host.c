// Runs the program that `tcs c` wrote: `program [times]`. Main runs that many
// times, one after the other with the same statics, and with more than one run
// everything that is not in use is given back in between. Of a game it is that
// many calls of Frame, behind the one of Init. A bug ends only the call that it
// is in. Its text and its place go to stderr, and the program ends with 3.
//
// With HOST_VM it runs the module that `tcs vm` wrote: `program <module>
// [times]`.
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

#ifdef HOST_VM
#include "tcs_vm.h"

extern const TcsExternal toy_externals[];
extern const int32_t toy_external_count;

static TcsProgram *load(const char *path) {
  static uint8_t bytes[1 << 22];
  FILE *file = fopen(path, "rb");
  size_t size = file ? fread(bytes, 1, sizeof bytes, file) : 0;
  if (file)
    fclose(file);
  char *why = NULL;
  TcsProgram *program =
      tcs_vm_load(bytes, size, toy_externals, toy_external_count, &why);
  if (!program)
    fprintf(stderr, "%s: %s\n", path, why ? why : "out of memory");
  return program;
}
#endif

int main(int argc, char **argv) {
#ifdef HOST_VM
  TcsProgram *program = argc > 1 ? load(argv[1]) : NULL;
  if (!program)
    return 2;
  argc--;
  argv++;
#else
  const TcsProgram *program = &tcs_program;
#endif
  int32_t games = 0;
  const TcsGame *game = tcs_games(program, &games);
  if (!tcs_has_main(program) && games != 1) {
    fprintf(stderr, "no Main and no game\n");
    return 2;
  }
  int calls = 0; // for engine.c
  TcsHeap *heap = tcs_heap_new(program, &calls);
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
#ifdef HOST_VM
  tcs_vm_unload(program);
#endif
  return end;
}
