// Built into Last.so, which takes the place of Most.so as the More.so of
// child/: a More whose Twice takes a text.
#include <lub/lub_extension.h>
#include <string.h>

LUB_NATIVE(More_Twice) {
  (void)heap;
  (void)types;
  *(int32_t *)into = (int32_t)strlen((*(TcsString **)arguments[0])->bytes) * 2;
}

LUB_EXTENSION(More, LUB_FUNCTION(More_Twice))
