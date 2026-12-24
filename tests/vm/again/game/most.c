// Built into Most.so, which the game puts in the place of the More.so that lub
// has loaded: More with one more function, and with another Twice.
#include <lub/lub_extension.h>

LUB_NATIVE(More_Twice) {
  (void)heap;
  (void)arguments;
  (void)types;
  *(int32_t *)into = 20;
}

LUB_NATIVE(More_Thrice) {
  (void)heap;
  (void)types;
  *(int32_t *)into = *(int32_t *)arguments[0] * 3;
}

LUB_EXTENSION(More, LUB_FUNCTION(More_Twice), LUB_FUNCTION(More_Thrice))
