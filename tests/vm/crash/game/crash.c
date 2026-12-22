// Built into Crash.so. Its function ends the process with SIGSEGV.
#include <lub/lub_extension.h>
#include <signal.h>

LUB_NATIVE(Crash_Now) {
  (void)heap;
  (void)into;
  (void)arguments;
  (void)types;
  raise(SIGSEGV);
}

LUB_EXTENSION(Crash, LUB_FUNCTION(Crash_Now))
