// Throwaway. Counts the calls of memcmp that compare 1024 bytes or more, and
// their bytes. LD_PRELOAD=bigcmp.so; the totals go to stderr at the end.
#define _GNU_SOURCE
#include <dlfcn.h>
#include <stdio.h>
#include <string.h>
static unsigned long long calls, bytes;
static int (*real)(const void *, const void *, size_t);
int memcmp(const void *a, const void *b, size_t n) {
  if (!real)
    real = dlsym(RTLD_NEXT, "memcmp");
  if (n >= 1024) {
    __atomic_add_fetch(&calls, 1, __ATOMIC_RELAXED);
    __atomic_add_fetch(&bytes, n, __ATOMIC_RELAXED);
  }
  return real(a, b, n);
}
__attribute__((destructor)) static void report(void) {
  fprintf(stderr, "bigcmp: %llu calls, %llu bytes\n", calls, bytes);
}
