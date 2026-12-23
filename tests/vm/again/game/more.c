// Built into More.so, which the game puts beside the More.ref.cs of child/.
#include <lub/lub_extension.h>

LUB_NATIVE(More_Twice) {
  (void)heap;
  (void)types;
  *(int32_t *)into = *(int32_t *)arguments[0] * 2;
}

LUB_EXTENSION(More, LUB_FUNCTION(More_Twice))
