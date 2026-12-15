/* tcs VM loading: parse, layout (docs/tcs/vm-design.md §9.3), verification and
 * link (§9.4). */
#include "tcsvm_internal.h"

#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/* ---- Errors ---- */

void tvm_set_error(TvmVm *vm, const char *fmt, ...) {
  va_list ap;
  va_start(ap, fmt);
  vsnprintf(vm->error, sizeof vm->error, fmt, ap);
  va_end(ap);
}

void tvm_append_error(TvmVm *vm, const char *fmt, ...) {
  size_t len = strlen(vm->error);
  if (len + 1 >= sizeof vm->error)
    return;
  va_list ap;
  va_start(ap, fmt);
  vsnprintf(vm->error + len, sizeof vm->error - len, fmt, ap);
  va_end(ap);
}

const char *tvm_error(TvmVm *vm) { return vm->error; }

/* ---- Creation and release ---- */

TvmVm *tvm_new(const TvmConfig *config) {
  TvmVm *vm = (TvmVm *)calloc(1, sizeof *vm);
  if (!vm)
    return NULL;
  size_t slots =
      config && config->stack_slots ? config->stack_slots : ((size_t)1 << 20);
  size_t frames =
      config && config->max_frames ? config->max_frames : ((size_t)1 << 16);
  vm->stack = (TvmSlot *)calloc(slots, sizeof(TvmSlot));
  vm->frames = (TvmFrame *)calloc(frames, sizeof(TvmFrame));
  if (!vm->stack || !vm->frames) {
    tvm_free(vm);
    return NULL;
  }
  vm->stack_end = vm->stack + slots;
  vm->frames_end = vm->frames + frames;
  vm->top = vm->stack;
  vm->ftop = vm->frames;
  vm->entry = -1;
  vm->string_type = TVM_NO_TYPE;
  vm->gc_stress = config && config->gc_stress;
  tvm_containers_init(vm);
  /* The heap is the runtime/core the VM embeds, unless a C module brings its
   * own before tvm_load (tvm_use_heap) */
  tvm_use_core_heap(vm);
  return vm;
}

/* The member names of the enum types become string constants after the
 * module's literals, so Enum.ToString returns them without allocating and
 * reload keeps them alive like any literal */
static bool enum_name_consts(TvmVm *vm) {
  size_t total = vm->nconsts;
  for (uint32_t i = 0; i < vm->ntypes; i++)
    if (vm->types[i].tkind == TVM_T_ENUM)
      total += vm->types[i].members.count;
  if (total == vm->nconsts)
    return true;
  if (total > 0xFFFFFFFFu)
    return false;
  TvmString **consts =
      (TvmString **)realloc(vm->consts, total * sizeof(TvmString *));
  if (!consts)
    return false;
  vm->consts = consts;
  for (size_t i = vm->nconsts; i < total; i++)
    consts[i] = NULL;
  uint32_t at = vm->nconsts;
  vm->nconsts = (uint32_t)total;
  for (uint32_t i = 0; i < vm->ntypes; i++) {
    const TvmType *t = &vm->types[i];
    if (t->tkind != TVM_T_ENUM)
      continue;
    vm->enum_names[i] = at;
    for (uint32_t k = 0; k < t->members.count; k++) {
      size_t len = strlen(t->member_names[k]);
      TvmString *s = (TvmString *)tvm_alloc_fixed(sizeof(TvmString) + len + 1);
      if (!s)
        return false;
      s->len = (int32_t)len;
      memcpy(STR_DATA(s), t->member_names[k], len);
      consts[at++] = s;
    }
  }
  return true;
}

void tvm_free(TvmVm *vm) {
  if (!vm)
    return;
  for (uint32_t i = 0; i < vm->nstrings; i++)
    free(vm->strings[i]);
  free(vm->strings);
  for (uint32_t i = 0; i < vm->nconsts; i++)
    if (vm->consts[i])
      tvm_free_fixed(vm->consts[i]);
  free(vm->consts);
  tcs_model_free(vm->types, vm->ntypes);
  free(vm->static_info);
  free(vm->statics);
  free(vm->static_fields);
  for (uint32_t i = 0; i < vm->nretired; i++)
    tvm_free_fixed(vm->retired[i]);
  free(vm->retired);
  free(vm->reload_roots);
  free(vm->handles);
  for (uint32_t i = 0; i < vm->nfuncs; i++) {
    free(vm->funcs[i].regs);
    free(vm->funcs[i].rets);
    free(vm->funcs[i].caps);
    free(vm->funcs[i].code);
    free(vm->funcs[i].lines);
  }
  free(vm->funcs);
  free(vm->selectors);
  tvm_host_plans_free(vm->host_plans, vm->nintrinsics);
  free(vm->intrinsics);
  for (uint32_t i = 0; i < vm->nhosts; i++) {
    free((char *)vm->hosts[i].name);
    free((char *)vm->hosts[i].params);
    free((char *)vm->hosts[i].rets);
  }
  free(vm->hosts);
  for (uint32_t i = 0; i < vm->nhost_types; i++)
    free(vm->host_types[i].name);
  free(vm->host_types);
  free(vm->type_ids);
  free(vm->enum_names);
  free(vm->iface_checks);
  while (vm->snapshots)
    tvm_snapshot_free(vm, vm->snapshots);
  tvm_debug_free(vm->debug);
  free(vm->pinned);
  free(vm->id_keys);
  free(vm->id_vals);
  tvm_heap_free(vm);
  free(vm->stack);
  free(vm->frames);
  free(vm);
}

/* ---- parse ---- */

typedef TcsReader Reader;
#define rd_u8 tcs_rd_u8
#define rd_u16 tcs_rd_u16
#define rd_u32 tcs_rd_u32
#define count_ok tcs_rd_count_ok

static uint64_t rd_u64(Reader *r) {
  uint64_t lo = rd_u32(r);
  uint64_t hi = rd_u32(r);
  return lo | (hi << 32);
}

/* FNV-1a over the bytes of text, from h */
static uint32_t fnv(uint32_t h, const char *text) {
  for (const char *s = text; *s; s++)
    h = (h ^ (uint8_t)*s) * 16777619u;
  return h;
}

static const char *const op_names[] = {
#define TVM_OP_NAME(name) #name,
    TVM_OPS(TVM_OP_NAME)
#undef TVM_OP_NAME
};

static const char *op_name(uint32_t op) {
  return op < sizeof op_names / sizeof op_names[0] ? op_names[op] : "?";
}

static uint32_t op_abi_hash(void) {
  uint32_t h = 2166136261u;
  for (size_t i = 0; i < sizeof op_names / sizeof op_names[0]; i++) {
    h = fnv(h, op_names[i]);
    h = fnv(h, ",");
  }
  return h;
}

/* The hash of the runtime operations (tcsvm_builtins.h), as BuiltinTable.Hash
   computes it: per row "name:params:rets:", + or - for a function, then "," */
static uint32_t builtin_abi_hash(void) {
  uint32_t h = 2166136261u;
  for (size_t i = 0; i < tvm_nintrinsics; i++) {
    const TvmIntrinsic *in = &tvm_intrinsics[i];
    h = fnv(h, in->name);
    h = fnv(h, ":");
    h = fnv(h, in->params);
    h = fnv(h, ":");
    h = fnv(h, in->rets);
    h = fnv(h, in->fn ? ":+," : ":-,");
  }
  return h;
}

static const char *str_at(TvmVm *vm, uint32_t i) {
  return i < vm->nstrings ? vm->strings[i] : "?";
}

/* Sequence of (kind, type) */
static TvmRegInfo *rd_infos(Reader *r, uint32_t n) {
  if (!count_ok(r, n, 3))
    return NULL;
  TvmRegInfo *a = (TvmRegInfo *)calloc(n ? n : 1, sizeof(TvmRegInfo));
  for (uint32_t k = 0; k < n && a; k++) {
    a[k].kind = rd_u8(r);
    a[k].type = rd_u16(r);
  }
  return a;
}

/* ---- Imports (docs/tcs/vm-design.md §9.3) ----
   A function names what its code refers to through its own import list: an
   operand that is a function, a type, a static, a field, a string constant, a
   selector, a runtime or host function, or a --trace site is the index of an
   import, and so is the type of a register. An import is a kind and the
   identity of the entry (the first 64 bits of the hash of its identity text;
   a runtime operation by its number). Linking resolves each import to the
   index of the module's table entry with that identity and writes the index
   into the code, so the interpreter reads table indices as it did before. */

/* Identity → table index, open addressing over a power of two (filled to at
   most two thirds, which keeps the map of a large module under the size malloc
   maps on its own and gives back to the system) */
typedef struct KeyMap {
  uint64_t *keys;
  uint32_t *vals;
  uint32_t mask;
} KeyMap;

#define KEYMAP_NONE 0xFFFFFFFFu

static bool keymap_init(KeyMap *m, uint32_t n) {
  uint32_t cap = 16;
  while (cap < n + n / 2u + 1u)
    cap *= 2;
  m->mask = cap - 1;
  m->keys = (uint64_t *)calloc(cap, sizeof(uint64_t));
  m->vals = (uint32_t *)malloc(cap * sizeof(uint32_t));
  if (!m->keys || !m->vals)
    return false;
  memset(m->vals, 0xFF, cap * sizeof(uint32_t));
  return true;
}

static void keymap_free(KeyMap *m) {
  free(m->keys);
  free(m->vals);
}

static uint32_t keymap_slot(const KeyMap *m, uint64_t key) {
  uint32_t h = (uint32_t)(key ^ (key >> 29) ^ (key >> 47)) * 2654435761u;
  return h & m->mask;
}

/* false when the identity is already there: two entries of one identity */
static bool keymap_put(KeyMap *m, uint64_t key, uint32_t val) {
  for (uint32_t i = keymap_slot(m, key);; i = (i + 1) & m->mask) {
    if (m->vals[i] == KEYMAP_NONE) {
      m->keys[i] = key;
      m->vals[i] = val;
      return true;
    }
    if (m->keys[i] == key)
      return false;
  }
}

static uint32_t keymap_get(const KeyMap *m, uint64_t key) {
  for (uint32_t i = keymap_slot(m, key);; i = (i + 1) & m->mask) {
    if (m->vals[i] == KEYMAP_NONE || m->keys[i] == key)
      return m->vals[i];
  }
}

/* The kinds of imports (VImport in VmBackend/VModel.cs) */
enum {
  IMPORT_FUNCTION = 0,
  IMPORT_TYPE = 1,
  IMPORT_STATIC = 2,
  IMPORT_FIELD = 3,
  IMPORT_CONST = 4,
  IMPORT_SELECTOR = 5,
  IMPORT_BUILTIN = 6,
  IMPORT_HOST = 7,
  IMPORT_TRACE_LINE = 8,
  IMPORT_TRACE_VALUE = 9,
  IMPORT_KINDS = 10
};

/* An import of a function: the kind and the identity of the entry it names, and
 * for a field or a static the leaf inside it */
typedef struct TvmImport {
  uint8_t kind;
  uint16_t leaf;
  uint64_t key;
} TvmImport;

/* A field of a class, as link resolves an import of a leaf of it: the class,
 * the field's number there, and the leaves of the class it takes */
typedef struct LinkField {
  uint16_t type, field;
  uint32_t first, leaves;
} LinkField;

/* The identities of the entries of the module's tables and the imports of its
   functions: read with the module, used while linking, then dropped */
typedef struct LoadKeys {
  uint64_t *consts, *types, *fields, *selectors, *calls, *statics, *funcs;
  uint32_t nconsts; /* the module's (the names of enum members come after) */
  uint32_t nfields;
  uint32_t *nimports; /* per function */
  TvmImport **imports;
} LoadKeys;

static void keys_free(LoadKeys *k, uint32_t nfuncs) {
  free(k->consts);
  free(k->types);
  free(k->fields);
  free(k->selectors);
  free(k->calls);
  free(k->statics);
  free(k->funcs);
  if (k->imports)
    for (uint32_t i = 0; i < nfuncs; i++)
      free(k->imports[i]);
  free(k->imports);
  free(k->nimports);
}

/* What each kind of import names, for the messages of link */
static const char *const import_kind_names[IMPORT_KINDS] = {
    "function",
    "type",
    "static",
    "field",
    "string constant",
    "selector",
    "runtime function",
    "host function",
    "--trace line location",
    "--trace value location"};

/* The kind an import's number counts among: a call names a runtime or a host
 * function, numbered together */
static int numbered_as(int kind) {
  return kind == IMPORT_HOST ? IMPORT_BUILTIN : kind;
}

/* Where an instruction holds the number of an import */
typedef enum { OPERAND_C, OPERAND_C24, OPERAND_IMM } OperandAt;

/* Which kind of import an instruction names, and where it holds it (-1: it
   names none). An LDK with x = 1 loads a type (the enum a runtime function
   reads) as an i32. TVAL holds its value location in c and x (24 bits) */
static int import_kind(uint64_t ins, OperandAt *at) {
  *at = OPERAND_C;
  switch ((uint32_t)(ins & 0xFF)) {
  case TVM_OP_LDK:
    *at = OPERAND_IMM;
    return ins >> 56 == 1 ? IMPORT_TYPE : -1;
  case TVM_OP_LDSTR:
    *at = OPERAND_IMM;
    return IMPORT_CONST;
  case TVM_OP_LDS:
  case TVM_OP_STS:
    *at = OPERAND_IMM;
    return IMPORT_STATIC;
  case TVM_OP_TRACE:
    *at = OPERAND_IMM;
    return IMPORT_TRACE_LINE;
  case TVM_OP_NEW:
  case TVM_OP_NEWARR:
  case TVM_OP_NEWLIST:
  case TVM_OP_NEWDICT:
  case TVM_OP_ISTYPE:
  case TVM_OP_CAST:
  case TVM_OP_ASCAST:
  case TVM_OP_BOX_I32:
  case TVM_OP_BOX_F32:
  case TVM_OP_BOX_B:
  case TVM_OP_UNBOX_I32:
  case TVM_OP_UNBOX_F32:
  case TVM_OP_UNBOX_B:
  case TVM_OP_CALLD:
    return IMPORT_TYPE;
  case TVM_OP_LDF_I32:
  case TVM_OP_LDF_F32:
  case TVM_OP_LDF_B:
  case TVM_OP_LDF_REF:
  case TVM_OP_STF_I32:
  case TVM_OP_STF_F32:
  case TVM_OP_STF_B:
  case TVM_OP_STF_REF:
    return IMPORT_FIELD;
  case TVM_OP_CALL:
  case TVM_OP_CLOSURE:
    return IMPORT_FUNCTION;
  case TVM_OP_CALLR:
    return IMPORT_BUILTIN; /* or IMPORT_HOST */
  case TVM_OP_CALLI:
    return IMPORT_SELECTOR;
  case TVM_OP_TVAL:
    *at = OPERAND_C24;
    return IMPORT_TRACE_VALUE;
  default:
    return -1;
  }
}

/* The entry of each identity of a table. 0, or 1 when out of memory, or 2 with
 * *dup set when two entries have one identity */
static int map_all(KeyMap *m, const uint64_t *keys, uint32_t n, uint64_t *dup) {
  if (!keymap_init(m, n))
    return 1;
  for (uint32_t i = 0; i < n; i++)
    if (!keymap_put(m, keys[i], i)) {
      *dup = keys[i];
      return 2;
    }
  return 0;
}

/* The imports of the function being linked, by kind: order lists them by the
   kind they are numbered among (start[k] is where kind k begins, count[k] how
   many it has), and res and owner hold what each resolved to: the entry, and
   for a field leaf the leaf of the class and the class */
typedef struct LinkImports {
  uint32_t *order, *res;
  uint16_t *owner;
  uint32_t start[IMPORT_KINDS], count[IMPORT_KINDS];
} LinkImports;

/* The import that number n of kind names (UINT32_MAX when there is none) */
static uint32_t numbered(const LinkImports *li, int kind, uint32_t n) {
  int nk = numbered_as(kind);
  return n < li->count[nk] ? li->order[li->start[nk] + n] : UINT32_MAX;
}

/* An import of the type of a register: the type's index */
static bool link_info(TvmVm *vm, const TvmProto *f, const char *what,
                      uint32_t i, TvmRegInfo *info, const LinkImports *li) {
  if (info->kind != TVM_K_REF || info->type == TVM_NO_TYPE)
    return true;
  uint32_t at = numbered(li, IMPORT_TYPE, info->type);
  if (at == UINT32_MAX) {
    tvm_set_error(vm, "%s: %s %u names type import %u, but the function has %u",
                  f->name, what, i, info->type, li->count[IMPORT_TYPE]);
    return false;
  }
  info->type = (uint16_t)li->res[at];
  return true;
}

/* Resolves the imports of every function to the entries of the module's tables
   and writes the entries into the code and the register types. An import of a
   field leaf becomes the leaf of the class, and one of a static leaf the slot
 */
static bool link(TvmVm *vm, LoadKeys *k) {
  KeyMap maps[IMPORT_KINDS];
  memset(maps, 0, sizeof maps);
  bool ok = false;
  uint32_t cap = vm->nintrinsics ? vm->nintrinsics : 1;
  LinkField *fields =
      (LinkField *)calloc(k->nfields ? k->nfields : 1, sizeof(LinkField));
  uint64_t *builtin_keys = (uint64_t *)calloc(cap, 8);
  uint64_t *host_keys = (uint64_t *)calloc(cap, 8);
  uint32_t *builtin_at = (uint32_t *)calloc(cap, 4);
  uint32_t *host_at = (uint32_t *)calloc(cap, 4);
  uint32_t most = 1;
  for (uint32_t fi = 0; fi < vm->nfuncs; fi++)
    if (k->nimports[fi] > most)
      most = k->nimports[fi];
  LinkImports li;
  memset(&li, 0, sizeof li);
  li.order = (uint32_t *)calloc(most, 4);
  li.res = (uint32_t *)calloc(most, 4);
  li.owner = (uint16_t *)calloc(most, 2);
  uint32_t nf = 0, nbuiltins = 0, nhosts = 0;
  TvmDebug *d = vm->debug;
  if (!fields || !builtin_keys || !host_keys || !builtin_at || !host_at ||
      !li.order || !li.res || !li.owner) {
    tvm_set_error(vm, "out of memory");
    goto done;
  }
  for (uint32_t t = 0; t < vm->ntypes; t++) {
    const TvmType *ty = &vm->types[t];
    if (ty->tkind != TVM_T_CLASS)
      continue;
    uint32_t leaf = 0;
    for (uint32_t f = 0; f < ty->nfields && nf < k->nfields; f++) {
      uint32_t leaves = ty->fields[f].kind == TVM_K_STRUCT
                            ? vm->types[ty->fields[f].type].nleaves
                            : 1;
      fields[nf++] = (LinkField){(uint16_t)t, (uint16_t)f, leaf, leaves};
      leaf += leaves;
    }
  }
  /* A call is an entry of one table of runtime and host functions */
  for (uint32_t i = 0; i < vm->nintrinsics; i++) {
    if (vm->intrinsics[i] >= tvm_intrinsics &&
        vm->intrinsics[i] < tvm_intrinsics + tvm_nintrinsics) {
      builtin_keys[nbuiltins] = k->calls[i];
      builtin_at[nbuiltins++] = i;
    } else {
      host_keys[nhosts] = k->calls[i];
      host_at[nhosts++] = i;
    }
  }
  const uint64_t *table_keys[IMPORT_KINDS] = {k->funcs,
                                              k->types,
                                              k->statics,
                                              k->fields,
                                              k->consts,
                                              k->selectors,
                                              builtin_keys,
                                              host_keys,
                                              d ? d->line_keys : NULL,
                                              d ? d->val_keys : NULL};
  uint32_t table_sizes[IMPORT_KINDS] = {vm->nfuncs,
                                        vm->ntypes,
                                        vm->nstatic_fields,
                                        nf,
                                        k->nconsts,
                                        vm->nselectors,
                                        nbuiltins,
                                        nhosts,
                                        d && d->line_keys ? d->nlines : 0,
                                        d && d->val_keys ? d->nvals : 0};
  for (int kind = 0; kind < IMPORT_KINDS; kind++) {
    uint64_t dup = 0;
    int mapped =
        map_all(&maps[kind], table_keys[kind], table_sizes[kind], &dup);
    if (mapped == 1) {
      tvm_set_error(vm, "out of memory");
      goto done;
    }
    if (mapped == 2) {
      tvm_set_error(vm, "two entries of the %s table have the identity %016llx",
                    import_kind_names[kind], (unsigned long long)dup);
      goto done;
    }
  }
  for (uint32_t fi = 0; fi < vm->nfuncs; fi++) {
    TvmProto *f = &vm->funcs[fi];
    uint32_t n = k->nimports[fi];
    const TvmImport *imp = k->imports[fi];
    /* Number the imports within their kinds */
    memset(li.count, 0, sizeof li.count);
    for (uint32_t i = 0; i < n; i++) {
      if (imp[i].kind >= IMPORT_KINDS) {
        tvm_set_error(vm, "%s: import %u has kind %u, which names no table",
                      f->name, i, imp[i].kind);
        goto done;
      }
      li.count[numbered_as(imp[i].kind)]++;
    }
    for (uint32_t kind = 0, at = 0; kind < IMPORT_KINDS; kind++) {
      li.start[kind] = at;
      at += li.count[kind];
    }
    uint32_t placed[IMPORT_KINDS] = {0};
    for (uint32_t i = 0; i < n; i++) {
      int nk = numbered_as(imp[i].kind);
      li.order[li.start[nk] + placed[nk]++] = i;
    }
    for (uint32_t i = 0; i < n; i++) {
      uint32_t v = keymap_get(&maps[imp[i].kind], imp[i].key);
      if (v == KEYMAP_NONE) {
        tvm_set_error(vm,
                      "%s: import %u names the %s of identity %016llx, which "
                      "the module does not have",
                      f->name, i, import_kind_names[imp[i].kind],
                      (unsigned long long)imp[i].key);
        goto done;
      }
      if (imp[i].kind == IMPORT_BUILTIN)
        v = builtin_at[v];
      else if (imp[i].kind == IMPORT_HOST)
        v = host_at[v];
      else if (imp[i].kind == IMPORT_FIELD) {
        /* The leaf of the class, which a field instruction holds in c (a class
         * has at most 0xFFFF leaves: tcs_model_layout) */
        const LinkField *lf = &fields[v];
        if (imp[i].leaf >= lf->leaves) {
          tvm_set_error(vm,
                        "%s: import %u names leaf %u of field %s.%s, which "
                        "has %u",
                        f->name, i, imp[i].leaf, vm->types[lf->type].name,
                        vm->types[lf->type].fields[lf->field].name, lf->leaves);
          goto done;
        }
        li.owner[i] = lf->type;
        v = lf->first + imp[i].leaf;
      } else if (imp[i].kind == IMPORT_STATIC) {
        /* The slot of the leaf */
        const TvmStaticField *sf = &vm->static_fields[v];
        uint32_t leaves = sf->kind == TVM_K_STRUCT && sf->type < vm->ntypes
                              ? vm->types[sf->type].nleaves
                              : 1;
        if (imp[i].leaf >= leaves) {
          tvm_set_error(
              vm, "%s: import %u names leaf %u of static %s, which has %u",
              f->name, i, imp[i].leaf, sf->name, leaves);
          goto done;
        }
        v = sf->slot + imp[i].leaf;
      }
      li.res[i] = v;
    }
    for (uint32_t i = 0; i < f->nregs; i++)
      if (!link_info(vm, f, "register", i, &f->regs[i], &li))
        goto done;
    for (uint32_t i = 0; i < f->nret; i++)
      if (!link_info(vm, f, "return value", i, &f->rets[i], &li))
        goto done;
    for (uint32_t i = 0; i < f->ncaps; i++)
      if (!link_info(vm, f, "capture", i, &f->caps[i], &li))
        goto done;
    for (uint32_t pc = 0; pc < f->ncode; pc++) {
      uint64_t ins = f->code[pc];
      uint32_t op = (uint32_t)(ins & 0xFF);
      OperandAt where;
      int kind = import_kind(ins, &where);
      if (kind < 0)
        continue;
      uint32_t num = where == OPERAND_IMM   ? (uint32_t)(ins >> 24)
                     : where == OPERAND_C24 ? (uint32_t)(ins >> 40)
                                            : (uint32_t)(ins >> 40) & 0xFFFF;
      uint32_t at = numbered(&li, kind, num);
      if (at == UINT32_MAX) {
        tvm_set_error(vm,
                      "%s: instruction %u (%s) names %s import %u, but the "
                      "function has %u",
                      f->name, pc, op_name(op), import_kind_names[kind], num,
                      li.count[numbered_as(kind)]);
        goto done;
      }
      uint32_t v = li.res[at];
      if (kind == IMPORT_FIELD) {
        /* The object (a of a store, b of a load) is of the field's class */
        bool store = op >= TVM_OP_STF_I32 && op <= TVM_OP_STF_REF;
        uint32_t obj = (uint32_t)(ins >> (store ? 8 : 24)) & 0xFFFF;
        if (obj >= f->nregs || f->regs[obj].kind != TVM_K_REF ||
            f->regs[obj].type != li.owner[at]) {
          tvm_set_error(vm,
                        "%s: instruction %u (%s) reads a field of %s from "
                        "register %u, which does not hold one",
                        f->name, pc, op_name(op), vm->types[li.owner[at]].name,
                        obj);
          goto done;
        }
      }
      uint32_t most_value = where == OPERAND_IMM   ? UINT32_MAX
                            : where == OPERAND_C24 ? 0xFFFFFFu
                                                   : 0xFFFFu;
      if (v > most_value) {
        tvm_set_error(vm,
                      "%s: instruction %u (%s) names %s %u, past the %u its "
                      "operand holds",
                      f->name, pc, op_name(op), import_kind_names[kind], v,
                      most_value);
        goto done;
      }
      if (op == TVM_OP_LDK)
        f->code[pc] = (ins & 0xFFFFFFull) | (uint64_t)v << 24;
      else if (where == OPERAND_IMM)
        f->code[pc] = (ins & 0xFFFFFFull) | (uint64_t)v << 24 |
                      (ins & 0xFF00000000000000ull);
      else if (where == OPERAND_C24)
        f->code[pc] = (ins & 0xFFFFFFFFFFull) | (uint64_t)v << 40;
      else
        f->code[pc] = (ins & ~(0xFFFFull << 40)) | (uint64_t)v << 40;
    }
  }
  ok = true;
done:
  for (int i = 0; i < IMPORT_KINDS; i++)
    keymap_free(&maps[i]);
  free(fields);
  free(li.order);
  free(li.res);
  free(li.owner);
  free(builtin_keys);
  free(host_keys);
  free(builtin_at);
  free(host_at);
  return ok;
}

static bool parse(TvmVm *vm, Reader *r, LoadKeys *k) {
  if (rd_u32(r) != TVM_MAGIC) {
    tvm_set_error(vm, "not a .tcsb (magic)");
    return false;
  }
  if (rd_u32(r) != TVM_VERSION) {
    tvm_set_error(vm, ".tcsb version mismatch");
    return false;
  }
  if (rd_u32(r) != op_abi_hash()) {
    tvm_set_error(vm,
                  ".tcsb op table mismatch (rebuild tcs and tcsvm together)");
    return false;
  }
  if (rd_u32(r) != builtin_abi_hash()) {
    tvm_set_error(vm, ".tcsb runtime operation table mismatch (rebuild tcs "
                      "and tcsvm together)");
    return false;
  }

  /* Counts are stored in vm after the tables are allocated (so even on failure
   * midway, tvm_free releases only what was allocated) */
  uint32_t n = rd_u32(r);
  if (!count_ok(r, n, 4))
    goto bad;
  vm->strings = (char **)calloc(n ? n : 1, sizeof(char *));
  if (!vm->strings)
    goto oom;
  vm->nstrings = n;
  for (uint32_t i = 0; i < vm->nstrings && !r->bad; i++) {
    uint32_t len = rd_u32(r);
    if (!count_ok(r, len, 1))
      goto bad;
    vm->strings[i] = (char *)malloc(len + 1);
    if (!vm->strings[i])
      goto oom;
    memcpy(vm->strings[i], r->p, len);
    vm->strings[i][len] = '\0';
    r->p += len;
  }

  /* String constants (literals). Placed outside the heap and alive for the
   * lifetime of the VM. Their type is set after types */
  n = rd_u32(r);
  if (!count_ok(r, n, 4))
    goto bad;
  vm->consts = (TvmString **)calloc(n ? n : 1, sizeof(TvmString *));
  k->consts = (uint64_t *)calloc(n ? n : 1, sizeof(uint64_t));
  if (!vm->consts || !k->consts)
    goto oom;
  vm->nconsts = n;
  k->nconsts = n;
  for (uint32_t i = 0; i < vm->nconsts && !r->bad; i++) {
    uint32_t len = rd_u32(r);
    if (!count_ok(r, len, 1) || len > 0x7FFFFFFF)
      goto bad;
    TvmString *s = (TvmString *)tvm_alloc_fixed(sizeof(TvmString) + len + 1);
    if (!s)
      goto oom;
    vm->consts[i] = s;
    s->len = (int32_t)len;
    memcpy(STR_DATA(s), r->p, len);
    r->p += len;
    k->consts[i] = rd_u64(r);
  }

  /* Type table (form shared by the VM and tcs2c; runtime/model) */
  const char *terr = tcs_model_read(r, (const char *const *)vm->strings,
                                    vm->nstrings, &vm->ntypes, &vm->types);
  if (terr) {
    tvm_set_error(vm, "%s", terr);
    return false;
  }
  for (uint32_t i = 0; i < vm->ntypes; i++)
    if (vm->types[i].tkind == TVM_T_STRING && vm->string_type == TVM_NO_TYPE)
      vm->string_type = (uint16_t)i;
  /* The identity of each type, then of each field of each class */
  if (!count_ok(r, vm->ntypes, 8))
    goto bad;
  k->types = (uint64_t *)calloc(vm->ntypes ? vm->ntypes : 1, sizeof(uint64_t));
  if (!k->types)
    goto oom;
  for (uint32_t i = 0; i < vm->ntypes; i++) {
    k->types[i] = rd_u64(r);
    if (vm->types[i].tkind == TVM_T_CLASS)
      k->nfields += vm->types[i].nfields;
  }
  if (!count_ok(r, k->nfields, 8))
    goto bad;
  k->fields = (uint64_t *)calloc(k->nfields ? k->nfields : 1, sizeof(uint64_t));
  if (!k->fields)
    goto oom;
  for (uint32_t i = 0; i < k->nfields; i++)
    k->fields[i] = rd_u64(r);
  vm->type_ids =
      (uint32_t *)calloc(vm->ntypes ? vm->ntypes : 1, sizeof(uint32_t));
  vm->enum_names =
      (uint32_t *)calloc(vm->ntypes ? vm->ntypes : 1, sizeof(uint32_t));
  vm->iface_checks = (TvmIfaceCheck *)calloc(vm->ntypes ? vm->ntypes : 1,
                                             sizeof(TvmIfaceCheck));
  if (!vm->type_ids || !vm->enum_names || !vm->iface_checks)
    goto oom;
  if (!tvm_bind_host_types(vm))
    return false;
  if (!enum_name_consts(vm))
    goto oom;

  n = rd_u32(r);
  if (!count_ok(r, n, 14))
    goto bad;
  vm->selectors = (TvmSelector *)calloc(n ? n : 1, sizeof(TvmSelector));
  k->selectors = (uint64_t *)calloc(n ? n : 1, sizeof(uint64_t));
  if (!vm->selectors || !k->selectors)
    goto oom;
  vm->nselectors = n;
  for (uint32_t i = 0; i < n; i++) {
    vm->selectors[i].name = str_at(vm, rd_u32(r));
    vm->selectors[i].functype = rd_u16(r);
    k->selectors[i] = rd_u64(r);
  }

  /* The functions CALLR calls: a runtime operation by its number (one the VM
   * has a function for), or a host function by name */
  n = rd_u32(r);
  if (!count_ok(r, n, 13))
    goto bad;
  vm->intrinsics =
      (const TvmIntrinsic **)calloc(n ? n : 1, sizeof(TvmIntrinsic *));
  k->calls = (uint64_t *)calloc(n ? n : 1, sizeof(uint64_t));
  if (!vm->intrinsics || !k->calls)
    goto oom;
  vm->nintrinsics = n;
  for (uint32_t i = 0; i < n && !r->bad; i++) {
    uint8_t kind = rd_u8(r);
    uint32_t x = rd_u32(r);
    k->calls[i] = rd_u64(r);
    if (kind == TVM_CALL_BUILTIN) {
      if (x >= tvm_nintrinsics || !tvm_intrinsics[x].fn) {
        tvm_set_error(vm, "runtime operation %u has no function", x);
        return false;
      }
      vm->intrinsics[i] = &tvm_intrinsics[x];
      continue;
    }
    const char *name = str_at(vm, x);
    size_t k = 0;
    for (; k < vm->nhosts && strcmp(vm->hosts[k].name, name) != 0; k++)
      ;
    if (kind != TVM_CALL_HOST || k == vm->nhosts) {
      tvm_set_error(vm, "unknown host function %s", name);
      return false;
    }
    vm->intrinsics[i] = &vm->hosts[k];
  }

  n = rd_u32(r);
  if (!count_ok(r, n, 3))
    goto bad;
  vm->static_info = rd_infos(r, n);
  vm->statics = (TvmSlot *)calloc(n ? n : 1, sizeof(TvmSlot));
  if (!vm->static_info || !vm->statics)
    goto failed;
  vm->nstatics = n;
  n = rd_u32(r);
  if (!count_ok(r, n, 19))
    goto bad;
  vm->static_fields =
      (TvmStaticField *)calloc(n ? n : 1, sizeof(TvmStaticField));
  k->statics = (uint64_t *)calloc(n ? n : 1, sizeof(uint64_t));
  if (!vm->static_fields || !k->statics)
    goto oom;
  vm->nstatic_fields = n;
  for (uint32_t i = 0; i < n; i++) {
    vm->static_fields[i].name = str_at(vm, rd_u32(r));
    vm->static_fields[i].slot = rd_u32(r);
    vm->static_fields[i].kind = rd_u8(r);
    vm->static_fields[i].type = rd_u16(r);
    k->statics[i] = rd_u64(r);
  }

  n = rd_u32(r);
  if (!count_ok(r, n, 30))
    goto bad;
  vm->funcs = (TvmProto *)calloc(n ? n : 1, sizeof(TvmProto));
  k->funcs = (uint64_t *)calloc(n ? n : 1, sizeof(uint64_t));
  k->nimports = (uint32_t *)calloc(n ? n : 1, sizeof(uint32_t));
  k->imports = (TvmImport **)calloc(n ? n : 1, sizeof(TvmImport *));
  if (!vm->funcs || !k->funcs || !k->nimports || !k->imports)
    goto oom;
  vm->nfuncs = n;
  for (uint32_t i = 0; i < vm->nfuncs && !r->bad; i++) {
    TvmProto *f = &vm->funcs[i];
    f->name = str_at(vm, rd_u32(r));
    f->file = str_at(vm, rd_u32(r));
    f->print = rd_u32(r);
    k->funcs[i] = rd_u64(r);
    f->nparams = rd_u16(r);
    f->nret = rd_u16(r);
    f->nregs = rd_u16(r);
    /* What the code names: a kind and an identity each */
    uint32_t ni = rd_u32(r);
    if (!count_ok(r, ni, 9))
      goto bad;
    k->nimports[i] = ni;
    k->imports[i] = (TvmImport *)calloc(ni ? ni : 1, sizeof(TvmImport));
    if (!k->imports[i])
      goto oom;
    for (uint32_t m = 0; m < ni; m++) {
      TvmImport *imp = &k->imports[i][m];
      imp->kind = rd_u8(r);
      imp->key = rd_u64(r);
      if (imp->kind == IMPORT_FIELD || imp->kind == IMPORT_STATIC)
        imp->leaf = rd_u16(r);
    }
    f->regs = rd_infos(r, f->nregs);
    f->rets = rd_infos(r, f->nret);
    f->ncaps = rd_u16(r);
    f->caps = rd_infos(r, f->ncaps);
    if (!f->regs || !f->rets || !f->caps)
      goto failed;
    f->ncode = rd_u32(r);
    if (!count_ok(r, f->ncode, 8))
      goto bad;
    f->code = (uint64_t *)calloc(f->ncode ? f->ncode : 1, sizeof(uint64_t));
    if (!f->code)
      goto oom;
    for (uint32_t k = 0; k < f->ncode; k++)
      f->code[k] = rd_u64(r);
    f->nlines = rd_u32(r);
    if (!count_ok(r, f->nlines, 8))
      goto bad;
    f->lines = (TvmLine *)calloc(f->nlines ? f->nlines : 1, sizeof(TvmLine));
    if (!f->lines)
      goto oom;
    for (uint32_t k = 0; k < f->nlines; k++) {
      f->lines[k].pc = rd_u32(r);
      f->lines[k].line = rd_u32(r);
    }
  }
  vm->entry = (int32_t)rd_u32(r);
  if (r->bad)
    goto bad;
  /* Per-function paths and --trace tables (tcsvm_debug.c) */
  return tvm_debug_read(vm, r);
failed:
  /* rd_infos returns NULL for a truncated table and when out of memory */
  if (r->bad)
    goto bad;
oom:
  tvm_set_error(vm, "out of memory");
  return false;
bad:
  tvm_set_error(vm, "truncated or malformed .tcsb");
  return false;
}

/* ---- layout (decided by the VM) ---- */

uint32_t tvm_kind_size(uint8_t kind) {
  switch (kind) {
  case TVM_K_I32:
  case TVM_K_F32:
    return 4;
  case TVM_K_BOOL:
    return 1;
  default:
    return (uint32_t)sizeof(void *);
  }
}

static uint32_t align_up(uint32_t v, uint32_t a) { return (v + a - 1) / a * a; }

static bool info_ok(TvmVm *vm, const TvmRegInfo *info) {
  if (info->kind > TVM_K_REF)
    return false;
  return info->kind != TVM_K_REF || info->type == TVM_NO_TYPE ||
         info->type < vm->ntypes;
}

static bool layout(TvmVm *vm) {
  if (vm->string_type != TVM_NO_TYPE)
    for (uint32_t i = 0; i < vm->nconsts; i++)
      TVM_TYPE(vm->consts[i]) = &vm->types[vm->string_type];
  else if (vm->nconsts) {
    tvm_set_error(vm, "string constants without a string type");
    return false;
  }
  /* C struct rules (docs/tcs/object-model.md §5). A class payload starts after
     the VM type pointer (matching the header with tcs2c is M-4) */
  vm->types_version = tvm_next_types_version();
  /* C module classes (--ref classes bound with tvm_host_type) use the C module
     layout and have no host_value (host_value is only for host data classes;
     docs/tcs/object-model.md §3) */
  for (uint32_t i = 0; i < vm->ntypes; i++)
    if (vm->types[i].tkind == TVM_T_CLASS && vm->type_ids[i] < TVM_TYPE_ID_VM)
      vm->types[i].flags &= (uint8_t)~TCS_TYPEFLAG_HOST_VALUE;
  const char *err =
      tcs_model_layout(vm->types, vm->ntypes, (uint32_t)sizeof(TvmObject),
                       (uint32_t)sizeof(void *));
  if (err) {
    tvm_set_error(vm, "type table: %s", err);
    return false;
  }
  for (uint32_t i = 0; i < vm->ntypes; i++) {
    TvmType *t = &vm->types[i];
    if (t->tkind == TVM_T_FUNC) {
      for (uint32_t k = 0; k < t->nparams; k++)
        if (!info_ok(vm, &t->params[k]))
          goto bad;
      for (uint32_t k = 0; k < t->nrets; k++)
        if (!info_ok(vm, &t->rets[k]))
          goto bad;
    }
    if (t->tkind == TVM_T_BOX && t->elem_kind > TVM_K_BOOL)
      goto bad;
    if (t->tkind == TVM_T_CLASS)
      for (uint32_t k = 0; k < t->nifaces; k++)
        if (t->ifaces[k] >= vm->ntypes ||
            (vm->types[t->ifaces[k]].tkind != TVM_T_IFACE &&
             vm->types[t->ifaces[k]].tkind != TVM_T_OBJECT))
          goto bad;
    if (t->tkind == TVM_T_CLASS || t->tkind == TVM_T_STRUCT)
      for (uint32_t k = 0; k < t->nleaves; k++) {
        TvmRegInfo info = {t->leaves[k].kind, t->leaves[k].type};
        if (!info_ok(vm, &info))
          goto bad;
      }
    if (t->tkind == TVM_T_DICT || t->tkind == TVM_T_SET) {
      /* key is a 1-leaf value (int / bool / ref; runtime/containers has no
       * float key) */
      TvmRegInfo key = {t->key_kind, t->key_type};
      if (t->key_kind == TVM_K_F32 || !info_ok(vm, &key))
        goto bad;
    }
  }
  return true;
bad:
  tvm_set_error(vm, "malformed type table");
  return false;
}

/* ---- Verification (docs/tcs/vm-design.md §9.4) and link ----
   Register kinds are fixed within a function, so checking each instruction
   against the operand kind table is enough. */

typedef struct Verify {
  TvmVm *vm;
  TvmProto *f;
  uint32_t pc;
} Verify;

static bool vfail(Verify *v, const char *fmt, ...) {
  char msg[512];
  va_list ap;
  va_start(ap, fmt);
  vsnprintf(msg, sizeof msg, fmt, ap);
  va_end(ap);
  tvm_set_error(v->vm, "verify %s pc %u: %s", v->f->name, v->pc, msg);
  return false;
}

static bool reg(Verify *v, uint32_t r, uint8_t kind) {
  if (r >= v->f->nregs)
    return vfail(v, "register r%u out of range", r);
  if (v->f->regs[r].kind != kind)
    return vfail(v, "register r%u has kind %u, want %u", r, v->f->regs[r].kind,
                 kind);
  return true;
}

/* Whether a value of type from can be placed in a location of type to: same
   type, to is object, or to is an interface and from is a class implementing
   it. TVM_NO_TYPE (a register holding only null) can be placed anywhere */
static bool assignable(TvmVm *vm, uint16_t from, uint16_t to) {
  if (from == to || from == TVM_NO_TYPE)
    return true;
  if (to >= vm->ntypes || from >= vm->ntypes)
    return false;
  const TvmType *tt = &vm->types[to], *ft = &vm->types[from];
  if (tt->tkind == TVM_T_OBJECT)
    return true;
  if (tt->tkind == TVM_T_IFACE && ft->tkind == TVM_T_CLASS)
    for (uint32_t k = 0; k < ft->nifaces; k++)
      if (ft->ifaces[k] == to)
        return true;
  return false;
}

/* Whether the value of register r can be placed in a location of type type */
static bool ref_type(Verify *v, uint32_t r, uint16_t type) {
  if (!reg(v, r, TVM_K_REF))
    return false;
  uint16_t t = v->f->regs[r].type;
  if (!assignable(v->vm, t, type))
    return vfail(v, "register r%u has type %u, want %u", r, t, type);
  return true;
}

/* The register value matches info (kind, type) */
static bool value(Verify *v, uint32_t r, const TvmRegInfo *info) {
  return info->kind == TVM_K_REF ? ref_type(v, r, info->type)
                                 : reg(v, r, info->kind);
}

/* A value of info can be written to the register (for ref, a type placeable in
 * the register's type; registers holding only null cannot be written) */
static bool dest(Verify *v, uint32_t r, const TvmRegInfo *info) {
  if (!reg(v, r, info->kind))
    return false;
  uint16_t t = v->f->regs[r].type;
  if (info->kind == TVM_K_REF &&
      (t == TVM_NO_TYPE || !assignable(v->vm, info->type, t)))
    return vfail(v, "register r%u has type %u, want %u", r, t, info->type);
  return true;
}

static bool type_of_kind(TvmVm *vm, uint32_t t, uint8_t tkind) {
  return t < vm->ntypes && vm->types[t].tkind == tkind;
}

static const TvmType *reg_type(Verify *v, uint32_t r, uint8_t tkind);

/* One kind character of a CALLR argument / return value (TvmIntrinsic in
 * tcsvm_internal.h) */
static bool spec_ok(Verify *v, uint32_t r, char spec, uint16_t arg0type,
                    bool out) {
  TvmVm *vm = v->vm;
  switch (spec) {
  case 'i':
    return reg(v, r, TVM_K_I32);
  case 'f':
    return reg(v, r, TVM_K_F32);
  case 'b':
    return reg(v, r, TVM_K_BOOL);
  case 's':
    return out ? dest(v, r, &(TvmRegInfo){TVM_K_REF, vm->string_type})
               : ref_type(v, r, vm->string_type);
  case 'o':
    return reg(v, r, TVM_K_REF) && (!out || v->f->regs[r].type != TVM_NO_TYPE);
  case 'L':
  case 'Q':
  case 'A':
  case 'D':
  case 'H':
  case 'F': {
    uint8_t tk = spec == 'L'   ? TVM_T_LIST
                 : spec == 'Q' ? TVM_T_QUEUE
                 : spec == 'A' ? TVM_T_ARRAY
                 : spec == 'D' ? TVM_T_DICT
                 : spec == 'H' ? TVM_T_SET
                               : TVM_T_FUNC;
    return reg_type(v, r, tk) != NULL;
  }
  case 'r':
    return out ? dest(v, r, &(TvmRegInfo){TVM_K_REF, arg0type})
               : ref_type(v, r, arg0type);
  case 'k': {
    if (!type_of_kind(vm, arg0type, TVM_T_DICT) &&
        !type_of_kind(vm, arg0type, TVM_T_SET))
      return vfail(v, "key of a non-dictionary");
    const TvmType *t = &vm->types[arg0type];
    TvmRegInfo info = {t->key_kind, t->key_type};
    return out ? dest(v, r, &info) : value(v, r, &info);
  }
  case 'e': {
    if (arg0type >= vm->ntypes)
      return vfail(v, "element of a non-collection");
    const TvmType *t = &vm->types[arg0type];
    if (t->elem_kind > TVM_K_REF)
      return vfail(v, "runtime function on struct elements");
    TvmRegInfo info = {t->elem_kind, t->elem_type};
    return out ? dest(v, r, &info) : value(v, r, &info);
  }
  default:
    return vfail(v, "bad runtime function spec");
  }
}

/* The leaves of one host function term (plan in tcsvm_host.c) match the
 * register kinds. Structs are checked per leaf */
static bool host_arg_ok(Verify *v, const TvmHostArg *x, uint32_t r, bool out) {
  if (!x->st)
    return spec_ok(v, r, x->kind, TVM_NO_TYPE, out);
  for (uint32_t k = 0; k < x->st->nleaves; k++)
    if (!reg(v, r + k, x->st->leaves[k].kind))
      return false;
  return true;
}

static const TvmType *reg_type(Verify *v, uint32_t r, uint8_t tkind) {
  if (!reg(v, r, TVM_K_REF))
    return NULL;
  uint16_t t = v->f->regs[r].type;
  if (t >= v->vm->ntypes || v->vm->types[t].tkind != tkind) {
    vfail(v, "register r%u is not of the expected type kind %u", r, tkind);
    return NULL;
  }
  return &v->vm->types[t];
}

/* Whether register r holds a type of the kind (no failure if not) */
static bool reg_type_quiet(Verify *v, uint32_t r, uint8_t tkind) {
  return r < v->f->nregs && v->f->regs[r].kind == TVM_K_REF &&
         v->f->regs[r].type < v->vm->ntypes &&
         v->vm->types[v->f->regs[r].type].tkind == tkind;
}

/* The register of an instruction on the elements of a List: a List, or a
 * Queue, whose elements are the List at its start */
static const TvmType *items_reg(Verify *v, uint32_t r) {
  if (!reg(v, r, TVM_K_REF))
    return NULL;
  uint16_t t = v->f->regs[r].type;
  if (t >= v->vm->ntypes || (v->vm->types[t].tkind != TVM_T_LIST &&
                             v->vm->types[t].tkind != TVM_T_QUEUE)) {
    vfail(v, "register r%u is not a List or a Queue", r);
    return NULL;
  }
  return &v->vm->types[t];
}

static bool string_reg(Verify *v, uint32_t r) {
  return reg_type(v, r, TVM_T_STRING) != NULL;
}

static bool jump(Verify *v, uint64_t ins) {
  int64_t target = (int64_t)v->pc + 1 + OFF24_OF(ins);
  if (target < 0 || target >= (int64_t)v->f->ncode)
    return vfail(v, "jump target %lld out of range", (long long)target);
  return true;
}

/* Rewrites leaf indices to byte offsets (linking field instructions) */
static uint64_t with_c(uint64_t ins, uint32_t c) {
  return (ins & ~((uint64_t)0xFFFF << 40)) | ((uint64_t)c << 40);
}
static uint64_t with_x(uint64_t ins, uint32_t x) {
  return (ins & ~((uint64_t)0xFF << 56)) | ((uint64_t)x << 56);
}

/* (kind, type) of array / List / Dictionary elements */
static TvmRegInfo elem_info(const TvmType *t) {
  TvmRegInfo info = {t->elem_kind, t->elem_type};
  return info;
}

static TvmRegInfo key_info(const TvmType *t) {
  TvmRegInfo info = {t->key_kind, t->key_type};
  return info;
}

static const uint8_t ld_kind[] = {TVM_K_I32, TVM_K_F32, TVM_K_BOOL, TVM_K_REF};

/* Kind of a 4-way instruction (I32 / F32 / B / REF) */
static uint8_t quad(uint32_t op, uint32_t first) {
  /* So that a range error on the caller's side does not read outside the table,
   * returns a nonexistent kind when out of range and fails the verification */
  return op >= first && op - first < 4 ? ld_kind[op - first] : 0xFF;
}

/* Whether a closure can be made from the function: the arguments and return
 * values are in the same order as function type t */
bool tvm_proto_matches(const TvmProto *g, const TvmType *t) {
  if (g->nparams != t->nparams || g->nret != t->nrets)
    return false;
  for (uint32_t k = 0; k < t->nparams; k++)
    if (g->regs[k].kind != t->params[k].kind ||
        g->regs[k].type != t->params[k].type)
      return false;
  for (uint32_t k = 0; k < t->nrets; k++)
    if (g->rets[k].kind != t->rets[k].kind ||
        g->rets[k].type != t->rets[k].type)
      return false;
  return true;
}

/* Function headers (arguments, return values, captures, register table).
   Instruction verification reads the callee's table, so all function headers
   are verified first */
static bool verify_header(TvmVm *vm, TvmProto *f) {
  Verify v = {vm, f, 0};
  if (f->nparams > f->nregs)
    return vfail(&v, "params exceed registers");
  for (uint32_t k = 0; k < f->nregs; k++)
    if (!info_ok(vm, &f->regs[k]))
      return vfail(&v, "register r%u bad kind or type", k);
  for (uint32_t k = 0; k < f->nret; k++)
    if (!info_ok(vm, &f->rets[k]))
      return vfail(&v, "bad return type");
  for (uint32_t k = 0; k < f->ncaps; k++)
    if (!info_ok(vm, &f->caps[k]))
      return vfail(&v, "bad capture type");
  return true;
}

static bool verify_proto(TvmVm *vm, TvmProto *f) {
  Verify v = {vm, f, 0};
  /* Range filled with null on call */
  f->zero_lo = f->zero_hi = f->nparams;
  for (uint32_t k = f->nparams; k < f->nregs; k++)
    if (f->regs[k].kind == TVM_K_REF) {
      if (f->zero_lo == f->zero_hi)
        f->zero_lo = (uint16_t)k;
      f->zero_hi = (uint16_t)(k + 1);
    }
  if (f->ncode == 0)
    return vfail(&v, "empty code");

  for (v.pc = 0; v.pc < f->ncode; v.pc++) {
    uint64_t ins = f->code[v.pc];
    uint32_t op = (uint32_t)(ins & 0xFF);
    uint32_t a = (uint32_t)(ins >> 8) & 0xFFFF;
    uint32_t b = (uint32_t)(ins >> 24) & 0xFFFF;
    uint32_t c = (uint32_t)(ins >> 40) & 0xFFFF;
    uint32_t x = (uint32_t)(ins >> 56) & 0xFF;
    uint32_t imm = (uint32_t)(ins >> 24);
    switch (op) {
    case TVM_OP_NOP:
    case TVM_OP_GC_COLLECT:
    case TVM_OP_RET0:
      break;
    case TVM_OP_TRACE:
      if (!vm->debug || imm >= vm->debug->nlines)
        return vfail(&v, "trace line %u out of range", imm);
      if (a && (a - 1 >= f->nregs || f->regs[a - 1].kind != TVM_K_REF))
        return vfail(&v, "trace self is not an object register");
      f->trace_self = (uint16_t)a;
      break;
    case TVM_OP_TVAL: {
      /* The value location takes c and x */
      uint32_t site = (uint32_t)(ins >> 40);
      if (!vm->debug || site >= vm->debug->nvals)
        return vfail(&v, "trace value %u out of range", site);
      const TvmTraceVal *tv = &vm->debug->vals[site];
      if (b >= tv->nleaves || a >= f->nregs ||
          f->regs[a].kind != tvm_debug_val_leaf_kind(vm, tv, b))
        return vfail(&v, "trace value leaf does not match");
      break;
    }
    case TVM_OP_MOV:
      if (a >= f->nregs || b >= f->nregs)
        return vfail(&v, "register out of range");
      if (f->regs[a].kind != f->regs[b].kind)
        return vfail(&v, "MOV between kinds");
      if (f->regs[a].kind == TVM_K_REF && !ref_type(&v, b, f->regs[a].type))
        return false;
      break;
    case TVM_OP_LDK:
      if (a >= f->nregs || f->regs[a].kind == TVM_K_REF)
        return vfail(&v, "LDK into ref or out of range");
      if (f->regs[a].kind == TVM_K_BOOL && imm > 1)
        return vfail(&v, "LDK bool not 0/1");
      break;
    case TVM_OP_LDNULL:
    case TVM_OP_NNULL:
      if (!reg(&v, a, TVM_K_REF))
        return false;
      break;
    case TVM_OP_LDSTR:
      if (imm >= vm->nconsts)
        return vfail(&v, "string constant %u out of range", imm);
      if (!string_reg(&v, a))
        return false;
      break;
    case TVM_OP_ADD_I32:
    case TVM_OP_SUB_I32:
    case TVM_OP_MUL_I32:
    case TVM_OP_DIV_I32:
    case TVM_OP_REM_I32:
    case TVM_OP_AND_I32:
    case TVM_OP_OR_I32:
    case TVM_OP_XOR_I32:
    case TVM_OP_SHL_I32:
    case TVM_OP_SHR_I32:
    case TVM_OP_CADD_I32:
    case TVM_OP_CSUB_I32:
    case TVM_OP_CMUL_I32:
    case TVM_OP_CMP_I32:
      if (!reg(&v, a, TVM_K_I32) || !reg(&v, b, TVM_K_I32) ||
          !reg(&v, c, TVM_K_I32))
        return false;
      break;
    case TVM_OP_NEG_I32:
    case TVM_OP_BNOT_I32:
    case TVM_OP_ADDI_I32:
    case TVM_OP_CNEG_I32:
      if (!reg(&v, a, TVM_K_I32) || !reg(&v, b, TVM_K_I32))
        return false;
      break;
    case TVM_OP_ADD_F32:
    case TVM_OP_SUB_F32:
    case TVM_OP_MUL_F32:
    case TVM_OP_DIV_F32:
      if (!reg(&v, a, TVM_K_F32) || !reg(&v, b, TVM_K_F32) ||
          !reg(&v, c, TVM_K_F32))
        return false;
      break;
    case TVM_OP_CMP_F32:
      if (!reg(&v, a, TVM_K_I32) || !reg(&v, b, TVM_K_F32) ||
          !reg(&v, c, TVM_K_F32))
        return false;
      break;
    case TVM_OP_NEG_F32:
      if (!reg(&v, a, TVM_K_F32) || !reg(&v, b, TVM_K_F32))
        return false;
      break;
    case TVM_OP_FMOD_F32:
      if (!reg(&v, a, TVM_K_F32) || !reg(&v, b, TVM_K_F32) ||
          !reg(&v, c, TVM_K_F32))
        return false;
      break;
    case TVM_OP_AND_B:
    case TVM_OP_OR_B:
    case TVM_OP_NE_B:
      if (!reg(&v, a, TVM_K_BOOL) || !reg(&v, b, TVM_K_BOOL) ||
          !reg(&v, c, TVM_K_BOOL))
        return false;
      break;
    case TVM_OP_NVAL:
      if (!reg(&v, a, TVM_K_BOOL))
        return false;
      break;
    case TVM_OP_I2F:
      if (!reg(&v, a, TVM_K_F32) || !reg(&v, b, TVM_K_I32))
        return false;
      break;
    case TVM_OP_F2I:
      if (!reg(&v, a, TVM_K_I32) || !reg(&v, b, TVM_K_F32))
        return false;
      break;
    case TVM_OP_NOT_B:
      if (!reg(&v, a, TVM_K_BOOL) || !reg(&v, b, TVM_K_BOOL))
        return false;
      break;
    case TVM_OP_EQ_I32:
    case TVM_OP_LT_I32:
    case TVM_OP_LE_I32:
      if (!reg(&v, a, TVM_K_BOOL) || !reg(&v, b, TVM_K_I32) ||
          !reg(&v, c, TVM_K_I32))
        return false;
      break;
    case TVM_OP_EQ_F32:
    case TVM_OP_LT_F32:
    case TVM_OP_LE_F32:
      if (!reg(&v, a, TVM_K_BOOL) || !reg(&v, b, TVM_K_F32) ||
          !reg(&v, c, TVM_K_F32))
        return false;
      break;
    case TVM_OP_EQ_B:
      if (!reg(&v, a, TVM_K_BOOL) || !reg(&v, b, TVM_K_BOOL) ||
          !reg(&v, c, TVM_K_BOOL))
        return false;
      break;
    case TVM_OP_EQ_REF:
      if (!reg(&v, a, TVM_K_BOOL) || !reg(&v, b, TVM_K_REF) ||
          !reg(&v, c, TVM_K_REF))
        return false;
      break;
    case TVM_OP_EQ_STR:
      if (!reg(&v, a, TVM_K_BOOL) || !ref_type(&v, b, vm->string_type) ||
          !ref_type(&v, c, vm->string_type))
        return false;
      break;
    case TVM_OP_JMP:
      if (!jump(&v, ins))
        return false;
      break;
    case TVM_OP_JT:
    case TVM_OP_JF:
      if (!reg(&v, a, TVM_K_BOOL) || !jump(&v, ins))
        return false;
      break;
    case TVM_OP_JNULL:
    case TVM_OP_JNN:
      if (!reg(&v, a, TVM_K_REF) || !jump(&v, ins))
        return false;
      break;
    case TVM_OP_JT_LT_I32:
    case TVM_OP_JF_LT_I32:
    case TVM_OP_JT_LE_I32:
    case TVM_OP_JF_LE_I32:
    case TVM_OP_JT_EQ_I32:
    case TVM_OP_JF_EQ_I32:
      if (!reg(&v, a, TVM_K_I32) || !reg(&v, b, TVM_K_I32) || !jump(&v, ins))
        return false;
      break;
    case TVM_OP_JT_LT_F32:
    case TVM_OP_JF_LT_F32:
    case TVM_OP_JT_LE_F32:
    case TVM_OP_JF_LE_F32:
    case TVM_OP_JT_EQ_F32:
    case TVM_OP_JF_EQ_F32:
      if (!reg(&v, a, TVM_K_F32) || !reg(&v, b, TVM_K_F32) || !jump(&v, ins))
        return false;
      break;
    case TVM_OP_LDS:
      if (imm >= vm->nstatics)
        return vfail(&v, "static %u out of range", imm);
      if (!dest(&v, a, &vm->static_info[imm]))
        return false;
      break;
    case TVM_OP_STS:
      if (imm >= vm->nstatics)
        return vfail(&v, "static %u out of range", imm);
      if (!value(&v, a, &vm->static_info[imm]))
        return false;
      break;
    case TVM_OP_NEW:
      if (c >= vm->ntypes || vm->types[c].tkind != TVM_T_CLASS)
        return vfail(&v, "NEW of non-class type %u", c);
      if (!dest(&v, a, &(TvmRegInfo){TVM_K_REF, (uint16_t)c}))
        return false;
      break;
    case TVM_OP_LDF_I32:
    case TVM_OP_LDF_F32:
    case TVM_OP_LDF_B:
    case TVM_OP_LDF_REF:
    case TVM_OP_STF_I32:
    case TVM_OP_STF_F32:
    case TVM_OP_STF_B:
    case TVM_OP_STF_REF: {
      bool load = op <= TVM_OP_LDF_REF;
      uint8_t kind = load ? quad(op, TVM_OP_LDF_I32) : quad(op, TVM_OP_STF_I32);
      uint32_t obj = load ? b : a, val = load ? a : b;
      const TvmType *t = reg_type(&v, obj, TVM_T_CLASS);
      if (!t)
        return false;
      if (c >= t->nleaves || t->leaves[c].kind != kind)
        return vfail(&v, "field %u of %s does not match", c, t->name);
      TvmRegInfo info = {kind, t->leaves[c].type};
      if (load ? !dest(&v, val, &info) : !value(&v, val, &info))
        return false;
      f->code[v.pc] = with_c(ins, t->leaves[c].offset);
      break;
    }
    case TVM_OP_NEWARR:
      if (c >= vm->ntypes || vm->types[c].tkind != TVM_T_ARRAY)
        return vfail(&v, "NEWARR of non-array type %u", c);
      if (!dest(&v, a, &(TvmRegInfo){TVM_K_REF, (uint16_t)c}) ||
          !reg(&v, b, TVM_K_I32))
        return false;
      break;
    case TVM_OP_ARR_LEN:
      if (!reg(&v, a, TVM_K_I32) || !reg_type(&v, b, TVM_T_ARRAY))
        return false;
      break;
    case TVM_OP_LDE_I32:
    case TVM_OP_LDE_F32:
    case TVM_OP_LDE_B:
    case TVM_OP_LDE_REF:
    case TVM_OP_STE_I32:
    case TVM_OP_STE_F32:
    case TVM_OP_STE_B:
    case TVM_OP_STE_REF:
    case TVM_OP_LIST_LD_I32:
    case TVM_OP_LIST_LD_F32:
    case TVM_OP_LIST_LD_B:
    case TVM_OP_LIST_LD_REF:
    case TVM_OP_LIST_ST_I32:
    case TVM_OP_LIST_ST_F32:
    case TVM_OP_LIST_ST_B:
    case TVM_OP_LIST_ST_REF: {
      bool list = op >= TVM_OP_LIST_LD_I32;
      uint32_t first = list ? TVM_OP_LIST_LD_I32 : TVM_OP_LDE_I32;
      bool load = op < first + 4;
      uint8_t kind = quad(op, load ? first : first + 4);
      uint32_t coll = load ? b : a, idx = load ? c : b, val = load ? a : c;
      const TvmType *t =
          list ? items_reg(&v, coll) : reg_type(&v, coll, TVM_T_ARRAY);
      if (!t)
        return false;
      if (t->elem_kind != kind)
        return vfail(&v, "element kind of %s does not match", t->name);
      TvmRegInfo info = elem_info(t);
      if (!reg(&v, idx, TVM_K_I32) ||
          (load ? !dest(&v, val, &info) : !value(&v, val, &info)))
        return false;
      break;
    }
    case TVM_OP_LDEF_I32:
    case TVM_OP_LDEF_F32:
    case TVM_OP_LDEF_B:
    case TVM_OP_LDEF_REF:
    case TVM_OP_STEF_I32:
    case TVM_OP_STEF_F32:
    case TVM_OP_STEF_B:
    case TVM_OP_STEF_REF: {
      bool load = op <= TVM_OP_LDEF_REF;
      uint8_t kind =
          load ? quad(op, TVM_OP_LDEF_I32) : quad(op, TVM_OP_STEF_I32);
      uint32_t arr = load ? b : a, idx = load ? c : b, val = load ? a : c;
      const TvmType *t = reg_type(&v, arr, TVM_T_ARRAY);
      if (!t)
        return false;
      if (t->elem_kind != TVM_K_STRUCT)
        return vfail(&v, "%s is not a struct array", t->name);
      const TvmType *s = &vm->types[t->elem_type];
      if (x >= s->nleaves || s->leaves[x].kind != kind)
        return vfail(&v, "leaf %u of %s does not match", x, s->name);
      if (s->leaves[x].offset > 0xFF)
        return vfail(&v, "leaf offset of %s exceeds 255", s->name);
      TvmRegInfo info = {kind, s->leaves[x].type};
      if (!reg(&v, idx, TVM_K_I32) ||
          (load ? !dest(&v, val, &info) : !value(&v, val, &info)))
        return false;
      f->code[v.pc] = with_x(ins, s->leaves[x].offset);
      break;
    }
    case TVM_OP_NEWLIST:
      if (c >= vm->ntypes || (vm->types[c].tkind != TVM_T_LIST &&
                              vm->types[c].tkind != TVM_T_QUEUE))
        return vfail(&v, "NEWLIST of non-list type %u", c);
      if (!dest(&v, a, &(TvmRegInfo){TVM_K_REF, (uint16_t)c}))
        return false;
      break;
    case TVM_OP_LIST_LEN:
    case TVM_OP_LIST_VER:
      if (!reg(&v, a, TVM_K_I32) || !reg_type(&v, b, TVM_T_LIST))
        return false;
      break;
    case TVM_OP_LIST_ADD_I32:
    case TVM_OP_LIST_ADD_F32:
    case TVM_OP_LIST_ADD_B:
    case TVM_OP_LIST_ADD_REF: {
      const TvmType *t = reg_type(&v, a, TVM_T_LIST);
      if (!t)
        return false;
      if (t->elem_kind != quad(op, TVM_OP_LIST_ADD_I32))
        return vfail(&v, "element kind of %s does not match", t->name);
      TvmRegInfo info = elem_info(t);
      if (!value(&v, b, &info))
        return false;
      break;
    }
    case TVM_OP_LIST_SORT: {
      const TvmType *t = reg_type(&v, a, TVM_T_LIST);
      const TvmType *ft = t ? reg_type(&v, b, TVM_T_FUNC) : NULL;
      if (!ft)
        return false;
      /* The comparison is (element leaves..., element leaves...) → int. struct
       * elements are expanded into leaves when passed */
      TvmRegInfo one = elem_info(t);
      const TvmLeaf *leaves = NULL;
      uint32_t n = 1;
      if (t->elem_kind == TVM_K_STRUCT) {
        leaves = vm->types[t->elem_type].leaves;
        n = vm->types[t->elem_type].nleaves;
      }
      if (ft->nparams != 2 * n || ft->nrets != 1 ||
          ft->rets[0].kind != TVM_K_I32)
        return vfail(&v, "sort comparison has a bad signature");
      for (uint32_t k = 0; k < 2 * n; k++) {
        TvmRegInfo want =
            leaves ? (TvmRegInfo){leaves[k % n].kind, leaves[k % n].type} : one;
        if (ft->params[k].kind != want.kind || ft->params[k].type != want.type)
          return vfail(&v, "sort comparison takes another element type");
      }
      break;
    }
    case TVM_OP_NEWDICT:
      if (c >= vm->ntypes ||
          (vm->types[c].tkind != TVM_T_DICT && vm->types[c].tkind != TVM_T_SET))
        return vfail(&v, "NEWDICT of non-dict type %u", c);
      if (!dest(&v, a, &(TvmRegInfo){TVM_K_REF, (uint16_t)c}))
        return false;
      break;
    case TVM_OP_DICT_LEN:
      /* The count of a Dictionary or a HashSet (both are a TcsDict) */
      if (!reg(&v, a, TVM_K_I32) ||
          (!reg_type_quiet(&v, b, TVM_T_SET) && !reg_type(&v, b, TVM_T_DICT)))
        return false;
      break;
    case TVM_OP_DICT_HAS:
    case TVM_OP_DICT_REMOVE:
    case TVM_OP_DICT_FIND:
    case TVM_OP_DICT_INS:
    case TVM_OP_DICT_ADD: {
      const TvmType *t = reg_type(&v, b, TVM_T_DICT);
      if (!t)
        return false;
      TvmRegInfo k = key_info(t);
      bool boolean = op == TVM_OP_DICT_HAS || op == TVM_OP_DICT_REMOVE;
      if (!reg(&v, a, boolean ? TVM_K_BOOL : TVM_K_I32) || !value(&v, c, &k))
        return false;
      break;
    }
    case TVM_OP_DICT_USED:
      if (!reg(&v, a, TVM_K_I32) || !reg_type(&v, b, TVM_T_DICT))
        return false;
      break;
    case TVM_OP_DICT_LIVE:
      if (!reg(&v, a, TVM_K_BOOL) || !reg_type(&v, b, TVM_T_DICT) ||
          !reg(&v, c, TVM_K_I32))
        return false;
      break;
    case TVM_OP_DICT_LDK: {
      const TvmType *t = reg_type(&v, b, TVM_T_DICT);
      if (!t)
        return false;
      TvmRegInfo k = key_info(t);
      if (!dest(&v, a, &k) || !reg(&v, c, TVM_K_I32))
        return false;
      break;
    }
    case TVM_OP_DICT_LDV_I32:
    case TVM_OP_DICT_LDV_F32:
    case TVM_OP_DICT_LDV_B:
    case TVM_OP_DICT_LDV_REF:
    case TVM_OP_DICT_STV_I32:
    case TVM_OP_DICT_STV_F32:
    case TVM_OP_DICT_STV_B:
    case TVM_OP_DICT_STV_REF:
    case TVM_OP_LIST_LDF_I32:
    case TVM_OP_LIST_LDF_F32:
    case TVM_OP_LIST_LDF_B:
    case TVM_OP_LIST_LDF_REF:
    case TVM_OP_LIST_STF_I32:
    case TVM_OP_LIST_STF_F32:
    case TVM_OP_LIST_STF_B:
    case TVM_OP_LIST_STF_REF: {
      /* Element / value leaf: x = 0 for a 1-leaf type, struct leaf x for a
       * struct. Rewrites x to a byte offset */
      bool dict = op >= TVM_OP_DICT_LDV_I32 && op <= TVM_OP_DICT_STV_REF;
      uint32_t first = dict ? TVM_OP_DICT_LDV_I32 : TVM_OP_LIST_LDF_I32;
      bool load = op < first + 4;
      uint8_t kind = quad(op, load ? first : first + 4);
      uint32_t coll = load ? b : a, idx = load ? c : b, val = load ? a : c;
      const TvmType *t =
          dict ? reg_type(&v, coll, TVM_T_DICT) : items_reg(&v, coll);
      if (!t)
        return false;
      TvmRegInfo info;
      uint32_t off;
      if (t->elem_kind == TVM_K_STRUCT) {
        const TvmType *st = &vm->types[t->elem_type];
        if (x >= st->nleaves || st->leaves[x].kind != kind)
          return vfail(&v, "leaf %u of %s does not match", x, st->name);
        info.kind = kind;
        info.type = st->leaves[x].type;
        off = st->leaves[x].offset;
      } else {
        if (x != 0 || t->elem_kind != kind)
          return vfail(&v, "element of %s does not match", t->name);
        info = elem_info(t);
        off = 0;
      }
      if (off > 0xFF)
        return vfail(&v, "leaf offset exceeds 255");
      if (!reg(&v, idx, TVM_K_I32) ||
          (load ? !dest(&v, val, &info) : !value(&v, val, &info)))
        return false;
      f->code[v.pc] = with_x(ins, off);
      break;
    }
    case TVM_OP_LIST_PUSH0:
    case TVM_OP_LIST_CLEAR:
      if (!reg_type(&v, a, TVM_T_LIST))
        return false;
      break;
    case TVM_OP_LIST_INSERT0:
    case TVM_OP_LIST_REMOVE_AT:
      if (!reg_type(&v, a, TVM_T_LIST) || !reg(&v, b, TVM_K_I32))
        return false;
      break;
    case TVM_OP_LIST_CHK:
      if (!reg_type(&v, a, TVM_T_LIST) || !reg(&v, b, TVM_K_I32) ||
          !reg(&v, c, TVM_K_I32))
        return false;
      break;
    case TVM_OP_ISTYPE:
      if (c >= vm->ntypes || !reg(&v, a, TVM_K_BOOL) || !reg(&v, b, TVM_K_REF))
        return vfail(&v, "bad ISTYPE");
      break;
    case TVM_OP_CAST:
    case TVM_OP_ASCAST:
      if (c >= vm->ntypes || !reg(&v, b, TVM_K_REF) ||
          !dest(&v, a, &(TvmRegInfo){TVM_K_REF, (uint16_t)c}))
        return vfail(&v, "bad CAST");
      break;
    case TVM_OP_BOX_I32:
    case TVM_OP_BOX_F32:
    case TVM_OP_BOX_B:
    case TVM_OP_UNBOX_I32:
    case TVM_OP_UNBOX_F32:
    case TVM_OP_UNBOX_B: {
      bool box = op <= TVM_OP_BOX_B;
      uint8_t kind = quad(op, box ? TVM_OP_BOX_I32 : TVM_OP_UNBOX_I32);
      if (!type_of_kind(vm, c, TVM_T_BOX) || vm->types[c].elem_kind != kind)
        return vfail(&v, "bad box type");
      if (box ? !(reg(&v, a, TVM_K_REF) && v.f->regs[a].type != TVM_NO_TYPE &&
                  assignable(vm, (uint16_t)c, v.f->regs[a].type) &&
                  reg(&v, b, kind))
              : !(reg(&v, a, kind) && reg(&v, b, TVM_K_REF)))
        return vfail(&v, "bad box operands");
      break;
    }
    case TVM_OP_CLONE:
      if (!reg_type(&v, b, TVM_T_CLASS) ||
          !dest(&v, a, &(TvmRegInfo){TVM_K_REF, v.f->regs[b].type}))
        return false;
      break;
    case TVM_OP_CHR:
      if (!string_reg(&v, a) || !reg(&v, b, TVM_K_I32))
        return false;
      break;
    case TVM_OP_CALLR: {
      if (c >= vm->nintrinsics)
        return vfail(&v, "runtime function %u out of range", c);
      const TvmIntrinsic *in = vm->intrinsics[c];
      uint16_t arg0 = a < f->nregs ? f->regs[a].type : TVM_NO_TYPE;
      const TvmHostPlan *plan = vm->host_plans[c];
      if (plan) {
        /* Host functions that copy structs or outs: value argument leaves start
         * at a, return value and out leaves start at b */
        for (uint32_t k = 0; k < plan->nargs; k++) {
          const TvmHostArg *x = &plan->args[k];
          if (!host_arg_ok(&v, x, (x->byref ? b : a) + x->reg, x->byref))
            return x->st ? vfail(&v,
                                 "argument %u of %s: the call does not pass "
                                 "the leaves of struct %s",
                                 k, in->name, x->st->name)
                         : vfail(&v, "argument %u of %s", k, in->name);
        }
        if (plan->ret.kind && !host_arg_ok(&v, &plan->ret, b, true))
          return plan->ret.st ? vfail(&v,
                                      "result of %s: the call does not take "
                                      "the leaves of struct %s",
                                      in->name, plan->ret.st->name)
                              : vfail(&v, "result of %s", in->name);
        break;
      }
      for (uint32_t k = 0; in->params[k]; k++)
        if (!spec_ok(&v, a + k, in->params[k], arg0, false))
          return vfail(&v, "argument %u of %s", k, in->name);
      for (uint32_t k = 0; in->rets[k]; k++)
        if (!spec_ok(&v, b + k, in->rets[k], arg0, true))
          return vfail(&v, "result %u of %s", k, in->name);
      break;
    }
    case TVM_OP_CALLI: {
      if (c >= vm->nselectors)
        return vfail(&v, "selector %u out of range", c);
      const TvmType *ft = &vm->types[vm->selectors[c].functype];
      if (!reg(&v, a, TVM_K_REF))
        return false;
      for (uint32_t k = 0; k < ft->nparams; k++)
        if (!value(&v, a + 1 + k, &ft->params[k]))
          return false;
      for (uint32_t k = 0; k < ft->nrets; k++)
        if (!dest(&v, b + k, &ft->rets[k]))
          return false;
      break;
    }
    case TVM_OP_CLOSURE: {
      if (c >= vm->nfuncs)
        return vfail(&v, "function %u out of range", c);
      const TvmProto *g = &vm->funcs[c];
      const TvmType *ft = reg_type(&v, a, TVM_T_FUNC);
      if (!ft)
        return false;
      if (!tvm_proto_matches(g, ft))
        return vfail(&v, "%s does not match the function type %s", g->name,
                     ft->name);
      for (uint32_t k = 0; k < g->ncaps; k++)
        if (!value(&v, b + k, &g->caps[k]))
          return false;
      break;
    }
    case TVM_OP_LDCAP:
      if (c >= f->ncaps)
        return vfail(&v, "capture %u out of range", c);
      if (!dest(&v, a, &f->caps[c]))
        return false;
      break;
    case TVM_OP_CALL: {
      if (c >= vm->nfuncs)
        return vfail(&v, "function %u out of range", c);
      const TvmProto *g = &vm->funcs[c];
      if (g->ncaps)
        return vfail(&v, "CALL of a function with captures (%s)", g->name);
      for (uint32_t k = 0; k < g->nparams; k++)
        if (!value(&v, a + k, &g->regs[k]))
          return false;
      for (uint32_t k = 0; k < g->nret; k++)
        if (!dest(&v, b + k, &g->rets[k]))
          return false;
      break;
    }
    case TVM_OP_CALLD: {
      if (c >= vm->ntypes || vm->types[c].tkind != TVM_T_FUNC)
        return vfail(&v, "CALLD with non-function type %u", c);
      const TvmType *ft = &vm->types[c];
      if (!ref_type(&v, a, (uint16_t)c))
        return false;
      for (uint32_t k = 0; k < ft->nparams; k++)
        if (!value(&v, a + 1 + k, &ft->params[k]))
          return false;
      for (uint32_t k = 0; k < ft->nrets; k++)
        if (!dest(&v, b + k, &ft->rets[k]))
          return false;
      break;
    }
    case TVM_OP_RET:
      for (uint32_t k = 0; k < f->nret; k++)
        if (!value(&v, a + k, &f->rets[k]))
          return false;
      break;
    case TVM_OP_CONCAT:
      if (!string_reg(&v, a) || !ref_type(&v, b, vm->string_type) ||
          !ref_type(&v, c, vm->string_type))
        return false;
      break;
    case TVM_OP_I2S:
      if (!string_reg(&v, a) || !reg(&v, b, TVM_K_I32))
        return false;
      break;
    case TVM_OP_F2S:
      if (!string_reg(&v, a) || !reg(&v, b, TVM_K_F32))
        return false;
      break;
    case TVM_OP_B2S:
      if (!string_reg(&v, a) || !reg(&v, b, TVM_K_BOOL))
        return false;
      break;
    case TVM_OP_PRINT_I32:
      if (!reg(&v, a, TVM_K_I32))
        return false;
      break;
    case TVM_OP_PRINT_F32:
      if (!reg(&v, a, TVM_K_F32))
        return false;
      break;
    case TVM_OP_PRINT_B:
      if (!reg(&v, a, TVM_K_BOOL))
        return false;
      break;
    case TVM_OP_PRINT_S:
      if (!ref_type(&v, a, vm->string_type) || vm->string_type == TVM_NO_TYPE)
        return vfail(&v, "PRINT_S needs a string");
      break;
    default:
      return vfail(&v, "unknown op %u", op);
    }
    if (op == TVM_OP_RET && f->nret == 0)
      return vfail(&v, "RET in a void function");
    if (op == TVM_OP_RET0 && f->nret != 0)
      return vfail(&v, "RET0 in a function with results");
  }
  /* The last instruction does not fall through */
  uint32_t last = (uint32_t)(f->code[f->ncode - 1] & 0xFF);
  if (last != TVM_OP_RET && last != TVM_OP_RET0 && last != TVM_OP_JMP) {
    v.pc = f->ncode - 1;
    return vfail(&v, "code falls off the end");
  }
  for (uint32_t k = 0; k < f->nlines; k++)
    if (f->lines[k].pc >= f->ncode ||
        (k > 0 && f->lines[k].pc < f->lines[k - 1].pc))
      return vfail(&v, "bad line table");
  return true;
}

/* ---- Entry ---- */

TvmStatus tvm_load(TvmVm *vm, const uint8_t *bytes, size_t size) {
  if (vm->nfuncs) {
    tvm_set_error(vm, "one module per VM (use tvm_apply to reload)");
    return TVM_LOAD_ERROR;
  }
  TvmStatus st = tvm_load_module(vm, bytes, size);
  if (st != TVM_OK)
    return st;
  /* static initializer: runs the functions whose names end with "<static>" in
   * order */
  for (uint32_t i = 0; i < vm->nfuncs; i++) {
    const char *name = vm->funcs[i].name;
    size_t len = strlen(name);
    if (len >= 8 && strcmp(name + len - 8, "<static>") == 0) {
      st = tvm_call(vm, (int32_t)i, NULL, 0, NULL, 0);
      if (st != TVM_OK)
        return st;
    }
  }
  return TVM_OK;
}

TvmStatus tvm_load_module(TvmVm *vm, const uint8_t *bytes, size_t size) {
  Reader r = {bytes, bytes + size, false};
  LoadKeys keys;
  memset(&keys, 0, sizeof keys);
  bool linked = parse(vm, &r, &keys) && layout(vm) && link(vm, &keys);
  keys_free(&keys, vm->nfuncs);
  if (!linked || !tvm_host_plans(vm))
    return TVM_LOAD_ERROR;
  for (uint32_t i = 0; i < vm->nstatics; i++)
    if (!info_ok(vm, &vm->static_info[i])) {
      tvm_set_error(vm, "static %u: bad kind or type", i);
      return TVM_LOAD_ERROR;
    }
  for (uint32_t i = 0; i < vm->nfuncs; i++)
    if (!verify_header(vm, &vm->funcs[i]))
      return TVM_LOAD_ERROR;
  for (uint32_t i = 0; i < vm->nselectors; i++)
    if (!type_of_kind(vm, vm->selectors[i].functype, TVM_T_FUNC)) {
      tvm_set_error(vm, "selector %u: bad function type", i);
      return TVM_LOAD_ERROR;
    }
  /* itable: functions take (the class's self, the arguments of the function
   * type...) and return the return values of the function type */
  for (uint32_t i = 0; i < vm->ntypes; i++) {
    const TvmType *t = &vm->types[i];
    for (uint32_t k = 0; t->tkind == TVM_T_CLASS && k < t->nitable; k++) {
      const TvmItable *it = &t->itable[k];
      bool ok = it->selector < vm->nselectors && it->func < vm->nfuncs &&
                (k == 0 || t->itable[k - 1].selector < it->selector);
      if (ok) {
        const TvmProto *g = &vm->funcs[it->func];
        const TvmType *ft = &vm->types[vm->selectors[it->selector].functype];
        ok = g->ncaps == 0 && g->nparams == ft->nparams + 1 &&
             g->nret == ft->nrets && g->regs[0].kind == TVM_K_REF &&
             g->regs[0].type == i;
        for (uint32_t p = 0; ok && p < ft->nparams; p++)
          ok = g->regs[p + 1].kind == ft->params[p].kind &&
               g->regs[p + 1].type == ft->params[p].type;
        for (uint32_t p = 0; ok && p < ft->nrets; p++)
          ok = g->rets[p].kind == ft->rets[p].kind &&
               g->rets[p].type == ft->rets[p].type;
      }
      if (!ok) {
        tvm_set_error(vm, "type %s: bad itable entry %u", t->name, k);
        return TVM_LOAD_ERROR;
      }
    }
  }
  for (uint32_t i = 0; i < vm->nfuncs; i++)
    if (!verify_proto(vm, &vm->funcs[i]))
      return TVM_LOAD_ERROR;
  if (vm->entry != -1 && (vm->entry < 0 || (uint32_t)vm->entry >= vm->nfuncs)) {
    tvm_set_error(vm, "bad entry");
    return TVM_LOAD_ERROR;
  }
  /* Static field table: slots and leaf counts must match the static kind table
   */
  for (uint32_t i = 0; i < vm->nstatic_fields; i++) {
    const TvmStaticField *f = &vm->static_fields[i];
    bool ok = f->slot < vm->nstatics;
    if (ok && f->kind == TVM_K_STRUCT) {
      ok = f->type < vm->ntypes && vm->types[f->type].tkind == TVM_T_STRUCT &&
           f->slot + vm->types[f->type].nleaves <= vm->nstatics;
      for (uint32_t k = 0; ok && k < vm->types[f->type].nleaves; k++)
        ok = vm->static_info[f->slot + k].kind ==
             vm->types[f->type].leaves[k].kind;
    } else if (ok)
      ok = vm->static_info[f->slot].kind == f->kind;
    if (!ok) {
      tvm_set_error(vm, "static field %u: bad slot or type", i);
      return TVM_LOAD_ERROR;
    }
  }
  return TVM_OK;
}

bool tvm_names(const char *text, const char *name) {
  size_t n = strlen(name), len = strlen(text);
  if (strncmp(text, name, n) != 0)
    return false;
  /* The text of a method is its C# name and its parameter types in
     parentheses. A lambda of the method has more after them */
  return text[n] == '\0' || (text[n] == '(' && text[len - 1] == ')');
}

int32_t tvm_find(TvmVm *vm, const char *name) {
  int32_t found = -1;
  for (uint32_t i = 0; i < vm->nfuncs; i++) {
    if (strcmp(vm->funcs[i].name, name) == 0)
      return (int32_t)i;
    if (tvm_names(vm->funcs[i].name, name))
      found = found == -1 ? (int32_t)i : -2;
  }
  return found < 0 ? -1 : found;
}

int32_t tvm_entry(TvmVm *vm) { return vm->entry; }

TvmStatus tvm_call(TvmVm *vm, int32_t func, const TvmSlot *args, size_t nargs,
                   TvmSlot *rets, size_t nrets) {
  if (func < 0 || (uint32_t)func >= vm->nfuncs) {
    tvm_set_error(vm, "no such function %d", func);
    return TVM_LOAD_ERROR;
  }
  const TvmProto *proto = &vm->funcs[func];
  if (nargs != proto->nparams || nrets < proto->nret || proto->ncaps) {
    tvm_set_error(vm,
                  "%s takes %u argument slots and returns %u (given %zu and "
                  "room for %zu)",
                  proto->name, proto->nparams, proto->nret, nargs, nrets);
    return TVM_LOAD_ERROR;
  }
  vm->faulting = false;
  /* shared heap: during a VM call, no collection happens even on returning from
   * a C module function (host function) */
  vm->heap->enter();
  TvmStatus st = tvm_run(vm, proto, args, rets);
  vm->heap->leave();
  return st;
}
