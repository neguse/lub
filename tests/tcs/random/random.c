// Runs every game of a program that tests/tcs/random wrote:
// `random <frames> <seconds>` those of the C that is linked in, and with
// HOST_VM `random <module> <frames> <seconds> [watched]`. No game may take
// longer than the seconds.
//
// Each game has a heap and a process of its own, so whatever one of them does
// harms no other. In front of what it prints stands a line of \1 and its name.
// A bug ends only the frame that it is in.
#include "tcs_heap.h"

#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/time.h>
#include <sys/wait.h>
#include <unistd.h>

#ifdef HOST_VM
#include "tcs_vm.h"
#endif

enum { MOST_NEW = 1 << 26 }; // bytes that a frame may make

static void say(const TcsStop *stop) {
  printf("stopped: %s\n", stop->text);
  if (stop->caller_count == 0)
    return;
  const char *file = strrchr(stop->callers[0].at.path, '/');
  printf("  at %s:%d\n", file ? file + 1 : stop->callers[0].at.path,
         (int)stop->callers[0].at.line);
}

static int play(const TcsProgram *program, const TcsGame *game, int frames,
                bool is_watched) {
  TcsHeap *heap = tcs_heap_new(program, NULL);
  // All that is not in use any more is given back after each call.
  tcs_stress(heap, true);
  heap->new_most = MOST_NEW;
#ifdef HOST_VM
  if (is_watched &&
      !tcs_vm_watch(heap, (const char *[]){""}, 1, TCS_LINES | TCS_COSTS))
    return 1;
#else
  (void)is_watched;
#endif
  if (!tcs_start(heap) || !tcs_game_make(heap, game) ||
      !tcs_game_init(heap, game)) {
    say(tcs_stopped(heap));
    return 0;
  }
  for (int i = 0; i < frames; i++) {
    if (!tcs_game_frame(heap, game, 0.125f))
      say(tcs_stopped(heap));
    if (!tcs_heap_check(heap)) {
      printf("the heap is broken\n");
      return 0;
    }
    fflush(stdout);
  }
  return 0;
}

#ifdef HOST_VM
static TcsProgram *load(const char *path) {
  FILE *file = fopen(path, "rb");
  if (!file)
    return NULL;
  fseek(file, 0, SEEK_END);
  size_t size = (size_t)ftell(file);
  rewind(file);
  uint8_t *bytes = malloc(size);
  size = fread(bytes, 1, size, file);
  fclose(file);
  char *why = NULL;
  TcsProgram *program = tcs_vm_load(bytes, size, NULL, 0, &why);
  free(bytes);
  if (!program)
    fprintf(stderr, "%s: %s\n", path, why ? why : "out of memory");
  return program;
}
#endif

int main(int argc, char **argv) {
#ifdef HOST_VM
  TcsProgram *program = argc > 2 ? load(argv[1]) : NULL;
  if (!program)
    return 2;
  argv++;
  argc--;
#else
  const TcsProgram *program = &tcs_program;
#endif
  if (argc < 3)
    return 2;
  int frames = atoi(argv[1]);
  int seconds = atoi(argv[2]);
  bool is_watched = argc > 3;
  int32_t count = 0;
  const TcsGame *games = tcs_games(program, &count);
  for (int32_t i = 0; i < count; i++) {
    printf("\1%.*s\n", (int)strcspn(games[i].name, "."), games[i].name);
    fflush(stdout);
    pid_t child = fork();
    if (child == 0) {
      // The signal of the clock ends a game that has no end.
      setitimer(ITIMER_VIRTUAL, &(struct itimerval){.it_value = {seconds, 0}},
                NULL);
      int end = play(program, &games[i], frames, is_watched);
      fflush(stdout);
      _exit(end);
    }
    int end = 0;
    waitpid(child, &end, 0);
    if (WIFSIGNALED(end) && WTERMSIG(end) == SIGVTALRM)
      printf("too long\n");
    else if (WIFSIGNALED(end))
      printf("died: %s\n", strsignal(WTERMSIG(end)));
    else if (WEXITSTATUS(end) != 0)
      printf("died: ends with %d\n", WEXITSTATUS(end));
  }
#ifdef HOST_VM
  tcs_vm_unload(program);
#endif
  return 0;
}
