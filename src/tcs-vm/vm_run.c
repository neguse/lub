// Runs Code.
#include "vm.h"

#include "tcs_c.h"

#include <stdio.h>
#include <stdlib.h>

enum {
  STACK = 4 * 1024 * 1024,
  MOST_DEEP = 200 // calls from C into the program inside of each other: each
                  // takes from the stack of C too
};

// ---- What rarely happens

TCS_STOPS static void stop_outside(Vm *vm, int32_t at, int32_t count) {
  tcs_stop(vm->heap, "index %d is outside a list of %d", (int)at, (int)count);
}

TCS_STOPS static void stop_divide(Vm *vm, bool by_zero) {
  tcs_stop(vm->heap, "%s",
           by_zero ? "divided by zero" : "the lowest number divided by -1");
}

TCS_STOPS static void stop_case(Vm *vm) {
  tcs_stop(vm->heap, "the value is another case than the program takes it for");
}

// Somebody wants something, or the stack is full.
TCS_COLD static void look_up(Vm *vm) {
  atomic_write_pointer(&vm->limit, vm->stack_end);
  if (atomic_take(&vm->is_interrupted))
    tcs_stop(vm->heap, "%s", vm->interrupt);
}

TCS_COLD static void look_up_for(Vm *vm, const char *end) {
  look_up(vm);
  if (end > vm->stack_end)
    tcs_stop(vm->heap, "the calls are nested too deep");
}

void tcs_vm_interrupt(TcsHeap *heap, const char *text) {
  Vm *vm = vm_of(heap);
  vm->interrupt = text;
  atomic_set_bits(&vm->is_interrupted, 1);
  atomic_write_pointer(&vm->limit, vm->stack);
}

void tcs_vm_pause(TcsHeap *heap) {
  atomic_set_bits(&vm_of(heap)->cares, ASKED);
}

// The function has no code yet, and its frame begins at `frame`.
TCS_COLD static void write_now(Vm *vm, Function *function, const char *frame) {
  char why[WHY];
  if (!vm_write(vm, function, why))
    tcs_stop(vm->heap, "%s", why);
  if (function->need > (size_t)(vm->stack_end - frame))
    tcs_stop(vm->heap, "the calls are nested too deep");
}

static Function *callable(Vm *vm, int32_t number) {
  char why[WHY];
  Function *function = vm_callable(vm, number, why);
  if (!function)
    tcs_stop(vm->heap, "%s", why);
  return function;
}

// What the class number `type` has for a method of an interface.
TCS_COLD static Function *find_method(Vm *vm, size_t type, uint32_t method) {
  const Program *program = vm->program;
  size_t methods = (size_t)program->types->method_count + 1;
  if (vm->methods[type] == vm->no_methods) {
    Function **row = calloc(methods, sizeof(Function *));
    if (!row)
      tcs_stop(vm->heap, "out of memory");
    vm->methods[type] = row;
  }
  const Shape *shape = program->shapes[type];
  for (int32_t i = 0; i < shape->implementation_count; i++) {
    const Implementation *one = &shape->implementations[i];
    uint32_t first = (uint32_t)program->types->first_method[one->interface];
    if (method >= first && method - first < (uint32_t)one->function_count)
      return vm->methods[type][method] =
                 callable(vm, one->functions[method - first]);
  }
  tcs_stop(vm->heap, "%s has no such method", shape->name);
}

static void *new_list(TcsHeap *heap, const TcsType *type, const char *items,
                      uint32_t size) {
  int32_t count = (int32_t)(size / type->of->size);
  TcsList *list = tcs_list_space(heap, type, count);
  memcpy(list->items, items, size);
  list->count = count;
  return list;
}

static void *new_string(TcsHeap *heap, const char *pieces, uint32_t count) {
  TcsString *const *from = (TcsString *const *)(const void *)pieces;
  size_t whole = 0;
  for (uint32_t i = 0; i < count; i++)
    whole += (size_t)from[i]->count;
  TcsString *made = tcs_string_space(heap, whole);
  char *to = made->bytes;
  for (uint32_t i = 0; i < count; i++) {
    memcpy(to, from[i]->bytes, (size_t)from[i]->count);
    to += from[i]->count;
  }
  return made;
}

static void call_lambda(TcsHeap *heap, TcsFunc *func, void *into,
                        void *const *arguments);

// The call of the host comes back, and the stack stays as it is.
TCS_STOPS static void pause_here(Vm *vm) {
  vm->heap->paused = true;
  longjmp(vm->heap->entry->back, 1);
}

// ---- The loop

typedef struct Bytes12 {
  uint32_t of[3];
} Bytes12;
typedef struct Bytes16 {
  uint32_t of[4];
} Bytes16;
typedef struct Bytes8 {
  uint32_t of[2];
} Bytes8;

// A value of any size. Most of those that are not one of the usual ones lie
// between two and four times 8 bytes, and a call for them would take longer
// than the copy. All is read before anything is written.
static inline void copy_bytes(void *to, const void *from, uint32_t size) {
  if (TCS_LIKELY(size - 16 <= 16)) {
    Bytes16 first, last;
    memcpy(&first, from, 16);
    memcpy(&last, (const char *)from + size - 16, 16);
    memcpy(to, &first, 16);
    memcpy((char *)to + size - 16, &last, 16);
    return;
  }
  memmove(to, from, size);
}

#define AT(type, offset) (*(type *)(void *)(frame + (offset)))
#define A(type) AT(type, pc->a)
#define B(type) AT(type, pc->b)
#define C(type) AT(type, pc->c)

#ifdef VM_THREADED
#define CASE(name)                                                             \
  name:
#define GO goto * pc->op
#else
#define CASE(name) case name##_OPERATION:
#define GO goto next
#endif
#define NEXT                                                                   \
  do {                                                                         \
    pc++;                                                                      \
    GO;                                                                        \
  } while (0)

// Where the program stands, for whoever has to say it.
#define SAVE (vm->pc = pc, vm->frame = frame)

// A loop without a call comes by here, so that it can be interrupted.
#define JUMP_BY(offset)                                                        \
  do {                                                                         \
    if (TCS_UNLIKELY(atomic_read(&vm->is_interrupted))) {                      \
      SAVE;                                                                    \
      look_up(vm);                                                             \
    }                                                                          \
    pc += (int32_t)(offset);                                                   \
    GO;                                                                        \
  } while (0)

#define SIZED(OP)                                                              \
  OP(1, uint8_t)                                                               \
  OP(4, uint32_t)                                                              \
  OP(8, Bytes8)                                                                \
  OP(12, Bytes12)                                                              \
  OP(16, Bytes16)

#define BINARY(name, type, expression)                                         \
  CASE(name) {                                                                 \
    type a = B(type), b = C(type);                                             \
    A(type) = (expression);                                                    \
    NEXT;                                                                      \
  }
#define SHIFT(name, type, expression)                                          \
  CASE(name) {                                                                 \
    type a = B(type);                                                          \
    int32_t b = C(int32_t);                                                    \
    A(type) = (expression);                                                    \
    NEXT;                                                                      \
  }
#define UNARY(name, to, from, expression)                                      \
  CASE(name) {                                                                 \
    from a = B(from);                                                          \
    A(to) = (expression);                                                      \
    NEXT;                                                                      \
  }
#define DIVIDE(name, type, lowest, expression)                                 \
  CASE(name) {                                                                 \
    type a = B(type), b = C(type);                                             \
    if (TCS_UNLIKELY(b == 0 || (b == -1 && a == lowest))) {                    \
      SAVE;                                                                    \
      stop_divide(vm, b == 0);                                                 \
    }                                                                          \
    A(type) = (expression);                                                    \
    NEXT;                                                                      \
  }
#define CONSTANT(name, type, constant, expression)                             \
  CASE(name) {                                                                 \
    type a = B(type), b = (constant);                                          \
    A(type) = (expression);                                                    \
    NEXT;                                                                      \
  }
#define RELATION(name, type, relation)                                         \
  CASE(name) {                                                                 \
    A(bool) = B(type) relation C(type);                                        \
    NEXT;                                                                      \
  }                                                                            \
  CASE(JUMP_##name) {                                                          \
    if (A(type) relation B(type))                                              \
      JUMP_BY(pc->c);                                                          \
    NEXT;                                                                      \
  }
#define RELATIONS(kind, type)                                                  \
  RELATION(EQUAL_##kind, type, ==)                                             \
  RELATION(UNEQUAL_##kind, type, !=)                                           \
  RELATION(LESS_##kind, type, <)                                               \
  RELATION(LESS_OR_EQUAL_##kind, type, <=)
#define JUMP_IF(name, condition, offset)                                       \
  CASE(name) {                                                                 \
    if (condition)                                                             \
      JUMP_BY(offset);                                                         \
    NEXT;                                                                      \
  }

static inline float float_of(uint32_t bits) {
  float value;
  memcpy(&value, &bits, sizeof value);
  return value;
}

// Runs until the code `leave` of the Vm is reached. Without a Vm it says what
// `op` of a Code has to be.
static const void *run(Vm *vm, const Code *pc, char *frame, Operation which) {
#ifdef VM_THREADED
#pragma GCC diagnostic push
#pragma GCC diagnostic ignored "-Wpedantic"
  static const void *const labels[] = {
#define OP(name, form, traits) &&name,
      VM_OPS(OP)
#undef OP
  };
  if (!vm)
    return labels[which];
#else
  if (!vm)
    return NULL;
  (void)which;
#endif
  TcsHeap *heap = vm->heap;
  char *statics = heap->statics;
  const TcsType *types = vm->program->base.types;

#ifdef VM_THREADED
  GO;
#else
next:
  switch (pc->op) {
#endif

#define OP(n, type)                                                            \
  CASE(COPY_##n) {                                                             \
    type value = B(type); /* the two can overlap */                            \
    A(type) = value;                                                           \
    NEXT;                                                                      \
  }                                                                            \
  CASE(LOAD_STATIC_##n) {                                                      \
    A(type) = *(type *)(void *)(statics + pc->b);                              \
    NEXT;                                                                      \
  }                                                                            \
  CASE(STORE_STATIC_##n) {                                                     \
    *(type *)(void *)(statics + pc->b) = A(type);                              \
    NEXT;                                                                      \
  }                                                                            \
  CASE(LOAD_##n) {                                                             \
    A(type) = *(type *)(void *)(B(char *) + pc->c);                            \
    NEXT;                                                                      \
  }                                                                            \
  CASE(STORE_##n) {                                                            \
    *(type *)(void *)(A(char *) + pc->b) = C(type);                            \
    NEXT;                                                                      \
  }                                                                            \
  CASE(ITEM_##n) {                                                             \
    const TcsList *list = B(TcsList *);                                        \
    uint32_t at = C(uint32_t);                                                 \
    if (TCS_UNLIKELY(at >= (uint32_t)list->count))                             \
      goto outside;                                                            \
    A(type) = ((type *)list->items)[at];                                       \
    NEXT;                                                                      \
  }                                                                            \
  CASE(ITEM_PART_##n) {                                                        \
    const TcsList *list = B(TcsList *);                                        \
    uint32_t at = C(uint32_t);                                                 \
    if (TCS_UNLIKELY(at >= (uint32_t)list->count))                             \
      goto outside;                                                            \
    A(type) =                                                                  \
        *(type *)(void *)((char *)list->items +                                \
                          (size_t)at * (pc->d & 0xFFFF) + (pc->d >> 16));      \
    NEXT;                                                                      \
  }                                                                            \
  CASE(SET_ITEM_##n) {                                                         \
    const TcsList *list = A(TcsList *);                                        \
    uint32_t at = B(uint32_t);                                                 \
    if (TCS_UNLIKELY(at >= (uint32_t)list->count))                             \
      goto set_outside;                                                        \
    ((type *)list->items)[at] = C(type);                                       \
    NEXT;                                                                      \
  }                                                                            \
  CASE(ADD_ITEM_##n) {                                                         \
    TcsList *list = A(TcsList *);                                              \
    if (TCS_UNLIKELY(list->count == list->space)) {                            \
      SAVE;                                                                    \
      tcs_list_grow(heap, list, 1);                                            \
    }                                                                          \
    ((type *)list->items)[list->count++] = B(type);                            \
    NEXT;                                                                      \
  }                                                                            \
  CASE(RETURN_##n) {                                                           \
    const Frame *here = (const Frame *)(void *)frame;                          \
    type value = A(type);                                                      \
    pc = here->back;                                                           \
    frame = here->caller;                                                      \
    AT(type, pc[-1].a) = value;                                                \
    GO;                                                                        \
  }
  SIZED(OP)
#undef OP

  CASE(COPY_N) {
    copy_bytes(frame + pc->a, frame + pc->b, pc->d);
    NEXT;
  }
  CASE(LOAD_STATIC_N) {
    copy_bytes(frame + pc->a, statics + pc->b, pc->d);
    NEXT;
  }
  CASE(STORE_STATIC_N) {
    copy_bytes(statics + pc->b, frame + pc->a, pc->d);
    NEXT;
  }
  CASE(LOAD_N) {
    // The register for the object can be part of the one for what it holds.
    const char *from = B(char *) + pc->c;
    copy_bytes(frame + pc->a, from, pc->d);
    NEXT;
  }
  CASE(STORE_N) {
    copy_bytes(A(char *) + pc->b, frame + pc->c, pc->d);
    NEXT;
  }
  CASE(STORE_POINTER) {
    char *object = A(char *);
    *(void **)(void *)(object + pc->b) = C(void *);
    tcs_wrote(heap, object);
    NEXT;
  }
  CASE(STORE_POINTERS) {
    char *object = A(char *);
    copy_bytes(object + pc->b, frame + pc->c, pc->d);
    tcs_wrote(heap, object);
    NEXT;
  }
  CASE(STORE_INT) {
    *(uint32_t *)(void *)(A(char *) + pc->b) = pc->c;
    NEXT;
  }
  CASE(STORE_BYTE) {
    *(uint8_t *)(A(char *) + pc->b) = (uint8_t)pc->c;
    NEXT;
  }
  CASE(ITEM_N) {
    const TcsList *list = B(TcsList *);
    uint32_t at = C(uint32_t);
    if (TCS_UNLIKELY(at >= (uint32_t)list->count))
      goto outside;
    copy_bytes(frame + pc->a, (char *)list->items + (size_t)at * pc->d, pc->d);
    NEXT;
  }
  CASE(SET_ITEM_N) {
    const TcsList *list = A(TcsList *);
    uint32_t at = B(uint32_t);
    if (TCS_UNLIKELY(at >= (uint32_t)list->count))
      goto set_outside;
    copy_bytes((char *)list->items + (size_t)at * pc->d, frame + pc->c, pc->d);
    NEXT;
  }
  CASE(SET_ITEM_POINTER) {
    TcsList *list = A(TcsList *);
    uint32_t at = B(uint32_t);
    if (TCS_UNLIKELY(at >= (uint32_t)list->count))
      goto set_outside;
    ((void **)list->items)[at] = C(void *);
    tcs_wrote(heap, list);
    NEXT;
  }
  CASE(SET_ITEM_POINTERS) {
    TcsList *list = A(TcsList *);
    uint32_t at = B(uint32_t);
    if (TCS_UNLIKELY(at >= (uint32_t)list->count))
      goto set_outside;
    copy_bytes((char *)list->items + (size_t)at * pc->d, frame + pc->c, pc->d);
    tcs_wrote(heap, list);
    NEXT;
  }
  CASE(ADD_ITEM_N) {
    TcsList *list = A(TcsList *);
    if (TCS_UNLIKELY(list->count == list->space)) {
      SAVE;
      tcs_list_grow(heap, list, 1);
    }
    copy_bytes((char *)list->items + (size_t)list->count * pc->d, frame + pc->b,
               pc->d);
    list->count++;
    NEXT;
  }
  CASE(ADD_ITEM_POINTER) {
    TcsList *list = A(TcsList *);
    if (TCS_UNLIKELY(list->count == list->space)) {
      SAVE;
      tcs_list_grow(heap, list, 1);
    }
    ((void **)list->items)[list->count++] = B(void *);
    tcs_wrote(heap, list);
    NEXT;
  }
  CASE(ADD_ITEM_POINTERS) {
    TcsList *list = A(TcsList *);
    if (TCS_UNLIKELY(list->count == list->space)) {
      SAVE;
      tcs_list_grow(heap, list, 1);
    }
    copy_bytes((char *)list->items + (size_t)list->count * pc->d, frame + pc->b,
               pc->d);
    list->count++;
    tcs_wrote(heap, list);
    NEXT;
  }
  CASE(APPEND) {
    SAVE;
    tcs_list_append(heap, A(TcsList *), B(TcsList *));
    NEXT;
  }
  CASE(INSERT) {
    TcsList *list = A(TcsList *);
    int32_t at = B(int32_t);
    SAVE;
    if (TCS_UNLIKELY((uint32_t)at > (uint32_t)list->count))
      goto set_outside;
    memcpy(tcs_list_gap(heap, list, at), frame + pc->c, pc->d);
    tcs_wrote(heap, list);
    NEXT;
  }
  CASE(REMOVE) {
    TcsList *list = A(TcsList *);
    uint32_t at = B(uint32_t);
    if (TCS_UNLIKELY(at >= (uint32_t)list->count))
      goto set_outside;
    tcs_list_close(list, (int32_t)at);
    NEXT;
  }
  CASE(CLEAR) {
    A(TcsList *)->count = 0;
    NEXT;
  }

  CASE(INT) {
    A(uint32_t) = pc->b;
    NEXT;
  }
  CASE(BYTE) {
    A(uint8_t) = (uint8_t)pc->b;
    NEXT;
  }
  CASE(WIDE) {
    memcpy(frame + pc->a, &pc->c, 8);
    NEXT;
  }
  CASE(POINTER) {
    A(void *) = (void *)(uintptr_t)wide_of(pc);
    NEXT;
  }

  BINARY(ADD_INT, int32_t, tcs_add_int(a, b))
  BINARY(SUBTRACT_INT, int32_t, tcs_subtract_int(a, b))
  BINARY(MULTIPLY_INT, int32_t, tcs_multiply_int(a, b))
  DIVIDE(DIVIDE_INT, int32_t, INT32_MIN, a / b)
  DIVIDE(REMAINDER_INT, int32_t, INT32_MIN, a % b)
  BINARY(AND_INT, int32_t, a &b)
  BINARY(OR_INT, int32_t, a | b)
  BINARY(XOR_INT, int32_t, a ^ b)
  SHIFT(SHIFT_LEFT_INT, int32_t, tcs_shift_left_int(a, b))
  SHIFT(SHIFT_RIGHT_INT, int32_t, tcs_shift_right_int(a, b))
  SHIFT(SHIFT_RIGHT_UNSIGNED_INT, int32_t, tcs_shift_right_unsigned_int(a, b))
  UNARY(NEGATE_INT, int32_t, int32_t, tcs_negate_int(a))
  BINARY(ADD_LONG, int64_t, tcs_add_long(a, b))
  BINARY(SUBTRACT_LONG, int64_t, tcs_subtract_long(a, b))
  BINARY(MULTIPLY_LONG, int64_t, tcs_multiply_long(a, b))
  DIVIDE(DIVIDE_LONG, int64_t, INT64_MIN, a / b)
  DIVIDE(REMAINDER_LONG, int64_t, INT64_MIN, a % b)
  BINARY(AND_LONG, int64_t, a &b)
  BINARY(OR_LONG, int64_t, a | b)
  BINARY(XOR_LONG, int64_t, a ^ b)
  SHIFT(SHIFT_LEFT_LONG, int64_t, tcs_shift_left_long(a, b))
  SHIFT(SHIFT_RIGHT_LONG, int64_t, tcs_shift_right_long(a, b))
  SHIFT(SHIFT_RIGHT_UNSIGNED_LONG, int64_t, tcs_shift_right_unsigned_long(a, b))
  UNARY(NEGATE_LONG, int64_t, int64_t, tcs_negate_long(a))
  BINARY(ADD_FLOAT, float, a + b)
  BINARY(SUBTRACT_FLOAT, float, a - b)
  BINARY(MULTIPLY_FLOAT, float, a *b)
  BINARY(DIVIDE_FLOAT, float, a / b)
  BINARY(REMAINDER_FLOAT, float, fmodf(a, b))
  UNARY(NEGATE_FLOAT, float, float, -a)
  BINARY(ADD_DOUBLE, double, a + b)
  BINARY(SUBTRACT_DOUBLE, double, a - b)
  BINARY(MULTIPLY_DOUBLE, double, a *b)
  BINARY(DIVIDE_DOUBLE, double, a / b)
  BINARY(REMAINDER_DOUBLE, double, fmod(a, b))
  UNARY(NEGATE_DOUBLE, double, double, -a)

  CONSTANT(ADD_INT_K, int32_t, (int32_t)pc->c, tcs_add_int(a, b))
  CONSTANT(MULTIPLY_INT_K, int32_t, (int32_t)pc->c, tcs_multiply_int(a, b))
  CONSTANT(DIVIDE_INT_K, int32_t, (int32_t)pc->c, a / b)
  CONSTANT(REMAINDER_INT_K, int32_t, (int32_t)pc->c, a % b)
  CONSTANT(AND_INT_K, int32_t, (int32_t)pc->c, a &b)
  CONSTANT(SHIFT_LEFT_INT_K, int32_t, (int32_t)pc->c, tcs_shift_left_int(a, b))
  CONSTANT(SHIFT_RIGHT_INT_K, int32_t, (int32_t)pc->c,
           tcs_shift_right_int(a, b))
  CONSTANT(SHIFT_RIGHT_UNSIGNED_INT_K, int32_t, (int32_t)pc->c,
           tcs_shift_right_unsigned_int(a, b))
  CONSTANT(ADD_FLOAT_K, float, float_of(pc->c), a + b)
  CONSTANT(MULTIPLY_FLOAT_K, float, float_of(pc->c), a *b)

  UNARY(BYTE_TO_INT, int32_t, uint8_t, a)
  UNARY(INT_TO_LONG, int64_t, int32_t, a)
  UNARY(INT_TO_FLOAT, float, int32_t, (float)a)
  UNARY(INT_TO_DOUBLE, double, int32_t, a)
  UNARY(LONG_TO_FLOAT, float, int64_t, (float)a)
  UNARY(LONG_TO_DOUBLE, double, int64_t, (double)a)
  UNARY(FLOAT_TO_BYTE, uint8_t, float, tcs_float_to_byte(a))
  UNARY(FLOAT_TO_INT, int32_t, float, tcs_float_to_int(a))
  UNARY(FLOAT_TO_LONG, int64_t, float, tcs_float_to_long(a))
  UNARY(FLOAT_TO_DOUBLE, double, float, a)
  UNARY(DOUBLE_TO_BYTE, uint8_t, double, tcs_double_to_byte(a))
  UNARY(DOUBLE_TO_INT, int32_t, double, tcs_double_to_int(a))
  UNARY(DOUBLE_TO_LONG, int64_t, double, tcs_double_to_long(a))
  UNARY(DOUBLE_TO_FLOAT, float, double, (float)a)

  RELATIONS(INT, int32_t)
  RELATIONS(LONG, int64_t)
  RELATIONS(FLOAT, float)
  RELATIONS(DOUBLE, double)
  JUMP_IF(JUMP_NOT_LESS_FLOAT, !(A(float) < B(float)), pc->c)
  JUMP_IF(JUMP_NOT_LESS_OR_EQUAL_FLOAT, !(A(float) <= B(float)), pc->c)
  JUMP_IF(JUMP_NOT_LESS_DOUBLE, !(A(double) < B(double)), pc->c)
  JUMP_IF(JUMP_NOT_LESS_OR_EQUAL_DOUBLE, !(A(double) <= B(double)), pc->c)
  UNARY(EQUAL_INT_K, bool, uint32_t, a == pc->c)
  UNARY(UNEQUAL_INT_K, bool, uint32_t, a != pc->c)
  JUMP_IF(JUMP_EQUAL_INT_K, A(uint32_t) == pc->b, pc->c)
  JUMP_IF(JUMP_UNEQUAL_INT_K, A(uint32_t) != pc->b, pc->c)
  JUMP_IF(JUMP_LESS_INT_K, A(int32_t) < (int32_t)pc->b, pc->c)
  JUMP_IF(JUMP_LESS_OR_EQUAL_INT_K, A(int32_t) <= (int32_t)pc->b, pc->c)
  JUMP_IF(JUMP_GREATER_INT_K, A(int32_t) > (int32_t)pc->b, pc->c)
  JUMP_IF(JUMP_GREATER_OR_EQUAL_INT_K, A(int32_t) >= (int32_t)pc->b, pc->c)
  JUMP_IF(JUMP_LESS_COUNT, A(int32_t) < B(TcsList *)->count, pc->c)
  CASE(EQUAL_BYTE) {
    A(bool) = B(uint8_t) == C(uint8_t);
    NEXT;
  }
  CASE(EQUAL_POINTER) {
    A(bool) = B(void *) == C(void *);
    NEXT;
  }
  CASE(EQUAL_STRING) {
    A(bool) = tcs_same_string(B(TcsString *), C(TcsString *));
    NEXT;
  }
  UNARY(IS_NULL, bool, const void *, a == NULL)
  UNARY(IS_THERE, bool, const void *, a != NULL)
  UNARY(NOT, bool, bool, !a)

  CASE(NEW_BOX) {
    SAVE;
    void *box = tcs_take(heap, &types[pc->c], pc->d);
    memcpy(box, frame + pc->b, pc->d);
    A(void *) = box;
    NEXT;
  }
  CASE(NEW_OBJECT) {
    SAVE;
    A(void *) = tcs_take(heap, &types[pc->b], pc->c);
    NEXT;
  }
  CASE(NEW_LIST) {
    SAVE;
    if (pc->d)
      A(void *) = new_list(heap, &types[pc->c], frame + pc->b, pc->d);
    else
      A(void *) = tcs_new_list(heap, &types[pc->c], 0);
    NEXT;
  }
  CASE(NEW_FILLED) {
    SAVE;
    A(void *) = tcs_list_filled(heap, &types[pc->d], frame + pc->c, B(int32_t));
    NEXT;
  }
  CASE(NEW_STRING) {
    SAVE;
    A(void *) = new_string(heap, frame + pc->b, pc->c);
    NEXT;
  }
  CASE(NEW_FUNC) {
    Lambda *lambda = &B(Lambda);
    lambda->function = (const Function *)(uintptr_t)wide_of(pc);
    lambda->head.call = call_lambda;
    lambda->head.result_size = lambda->function->result_size;
    A(void *) = lambda;
    NEXT;
  }
  CASE(CHECK_CASE) {
    if (TCS_UNLIKELY(A(uint32_t) != pc->b)) {
      SAVE;
      stop_case(vm);
    }
    NEXT;
  }
  CASE(CHECK_THERE) {
    if (TCS_UNLIKELY(!A(void *))) {
      SAVE;
      stop_case(vm);
    }
    NEXT;
  }

#define CALL_IT(put_more)                                                      \
  do {                                                                         \
    char *new_frame = frame + pc->b;                                           \
    if (TCS_UNLIKELY(new_frame + function->need >                              \
                     atomic_read_pointer(&vm->limit))) {                       \
      SAVE;                                                                    \
      look_up_for(vm, new_frame + function->need);                             \
    }                                                                          \
    put_more;                                                                  \
    Frame *head = (Frame *)(void *)new_frame;                                  \
    head->back = pc + 1;                                                       \
    head->caller = frame;                                                      \
    frame = new_frame;                                                         \
    pc = function->code;                                                       \
    GO;                                                                        \
  } while (0)
  CASE(CALL_FUNCTION) {
    const Function *function = (const Function *)(uintptr_t)wide_of(pc);
    CALL_IT((void)0);
  }
  CASE(CALL_INTERFACE) {
    const void *object =
        *(void **)(void *)(frame + pc->b + (uint32_t)sizeof(Frame));
    size_t type = (size_t)(tcs_type_of(object) - types);
    const Function *function = vm->methods[type][pc->c];
    if (TCS_UNLIKELY(!function)) {
      SAVE;
      function = find_method(vm, type, pc->c);
    }
    CALL_IT((void)0);
  }
  CASE(CALL_FUNC) {
    const Lambda *lambda = C(const Lambda *);
    const Function *function = lambda->function;
    CALL_IT(if (function->keep_size)
                memcpy(new_frame + function->keep_at,
                       (const char *)lambda + KEEPS, function->keep_size));
  }
  CASE(CALL_EXTERNAL) {
    const Called *called = &vm->program->called[pc->d];
    void **arguments = &B(void *);
    uint32_t count = pc->c;
    for (uint32_t i = 0; i < count; i++)
      arguments[i] = frame + pc[1 + i].a;
    SAVE;
    char *top = vm->top;
    vm->top = (char *)(arguments + count);
    called->call(heap, pc->a ? frame + pc->a : NULL, arguments, &called->types);
    vm->top = top;
    if (TCS_UNLIKELY(heap->stopping))
      tcs_stop_on(heap);
    pc += 1 + count;
    GO;
  }

  CASE(JUMP) { JUMP_BY(pc->a); }
  JUMP_IF(JUMP_TRUE, A(bool), pc->b)
  JUMP_IF(JUMP_FALSE, !A(bool), pc->b)
  JUMP_IF(JUMP_NULL, !A(void *), pc->b)
  JUMP_IF(JUMP_THERE, A(void *) != NULL, pc->b)
  CASE(SWITCH) {
    uint32_t at = A(uint32_t) - pc->b;
    if (at >= pc->c)
      JUMP_BY(pc->d);
    pc += 1 + at;
    JUMP_BY(pc->a);
  }
  CASE(RETURN_NONE) {
    const Frame *here = (const Frame *)(void *)frame;
    pc = here->back;
    frame = here->caller;
    GO;
  }
  CASE(RETURN_N) {
    const Frame *here = (const Frame *)(void *)frame;
    const char *from = frame + pc->a;
    uint32_t size = pc->d;
    pc = here->back;
    frame = here->caller;
    copy_bytes(frame + pc[-1].a, from, size);
    GO;
  }
  CASE(STOP) {
    SAVE;
    tcs_stop(heap, "%s", A(TcsString *)->bytes);
  }
  CASE(LEAVE) { return NULL; }
  CASE(WRITE) {
    SAVE;
    Function *function = (Function *)(uintptr_t)wide_of(pc);
    write_now(vm, function, frame);
    pc = function->code;
    GO;
  }

  CASE(MARK) {
    Mark *mark = (Mark *)(uintptr_t)wide_of(pc);
    if (TCS_UNLIKELY(atomic_read(&vm->cares))) {
      SAVE;
      if (vm_meet(vm, mark, pc->b))
        pause_here(vm);
    } else {
      vm->mark = mark;
      mark->flags |= RAN;
    }
    NEXT;
  }
  CASE(MARK_AGAIN) {
    Mark *mark = (Mark *)(uintptr_t)wide_of(pc);
    if (TCS_UNLIKELY(atomic_read(&vm->cares))) {
      SAVE;
      vm_meet_again(vm, mark, pc->b);
    } else {
      vm->mark = mark;
    }
    NEXT;
  }
  CASE(VALUE) {
    if (vm->watches & TCS_LINES && !vm->skips) {
      Site *site = (Site *)(uintptr_t)wide_of(pc);
      copy_bytes(site->value, frame + pc->b, site->type->size);
      site->has_value = 1;
    }
    NEXT;
  }
  CASE(ZERO_FRAME) {
    memset(frame + pc->a, 0, pc->b);
    NEXT;
  }
  CASE(ZERO_OBJECT) {
    memset(A(void *), 0, pc->b);
    NEXT;
  }

  CASE(ITEM_PART_N)
  CASE(OWNER)
  CASE(TARGET)
  CASE(ARGUMENT)
  CASE(BEGIN)
  CASE(LABEL)
  CASE(GONE) { abort(); }
#ifndef VM_THREADED
default:
  abort();
}
#endif

outside: SAVE;
stop_outside(vm, C(int32_t), B(TcsList *)->count);
set_outside: SAVE;
stop_outside(vm, B(int32_t), A(TcsList *)->count);
#ifdef VM_THREADED
#pragma GCC diagnostic pop
#endif
}

void set_op(Code *code, Operation op) {
#ifdef VM_THREADED
  // Operations that do the same can have one label. OWNER does nothing, and has
  // to be told from the others that do nothing.
  static const char owner;
  code->op = op == OWNER_OPERATION ? &owner : run(NULL, NULL, NULL, op);
#else
    code->op = (uint32_t)op;
#endif
}

bool is_op(const Code *code, Operation op) {
  Code other;
  set_op(&other, op);
  return code->op == other.op;
}

// ---- Calls from C

// Where the frame of the function will be. In front of it stands one that says
// where the program was, and has room for the result.
static char *call_from_c(Vm *vm, Function *function) {
  if (!vm->heap->entry->outer) {
    atomic_write_pointer(&vm->limit, vm->stack_end);
    atomic_take(&vm->is_interrupted);
    if (vm->is_watching)
      vm_begins(vm);
  }
  char *outer = vm->top;
  size_t size = sizeof(Frame) + ((function->result_size + 7) & ~7u);
  if (vm->depth >= MOST_DEEP || size > (size_t)(vm->stack_end - outer))
    tcs_stop(vm->heap, "the calls are nested too deep");
  if (!function->written)
    write_now(vm, function, outer + size);
  else if (size + function->need > (size_t)(vm->stack_end - outer))
    tcs_stop(vm->heap, "the calls are nested too deep");
  *(Frame *)(void *)outer = (Frame){vm->pc, vm->frame};
  *(Frame *)(void *)(outer + size) = (Frame){&vm->leave[1], outer};
  return outer + size;
}

static void run_from_c(Vm *vm, const Function *function, char *frame,
                       void *into) {
  char *outer = ((Frame *)(void *)frame)->caller;
  vm->depth++;
  run(vm, function->code, frame, LEAVE_OPERATION);
  vm->depth--;
  if (into && function->result_size)
    memcpy(into, outer + sizeof(Frame), function->result_size);
  vm->pc = ((Frame *)(void *)outer)->back;
  vm->frame = ((Frame *)(void *)outer)->caller;
  vm->top = outer;
}

// All parameters but those that a lambda keeps.
static void put_arguments(const Vm *vm, const Function *function, char *frame,
                          void *const *arguments) {
  const Routine *routine = vm->program->routines[function->number];
  for (int32_t i = function->keeps; i < routine->parameter_count; i++)
    memcpy(frame + function->offsets[i], arguments[i - function->keeps],
           vm->program->base.types[routine->types[i]].size);
}

void vm_call(TcsHeap *heap, int32_t number, void *into,
             void *const *arguments) {
  Vm *vm = vm_of(heap);
  Function *function = callable(vm, number);
  char *frame = call_from_c(vm, function);
  put_arguments(vm, function, frame, arguments);
  run_from_c(vm, function, frame, into);
}

static void call_lambda(TcsHeap *heap, TcsFunc *func, void *into,
                        void *const *arguments) {
  Vm *vm = vm_of(heap);
  const Lambda *lambda = (const Lambda *)(const void *)func;
  Function *function = function_at(vm, lambda->function->number);
  char *frame = call_from_c(vm, function);
  put_arguments(vm, function, frame, arguments);
  if (function->keep_size)
    memcpy(frame + function->keep_at, (const char *)lambda + KEEPS,
           function->keep_size);
  run_from_c(vm, function, frame, into);
}

void vm_start(TcsHeap *heap) {
  const Program *program = vm_of(heap)->program;
  Checker checker;
  char why[WHY] = "out of memory";
  bool is_good = vm_begin_check(&checker, program);
  for (int32_t i = 0; is_good && i < program->order_count; i++) {
    int32_t number = program->static_order[i];
    const Static *one = program->statics[number];
    is_good = vm_check(&checker, one->initial, one->name, why);
    checker.has_value[number] = true;
  }
  if (is_good)
    vm_keep_makers(vm_of(heap), &checker, true);
  vm_end_check(&checker);
  if (!is_good)
    tcs_stop(heap, "%s", why);
  for (int32_t i = 0; i < program->order_count; i++) {
    int32_t number = program->static_order[i];
    vm_call(heap, program->statics[number]->initial,
            heap->statics + program->base.statics[number].offset, NULL);
  }
}

static void go_on(TcsHeap *heap, void *context, void *into,
                  void *const *arguments) {
  (void)context;
  (void)into;
  (void)arguments;
  Vm *vm = vm_of(heap);
  run(vm, vm->pc + 1, vm->frame, LEAVE_OPERATION);
  vm->depth = 0;
  vm->pc = NULL;
  vm->frame = NULL;
  vm->top = vm->stack;
}

bool tcs_vm_go_on(TcsHeap *heap, TcsStep step) {
  Vm *vm = vm_of(heap);
  if (!heap->paused)
    return false;
  heap->paused = false;
  if (step != TCS_GO)
    vm_step(vm, step == TCS_INTO   ? vm->stack_end
                : step == TCS_OVER ? vm->frame
                                   : vm->frame - 1);
  return tcs_enter(heap, go_on, NULL, NULL, NULL);
}

// ---- Who called whom

TcsPlace vm_place(const Program *program, const Spot *spot) {
  const Home *home = &program->homes[spot->function];
  if (home->file < 0)
    return (TcsPlace){.path = ""};
  const File *file = program->files[home->file];
  int32_t start = home->start + spot->start;
  int32_t low = 0, high = file->line_count;
  while (high - low > 1) {
    int32_t middle = low + (high - low) / 2;
    if (file->lines[middle] <= start)
      low = middle;
    else
      high = middle;
  }
  int32_t first = file->line_count ? file->lines[low] : 0;
  return (TcsPlace){.path = file->path,
                    .start = start,
                    .end = home->start + spot->end,
                    .line = low + 1,
                    .column = start - first + 1};
}

Callers vm_first_caller(const Vm *vm) {
  return (Callers){.vm = vm, .pc = vm->pc, .frame = vm->frame, .spot = -1};
}

// The number of the Spot that the code is at.
static int32_t spot_at(Callers *it, const Code *pc) {
  // A function without code is not under way yet.
  if (!pc || is_op(pc, WRITE_OPERATION))
    return -1;
  const Code *owner = pc;
  while (!is_op(owner, OWNER_OPERATION))
    owner++;
  it->written = ((const Function *)(uintptr_t)wide_of(owner))->written;
  return it->written->spot_of[pc - it->written->code];
}

bool vm_next_caller(Callers *it, const Spot **spot, char **frame) {
  while (it->spot < 0) {
    if (!it->frame)
      return false;
    it->own = it->frame;
    it->spot = spot_at(it, it->pc);
    const Frame *here = (const Frame *)(const void *)it->frame;
    it->pc = here->back;
    it->frame = here->caller;
    // A call from C stands in between: its frame says where the program was,
    // and that is not behind a call.
    if (it->pc == &it->vm->leave[1]) {
      const Frame *outer = (const Frame *)(const void *)it->frame;
      it->pc = outer->back;
      it->frame = outer->caller;
    } else {
      it->pc--;
    }
  }
  *spot = &it->written->spots[it->spot];
  it->spot = (*spot)->caller;
  *frame = it->spot < 0 ? it->own : NULL;
  return true;
}

void vm_callers(TcsHeap *heap, TcsStop *stop) {
  Vm *vm = vm_of(heap);
  int32_t count = 0;
  Callers all = vm_first_caller(vm);
  const Spot *spot;
  char *frame;
  while (vm_next_caller(&all, &spot, &frame)) {
    if (count == vm->caller_space) {
      int32_t space = count * 2 + 16;
      TcsCaller *callers =
          realloc(vm->callers, (size_t)space * sizeof(TcsCaller));
      if (!callers)
        break;
      vm->callers = callers;
      vm->caller_space = space;
    }
    vm->callers[count++] =
        (TcsCaller){vm->program->routines[spot->function]->name,
                    vm_place(vm->program, spot)};
  }
  stop->callers = vm->callers;
  stop->caller_count = count;
}

// ---- What the VM has for one heap

bool vm_attach(TcsHeap *heap) {
  Vm *vm = calloc(1, sizeof *vm);
  if (!vm)
    return false;
  vm->heap = heap;
  heap->runner = vm;
  vm->stack = malloc(STACK);
  if (!vm->stack || !vm_run_program(vm, program_of(heap->program))) {
    vm_detach(heap);
    return false;
  }
  vm->stack_end = vm->limit = vm->stack + STACK;
  vm->top = vm->stack;
  for (int i = 0; i < 2; i++) {
    set_op(&vm->leave[i], LEAVE_OPERATION);
    vm->leave[i].a = sizeof(Frame);
  }
  return true;
}

void vm_detach(TcsHeap *heap) {
  Vm *vm = vm_of(heap);
  if (!vm)
    return;
  vm_end_watch(vm);
  vm_end_code(vm);
  arena_free(&vm->note_arena);
  free(vm->callers);
  free(vm->stack);
  free(vm);
  heap->runner = NULL;
}

// The call of the host is over. A stop has left the frames as they were.
static void vm_ended(TcsHeap *heap) {
  Vm *vm = vm_of(heap);
  if (!vm)
    return;
  vm->top = vm->stack;
  vm->pc = NULL;
  vm->frame = NULL;
  vm->depth = 0;
  vm_ends(vm);
}

void vm_set_program(TcsProgram *program) {
  program->start = vm_start;
  program->call = vm_call;
  program->callers = vm_callers;
  program->local = vm_local;
  program->ended = vm_ended;
  program->attach = vm_attach;
  program->detach = vm_detach;
}
