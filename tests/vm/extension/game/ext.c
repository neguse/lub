// Built into Ext.so.
#include <lub/lub_extension.h>
#include <string.h>

LUB_NATIVE(Ext_Add) {
  (void)heap;
  (void)types;
  *(int32_t *)into = *(int32_t *)arguments[0] + *(int32_t *)arguments[1];
}

LUB_NATIVE(Ext_Greet) {
  (void)types;
  const TcsString *name = *(TcsString **)arguments[0];
  char text[128];
  int size = snprintf(text, sizeof text, "hello %s", name->bytes);
  *(TcsString **)into = name->count ? tcs_string(heap, text, size) : NULL;
}

typedef struct Pair {
  int32_t id;
  TcsString *name;
} Pair;

LUB_NATIVE(Ext_Pairs) {
  int32_t count = *(int32_t *)arguments[0];
  if (count < 0)
    tcs_stop(heap, "Ext.Pairs: there is no list of %d", (int)count);
  TcsList *list = tcs_list(heap, types->result, count);
  for (int32_t i = 0; i < count; i++)
    ((Pair *)list->items)[i] =
        (Pair){i, tcs_string_z(heap, i % 2 ? "odd" : "even")};
  *(TcsList **)into = list;
}

LUB_NATIVE(Ext_RealPath) {
  (void)types;
  char path[1024];
  const TcsString *of = *(TcsString **)arguments[0];
  bool is_there = lub_real_path(heap, of->bytes, path, sizeof path);
  *(TcsString **)into = tcs_string_z(heap, is_there ? path : "nowhere");
}

LUB_EXTENSION(Ext, LUB_FUNCTION(Ext_Add), LUB_FUNCTION(Ext_Greet),
              LUB_FUNCTION(Ext_Pairs), LUB_FUNCTION(Ext_RealPath))
