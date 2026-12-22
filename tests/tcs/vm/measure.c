// How long an edit of a running program takes: `measure <rounds> <files>`,
// where each file is what steps/Steps.cs wrote for one kind of edit: a program,
// the edit, and the way back.
#include "tcs_vm.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

typedef struct Times {
  double *all;
  int count;
} Times;

static double now(void) {
  struct timespec time;
  clock_gettime(CLOCK_MONOTONIC, &time);
  return (double)time.tv_sec * 1e3 + (double)time.tv_nsec / 1e6;
}

static void add(Times *times, double since) {
  times->all[times->count++] = now() - since;
}

static int by_size(const void *a, const void *b) {
  double one = *(const double *)a, other = *(const double *)b;
  return (one > other) - (one < other);
}

static void show(const char *name, const char *what, Times *times) {
  qsort(times->all, (size_t)times->count, sizeof(double), by_size);
  printf("%-10s %-24s min %7.3f  median %7.3f  max %7.3f ms\n", name, what,
         times->all[0], times->all[times->count / 2],
         times->all[times->count - 1]);
  times->count = 0;
}

static void check(bool is_good, const char *why) {
  if (is_good)
    return;
  printf("%s\n", why ? why : "?");
  exit(1);
}

typedef struct Step {
  uint8_t *bytes;
  size_t size;
} Step;

int main(int argc, char **argv) {
  int rounds = argc > 1 ? atoi(argv[1]) : 0;
  if (rounds < 1 || argc < 3)
    return 2;
  Times first, patch, reload, run;
  first.count = patch.count = reload.count = run.count = 0;
  first.all = calloc((size_t)rounds * 2, sizeof(double));
  patch.all = calloc((size_t)rounds * 2, sizeof(double));
  reload.all = calloc((size_t)rounds * 2, sizeof(double));
  run.all = calloc((size_t)rounds * 2, sizeof(double));
  for (int i = 2; i < argc; i++) {
    FILE *file = fopen(argv[i], "rb");
    check(file, argv[i]);
    Step steps[3];
    size_t own, whole;
    for (int k = 0; k < 3; k++) {
      check(fscanf(file, "step %zu %zu", &own, &whole) == 2, argv[i]);
      fgetc(file);
      steps[k] = (Step){malloc(own), own};
      check(fread(steps[k].bytes, 1, own, file) == own, argv[i]);
      fseek(file, (long)whole, SEEK_CUR);
    }
    fclose(file);
    char *slash = strrchr(argv[i], '/'), *name = slash ? slash + 1 : argv[i];
    name[strcspn(name, ".")] = 0;

    char *why = NULL;
    TcsProgram *program = NULL;
    for (int k = 0; k < rounds && i == 2; k++) {
      if (program)
        tcs_vm_unload(program);
      double since = now();
      program = tcs_vm_load(steps[0].bytes, steps[0].size, NULL, 0, &why);
      add(&first, since);
      check(program, why);
    }
    if (i == 2)
      show("-", "the first load", &first);
    else
      program = tcs_vm_load(steps[0].bytes, steps[0].size, NULL, 0, &why);
    check(program, why);
    TcsHeap *heap = tcs_heap_new(program, NULL);
    check(heap && tcs_start(heap), "it does not start");
    for (int k = 0; k < 3; k++)
      check(tcs_main(heap), "Main stops");
    if (i == 2)
      printf("the state has %zu bytes in %zu things\n",
             tcs_memory(heap)->old_bytes, tcs_memory(heap)->old_blocks);
    for (int k = 0; k < rounds * 2; k++) {
      const Step *step = &steps[1 + k % 2];
      double since = now();
      TcsProgram *next = tcs_vm_patch(program, step->bytes, step->size, &why);
      add(&patch, since);
      check(next, why);
      since = now();
      check(tcs_vm_reload(heap, next), tcs_why(heap));
      add(&reload, since);
      since = now();
      check(tcs_main(heap), "Main stops");
      add(&run, since);
      tcs_vm_unload(program);
      program = next;
    }
    show(name, "the Patch", &patch);
    show(name, "the state", &reload);
    show(name, "Main after it", &run);
    tcs_heap_free(heap);
    tcs_vm_unload(program);
    for (int k = 0; k < 3; k++)
      free(steps[k].bytes);
  }
  free(first.all);
  free(patch.all);
  free(reload.all);
  free(run.all);
  return 0;
}
