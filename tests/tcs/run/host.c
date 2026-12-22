// Runs the program that `tcs c` wrote: `program [times]`. Main runs that many
// times, one after the other with the same statics, and with more than one run
// everything that is not in use is given back in between. Of a game it is that
// many calls of Frame, behind the one of Init. A bug ends only the call that it
// is in. Its text and its place go to stderr, and the program ends with 3.
//
// `program short` ends the memory at one place after the other instead, and
// looks after each stop whether everything that is in use is still whole.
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

// The initial values, and Init of the game if there is one.
static bool start(TcsHeap *heap, const TcsGame *game) {
  return tcs_start(heap) &&
         (!game || (tcs_game_make(heap, game) && tcs_game_init(heap, game)));
}

static bool run(TcsHeap *heap, const TcsGame *game) {
  return game ? tcs_game_frame(heap, game, 0.125f) : tcs_main(heap);
}

// Leaves room for so many bytes of new things in the next call.
static void leave_room(TcsHeap *heap, size_t bytes) {
  (void)tcs_string_z(heap, "so that there is a chunk");
  if ((size_t)(heap->room_end - heap->room) > bytes)
    heap->room_end = heap->room + bytes;
  heap->new_most = 1;
}

static bool stays_whole(const TcsProgram *program, const TcsGame *game,
                        size_t bytes) {
  int calls = 0;
  TcsHeap *heap = tcs_heap_new(program, &calls);
  leave_room(heap, bytes);
  bool is_whole = tcs_start(heap) || tcs_heap_check(heap);
  heap->new_most = 0;
  if (is_whole && start(heap, game)) {
    leave_room(heap, bytes);
    (void)run(heap, game);
    is_whole = tcs_heap_check(heap);
  }
  tcs_heap_free(heap);
  return is_whole;
}

static int run_short(const TcsProgram *program, const TcsGame *game) {
  for (size_t bytes = 0; bytes < 1 << 18; bytes += 8 + bytes / 64 * 8)
    if (!stays_whole(program, game, bytes)) {
      fprintf(stderr, "the heap is broken with room for %zu bytes\n", bytes);
      return 4;
    }
  return 0;
}

static int run_times(const TcsProgram *program, const TcsGame *game,
                     int times) {
  int calls = 0; // for engine.c
  TcsHeap *heap = tcs_heap_new(program, &calls);
  if (!heap) {
    fprintf(stderr, "out of memory\n");
    return 2;
  }
  tcs_stress(heap, times > 1);
  int end = 0;
  if (!start(heap, game)) {
    say(tcs_stopped(heap));
    times = 0;
    end = 3;
  }
  for (int i = 0; i < times; i++) {
    if (!run(heap, game)) {
      say(tcs_stopped(heap));
      end = 3;
    }
    if (times > 1 && !tcs_heap_check(heap)) {
      fprintf(stderr, "the heap is broken\n");
      end = 4;
      break;
    }
  }
  tcs_heap_free(heap);
  return end;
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
  if (games != 1)
    game = NULL;
  const char *how = argc > 1 ? argv[1] : "1";
  int end = strcmp(how, "short") == 0 ? run_short(program, game)
                                      : run_times(program, game, atoi(how));
#ifdef HOST_VM
  tcs_vm_unload(program);
#endif
  return end;
}
