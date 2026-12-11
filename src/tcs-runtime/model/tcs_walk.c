/* Implementation of tcs_walk.h (docs/tcs/object-model.md §7). */
#include "tcs_walk.h"

TCS_MODEL_API void tcs_walk_value(const TcsType *t, char *base, TcsRefFn fn,
                                  void *ctx) {
  for (uint32_t k = 0; k < t->nleaves; k++)
    if (t->leaves[k].kind == TCS_K_REF)
      fn(ctx, (void **)(base + t->leaves[k].offset));
}

TCS_MODEL_API void tcs_walk_elems(const TcsType *types, uint8_t kind,
                                  uint16_t type, uint32_t size, char *data,
                                  uint32_t n, TcsRefFn fn, void *ctx) {
  if (kind == TCS_K_REF) {
    for (uint32_t i = 0; i < n; i++)
      fn(ctx, (void **)(data + (size_t)i * size));
  } else if (kind == TCS_K_STRUCT) {
    const TcsType *st = &types[type];
    for (uint32_t i = 0; i < n; i++)
      tcs_walk_value(st, data + (size_t)i * size, fn, ctx);
  }
}
