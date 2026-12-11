/* Heap walker (docs/tcs/object-model.md §7). The VM and tcs2c use the same
   code. The walker follows the reference locations inside a value by looking
   only at the type descriptors. The layout of object containers (arrays / List
   / Dictionary) is owned by the implementation (to be aligned in M-4), which
   passes the values inside to this walker. */
#ifndef TCS_WALK_H
#define TCS_WALK_H

#include "tcs_model.h"

/* Called for each reference location (the sink for GC marking, re-pointing
 * during migration, and snapshot writing) */
typedef void (*TcsRefFn)(void *ctx, void **slot);

/* Reference locations inside the value base of type t (a class payload or a
 * struct value) */
TCS_MODEL_API void tcs_walk_value(const TcsType *t, char *base, TcsRefFn fn,
                                  void *ctx);

/* n elements (element kind and type, size). Elements of arrays / List, values
 * of Dictionary */
TCS_MODEL_API void tcs_walk_elems(const TcsType *types, uint8_t kind,
                                  uint16_t type, uint32_t size, char *data,
                                  uint32_t n, TcsRefFn fn, void *ctx);

#endif
