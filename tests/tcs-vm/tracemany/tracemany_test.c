/* A module made with tcs vm --trace from a program with more assignment value
   locations than 16 bits number (the runner writes the program). Runs
   Game.Main, takes the recorded values, and prints how many locations it got
   and the first and last two of them by line: each location records its value,
   the ones past the 65536th too. */
#include "../../../src/tcs-vm/tcsvm.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef struct Value {
  uint32_t line;
  char label[16], text[16];
} Value;

static Value *values;
static uint32_t nvalues, capvalues;

static void take(void *user, const char *file, uint32_t line, uint32_t col,
                 const char *label, const char *text) {
  (void)user;
  (void)file;
  (void)col;
  if (nvalues == capvalues) {
    capvalues = capvalues ? capvalues * 2 : 1024;
    values = (Value *)realloc(values, capvalues * sizeof(Value));
    if (!values)
      exit(2);
  }
  Value *v = &values[nvalues++];
  v->line = line;
  snprintf(v->label, sizeof v->label, "%s", label);
  snprintf(v->text, sizeof v->text, "%s", text);
}

static int by_line(const void *a, const void *b) {
  uint32_t x = ((const Value *)a)->line, y = ((const Value *)b)->line;
  return x < y ? -1 : x > y;
}

int main(int argc, char **argv) {
  if (argc < 2)
    return 2;
  FILE *f = fopen(argv[1], "rb");
  if (!f)
    return 2;
  fseek(f, 0, SEEK_END);
  long size = ftell(f);
  fseek(f, 0, SEEK_SET);
  uint8_t *bytes = (uint8_t *)malloc((size_t)size);
  if (!bytes || fread(bytes, 1, (size_t)size, f) != (size_t)size)
    return 2;
  fclose(f);
  TvmConfig config = {0};
  TvmVm *vm = tvm_new(&config);
  if (tvm_load(vm, bytes, (size_t)size) != TVM_OK) {
    fprintf(stderr, "%s\n", tvm_error(vm));
    return 1;
  }
  if (tvm_call(vm, tvm_find(vm, "Game.Main"), NULL, 0, NULL, 0) != TVM_OK) {
    fprintf(stderr, "%s\n", tvm_error(vm));
    return 1;
  }
  tvm_trace_take_values(vm, take, NULL);
  qsort(values, nvalues, sizeof(Value), by_line);
  printf("values %u\n", (unsigned)nvalues);
  for (uint32_t i = 0; i < nvalues; i++)
    if (i < 2 || i + 2 >= nvalues)
      printf("%u %s = %s\n", (unsigned)values[i].line, values[i].label,
             values[i].text);
  tvm_free(vm);
  free(values);
  free(bytes);
  return 0;
}
