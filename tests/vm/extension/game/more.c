// Built into More.so, which lub does not look for before the game has written
// More.ref.cs.
#include <lub/lub_extension.h>

LUB_NATIVE(More_Twice) {
  (void)heap;
  (void)types;
  *(int32_t *)into = *(int32_t *)arguments[0] * 2;
}

LUB_EXTENSION(More, LUB_FUNCTION(More_Twice))
