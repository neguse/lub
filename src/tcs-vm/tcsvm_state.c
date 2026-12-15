/* Saving and loading state (docs/tcs/vm-design.md §13.4).
   Writes statics and the objects reachable from them into a byte array that
   does not depend on addresses or layout. The reader is another VM (even in
   another process); it recreates the objects and stores them into statics.

   Byte array (little endian):
     u32 magic, u32 version
     Type table: u32 count, then per type: name, u8 kind, shape
       class / struct: u8 whether it has a host value, u32 field count, then per
         field: name, location
       array / List: element location
       Dictionary: key location, value location
       box: u8 element kind
     Function table (the functions of the saved closures, and the lambdas the
       lambdas among them are made in): u32 count, then per function: name, u32
       fingerprint of a lambda's content (its body and the lambdas it makes; 0
       for any other function), u32 number of lambdas in its enclosing function
       (0 if it is not a lambda), then for arguments, return values and
       captures each: u16 count and the locations
     Object headers: u32 count, then per object: u32 type, u32 count (elements
       for arrays, List, and Dictionary, bytes for string, captures for
       closure), the bytes for string, the u32 function for closure
     Object contents: in the same order as the headers
     statics: u32 count, then per static: name, location, value
     Inspection serial numbers: u32 count, then per pair: u32 object index, u64
       serial number (only objects that inspection assigned a number to)
   A location is u8 kind, u32 struct type (structs only, otherwise all ones),
   and for references the declared type name ("" when untyped). Values: int and
   float are 4 bytes, bool is 1 byte, references are u32 (object index + 1; 0 is
   null), structs are in field order. Names are a u32 length and bytes.

   Loading turns the type table and the function table into the descriptors a
   module has, and maps them onto the current module with the rule reload uses
   (runtime/model/tcs_migrate): types by name, fields by name with the same
   kind and type name, closures by the rule of tcs_map_func. A class or struct
   whose shape differs is read as the state laid it out and migrated with
   tcs_migrate_value; fields that get no value from the state start at zero and
   then run their initializer. Checks that reference targets fit the type of
   their location and that closure functions fit their function type. Statics
   are not touched until the checks finish, so on rejection the state is
   unchanged. Objects held by host handles are not written (after loading, the
   handles still point to the previous objects). */
#include "tcsvm_internal.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define STATE_MAGIC 0x53534354u /* "TCSS" */
#define STATE_VERSION 5u
#define NONE 0xFFFFFFFFu
#define NAME_MAX_LEN 1024u

/* ---- Writing ---- */

typedef struct Buf {
  uint8_t *p;
  size_t n, cap;
  bool failed;
} Buf;

static void put(Buf *b, const void *data, size_t n) {
  if (b->failed)
    return;
  if (b->n + n > b->cap) {
    size_t cap = b->cap ? b->cap * 2 : 1024;
    while (cap < b->n + n)
      cap *= 2;
    uint8_t *p = (uint8_t *)realloc(b->p, cap);
    if (!p) {
      b->failed = true;
      return;
    }
    b->p = p;
    b->cap = cap;
  }
  if (n)
    memcpy(b->p + b->n, data, n);
  b->n += n;
}

static void put_u8(Buf *b, uint8_t v) { put(b, &v, 1); }

static void put_u16(Buf *b, uint16_t v) {
  uint8_t x[2] = {(uint8_t)v, (uint8_t)(v >> 8)};
  put(b, x, 2);
}

static void put_u32(Buf *b, uint32_t v) {
  uint8_t x[4] = {(uint8_t)v, (uint8_t)(v >> 8), (uint8_t)(v >> 16),
                  (uint8_t)(v >> 24)};
  put(b, x, 4);
}

static void put_u64(Buf *b, uint64_t v) {
  put_u32(b, (uint32_t)v);
  put_u32(b, (uint32_t)(v >> 32));
}

static void put_f32(Buf *b, float f) {
  uint32_t bits;
  memcpy(&bits, &f, 4);
  put_u32(b, bits);
}

static void put_str(Buf *b, const char *s) {
  size_t n = strlen(s);
  put_u32(b, (uint32_t)n);
  put(b, s, n);
}

typedef struct Save {
  TvmVm *vm;
  Buf heads, bodies, statics, types, funcs;
  uint32_t *type_at; /* VM type → state type number (NONE means not yet) */
  uint16_t *type_of; /* State type number → VM type */
  uint32_t ntypes;
  uint32_t *func_at; /* VM function → state function number + 1 (0 means not
                        yet) */
  uint32_t nfuncs;
  TcsFunc *module_funcs; /* The functions of the module (made when the first
                            closure is saved) */
  void **objs; /* Index → object (in the order found; pushed at the back,
                  written from the front) */
  uint32_t nobjs, capobjs;
  void **seen_keys; /* object → index (open addressing) */
  uint32_t *seen_vals;
  uint32_t seen_cap;
  const char *error;
  char error_buf[256];
} Save;

static uint32_t save_type(Save *sv, uint16_t t) {
  if (sv->type_at[t] == NONE) {
    sv->type_at[t] = sv->ntypes;
    sv->type_of[sv->ntypes++] = t;
  }
  return sv->type_at[t];
}

static uint32_t ptr_hash(const void *p) {
  uintptr_t x = (uintptr_t)p >> 4;
  return (uint32_t)(x ^ (x >> 16)) * 2654435761u;
}

static bool seen_grow(Save *sv) {
  uint32_t cap = sv->seen_cap ? sv->seen_cap * 2 : 1024;
  void **keys = (void **)calloc(cap, sizeof(void *));
  uint32_t *vals = (uint32_t *)malloc(cap * sizeof(uint32_t));
  if (!keys || !vals) {
    free(keys);
    free(vals);
    return false;
  }
  for (uint32_t i = 0; i < sv->seen_cap; i++) {
    if (!sv->seen_keys[i])
      continue;
    uint32_t k = ptr_hash(sv->seen_keys[i]) & (cap - 1);
    while (keys[k])
      k = (k + 1) & (cap - 1);
    keys[k] = sv->seen_keys[i];
    vals[k] = sv->seen_vals[i];
  }
  free(sv->seen_keys);
  free(sv->seen_vals);
  sv->seen_keys = keys;
  sv->seen_vals = vals;
  sv->seen_cap = cap;
  return true;
}

/* Reference value: object index + 1 (an object seen for the first time is
 * pushed at the back of the list) */
static uint32_t save_ref(Save *sv, void *p) {
  if (!p || sv->error)
    return 0;
  if (GC_BLOB(GC_HEADER(p)) || !TVM_TYPE(p)) {
    sv->error = "a reference points to a host buffer";
    return 0;
  }
  if ((sv->nobjs + 1) * 2 > sv->seen_cap && !seen_grow(sv)) {
    sv->error = "out of memory";
    return 0;
  }
  uint32_t k = ptr_hash(p) & (sv->seen_cap - 1);
  while (sv->seen_keys[k]) {
    if (sv->seen_keys[k] == p)
      return sv->seen_vals[k] + 1;
    k = (k + 1) & (sv->seen_cap - 1);
  }
  if (sv->nobjs == sv->capobjs) {
    uint32_t cap = sv->capobjs ? sv->capobjs * 2 : 1024;
    void **objs = (void **)realloc(sv->objs, cap * sizeof(void *));
    if (!objs) {
      sv->error = "out of memory";
      return 0;
    }
    sv->objs = objs;
    sv->capobjs = cap;
  }
  sv->seen_keys[k] = p;
  sv->seen_vals[k] = sv->nobjs;
  sv->objs[sv->nobjs++] = p;
  return sv->nobjs;
}

/* One value of a register or static */
static void save_slot(Save *sv, Buf *b, uint8_t kind, TvmSlot s) {
  switch (kind) {
  case TVM_K_I32:
    put_u32(b, (uint32_t)s.i);
    break;
  case TVM_K_F32:
    put_f32(b, s.f);
    break;
  case TVM_K_BOOL:
    put_u8(b, s.i ? 1 : 0);
    break;
  default:
    put_u32(b, save_ref(sv, s.p));
    break;
  }
}

/* A value inside an object (field, element) */
static void save_value(Save *sv, Buf *b, uint8_t kind, uint16_t type,
                       const char *mem) {
  switch (kind) {
  case TVM_K_I32:
  case TVM_K_F32: {
    uint32_t v;
    memcpy(&v, mem, 4);
    put_u32(b, v);
    break;
  }
  case TVM_K_BOOL:
    put_u8(b, *(const uint8_t *)mem ? 1 : 0);
    break;
  case TVM_K_REF: {
    void *p;
    memcpy(&p, mem, sizeof p);
    put_u32(b, save_ref(sv, p));
    break;
  }
  default: {
    const TvmType *st = &sv->vm->types[type];
    save_type(sv, type);
    for (uint32_t k = 0; k < st->nfields; k++)
      save_value(sv, b, st->fields[k].kind, st->fields[k].type,
                 mem + st->fields[k].offset);
    break;
  }
  }
}

/* A value location: its kind, the state type of a struct, the declared type
 * name of a reference ("" for untyped locations) */
static void save_info(Save *sv, Buf *b, uint8_t kind, uint16_t type) {
  put_u8(b, kind);
  put_u32(b, kind == TVM_K_STRUCT ? save_type(sv, type) : NONE);
  if (kind == TVM_K_REF)
    put_str(b, type < sv->vm->ntypes ? sv->vm->types[type].name : "");
}

static void save_infos(Save *sv, Buf *b, const TvmRegInfo *infos, uint16_t n) {
  put_u16(b, n);
  for (uint32_t k = 0; k < n; k++)
    save_info(sv, b, infos[k].kind, infos[k].type);
}

/* The state function number of a closure's function. What loading needs to
 * find the function in another version is written the first time, after the
 * enclosing lambdas loading maps it through (tcs_map_func) */
static uint32_t save_func(Save *sv, const TvmProto *f) {
  TvmVm *vm = sv->vm;
  uint32_t i = (uint32_t)(f - vm->funcs);
  if (!sv->module_funcs) {
    sv->module_funcs = tvm_funcs_describe(vm);
    sv->func_at = (uint32_t *)calloc(vm->nfuncs, sizeof(uint32_t));
    if (!sv->module_funcs || !sv->func_at) {
      sv->error = "out of memory";
      return 0;
    }
  }
  if (!sv->func_at[i]) {
    uint32_t outer = tcs_func_outer(sv->module_funcs, vm->nfuncs, i);
    if (outer != NONE)
      save_func(sv, &vm->funcs[outer]);
    Buf *b = &sv->funcs;
    sv->func_at[i] = ++sv->nfuncs;
    put_str(b, f->name);
    put_u32(b, f->print);
    put_u32(b, sv->module_funcs[i].lambdas);
    save_infos(sv, b, f->regs, f->nparams);
    save_infos(sv, b, f->rets, f->nret);
    save_infos(sv, b, f->caps, f->ncaps);
  }
  return sv->func_at[i] - 1;
}

static void save_object(Save *sv, void *p) {
  TvmVm *vm = sv->vm;
  const TvmType *t = TVM_TYPE(p);
  Buf *h = &sv->heads, *b = &sv->bodies;
  put_u32(h, save_type(sv, (uint16_t)(t - vm->types)));
  switch (t->tkind) {
  case TVM_T_CLASS:
    put_u32(h, 0);
    for (uint32_t k = 0; k < t->nfields; k++)
      save_value(sv, b, t->fields[k].kind, t->fields[k].type,
                 (const char *)p + t->fields[k].offset);
    if (t->flags & TCS_TYPEFLAG_HOST_VALUE)
      put_u64(b, TVM_HOST_VALUE(p));
    break;
  case TVM_T_ARRAY: {
    const TvmArray *a = (const TvmArray *)p;
    put_u32(h, (uint32_t)a->len);
    for (int32_t i = 0; i < a->len; i++)
      save_value(sv, b, t->elem_kind, t->elem_type,
                 ARR_DATA(a) + (size_t)i * t->elem_size);
    break;
  }
  case TVM_T_STRING: {
    const TvmString *s = (const TvmString *)p;
    put_u32(h, (uint32_t)s->len);
    put(h, STR_DATA(s), (size_t)s->len);
    break;
  }
  case TVM_T_LIST: {
    const TcsList *l = (const TcsList *)p;
    put_u32(h, (uint32_t)l->length);
    for (int32_t i = 0; i < l->length; i++)
      save_value(sv, b, t->elem_kind, t->elem_type,
                 (const char *)tcs_list_item(l, i));
    break;
  }
  case TVM_T_QUEUE: {
    /* The elements from the first */
    const TcsQueue *q = (const TcsQueue *)p;
    put_u32(h, (uint32_t)tcs_queue_count(q));
    for (int32_t i = q->head; i < q->items.length; i++)
      save_value(sv, b, t->elem_kind, t->elem_type,
                 (const char *)tcs_list_item(&q->items, i));
    break;
  }
  case TVM_T_DICT:
  case TVM_T_SET: {
    /* The keys (and values) in order */
    const TcsDict *d = (const TcsDict *)p;
    put_u32(h, (uint32_t)d->count);
    for (int32_t i = 0; i < d->used; i++) {
      const TcsDictEntry *e = tcs_dict_entry(d, i);
      if (!e->live)
        continue;
      save_slot(sv, b, t->key_kind, tvm_key_slot(d, e->key));
      if (t->tkind == TVM_T_DICT)
        save_value(sv, b, t->elem_kind, t->elem_type,
                   (const char *)tcs_dict_value(d, i));
    }
    break;
  }
  case TVM_T_FUNC: {
    const TvmClosure *c = (const TvmClosure *)p;
    put_u32(h, c->ncaps);
    put_u32(h, save_func(sv, c->proto));
    for (uint32_t k = 0; k < c->ncaps; k++)
      save_slot(sv, b, c->proto->caps[k].kind, CLO_CAPS(c)[k]);
    break;
  }
  case TVM_T_BOX:
    put_u32(h, 0);
    save_slot(sv, b, t->elem_kind, ((const TvmBox *)p)->value);
    break;
  default:
    sv->error = "an object has a type that cannot be saved";
    break;
  }
}

static void save_type_shape(Save *sv, uint32_t i) {
  const TvmType *t = &sv->vm->types[sv->type_of[i]];
  Buf *b = &sv->types;
  put_str(b, t->name);
  put_u8(b, t->tkind);
  switch (t->tkind) {
  case TVM_T_CLASS:
  case TVM_T_STRUCT:
    put_u8(b, t->flags & TCS_TYPEFLAG_HOST_VALUE ? 1 : 0);
    put_u32(b, t->nfields);
    for (uint32_t k = 0; k < t->nfields; k++) {
      put_str(b, t->fields[k].name);
      save_info(sv, b, t->fields[k].kind, t->fields[k].type);
    }
    break;
  case TVM_T_SET:
    save_info(sv, b, t->key_kind, t->key_type);
    break;
  case TVM_T_DICT:
    save_info(sv, b, t->key_kind, t->key_type);
    /* fallthrough */
  case TVM_T_ARRAY:
  case TVM_T_LIST:
  case TVM_T_QUEUE:
    save_info(sv, b, t->elem_kind, t->elem_type);
    break;
  case TVM_T_BOX:
    put_u8(b, t->elem_kind);
    break;
  default:
    break;
  }
}

static bool at_frame_boundary(TvmVm *vm, const char *what) {
  if (!vm->nfuncs) {
    tvm_set_error(vm, "%s needs a loaded module", what);
    return false;
  }
  if (vm->ftop != vm->frames || vm->depth || vm->npins || vm->nstruct_pins) {
    tvm_set_error(vm, "%s runs only at a frame boundary", what);
    return false;
  }
  if (!vm->own_heap) {
    tvm_set_error(vm, "%s does not support a shared heap", what);
    return false;
  }
  return true;
}

TvmStatus tvm_state_save(TvmVm *vm, uint8_t **bytes, size_t *size) {
  *bytes = NULL;
  *size = 0;
  vm->error[0] = '\0';
  if (!at_frame_boundary(vm, "tvm_state_save"))
    return TVM_LOAD_ERROR;
  Save sv = {0};
  sv.vm = vm;
  uint32_t nt = vm->ntypes ? vm->ntypes : 1;
  sv.type_at = (uint32_t *)malloc(nt * sizeof(uint32_t));
  sv.type_of = (uint16_t *)malloc(nt * sizeof(uint16_t));
  if (!sv.type_at || !sv.type_of)
    sv.error = "out of memory";
  else
    for (uint32_t i = 0; i < nt; i++)
      sv.type_at[i] = NONE;
  if (!sv.error) {
    put_u32(&sv.statics, vm->nstatic_fields);
    for (uint32_t i = 0; i < vm->nstatic_fields; i++) {
      const TvmStaticField *f = &vm->static_fields[i];
      put_str(&sv.statics, f->name);
      save_info(&sv, &sv.statics, f->kind, f->type);
      if (f->kind != TVM_K_STRUCT) {
        save_slot(&sv, &sv.statics, f->kind, vm->statics[f->slot]);
        continue;
      }
      const TvmType *st = &vm->types[f->type];
      for (uint32_t k = 0; k < st->nleaves; k++)
        save_slot(&sv, &sv.statics, st->leaves[k].kind,
                  vm->statics[f->slot + k]);
    }
  }
  for (uint32_t i = 0; i < sv.nobjs && !sv.error; i++)
    save_object(&sv, sv.objs[i]);
  for (uint32_t i = 0; i < sv.ntypes && !sv.error; i++)
    save_type_shape(&sv, i);
  Buf out = {0};
  if (!sv.error) {
    put_u32(&out, STATE_MAGIC);
    put_u32(&out, STATE_VERSION);
    put_u32(&out, sv.ntypes);
    put(&out, sv.types.p, sv.types.n);
    put_u32(&out, sv.nfuncs);
    put(&out, sv.funcs.p, sv.funcs.n);
    put_u32(&out, sv.nobjs);
    put(&out, sv.heads.p, sv.heads.n);
    put(&out, sv.bodies.p, sv.bodies.n);
    put(&out, sv.statics.p, sv.statics.n);
    /* Carries the serial numbers assigned by inspection (so that the same
     * individual gets the same id where it is loaded) */
    uint32_t nids = 0;
    for (uint32_t i = 0; i < sv.nobjs; i++)
      if (tvm_debug_id_peek(vm, sv.objs[i]))
        nids++;
    put_u32(&out, nids);
    for (uint32_t i = 0; i < sv.nobjs; i++) {
      uint64_t id = tvm_debug_id_peek(vm, sv.objs[i]);
      if (!id)
        continue;
      put_u32(&out, i);
      put_u64(&out, id);
    }
    if (out.failed || sv.types.failed || sv.funcs.failed || sv.heads.failed ||
        sv.bodies.failed || sv.statics.failed)
      sv.error = "out of memory";
  }
  free(sv.types.p);
  free(sv.funcs.p);
  free(sv.func_at);
  free(sv.module_funcs);
  free(sv.heads.p);
  free(sv.bodies.p);
  free(sv.statics.p);
  free(sv.type_at);
  free(sv.type_of);
  free(sv.objs);
  free(sv.seen_keys);
  free(sv.seen_vals);
  if (sv.error) {
    free(out.p);
    tvm_set_error(vm, "tvm_state_save: %s", sv.error);
    return TVM_LOAD_ERROR;
  }
  *bytes = out.p;
  *size = out.n;
  return TVM_OK;
}

void tvm_state_free(uint8_t *bytes) { free(bytes); }

/* ---- Reading ---- */

typedef struct StaticValue {
  uint32_t slot;
  TvmSlot value;
} StaticValue;

typedef struct Load {
  TvmVm *vm;
  TcsReader r;
  /* The version that wrote the state, as descriptors: the types the state
     describes (ntypes of them, laid out like the types of the VM), followed by
     the types it only names (tkind 0; up to nall) */
  TcsType *types;
  uint32_t ntypes, nall, captypes;
  TcsFunc *funcs; /* Functions of the saved closures and their enclosing
                     lambdas */
  uint32_t nfuncs;
  char **names; /* Every name read (the descriptors point into these) */
  uint32_t nnames, capnames;
  TcsMap map;        /* The state's types → the types of the VM */
  uint32_t *func_to; /* The state's functions → the functions of the VM */
  uint32_t nobjs;
  void **objs;
  uint32_t *obj_types; /* State type number of each object */
  uint32_t *counts;
  StaticValue *statics;
  uint32_t nstatics, capstatics;
  /* A value laid out as its type in the state (before it is migrated), and a
   * struct static laid out as its current type */
  char *old_value, *new_value;
  size_t old_cap, new_cap;
  bool failed;
} Load;

static bool lfail(Load *ld, const char *fmt, const char *what) {
  if (!ld->failed) {
    char msg[512];
    snprintf(msg, sizeof msg, fmt, what);
    tvm_set_error(ld->vm, "tvm_state_load: %s", msg);
    ld->failed = true;
  }
  return false;
}

static uint64_t rd_u64(TcsReader *r) {
  uint64_t lo = tcs_rd_u32(r);
  return lo | ((uint64_t)tcs_rd_u32(r) << 32);
}

/* Reads a name. The returned string lives as long as the Load. NULL on failure
 */
static const char *rd_name(Load *ld) {
  uint32_t n = tcs_rd_u32(&ld->r);
  if (ld->r.bad || n >= NAME_MAX_LEN || (size_t)(ld->r.end - ld->r.p) < n) {
    lfail(ld, "%s", "truncated state");
    return NULL;
  }
  if (ld->nnames == ld->capnames) {
    uint32_t cap = ld->capnames ? ld->capnames * 2 : 64;
    char **names = (char **)realloc(ld->names, cap * sizeof(char *));
    if (names) {
      ld->names = names;
      ld->capnames = cap;
    }
  }
  char *name = ld->nnames < ld->capnames ? (char *)malloc(n + 1) : NULL;
  if (!name) {
    lfail(ld, "%s", "out of memory");
    return NULL;
  }
  memcpy(name, ld->r.p, n);
  name[n] = '\0';
  ld->r.p += n;
  ld->names[ld->nnames++] = name;
  return name;
}

/* The state type that is only the name of a declared type (TCS_NO_TYPE for ""
 * and on failure). The same name gives the same type */
static uint16_t named_type(Load *ld, const char *name) {
  if (!name[0])
    return TCS_NO_TYPE;
  for (uint32_t i = ld->ntypes; i < ld->nall; i++)
    if (strcmp(ld->types[i].name, name) == 0)
      return (uint16_t)i;
  if (ld->nall == ld->captypes) {
    uint32_t cap = ld->captypes * 2 + 16;
    TcsType *types = cap < TCS_NO_TYPE
                         ? (TcsType *)realloc(ld->types, cap * sizeof(TcsType))
                         : NULL;
    if (!types) {
      lfail(ld, "%s", "too many types");
      return TCS_NO_TYPE;
    }
    memset(types + ld->captypes, 0, (cap - ld->captypes) * sizeof(TcsType));
    ld->types = types;
    ld->captypes = cap;
  }
  ld->types[ld->nall].name = name;
  return (uint16_t)ld->nall++;
}

/* Reads the (kind, type) of a value location: a struct type by its state type
 * number, the declared type of a reference by its name */
static bool rd_info(Load *ld, TcsInfo *info) {
  info->kind = tcs_rd_u8(&ld->r);
  uint32_t st = tcs_rd_u32(&ld->r);
  info->type = TCS_NO_TYPE;
  if (ld->r.bad || info->kind > TVM_K_STRUCT)
    return lfail(ld, "%s", "truncated state");
  if (info->kind == TVM_K_STRUCT) {
    if (st >= ld->ntypes)
      return lfail(ld, "%s", "a value has a bad type");
    info->type = (uint16_t)st;
  } else if (info->kind == TVM_K_REF) {
    const char *name = rd_name(ld);
    if (!name)
      return false;
    info->type = named_type(ld, name);
  }
  return !ld->failed;
}

/* Reads the type table of the state into descriptors and lays them out */
static bool load_types(Load *ld) {
  ld->ntypes = tcs_rd_u32(&ld->r);
  if (!tcs_rd_count_ok(&ld->r, ld->ntypes, 5) || ld->ntypes >= TCS_NO_TYPE)
    return lfail(ld, "%s", "truncated state");
  ld->nall = ld->captypes = ld->ntypes;
  ld->types = (TcsType *)calloc(ld->ntypes ? ld->ntypes : 1, sizeof(TcsType));
  if (!ld->types)
    return lfail(ld, "%s", "out of memory");
  for (uint32_t i = 0; i < ld->ntypes; i++) {
    const char *name = rd_name(ld);
    if (!name)
      return false;
    uint8_t tkind = tcs_rd_u8(&ld->r);
    TcsInfo elem = {0, TCS_NO_TYPE}, key = {0, TCS_NO_TYPE};
    /* A name-only type added while reading the fields can move ld->types, so
     * the entry is written through ld->types[i] each time */
    ld->types[i].name = name;
    ld->types[i].tkind = tkind;
    switch (tkind) {
    case TVM_T_CLASS:
    case TVM_T_STRUCT: {
      uint8_t host = tcs_rd_u8(&ld->r);
      uint32_t nfields = tcs_rd_u32(&ld->r);
      if (!tcs_rd_count_ok(&ld->r, nfields, 9) || nfields > 0xFFFF)
        return lfail(ld, "%s", "truncated state");
      TcsField *fields =
          (TcsField *)calloc(nfields ? nfields : 1, sizeof(TcsField));
      if (!fields)
        return lfail(ld, "%s", "out of memory");
      ld->types[i].flags = host ? TCS_TYPEFLAG_HOST_VALUE : 0;
      ld->types[i].fields = fields;
      ld->types[i].nfields = (uint16_t)nfields;
      for (uint32_t k = 0; k < nfields; k++) {
        TcsInfo info;
        if (!(fields[k].name = rd_name(ld)) || !rd_info(ld, &info))
          return false;
        fields[k].kind = info.kind;
        fields[k].type = info.type;
      }
      break;
    }
    case TVM_T_SET:
      if (!rd_info(ld, &key))
        return false;
      break;
    case TVM_T_DICT:
      if (!rd_info(ld, &key))
        return false;
      /* fallthrough */
    case TVM_T_ARRAY:
    case TVM_T_LIST:
    case TVM_T_QUEUE:
      if (!rd_info(ld, &elem))
        return false;
      break;
    case TVM_T_BOX:
      elem.kind = tcs_rd_u8(&ld->r);
      break;
    case TVM_T_STRING:
    case TVM_T_FUNC:
      break;
    default:
      return lfail(ld, "type %s cannot be loaded", name);
    }
    ld->types[i].elem_kind = elem.kind;
    ld->types[i].elem_type = elem.type;
    ld->types[i].key_kind = key.kind;
    ld->types[i].key_type = key.type;
    if (ld->r.bad)
      return lfail(ld, "%s", "truncated state");
  }
  return true;
}

static TcsInfo *rd_infos(Load *ld, uint16_t *count) {
  *count = tcs_rd_u16(&ld->r);
  TcsInfo *infos = (TcsInfo *)calloc(*count ? *count : 1, sizeof(TcsInfo));
  if (!tcs_rd_count_ok(&ld->r, *count, 5) || !infos) {
    lfail(ld, "%s", "truncated state");
    free(infos);
    *count = 0;
    return NULL;
  }
  for (uint32_t k = 0; k < *count && !ld->failed; k++)
    rd_info(ld, &infos[k]);
  return infos;
}

/* Reads the functions of the saved closures into descriptors */
static bool load_funcs(Load *ld) {
  uint32_t n = tcs_rd_u32(&ld->r);
  if (!tcs_rd_count_ok(&ld->r, n, 18))
    return lfail(ld, "%s", "truncated state");
  ld->funcs = (TcsFunc *)calloc(n ? n : 1, sizeof(TcsFunc));
  ld->func_to = (uint32_t *)calloc(n ? n : 1, sizeof(uint32_t));
  if (!ld->funcs || !ld->func_to)
    return lfail(ld, "%s", "out of memory");
  ld->nfuncs = n;
  for (uint32_t i = 0; i < n && !ld->failed; i++) {
    TcsFunc *f = &ld->funcs[i];
    if (!(f->name = rd_name(ld)))
      return false;
    f->print = tcs_rd_u32(&ld->r);
    f->lambdas = tcs_rd_u32(&ld->r);
    f->params = rd_infos(ld, &f->nparams);
    f->rets = rd_infos(ld, &f->nrets);
    f->caps = rd_infos(ld, &f->ncaps);
  }
  return !ld->failed;
}

/* Maps the version that wrote the state onto the module of the VM with the
   rule reload uses (runtime/model/tcs_migrate). A type the state describes must
   have a type here that it can become, and the function of a saved closure
   must have a function here */
static bool load_map(Load *ld) {
  TvmVm *vm = ld->vm;
  char msg[NAME_MAX_LEN + 64];
  const char *err =
      tcs_model_layout(ld->types, ld->nall, (uint32_t)sizeof(TvmObject),
                       (uint32_t)sizeof(void *));
  if (!err)
    err = tcs_map_types(ld->types, ld->nall, vm->types, vm->ntypes, &ld->map);
  if (err)
    return lfail(ld, "%s", err);
  for (uint32_t i = 0; i < ld->ntypes; i++) {
    uint32_t j = ld->map.to[i];
    if (j == NONE)
      return lfail(ld, "this version has no type %s", ld->types[i].name);
    if (ld->map.types[j].change == TCS_MAP_MISMATCH) {
      snprintf(msg, sizeof msg, "type %s %s", ld->types[i].name,
               ld->map.types[j].mismatch);
      return lfail(ld, "%s", msg);
    }
  }
  if (!ld->nfuncs)
    return true;
  TcsFunc *funcs = tvm_funcs_describe(vm);
  if (!funcs)
    return lfail(ld, "%s", "out of memory");
  for (uint32_t i = 0; i < ld->nfuncs && !ld->failed; i++) {
    ld->func_to[i] = tcs_map_func(ld->types, ld->nall, ld->funcs, ld->nfuncs, i,
                                  vm->types, vm->ntypes, funcs, vm->nfuncs);
    if (ld->func_to[i] == NONE)
      lfail(ld, "this version has no function %s with the same shape",
            ld->funcs[i].name);
  }
  free(funcs);
  return !ld->failed;
}

/* The type of the VM that state type st became */
static const TvmType *new_type(const Load *ld, uint32_t st) {
  return &ld->vm->types[ld->map.to[st]];
}

/* Whether object p can sit in a location of type (TVM_NO_TYPE means any) */
static bool ref_fits(Load *ld, uint16_t type, void *p) {
  if (!p || type == TVM_NO_TYPE)
    return true;
  if (type >= ld->vm->ntypes ||
      !tvm_is_type(ld->vm, (const TvmObject *)p, &ld->vm->types[type]))
    return lfail(ld, "a reference to %s does not fit its place",
                 TVM_TYPE(p)->name);
  return true;
}

/* Reads one value into mem, laid out as the state's type describes it (type is
 * the state type of a struct). A reference becomes the object it names */
static bool decode(Load *ld, uint8_t kind, uint16_t type, char *mem) {
  switch (kind) {
  case TVM_K_I32:
  case TVM_K_F32: {
    uint32_t v = tcs_rd_u32(&ld->r);
    memcpy(mem, &v, 4);
    break;
  }
  case TVM_K_BOOL:
    *(uint8_t *)mem = tcs_rd_u8(&ld->r) ? 1 : 0;
    break;
  case TVM_K_REF: {
    uint32_t at = tcs_rd_u32(&ld->r);
    if (ld->r.bad)
      return lfail(ld, "%s", "truncated state");
    if (at > ld->nobjs)
      return lfail(ld, "%s", "a reference is out of range");
    void *p = at ? ld->objs[at - 1] : NULL;
    memcpy(mem, &p, sizeof p);
    break;
  }
  case TVM_K_STRUCT: {
    const TcsType *st = &ld->types[type];
    for (uint32_t k = 0; k < st->nfields; k++)
      if (!decode(ld, st->fields[k].kind, st->fields[k].type,
                  mem + st->fields[k].offset))
        return false;
    break;
  }
  default:
    return lfail(ld, "%s", "a value has a kind that cannot be loaded");
  }
  return !ld->r.bad || lfail(ld, "%s", "truncated state");
}

static char *buffer(Load *ld, char **buf, size_t *cap, size_t size) {
  if (size > *cap) {
    char *p = (char *)realloc(*buf, size);
    if (!p) {
      lfail(ld, "%s", "out of memory");
      return NULL;
    }
    *buf = p;
    *cap = size;
  }
  memset(*buf, 0, size);
  return *buf;
}

/* Reads a value of class / struct state type st (the fields in the state's
   order) into dst, a zero-filled value of the type it became. A type whose
   shape differs is read as the state laid it out and then migrated like a
   reload migrates it (tcs_migrate_value). Checks that the references fit their
   new places */
static bool load_fields(Load *ld, uint32_t st, char *dst) {
  const TcsType *ot = &ld->types[st];
  const TvmType *nt = new_type(ld, st);
  bool same = ld->map.types[ld->map.to[st]].change == TCS_MAP_SAME;
  char *mem = same ? dst : buffer(ld, &ld->old_value, &ld->old_cap, ot->size);
  if (!mem)
    return false;
  for (uint32_t k = 0; k < ot->nfields; k++)
    if (!decode(ld, ot->fields[k].kind, ot->fields[k].type,
                mem + ot->fields[k].offset))
      return false;
  if (!same)
    tcs_migrate_value(&ld->map, ot, mem, nt, dst);
  for (uint32_t k = 0; k < nt->nleaves; k++)
    if (nt->leaves[k].kind == TVM_K_REF) {
      void *p;
      memcpy(&p, dst + nt->leaves[k].offset, sizeof p);
      if (!ref_fits(ld, nt->leaves[k].type, p))
        return false;
    }
  return true;
}

/* Reads a value that is not inside a class or struct (element, key, capture,
   static) into dst: a struct of state type st, or one value that goes to a
   location of type type */
static bool load_value(Load *ld, uint8_t kind, uint32_t st, uint16_t type,
                       char *dst) {
  if (kind == TVM_K_STRUCT)
    return load_fields(ld, st, dst);
  void *p = NULL;
  if (!decode(ld, kind, TCS_NO_TYPE, dst))
    return false;
  if (kind == TVM_K_REF)
    memcpy(&p, dst, sizeof p);
  return ref_fits(ld, type, p);
}

static bool load_slot(Load *ld, uint8_t kind, uint16_t type, TvmSlot *s) {
  char mem[sizeof(void *) > 4 ? sizeof(void *) : 4];
  s->u = 0;
  if (kind > TVM_K_REF)
    return lfail(ld, "%s", "a value has a kind that cannot be loaded");
  if (!load_value(ld, kind, 0, type, mem))
    return false;
  *s = tvm_mem_to_slot(kind, mem);
  return true;
}

/* Creates an object. Contents are filled in later (only strings are filled in
 * here, because Dictionary key hashing reads them) */
static bool load_heads(Load *ld) {
  TvmVm *vm = ld->vm;
  ld->nobjs = tcs_rd_u32(&ld->r);
  if (!tcs_rd_count_ok(&ld->r, ld->nobjs, 8))
    return lfail(ld, "%s", "truncated state");
  uint32_t n = ld->nobjs ? ld->nobjs : 1;
  ld->objs = (void **)calloc(n, sizeof(void *));
  ld->obj_types = (uint32_t *)calloc(n, sizeof(uint32_t));
  ld->counts = (uint32_t *)calloc(n, sizeof(uint32_t));
  if (!ld->objs || !ld->obj_types || !ld->counts)
    return lfail(ld, "%s", "out of memory");
  for (uint32_t i = 0; i < ld->nobjs; i++) {
    uint32_t ti = tcs_rd_u32(&ld->r);
    uint32_t count = tcs_rd_u32(&ld->r);
    if (ld->r.bad || ti >= ld->ntypes)
      return lfail(ld, "%s", "truncated state");
    const TvmType *t = new_type(ld, ti);
    void *p = NULL;
    ld->obj_types[i] = ti;
    ld->counts[i] = count;
    switch (t->tkind) {
    case TVM_T_CLASS:
      p = tvm_object_new_of(vm, t);
      break;
    case TVM_T_ARRAY:
      if (count > 0x7FFFFFFF)
        return lfail(ld, "%s", "an array is too long");
      p = tvm_array_new_of(vm, t, (int32_t)count);
      break;
    case TVM_T_STRING:
      if ((size_t)(ld->r.end - ld->r.p) < count)
        return lfail(ld, "%s", "truncated state");
      p = tvm_str_new(vm, (const char *)ld->r.p, count);
      ld->r.p += count;
      break;
    case TVM_T_LIST:
      if (count > 0x7FFFFFFF)
        return lfail(ld, "%s", "a list is too long");
      p = tvm_list_new_of(vm, t, (int32_t)count);
      break;
    case TVM_T_QUEUE:
      p = tvm_queue_new(vm, t);
      break;
    case TVM_T_DICT:
    case TVM_T_SET:
      p = tvm_dict_new(vm, t);
      break;
    case TVM_T_FUNC: {
      uint32_t fi = tcs_rd_u32(&ld->r);
      if (ld->r.bad || fi >= ld->nfuncs)
        return lfail(ld, "%s", "truncated state");
      /* The function a reload would move this closure to */
      const TvmProto *g = &vm->funcs[ld->func_to[fi]];
      if (g->ncaps != count || !tvm_proto_matches(g, t))
        return lfail(ld, "function %s has a different shape",
                     ld->funcs[fi].name);
      TvmClosure *c = (TvmClosure *)tvm_alloc(
          vm, sizeof(TvmClosure) + sizeof(TvmSlot) * g->ncaps);
      if (c) {
        TVM_TYPE(c) = t;
        c->proto = g;
        c->ncaps = g->ncaps;
      }
      p = c;
      break;
    }
    case TVM_T_BOX: {
      TvmBox *bx = (TvmBox *)tvm_alloc(vm, sizeof(TvmBox));
      if (bx)
        TVM_TYPE(bx) = t;
      p = bx;
      break;
    }
    default:
      return lfail(ld, "type %s cannot be an object", t->name);
    }
    if (!p)
      return lfail(ld, "%s", "out of memory");
    ld->objs[i] = p;
  }
  return true;
}

static bool load_bodies(Load *ld) {
  TvmVm *vm = ld->vm;
  for (uint32_t i = 0; i < ld->nobjs; i++) {
    void *p = ld->objs[i];
    const TvmType *t = TVM_TYPE(p);
    uint32_t count = ld->counts[i];
    uint32_t est = ld->types[ld->obj_types[i]].elem_type;
    switch (t->tkind) {
    case TVM_T_CLASS:
      if (!load_fields(ld, ld->obj_types[i], (char *)p))
        return false;
      if (t->flags & TCS_TYPEFLAG_HOST_VALUE)
        TVM_HOST_VALUE(p) = rd_u64(&ld->r);
      break;
    case TVM_T_ARRAY:
      for (uint32_t k = 0; k < count; k++)
        if (!load_value(ld, t->elem_kind, est, t->elem_type,
                        ARR_DATA((TvmArray *)p) + (size_t)k * t->elem_size))
          return false;
      break;
    case TVM_T_LIST:
      for (uint32_t k = 0; k < count; k++)
        if (!load_value(ld, t->elem_kind, est, t->elem_type,
                        (char *)tcs_list_item((TcsList *)p, (int32_t)k)))
          return false;
      break;
    case TVM_T_QUEUE:
      for (uint32_t k = 0; k < count; k++) {
        void *at;
        TcsFault fault;
        if ((fault = tcs_queue_enqueue(&vm->containers, (TcsQueue *)p, &at)) !=
            TCS_FAULT_NONE)
          return lfail(ld, "%s", tcs_fault_message(fault));
        if (!load_value(ld, t->elem_kind, est, t->elem_type, (char *)at))
          return false;
      }
      break;
    case TVM_T_DICT:
    case TVM_T_SET: {
      /* The keys go in again: a key that hashes by its address hashes by the
       * address of the object made here */
      TcsDict *d = (TcsDict *)p;
      for (uint32_t k = 0; k < count; k++) {
        TvmSlot key;
        int32_t at;
        bool added;
        TcsFault fault;
        if (!load_slot(ld, t->key_kind, t->key_type, &key))
          return false;
        if ((fault = tcs_dict_put(&vm->containers, d, tvm_key(d, key), &at,
                                  &added)) != TCS_FAULT_NONE)
          return lfail(ld, "%s", tcs_fault_message(fault));
        if (t->tkind == TVM_T_DICT &&
            !load_value(ld, t->elem_kind, est, t->elem_type,
                        (char *)tcs_dict_value(d, at)))
          return false;
      }
      break;
    }
    case TVM_T_FUNC: {
      TvmClosure *c = (TvmClosure *)p;
      for (uint32_t k = 0; k < c->ncaps; k++)
        if (!load_slot(ld, c->proto->caps[k].kind, c->proto->caps[k].type,
                       &CLO_CAPS(c)[k]))
          return false;
      break;
    }
    case TVM_T_BOX:
      if (!load_slot(ld, t->elem_kind, TVM_NO_TYPE, &((TvmBox *)p)->value))
        return false;
      break;
    default:
      break;
    }
    if (ld->r.bad)
      return lfail(ld, "%s", "truncated state");
  }
  return true;
}

/* Remembers the value of a static slot (written once every check has passed) */
static bool keep_static(Load *ld, uint32_t slot, TvmSlot value) {
  if (ld->nstatics == ld->capstatics) {
    uint32_t cap = ld->capstatics ? ld->capstatics * 2 : 256;
    StaticValue *s =
        (StaticValue *)realloc(ld->statics, cap * sizeof(StaticValue));
    if (!s)
      return lfail(ld, "%s", "out of memory");
    ld->statics = s;
    ld->capstatics = cap;
  }
  ld->statics[ld->nstatics].slot = slot;
  ld->statics[ld->nstatics++].value = value;
  return true;
}

/* Reads statics matched by name. The value of a static that is not in the
   current module, or whose kind or type changed, is read and dropped (the
   static keeps its current value). A struct static is read as a value of its
   struct and spread over the leaf slots, as reload moves one */
static bool load_statics(Load *ld) {
  TvmVm *vm = ld->vm;
  uint32_t n = tcs_rd_u32(&ld->r);
  if (!tcs_rd_count_ok(&ld->r, n, 9))
    return lfail(ld, "%s", "truncated state");
  for (uint32_t i = 0; i < n; i++) {
    const char *name = rd_name(ld);
    TcsInfo info;
    if (!name || !rd_info(ld, &info))
      return false;
    const TvmStaticField *f = NULL;
    for (uint32_t k = 0; k < vm->nstatic_fields && !f; k++)
      if (strcmp(vm->static_fields[k].name, name) == 0)
        f = &vm->static_fields[k];
    bool keep = f && tcs_same_info(ld->types, ld->nall, info, vm->types,
                                   vm->ntypes, (TcsInfo){f->kind, f->type});
    if (info.kind != TVM_K_STRUCT) {
      /* A reference being dropped has no location type */
      TvmSlot v;
      if (!load_slot(ld, info.kind, keep ? f->type : TVM_NO_TYPE, &v) ||
          (keep && !keep_static(ld, f->slot, v)))
        return false;
      continue;
    }
    const TcsType *ot = &ld->types[info.type];
    if (ot->tkind != TVM_T_STRUCT)
      return lfail(ld, "%s", "a static has a bad type");
    if (!keep || ld->map.to[info.type] != f->type) {
      char *mem = buffer(ld, &ld->old_value, &ld->old_cap, ot->size);
      if (!mem || !decode(ld, TVM_K_STRUCT, info.type, mem))
        return false;
      continue;
    }
    const TvmType *nt = &vm->types[f->type];
    char *value = buffer(ld, &ld->new_value, &ld->new_cap, nt->size);
    if (!value || !load_fields(ld, info.type, value))
      return false;
    for (uint32_t k = 0; k < nt->nleaves; k++)
      if (!keep_static(ld, f->slot + k,
                       tvm_mem_to_slot(nt->leaves[k].kind,
                                       value + nt->leaves[k].offset)))
        return false;
  }
  return true;
}

/* Whether object i is a class instance whose shape differs from the state's */
static bool relaid_instance(const Load *ld, uint32_t i) {
  uint32_t j = ld->map.to[ld->obj_types[i]];
  return ld->vm->types[j].tkind == TVM_T_CLASS &&
         ld->map.types[j].change == TCS_MAP_RELAYOUT;
}

/* Puts initializer values into the class fields that got no value from the
   state (added fields and fields whose kind or type changed), as reload does
   for a recreated instance. A fault becomes a warning (kept in vm->error) */
static void run_initializers(Load *ld) {
  TvmVm *vm = ld->vm;
  char warnings[sizeof vm->error];
  warnings[0] = '\0';
  /* The instances go on the root so that those not reachable from statics
   * (pointed to only by dropped fields) do not disappear even if an
   * initializer's allocation triggers a collection */
  size_t need = 0;
  for (uint32_t i = 0; i < ld->nobjs; i++)
    need += relaid_instance(ld, i);
  if (!need)
    return;
  if (vm->capreload_roots < need) {
    void **roots = (void **)realloc(vm->reload_roots, need * sizeof(void *));
    if (!roots)
      return; /* No initializer runs (the fields keep the zero value) */
    vm->reload_roots = roots;
    vm->capreload_roots = need;
  }
  vm->nreload_roots = 0;
  for (uint32_t i = 0; i < ld->nobjs; i++)
    if (relaid_instance(ld, i))
      vm->reload_roots[vm->nreload_roots++] = ld->objs[i];
  tvm_init_migrated_fields(vm, &ld->map, warnings, sizeof warnings);
  vm->nreload_roots = 0;
  memcpy(vm->error, warnings, sizeof warnings);
}

static void load_free(Load *ld) {
  tcs_map_free(&ld->map);
  for (uint32_t i = 0; ld->funcs && i < ld->nfuncs; i++) {
    free((void *)ld->funcs[i].params);
    free((void *)ld->funcs[i].rets);
    free((void *)ld->funcs[i].caps);
  }
  free(ld->funcs);
  free(ld->func_to);
  tcs_model_free(ld->types, ld->types ? ld->nall : 0);
  for (uint32_t i = 0; i < ld->nnames; i++)
    free(ld->names[i]);
  free(ld->names);
  free(ld->obj_types);
  free(ld->objs);
  free(ld->counts);
  free(ld->statics);
  free(ld->old_value);
  free(ld->new_value);
}

TvmStatus tvm_state_load(TvmVm *vm, const uint8_t *bytes, size_t size) {
  vm->error[0] = '\0';
  if (!at_frame_boundary(vm, "tvm_state_load"))
    return TVM_LOAD_ERROR;
  Load ld = {0};
  ld.vm = vm;
  ld.r.p = bytes;
  ld.r.end = bytes + size;
  bool ok = true;
  if (tcs_rd_u32(&ld.r) != STATE_MAGIC || tcs_rd_u32(&ld.r) != STATE_VERSION ||
      ld.r.bad)
    ok = lfail(&ld, "%s", "not a state of this format");
  ok = ok && load_types(&ld) && load_funcs(&ld) && load_map(&ld) &&
       load_heads(&ld) && load_bodies(&ld) && load_statics(&ld);
  /* Inspection serial numbers are attached after the checks finish (ids is the
   * start of the pairs in the byte array) */
  const uint8_t *ids = NULL;
  uint32_t nids = 0;
  if (ok) {
    nids = tcs_rd_u32(&ld.r);
    ids = ld.r.p;
    for (uint32_t i = 0; i < nids && ok; i++) {
      uint32_t at = tcs_rd_u32(&ld.r);
      rd_u64(&ld.r);
      if (ld.r.bad || at >= ld.nobjs)
        ok = lfail(&ld, "%s", "a bad object id");
    }
  }
  if (ok && ld.r.p != ld.r.end)
    ok = lfail(&ld, "%s", "the state has extra bytes");
  if (ok) {
    /* Nothing fails from here on. The created objects are reachable from
     * statics, and the previous objects disappear at the next collection */
    for (uint32_t i = 0; i < ld.nstatics; i++)
      vm->statics[ld.statics[i].slot] = ld.statics[i].value;
    ld.r.p = ids;
    for (uint32_t i = 0; i < nids; i++) {
      uint32_t at = tcs_rd_u32(&ld.r);
      uint64_t id = rd_u64(&ld.r);
      /* Weakly pinned objects (tvm_inspect_pin) are moved to the recreated
       * object with the same number */
      for (uint32_t k = 0; k < vm->npinned; k++)
        if (vm->pinned[k].p && tvm_debug_id_peek(vm, vm->pinned[k].p) == id)
          vm->pinned[k].p = ld.objs[at];
      tvm_debug_id_set(vm, ld.objs[at], id);
    }
    run_initializers(&ld);
  }
  load_free(&ld);
  return ok ? TVM_OK : TVM_LOAD_ERROR;
}
