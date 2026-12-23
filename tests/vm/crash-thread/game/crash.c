// Built into Crash.so. Its function starts a thread that ends the process with
// SIGSEGV, and does not return.
#include <lub/lub_extension.h>
#include <pthread.h>
#include <signal.h>

static void *crash(void *unused) {
  raise(SIGSEGV);
  return unused;
}

LUB_NATIVE(Crash_Elsewhere) {
  (void)heap;
  (void)into;
  (void)arguments;
  (void)types;
  pthread_t thread;
  pthread_create(&thread, NULL, crash, NULL);
  pthread_join(thread, NULL);
}

LUB_EXTENSION(Crash, LUB_FUNCTION(Crash_Elsewhere))
