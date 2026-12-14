/* Interpreter of the tcs VM. Written in plain C11; the only GNU extension used
   is computed goto (#if switches to switch). It can be entered nested (the
   runtime's List.Sort calls the comparison closure). Nested frames are pushed
   from vm->top / vm->ftop. */
#include "tcsvm_internal.h"

#include "../tcs-runtime/fmt/tcs_fmt.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

/* ---- fault and trace ---- */

static uint32_t line_of(const TvmProto *f, uint32_t pc) {
  uint32_t line = 0;
  for (uint32_t k = 0; k < f->nlines && f->lines[k].pc <= pc; k++)
    line = f->lines[k].line;
  return line;
}

/* Appends the frames of this run to the message of the fault. If kind is
 * TCS_FAULT_COUNT, the message is the one written inside the nested call */
static TvmStatus fault(TvmVm *vm, TvmFrame *base, TvmFrame *ci,
                       const TvmProto *proto, const uint64_t *pc,
                       TcsFault kind) {
  if (kind != TCS_FAULT_COUNT)
    tvm_fault(vm, kind);
  vm->faulting = true;
  /* pc points past the instruction */
  uint32_t at = (uint32_t)(pc - proto->code) - 1;
  tvm_append_error(vm, "\n  at %s (%s:%u)", proto->name, proto->file,
                   line_of(proto, at));
  for (TvmFrame *fr = ci; fr > base; fr--) {
    const TvmProto *p = fr[-1].proto;
    uint32_t cat = (uint32_t)(fr[-1].pc - p->code) - 1;
    tvm_append_error(vm, "\n  at %s (%s:%u)", p->name, p->file,
                     line_of(p, cat));
  }
  return TVM_FAULT;
}

void tvm_set_write(TvmVm *vm, TvmWriteFn fn, void *user) {
  vm->write = fn;
  vm->write_user = user;
}

/* Flushes stdout per line (lines do not pile up even when stdout is a file or a
 * pipe) */
void tvm_write(TvmVm *vm, const char *text, size_t len) {
  if (vm->write) {
    vm->write(vm->write_user, text, len);
    return;
  }
  fwrite(text, 1, len, stdout);
  if (memchr(text, '\n', len))
    fflush(stdout);
}

/* Console.WriteLine */
static void print_line(TvmVm *vm, const char *s, size_t n) {
  tvm_write(vm, s, n);
  tvm_write(vm, "\n", 1);
}

#if defined(__GNUC__) && !defined(TVM_SWITCH_DISPATCH)
#define TVM_COMPUTED_GOTO 1
#endif

static TvmStatus interpret(TvmVm *vm, const TvmProto *proto,
                           const TvmClosure *clo, const TvmSlot *args,
                           TvmSlot *rets) {
  TvmSlot *const top0 = vm->top;
  TvmFrame *const base = vm->ftop;
  TvmSlot *R = top0;
  if (R + proto->nregs > vm->stack_end || base >= vm->frames_end)
    return tvm_fault(vm, TCS_FAULT_STACK_OVERFLOW);
  for (uint32_t k = 0; k < proto->nparams; k++)
    R[k] = args[k];
  memset(R + proto->nparams, 0,
         sizeof(TvmSlot) * (size_t)(proto->nregs - proto->nparams));
  TvmFrame *ci = base;
  const uint64_t *pc = proto->code;
  uint64_t ins;

#define OPA ((uint32_t)(ins >> 8) & 0xFFFF)
#define OPB ((uint32_t)(ins >> 24) & 0xFFFF)
#define OPC ((uint32_t)(ins >> 40) & 0xFFFF)
#define OPX ((uint32_t)(ins >> 56))
#define IMM ((uint32_t)(ins >> 24))
#define OFF24 OFF24_OF(ins)
#define RA R[OPA]
#define RB R[OPB]
#define RC R[OPC]
#define LEAVE(st)                                                              \
  do {                                                                         \
    vm->top = top0;                                                            \
    vm->ftop = base;                                                           \
    return (st);                                                               \
  } while (0)
#define FAULT(kind)                                                            \
  do {                                                                         \
    TvmStatus fst_ = fault(vm, base, ci, proto, pc, kind);                     \
    LEAVE(fst_);                                                               \
  } while (0)
/* A nested call faulted and wrote the message */
#define FAULT_NESTED() FAULT(TCS_FAULT_COUNT)
/* Saves the current frame below ftop (as a GC root and as the base for nested
 * calls) */
#define SAVE()                                                                 \
  do {                                                                         \
    ci->pc = pc;                                                               \
    ci->R = R;                                                                 \
    ci->proto = proto;                                                         \
    ci->clo = clo;                                                             \
    vm->ftop = ci + 1;                                                         \
    vm->top = R + proto->nregs;                                                \
  } while (0)
/* Allocation point: if the accumulated allocations exceed the threshold, saves
 * the frame and collects */
/* shared heap write barrier: tells the tcs2c GC about the object (and
 * container) a reference was written into (docs/tcs/object-model.md §10.2) */
#define WB(owner)                                                              \
  do {                                                                         \
    if (!vm->own_heap && (owner))                                              \
      vm->heap->barrier(owner);                                                \
  } while (0)
#define SAFEPOINT()                                                            \
  do {                                                                         \
    if (vm->gc_debt >= vm->gc_limit) {                                         \
      SAVE();                                                                  \
      tvm_gc_collect(vm);                                                      \
      clo = ci->clo; /* A collection may move it */                            \
    }                                                                          \
  } while (0)
#define NONNULL(p)                                                             \
  if (!(p))                                                                    \
  FAULT(TCS_FAULT_NULL)

#if TVM_COMPUTED_GOTO
  static const void *const labels[] = {
#define TVM_OP_LABEL(name) &&L_##name,
      TVM_OPS(TVM_OP_LABEL)
#undef TVM_OP_LABEL
  };
#define CASE(name) L_##name:
#define NEXT                                                                   \
  do {                                                                         \
    ins = *pc++;                                                               \
    goto *labels[ins & 0xFF];                                                  \
  } while (0)
  NEXT;
#else
#define CASE(name) case TVM_OP_##name:
#define NEXT continue
  for (;;) {
    ins = *pc++;
    switch ((uint32_t)(ins & 0xFF)) {
#endif

  CASE(NOP) NEXT;
  CASE(GC_COLLECT) {
    /* The frame is saved first, so its registers are roots */
    SAVE();
    tvm_gc_collect(vm);
    clo = ci->clo;
    NEXT;
  }
  CASE(MOV) RA = RB;
  NEXT;
  CASE(LDK) RA.i = (int32_t)IMM;
  NEXT;
  CASE(LDNULL) RA.p = NULL;
  NEXT;
  CASE(LDSTR) RA.p = vm->consts[IMM];
  NEXT;
  CASE(ADD_I32) RA.i = (int32_t)((uint32_t)RB.i + (uint32_t)RC.i);
  NEXT;
  CASE(SUB_I32) RA.i = (int32_t)((uint32_t)RB.i - (uint32_t)RC.i);
  NEXT;
  CASE(MUL_I32) RA.i = (int32_t)((uint32_t)RB.i * (uint32_t)RC.i);
  NEXT;
  CASE(DIV_I32) {
    int32_t d = RC.i;
    if (d == 0)
      FAULT(TCS_FAULT_DIVIDE_BY_ZERO);
    if (d == -1 && RB.i == INT32_MIN)
      FAULT(TCS_FAULT_DIVIDE_OVERFLOW);
    RA.i = RB.i / d;
    NEXT;
  }
  CASE(REM_I32) {
    int32_t d = RC.i;
    if (d == 0)
      FAULT(TCS_FAULT_DIVIDE_BY_ZERO);
    if (d == -1 && RB.i == INT32_MIN)
      FAULT(TCS_FAULT_DIVIDE_OVERFLOW);
    RA.i = RB.i % d;
    NEXT;
  }
  CASE(AND_I32) RA.i = RB.i & RC.i;
  NEXT;
  CASE(OR_I32) RA.i = RB.i | RC.i;
  NEXT;
  CASE(XOR_I32) RA.i = RB.i ^ RC.i;
  NEXT;
  CASE(SHL_I32) RA.i = (int32_t)((uint32_t)RB.i << (RC.i & 31));
  NEXT;
  CASE(SHR_I32) RA.i = RB.i >> (RC.i & 31);
  NEXT;
  CASE(NEG_I32) RA.i = (int32_t)(0u - (uint32_t)RB.i);
  NEXT;
  CASE(BNOT_I32) RA.i = ~RB.i;
  NEXT;
  CASE(ADDI_I32)
  RA.i = (int32_t)((uint32_t)RB.i + (uint32_t)(int32_t)(int16_t)OPC);
  NEXT;
#define CHECKED(expr)                                                          \
  {                                                                            \
    int64_t r_ = (expr);                                                       \
    if (r_ < INT32_MIN || r_ > INT32_MAX)                                      \
      FAULT(TCS_FAULT_ARITHMETIC_OVERFLOW);                                    \
    RA.i = (int32_t)r_;                                                        \
    NEXT;                                                                      \
  }
  CASE(CADD_I32)
  CHECKED((int64_t)RB.i + RC.i)
  CASE(CSUB_I32)
  CHECKED((int64_t)RB.i - RC.i)
  CASE(CMUL_I32)
  CHECKED((int64_t)RB.i * RC.i)
  CASE(CNEG_I32) CHECKED(-(int64_t)RB.i) CASE(ADD_F32) RA.f = RB.f + RC.f;
  NEXT;
  CASE(SUB_F32) RA.f = RB.f - RC.f;
  NEXT;
  CASE(MUL_F32) RA.f = RB.f * RC.f;
  NEXT;
  CASE(DIV_F32) RA.f = RB.f / RC.f;
  NEXT;
  CASE(NEG_F32) RA.f = -RB.f;
  NEXT;
  CASE(FMOD_F32) RA.f = fmodf(RB.f, RC.f);
  NEXT;
  CASE(I2F) RA.f = (float)RB.i;
  NEXT;
  CASE(F2I) {
    float v = RB.f;
    if (!(v > -2147483904.0f && v < 2147483648.0f))
      FAULT(TCS_FAULT_FLOAT_TO_INT);
    RA.i = (int32_t)v;
    NEXT;
  }
  CASE(NOT_B) RA.i = !RB.i;
  NEXT;
  CASE(AND_B) RA.i = RB.i & RC.i;
  NEXT;
  CASE(OR_B) RA.i = RB.i | RC.i;
  NEXT;
  CASE(NE_B) RA.i = RB.i != RC.i;
  NEXT;
  CASE(NVAL) {
    if (!RA.i)
      FAULT(TCS_FAULT_NULLABLE_VALUE);
    NEXT;
  }
  CASE(EQ_I32) RA.i = RB.i == RC.i;
  NEXT;
  CASE(LT_I32) RA.i = RB.i < RC.i;
  NEXT;
  CASE(LE_I32) RA.i = RB.i <= RC.i;
  NEXT;
  CASE(EQ_F32) RA.i = RB.f == RC.f;
  NEXT;
  CASE(LT_F32) RA.i = RB.f < RC.f;
  NEXT;
  CASE(LE_F32) RA.i = RB.f <= RC.f;
  NEXT;
  CASE(EQ_B) RA.i = RB.i == RC.i;
  NEXT;
  CASE(EQ_REF) RA.i = RB.p == RC.p;
  NEXT;
  CASE(EQ_STR)
  RA.i = tvm_str_eq((const TvmString *)RB.p, (const TvmString *)RC.p);
  NEXT;
  CASE(CMP_I32) RA.i = (RB.i > RC.i) - (RB.i < RC.i);
  NEXT;
  CASE(CMP_F32) {
    float x = RB.f, y = RC.f;
    if (x < y)
      RA.i = -1;
    else if (x > y)
      RA.i = 1;
    else if (x == y)
      RA.i = 0;
    else if (x != x)
      RA.i = y != y ? 0 : -1;
    else
      RA.i = 1;
    NEXT;
  }
  CASE(JMP) pc += OFF24;
  NEXT;
  CASE(JT) if (RA.i) pc += OFF24;
  NEXT;
  CASE(JF) if (!RA.i) pc += OFF24;
  NEXT;
  CASE(JNULL) if (!RA.p) pc += OFF24;
  NEXT;
  CASE(JNN) if (RA.p) pc += OFF24;
  NEXT;
  CASE(JT_LT_I32) if (RA.i < RB.i) pc += OFF24;
  NEXT;
  CASE(JF_LT_I32) if (!(RA.i < RB.i)) pc += OFF24;
  NEXT;
  CASE(JT_LE_I32) if (RA.i <= RB.i) pc += OFF24;
  NEXT;
  CASE(JF_LE_I32) if (!(RA.i <= RB.i)) pc += OFF24;
  NEXT;
  CASE(JT_EQ_I32) if (RA.i == RB.i) pc += OFF24;
  NEXT;
  CASE(JF_EQ_I32) if (RA.i != RB.i) pc += OFF24;
  NEXT;
  CASE(JT_LT_F32) if (RA.f < RB.f) pc += OFF24;
  NEXT;
  CASE(JF_LT_F32) if (!(RA.f < RB.f)) pc += OFF24;
  NEXT;
  CASE(JT_LE_F32) if (RA.f <= RB.f) pc += OFF24;
  NEXT;
  CASE(JF_LE_F32) if (!(RA.f <= RB.f)) pc += OFF24;
  NEXT;
  CASE(JT_EQ_F32) if (RA.f == RB.f) pc += OFF24;
  NEXT;
  CASE(JF_EQ_F32) if (!(RA.f == RB.f)) pc += OFF24;
  NEXT;
  CASE(LDS) RA = vm->statics[IMM];
  NEXT;
  CASE(STS) vm->statics[IMM] = RA;
  NEXT;
  CASE(NEW) {
    SAFEPOINT();
    const TvmType *t = &vm->types[OPC];
    TvmObject *o = (TvmObject *)tvm_alloc(vm, t->size);
    if (!o)
      FAULT(TCS_FAULT_ALLOCATION);
    tvm_class_init(vm, o, t);
    RA.p = o;
    NEXT;
  }
  CASE(NNULL) {
    NONNULL(RA.p);
    NEXT;
  }
#define LDF(T, field)                                                          \
  {                                                                            \
    char *o = (char *)RB.p;                                                    \
    NONNULL(o);                                                                \
    RA.field = *(T *)(o + OPC);                                                \
    NEXT;                                                                      \
  }
#define STF(T, field)                                                          \
  {                                                                            \
    char *o = (char *)RA.p;                                                    \
    NONNULL(o);                                                                \
    *(T *)(o + OPC) = (T)RB.field;                                             \
    NEXT;                                                                      \
  }
  CASE(LDF_I32)
  LDF(int32_t, i)
  CASE(LDF_F32)
  LDF(float, f)
  CASE(LDF_B)
  LDF(uint8_t, i)
  CASE(LDF_REF)
  LDF(void *, p)
  CASE(STF_I32)
  STF(int32_t, i)
  CASE(STF_F32) STF(float, f) CASE(STF_B) STF(uint8_t, i) CASE(STF_REF) {
    WB(RA.p);
  }
  STF(void *, p)
  CASE(NEWARR) {
    int32_t n = RB.i;
    if (n < 0)
      FAULT(TCS_FAULT_NEGATIVE_ARRAY_LENGTH);
    const TvmType *t = &vm->types[OPC];
    if ((uint64_t)n * t->elem_size > ((uint64_t)1 << 31))
      FAULT(TCS_FAULT_ALLOCATION);
    SAFEPOINT();
    TvmArray *arr =
        (TvmArray *)tvm_alloc(vm, sizeof(TvmArray) + (size_t)n * t->elem_size);
    if (!arr)
      FAULT(TCS_FAULT_ALLOCATION);
    TVM_TYPE(arr) = t;
    arr->len = n;
    RA.p = arr;
    NEXT;
  }
  CASE(ARR_LEN) {
    TvmArray *arr = (TvmArray *)RB.p;
    NONNULL(arr);
    RA.i = arr->len;
    NEXT;
  }
#define ELEM(arrv, idxv, size)                                                 \
  TvmArray *arr = (TvmArray *)(arrv);                                          \
  NONNULL(arr);                                                                \
  uint32_t idx = (uint32_t)(idxv);                                             \
  if (idx >= (uint32_t)arr->len)                                               \
    FAULT(TCS_FAULT_BOUNDS);                                                   \
  char *e = ARR_DATA(arr) + (size_t)idx * (size);
  CASE(LDE_I32) {
    ELEM(RB.p, RC.i, 4) RA.i = *(int32_t *)e;
    NEXT;
  }
  CASE(LDE_F32) {
    ELEM(RB.p, RC.i, 4) RA.f = *(float *)e;
    NEXT;
  }
  CASE(LDE_B) {
    ELEM(RB.p, RC.i, 1) RA.i = *(uint8_t *)e;
    NEXT;
  }
  CASE(LDE_REF) {
    ELEM(RB.p, RC.i, sizeof(void *)) RA.p = *(void **)e;
    NEXT;
  }
  CASE(STE_I32) {
    ELEM(RA.p, RB.i, 4) * (int32_t *)e = RC.i;
    NEXT;
  }
  CASE(STE_F32) {
    ELEM(RA.p, RB.i, 4) * (float *)e = RC.f;
    NEXT;
  }
  CASE(STE_B) {
    ELEM(RA.p, RB.i, 1) * (uint8_t *)e = (uint8_t)RC.i;
    NEXT;
  }
  CASE(STE_REF) {
    ELEM(RA.p, RB.i, sizeof(void *)) * (void **)e = RC.p;
    WB(RA.p);
    NEXT;
  }
  CASE(LDEF_I32) {
    ELEM(RB.p, RC.i, TVM_TYPE(arr)->elem_size) RA.i = *(int32_t *)(e + OPX);
    NEXT;
  }
  CASE(LDEF_F32) {
    ELEM(RB.p, RC.i, TVM_TYPE(arr)->elem_size) RA.f = *(float *)(e + OPX);
    NEXT;
  }
  CASE(LDEF_B) {
    ELEM(RB.p, RC.i, TVM_TYPE(arr)->elem_size) RA.i = *(uint8_t *)(e + OPX);
    NEXT;
  }
  CASE(LDEF_REF) {
    ELEM(RB.p, RC.i, TVM_TYPE(arr)->elem_size) RA.p = *(void **)(e + OPX);
    NEXT;
  }
  CASE(STEF_I32) {
    ELEM(RA.p, RB.i, TVM_TYPE(arr)->elem_size) * (int32_t *)(e + OPX) = RC.i;
    NEXT;
  }
  CASE(STEF_F32) {
    ELEM(RA.p, RB.i, TVM_TYPE(arr)->elem_size) * (float *)(e + OPX) = RC.f;
    NEXT;
  }
  CASE(STEF_B) {
    ELEM(RA.p, RB.i, TVM_TYPE(arr)->elem_size) * (uint8_t *)(e + OPX) =
        (uint8_t)RC.i;
    NEXT;
  }
  CASE(STEF_REF) {
    ELEM(RA.p, RB.i, TVM_TYPE(arr)->elem_size) * (void **)(e + OPX) = RC.p;
    WB(RA.p);
    NEXT;
  }
  CASE(NEWLIST) {
    /* A List, or a Queue (the List at its start holds its elements) */
    SAFEPOINT();
    const TvmType *lt = &vm->types[OPC];
    void *l = lt->tkind == TVM_T_QUEUE ? (void *)tvm_queue_new(vm, lt)
                                       : (void *)tvm_list_new(vm, lt);
    if (!l)
      FAULT(TCS_FAULT_ALLOCATION);
    RA.p = l;
    NEXT;
  }
  CASE(LIST_LEN) {
    TcsList *l = (TcsList *)RB.p;
    NONNULL(l);
    RA.i = l->length;
    NEXT;
  }
/* The place of element idxv of listv (e) for a read (LELEM) or a store
 * (LSET), plus the offset in the element */
#define LPLACE(get, listv, idxv, offset)                                       \
  TcsList *l = (TcsList *)(listv);                                             \
  NONNULL(l);                                                                  \
  void *ev;                                                                    \
  TcsFault lf = get(l, (int32_t)(idxv), &ev);                                  \
  if (lf != TCS_FAULT_NONE)                                                    \
    FAULT(lf);                                                                 \
  char *e = (char *)ev + (offset);
#define LELEM(listv, idxv) LPLACE(tcs_list_at, listv, idxv, 0)
#define LSET(listv, idxv) LPLACE(tcs_list_set_at, listv, idxv, 0)
  CASE(LIST_LD_I32) {
    LELEM(RB.p, RC.i) RA.i = *(int32_t *)e;
    NEXT;
  }
  CASE(LIST_LD_F32) {
    LELEM(RB.p, RC.i) RA.f = *(float *)e;
    NEXT;
  }
  CASE(LIST_LD_B) {
    LELEM(RB.p, RC.i) RA.i = *(uint8_t *)e;
    NEXT;
  }
  CASE(LIST_LD_REF) {
    LELEM(RB.p, RC.i) RA.p = *(void **)e;
    NEXT;
  }
  CASE(LIST_ST_I32) {
    LSET(RA.p, RB.i) * (int32_t *)e = RC.i;
    NEXT;
  }
  CASE(LIST_ST_F32) {
    LSET(RA.p, RB.i) * (float *)e = RC.f;
    NEXT;
  }
  CASE(LIST_ST_B) {
    LSET(RA.p, RB.i) * (uint8_t *)e = (uint8_t)RC.i;
    NEXT;
  }
  CASE(LIST_ST_REF) {
    LSET(RA.p, RB.i) * (void **)e = RC.p;
    WB(RA.p);
    NEXT;
  }
#define LADD(T, field)                                                         \
  {                                                                            \
    TcsList *l = (TcsList *)RA.p;                                              \
    NONNULL(l);                                                                \
    if (l->length == l->capacity) {                                            \
      SAFEPOINT();                                                             \
      l = (TcsList *)RA.p; /* A collection may move it */                      \
    }                                                                          \
    void *at;                                                                  \
    TcsFault lf;                                                               \
    if ((lf = tcs_list_add(&vm->containers, l, &at)) != TCS_FAULT_NONE)        \
      FAULT(lf);                                                               \
    *(T *)at = (T)RB.field;                                                    \
    WB(l); /* The grown storage, and the element when it is a reference */     \
    NEXT;                                                                      \
  }
  CASE(LIST_ADD_I32)
  LADD(int32_t, i)
  CASE(LIST_ADD_F32)
  LADD(float, f)
  CASE(LIST_ADD_B)
  LADD(uint8_t, i) CASE(LIST_ADD_REF) LADD(void *, p) CASE(LIST_SORT) {
    TcsList *l = (TcsList *)RA.p;
    NONNULL(l);
    NONNULL(RB.p);
    /* Nested calls are pushed after this frame. This frame is saved as a GC
     * root */
    SAVE();
    TvmStatus st = tvm_list_sort(vm, l, (const TvmClosure *)RB.p);
    if (st != TVM_OK)
      FAULT_NESTED();
    NEXT;
  }
#define LFELEM(listv, idxv) LPLACE(tcs_list_at, listv, idxv, OPX)
#define LFSET(listv, idxv) LPLACE(tcs_list_set_at, listv, idxv, OPX)
  CASE(LIST_LDF_I32) {
    LFELEM(RB.p, RC.i) RA.i = *(int32_t *)e;
    NEXT;
  }
  CASE(LIST_LDF_F32) {
    LFELEM(RB.p, RC.i) RA.f = *(float *)e;
    NEXT;
  }
  CASE(LIST_LDF_B) {
    LFELEM(RB.p, RC.i) RA.i = *(uint8_t *)e;
    NEXT;
  }
  CASE(LIST_LDF_REF) {
    LFELEM(RB.p, RC.i) RA.p = *(void **)e;
    NEXT;
  }
  CASE(LIST_STF_I32) {
    LFSET(RA.p, RB.i) * (int32_t *)e = RC.i;
    NEXT;
  }
  CASE(LIST_STF_F32) {
    LFSET(RA.p, RB.i) * (float *)e = RC.f;
    NEXT;
  }
  CASE(LIST_STF_B) {
    LFSET(RA.p, RB.i) * (uint8_t *)e = (uint8_t)RC.i;
    NEXT;
  }
  CASE(LIST_STF_REF) {
    LFSET(RA.p, RB.i) * (void **)e = RC.p;
    WB(RA.p);
    NEXT;
  }
  CASE(LIST_PUSH0) {
    NONNULL(RA.p);
    SAFEPOINT();
    TcsList *l = (TcsList *)RA.p;
    void *at;
    TcsFault lf;
    /* The place after the end is zero */
    if ((lf = tcs_list_add(&vm->containers, l, &at)) != TCS_FAULT_NONE)
      FAULT(lf);
    WB(l); /* The grown storage */
    NEXT;
  }
  CASE(LIST_INSERT0) {
    NONNULL(RA.p);
    SAFEPOINT();
    TcsList *l = (TcsList *)RA.p;
    void *at;
    TcsFault lf;
    if ((lf = tcs_list_insert(&vm->containers, l, RB.i, &at)) != TCS_FAULT_NONE)
      FAULT(lf);
    WB(l);
    NEXT;
  }
  CASE(LIST_REMOVE_AT) {
    TcsList *l = (TcsList *)RA.p;
    NONNULL(l);
    TcsFault lf;
    if ((lf = tcs_list_remove_at(l, RB.i)) != TCS_FAULT_NONE)
      FAULT(lf);
    NEXT;
  }
  CASE(LIST_CLEAR) {
    TcsList *l = (TcsList *)RA.p;
    NONNULL(l);
    tcs_list_clear(l);
    NEXT;
  }
  CASE(LIST_VER) {
    TcsList *l = (TcsList *)RB.p;
    NONNULL(l);
    RA.i = (int32_t)l->version;
    NEXT;
  }
  CASE(LIST_CHK) {
    TcsList *l = (TcsList *)RA.p;
    NONNULL(l);
    TcsFault lf;
    if ((lf = tcs_list_check(l, (uint32_t)RB.i, RC.i)) != TCS_FAULT_NONE)
      FAULT(lf);
    NEXT;
  }
  CASE(NEWDICT) {
    /* A Dictionary, or a HashSet */
    SAFEPOINT();
    TcsDict *d = tvm_dict_new(vm, &vm->types[OPC]);
    if (!d)
      FAULT(TCS_FAULT_ALLOCATION);
    RA.p = d;
    NEXT;
  }
  CASE(DICT_LEN) {
    /* A Dictionary or a HashSet */
    TcsDict *d = (TcsDict *)RB.p;
    NONNULL(d);
    RA.i = d->count;
    NEXT;
  }
/* An operation on dict dv with key keyv that gives the entry at (or fails) */
#define DOP(call, dv, keyv)                                                    \
  TcsDict *d = (TcsDict *)(dv);                                                \
  NONNULL(d);                                                                  \
  int32_t at;                                                                  \
  TcsFault df = (call);                                                        \
  if (df != TCS_FAULT_NONE)                                                    \
    FAULT(df);
#define DKEY(keyv) tvm_key(d, (keyv))
  CASE(DICT_FIND) {
    DOP(tcs_dict_at(&vm->containers, d, DKEY(RC), &at), RB.p, RC)
    RA.i = at;
    NEXT;
  }
  CASE(DICT_INS) {
    SAFEPOINT();
    bool added;
    DOP(tcs_dict_put(&vm->containers, d, DKEY(RC), &at, &added), RB.p, RC)
    WB(d); /* The key and the grown entries */
    RA.i = at;
    NEXT;
  }
  CASE(DICT_ADD) {
    SAFEPOINT();
    DOP(tcs_dict_add(&vm->containers, d, DKEY(RC), &at), RB.p, RC)
    WB(d); /* The key and the grown entries */
    RA.i = at;
    NEXT;
  }
/* The place of the value of entry idxv of dict dv (e), plus the leaf offset */
#define DENTRY(dv, idxv)                                                       \
  TcsDict *d = (TcsDict *)(dv);                                                \
  NONNULL(d);                                                                  \
  uint32_t idx = (uint32_t)(idxv);                                             \
  if (idx >= (uint32_t)d->used)                                                \
    FAULT(TCS_FAULT_BOUNDS);                                                   \
  char *e = (char *)tcs_dict_value(d, (int32_t)idx) + OPX;
  CASE(DICT_LDV_I32) {
    DENTRY(RB.p, RC.i) RA.i = *(int32_t *)e;
    NEXT;
  }
  CASE(DICT_LDV_F32) {
    DENTRY(RB.p, RC.i) RA.f = *(float *)e;
    NEXT;
  }
  CASE(DICT_LDV_B) {
    DENTRY(RB.p, RC.i) RA.i = *(uint8_t *)e;
    NEXT;
  }
  CASE(DICT_LDV_REF) {
    DENTRY(RB.p, RC.i) RA.p = *(void **)e;
    NEXT;
  }
  CASE(DICT_STV_I32) {
    DENTRY(RA.p, RB.i) * (int32_t *)e = RC.i;
    NEXT;
  }
  CASE(DICT_STV_F32) {
    DENTRY(RA.p, RB.i) * (float *)e = RC.f;
    NEXT;
  }
  CASE(DICT_STV_B) {
    DENTRY(RA.p, RB.i) * (uint8_t *)e = (uint8_t)RC.i;
    NEXT;
  }
  CASE(DICT_STV_REF) {
    DENTRY(RA.p, RB.i) * (void **)e = RC.p;
    WB(RA.p);
    NEXT;
  }
  CASE(DICT_LDK) {
    DENTRY(RB.p, RC.i)
    (void)e;
    RA = tvm_key_slot(d, tcs_dict_entry(d, (int32_t)idx)->key);
    NEXT;
  }
  CASE(DICT_USED) {
    TcsDict *d = (TcsDict *)RB.p;
    NONNULL(d);
    RA.i = d->used;
    NEXT;
  }
  CASE(DICT_LIVE) {
    DENTRY(RB.p, RC.i)
    (void)e;
    RA.i = tcs_dict_entry(d, (int32_t)idx)->live != 0;
    NEXT;
  }
  CASE(DICT_HAS) {
    DOP(tcs_dict_find(&vm->containers, d, DKEY(RC), &at), RB.p, RC)
    RA.i = at >= 0;
    NEXT;
  }
  CASE(DICT_REMOVE) {
    bool removed;
    DOP(tcs_dict_remove(&vm->containers, d, DKEY(RC), &removed), RB.p, RC)(void)
        at;
    RA.i = removed;
    NEXT;
  }
  CASE(ISTYPE) {
    const TvmObject *o = (const TvmObject *)RB.p;
    RA.i = o && tvm_is_type(vm, o, &vm->types[OPC]);
    NEXT;
  }
  CASE(CAST) {
    const TvmObject *o = (const TvmObject *)RB.p;
    if (o && !tvm_is_type(vm, o, &vm->types[OPC]))
      FAULT(TCS_FAULT_INVALID_CAST);
    RA.p = RB.p;
    NEXT;
  }
  CASE(ASCAST) {
    const TvmObject *o = (const TvmObject *)RB.p;
    RA.p = o && tvm_is_type(vm, o, &vm->types[OPC]) ? RB.p : NULL;
    NEXT;
  }
#define BOX(field)                                                             \
  {                                                                            \
    SAFEPOINT();                                                               \
    TvmBox *bx = (TvmBox *)tvm_alloc(vm, sizeof(TvmBox));                      \
    if (!bx)                                                                   \
      FAULT(TCS_FAULT_ALLOCATION);                                             \
    TVM_TYPE(bx) = &vm->types[OPC];                                            \
    bx->value.field = RB.field;                                                \
    RA.p = bx;                                                                 \
    NEXT;                                                                      \
  }
  CASE(BOX_I32)
  BOX(i)
  CASE(BOX_F32)
  BOX(f)
  CASE(BOX_B)
  BOX(i)
#define UNBOX(field)                                                           \
  {                                                                            \
    const TvmBox *bx = (const TvmBox *)RB.p;                                   \
    NONNULL(bx);                                                               \
    if (TVM_TYPE(bx) != &vm->types[OPC])                                       \
      FAULT(TCS_FAULT_INVALID_CAST);                                           \
    RA.field = bx->value.field;                                                \
    NEXT;                                                                      \
  }
  CASE(UNBOX_I32)
  UNBOX(i)
  CASE(UNBOX_F32)
  UNBOX(f)
  CASE(UNBOX_B)
  UNBOX(i)
  CASE(EQ_REC)
  RA.i = tvm_object_eq(vm, (const TvmObject *)RB.p, (const TvmObject *)RC.p);
  NEXT;
  CASE(CLONE) {
    NONNULL(RB.p);
    SAFEPOINT();
    const TvmObject *o = (const TvmObject *)RB.p;
    TvmObject *c = (TvmObject *)tvm_alloc(vm, TVM_TYPE(o)->size);
    if (!c)
      FAULT(TCS_FAULT_ALLOCATION);
    memcpy(c, o, TVM_TYPE(o)->size);
    TVM_TYPE(c) = TVM_TYPE(
        o); /* The type is in the header and is not copied with the payload */
    RA.p = c;
    NEXT;
  }
  CASE(CHR) {
    SAFEPOINT();
    if ((uint32_t)RB.i > 255)
      FAULT(TCS_FAULT_CHAR_RANGE);
    char ch = (char)RB.i;
    TvmString *str = tvm_str_new(vm, &ch, 1);
    if (!str)
      FAULT(TCS_FAULT_ALLOCATION);
    RA.p = str;
    NEXT;
  }
  CASE(CALLR) {
    /* Runtime functions may allocate or make nested calls, so the frame is
     * saved and this becomes a collection point */
    SAFEPOINT();
    SAVE();
    const TvmIntrinsic *in = vm->intrinsics[OPC];
    /* Host functions with structs or outs are called with their arguments
     * copied into C-layout blocks (tvm_host_call) */
    TvmStatus st = !in->host ? in->fn(vm, &RA, &RB)
                   : vm->host_plans[OPC]
                       ? tvm_host_call(vm, in, vm->host_plans[OPC], &RA, &RB)
                       : in->host(vm, &RA, &RB, in->user);
    if (st != TVM_OK)
      FAULT_NESTED();
    if (!vm->own_heap && !in->host) /* Runtime functions that modify a container
                                  (List / Dictionary / array arguments) */
      for (uint32_t k = 0; in->params[k]; k++)
        if (strchr("LDAr", in->params[k]))
          WB(R[OPA + k].p);
    NEXT;
  }
  CASE(CLOSURE) {
    SAFEPOINT();
    const TvmProto *g = &vm->funcs[OPC];
    TvmClosure *c = (TvmClosure *)tvm_alloc(vm, sizeof(TvmClosure) +
                                                    sizeof(TvmSlot) * g->ncaps);
    if (!c)
      FAULT(TCS_FAULT_ALLOCATION);
    TVM_TYPE(c) = &vm->types[proto->regs[OPA].type];
    c->proto = g;
    c->ncaps = g->ncaps;
    for (uint32_t k = 0; k < g->ncaps; k++)
      CLO_CAPS(c)[k] = R[OPB + k];
    RA.p = c;
    NEXT;
  }
  CASE(LDCAP) RA = CLO_CAPS(clo)[OPC];
  NEXT;
  CASE(CALL) {
    /* The new frame follows the caller's frame. Arguments are copied
     * (docs/tcs/vm-design.md §8.1) */
    const TvmProto *g = &vm->funcs[OPC];
    TvmSlot *nR = R + proto->nregs;
    if (nR + g->nregs > vm->stack_end || ci + 1 >= vm->frames_end)
      FAULT(TCS_FAULT_STACK_OVERFLOW);
    for (uint32_t k = 0; k < g->nparams; k++)
      nR[k] = R[OPA + k];
    if (g->zero_hi > g->zero_lo)
      memset(nR + g->zero_lo, 0,
             sizeof(TvmSlot) * (size_t)(g->zero_hi - g->zero_lo));
    ci->pc = pc;
    ci->R = R;
    ci->proto = proto;
    ci->clo = clo;
    ci->ret = OPB;
    ci->line = tvm_profile_at(vm);
    ci++;
    R = nR;
    proto = g;
    clo = NULL;
    pc = g->code;
    NEXT;
  }
  CASE(CALLD) {
    const TvmClosure *c = (const TvmClosure *)RA.p;
    NONNULL(c);
    if (GC_HEADER(c)->kind != TVM_KIND_OBJECT) {
      /* C module delegate (X-4): called through the invoke for the sig of the
       * function type */
      TvmDelegateFn inv = tvm_delegate_for(vm, &vm->types[OPC]);
      if (!inv)
        FAULT(TCS_FAULT_C_DELEGATE);
      SAVE();
      if (inv((void *)c, &R[OPA + 1], &RB) != TVM_OK)
        FAULT_NESTED();
      NEXT;
    }
    const TvmProto *g = c->proto;
    TvmSlot *nR = R + proto->nregs;
    if (nR + g->nregs > vm->stack_end || ci + 1 >= vm->frames_end)
      FAULT(TCS_FAULT_STACK_OVERFLOW);
    for (uint32_t k = 0; k < g->nparams; k++)
      nR[k] = R[OPA + 1 + k];
    if (g->zero_hi > g->zero_lo)
      memset(nR + g->zero_lo, 0,
             sizeof(TvmSlot) * (size_t)(g->zero_hi - g->zero_lo));
    ci->pc = pc;
    ci->R = R;
    ci->proto = proto;
    ci->clo = clo;
    ci->ret = OPB;
    ci->line = tvm_profile_at(vm);
    ci++;
    R = nR;
    proto = g;
    clo = c;
    pc = g->code;
    NEXT;
  }
  CASE(CALLI) {
    const TvmObject *o = (const TvmObject *)RA.p;
    NONNULL(o);
    const TvmType *t = TVM_TYPE(o);
    const TvmProto *g = NULL;
    if (t->tkind == TVM_T_CLASS) {
      uint32_t lo = 0, hi = t->nitable;
      while (lo < hi) {
        uint32_t mid = (lo + hi) / 2;
        if (t->itable[mid].selector < OPC)
          lo = mid + 1;
        else
          hi = mid;
      }
      if (lo < t->nitable && t->itable[lo].selector == OPC)
        g = &vm->funcs[t->itable[lo].func];
    }
    if (!g)
      FAULT(TCS_FAULT_INTERFACE_METHOD);
    TvmSlot *nR = R + proto->nregs;
    if (nR + g->nregs > vm->stack_end || ci + 1 >= vm->frames_end)
      FAULT(TCS_FAULT_STACK_OVERFLOW);
    for (uint32_t k = 0; k < g->nparams; k++)
      nR[k] = R[OPA + k];
    if (g->zero_hi > g->zero_lo)
      memset(nR + g->zero_lo, 0,
             sizeof(TvmSlot) * (size_t)(g->zero_hi - g->zero_lo));
    ci->pc = pc;
    ci->R = R;
    ci->proto = proto;
    ci->clo = clo;
    ci->ret = OPB;
    ci->line = tvm_profile_at(vm);
    ci++;
    R = nR;
    proto = g;
    clo = NULL;
    pc = g->code;
    NEXT;
  }
  CASE(RET) {
    uint32_t n = proto->nret;
    if (ci == base) {
      for (uint32_t k = 0; k < n; k++)
        rets[k] = R[OPA + k];
      LEAVE(TVM_OK);
    }
    ci--;
    TvmSlot *dst = ci->R + ci->ret;
    for (uint32_t k = 0; k < n; k++)
      dst[k] = R[OPA + k];
    if (vm->prof_clock)
      tvm_profile_return(vm, ci->line);
    R = ci->R;
    pc = ci->pc;
    proto = ci->proto;
    clo = ci->clo;
    NEXT;
  }
  CASE(RET0) {
    if (ci == base)
      LEAVE(TVM_OK);
    ci--;
    if (vm->prof_clock)
      tvm_profile_return(vm, ci->line);
    R = ci->R;
    pc = ci->pc;
    proto = ci->proto;
    clo = ci->clo;
    NEXT;
  }
  CASE(CONCAT) {
    SAFEPOINT();
    TvmString *s =
        tvm_str_concat(vm, (const TvmString *)RB.p, (const TvmString *)RC.p);
    if (!s)
      FAULT(TCS_FAULT_ALLOCATION);
    RA.p = s;
    NEXT;
  }
  CASE(I2S) {
    SAFEPOINT();
    char buf[TCS_FORMAT_I32_MAX];
    size_t n = tcs_format_i32(RB.i, buf);
    TvmString *s = tvm_str_new(vm, buf, n);
    if (!s)
      FAULT(TCS_FAULT_ALLOCATION);
    RA.p = s;
    NEXT;
  }
  CASE(F2S) {
    SAFEPOINT();
    char buf[TCS_FORMAT_F32_MAX];
    size_t n = tcs_format_f32(RB.f, buf);
    TvmString *s = tvm_str_new(vm, buf, n);
    if (!s)
      FAULT(TCS_FAULT_ALLOCATION);
    RA.p = s;
    NEXT;
  }
  CASE(B2S) {
    SAFEPOINT();
    char buf[TCS_FORMAT_BOOL_MAX];
    size_t n = tcs_format_bool(RB.i, buf);
    TvmString *s = tvm_str_new(vm, buf, n);
    if (!s)
      FAULT(TCS_FAULT_ALLOCATION);
    RA.p = s;
    NEXT;
  }
  CASE(PRINT_I32) {
    char buf[TCS_FORMAT_I32_MAX];
    print_line(vm, buf, tcs_format_i32(RA.i, buf));
    NEXT;
  }
  CASE(PRINT_F32) {
    char buf[TCS_FORMAT_F32_MAX];
    size_t n = tcs_format_f32(RA.f, buf);
    print_line(vm, buf, n);
    NEXT;
  }
  CASE(PRINT_B) {
    char buf[TCS_FORMAT_BOOL_MAX];
    print_line(vm, buf, tcs_format_bool(RA.i, buf));
    NEXT;
  }
  CASE(PRINT_S) {
    const TvmString *s = (const TvmString *)RA.p;
    if (s)
      print_line(vm, STR_DATA(s), (size_t)s->len);
    else
      print_line(vm, "", 0);
    NEXT;
  }
  CASE(TRACE) {
    TvmDebug *d = vm->debug;
    uint32_t k = IMM;
    if (!d->hit[k]) {
      d->hit[k] = 1;
      d->hits[d->nhits++] = k;
    }
    /* A is the self register + 1 of a class instance method */
    if (OPA)
      tvm_debug_pair(vm, k, R[OPA - 1].p);
    if (vm->prof_clock)
      tvm_profile_line(vm, k);
    NEXT;
  }
  CASE(TVAL) {
    TvmDebug *d = vm->debug;
    TvmTraceVal *v = &d->vals[OPC];
    v->buf[OPB] = RA;
    if (!v->set) {
      v->set = true;
      d->dirty[d->ndirty++] = OPC;
    }
    NEXT;
  }

#if !TVM_COMPUTED_GOTO
default:
  FAULT(TCS_FAULT_BAD_OPCODE);
}
}
#endif
}

/* While counting cost, reports entering / leaving the interpreter (so that time
 * outside the outermost call from the host is not attributed to lines) */
static TvmStatus run(TvmVm *vm, const TvmProto *proto, const TvmClosure *clo,
                     const TvmSlot *args, TvmSlot *rets) {
  if (!vm->prof_clock)
    return interpret(vm, proto, clo, args, rets);
  uint32_t line = tvm_profile_at(vm);
  tvm_profile_enter(vm);
  TvmStatus st = interpret(vm, proto, clo, args, rets);
  if (vm->prof_clock)
    tvm_profile_leave(vm, line);
  return st;
}

TvmStatus tvm_run(TvmVm *vm, const TvmProto *proto, const TvmSlot *args,
                  TvmSlot *rets) {
  return run(vm, proto, NULL, args, rets);
}

TvmStatus tvm_call_closure(TvmVm *vm, const TvmClosure *c, const TvmSlot *args,
                           TvmSlot *rets) {
  if (vm->depth >= TVM_MAX_DEPTH)
    return tvm_fault(vm, TCS_FAULT_CALL_NESTING);
  vm->depth++;
  TvmStatus st = run(vm, c->proto, c, args, rets);
  vm->depth--;
  return st;
}

/* Calls a function nested (the host calls an interface method of a VM object;
 * tvm_invoke_method) */
TvmStatus tvm_run_nested(TvmVm *vm, const TvmProto *proto, const TvmSlot *args,
                         TvmSlot *rets) {
  if (vm->depth >= TVM_MAX_DEPTH)
    return tvm_fault(vm, TCS_FAULT_CALL_NESTING);
  vm->depth++;
  TvmStatus st = run(vm, proto, NULL, args, rets);
  vm->depth--;
  return st;
}
