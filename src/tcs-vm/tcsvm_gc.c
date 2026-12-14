/* The heap of the tcs VM (docs/tcs/vm-design.md §10). Allocation and
   collection are runtime/core's, the C runtime of the C tcs2c generates: the
   one the VM embeds (tcsvm_heap.c) when it runs on its own, or the one of a C
   module that runs mixed with it (tvm_use_heap; docs/tcs/object-model.md
   §10.2). This file is the VM's side of it: what it allocates, what it gives
   the collection as roots, and how the collection walks its objects.

   On its own heap the objects of the VM do not move, so pointers held by
   native C do not change across a collection, and the VM collects at its
   allocation points (after saving the frame) and at frame boundaries
   (tvm_frame_end). The heap of a C module moves young objects and collects
   only at frame boundaries. */
#include "../tcs-runtime/model/tcs_walk.h"
#include "tcsvm_internal.h"

#include <stdlib.h>
#include <string.h>

#define GC_MIN_LIMIT ((size_t)1 << 20)

static void *alloc_with_header(TvmVm *vm, size_t size, uint8_t blob) {
  void *p = vm->heap->alloc(blob ? TVM_KIND_BLOB : TVM_KIND_OBJECT, size);
  if (!p) /* The VM's own heap is out of memory: the caller raises the fault */
    return NULL;
  vm->gc_debt += size + sizeof(TvmGcHeader);
  /* The objects a frame created are followed by address, which needs a heap
   * that does not move them */
  if (vm->prof_clock)
    tvm_profile_alloc(vm, vm->own_heap ? p : NULL, size + sizeof(TvmGcHeader));
  return p;
}

void *tvm_alloc(TvmVm *vm, size_t size) {
  if (size > 0x7FFFFFFF)
    return NULL;
  return alloc_with_header(vm, size, 0);
}

void *tvm_alloc_blob(TvmVm *vm, size_t size) {
  if (size > 0x7FFFFFFF)
    return NULL;
  return alloc_with_header(vm, size, 1);
}

/* The storage of the containers of a VM (runtime/containers) is its blob */
static void *container_storage(TcsHeap *heap, size_t size) {
  TvmVm *vm = (TvmVm *)(void *)((char *)heap - offsetof(TvmVm, containers));
  return tvm_alloc_blob(vm, size);
}

/* On its own heap no object moves. The heap of a C module moves a young object
 * at a frame boundary */
static bool container_moves(TcsHeap *heap, const void *object) {
  TvmVm *vm = (TvmVm *)(void *)((char *)heap - offsetof(TvmVm, containers));
  return !vm->own_heap &&
         !(GC_HEADER(object)->flags & (TVM_GC_STATIC | TVM_GC_OLD));
}

static uint32_t container_epoch(TcsHeap *heap) {
  TvmVm *vm = (TvmVm *)(void *)((char *)heap - offsetof(TvmVm, containers));
  return vm->own_heap ? 0 : vm->heap->epoch();
}

void tvm_containers_init(TvmVm *vm) {
  vm->containers.storage = container_storage;
  vm->containers.moves = container_moves;
  vm->containers.epoch = container_epoch;
}

void *tvm_alloc_fixed(size_t size) {
  TvmGcHeader *h = (TvmGcHeader *)calloc(1, sizeof(TvmGcHeader) + size);
  if (!h)
    return NULL;
  h->size = size;
  h->kind = TVM_KIND_OBJECT;
  h->flags = TVM_GC_STATIC;
  return h + 1;
}

void tvm_free_fixed(void *p) { free(GC_HEADER(p)); }

/* tvm_free: the objects of vm stay in the heap as garbage */
void tvm_heap_free(TvmVm *vm) { tvm_heap_forget(vm); }

/* References inside values are walked by the shared walker
   (runtime/model/tcs_walk, docs/tcs/object-model.md §7), replacing only the
   sink (mark for the GC, repointing to the forwarding target for reload) */
void tvm_object_refs(TvmVm *vm, void *p, void (*fn)(void *ctx, void **slot),
                     void *ctx) {
  const TvmType *t = TVM_TYPE(((TvmObject *)p));
  switch (t->tkind) {
  case TVM_T_CLASS:
    tcs_walk_value(t, (char *)p, fn, ctx);
    break;
  case TVM_T_ARRAY: {
    TvmArray *a = (TvmArray *)p;
    tcs_walk_elems(vm->types, t->elem_kind, t->elem_type, t->elem_size,
                   ARR_DATA(a), (uint32_t)a->len, fn, ctx);
    break;
  }
  case TVM_T_LIST:
  case TVM_T_QUEUE: { /* A Queue is a List at its start */
    TcsList *l = (TcsList *)p;
    fn(ctx, &l->data);
    if (l->data)
      tcs_walk_elems(vm->types, t->elem_kind, t->elem_type, l->element_size,
                     l->data, (uint32_t)l->length, fn, ctx);
    break;
  }
  case TVM_T_DICT:
  case TVM_T_SET: {
    TcsDict *d = (TcsDict *)p;
    fn(ctx, &d->entries);
    fn(ctx, (void **)&d->buckets);
    for (int32_t i = 0; i < d->used; i++) {
      TcsDictEntry *e = tcs_dict_entry(d, i);
      if (!e->live)
        continue;
      if (d->key_kind != TCS_KEY_INT)
        fn(ctx, &e->key.p);
      if (t->tkind == TVM_T_DICT)
        tcs_walk_elems(vm->types, t->elem_kind, t->elem_type, t->elem_size,
                       (char *)tcs_dict_value(d, i), 1, fn, ctx);
    }
    break;
  }
  case TVM_T_FUNC: {
    TvmClosure *c = (TvmClosure *)p;
    for (uint32_t k = 0; k < c->ncaps; k++)
      if (c->proto->caps[k].kind == TVM_K_REF)
        fn(ctx, &CLO_CAPS(c)[k].p);
    break;
  }
  default: /* string, box (the contents are values) */
    break;
  }
}

/* The VM whose allocation point started the collection in progress */
static TvmVm *collecting_vm;

void tvm_gc_collect(TvmVm *vm) {
  /* The heap of a C module collects only at frame boundaries: its functions
     hold references in C locals */
  if (!vm->own_heap)
    return;
  uint64_t t0 = 0;
  if (vm->prof_clock) {
    tvm_profile_gc_begin(vm);
    t0 = vm->prof_clock();
  }
  collecting_vm = vm;
  vm->heap->collect();
  collecting_vm = NULL;
  size_t live = vm->heap->live();
  if (vm->prof_clock)
    tvm_profile_gc(vm, vm->prof_clock() - t0, live);
  vm->gc_live = live;
  vm->gc_debt = 0;
  vm->gc_limit =
      vm->gc_stress ? 0 : (live > GC_MIN_LIMIT ? live : GC_MIN_LIMIT);
  vm->gc_count++;
}

void tvm_frame_end(TvmVm *vm) {
  if (!vm->own_heap) {
    if (vm->ftop == vm->frames && !vm->depth)
      vm->heap->frame();
    return;
  }
  tvm_profile_frame_end(vm);
  if (vm->gc_debt >= vm->gc_limit)
    tvm_gc_collect(vm);
}

size_t tvm_gc_live(TvmVm *vm) { return vm->gc_live; }

/* The VMs whose heap is a runtime/core. That heap is one per process, so the
   roots of every one of them are passed to its collection */
#define HEAP_VMS_MAX 64
static TvmVm *heap_vms[HEAP_VMS_MAX];
static uint32_t nheap_vms;

void tvm_use_heap(TvmVm *vm, const TvmHeap *heap) {
  vm->heap = heap;
  vm->own_heap = false;
  vm->gc_limit = (size_t)-1; /* Does not collect at allocation points */
  for (uint32_t i = 0; i < nheap_vms; i++)
    if (heap_vms[i] == vm)
      return;
  if (nheap_vms == HEAP_VMS_MAX)
    abort(); /* More VMs alive at once than the table holds */
  heap_vms[nheap_vms++] = vm;
}

void tvm_heap_forget(TvmVm *vm) {
  for (uint32_t i = 0; i < nheap_vms; i++)
    if (heap_vms[i] == vm) {
      heap_vms[i] = heap_vms[--nheap_vms];
      return;
    }
}

/* The heap is the runtime/core the VM embeds: no C module shares it, so the VM
 * collects at its allocation points as well */
void tvm_heap_is_own(TvmVm *vm) {
  vm->own_heap = true;
  vm->gc_limit = vm->gc_stress ? 0 : GC_MIN_LIMIT;
}

static void slot_fn(void *ctx, void **slot) {
  if (*slot)
    ((TvmSlotFn)ctx)(slot);
}

/* Roots for the runtime/core GC: VM statics, host handles, objects in the
   middle of a reload, and, when the collection is in the middle of a VM call,
   the saved frames (the ref registers, per the register kind table) and the
   pins of runtime functions. The collection rewrites the ones it moves */
/* Values recorded by --trace and objects held by state snapshots are kept by
   value, not in a slot the collection could rewrite. They are roots only of a
   heap whose objects do not move (the VM's own) */
static TvmSlotFn held_fn;
static void held_root(TvmVm *vm, void *p) {
  (void)vm;
  if (p)
    held_fn(&p);
}

static void vm_roots(TvmVm *vm, TvmSlotFn fn) {
  if (vm->own_heap) {
    held_fn = fn;
    tvm_debug_mark(vm, held_root);
  }
  for (uint32_t i = 0; i < vm->nstatics; i++)
    if (vm->static_info[i].kind == TVM_K_REF && vm->statics[i].p)
      fn(&vm->statics[i].p);
  for (uint32_t i = 0; i < vm->nhandles; i++)
    if (vm->handles[i])
      fn(&vm->handles[i]);
  for (size_t i = 0; i < vm->nreload_roots; i++)
    fn(&vm->reload_roots[i]);
  for (TvmFrame *fr = vm->frames; fr < vm->ftop; fr++) {
    const TvmProto *proto = fr->proto;
    if (!proto)
      continue;
    for (uint32_t k = 0; k < proto->nregs; k++)
      if (proto->regs[k].kind == TVM_K_REF && fr->R[k].p)
        fn(&fr->R[k].p);
    if (fr->clo)
      fn((void **)&fr->clo);
  }
  for (uint32_t i = 0; i < vm->npins; i++)
    if (*vm->pins[i])
      fn(vm->pins[i]);
  for (uint32_t i = 0; i < vm->nstruct_pins; i++)
    for (uint32_t k = 0; k < vm->struct_pins[i].count; k++)
      tcs_walk_value(vm->struct_pins[i].st,
                     (char *)vm->struct_pins[i].base +
                         (size_t)k * vm->struct_pins[i].st->size,
                     slot_fn, (void *)fn);
}

/* The owner of an object: the VM whose type table holds its type */
static TvmVm *owner_of(void *payload) {
  const TvmType *t = TVM_TYPE(payload);
  for (uint32_t i = 0; t && i < nheap_vms; i++)
    if (t >= heap_vms[i]->types && t < heap_vms[i]->types + heap_vms[i]->ntypes)
      return heap_vms[i];
  return NULL;
}

static bool running(const TvmVm *vm) {
  return vm->ftop != vm->frames || vm->depth;
}

/* A VM in the middle of a call while another VM collects (a host function of
   the first runs the second): its host and runtime functions may hold an
   object in a C local that no root reaches yet, so all of its objects are kept
   this time. They are collected when that VM itself reaches a point where it
   collects */
static void keep_running_vm_object(void *payload, uint32_t kind, void *ctx) {
  if (kind != TVM_KIND_OBJECT)
    return;
  TvmVm *vm = owner_of(payload);
  if (vm && vm != collecting_vm && running(vm))
    ((TvmSlotFn)ctx)(&payload);
}

void tvm_heap_roots(TvmSlotFn fn) {
  bool others = false;
  for (uint32_t i = 0; i < nheap_vms; i++) {
    vm_roots(heap_vms[i], fn);
    if (heap_vms[i] != collecting_vm && heap_vms[i]->own_heap &&
        running(heap_vms[i]))
      others = true;
  }
  if (others && collecting_vm)
    collecting_vm->heap->each(keep_running_vm_object, (void *)fn);
}

void tvm_heap_freed(void *payload) {
  /* Only a VM that keeps something by the address has anything to forget */
  for (uint32_t i = 0; i < nheap_vms; i++)
    if (heap_vms[i]->npinned || heap_vms[i]->nids) {
      TvmVm *vm = owner_of(payload);
      if (vm)
        tvm_debug_forget(vm, payload);
      return;
    }
}

/* The runtime/core GC walks inside VM objects (kind FOREIGN) */
void tvm_heap_refs(void *payload, void (*fn)(void *ctx, void **slot),
                   void *ctx) {
  const TvmType *t = TVM_TYPE(payload);
  if (!t)
    return;
  /* The VM the object belongs to is the one whose type table holds its type */
  for (uint32_t i = 0; i < nheap_vms; i++) {
    TvmVm *vm = heap_vms[i];
    if (t >= vm->types && t < vm->types + vm->ntypes) {
      tvm_object_refs(vm, payload, fn, ctx);
      return;
    }
  }
}
