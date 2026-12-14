/* ---- the heap of the tcs VM ---- */
/* The function table that gives this runtime to the tcs VM as its heap
   (TvmHeap in tcsvm.h; docs/tcs/object-model.md §10.2): allocation, the write
   barrier, collection at a frame boundary, and the walks a reload needs. The
   tcs VM embeds it, and so does the C of a module that runs mixed with the VM
   (tcs2c --lib --vm-host). tcs_vmh_visit_statics is defined by the one that
   embeds: it passes the locations of the references that its statics hold */
static void tcs_vmh_visit_statics(TvmSlotFn fn);

static void *tcs_vmh_alloc(uint32_t kind, size_t size) {
  return tcs_gc_alloc(kind, NULL, size);
}
static void tcs_vmh_enter(void) { tcs_gc_call_depth++; }
static void tcs_vmh_leave(void) { tcs_gc_call_depth--; }
static void tcs_vmh_barrier(const void *owner) { tcs_wb(owner); }
static void tcs_vmh_frame(void) {
  if (tcs_gc_call_depth == 0)
    tcs_gc_frame();
}

static void tcs_vmh_visit_value(void *value, const TcsLayout *layout,
                                TvmSlotFn fn) {
  uint32_t i;
  if (layout == NULL)
    return;
  for (i = 0; i < layout->count; i++)
    fn((void **)((unsigned char *)value + layout->offsets[i]));
}

static void tcs_vmh_visit_ref(void *ctx, void **slot) {
  if (*slot)
    ((TvmSlotFn)ctx)(slot);
}

static void tcs_vmh_visit_object(TcsGcHeader *hdr, TvmSlotFn fn) {
  void *payload = TCS_GC_PAYLOAD(hdr);
  size_t i;
  switch (hdr->kind) {
  case TCS_KIND_OBJECT:
    tcs_vmh_visit_value(payload, hdr->layout, fn);
    break;
  case TCS_KIND_ARRAY: {
    TcsArray *array = payload;
    for (i = 0; hdr->layout != NULL && i < array->length; i++)
      tcs_vmh_visit_value(array->data + i * array->element_size, hdr->layout,
                          fn);
    break;
  }
  case TCS_KIND_LIST: {
    TcsList *list = payload;
    int32_t at;
    for (at = 0; hdr->layout != NULL && list->data != NULL && at < list->length;
         at++)
      tcs_vmh_visit_value(tcs_list_item(list, at), hdr->layout, fn);
    break;
  }
  case TCS_KIND_DICT: {
    TcsDict *dict = payload;
    int32_t at;
    for (at = 0; at < dict->used; at++) {
      TcsDictEntry *entry = tcs_dict_entry(dict, at);
      if (!entry->live)
        continue;
      if (dict->key_kind != TCS_KEY_INT && entry->key.p != NULL)
        fn(&entry->key.p);
      tcs_vmh_visit_value(tcs_dict_value(dict, at), hdr->layout, fn);
    }
    break;
  }
  case TCS_KIND_CLOSURE: {
    TcsClosure *closure = payload;
    size_t cells = (hdr->size - sizeof(TcsClosure)) / sizeof(void *);
    for (i = 0; i < cells; i++)
      fn(&closure->cells[i]);
    break;
  }
  case TCS_KIND_FOREIGN:
    tvm_heap_refs(payload, tcs_vmh_visit_ref, (void *)fn);
    break;
  default:
    break;
  }
}

/* For repointing on reload: the locations of the references in the statics, in
   the holds, and in every old-generation object */
static void tcs_vmh_visit_all(TvmSlotFn fn) {
  TcsGcHeader *hdr;
  size_t i;
  tcs_vmh_visit_statics(fn);
  for (i = 0; i < tcs_gc_hold_count; i++)
    fn(tcs_gc_holds[i]);
  for (hdr = tcs_gc_objects; hdr != NULL; hdr = hdr->next)
    tcs_vmh_visit_object(hdr, fn);
}

static size_t tcs_vmh_live(void) { return tcs_gc_live_bytes; }
static void tcs_vmh_collect(void) { tcs_gc_frame(); }
static uint32_t tcs_vmh_epoch(void) { return (uint32_t)tcs_gc_frames; }

static void tcs_vmh_each(void (*fn)(void *payload, uint32_t kind, void *ctx),
                         void *ctx) {
  TcsGcHeader *hdr;
  for (hdr = tcs_gc_objects; hdr != NULL; hdr = hdr->next)
    fn(TCS_GC_PAYLOAD(hdr), hdr->kind, ctx);
}

static const TvmHeap tcs_vmh_heap = {
    tcs_vmh_alloc, tcs_vmh_enter,     tcs_vmh_leave, tcs_vmh_barrier,
    tcs_vmh_frame, tcs_vmh_visit_all, tcs_vmh_each,  tcs_vmh_collect,
    tcs_vmh_epoch, tcs_vmh_live};

/* Makes this runtime the heap of vm, shared with the C module that embeds it.
 * Before tvm_load */
static void tcs_vmh_use(TvmVm *vm) {
  tcs_gc_foreign_refs = tvm_heap_refs;
  tcs_gc_root_hook = tvm_heap_roots;
  tvm_use_heap(vm, &tcs_vmh_heap);
}

/* The heap of a VM that runs on its own. Its objects start in the old
   generation and never move: the host functions of a VM keep pointers to
   objects in C locals and write references into objects without a barrier.
   Nothing is ever young, so there is nothing to move at a boundary, and a
   table keyed by address stays valid (the epoch does not change) */
static void *tcs_vmh_alloc_fixed(uint32_t kind, size_t size) {
  return tcs_gc_alloc_old(kind, NULL, size);
}
static void tcs_vmh_no_barrier(const void *owner) { (void)owner; }
static void tcs_vmh_collect_fixed(void) { tcs_gc_collect(); }
static void tcs_vmh_frame_fixed(void) {
  if (tcs_gc_call_depth == 0 && tcs_gc_allocated_since >= tcs_gc_threshold)
    tcs_gc_collect();
}
static uint32_t tcs_vmh_epoch_fixed(void) { return 0; }

static const TvmHeap tcs_vmh_own_heap = {
    tcs_vmh_alloc_fixed, tcs_vmh_enter,         tcs_vmh_leave,
    tcs_vmh_no_barrier,  tcs_vmh_frame_fixed,   tcs_vmh_visit_all,
    tcs_vmh_each,        tcs_vmh_collect_fixed, tcs_vmh_epoch_fixed,
    tcs_vmh_live};

static void tcs_vmh_use_own(TvmVm *vm) {
  tcs_gc_foreign_refs = tvm_heap_refs;
  tcs_gc_root_hook = tvm_heap_roots;
  tcs_gc_foreign_freed = tvm_heap_freed;
  tvm_use_heap(vm, &tcs_vmh_own_heap);
}
