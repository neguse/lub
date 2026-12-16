/* Applying a hot reload (docs/tcs/vm-design.md §12, docs/tcs/object-model.md
   §6, §7). Loads the new version's module into another VM, maps the types and
   closure functions of the running module onto it with the shared rule
   (runtime/model/tcs_migrate; state loading uses the same one), moves the heap
   and statics to the new version's types and swaps the function table.

   Stages:
   1. Load: parse / verify / link the new version in another VM. Failure is
   TVM_LOAD_ERROR (the state stays at the old version)
   2. Plan: the restart reasons the compiler sent, the type mapping, and a check
   that the types of live objects and the functions of closures exist in the new
   version. A reason, a type that cannot become its new type, or an object with
   no match gives TVM_RESTART (the state stays at the old version)
   3. Apply: recreate objects whose layout changes with the new layout (shared
   tcs_migrate_value) and write the forwarding target into the old object, move
   the types of other objects over to the new version, move statics by name,
   swap the module, and repoint all references with the shared walker to the
   forwarding targets. There is no failure path here (allocation failure aborts)
   4. initializer: run the initializers of added (and retyped) fields for each
   recreated instance. Run the initializers of added statics and re-evaluated
   statics (`Type.<reload-static>`)
   5. hook: OnReload() for each live instance of types that have OnReload, then
   the static OnReload() of the entry type

   Initializers are functions of the new version, so they run after the apply
   (once the types and the heap are consistent with the new version). As with
   hooks, a fault becomes a warning (the field keeps its zero value), and the
   apply is not rolled back (docs/tcs/object-model.md §6). */
#include "../tcs-runtime/model/tcs_migrate.h"
#include "../tcs-runtime/model/tcs_walk.h"
#include "tcsvm_internal.h"

#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define NONE 0xFFFFFFFFu

typedef struct Reload {
  TvmVm *vm; /* Old version (the new version after the apply) */
  TvmVm *nv; /* The VM that loaded the new version (after the apply it holds the
                module of the old version and releases it) */
  char **reasons; /* Restart reasons from the compiler (the plan bytes) */
  uint32_t nreasons;
  TcsMap map;       /* Old types → new types (map.to: NONE means none) */
  uint8_t *rebuild; /* Per old type: recreate objects (or elements) with the new
                       layout */
  TcsFunc *old_funcs, *new_funcs; /* The functions of the two versions */
  uint32_t *proto_map; /* Old function → new function (NONE is undecided, NONE -
                          1 is none) */
  char warnings[sizeof(((TvmVm *)0)->error)];
} Reload;

static void *xalloc(void *p) {
  if (!p)
    abort(); /* The apply stage has no failure path (docs/tcs/vm-design.md
                §12.1) */
  return p;
}

static void warn(Reload *rl, const char *fmt, ...) {
  size_t used = strlen(rl->warnings);
  if (used + 2 >= sizeof rl->warnings)
    return;
  va_list ap;
  va_start(ap, fmt);
  vsnprintf(rl->warnings + used, sizeof rl->warnings - used, fmt, ap);
  va_end(ap);
}

static TvmStatus restart(Reload *rl, const char *fmt, const char *what) {
  tvm_set_error(rl->vm, fmt, what);
  return TVM_RESTART;
}

/* ---- 2. Plan ---- */

/* Type mapping and whether to recreate. A type that cannot become the type of
 * the same name is a restart, whether or not an object of it is live */
static TvmStatus plan_types(Reload *rl) {
  TvmVm *vm = rl->vm, *nv = rl->nv;
  const char *err =
      tcs_map_types(vm->types, vm->ntypes, nv->types, nv->ntypes, &rl->map);
  if (err) {
    tvm_set_error(vm, "%s", err);
    return TVM_LOAD_ERROR;
  }
  for (uint32_t j = 0; j < nv->ntypes; j++)
    if (rl->map.types[j].change == TCS_MAP_MISMATCH) {
      tvm_set_error(vm, "restart required: type %s %s", nv->types[j].name,
                    rl->map.types[j].mismatch);
      return TVM_RESTART;
    }
  rl->rebuild = (uint8_t *)xalloc(calloc(vm->ntypes ? vm->ntypes : 1, 1));
  for (uint32_t i = 0; i < vm->ntypes; i++)
    rl->rebuild[i] = rl->map.to[i] != NONE &&
                     rl->map.types[rl->map.to[i]].change == TCS_MAP_RELAYOUT;
  return TVM_OK;
}

TcsFunc *tvm_funcs_describe(const TvmVm *vm) {
  TcsFunc *funcs =
      (TcsFunc *)calloc(vm->nfuncs ? vm->nfuncs : 1, sizeof(TcsFunc));
  if (!funcs)
    return NULL;
  for (uint32_t i = 0; i < vm->nfuncs; i++) {
    const TvmProto *p = &vm->funcs[i];
    funcs[i] = (TcsFunc){p->name,  p->print, 0,       p->nparams, p->nret,
                         p->ncaps, p->regs,  p->rets, p->caps};
  }
  if (!tcs_func_count_lambdas(funcs, vm->nfuncs)) {
    free(funcs);
    return NULL;
  }
  return funcs;
}

/* The new version of a closure's function (the shared rule: tcs_map_func) */
static uint32_t map_proto(Reload *rl, const TvmProto *op) {
  TvmVm *vm = rl->vm, *nv = rl->nv;
  uint32_t oi = (uint32_t)(op - vm->funcs);
  if (rl->proto_map[oi] != NONE)
    return rl->proto_map[oi];
  uint32_t found =
      tcs_map_func(vm->types, vm->ntypes, rl->old_funcs, vm->nfuncs, oi,
                   nv->types, nv->ntypes, rl->new_funcs, nv->nfuncs);
  return rl->proto_map[oi] = found == NONE ? NONE - 1 : found;
}

/* List of live VM objects (excluding blobs and constants). In shared heap,
   taken from the old generation after the frame-boundary collection (excluding
   C module objects) */
typedef struct Objs {
  void **p;
  size_t n, cap;
  TvmVm *vm;
} Objs;

static void objs_add(Objs *o, void *p) {
  if (o->n == o->cap) {
    o->cap = o->cap ? o->cap * 2 : 256;
    o->p = (void **)xalloc(realloc(o->p, o->cap * sizeof(void *)));
  }
  o->p[o->n++] = p;
}

/* The heap is one per process: an object belongs to the VM whose type table
 * holds its type */
static void objs_each(void *payload, uint32_t kind, void *ctx) {
  Objs *o = (Objs *)ctx;
  const TvmType *t = TVM_TYPE(payload);
  if (kind == TVM_KIND_OBJECT && t >= o->vm->types &&
      t < o->vm->types + o->vm->ntypes &&
      !(GC_HEADER(payload)->flags & (TVM_GC_STATIC | TVM_GC_RELOADED)))
    objs_add(o, payload);
}

static Objs snapshot(TvmVm *vm) {
  Objs o = {0};
  o.vm = vm;
  vm->heap->each(objs_each, &o);
  return o;
}

/* The types of live objects and the functions of closures must exist in the new
 * version */
static TvmStatus plan_heap(Reload *rl) {
  TvmVm *vm = rl->vm;
  rl->proto_map = (uint32_t *)xalloc(
      malloc((vm->nfuncs ? vm->nfuncs : 1) * sizeof(uint32_t)));
  rl->old_funcs = (TcsFunc *)xalloc(tvm_funcs_describe(vm));
  rl->new_funcs = (TcsFunc *)xalloc(tvm_funcs_describe(rl->nv));
  for (uint32_t i = 0; i < vm->nfuncs; i++)
    rl->proto_map[i] = NONE;
  Objs objs = snapshot(vm);
  for (size_t i = 0; i < objs.n; i++) {
    const TvmType *t = TVM_TYPE(objs.p[i]);
    if (rl->map.to[t - vm->types] == NONE) {
      free(objs.p);
      return restart(
          rl, "a live object has type %s, which the new version does not have",
          t->name);
    }
    if (t->tkind == TVM_T_FUNC) {
      const TvmClosure *c = (const TvmClosure *)objs.p[i];
      if (map_proto(rl, c->proto) == NONE - 1) {
        free(objs.p);
        return restart(rl,
                       "a live closure runs %s, which the new version does not "
                       "have with the same shape",
                       c->proto->name);
      }
    }
  }
  free(objs.p);
  if ((vm->nconsts || vm->nretired) && rl->nv->string_type == TVM_NO_TYPE)
    return restart(rl, "%s",
                   "the new version has no string type, but the old one has "
                   "string constants");
  return TVM_OK;
}

/* ---- 3. Apply ---- */

static void forward(void *old, void *nw) {
  GC_HEADER(old)->flags |= TVM_GC_RELOADED;
  GC_HEADER(old)->type =
      (const TvmType *)nw; /* The type of the old object is no longer read */
  GC_HEADER(old)->kind =
      TVM_KIND_BLOB; /* The GC does not walk inside it (in shared heap it
                        disappears at the next collection) */
}

static void root(TvmVm *vm, void *p) {
  if (vm->nreload_roots == vm->capreload_roots) {
    size_t cap = vm->capreload_roots ? vm->capreload_roots * 2 : 64;
    vm->reload_roots =
        (void **)xalloc(realloc(vm->reload_roots, cap * sizeof(void *)));
    vm->capreload_roots = cap;
  }
  vm->reload_roots[vm->nreload_roots++] = p;
}

/* n elements from old struct type ot to new nt (each with its own element size)
 */
static void migrate_elems(Reload *rl, const TvmType *ot, const char *src,
                          uint32_t osize, const TvmType *nt, char *dst,
                          uint32_t nsize, uint32_t n) {
  for (uint32_t i = 0; i < n; i++)
    tcs_migrate_value(&rl->map, ot, src + (size_t)i * osize, nt,
                      dst + (size_t)i * nsize);
}

/* One element of a container from the old shape of its type to the new */
typedef struct ElemMove {
  Reload *rl;
  const TvmType *ot, *nt;
} ElemMove;

static void move_elem(void *ctx, const void *from, void *to) {
  ElemMove *m = (ElemMove *)ctx;
  tcs_migrate_value(&m->rl->map, m->ot, (const char *)from, m->nt, (char *)to);
}

/* Moves an object to the new type. Recreated class instances are pushed as
 * roots for the initializers */
static void migrate_object(Reload *rl, void *p) {
  TvmVm *vm = rl->vm, *nv = rl->nv;
  const TvmType *ot = TVM_TYPE(((TvmObject *)p));
  uint32_t oi = (uint32_t)(ot - vm->types);
  const TvmType *nt = &nv->types[rl->map.to[oi]];
  if (!rl->rebuild[oi]) {
    if (ot->tkind == TVM_T_CLASS)
      tvm_class_init(nv, (TvmObject *)p, nt);
    else
      TVM_TYPE(((TvmObject *)p)) = nt;
    if (ot->tkind == TVM_T_FUNC) {
      TvmClosure *c = (TvmClosure *)p;
      c->proto = &nv->funcs[rl->proto_map[c->proto - vm->funcs]];
    }
    return;
  }
  switch (ot->tkind) {
  case TVM_T_CLASS: {
    TvmObject *o = (TvmObject *)xalloc(tvm_alloc(vm, nt->size));
    tvm_class_init(nv, o, nt);
    tcs_migrate_value(&rl->map, ot, (const char *)p, nt, (char *)o);
    if ((ot->flags & TCS_TYPEFLAG_HOST_VALUE) &&
        (nt->flags & TCS_TYPEFLAG_HOST_VALUE))
      TVM_HOST_VALUE(o) = TVM_HOST_VALUE(p);
    forward(p, o);
    root(vm, o);
    break;
  }
  case TVM_T_ARRAY: {
    TvmArray *a = (TvmArray *)p;
    TvmArray *b = (TvmArray *)xalloc(
        tvm_alloc(vm, sizeof(TvmArray) + (size_t)a->len * nt->elem_size));
    TVM_TYPE(b) = nt;
    b->len = a->len;
    migrate_elems(rl, &vm->types[ot->elem_type], ARR_DATA(a), ot->elem_size,
                  &nv->types[nt->elem_type], ARR_DATA(b), nt->elem_size,
                  (uint32_t)a->len);
    forward(p, b);
    root(vm, b);
    break;
  }
  case TVM_T_LIST:
  case TVM_T_QUEUE: {
    /* The List object (or the List at the start of the Queue) stays the same,
     * and its elements are laid out again in the new shape */
    ElemMove move = {rl, &vm->types[ot->elem_type], &nv->types[nt->elem_type]};
    TcsFault fault;
    if ((fault = tcs_list_relayout(&vm->containers, (TcsList *)p, nt->elem_size,
                                   move_elem, &move)) != TCS_FAULT_NONE)
      abort(); /* The apply stage has no failure path */
    TVM_TYPE(((TvmObject *)p)) = nt;
    break;
  }
  case TVM_T_DICT: {
    /* The Dictionary object stays the same, and its values are laid out again
     * in the new shape (the entry indexes stay, so the table stays) */
    ElemMove move = {rl, &vm->types[ot->elem_type], &nv->types[nt->elem_type]};
    TcsFault fault;
    if ((fault = tcs_dict_relayout(&vm->containers, (TcsDict *)p, nt->elem_size,
                                   move_elem, &move)) != TCS_FAULT_NONE)
      abort(); /* The apply stage has no failure path */
    TVM_TYPE(((TvmObject *)p)) = nt;
    break;
  }
  default:
    TVM_TYPE(((TvmObject *)p)) = nt;
    break;
  }
}

void tvm_slot_to_mem(uint8_t kind, TvmSlot s, char *p) {
  switch (kind) {
  case TVM_K_I32:
    memcpy(p, &s.i, 4);
    break;
  case TVM_K_F32:
    memcpy(p, &s.f, 4);
    break;
  case TVM_K_BOOL:
    *(uint8_t *)p = (uint8_t)s.i;
    break;
  default:
    memcpy(p, &s.p, sizeof(void *));
    break;
  }
}

TvmSlot tvm_mem_to_slot(uint8_t kind, const char *p) {
  TvmSlot s = {0};
  switch (kind) {
  case TVM_K_I32:
    memcpy(&s.i, p, 4);
    break;
  case TVM_K_F32:
    memcpy(&s.f, p, 4);
    break;
  case TVM_K_BOOL:
    s.i = *(const uint8_t *)p;
    break;
  default:
    memcpy(&s.p, p, sizeof(void *));
    break;
  }
  return s;
}

/* Moves statics by name. A struct static has its leaves assembled into a value,
 * moved with the mapping of its struct, then put back into leaves */
static void migrate_statics(Reload *rl) {
  TvmVm *vm = rl->vm, *nv = rl->nv;
  for (uint32_t i = 0; i < nv->nstatic_fields; i++) {
    const TvmStaticField *nf = &nv->static_fields[i];
    const TvmStaticField *of = NULL;
    for (uint32_t k = 0; k < vm->nstatic_fields && !of; k++)
      if (strcmp(vm->static_fields[k].name, nf->name) == 0)
        of = &vm->static_fields[k];
    if (!of ||
        !tcs_same_info(vm->types, vm->ntypes, (TcsInfo){of->kind, of->type},
                       nv->types, nv->ntypes, (TcsInfo){nf->kind, nf->type}))
      continue; /* An added static (its initializer runs later) or a static
                   whose type changed (zero value) */
    if (nf->kind != TVM_K_STRUCT) {
      nv->statics[nf->slot] = vm->statics[of->slot];
      continue;
    }
    const TvmType *ot = &vm->types[of->type], *nt = &nv->types[nf->type];
    char *src = (char *)xalloc(calloc(1, ot->size ? ot->size : 1));
    char *dst = (char *)xalloc(calloc(1, nt->size ? nt->size : 1));
    for (uint32_t k = 0; k < ot->nleaves; k++)
      tvm_slot_to_mem(ot->leaves[k].kind, vm->statics[of->slot + k],
                      src + ot->leaves[k].offset);
    tcs_migrate_value(&rl->map, ot, src, nt, dst);
    for (uint32_t k = 0; k < nt->nleaves; k++)
      nv->statics[nf->slot + k] =
          tvm_mem_to_slot(nt->leaves[k].kind, dst + nt->leaves[k].offset);
    free(src);
    free(dst);
  }
}

/* Statics in state snapshots (tvm_snapshot_take) are held by slot, so they are
   moved by name to the slots of the new version. This is because adding a
   static with an initializer shifts the slots of the statics after it. Removed
   statics, statics whose type changed, and struct statics whose leaf layout
   changed are dropped from the snapshot (not written back) */
static void remap_snapshot_statics(Reload *rl) {
  TvmVm *vm = rl->vm, *nv = rl->nv;
  if (!vm->snapshots)
    return;
  uint32_t *to = (uint32_t *)xalloc(
      malloc((vm->nstatics ? vm->nstatics : 1) * sizeof(uint32_t)));
  for (uint32_t i = 0; i < vm->nstatics; i++)
    to[i] = UINT32_MAX;
  for (uint32_t i = 0; i < vm->nstatic_fields; i++) {
    const TvmStaticField *of = &vm->static_fields[i];
    const TvmStaticField *nf = NULL;
    for (uint32_t k = 0; k < nv->nstatic_fields && !nf; k++)
      if (strcmp(nv->static_fields[k].name, of->name) == 0)
        nf = &nv->static_fields[k];
    if (!nf ||
        !tcs_same_info(vm->types, vm->ntypes, (TcsInfo){of->kind, of->type},
                       nv->types, nv->ntypes, (TcsInfo){nf->kind, nf->type}))
      continue;
    if (of->kind != TVM_K_STRUCT) {
      to[of->slot] = nf->slot;
      continue;
    }
    const TvmType *ot = &vm->types[of->type], *nt = &nv->types[nf->type];
    bool same = ot->nleaves == nt->nleaves;
    for (uint32_t k = 0; k < ot->nleaves && same; k++)
      same = ot->leaves[k].kind == nt->leaves[k].kind &&
             ot->leaves[k].offset == nt->leaves[k].offset;
    for (uint32_t k = 0; k < ot->nleaves && same; k++)
      to[of->slot + k] = nf->slot + k;
  }
  for (TvmSnapshot *s = vm->snapshots; s; s = s->next) {
    uint32_t n = 0;
    for (uint32_t i = 0; i < s->nstatics; i++) {
      uint32_t slot = s->statics[i].slot;
      if (slot >= vm->nstatics || to[slot] == UINT32_MAX)
        continue;
      s->statics[n] = s->statics[i];
      s->statics[n].slot = to[slot];
      n++;
    }
    s->nstatics = n;
  }
  free(to);
}

/* Swaps the module parts (strings, constants, types, statics, functions)
 * between the two VMs */
#define SWAP(type, field)                                                      \
  do {                                                                         \
    type tmp_ = a->field;                                                      \
    a->field = b->field;                                                       \
    b->field = tmp_;                                                           \
  } while (0)

static void swap_module(TvmVm *a, TvmVm *b) {
  SWAP(uint32_t, nstrings);
  SWAP(char **, strings);
  SWAP(uint32_t, nconsts);
  SWAP(TvmString **, consts);
  SWAP(uint32_t, ntypes);
  SWAP(TvmType *, types);
  SWAP(uint32_t *, type_ids);
  SWAP(uint32_t *, enum_names);
  SWAP(TvmIfaceCheck *, iface_checks);
  SWAP(uint16_t, string_type);
  SWAP(uint32_t, nstatics);
  SWAP(TvmRegInfo *, static_info);
  SWAP(TvmSlot *, statics);
  SWAP(uint32_t, nstatic_fields);
  SWAP(TvmStaticField *, static_fields);
  SWAP(uint32_t, nfuncs);
  SWAP(TvmProto *, funcs);
  SWAP(int32_t, entry);
  SWAP(uint32_t, nselectors);
  SWAP(TvmSelector *, selectors);
  SWAP(uint32_t, nintrinsics);
  SWAP(const TvmIntrinsic **, intrinsics);
  SWAP(TvmHostPlan **, host_plans);
  SWAP(TvmDebug *, debug);
}

static void fix_slot(void *ctx, void **slot);
static void fix_slot_heap(void **slot) { fix_slot(NULL, slot); }

static void fix_slot(void *ctx, void **slot) {
  (void)ctx;
  if (*slot && (GC_HEADER(*slot)->flags & TVM_GC_RELOADED))
    *slot = (void *)GC_HEADER(*slot)->type;
}

static void reflect(Reload *rl) {
  TvmVm *vm = rl->vm, *nv = rl->nv;
  /* List of objects before the move (recreated objects are not included) */
  Objs objs = snapshot(vm);
  for (size_t i = 0; i < objs.n; i++)
    migrate_object(rl, objs.p[i]);
  migrate_statics(rl);
  remap_snapshot_statics(rl);
  /* The string constants of the old version may be pointed to from the heap, so
   * they are kept, with their type set to the string of the new version */
  if (vm->nconsts) {
    TvmString **retired = (TvmString **)xalloc(realloc(
        vm->retired, (vm->nretired + vm->nconsts) * sizeof(TvmString *)));
    for (uint32_t i = 0; i < vm->nconsts; i++) {
      TVM_TYPE(vm->consts[i]) = &nv->types[nv->string_type];
      retired[vm->nretired++] = vm->consts[i];
      vm->consts[i] = NULL;
    }
    vm->retired = retired;
  }
  for (uint32_t i = 0; i < vm->nretired; i++)
    TVM_TYPE(vm->retired[i]) = &nv->types[nv->string_type];
  swap_module(vm, nv);
  vm->types_version = tvm_next_types_version();
  /* If any object was recreated, state snapshots taken before that cannot be
   * restored */
  bool recreated = false;
  for (uint32_t i = 0; i < objs.n; i++)
    if (GC_HEADER(objs.p[i])->flags & TVM_GC_RELOADED) {
      recreated = true;
      vm->layout_version++;
      tvm_snapshots_invalidate(vm);
      break;
    }
  /* Weakly pinned objects also move to the forwarding target */
  for (uint32_t i = 0; i < vm->npinned; i++)
    if (vm->pinned[i].p &&
        (GC_HEADER(vm->pinned[i].p)->flags & TVM_GC_RELOADED))
      vm->pinned[i].p = (void *)GC_HEADER(vm->pinned[i].p)->type;
  tvm_debug_ids_reloaded(vm);
  /* The host functions of the new version point to the copy in nv used for
   * loading, so move them to the registration with the same number in vm */
  for (uint32_t i = 0; i < vm->nintrinsics; i++)
    if (nv->nhosts && vm->intrinsics[i] >= nv->hosts &&
        vm->intrinsics[i] < nv->hosts + nv->nhosts)
      vm->intrinsics[i] = &vm->hosts[vm->intrinsics[i] - nv->hosts];
  /* Repointing: all object and static references go to the forwarding target
   * (shared walker, sink is fix_slot) */
  /* Every object of the heap, also the objects and roots of a C module that
     shares it (X-3). Recreated objects may be young (the heap of a C module
     enumerates only the old generation), so they are walked separately, and
     since the old objects now point to the new objects, they are put on the
     barrier */
  vm->heap->visit_all(fix_slot_heap);
  for (size_t i = 0; i < vm->nreload_roots; i++)
    tvm_object_refs(vm, vm->reload_roots[i], fix_slot, NULL);
  for (size_t i = 0; i < objs.n; i++)
    if (!(GC_HEADER(objs.p[i])->flags & TVM_GC_RELOADED))
      vm->heap->barrier(objs.p[i]);
  /* A Dictionary or a HashSet keyed by identity hashes its keys by their
   * address, and the recreated keys now have other addresses */
  if (recreated)
    for (size_t i = 0; i < objs.n; i++) {
      const TvmType *t;
      if (GC_HEADER(objs.p[i])->flags & TVM_GC_RELOADED)
        continue;
      t = TVM_TYPE((TvmObject *)objs.p[i]);
      if (t->tkind == TVM_T_DICT || t->tkind == TVM_T_SET)
        tcs_dict_rehash((TcsDict *)objs.p[i]);
    }
  free(objs.p);
  for (uint32_t i = 0; i < vm->nstatics; i++)
    if (vm->static_info[i].kind == TVM_K_REF)
      fix_slot(NULL, &vm->statics[i].p);
  /* Objects held by the host (C module roots) are also repointed with the same
   * sink */
  for (uint32_t i = 0; i < vm->nhandles; i++)
    fix_slot(NULL, &vm->handles[i]);
  /* Recreated old objects are no longer pointed to from anywhere: the next
   * collection removes them */
}

/* ---- 4. initializer and 5. hook ---- */

static void call_warn(Reload *rl, int32_t func, TvmSlot *args, size_t nargs,
                      TvmSlot *rets, size_t nrets) {
  TvmVm *vm = rl->vm;
  if (tvm_call(vm, func, args, nargs, rets, nrets) != TVM_OK)
    warn(rl, "%s%s", rl->warnings[0] ? "\n" : "", vm->error);
}

void tvm_init_migrated_fields(TvmVm *vm, const TcsMap *map, char *warnings,
                              size_t size) {
  /* The initializer of each field, looked up once per type (function + 2; 0
   * means not looked up yet, 1 means the field has none) */
  int32_t **inits =
      (int32_t **)calloc(vm->ntypes ? vm->ntypes : 1, sizeof *inits);
  char name[2048];
  size_t n = vm->nreload_roots;
  for (size_t i = 0; inits && i < n; i++) {
    TvmObject *o = (TvmObject *)vm->reload_roots[i];
    const TvmType *t = TVM_TYPE(o);
    uint32_t j = (uint32_t)(t - vm->types);
    if (t->tkind != TVM_T_CLASS || map->types[j].change != TCS_MAP_RELAYOUT)
      continue;
    if (!inits[j])
      inits[j] =
          (int32_t *)calloc(t->nfields ? t->nfields : 1, sizeof(int32_t));
    for (uint32_t k = 0; inits[j] && k < t->nfields; k++) {
      const TcsField *field = &t->fields[k];
      if (map->types[j].fields[k].source == TCS_FIELD_RETAINED)
        continue;
      if (!inits[j][k]) {
        snprintf(name, sizeof name, "%s.<init>%s", t->name, field->name);
        inits[j][k] = tvm_find(vm, name) + 2;
      }
      int32_t func = inits[j][k] - 2;
      if (func < 0)
        continue;
      const TvmProto *f = &vm->funcs[func];
      TvmSlot rets[256];
      /* A record's initializer takes the object: it reads the parameters of
       * the positional constructor from the fields they were stored in */
      TvmSlot self;
      self.p = o;
      if (f->nparams > 1 || f->nret > 256)
        continue;
      memset(rets, 0, sizeof rets);
      if (tvm_call(vm, func, f->nparams ? &self : NULL, f->nparams, rets,
                   f->nret) != TVM_OK) {
        /* fault: the field stays at the zero value */
        size_t used = strlen(warnings);
        snprintf(warnings + used, size - used, "%s%s", used ? "\n" : "",
                 vm->error);
        continue;
      }
      if (field->kind == TVM_K_STRUCT) {
        const TvmType *st = &vm->types[field->type];
        for (uint32_t l = 0; l < st->nleaves && l < f->nret; l++)
          tvm_slot_to_mem(st->leaves[l].kind, rets[l],
                          (char *)o + field->offset + st->leaves[l].offset);
      } else if (f->nret == 1)
        tvm_slot_to_mem(field->kind, rets[0], (char *)o + field->offset);
    }
  }
  for (uint32_t j = 0; inits && j < vm->ntypes; j++)
    free(inits[j]);
  free(inits);
}

static void run_initializers(Reload *rl) {
  TvmVm *vm = rl->vm;
  tvm_init_migrated_fields(vm, &rl->map, rl->warnings, sizeof rl->warnings);
  /* Added statics and re-evaluated statics: for a lazily initialized type that
   * is not initialized yet, the first read or write initializes everything, so
   * they are not run */
  for (uint32_t i = 0; i < vm->nfuncs; i++) {
    const char *name = vm->funcs[i].name;
    const char *suffix = ".<reload-static>";
    size_t len = strlen(name), sl = strlen(suffix);
    if (len <= sl || strcmp(name + len - sl, suffix) != 0)
      continue;
    char flag[512];
    snprintf(flag, sizeof flag, "%.*s.<init>", (int)(len - sl), name);
    bool skip = false;
    for (uint32_t k = 0; k < vm->nstatic_fields; k++)
      if (strcmp(vm->static_fields[k].name, flag) == 0)
        skip = vm->statics[vm->static_fields[k].slot].i == 0;
    if (!skip)
      call_warn(rl, (int32_t)i, NULL, 0, NULL, 0);
  }
}

static void run_hooks(Reload *rl) {
  TvmVm *vm = rl->vm;
  /* Pushes all targets as roots first, so that the targets do not change even
   * if a hook allocates */
  vm->nreload_roots = 0;
  vm->heap->frame(); /* Puts the recreated objects in the old generation too
                        before enumerating */
  Objs objs = snapshot(vm);
  for (size_t i = 0; i < objs.n; i++) {
    const TvmType *t = TVM_TYPE(objs.p[i]);
    if (t->tkind == TVM_T_CLASS && (t->flags & TCS_TYPEFLAG_HAS_ON_RELOAD))
      root(vm, objs.p[i]);
  }
  free(objs.p);
  char name[512];
  for (size_t i = 0; i < vm->nreload_roots; i++) {
    TvmObject *o = (TvmObject *)vm->reload_roots[i];
    snprintf(name, sizeof name, "%s.OnReload()", TVM_TYPE(o)->name);
    int32_t f = tvm_find(vm, name);
    if (f < 0 || vm->funcs[f].nparams != 1 || vm->funcs[f].nret != 0)
      continue;
    TvmSlot self = {.p = o};
    call_warn(rl, f, &self, 1, NULL, 0);
  }
  vm->nreload_roots = 0;
  /* Static OnReload of the entry type */
  if (vm->entry >= 0) {
    const char *entry = vm->funcs[vm->entry].name;
    const char *dot = strrchr(entry, '.');
    if (dot) {
      snprintf(name, sizeof name, "%.*s.OnReload()", (int)(dot - entry), entry);
      int32_t f = tvm_find(vm, name);
      if (f >= 0 && vm->funcs[f].nparams == 0 && vm->funcs[f].nret == 0)
        call_warn(rl, f, NULL, 0, NULL, 0);
    }
  }
}

static void reload_free(Reload *rl) {
  if (rl->reasons)
    tcs_model_free_strings(rl->reasons, rl->nreasons);
  tcs_map_free(&rl->map);
  free(rl->rebuild);
  free(rl->old_funcs);
  free(rl->new_funcs);
  free(rl->proto_map);
  tvm_free(rl->nv);
  free(rl);
}

TvmStatus tvm_apply(TvmVm *vm, const uint8_t *module, size_t size,
                    const uint8_t *plan, size_t plan_size) {
  vm->error[0] = '\0';
  if (!vm->nfuncs) {
    tvm_set_error(vm, "tvm_apply needs a loaded module");
    return TVM_LOAD_ERROR;
  }
  if (vm->ftop != vm->frames || vm->depth || vm->npins || vm->nstruct_pins) {
    tvm_set_error(vm, "tvm_apply runs only at a frame boundary");
    return TVM_LOAD_ERROR;
  }
  /* shared heap: moves young objects to the old generation before walking
     (nursery objects cannot be enumerated). VM heap: collects unreachable
     objects first. The check looks at the heap list, so the result must
     not depend on collection timing */
  if (vm->own_heap)
    tvm_gc_collect(vm);
  else
    vm->heap->frame();
  Reload *rl = (Reload *)calloc(1, sizeof(Reload));
  if (!rl) {
    tvm_set_error(vm, "out of memory");
    return TVM_LOAD_ERROR;
  }
  rl->vm = vm;
  /* 1. Load (the new version is not executed, so a small stack is enough) */
  TvmConfig config = {16, 4, 0};
  rl->nv = tvm_new(&config);
  if (!rl->nv) {
    free(rl);
    tvm_set_error(vm, "out of memory");
    return TVM_LOAD_ERROR;
  }
  /* Loading the new version looks up the same host functions. Copies the
   * registrations to the new VM (after the apply, intrinsics still point to the
   * old vm->hosts) */
  for (uint32_t i = 0; i < vm->nhosts; i++)
    tvm_host(rl->nv, vm->hosts[i].name, vm->hosts[i].params, vm->hosts[i].rets,
             vm->hosts[i].host, vm->hosts[i].user);
  for (uint32_t i = 0; i < vm->nhost_types; i++)
    if (vm->host_types[i].check)
      tvm_host_iface(rl->nv, vm->host_types[i].name, vm->host_types[i].check);
    else
      tvm_host_type(rl->nv, vm->host_types[i].name, vm->host_types[i].type_id);
  if (tvm_load_module(rl->nv, module, size) != TVM_OK) {
    tvm_set_error(vm, "new version: %s", rl->nv->error);
    reload_free(rl);
    return TVM_LOAD_ERROR;
  }
  /* The plan bytes are the restart reasons the compiler found: one string
   * table */
  TcsReader r = {plan, plan + plan_size, 0};
  const char *err = tcs_model_read_strings(&r, &rl->reasons, &rl->nreasons);
  if (!err && r.p != r.end)
    err = "extra bytes";
  if (err) {
    tvm_set_error(vm, "reload plan: %s", err);
    reload_free(rl);
    return TVM_LOAD_ERROR;
  }
  /* 2. Plan */
  if (rl->nreasons) {
    tvm_set_error(vm, "restart required:");
    for (uint32_t i = 0; i < rl->nreasons; i++)
      tvm_append_error(vm, "%s %s", i ? ";" : "", rl->reasons[i]);
    reload_free(rl);
    return TVM_RESTART;
  }
  TvmStatus st = plan_types(rl);
  if (st == TVM_OK)
    st = plan_heap(rl);
  if (st != TVM_OK) {
    reload_free(rl);
    return st;
  }
  /* 3. Apply */
  vm->nreload_roots = 0;
  reflect(rl);
  /* 4. initializer, 5. hook */
  run_initializers(rl);
  run_hooks(rl);
  vm->nreload_roots = 0;
  snprintf(vm->error, sizeof vm->error, "%s", rl->warnings);
  reload_free(rl);
  return TVM_OK;
}

TvmStatus tvm_apply_batch(TvmVm *vm, const uint8_t *batch, size_t size) {
  TcsReader r = {batch, batch + size, 0};
  uint32_t m = tcs_rd_u32(&r);
  if (r.bad || (size_t)(r.end - r.p) < (size_t)m + 4) {
    tvm_set_error(vm, "truncated reload batch");
    return TVM_LOAD_ERROR;
  }
  const uint8_t *module = r.p;
  r.p += m;
  uint32_t n = tcs_rd_u32(&r);
  if (r.bad || (size_t)(r.end - r.p) != (size_t)n) {
    tvm_set_error(vm, "truncated reload batch");
    return TVM_LOAD_ERROR;
  }
  return tvm_apply(vm, module, m, r.p, n);
}
