// tcs-vm-run [--stress] <module> [times]: runs the Main of a program, once or
// more, with the same statics. A bug ends only the run that it is in. Its text
// and its place go to stderr, and the exit code is 3. With --stress everything
// that is not in use is given back after each run, so that a wrong pointer
// shows at once.
#include "tcs_heap.h"
#include "tcs_vm.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static uint8_t *read_file(const char *path, size_t *size) {
  FILE *file = fopen(path, "rb");
  if (!file)
    return NULL;
  size_t space = 1 << 16, count = 0;
  uint8_t *bytes = malloc(space);
  for (size_t more;
       bytes && (more = fread(bytes + count, 1, space - count, file)) > 0;) {
    count += more;
    if (count < space)
      continue;
    uint8_t *larger = realloc(bytes, space *= 2);
    if (!larger)
      free(bytes);
    bytes = larger;
  }
  fclose(file);
  *size = count;
  return bytes;
}

static void say(const TcsStop *stop) {
  fflush(stdout);
  fprintf(stderr, "stopped: %s\n", stop->text);
  for (int32_t i = 0; i < stop->caller_count; i++) {
    const TcsPlace *at = &stop->callers[i].at;
    const char *file = strrchr(at->path, '/');
    fprintf(stderr, "  at %s:%d:%d %s\n", file ? file + 1 : at->path,
            (int)at->line, (int)at->column, stop->callers[i].function);
  }
}

static int run(const TcsProgram *program, bool stress, int times) {
  TcsHeap *heap = tcs_heap_new(program, NULL);
  if (!heap) {
    fprintf(stderr, "out of memory\n");
    return 2;
  }
  tcs_stress(heap, stress);
  int code = 0;
  if (!tcs_start(heap)) {
    say(tcs_stopped(heap));
    code = 3;
    times = 0;
  }
  for (int i = 0; i < times; i++) {
    if (!tcs_main(heap)) {
      say(tcs_stopped(heap));
      code = 3;
    }
    if (stress && !tcs_heap_check(heap)) {
      fprintf(stderr, "the heap is broken\n");
      code = 4;
      break;
    }
  }
  tcs_heap_free(heap);
  return code;
}

int main(int count, char **arguments) {
  bool stress = count > 1 && strcmp(arguments[1], "--stress") == 0;
  if (stress) {
    count--;
    arguments++;
  }
  if (count != 2 && count != 3) {
    fprintf(stderr, "usage: tcs-vm-run [--stress] <module> [times]\n");
    return 2;
  }
  size_t size = 0;
  uint8_t *bytes = read_file(arguments[1], &size);
  if (!bytes) {
    fprintf(stderr, "%s can not be read\n", arguments[1]);
    return 2;
  }
  char *why;
  TcsProgram *program = tcs_vm_load(bytes, size, NULL, 0, &why);
  free(bytes);
  if (!program) {
    fprintf(stderr, "%s: %s\n", arguments[1], why ? why : "out of memory");
    free(why);
    return 2;
  }
  int code = 2;
  if (tcs_has_main(program))
    code = run(program, stress, count == 3 ? atoi(arguments[2]) : 1);
  else
    fprintf(stderr, "no Main\n");
  tcs_vm_unload(program);
  return code;
}
