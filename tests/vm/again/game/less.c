// Built into Less.so, which the game puts beside the Less.ref.cs of child/.
#include <lub/lub_extension.h>

LUB_NATIVE(Less_Half) {
  (void)heap;
  (void)types;
  *(int32_t *)into = *(int32_t *)arguments[0] / 2;
}

LUB_EXTENSION(Less, LUB_FUNCTION(Less_Half))
