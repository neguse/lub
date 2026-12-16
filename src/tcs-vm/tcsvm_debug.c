/* The interface for --trace records and for reading the state of a running VM
   from outside ("inspection" in tcsvm.h).
   - Lines and values: tcs vm --trace places TRACE (start of statement) and TVAL
   (after assignment), and writes a line table and a value location table after
   the module. The interpreter keeps marks for the lines passed and the last
   value per value location, and the host receives them with take, which clears
   them.
   - Value tree (inspect): returns the values reachable from the statics of
   classes in --trace files one level at a time, with paths in C# notation.
   - State snapshot (snapshot): copies and holds the contents of the objects
   reachable from the same statics, and writes them back to the same objects.
     Snapshotted objects are not collected (they are GC roots). */
#include "tcsvm_internal.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/* ---- Tables after the module (called by tcsvm_load.c after parsing) ---- */

void tvm_debug_free(TvmDebug *d) {
  if (!d)
    return;
  free(d->func_paths);
  free(d->line_files);
  free(d->line_nums);
  free(d->line_keys);
  free(d->val_keys);
  free(d->hit);
  free(d->hits);
  free(d->pair_line);
  free(d->pair_self);
  free(d->pair_type);
  free(d->pair_slot);
  free(d->line_flags);
  if (d->vals)
    for (uint32_t i = 0; i < d->nvals; i++)
      free(d->vals[i].buf);
  free(d->vals);
  free(d->dirty);
  free(d->classes);
  free(d->prof_ns);
  free(d->prof_bytes);
  free(d->prof_allocs);
  free(d->prof_hit);
  free(d->prof_hits);
  free(d->prof_new);
  free(d->prof_new_line);
  free(d);
}

static const char *dstr(TvmVm *vm, uint32_t i) {
  return i < vm->nstrings ? vm->strings[i] : "";
}

/* An identity: the first 64 bits of the hash of the entry's identity text */
static uint64_t rd_key(TcsReader *r) {
  uint64_t lo = tcs_rd_u32(r);
  uint64_t hi = tcs_rd_u32(r);
  return lo | (hi << 32);
}

/* Reads the tables; false when they are malformed */
static bool read_tables(TvmVm *vm, TvmDebug *d, TcsReader *r, bool *oom) {
  uint32_t n = tcs_rd_u32(r);
  if (n != vm->nfuncs || !tcs_rd_count_ok(r, n, 4))
    return false;
  d->func_paths = (const char **)calloc(n ? n : 1, sizeof(char *));
  if (!d->func_paths)
    goto oom;
  for (uint32_t i = 0; i < n; i++)
    d->func_paths[i] = dstr(vm, tcs_rd_u32(r));
  n = tcs_rd_u32(r);
  if (!tcs_rd_count_ok(r, n, 16))
    return false;
  d->nlines = n;
  d->line_files = (const char **)calloc(n ? n : 1, sizeof(char *));
  d->line_nums = (uint32_t *)calloc(n ? n : 1, sizeof(uint32_t));
  d->hit = (uint8_t *)calloc(n ? n : 1, 1);
  d->hits = (uint32_t *)calloc(n ? n : 1, sizeof(uint32_t));
  d->prof_ns = (uint64_t *)calloc(n ? n : 1, sizeof(uint64_t));
  d->prof_bytes = (uint64_t *)calloc(n ? n : 1, sizeof(uint64_t));
  d->prof_allocs = (uint32_t *)calloc(n ? n : 1, sizeof(uint32_t));
  d->prof_hit = (uint8_t *)calloc(n ? n : 1, 1);
  d->prof_hits = (uint32_t *)calloc(n ? n : 1, sizeof(uint32_t));
  d->line_keys = (uint64_t *)calloc(n ? n : 1, sizeof(uint64_t));
  if (!d->line_files || !d->line_nums || !d->hit || !d->hits || !d->prof_ns ||
      !d->prof_bytes || !d->prof_allocs || !d->prof_hit || !d->prof_hits ||
      !d->line_keys)
    goto oom;
  for (uint32_t i = 0; i < n; i++) {
    d->line_files[i] = dstr(vm, tcs_rd_u32(r));
    d->line_nums[i] = tcs_rd_u32(r);
    d->line_keys[i] = rd_key(r);
  }
  n = tcs_rd_u32(r);
  if (!tcs_rd_count_ok(r, n, 29))
    return false;
  d->vals = (TvmTraceVal *)calloc(n ? n : 1, sizeof(TvmTraceVal));
  d->dirty = (uint32_t *)calloc(n ? n : 1, sizeof(uint32_t));
  d->val_keys = (uint64_t *)calloc(n ? n : 1, sizeof(uint64_t));
  if (!d->vals || !d->dirty || !d->val_keys)
    goto oom;
  d->nvals = n;
  for (uint32_t i = 0; i < n; i++) {
    TvmTraceVal *v = &d->vals[i];
    v->file = dstr(vm, tcs_rd_u32(r));
    v->line = tcs_rd_u32(r);
    v->col = tcs_rd_u32(r);
    v->label = dstr(vm, tcs_rd_u32(r));
    v->kind = tcs_rd_u8(r);
    v->type = tcs_rd_u16(r);
    v->nleaves = tcs_rd_u16(r);
    d->val_keys[i] = rd_key(r);
    if (v->nleaves == 0 || v->nleaves > 64)
      return false;
    v->buf = (TvmSlot *)calloc(v->nleaves, sizeof(TvmSlot));
    if (!v->buf)
      goto oom;
  }
  n = tcs_rd_u32(r);
  if (!tcs_rd_count_ok(r, n, 4))
    return false;
  d->classes = (const char **)calloc(n ? n : 1, sizeof(char *));
  if (!d->classes)
    goto oom;
  d->nclasses = n;
  for (uint32_t i = 0; i < n; i++)
    d->classes[i] = dstr(vm, tcs_rd_u32(r));
  return !r->bad;
oom:
  *oom = true;
  return false;
}

bool tvm_debug_read(TvmVm *vm, TcsReader *r) {
  TvmDebug *d = (TvmDebug *)calloc(1, sizeof(TvmDebug));
  if (!d) {
    tvm_set_error(vm, "out of memory");
    return false;
  }
  vm->debug = d;
  if (r->p >= r->end) /* Module without the tables (old tcs) */
    return true;
  bool oom = false;
  if (read_tables(vm, d, r, &oom))
    return true;
  tvm_set_error(vm, "%s", oom ? "out of memory" : "bad debug tables");
  return false;
}

/* Kind of leaf k of the value location (for a struct, the leaf of the type) */
uint8_t tvm_debug_val_leaf_kind(TvmVm *vm, const TvmTraceVal *v, uint32_t k) {
  if (v->kind == TVM_K_STRUCT)
    return v->type < vm->ntypes && k < vm->types[v->type].nleaves
               ? vm->types[v->type].leaves[k].kind
               : 0xFF;
  return k == 0 ? v->kind : 0xFF;
}

void tvm_debug_mark(TvmVm *vm, void (*mark)(TvmVm *vm, void *p)) {
  TvmDebug *d = vm->debug;
  if (d)
    for (uint32_t i = 0; i < d->ndirty; i++) {
      TvmTraceVal *v = &d->vals[d->dirty[i]];
      for (uint32_t k = 0; k < v->nleaves; k++)
        if (tvm_debug_val_leaf_kind(vm, v, k) == TVM_K_REF)
          mark(vm, v->buf[k].p);
    }
  for (TvmSnapshot *s = vm->snapshots; s; s = s->next) {
    for (uint32_t i = 0; i < s->nobjs; i++)
      mark(vm, s->objs[i].p);
    for (uint32_t i = 0; i < s->nstatics; i++)
      if (vm->static_info[s->statics[i].slot].kind == TVM_K_REF)
        mark(vm, s->statics[i].value.p);
  }
}

/* ---- Cost ---- */

/* Reported time (prof_pending) is also added by tvm_profile_tick from other
 * threads, so every read and write is atomic */
#if defined(_MSC_VER) && !defined(__clang__)
#include <intrin.h>
/* It is checked at every statement, so do not use locked instructions (on MSVC,
 * a volatile 64-bit read does not tear on x64 and ARM64) */
static uint64_t pending_peek(TvmVm *vm) { return vm->prof_pending; }
static uint64_t pending_take(TvmVm *vm) {
  return (uint64_t)_InterlockedExchange64(
      (volatile long long *)&vm->prof_pending, 0);
}
void tvm_profile_tick(TvmVm *vm, uint64_t ns) {
  _InterlockedExchangeAdd64((volatile long long *)&vm->prof_pending,
                            (long long)ns);
}
#else
static uint64_t pending_peek(TvmVm *vm) {
  return __atomic_load_n(&vm->prof_pending, __ATOMIC_RELAXED);
}
static uint64_t pending_take(TvmVm *vm) {
  return __atomic_exchange_n(&vm->prof_pending, 0, __ATOMIC_RELAXED);
}
void tvm_profile_tick(TvmVm *vm, uint64_t ns) {
  __atomic_fetch_add(&vm->prof_pending, ns, __ATOMIC_RELAXED);
}
#endif

static void prof_add(TvmDebug *d, uint32_t k, uint64_t ns, uint64_t bytes,
                     uint32_t allocs) {
  if (k >= d->nlines)
    return;
  d->prof_ns[k] += ns;
  d->prof_bytes[k] += bytes;
  d->prof_allocs[k] += allocs;
  if (!d->prof_hit[k]) {
    d->prof_hit[k] = 1;
    d->prof_hits[d->nprof_hits++] = k;
  }
}

/* Adds the reported time to the current line (discards it if outside a line) */
static void prof_flush(TvmVm *vm) {
  uint64_t ns = pending_take(vm);
  TvmDebug *d = vm->debug;
  if (ns && d && d->prof_cur)
    prof_add(d, d->prof_cur - 1, ns, 0, 0);
}

void tvm_profile_enable(TvmVm *vm, TvmClockFn clock) {
  vm->prof_clock = clock;
  vm->prof_depth = 0;
  if (vm->debug)
    vm->debug->prof_cur = 0;
  pending_take(vm);
  tvm_profile_frame_end(vm);
}

/* Before the line changes, adds the time reported so far to the previous line
 * (no atomic read-write if nothing was reported) */
void tvm_profile_line(TvmVm *vm, uint32_t k) {
  if (pending_peek(vm))
    prof_flush(vm);
  vm->debug->prof_cur = k + 1;
}

/* Returning from a callee: adds the time reported so far to the callee's line,
   and goes back to the line at the time of the call (so that time and
   allocations in functions outside --trace after returning are attributed to
   the calling line) */
void tvm_profile_return(TvmVm *vm, uint32_t line) {
  TvmDebug *d = vm->debug;
  if (!d || d->prof_cur == line)
    return;
  if (pending_peek(vm))
    prof_flush(vm);
  d->prof_cur = line;
}

/* When entering the outermost call from the host, discards the time reported so
   far and starts outside any line, and when leaving, adds it to the current
   line and goes back to outside any line (time outside calls is attributed to
   no line). When leaving a nested call, goes back to the line at the time of
   the call */
void tvm_profile_enter(TvmVm *vm) {
  if (vm->prof_depth++ > 0)
    return;
  pending_take(vm);
  if (vm->debug)
    vm->debug->prof_cur = 0;
}

void tvm_profile_leave(TvmVm *vm, uint32_t line) {
  if (vm->prof_depth == 0)
    return;
  if (--vm->prof_depth > 0) {
    tvm_profile_return(vm, line);
    return;
  }
  prof_flush(vm);
  if (vm->debug)
    vm->debug->prof_cur = 0;
}

static uint32_t new_hash(const void *p, uint32_t cap) {
  return (uint32_t)(((uintptr_t)p >> 4) * 2654435761u) & (cap - 1);
}

static bool new_grow(TvmDebug *d) {
  uint32_t cap = d->capprof_new ? d->capprof_new * 2 : 1024;
  void **keys = (void **)calloc(cap, sizeof(void *));
  uint32_t *lines = (uint32_t *)malloc(cap * sizeof(uint32_t));
  if (!keys || !lines) {
    free(keys);
    free(lines);
    return false;
  }
  for (uint32_t i = 0; i < d->capprof_new; i++) {
    if (!d->prof_new[i])
      continue;
    uint32_t h = new_hash(d->prof_new[i], cap);
    while (keys[h])
      h = (h + 1) & (cap - 1);
    keys[h] = d->prof_new[i];
    lines[h] = d->prof_new_line[i];
  }
  free(d->prof_new);
  free(d->prof_new_line);
  d->prof_new = keys;
  d->prof_new_line = lines;
  d->capprof_new = cap;
  return true;
}

/* The line that created p (false unless it was created after the frame
 * boundary) */
static bool new_line(const TvmDebug *d, const void *p, uint32_t *line) {
  if (!d->nprof_new)
    return false;
  uint32_t h = new_hash(p, d->capprof_new);
  while (d->prof_new[h]) {
    if (d->prof_new[h] == p) {
      *line = d->prof_new_line[h];
      return true;
    }
    h = (h + 1) & (d->capprof_new - 1);
  }
  return false;
}

/* Adds the allocation to the current line and records the line that created p
 * (NULL in shared heap). The address of a collected object is overwritten when
 * something is created at the same address */
void tvm_profile_alloc(TvmVm *vm, void *p, size_t bytes) {
  TvmDebug *d = vm->debug;
  if (!d || !d->prof_cur)
    return;
  uint32_t k = d->prof_cur - 1;
  prof_add(d, k, 0, bytes, 1);
  if (!p || ((d->nprof_new + 1) * 2 > d->capprof_new && !new_grow(d)))
    return;
  uint32_t h = new_hash(p, d->capprof_new);
  while (d->prof_new[h] && d->prof_new[h] != p)
    h = (h + 1) & (d->capprof_new - 1);
  if (!d->prof_new[h]) {
    d->prof_new[h] = p;
    d->nprof_new++;
  }
  d->prof_new_line[h] = k;
  GC_HEADER(p)->flags |= TVM_GC_NEW;
}

/* Frame boundary: forgets the created objects (a TVM_GC_NEW mark is not counted
 * if it is not in the table) */
void tvm_profile_frame_end(TvmVm *vm) {
  TvmDebug *d = vm->debug;
  if (!d || !d->nprof_new)
    return;
  memset(d->prof_new, 0, d->capprof_new * sizeof(void *));
  d->nprof_new = 0;
}

/* Adds the time up to the GC to the current line, and discards the time
 * reported during the GC (the GC duration is measured by the clock and kept
 * separately) */
void tvm_profile_gc_begin(TvmVm *vm) { prof_flush(vm); }

void tvm_profile_gc(TvmVm *vm, uint64_t ns, size_t live) {
  pending_take(vm);
  if (vm->nprof_gc == TVM_PROFILE_GCS) {
    memmove(vm->prof_gc, vm->prof_gc + 1,
            sizeof(vm->prof_gc[0]) * (TVM_PROFILE_GCS - 1));
    vm->nprof_gc--;
  }
  vm->prof_gc[vm->nprof_gc].ns = ns;
  vm->prof_gc[vm->nprof_gc].live = live;
  vm->nprof_gc++;
}

bool tvm_profile_site(TvmVm *vm, const char **file, uint32_t *line) {
  TvmDebug *d = vm->debug;
  if (!vm->prof_clock || !d || !d->prof_cur || d->prof_cur > d->nlines)
    return false;
  *file = d->line_files[d->prof_cur - 1];
  *line = d->line_nums[d->prof_cur - 1];
  return true;
}

void tvm_profile_take_lines(TvmVm *vm, TvmProfileLineFn fn, void *user) {
  TvmDebug *d = vm->debug;
  if (!d)
    return;
  for (uint32_t i = 0; i < d->nprof_hits; i++) {
    uint32_t k = d->prof_hits[i];
    fn(user, d->line_files[k], d->line_nums[k], d->prof_ns[k], d->prof_bytes[k],
       d->prof_allocs[k]);
    d->prof_ns[k] = 0;
    d->prof_bytes[k] = 0;
    d->prof_allocs[k] = 0;
    d->prof_hit[k] = 0;
  }
  d->nprof_hits = 0;
}

void tvm_profile_take_gc(TvmVm *vm, TvmProfileGcFn fn, void *user) {
  for (uint32_t i = 0; i < vm->nprof_gc; i++)
    fn(user, vm->prof_gc[i].ns, vm->prof_gc[i].live);
  vm->nprof_gc = 0;
}

/* ---- Taking lines and values ---- */

static uint32_t pair_hash(uint32_t k, const void *self) {
  uintptr_t h = (uintptr_t)self >> 3;
  return (uint32_t)(h ^ (h >> 17)) * 2654435761u ^ k * 40503u;
}

/* Regrows the pair table (cap is a power of 2) */
static bool pairs_grow(TvmDebug *d) {
  uint32_t cap = d->cappairs ? d->cappairs * 2 : 256;
  uint32_t *line = (uint32_t *)realloc(d->pair_line, cap * sizeof(uint32_t));
  if (line)
    d->pair_line = line;
  void **self = (void **)realloc(d->pair_self, cap * sizeof(void *));
  if (self)
    d->pair_self = self;
  const TvmType **type =
      (const TvmType **)realloc((void *)d->pair_type, cap * sizeof(TvmType *));
  if (type)
    d->pair_type = type;
  uint32_t *slot = (uint32_t *)calloc(cap * 2, sizeof(uint32_t));
  if (!line || !self || !type || !slot) {
    free(slot);
    return false;
  }
  free(d->pair_slot);
  d->pair_slot = slot;
  d->cappairs = cap;
  for (uint32_t i = 0; i < d->npairs; i++) {
    uint32_t mask = cap * 2 - 1,
             at = pair_hash(d->pair_line[i], d->pair_self[i]) & mask;
    while (slot[at])
      at = (at + 1) & mask;
    slot[at] = i + 1;
  }
  return true;
}

void tvm_debug_pair(TvmVm *vm, uint32_t k, void *self) {
  TvmDebug *d = vm->debug;
  if (!self)
    return;
  if (d->cappairs) {
    uint32_t mask = d->cappairs * 2 - 1, at = pair_hash(k, self) & mask;
    for (uint32_t i; (i = d->pair_slot[at]) != 0; at = (at + 1) & mask)
      if (d->pair_line[i - 1] == k && d->pair_self[i - 1] == self)
        return;
  }
  if (d->npairs == d->cappairs && !pairs_grow(d))
    return;
  uint32_t i = d->npairs++, mask = d->cappairs * 2 - 1,
           at = pair_hash(k, self) & mask;
  d->pair_line[i] = k;
  d->pair_self[i] = self;
  d->pair_type[i] = TVM_TYPE(self);
  while (d->pair_slot[at])
    at = (at + 1) & mask;
  d->pair_slot[at] = i + 1;
}

void tvm_trace_take_lines(TvmVm *vm, TvmTraceLineFn fn, void *user) {
  tvm_trace_take_lines_for(vm, NULL, fn, user);
}

void tvm_trace_take_lines_for(TvmVm *vm, const char *key, TvmTraceLineFn fn,
                              void *user) {
  TvmDebug *d = vm->debug;
  if (!d)
    return;
  void *target = NULL;
  for (uint32_t i = 0; key && key[0] && i < vm->npinned; i++)
    if (strcmp(vm->pinned[i].key, key) == 0)
      target = vm->pinned[i].p;
  /* Per line: 1 = passed with target as self, 2 = passed with another self of
   * the same type as target, 4 = passed with a self of another type */
  if (target && !d->line_flags)
    d->line_flags = (uint8_t *)calloc(d->nlines ? d->nlines : 1, 1);
  if (target && d->line_flags)
    for (uint32_t i = 0; i < d->npairs; i++)
      d->line_flags[d->pair_line[i]] |= d->pair_self[i] == target ? 1
                                        : d->pair_type[i] == TVM_TYPE(target)
                                            ? 2
                                            : 4;
  for (uint32_t i = 0; i < d->nhits; i++) {
    uint32_t k = d->hits[i];
    d->hit[k] = 0;
    uint8_t f = target && d->line_flags ? d->line_flags[k] : 0;
    if (f == 2)
      continue;
    fn(user, d->line_files[k], d->line_nums[k]);
  }
  if (target && d->line_flags)
    for (uint32_t i = 0; i < d->npairs; i++)
      d->line_flags[d->pair_line[i]] = 0;
  d->nhits = 0;
  if (d->npairs)
    memset(d->pair_slot, 0, d->cappairs * 2 * sizeof(uint32_t));
  d->npairs = 0;
}

typedef struct Buf {
  char *p;
  size_t cap, len;
} Buf;

static void put(Buf *b, const char *s, size_t n) {
  if (b->len + 1 >= b->cap)
    return;
  if (n > b->cap - 1 - b->len)
    n = b->cap - 1 - b->len;
  memcpy(b->p + b->len, s, n);
  b->len += n;
  b->p[b->len] = '\0';
}

static void puts_(Buf *b, const char *s) { put(b, s, strlen(s)); }

static void put_float(Buf *b, float f) {
  char tmp[48];
  snprintf(tmp, sizeof tmp, "%.7g", (double)f);
  puts_(b, tmp);
}

static void put_int(Buf *b, int32_t i) {
  char tmp[24];
  snprintf(tmp, sizeof tmp, "%d", (int)i);
  puts_(b, tmp);
}

/* A value is stored in one of two ways: packed (C layout inside an object) or
 * slots (one slot per leaf in statics and registers) */
typedef struct Loc {
  uint8_t kind;
  uint16_t type;
  const char *addr;
  bool slots;
} Loc;

static int32_t leaf_i32(const Loc *l, uint32_t leaf, uint32_t offset) {
  if (l->slots)
    return ((const TvmSlot *)l->addr)[leaf].i;
  int32_t v;
  memcpy(&v, l->addr + offset, 4);
  return v;
}

static float leaf_f32(const Loc *l, uint32_t leaf, uint32_t offset) {
  if (l->slots)
    return ((const TvmSlot *)l->addr)[leaf].f;
  float v;
  memcpy(&v, l->addr + offset, 4);
  return v;
}

static bool leaf_bool(const Loc *l, uint32_t leaf, uint32_t offset) {
  if (l->slots)
    return ((const TvmSlot *)l->addr)[leaf].i != 0;
  return l->addr[offset] != 0;
}

static void *leaf_ref(const Loc *l, uint32_t leaf, uint32_t offset) {
  if (l->slots)
    return ((const TvmSlot *)l->addr)[leaf].p;
  void *v;
  memcpy(&v, l->addr + offset, sizeof(void *));
  return v;
}

static uint32_t kind_leaves(TvmVm *vm, uint8_t kind, uint16_t type) {
  return kind == TVM_K_STRUCT && type < vm->ntypes ? vm->types[type].nleaves
                                                   : 1;
}

/* Location of field i of a struct (offset for packed, the number of leaves of
 * the preceding fields for slots) */
static Loc field_loc(TvmVm *vm, const Loc *s, uint32_t i) {
  const TvmType *st = &vm->types[s->type];
  const TcsField *f = &st->fields[i];
  Loc l = {f->kind, f->type, s->addr, s->slots};
  if (s->slots) {
    uint32_t leaf = 0;
    for (uint32_t k = 0; k < i; k++)
      leaf += kind_leaves(vm, st->fields[k].kind, st->fields[k].type);
    l.addr = s->addr + (size_t)leaf * sizeof(TvmSlot);
  } else
    l.addr = s->addr + f->offset;
  return l;
}

static bool is_simple(uint8_t kind) {
  return kind == TVM_K_I32 || kind == TVM_K_F32 || kind == TVM_K_BOOL;
}

static void put_value(TvmVm *vm, Buf *b, const Loc *l, int depth);

static void put_string(Buf *b, const TvmString *s) {
  size_t n = (size_t)s->len;
  puts_(b, "\"");
  if (n > 40) {
    /* Does not cut in the middle of a UTF-8 character */
    n = 40;
    while (n > 0 && ((unsigned char)STR_DATA(s)[n] & 0xC0) == 0x80)
      n--;
    put(b, STR_DATA(s), n);
    puts_(b, "\xE2\x80\xA6\"");
  } else {
    put(b, STR_DATA(s), n);
    puts_(b, "\"");
  }
}

/* Short notation for struct and class contents: {X=1 Y=2} if there are 4 or
 * fewer fields that are only numbers and bools */
static void put_fields(TvmVm *vm, Buf *b, const TvmType *t, const Loc *base) {
  if (t->nfields == 0 || t->nfields > 4)
    return;
  for (uint32_t i = 0; i < t->nfields; i++)
    if (!is_simple(t->fields[i].kind))
      return;
  puts_(b, "{");
  for (uint32_t i = 0; i < t->nfields; i++) {
    if (i)
      puts_(b, " ");
    puts_(b, t->fields[i].name);
    puts_(b, "=");
    Loc f = field_loc(vm, base, i);
    put_value(vm, b, &f, 1);
  }
  puts_(b, "}");
}

/* The type of an object. The host may put a blob without a type mark in a field
   (a block of lub native values), so blobs and untyped objects are NULL */
static const TvmType *type_of(void *p) {
  const TvmGcHeader *h = GC_HEADER(p);
  return GC_BLOB(h) ? NULL : h->type;
}

static bool is_func(void *p) {
  const TvmType *t = p ? type_of(p) : NULL;
  return t && t->tkind == TVM_T_FUNC;
}

static void put_object(TvmVm *vm, Buf *b, void *p, int depth) {
  const TvmType *t = type_of(p);
  if (!t) {
    puts_(b, "<native>");
    return;
  }
  switch (t->tkind) {
  case TVM_T_STRING:
    put_string(b, (const TvmString *)p);
    return;
  case TVM_T_LIST:
    puts_(b, "[");
    put_int(b, ((TcsList *)p)->length);
    puts_(b, "]");
    return;
  case TVM_T_QUEUE:
    puts_(b, "[");
    put_int(b, tcs_queue_count((TcsQueue *)p));
    puts_(b, "]");
    return;
  case TVM_T_ARRAY:
    puts_(b, "[");
    put_int(b, ((TvmArray *)p)->len);
    puts_(b, "]");
    return;
  case TVM_T_DICT:
  case TVM_T_SET:
    puts_(b, "{\xE2\x80\xA6}");
    return;
  case TVM_T_BOX: {
    Loc l = {t->elem_kind, t->elem_type, (const char *)p, false};
    put_value(vm, b, &l, depth);
    return;
  }
  case TVM_T_FUNC:
    puts_(b, "function");
    return;
  case TVM_T_CLASS: {
    puts_(b, t->name);
    if (depth == 0) {
      Loc base = {TVM_K_STRUCT, (uint16_t)(t - vm->types), (const char *)p,
                  false};
      put_fields(vm, b, t, &base);
    }
    return;
  }
  default:
    puts_(b, t->name ? t->name : "?");
  }
}

static void put_value(TvmVm *vm, Buf *b, const Loc *l, int depth) {
  switch (l->kind) {
  case TVM_K_I32:
    put_int(b, leaf_i32(l, 0, 0));
    return;
  case TVM_K_F32:
    put_float(b, leaf_f32(l, 0, 0));
    return;
  case TVM_K_BOOL:
    puts_(b, leaf_bool(l, 0, 0) ? "true" : "false");
    return;
  case TVM_K_REF: {
    void *p = leaf_ref(l, 0, 0);
    if (!p)
      puts_(b, "null");
    else
      put_object(vm, b, p, depth);
    return;
  }
  case TVM_K_STRUCT: {
    if (l->type >= vm->ntypes)
      return;
    const TvmType *t = &vm->types[l->type];
    puts_(b, t->name);
    if (depth == 0)
      put_fields(vm, b, t, l);
    return;
  }
  }
}

typedef struct ValueCtx {
  TvmTraceValueFn fn;
  void *user;
} ValueCtx;

void tvm_trace_take_values(TvmVm *vm, TvmTraceValueFn fn, void *user) {
  TvmDebug *d = vm->debug;
  if (!d)
    return;
  for (uint32_t i = 0; i < d->ndirty; i++) {
    TvmTraceVal *v = &d->vals[d->dirty[i]];
    char text[160];
    Buf b = {text, sizeof text, 0};
    text[0] = '\0';
    Loc l = {v->kind, v->type, (const char *)v->buf, true};
    put_value(vm, &b, &l, 0);
    v->set = false;
    fn(user, v->file, v->line, v->col, v->label, text);
  }
  d->ndirty = 0;
}

/* ---- Call stack ---- */

static uint32_t line_at(const TvmProto *p, const uint64_t *pc) {
  if (!p->nlines || !pc)
    return 0;
  uint32_t at = (uint32_t)(pc - p->code);
  if (at > 0)
    at--; /* pc points to the next instruction */
  uint32_t line = p->lines[0].line;
  for (uint32_t k = 0; k < p->nlines && p->lines[k].pc <= at; k++)
    line = p->lines[k].line;
  return line;
}

const char *tvm_func_path(TvmVm *vm, const TvmProto *p) {
  TvmDebug *d = vm->debug;
  if (d && d->func_paths && p >= vm->funcs && p < vm->funcs + vm->nfuncs) {
    const char *path = d->func_paths[p - vm->funcs];
    if (path && path[0])
      return path;
  }
  return p->file ? p->file : "";
}

void tvm_stack(TvmVm *vm, TvmFrameFn fn, void *user) {
  /* The current frame is one below ftop (called from inside a host function) */
  for (TvmFrame *fr = vm->ftop; fr > vm->frames;) {
    fr--;
    if (fr->proto)
      fn(user, tvm_func_path(vm, fr->proto), line_at(fr->proto, fr->pc));
  }
}

/* ---- Object serial numbers ----
   Inspection ids are serial numbers, not addresses. Loading a state recreates
   objects and changes their addresses, but the numbers travel with the state,
   so the same individual keeps the same id. */

static uint32_t id_hash(const void *p) {
  uintptr_t x = (uintptr_t)p >> 4;
  x ^= x >> 16;
  return (uint32_t)(x * 0x9E3779B1u);
}

/* Where p is, or the free slot to put it in (UINT32_MAX if there is no table)
 */
static uint32_t id_find(TvmVm *vm, const void *p) {
  if (!vm->capids)
    return UINT32_MAX;
  uint32_t k = id_hash(p) & (vm->capids - 1);
  while (vm->id_keys[k] && vm->id_keys[k] != p)
    k = (k + 1) & (vm->capids - 1);
  return k;
}

static bool id_put(TvmVm *vm, void *p, uint64_t id);

static bool id_grow(TvmVm *vm) {
  uint32_t cap = vm->capids ? vm->capids * 2 : 64;
  void **keys = (void **)calloc(cap, sizeof(void *));
  uint64_t *vals = (uint64_t *)calloc(cap, sizeof(uint64_t));
  if (!keys || !vals) {
    free(keys);
    free(vals);
    return false;
  }
  void **old_keys = vm->id_keys;
  uint64_t *old_vals = vm->id_vals;
  uint32_t old_cap = vm->capids;
  vm->id_keys = keys;
  vm->id_vals = vals;
  vm->capids = cap;
  vm->nids = 0;
  for (uint32_t i = 0; i < old_cap; i++)
    if (old_keys[i])
      id_put(vm, old_keys[i], old_vals[i]);
  free(old_keys);
  free(old_vals);
  return true;
}

static bool id_put(TvmVm *vm, void *p, uint64_t id) {
  if ((vm->nids + 1) * 2 > vm->capids && !id_grow(vm))
    return false;
  uint32_t k = id_find(vm, p);
  if (!vm->id_keys[k]) {
    vm->id_keys[k] = p;
    vm->nids++;
  }
  vm->id_vals[k] = id;
  return true;
}

/* Removes p from the table and compacts the entries that follow (so that
 * probing does not stop at a gap) */
static void id_remove(TvmVm *vm, const void *p) {
  uint32_t k = id_find(vm, p);
  if (k == UINT32_MAX || !vm->id_keys[k])
    return;
  uint32_t mask = vm->capids - 1;
  vm->id_keys[k] = NULL;
  vm->nids--;
  for (uint32_t j = (k + 1) & mask; vm->id_keys[j]; j = (j + 1) & mask) {
    void *q = vm->id_keys[j];
    uint64_t v = vm->id_vals[j];
    vm->id_keys[j] = NULL;
    vm->nids--;
    id_put(vm, q, v);
  }
}

uint64_t tvm_debug_id_peek(TvmVm *vm, const void *p) {
  uint32_t k = id_find(vm, p);
  return k != UINT32_MAX && vm->id_keys[k] ? vm->id_vals[k] : 0;
}

uint64_t tvm_debug_id(TvmVm *vm, void *p) {
  uint64_t id = tvm_debug_id_peek(vm, p);
  if (id)
    return id;
  id = vm->next_id + 1;
  if (!id_put(vm, p, id))
    return 0;
  vm->next_id = id;
  return id;
}

void tvm_debug_id_set(TvmVm *vm, void *p, uint64_t id) {
  if (!id || !id_put(vm, p, id))
    return;
  if (id > vm->next_id)
    vm->next_id = id;
}

void tvm_debug_ids_reloaded(TvmVm *vm) {
  bool moved = false;
  for (uint32_t i = 0; i < vm->capids && !moved; i++)
    moved =
        vm->id_keys[i] && (GC_HEADER(vm->id_keys[i])->flags & TVM_GC_RELOADED);
  if (!moved)
    return;
  void **keys = vm->id_keys;
  uint64_t *vals = vm->id_vals;
  uint32_t cap = vm->capids;
  vm->id_keys = (void **)calloc(cap, sizeof(void *));
  vm->id_vals = (uint64_t *)calloc(cap, sizeof(uint64_t));
  vm->nids = 0;
  if (!vm->id_keys || !vm->id_vals) {
    /* If the ids cannot be moved over, drops all numbers (they are reassigned
     * the next time they are requested) */
    free(vm->id_keys);
    free(vm->id_vals);
    vm->id_keys = NULL;
    vm->id_vals = NULL;
    vm->capids = 0;
  } else {
    for (uint32_t i = 0; i < cap; i++) {
      void *p = keys[i];
      if (!p)
        continue;
      if (GC_HEADER(p)->flags & TVM_GC_RELOADED)
        p = (void *)GC_HEADER(p)->type;
      id_put(vm, p, vals[i]);
    }
  }
  free(keys);
  free(vals);
}

/* The id string of an object ("#" and the serial number; "" if one cannot be
 * assigned) */
static void put_id(TvmVm *vm, char *buf, size_t size, void *p) {
  uint64_t id = tvm_debug_id(vm, p);
  if (id)
    snprintf(buf, size, "#%llu", (unsigned long long)id);
  else
    buf[0] = '\0';
}

void tvm_stack_self(TvmVm *vm, TvmFrameSelfFn fn, void *user) {
  for (TvmFrame *fr = vm->ftop; fr > vm->frames;) {
    fr--;
    if (!fr->proto)
      continue;
    char id[32] = "";
    void *self =
        fr->proto->trace_self ? fr->R[fr->proto->trace_self - 1].p : NULL;
    if (self)
      put_id(vm, id, sizeof id, self);
    fn(user, tvm_func_path(vm, fr->proto), line_at(fr->proto, fr->pc), id);
  }
}

uint32_t tvm_traced_class_count(TvmVm *vm) {
  return vm->debug ? vm->debug->nclasses : 0;
}

const char *tvm_traced_class(TvmVm *vm, uint32_t i) {
  return vm->debug && i < vm->debug->nclasses ? vm->debug->classes[i] : "";
}

/* ---- Value tree ---- */

/* Root classes: entry first, then the --trace classes in name order */
static uint32_t root_classes(TvmVm *vm, const char *entry, const char **out,
                             uint32_t max) {
  uint32_t n = 0;
  if (entry && entry[0] && n < max)
    out[n++] = entry;
  uint32_t first = n;
  for (uint32_t i = 0; i < tvm_traced_class_count(vm) && n < max; i++) {
    const char *c = tvm_traced_class(vm, i);
    if (entry && strcmp(c, entry) == 0)
      continue;
    uint32_t at = n;
    while (at > first && strcmp(out[at - 1], c) > 0) {
      out[at] = out[at - 1];
      at--;
    }
    out[at] = c;
    n++;
  }
  return n;
}

/* Static fields of a class (the name is "type.field"; the initialization flag
 * "<init>" is excluded) */
static bool static_of(const TvmStaticField *f, const char *cls) {
  size_t n = strlen(cls);
  return strncmp(f->name, cls, n) == 0 && f->name[n] == '.' &&
         !strchr(f->name + n + 1, '<');
}

static Loc static_loc(TvmVm *vm, const TvmStaticField *f) {
  Loc l = {f->kind, f->type, (const char *)&vm->statics[f->slot], true};
  return l;
}

static bool loc_null(const Loc *l) {
  return l->kind == TVM_K_REF && !leaf_ref(l, 0, 0);
}

/* One child (name is the name as seen from the parent, in the form appended to
 * path) */
typedef struct Child {
  char name[256];
  Loc loc;
  int32_t sort_i; /* int key of a Dictionary */
  bool sort_num;
} Child;

typedef struct Children {
  Child *v;
  uint32_t n, cap;
  uint32_t first; /* Which child v[0] is (for List and arrays, only the
                     requested range is listed) */
} Children;

static Child *child_add(Children *c) {
  if (c->n == c->cap) {
    uint32_t cap = c->cap ? c->cap * 2 : 16;
    Child *g = (Child *)realloc(c->v, cap * sizeof(Child));
    if (!g)
      return NULL;
    c->v = g;
    c->cap = cap;
  }
  Child *ch = &c->v[c->n++];
  memset(ch, 0, sizeof *ch);
  return ch;
}

static int cmp_child(const void *a, const void *b) {
  const Child *x = (const Child *)a, *y = (const Child *)b;
  if (x->sort_num && y->sort_num)
    return x->sort_i < y->sort_i ? -1 : x->sort_i > y->sort_i;
  return strcmp(x->name, y->name);
}

/* Lists the children of value l into out (excluding null fields and functions).
   For List and arrays, lists only count children starting at the from-th (no
   work proportional to the number of elements). Others are listed in full */
static void children_of(TvmVm *vm, const Loc *l, uint32_t from, uint32_t count,
                        Children *out) {
  out->first = 0;
  if (l->kind == TVM_K_STRUCT) {
    if (l->type >= vm->ntypes)
      return;
    const TvmType *t = &vm->types[l->type];
    for (uint32_t i = 0; i < t->nfields; i++) {
      Loc f = field_loc(vm, l, i);
      if (loc_null(&f))
        continue;
      Child *c = child_add(out);
      if (!c)
        return;
      snprintf(c->name, sizeof c->name, ".%s", t->fields[i].name);
      c->loc = f;
    }
    qsort(out->v, out->n, sizeof(Child), cmp_child);
    return;
  }
  if (l->kind != TVM_K_REF)
    return;
  void *p = leaf_ref(l, 0, 0);
  if (!p)
    return;
  const TvmType *t = type_of(p);
  if (!t)
    return;
  switch (t->tkind) {
  case TVM_T_CLASS:
    for (uint32_t i = 0; i < t->nfields; i++) {
      Loc f = {t->fields[i].kind, t->fields[i].type,
               (const char *)p + t->fields[i].offset, false};
      if (loc_null(&f) || (f.kind == TVM_K_REF && is_func(leaf_ref(&f, 0, 0))))
        continue;
      Child *c = child_add(out);
      if (!c)
        return;
      snprintf(c->name, sizeof c->name, ".%s", t->fields[i].name);
      c->loc = f;
    }
    qsort(out->v, out->n, sizeof(Child), cmp_child);
    return;
  case TVM_T_LIST:
  case TVM_T_QUEUE:
  case TVM_T_ARRAY: {
    /* A Queue shows its elements from the first */
    uint32_t n =
        (uint32_t)(t->tkind == TVM_T_LIST    ? ((TcsList *)p)->length
                   : t->tkind == TVM_T_QUEUE ? tcs_queue_count((TcsQueue *)p)
                                             : ((TvmArray *)p)->len);
    const char *data =
        t->tkind == TVM_T_LIST ? (const char *)((TcsList *)p)->data
        : t->tkind == TVM_T_QUEUE
            ? (const char *)tcs_list_item(&((TcsQueue *)p)->items,
                                          ((TcsQueue *)p)->head)
            : ARR_DATA(p);
    uint32_t lo = from < n ? from : n;
    uint32_t hi = count < n - lo ? lo + count : n;
    out->first = lo;
    for (uint32_t i = lo; i < hi; i++) {
      Child *c = child_add(out);
      if (!c)
        return;
      snprintf(c->name, sizeof c->name, "[%u]", (unsigned)i);
      Loc e = {t->elem_kind, t->elem_type, data + (size_t)i * t->elem_size,
               false};
      c->loc = e;
    }
    return;
  }
  case TVM_T_DICT:
  case TVM_T_SET: {
    /* A HashSet shows its elements as keys with no value */
    TcsDict *d = (TcsDict *)p;
    for (int32_t i = 0; i < d->used; i++) {
      TcsDictEntry *e = tcs_dict_entry(d, i);
      if (!e->live)
        continue;
      Child *c = child_add(out);
      if (!c)
        return;
      const TvmType *kt =
          t->key_kind == TVM_K_REF && e->key.p ? type_of(e->key.p) : NULL;
      if (kt && kt->tkind == TVM_T_STRING) {
        const TvmString *s = (const TvmString *)e->key.p;
        snprintf(c->name, sizeof c->name, "[\"%.*s\"]",
                 (int)(s->len > 200 ? 200 : s->len), STR_DATA(s));
      } else if (t->key_kind == TVM_K_I32) {
        snprintf(c->name, sizeof c->name, "[%d]", (int)e->key.i);
        c->sort_i = e->key.i;
        c->sort_num = true;
      } else if (t->key_kind == TVM_K_BOOL)
        snprintf(c->name, sizeof c->name, "[%s]", e->key.i ? "true" : "false");
      else
        snprintf(c->name, sizeof c->name, "[#%d]", (int)i);
      if (t->tkind == TVM_T_DICT) {
        Loc v = {t->elem_kind, t->elem_type, (const char *)tcs_dict_value(d, i),
                 false};
        c->loc = v;
      } else {
        Loc k = {t->key_kind, t->key_type, (const char *)&e->key, false};
        c->loc = k;
      }
    }
    qsort(out->v, out->n, sizeof(Child), cmp_child);
    return;
  }
  default:
    return;
  }
}

static void class_children(TvmVm *vm, const char *cls, Children *out) {
  for (uint32_t i = 0; i < vm->nstatic_fields; i++) {
    const TvmStaticField *f = &vm->static_fields[i];
    if (!static_of(f, cls))
      continue;
    Loc l = static_loc(vm, f);
    if (loc_null(&l) || (l.kind == TVM_K_REF && is_func(leaf_ref(&l, 0, 0))))
      continue;
    Child *c = child_add(out);
    if (!c)
      return;
    snprintf(c->name, sizeof c->name, ".%s", f->name + strlen(cls) + 1);
    c->loc = l;
  }
}

static void *loc_object(const Loc *l) {
  return l->kind == TVM_K_REF ? leaf_ref(l, 0, 0) : NULL;
}

static uint32_t count_children(TvmVm *vm, const Loc *l) {
  /* List and arrays count their elements without listing them */
  void *p = loc_object(l);
  const TvmType *t = p ? type_of(p) : NULL;
  if (t && t->tkind == TVM_T_LIST)
    return (uint32_t)((TcsList *)p)->length;
  if (t && t->tkind == TVM_T_QUEUE)
    return (uint32_t)tcs_queue_count((TcsQueue *)p);
  if (t && t->tkind == TVM_T_ARRAY)
    return (uint32_t)((TvmArray *)p)->len;
  Children c = {0};
  children_of(vm, l, 0, UINT32_MAX, &c);
  free(c.v);
  return c.n;
}

/* Follows path. Puts a root class in *cls and a value in *loc, and lists the
 * ancestor objects in anc. false if it cannot be followed */
typedef struct Walk {
  const char *cls; /* Node of a root class (not a value) */
  Loc loc;
  void *anc[64];
  uint32_t nanc;
  /* Parent of the last segment (read from the snapshot by tvm_snapshot_number):
   * parent if the parent is an object, parent_static if it is a static */
  void *parent;
  const TvmStaticField *parent_static;
  uint32_t parent_offset; /* Position inside the payload of parent */
} Walk;

/* If segment s of path (n characters) is [number], puts that number in *out */
static bool path_index(const char *s, size_t n, uint32_t *out) {
  if (n < 3 || s[0] != '[' || s[n - 1] != ']')
    return false;
  uint64_t v = 0;
  for (size_t i = 1; i + 1 < n; i++) {
    if (s[i] < '0' || s[i] > '9' || v > UINT32_MAX)
      return false;
    v = v * 10 + (uint64_t)(s[i] - '0');
  }
  if (v >= UINT32_MAX)
    return false;
  *out = (uint32_t)v;
  return true;
}

static bool walk_path(TvmVm *vm, const char *entry, const char *path, Walk *w) {
  memset(w, 0, sizeof *w);
  const char *roots[256];
  uint32_t nroots = root_classes(vm, entry, roots, 256);
  const char *rest = NULL;
  size_t best = 0;
  for (uint32_t i = 0; i < nroots; i++) {
    size_t n = strlen(roots[i]);
    if (n > best && strncmp(path, roots[i], n) == 0 &&
        (path[n] == '\0' || path[n] == '.' || path[n] == '[')) {
      best = n;
      w->cls = roots[i];
      rest = path + n;
    }
  }
  if (!w->cls)
    return false;
  if (!*rest)
    return true;
  /* The first segment is a static of a class */
  Children c = {0};
  bool have = false;
  while (*rest) {
    const char *end = rest + 1;
    if (*rest == '[') {
      /* A ']' inside ["..."] can be part of the string */
      if (end[0] == '"') {
        end++;
        while (*end && !(end[0] == '"' && end[1] == ']'))
          end++;
        end = *end ? end + 2 : end;
      } else {
        while (*end && *end != ']')
          end++;
        end = *end ? end + 1 : end;
      }
    } else
      while (*end && *end != '.' && *end != '[')
        end++;
    size_t n = (size_t)(end - rest);
    c.n = 0;
    if (!have)
      class_children(vm, w->cls, &c);
    else {
      void *o = loc_object(&w->loc);
      if (o && w->nanc < 64)
        w->anc[w->nanc++] = o;
      /* For [i] on List and arrays, lists only the i-th */
      uint32_t at;
      if (path_index(rest, n, &at))
        children_of(vm, &w->loc, at, 1, &c);
      else
        children_of(vm, &w->loc, 0, UINT32_MAX, &c);
    }
    bool found = false;
    for (uint32_t i = 0; i < c.n && !found; i++)
      if (strlen(c.v[i].name) == n && strncmp(c.v[i].name, rest, n) == 0) {
        /* Records the parent (a static or an object payload) */
        w->parent = NULL;
        w->parent_static = NULL;
        if (!have) {
          for (uint32_t k = 0; k < vm->nstatic_fields; k++)
            if ((const char *)&vm->statics[vm->static_fields[k].slot] ==
                c.v[i].loc.addr) {
              w->parent_static = &vm->static_fields[k];
              break;
            }
        } else {
          void *o = loc_object(&w->loc);
          if (o && !c.v[i].loc.slots) {
            w->parent = o;
            w->parent_offset = (uint32_t)(c.v[i].loc.addr - (const char *)o);
          }
        }
        w->loc = c.v[i].loc;
        found = true;
      }
    if (!found) {
      free(c.v);
      return false;
    }
    have = true;
    w->cls = NULL;
    rest = end;
  }
  free(c.v);
  return true;
}

static void fill_node(TvmVm *vm, TvmInspectNode *node, const char *parent_path,
                      const char *name, const Loc *l, const Walk *w) {
  memset(node, 0, sizeof *node);
  snprintf(node->path, sizeof node->path, "%s%s", parent_path, name);
  snprintf(node->name, sizeof node->name, "%s",
           name[0] == '.' ? name + 1 : name);
  Buf b = {node->text, sizeof node->text, 0};
  put_value(vm, &b, l, 0);
  void *o = loc_object(l);
  if (o) {
    const TvmType *t = type_of(o);
    if (t && t->tkind == TVM_T_CLASS)
      node->type = t->name;
    if (!t || t->tkind != TVM_T_STRING)
      put_id(vm, node->id, sizeof node->id, o);
    for (uint32_t i = 0; i < w->nanc; i++)
      if (w->anc[i] == o)
        node->cycle = true;
  }
  node->count = node->cycle ? 0 : (int32_t)count_children(vm, l);
}

/* Converts text enclosed in " to a string (unescaping \\ and \" and \n). If it
 * is not enclosed, NULL with *bad set to true */
static TvmString *parse_string(TvmVm *vm, const char *text, bool *bad) {
  size_t n = strlen(text);
  *bad = n < 2 || text[0] != '"' || text[n - 1] != '"';
  if (*bad)
    return NULL;
  char *buf = (char *)malloc(n);
  if (!buf)
    return NULL;
  size_t len = 0;
  for (size_t i = 1; i + 1 < n; i++) {
    char c = text[i];
    if (c == '\\' && i + 2 < n) {
      c = text[++i];
      if (c == 'n')
        c = '\n';
      else if (c != '\\' && c != '"')
        *bad = true;
    } else if (c == '"' || c == '\\')
      *bad = true;
    buf[len++] = c;
  }
  TvmString *s = *bad ? NULL : tvm_str_new(vm, buf, len);
  free(buf);
  return s;
}

bool tvm_inspect_set(TvmVm *vm, const char *entry, const char *path,
                     const char *text) {
  vm->error[0] = '\0';
  Walk w;
  if (!walk_path(vm, entry, path, &w) || w.cls) {
    tvm_set_error(vm, "tvm_inspect_set: no value at %s", path);
    return false;
  }
  const Loc *l = &w.loc;
  TvmSlot v = {0};
  char *end = NULL;
  bool ok = false;
  switch (l->kind) {
  case TVM_K_I32: {
    long long n = strtoll(text, &end, 10);
    ok = *text && !*end && n >= INT32_MIN && n <= INT32_MAX;
    v.i = (int32_t)n;
    break;
  }
  case TVM_K_F32:
    v.f = strtof(text, &end);
    ok = *text && !*end;
    break;
  case TVM_K_BOOL:
    ok = strcmp(text, "true") == 0 || strcmp(text, "false") == 0;
    v.i = text[0] == 't';
    break;
  case TVM_K_REF:
    if (strcmp(text, "null") == 0) {
      ok = true;
      break;
    }
    if (l->type != TVM_NO_TYPE && l->type == vm->string_type) {
      bool bad;
      v.p = parse_string(vm, text, &bad);
      if (!bad && !v.p) {
        tvm_set_error(vm, "%s", "tvm_inspect_set: out of memory");
        return false;
      }
      ok = !bad;
      break;
    }
    tvm_set_error(vm,
                  "tvm_inspect_set: %s is an object (only null can be written)",
                  path);
    return false;
  default:
    tvm_set_error(vm, "tvm_inspect_set: %s is a struct (write its fields)",
                  path);
    return false;
  }
  if (!ok) {
    tvm_set_error(vm, "tvm_inspect_set: cannot read %s as the value of %s",
                  text, path);
    return false;
  }
  if (l->slots) {
    ((TvmSlot *)l->addr)[0] = v;
    return true;
  }
  char *mem = (char *)l->addr;
  switch (l->kind) {
  case TVM_K_I32:
    memcpy(mem, &v.i, 4);
    break;
  case TVM_K_F32:
    memcpy(mem, &v.f, 4);
    break;
  case TVM_K_BOOL:
    *(uint8_t *)mem = (uint8_t)v.i;
    break;
  default:
    memcpy(mem, &v.p, sizeof(void *));
    break;
  }
  return true;
}

int32_t tvm_inspect(TvmVm *vm, const char *entry, const char *path,
                    int32_t offset, int32_t count, TvmInspectNode *out) {
  if (offset < 0)
    offset = 0;
  int32_t written = 0;
  if (!path || !path[0]) {
    const char *roots[256];
    uint32_t n = root_classes(vm, entry, roots, 256);
    for (uint32_t i = (uint32_t)offset; i < n && written < count; i++) {
      TvmInspectNode *node = &out[written++];
      memset(node, 0, sizeof *node);
      snprintf(node->path, sizeof node->path, "%s", roots[i]);
      snprintf(node->name, sizeof node->name, "%s", roots[i]);
      Children c = {0};
      class_children(vm, roots[i], &c);
      node->count = (int32_t)c.n;
      free(c.v);
    }
    return written;
  }
  Walk w;
  if (!walk_path(vm, entry, path, &w))
    return -1;
  Children c = {0};
  if (w.cls)
    class_children(vm, w.cls, &c);
  else {
    void *o = loc_object(&w.loc);
    if (o && w.nanc < 64)
      w.anc[w.nanc++] = o;
    children_of(vm, &w.loc, (uint32_t)offset, count > 0 ? (uint32_t)count : 0,
                &c);
  }
  for (uint32_t i = (uint32_t)offset > c.first ? (uint32_t)offset - c.first : 0;
       i < c.n && written < count; i++)
    fill_node(vm, &out[written++], path, c.v[i].name, &c.v[i].loc, &w);
  free(c.v);
  return written;
}

/* ---- Finding instances (tvm_inspect_instances) ---- */

/* Node to walk: path (position in paths), value, depth */
typedef struct InstNode {
  size_t path;
  Loc loc;
  uint32_t depth;
} InstNode;

typedef struct InstWalk {
  TvmVm *vm;
  char *paths; /* NUL-separated paths */
  size_t npaths, cappaths;
  InstNode *q;
  uint32_t nq, capq;
  void **seen; /* Marked objects (the marks are cleared at the end) */
  uint32_t nseen, capseen;
  uint32_t max_depth;
  TvmInstanceFn fn;
  void *user;
  bool failed;
} InstWalk;

static bool grow_to(void **p, uint32_t *cap, uint32_t need, size_t size) {
  if (need <= *cap)
    return true;
  uint32_t c = *cap ? *cap * 2 : 256;
  while (c < need)
    c *= 2;
  void *g = realloc(*p, (size_t)c * size);
  if (!g)
    return false;
  *p = g;
  *cap = c;
  return true;
}

/* Stores the path made by appending name to the path of parent, and returns its
 * position (SIZE_MAX on failure) */
static size_t inst_path(InstWalk *w, size_t parent, const char *name) {
  size_t pl = parent == SIZE_MAX ? 0 : strlen(w->paths + parent);
  size_t nl = strlen(name);
  size_t need = w->npaths + pl + nl + 1;
  if (need > w->cappaths) {
    size_t c = w->cappaths ? w->cappaths * 2 : 4096;
    while (c < need)
      c *= 2;
    char *g = (char *)realloc(w->paths, c);
    if (!g)
      return SIZE_MAX;
    w->paths = g;
    w->cappaths = c;
  }
  size_t at = w->npaths;
  if (pl)
    memcpy(w->paths + at, w->paths + parent, pl);
  memcpy(w->paths + at + pl, name, nl + 1);
  w->npaths = need;
  return at;
}

/* Found value l: passes it if it is a class instance, and adds it to the nodes
 * to walk if it has not been walked yet */
static void inst_visit(InstWalk *w, size_t parent, const char *name,
                       const Loc *l, uint32_t depth) {
  if (w->failed || (l->kind != TVM_K_REF && l->kind != TVM_K_STRUCT))
    return;
  void *o = loc_object(l);
  if (l->kind == TVM_K_REF) {
    if (!o)
      return;
    TvmGcHeader *h = GC_HEADER(o);
    if (h->flags & (TVM_GC_STATIC | TVM_GC_SEEN))
      return;
    if (!grow_to((void **)&w->seen, &w->capseen, w->nseen + 1,
                 sizeof(void *))) {
      w->failed = true;
      return;
    }
    h->flags |= TVM_GC_SEEN;
    w->seen[w->nseen++] = o;
  }
  size_t path = inst_path(w, parent, name);
  if (path == SIZE_MAX) {
    w->failed = true;
    return;
  }
  const TvmType *t = o ? type_of(o) : NULL;
  if (t && t->tkind == TVM_T_CLASS) {
    char id[32];
    put_id(w->vm, id, sizeof id, o);
    w->fn(w->user, t->name, w->paths + path, id);
  }
  if (depth >= w->max_depth)
    return;
  if (!grow_to((void **)&w->q, &w->capq, w->nq + 1, sizeof(InstNode))) {
    w->failed = true;
    return;
  }
  w->q[w->nq++] = (InstNode){path, *l, depth};
}

void tvm_inspect_instances(TvmVm *vm, const char *entry, uint32_t max_depth,
                           uint32_t max_children, TvmInstanceFn fn,
                           void *user) {
  InstWalk w = {0};
  w.vm = vm;
  w.max_depth = max_depth;
  w.fn = fn;
  w.user = user;
  const char *roots[256];
  uint32_t nroots = root_classes(vm, entry, roots, 256);
  Children c = {0};
  for (uint32_t r = 0; r < nroots && !w.failed; r++) {
    size_t root = inst_path(&w, SIZE_MAX, roots[r]);
    if (root == SIZE_MAX)
      break;
    c.n = 0;
    class_children(vm, roots[r], &c);
    for (uint32_t i = 0; i < c.n; i++)
      inst_visit(&w, root, c.v[i].name, &c.v[i].loc, 1);
  }
  for (uint32_t at = 0; at < w.nq && !w.failed; at++) {
    InstNode node = w.q[at];
    c.n = 0;
    children_of(vm, &node.loc, 0, max_children, &c);
    for (uint32_t i = 0; i < c.n && i < max_children; i++)
      inst_visit(&w, node.path, c.v[i].name, &c.v[i].loc, node.depth + 1);
  }
  for (uint32_t i = 0; i < w.nseen; i++)
    GC_HEADER(w.seen[i])->flags &= (uint16_t)~TVM_GC_SEEN;
  free(c.v);
  free(w.paths);
  free(w.q);
  free(w.seen);
}

/* ---- Weakly pinned objects ---- */

void tvm_inspect_pin(TvmVm *vm, const char *key, const char *entry,
                     const char *path) {
  void *o = NULL;
  Walk w;
  if (path && path[0] && walk_path(vm, entry, path, &w) && !w.cls)
    o = loc_object(&w.loc);
  /* Assigns a serial number so that it still points to the same individual
   * after a state is loaded */
  if (o)
    tvm_debug_id(vm, o);
  for (uint32_t i = 0; i < vm->npinned; i++)
    if (strcmp(vm->pinned[i].key, key) == 0) {
      vm->pinned[i].p = o;
      return;
    }
  if (!o)
    return;
  if (vm->npinned == vm->cappinned) {
    uint32_t cap = vm->cappinned ? vm->cappinned * 2 : 8;
    TvmPinned *g = (TvmPinned *)realloc(vm->pinned, cap * sizeof(TvmPinned));
    if (!g)
      return;
    vm->pinned = g;
    vm->cappinned = cap;
  }
  TvmPinned *pin = &vm->pinned[vm->npinned++];
  snprintf(pin->key, sizeof pin->key, "%s", key);
  pin->p = o;
}

bool tvm_inspect_pinned(TvmVm *vm, const char *key, const char *id) {
  for (uint32_t i = 0; i < vm->npinned; i++)
    if (strcmp(vm->pinned[i].key, key) == 0) {
      if (!vm->pinned[i].p)
        return false;
      char now[32];
      put_id(vm, now, sizeof now, vm->pinned[i].p);
      return strcmp(now, id) == 0;
    }
  return false;
}

/* Forgets a collected object if it is pinned (called by the sweep in
 * tcsvm_gc.c) */
void tvm_debug_forget(TvmVm *vm, void *p) {
  for (uint32_t i = 0; i < vm->npinned; i++)
    if (vm->pinned[i].p == p)
      vm->pinned[i].p = NULL;
  id_remove(vm, p);
}

/* ---- State snapshots ---- */

typedef struct Seen {
  void **keys;
  uint32_t *vals;
  uint32_t cap, n;
} Seen;

static uint32_t hash_ptr(const void *p, uint32_t cap) {
  uintptr_t x = (uintptr_t)p;
  x ^= x >> 17;
  x *= 0xed5ad4bbu;
  x ^= x >> 11;
  return (uint32_t)x & (cap - 1);
}

static bool seen_grow(Seen *s) {
  uint32_t cap = s->cap ? s->cap * 2 : 256;
  void **keys = (void **)calloc(cap, sizeof(void *));
  uint32_t *vals = (uint32_t *)calloc(cap, sizeof(uint32_t));
  if (!keys || !vals) {
    free(keys);
    free(vals);
    return false;
  }
  for (uint32_t i = 0; i < s->cap; i++)
    if (s->keys[i]) {
      uint32_t h = hash_ptr(s->keys[i], cap);
      while (keys[h])
        h = (h + 1) & (cap - 1);
      keys[h] = s->keys[i];
      vals[h] = s->vals[i];
    }
  free(s->keys);
  free(s->vals);
  s->keys = keys;
  s->vals = vals;
  s->cap = cap;
  return true;
}

/* Returns the index if found; otherwise adds it and returns UINT32_MAX
 * (UINT32_MAX - 1 if it cannot be added) */
static uint32_t seen_put(Seen *s, void *p, uint32_t val) {
  if ((s->n + 1) * 2 > s->cap && !seen_grow(s))
    return UINT32_MAX - 1;
  uint32_t h = hash_ptr(p, s->cap);
  while (s->keys[h]) {
    if (s->keys[h] == p)
      return s->vals[h];
    h = (h + 1) & (s->cap - 1);
  }
  s->keys[h] = p;
  s->vals[h] = val;
  s->n++;
  return UINT32_MAX;
}

static uint32_t seen_get(const Seen *s, const void *p) {
  if (!s->cap)
    return UINT32_MAX;
  uint32_t h = hash_ptr(p, s->cap);
  while (s->keys[h]) {
    if (s->keys[h] == p)
      return s->vals[h];
    h = (h + 1) & (s->cap - 1);
  }
  return UINT32_MAX;
}

typedef struct TakeCtx {
  TvmVm *vm;
  TvmSnapshot *s;
  Seen seen;
  void **stack;
  uint32_t nstack, capstack;
  bool failed;
} TakeCtx;

static void snap_add(TakeCtx *t, void *p) {
  if (!p || t->failed)
    return;
  TvmGcHeader *h = GC_HEADER(p);
  if (h->flags & TVM_GC_STATIC)
    return; /* string constant (never collected and never changes) */
  TvmSnapshot *s = t->s;
  uint32_t r = seen_put(&t->seen, p, s->nobjs);
  if (r == UINT32_MAX - 1) {
    t->failed = true;
    return;
  }
  if (r != UINT32_MAX)
    return;
  if (s->nobjs == s->capobjs) {
    uint32_t cap = s->capobjs ? s->capobjs * 2 : 64;
    TvmSnapObj *g = (TvmSnapObj *)realloc(s->objs, cap * sizeof(TvmSnapObj));
    if (!g) {
      t->failed = true;
      return;
    }
    s->objs = g;
    s->capobjs = cap;
  }
  TvmSnapObj *o = &s->objs[s->nobjs++];
  o->p = p;
  /* Strings are not copied because their contents never change (they are only
   * kept alive) */
  bool copy = GC_BLOB(h) || !h->type || h->type->tkind != TVM_T_STRING;
  o->size = copy ? h->size : 0;
  o->bytes = o->size ? malloc(o->size) : NULL;
  if (o->size && !o->bytes) {
    t->failed = true;
    return;
  }
  if (o->size)
    memcpy(o->bytes, p, o->size);
  /* Blobs (List elements, Dictionary entries) are walked by their owner */
  if (GC_BLOB(h) || !h->type)
    return;
  if (t->nstack == t->capstack) {
    uint32_t cap = t->capstack ? t->capstack * 2 : 64;
    void **g = (void **)realloc(t->stack, cap * sizeof(void *));
    if (!g) {
      t->failed = true;
      return;
    }
    t->stack = g;
    t->capstack = cap;
  }
  t->stack[t->nstack++] = p;
}

static void snap_slot(void *ctx, void **slot) {
  snap_add((TakeCtx *)ctx, *slot);
}

/* Records the static slots of the root classes (entry and --trace classes) */
static void snap_statics(TakeCtx *t, const char *entry) {
  TvmVm *vm = t->vm;
  const char *roots[256];
  uint32_t nroots = root_classes(vm, entry, roots, 256);
  TvmSnapshot *s = t->s;
  for (uint32_t i = 0; i < vm->nstatic_fields; i++) {
    const TvmStaticField *f = &vm->static_fields[i];
    bool root = false;
    for (uint32_t k = 0; k < nroots && !root; k++) {
      size_t n = strlen(roots[k]);
      root = strncmp(f->name, roots[k], n) == 0 && f->name[n] == '.';
    }
    if (!root)
      continue;
    uint32_t leaves = kind_leaves(vm, f->kind, f->type);
    for (uint32_t k = 0; k < leaves; k++) {
      uint32_t slot = f->slot + k;
      if (s->nstatics == s->capstatics) {
        uint32_t cap = s->capstatics ? s->capstatics * 2 : 64;
        TvmSnapStatic *g =
            (TvmSnapStatic *)realloc(s->statics, cap * sizeof(TvmSnapStatic));
        if (!g) {
          t->failed = true;
          return;
        }
        s->statics = g;
        s->capstatics = cap;
      }
      s->statics[s->nstatics].slot = slot;
      s->statics[s->nstatics].value = vm->statics[slot];
      s->nstatics++;
      if (vm->static_info[slot].kind == TVM_K_REF)
        snap_add(t, vm->statics[slot].p);
    }
  }
}

TvmSnapshot *tvm_snapshot_take(TvmVm *vm, const char *entry) {
  TvmSnapshot *s = (TvmSnapshot *)calloc(1, sizeof(TvmSnapshot));
  if (!s)
    return NULL;
  s->layout_version = vm->layout_version;
  TakeCtx t = {vm, s, {0}, NULL, 0, 0, false};
  snap_statics(&t, entry);
  while (t.nstack && !t.failed)
    tvm_object_refs(vm, t.stack[--t.nstack], snap_slot, &t);
  free(t.stack);
  s->seen_keys = t.seen.keys;
  s->seen_vals = t.seen.vals;
  s->seen_cap = t.seen.cap;
  if (t.failed) {
    tvm_snapshot_free(vm, s);
    return NULL;
  }
  s->next = vm->snapshots;
  vm->snapshots = s;
  return s;
}

void tvm_snapshots_invalidate(TvmVm *vm) {
  for (TvmSnapshot *s = vm->snapshots; s; s = s->next) {
    for (uint32_t i = 0; i < s->nobjs; i++)
      free(s->objs[i].bytes);
    s->nobjs = 0;
    s->nstatics = 0;
    if (s->seen_keys)
      memset(s->seen_keys, 0, s->seen_cap * sizeof(void *));
  }
}

void tvm_snapshot_restore(TvmVm *vm, const TvmSnapshot *s) {
  if (!s || s->layout_version != vm->layout_version)
    return;
  for (uint32_t i = 0; i < s->nobjs; i++) {
    if (!s->objs[i].size)
      continue;
    TvmGcHeader *h = GC_HEADER(s->objs[i].p);
    /* Class type numbers can change on reload, so keep the current number */
    bool cls = !GC_BLOB(h) && h->type && h->type->tkind == TVM_T_CLASS;
    uint32_t type_id = cls ? ((TvmObject *)s->objs[i].p)->type_id : 0;
    memcpy(s->objs[i].p, s->objs[i].bytes, s->objs[i].size);
    if (cls)
      ((TvmObject *)s->objs[i].p)->type_id = type_id;
  }
  for (uint32_t i = 0; i < s->nstatics; i++)
    if (s->statics[i].slot < vm->nstatics)
      vm->statics[s->statics[i].slot] = s->statics[i].value;
}

void tvm_snapshot_free(TvmVm *vm, TvmSnapshot *s) {
  if (!s)
    return;
  for (TvmSnapshot **link = &vm->snapshots; *link; link = &(*link)->next)
    if (*link == s) {
      *link = s->next;
      break;
    }
  for (uint32_t i = 0; i < s->nobjs; i++)
    free(s->objs[i].bytes);
  free(s->objs);
  free(s->statics);
  free(s->seen_keys);
  free(s->seen_vals);
  free(s);
}

uint32_t tvm_layout_version(TvmVm *vm) { return vm->layout_version; }

/* The copy of object p in the snapshot (NULL if none) */
static const char *snap_bytes(const TvmSnapshot *s, const void *p) {
  Seen seen = {s->seen_keys, s->seen_vals, s->seen_cap, 0};
  uint32_t i = seen_get(&seen, p);
  return i < s->nobjs && s->objs[i].size ? (const char *)s->objs[i].bytes
                                         : NULL;
}

bool tvm_snapshot_number(TvmVm *vm, const TvmSnapshot *s, const char *entry,
                         const char *path, float *out) {
  if (!s || s->layout_version != vm->layout_version)
    return false;
  Walk w;
  if (!walk_path(vm, entry, path, &w) || w.cls)
    return false;
  Loc l = w.loc;
  if (w.parent) {
    const char *bytes = snap_bytes(s, w.parent);
    if (!bytes)
      return false;
    l.addr = bytes + w.parent_offset;
    l.slots = false;
  } else if (w.parent_static) {
    const TvmSnapStatic *found = NULL;
    for (uint32_t i = 0; i < s->nstatics && !found; i++)
      if (s->statics[i].slot == w.parent_static->slot)
        found = &s->statics[i];
    if (!found)
      return false;
    l.addr = (const char *)&found->value;
    l.slots = true;
  } else
    return false;
  if (l.kind == TVM_K_I32)
    *out = (float)leaf_i32(&l, 0, 0);
  else if (l.kind == TVM_K_F32)
    *out = leaf_f32(&l, 0, 0);
  else
    return false;
  return true;
}

/* ---- Kept objects (tvm_profile_take_kept) ---- */

/* Holding field: for statics only name ("class.field"), for object fields the
 * type name and the field name */
typedef struct KeptAt {
  const char *name, *field;
} KeptAt;

typedef struct KeptRow {
  uint32_t line;
  KeptAt at;
  uint32_t count;
  uint64_t bytes;
} KeptRow;

/* Walks breadth-first from the roots. objs is the list in walk order, also used
 * to clear the walk marks */
typedef struct KeptWalk {
  TvmVm *vm;
  void **objs;
  KeptAt *ats;
  uint8_t *fresh;
  uint32_t n, cap, cur;
  KeptRow *rows;
  uint32_t nrows, caprows;
  bool failed;
} KeptWalk;

static void kept_add(KeptWalk *w, uint32_t line, KeptAt at, uint64_t bytes) {
  for (uint32_t i = w->nrows; i-- > 0;) {
    KeptRow *r = &w->rows[i];
    if (r->line == line && r->at.name == at.name && r->at.field == at.field) {
      r->count++;
      r->bytes += bytes;
      return;
    }
  }
  if (w->nrows == w->caprows) {
    uint32_t cap = w->caprows ? w->caprows * 2 : 16;
    KeptRow *g = (KeptRow *)realloc(w->rows, cap * sizeof(KeptRow));
    if (!g) {
      w->failed = true;
      return;
    }
    w->rows = g;
    w->caprows = cap;
  }
  w->rows[w->nrows++] = (KeptRow){line, at, 1, bytes};
}

static void kept_visit(KeptWalk *w, void *p, KeptAt at) {
  if (!p || w->failed)
    return;
  TvmGcHeader *h = GC_HEADER(p);
  if (h->flags & (TVM_GC_STATIC | TVM_GC_SEEN))
    return;
  if (w->n == w->cap) {
    uint32_t cap = w->cap ? w->cap * 2 : 256;
    void **objs = (void **)realloc(w->objs, cap * sizeof(void *));
    if (objs)
      w->objs = objs;
    KeptAt *ats = (KeptAt *)realloc(w->ats, cap * sizeof(KeptAt));
    if (ats)
      w->ats = ats;
    uint8_t *fresh = (uint8_t *)realloc(w->fresh, cap);
    if (fresh)
      w->fresh = fresh;
    if (!objs || !ats || !fresh) {
      w->failed = true;
      return;
    }
    w->cap = cap;
  }
  h->flags |= TVM_GC_SEEN;
  uint32_t line;
  bool fresh = (h->flags & TVM_GC_NEW) && new_line(w->vm->debug, p, &line);
  h->flags &= (uint16_t)~TVM_GC_NEW;
  if (fresh)
    kept_add(w, line, at, h->size + sizeof(TvmGcHeader));
  w->objs[w->n] = p;
  w->ats[w->n] = at;
  w->fresh[w->n] = fresh;
  w->n++;
}

/* Follows the targets of the slots of the object being walked, deciding the
 * holding field */
static void kept_slot(void *ctx, void **slot) {
  KeptWalk *w = (KeptWalk *)ctx;
  void *p = w->objs[w->cur];
  KeptAt at = w->ats[w->cur];
  const TvmType *t = TVM_TYPE(p);
  if (!w->fresh[w->cur] && t->tkind == TVM_T_CLASS) {
    uint32_t off = (uint32_t)((char *)slot - (char *)p);
    const TcsField *best = NULL;
    for (uint32_t i = 0; i < t->nfields; i++)
      if (t->fields[i].offset <= off &&
          (!best || t->fields[i].offset > best->offset))
        best = &t->fields[i];
    if (best)
      at = (KeptAt){t->name, best->name};
  }
  kept_visit(w, *slot, at);
}

void tvm_profile_take_kept(TvmVm *vm, const char *entry, TvmProfileKeptFn fn,
                           void *user) {
  TvmDebug *d = vm->debug;
  /* The created objects are followed by address, which the heap of a C module
   * does not keep */
  if (!d || !vm->own_heap)
    return;
  KeptWalk w = {0};
  w.vm = vm;
  const char *roots[256];
  uint32_t nroots = root_classes(vm, entry, roots, 256);
  for (uint32_t r = 0; r < nroots; r++)
    for (uint32_t i = 0; i < vm->nstatic_fields; i++) {
      const TvmStaticField *f = &vm->static_fields[i];
      if (!static_of(f, roots[r]))
        continue;
      uint32_t leaves = kind_leaves(vm, f->kind, f->type);
      for (uint32_t k = 0; k < leaves; k++)
        if (vm->static_info[f->slot + k].kind == TVM_K_REF)
          kept_visit(&w, vm->statics[f->slot + k].p, (KeptAt){f->name, NULL});
    }
  for (w.cur = 0; w.cur < w.n && !w.failed; w.cur++) {
    TvmGcHeader *h = GC_HEADER(w.objs[w.cur]);
    /* Blobs (List elements, Dictionary entries) are walked by their owner */
    if (!GC_BLOB(h) && h->type)
      tvm_object_refs(vm, w.objs[w.cur], kept_slot, &w);
  }
  for (uint32_t i = 0; i < w.n; i++)
    GC_HEADER(w.objs[i])->flags &= (uint16_t)~TVM_GC_SEEN;
  for (uint32_t i = 0; i < w.nrows; i++) {
    const KeptRow *r = &w.rows[i];
    char holder[256];
    if (r->at.field)
      snprintf(holder, sizeof holder, "%s.%s", r->at.name, r->at.field);
    else
      snprintf(holder, sizeof holder, "%s", r->at.name);
    fn(user, d->line_files[r->line], d->line_nums[r->line], holder, r->count,
       r->bytes);
  }
  free(w.objs);
  free(w.ats);
  free(w.fresh);
  free(w.rows);
}
