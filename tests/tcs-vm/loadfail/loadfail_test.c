/* Every allocation that loading a module makes can fail: for each n, the n-th
   allocation of tvm_load returns NULL, and loading must refuse the module with
   an error (and tvm_free must release what it took), until n is past the
   allocations a load makes and the module loads. Linked with
   -Wl,--wrap=malloc,--wrap=calloc,--wrap=realloc (GNU ld), so every allocation
   of the VM goes through the wrappers below. Prints one line per module. */
#include "../../../src/tcs-vm/tcsvm.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

void *__real_malloc(size_t n);
void *__real_calloc(size_t n, size_t size);
void *__real_realloc(void *p, size_t n);

/* The allocations left before the one that fails (-1: none fails) */
static long left = -1;

static int fails(void) { return left >= 0 && left-- == 0; }

void *__wrap_malloc(size_t n) { return fails() ? NULL : __real_malloc(n); }

void *__wrap_calloc(size_t n, size_t size) {
  return fails() ? NULL : __real_calloc(n, size);
}

void *__wrap_realloc(void *p, size_t n) {
  return fails() ? NULL : __real_realloc(p, n);
}

static uint8_t *read_file(const char *path, size_t *size) {
  FILE *f = fopen(path, "rb");
  if (!f)
    return NULL;
  fseek(f, 0, SEEK_END);
  long n = ftell(f);
  fseek(f, 0, SEEK_SET);
  uint8_t *bytes = (uint8_t *)malloc((size_t)n);
  if (bytes && fread(bytes, 1, (size_t)n, f) != (size_t)n) {
    free(bytes);
    bytes = NULL;
  }
  fclose(f);
  *size = (size_t)n;
  return bytes;
}

int main(int argc, char **argv) {
  for (int m = 1; m < argc; m++) {
    size_t size;
    uint8_t *bytes = read_file(argv[m], &size);
    if (!bytes)
      return 2;
    for (long n = 0;; n++) {
      TvmConfig config = {0};
      TvmVm *vm = tvm_new(&config);
      if (!vm)
        return 2;
      left = n;
      TvmStatus st = tvm_load(vm, bytes, size);
      int failed = left < 0;
      left = -1;
      if (!failed) {
        if (st != TVM_OK) {
          fprintf(stderr, "%s: %s\n", argv[m], tvm_error(vm));
          return 1;
        }
        tvm_free(vm);
        break;
      }
      if (st == TVM_OK || !tvm_error(vm)[0]) {
        fprintf(stderr, "%s: allocation %ld failed, but loading %s\n", argv[m],
                n, st == TVM_OK ? "succeeded" : "gave no error");
        return 1;
      }
      tvm_free(vm);
    }
    free(bytes);
    const char *name = strrchr(argv[m], '/');
    printf("%s: refused at every failed allocation, then loaded\n",
           name ? name + 1 : argv[m]);
  }
  return 0;
}
