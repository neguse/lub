// The instructions of a function, checked, and turned into Code when it is
// called for the first time.
//
// First each instruction becomes a few steps, which are operations of vm_ops.h
// with more room for what is said about them. A small function is written into
// the ones that call it: its frame begins where that of a call would begin, so
// nothing in it has to be moved. Then values that are only copied from one
// place to another are read where they came from (forwards), and made where
// they go to (backwards), and what nobody reads is left out. What remains
// becomes Code.
//
// A function is looked at a second time by its instructions alone, to see that
// every register is set on every way before it is read.
#include "vm.h"

#include "utf8/tcs_utf8.h"

#include <stdlib.h>

enum {
  MOST_FRAME = 1 << 24,  // bytes
  MOST_BITS = 1 << 28,   // that the walks over a function may need
  MOST_JOINED = 4096,    // bytes of a frame for which the steps are joined
  MOST_INLINE = 40,      // steps of a function that is written into others
  MOST_READ = 160,       // instructions of a function that may become so few
  MOST_STEPS = 6000,     // of a function that others are written into
  MOST_DEEP = 6,         // functions written into functions
  MOST_VALUES = 1 << 24, // bytes of the values of its Sites
  FACTS = 24,
  LOOK_BACK = 60
};

typedef struct Step {
  uint16_t op;
  bool has_pointers; // of what is stored
  bool is_kept;      // a copy to where a Func looks for it later
  bool knows; // on the way of the jump, the 4 bytes at `about` are `known`
  int32_t spot;
  uint32_t a, b, c, d;
  uint32_t size;  // the n of the form
  uint32_t part;  // of an ITEM_PART: which byte of the item
  uint32_t taken; // of a CALL: how far the parameters go in the new frame
  int32_t to;     // the label of a jump; of a LABEL its own
  uint32_t about;
  int32_t known;
  uint64_t wide; // of WIDE, POINTER, NEW_FUNC and CALL_FUNCTION
} Step;

typedef struct Label {
  int32_t uses;
  int32_t at;               // the number of its Code
  int32_t live;             // the number of its row in Writer.live
  bool is_loop;             // somebody behind it jumps there
  int32_t fact, fact_count; // what holds at the only jump that comes here, in
                            // Writer.carried
} Label;

// What stands in a stretch of the frame: the same as in another one, or a
// constant.
typedef enum FactKind { SAME, CONSTANT, THERE } FactKind;
typedef struct Fact {
  FactKind kind;
  uint32_t at, size;
  uint32_t from;
  uint64_t value;
} Fact;

// What is written into others. Without steps it is not: the function is too
// large, or it is none.
typedef struct Body {
  Step *steps;
  int32_t step_count, label_count;
  uint32_t extent;
  int32_t depth; // of functions that were written into it
  Spot *spots;
  int32_t spot_count;
  int32_t *others; // as in Written
  int32_t inside_count, other_count;
} Body;

// Stands for the body of a function while that is being made.
static Body being_made;

// What an instruction does with registers, for the check.
typedef struct Use {
  int32_t into; // -1 for none
  int32_t read, read_count;
  int32_t object, field; // of a StoreFieldOp into an object that is being made;
                         // object is -1 otherwise
  bool makes;            // a NewObjectOp
  bool returns;
} Use;

// One for each depth of functions that are written into others. Its arrays stay
// from one function to the next.
typedef struct Writer {
  Reader reader;
  Vm *vm;
  const Program *program;
  const TcsType *types;
  struct Writer *inner;
  int32_t level;
  bool joins; // whether steps may be joined and functions written into this one
  bool is_maker;

  Function *function;
  const Routine *routine;
  Instruction *instructions;
  int32_t instruction_space;
  Numbers lists;
  Step *steps;
  int32_t step_count, step_space;
  Label *labels;
  int32_t label_count, label_space;
  uint32_t out; // where the frame of a call begins
  int32_t spot;
  Spot *spots;
  int32_t spot_count, spot_space;
  int32_t *moved; // for each Spot of a function that is written into this one
                  // what it became, or -1
  int32_t moved_space;
  int32_t *inside, *others; // together those of Written
  int32_t inside_count, inside_space, other_count, other_space;
  int32_t depth;
  uint32_t extent;

  Fact facts[FACTS];
  int32_t fact_count;
  Fact *carried;
  int32_t carried_count, carried_space;
  uint64_t *live;
  int32_t live_space;

  Use *uses, *use; // of all instructions, and of the one that is written
  int32_t use_space;
  int32_t *reads;
  int32_t read_count, read_space;
  int32_t *edges; // two for each instruction: -1 for the next one, -2 for none,
                  // or -3 - n for a list
  int32_t edge_space;
  int32_t *targets; // of the switches: a count and the targets
  int32_t target_count, target_space;
  int32_t *made; // for each register the first bit for its fields, or -1
  int32_t made_space, bit_count;
  int32_t *blocks; // the number of the block that each instruction is in
  int32_t block_space;
  uint64_t *bits; // what is set at the start of each block
  int32_t bit_space;

  Code *code;
  int32_t *spot_of;
  int32_t code_count, code_space, spot_of_space;

  bool is_watched;
  bool *is_again; // of its instructions: something behind it jumps there
  int32_t again_space;
  int32_t *names; // where the name of each register stands in `text`
  int32_t name_space;
  char *text;
  int32_t text_count, text_space;
  int32_t *marks; // the Spot of each
  int32_t mark_count, mark_space;
  Site *sites;
  int32_t *site_names; // where the name of each stands in `text`
  int32_t site_count, site_space, site_name_space;
  uint32_t values_size;
  int32_t mark;  // of the statement
  uint32_t self; // where `this` is in the frame, or 0
} Writer;

static const struct {
  char form[9];
  uint8_t traits;
} operations[OPERATIONS] = {
#define OP(name, form, traits) {form, traits},
    VM_OPS(OP)
#undef OP
};

// ---- Frames

static uint32_t aligned(uint32_t at, uint32_t align) {
  return (at + align - 1) & ~(align - 1);
}

static const TcsType *type_at(const Writer *w, int32_t number) {
  return &w->types[number];
}

// Behind the registers up to `at`. Beyond MOST_FRAME it only says that.
static uint64_t put(const Writer *w, const Routine *routine, uint32_t *offsets,
                    int32_t number, uint64_t at) {
  if (at > MOST_FRAME)
    return at;
  const TcsType *type = type_at(w, routine->types[number]);
  offsets[number] = aligned((uint32_t)at, type->align < 4 ? 4 : type->align);
  return (uint64_t)offsets[number] + type->size;
}

// The parameters first, so that a caller knows where they are, whoever is
// called. What a lambda keeps stands behind those of its own.
static bool lay_out(const Writer *w, Function *function, uint32_t *offsets,
                    int32_t keeps) {
  const Routine *routine = w->program->routines[function->number];
  uint64_t at = sizeof(Frame);
  for (int32_t i = keeps; i < routine->parameter_count; i++)
    at = put(w, routine, offsets, i, at);
  uint64_t taken = at, keep_at = aligned((uint32_t)at, 8);
  if (keeps)
    at = keep_at;
  for (int32_t i = 0; i < keeps; i++)
    at = put(w, routine, offsets, i, at);
  uint64_t keep_size = keeps ? at - keep_at : 0;
  uint64_t kept_to = at;
  for (int32_t i = routine->parameter_count; i < routine->register_count; i++)
    at = put(w, routine, offsets, i, at);
  if (at > MOST_FRAME)
    return false;
  function->taken = (uint32_t)taken;
  function->keep_at = (uint32_t)keep_at;
  function->keep_size = (uint32_t)keep_size;
  // What a caller puts there has to fit in before there is any code.
  function->need = aligned((uint32_t)kept_to, 8);
  function->frame_size = aligned((uint32_t)at, 8);
  function->result_size =
      routine->result == TCS_NONE ? 0 : type_at(w, routine->result)->size;
  return true;
}

// The function, when it keeps so many values everywhere.
static Function *laid_out(Writer *w, int32_t number, int32_t keeps) {
  const Program *program = w->program;
  if (number < 0 || number >= program->routine_count ||
      !program->routines[number]->name[0])
    bad(&w->reader, "there is no function %d", number);
  Function *function = function_at(w->vm, number);
  const Routine *routine = program->routines[number];
  if (function->keeps == keeps && function->offsets)
    return function;
  if ((function->keeps >= 0 && function->keeps != keeps) || keeps < 0 ||
      keeps > routine->parameter_count)
    bad(&w->reader, "%s keeps other values in one place than in another",
        routine->name);
  uint32_t *offsets =
      malloc(((size_t)routine->register_count + 1) * sizeof(uint32_t));
  if (!offsets)
    bad(&w->reader, "out of memory");
  if (!lay_out(w, function, offsets, keeps)) {
    free(offsets);
    bad(&w->reader, "%s needs too much memory for its registers",
        routine->name);
  }
  free(function->offsets);
  function->offsets = offsets;
  function->keeps = keeps;
  return function;
}

// ---- Steps

static Step *step(Writer *w, Operation op) {
  if (w->step_count == w->step_space)
    w->steps = grown(&w->reader, w->steps, &w->step_space,
                     (int64_t)w->step_count + 1, sizeof(Step));
  Step *it = &w->steps[w->step_count++];
  *it = (Step){.op = (uint16_t)op, .spot = w->spot, .to = -1};
  return it;
}

static int32_t new_labels(Writer *w, int32_t count) {
  int64_t need = (int64_t)w->label_count + count;
  w->labels =
      grown(&w->reader, w->labels, &w->label_space, need, sizeof(Label));
  int32_t first = w->label_count;
  memset(w->labels + first, 0, (size_t)count * sizeof(Label));
  w->label_count += count;
  return first;
}

static void copy(Writer *w, uint32_t into, uint32_t from, uint32_t size) {
  Step *it = step(w, COPY_N_OPERATION);
  it->a = into;
  it->b = from;
  it->size = size;
}

static void set_int(Writer *w, uint32_t into, int32_t value) {
  Step *it = step(w, INT_OPERATION);
  it->a = into;
  it->b = (uint32_t)value;
}

static void begin(Writer *w, uint32_t into, uint32_t size) {
  Step *it = step(w, BEGIN_OPERATION);
  it->a = into;
  it->size = size;
}

static Step *simple(Writer *w, Operation op, uint32_t a, uint32_t b,
                    uint32_t c) {
  Step *it = step(w, op);
  it->a = a;
  it->b = b;
  it->c = c;
  return it;
}

static void label(Writer *w, int32_t number) {
  step(w, LABEL_OPERATION)->to = number;
}

static Step *jump(Writer *w, Operation op, uint32_t a, uint32_t b, int32_t to) {
  Step *it = simple(w, op, a, b, 0);
  it->to = to;
  return it;
}

// ---- Registers and types of an instruction

static int32_t number_of(const Writer *w, const TcsType *type) {
  return (int32_t)(type - w->types);
}

static const Shape *shape_of(const Writer *w, const TcsType *type) {
  return w->program->shapes[type - w->types];
}

static const TcsType *any(Writer *w, int32_t number) {
  if (number < 0 || number >= w->routine->register_count)
    bad(&w->reader, "%s has no register %d", w->routine->name, number);
  return type_at(w, w->routine->types[number]);
}

static uint32_t place(const Writer *w, int32_t number) {
  return w->function->offsets[number];
}

static const int32_t *list_of(const Writer *w, const Instruction *it) {
  return w->lists.all + it->list;
}

static void wrong(Writer *w, const TcsType *type, const char *what) {
  bad(&w->reader, "%s has a %s where %s has to be", w->routine->name,
      type->name, what);
}

static uint32_t of_type(Writer *w, int32_t number, const TcsType *type) {
  const TcsType *it = any(w, number);
  if (it != type)
    wrong(w, it, type->name);
  return place(w, number);
}

static uint32_t of_plain(Writer *w, int32_t number, TcsKind kind) {
  return of_type(w, number, type_at(w, (int32_t)kind));
}

static const TcsType *of_kind(Writer *w, int32_t number, TcsKind kind,
                              const char *what) {
  const TcsType *type = any(w, number);
  if (type->kind != kind)
    wrong(w, type, what);
  return type;
}

static void reads(Writer *w, Use *use, int32_t number) {
  if (w->read_count == w->read_space)
    w->reads = grown(&w->reader, w->reads, &w->read_space,
                     (int64_t)w->read_count + 1, sizeof(int32_t));
  w->reads[w->read_count++] = number;
  use->read_count++;
}

static uint32_t read_type_of(Writer *w, int32_t number, const TcsType *type) {
  uint32_t at = of_type(w, number, type);
  reads(w, w->use, number);
  return at;
}

static uint32_t read_plain(Writer *w, int32_t number, TcsKind kind) {
  return read_type_of(w, number, type_at(w, (int32_t)kind));
}

static const TcsMember *member(Writer *w, const TcsType *type, int32_t number) {
  if (number < 0 || number >= type->member_count)
    bad(&w->reader, "%s has no part %d", type->name, number);
  return &type->members[number];
}

// The place that the field `number` of the object in a register has in its
// type.
static int32_t field_of(Writer *w, int32_t object, int32_t number) {
  const Shape *shape = w->program->shapes[w->routine->types[object]];
  if (number < 0 || number >= shape->part_count ||
      shape->parts[number].member < 0)
    bad(&w->reader, "%s has no field %d", shape->name, number);
  return shape->parts[number].member;
}

static TcsKind kind_of_number(Writer *w, int32_t number) {
  static const TcsKind kinds[] = {TCS_BYTE, TCS_INT, TCS_LONG, TCS_FLOAT,
                                  TCS_DOUBLE};
  if (number < 0 || number > 4)
    bad(&w->reader, "there is no kind of number %d", number);
  return kinds[number];
}

// ---- Instructions to steps

static int32_t to_instruction(Writer *w, int32_t to) {
  if (to < 0 || to >= w->routine->instruction_count)
    bad(&w->reader, "%s jumps to %d, which is outside of it", w->routine->name,
        to);
  return to; // the first labels are those of the instructions
}

static uint32_t hash_of(const char *text, int32_t count) {
  uint32_t hash = 2166136261u;
  for (int32_t i = 0; i < count; i++)
    hash = (hash ^ (uint8_t)text[i]) * 16777619u;
  return hash;
}

// Where the text stands in the table, or where it would.
static TcsString **text_at(TcsString **texts, uint32_t space, const char *text,
                           int32_t count) {
  uint32_t at = hash_of(text, count) & (space - 1);
  while (texts[at] && (texts[at]->count != count ||
                       memcmp(texts[at]->bytes, text, (size_t)count) != 0))
    at = (at + 1) & (space - 1);
  return &texts[at];
}

static const TcsString *text_of(Writer *w, const char *text, int32_t count) {
  Vm *vm = w->vm;
  if (vm->text_count * 2 >= vm->text_space) {
    uint32_t space = vm->text_space ? vm->text_space * 2 : 256;
    TcsString **texts = calloc(space, sizeof(TcsString *));
    if (!texts)
      bad(&w->reader, "out of memory");
    for (uint32_t i = 0; i < vm->text_space; i++)
      if (vm->texts[i])
        *text_at(texts, space, vm->texts[i]->bytes, vm->texts[i]->count) =
            vm->texts[i];
    free(vm->texts);
    vm->texts = texts;
    vm->text_space = space;
  }
  TcsString **known = text_at(vm->texts, vm->text_space, text, count);
  if (*known)
    return *known;
  if (!tcs_utf8_is_valid((const unsigned char *)text, (size_t)count))
    bad(&w->reader, "%s has a text that is not UTF-8", w->routine->name);
  TcsBlock *block =
      arena_take(&vm->text_arena,
                 sizeof(TcsBlock) + sizeof(TcsString) + (size_t)count + 1);
  if (!block)
    bad(&w->reader, "out of memory");
  block->flags = TCS_CONSTANT;
  TcsString *made = (TcsString *)(void *)(block + 1);
  made->count = count;
  memcpy(made->bytes, text, (size_t)count);
  vm->text_count++;
  return *known = made;
}

static void make_string(Writer *w, const Instruction *it) {
  Step *make = step(w, POINTER_OPERATION);
  make->a = of_plain(w, it->v[0], TCS_STRING);
  make->wide = (uint64_t)(uintptr_t)text_of(w, it->text, it->count);
}

static void arithmetic(Writer *w, const Instruction *it) {
  int32_t operation = it->v[1];
  TcsKind kind = kind_of_number(w, it->v[2]);
  bool is_shift = operation >= 8;
  bool is_whole = kind == TCS_INT || kind == TCS_LONG;
  if (operation < 0 || operation > 10 || kind == TCS_BYTE ||
      (operation > 4 && !is_whole))
    bad(&w->reader, "%s has arithmetic that there is not", w->routine->name);
  uint32_t into = of_plain(w, it->v[0], kind);
  uint32_t left = read_plain(w, it->v[3], kind);
  uint32_t right = read_plain(w, it->v[4], is_shift ? TCS_INT : kind);
  static const uint16_t first[] = {
      [TCS_INT] = ADD_INT_OPERATION,
      [TCS_LONG] = ADD_LONG_OPERATION,
      [TCS_FLOAT] = ADD_FLOAT_OPERATION,
      [TCS_DOUBLE] = ADD_DOUBLE_OPERATION,
  };
  simple(w, (Operation)(first[kind] + operation), into, left, right);
}

static void convert(Writer *w, const Instruction *it) {
  TcsKind from = kind_of_number(w, it->v[1]);
  TcsKind to = kind_of_number(w, it->v[2]);
  uint32_t into = of_plain(w, it->v[0], to);
  uint32_t of = read_plain(w, it->v[3], from);
  if (from == TCS_BYTE && to != TCS_BYTE) {
    // A byte goes by way of an int, for which there is room behind the frame.
    uint32_t whole = to == TCS_INT ? into : w->out;
    simple(w, BYTE_TO_INT_OPERATION, whole, of, 0);
    if (to == TCS_INT)
      return;
    of = whole;
    from = TCS_INT;
  }
  if (from == to || (from == TCS_LONG && to == TCS_INT) ||
      (to == TCS_BYTE && (from == TCS_INT || from == TCS_LONG))) {
    // The lowest bytes stand first.
    copy(w, into, of, type_at(w, (int32_t)to)->size);
    return;
  }
  static const uint16_t ops[4][5] = {
      {0, 0, INT_TO_LONG_OPERATION, INT_TO_FLOAT_OPERATION,
       INT_TO_DOUBLE_OPERATION},
      {0, 0, 0, LONG_TO_FLOAT_OPERATION, LONG_TO_DOUBLE_OPERATION},
      {FLOAT_TO_BYTE_OPERATION, FLOAT_TO_INT_OPERATION, FLOAT_TO_LONG_OPERATION,
       0, FLOAT_TO_DOUBLE_OPERATION},
      {DOUBLE_TO_BYTE_OPERATION, DOUBLE_TO_INT_OPERATION,
       DOUBLE_TO_LONG_OPERATION, DOUBLE_TO_FLOAT_OPERATION, 0},
  };
  simple(w, (Operation)ops[from - TCS_INT][to - TCS_BYTE], into, of, 0);
}

static void compare(Writer *w, const Instruction *it) {
  int32_t relation = it->v[1];
  TcsKind kind = kind_of_number(w, it->v[2]);
  if (relation < 0 || relation > 5)
    bad(&w->reader, "%s has a comparison that there is not", w->routine->name);
  uint32_t into = of_plain(w, it->v[0], TCS_BOOL);
  uint32_t left = read_plain(w, it->v[3], kind);
  uint32_t right = read_plain(w, it->v[4], kind);
  if (kind == TCS_BYTE) {
    simple(w, BYTE_TO_INT_OPERATION, w->out, left, 0);
    simple(w, BYTE_TO_INT_OPERATION, w->out + 4, right, 0);
    left = w->out;
    right = w->out + 4;
    kind = TCS_INT;
  }
  if (relation >= 4) { // a > b is b < a
    uint32_t other = left;
    left = right;
    right = other;
    relation -= 2;
  }
  static const uint16_t first[] = {
      [TCS_INT] = EQUAL_INT_OPERATION,
      [TCS_LONG] = EQUAL_LONG_OPERATION,
      [TCS_FLOAT] = EQUAL_FLOAT_OPERATION,
      [TCS_DOUBLE] = EQUAL_DOUBLE_OPERATION,
  };
  simple(w, (Operation)(first[kind] + relation), into, left, right);
}

static void equal(Writer *w, const Instruction *it) {
  uint32_t into = of_plain(w, it->v[0], TCS_BOOL);
  const TcsType *type = any(w, it->v[1]);
  uint32_t left = read_type_of(w, it->v[1], type);
  uint32_t right = read_type_of(w, it->v[2], type);
  Operation op;
  switch (type->kind) {
  case TCS_BOOL:
  case TCS_BYTE:
    op = EQUAL_BYTE_OPERATION;
    break;
  case TCS_INT:
  case TCS_ENUM:
    op = EQUAL_INT_OPERATION;
    break;
  case TCS_LONG:
    op = EQUAL_LONG_OPERATION;
    break;
  case TCS_FLOAT:
    op = EQUAL_FLOAT_OPERATION;
    break;
  case TCS_DOUBLE:
    op = EQUAL_DOUBLE_OPERATION;
    break;
  case TCS_STRING:
    op = EQUAL_STRING_OPERATION;
    break;
  case TCS_CLASS:
  case TCS_INTERFACE:
  case TCS_LIST:
    op = EQUAL_POINTER_OPERATION;
    break;
  default:
    bad(&w->reader, "%s compares two %s", w->routine->name, type->name);
  }
  simple(w, op, into, left, right);
}

static void new_value(Writer *w, const Instruction *it) {
  const TcsType *type = of_kind(w, it->v[0], TCS_VALUE, "a value with parts");
  if (it->count != type->member_count)
    bad(&w->reader, "%s makes a %s with %d parts", w->routine->name, type->name,
        it->count);
  uint32_t into = place(w, it->v[0]);
  begin(w, into, type->size);
  for (int32_t i = 0; i < it->count; i++) {
    const TcsMember *part = &type->members[i];
    uint32_t from = read_type_of(w, list_of(w, it)[i], part->type);
    copy(w, into + part->offset, from, part->type->size);
  }
}

// A T? is a union whose case 0 is nothing and whose case 1 is a T.
static const TcsType *case_of(Writer *w, const TcsType *type, int32_t number) {
  if (type->kind == TCS_UNION)
    return member(w, type, number)->type;
  if (type->kind != TCS_MAYBE)
    wrong(w, type, "a union");
  if (number != 0 && number != 1)
    bad(&w->reader, "%s has no case %d", type->name, number);
  return number == 0 ? type_at(w, TCS_NONE) : type->of;
}

static void new_case(Writer *w, const Instruction *it) {
  const TcsType *type = any(w, it->v[0]);
  const TcsType *of = case_of(w, type, it->v[1]);
  uint32_t into = place(w, it->v[0]);
  uint32_t from = read_type_of(w, it->v[2], of);
  if (type->kind == TCS_MAYBE && tcs_is_pointer(type->of)) {
    if (it->v[1] == 0)
      step(w, POINTER_OPERATION)->a = into;
    else
      copy(w, into, from, sizeof(void *));
    return;
  }
  begin(w, into, type->size);
  set_int(w, into, it->v[1]);
  if (of->kind == TCS_NONE)
    return;
  const TcsMember *held =
      &type->members[type->kind == TCS_MAYBE ? 0 : it->v[1]];
  if (held->is_boxed) {
    Step *box = simple(w, NEW_BOX_OPERATION, into + held->offset, from,
                       (uint32_t)number_of(w, of));
    box->size = of->size;
  } else {
    copy(w, into + held->offset, from, of->size);
  }
}

static void load_case(Writer *w, const Instruction *it) {
  const TcsType *type = any(w, it->v[1]);
  const TcsType *of = case_of(w, type, it->v[2]);
  uint32_t from = read_type_of(w, it->v[1], type);
  uint32_t into = of_type(w, it->v[0], of);
  if (of->kind == TCS_NONE)
    return;
  if (type->kind == TCS_MAYBE && tcs_is_pointer(type->of)) {
    simple(w, CHECK_THERE_OPERATION, from, 0, 0);
    copy(w, into, from, sizeof(void *));
    return;
  }
  simple(w, CHECK_CASE_OPERATION, from, (uint32_t)it->v[2], 0);
  const TcsMember *held =
      &type->members[type->kind == TCS_MAYBE ? 0 : it->v[2]];
  if (held->is_boxed)
    simple(w, LOAD_N_OPERATION, into, from + held->offset, 0)->size = of->size;
  else
    copy(w, into, from + held->offset, of->size);
}

static void is_case(Writer *w, const Instruction *it) {
  const TcsType *type = any(w, it->v[1]);
  case_of(w, type, it->v[2]);
  uint32_t from = read_type_of(w, it->v[1], type);
  uint32_t into = of_plain(w, it->v[0], TCS_BOOL);
  if (type->kind == TCS_MAYBE && tcs_is_pointer(type->of))
    simple(w, it->v[2] ? IS_THERE_OPERATION : IS_NULL_OPERATION, into, from, 0);
  else
    simple(w, EQUAL_INT_K_OPERATION, into, from, (uint32_t)it->v[2]);
}

static int32_t add_spot(Writer *w, const Spot *spot) {
  if (w->spot_count == 0 ||
      memcmp(&w->spots[w->spot_count - 1], spot, sizeof *spot)) {
    w->spots = grown(&w->reader, w->spots, &w->spot_space,
                     (int64_t)w->spot_count + 1, sizeof(Spot));
    w->spots[w->spot_count++] = *spot;
  }
  return w->spot_count - 1;
}

static bool has_number(const int32_t *numbers, int32_t count, int32_t number) {
  for (int32_t i = 0; i < count; i++)
    if (numbers[i] == number)
      return true;
  return false;
}

static void add_inside(Writer *w, int32_t number) {
  if (has_number(w->inside, w->inside_count, number))
    return;
  w->inside = grown(&w->reader, w->inside, &w->inside_space,
                    (int64_t)w->inside_count + 1, sizeof(int32_t));
  w->inside[w->inside_count++] = number;
}

static void add_other(Writer *w, int32_t number) {
  if (has_number(w->others, w->other_count, number))
    return;
  w->others = grown(&w->reader, w->others, &w->other_space,
                    (int64_t)w->other_count + 1, sizeof(int32_t));
  w->others[w->other_count++] = number;
}

// A function that this one calls or makes a Func of.
static Function *callee(Writer *w, int32_t number, int32_t keeps) {
  Function *function = laid_out(w, number, keeps);
  add_other(w, number);
  return function;
}

// The Spot of a function that is written into this one, at the statement
// `outer`.
static int32_t move_spot(Writer *w, const Body *body, int32_t number,
                         int32_t outer) {
  if (w->moved[number] < 0) {
    Spot spot = body->spots[number];
    spot.caller =
        spot.caller < 0 ? outer : move_spot(w, body, spot.caller, outer);
    w->moved[number] = add_spot(w, &spot);
  }
  return w->moved[number];
}

// Writes the steps of a small function here instead of a call. Its parameters
// stand where its frame begins already.
static void write_in(Writer *w, int32_t number, const Body *body,
                     uint32_t into) {
  int32_t end = new_labels(w, body->label_count + 1);
  int32_t labels = end + 1;
  int32_t outer = w->spot;
  uint32_t by = w->out;
  w->moved = grown(&w->reader, w->moved, &w->moved_space, body->spot_count,
                   sizeof(int32_t));
  for (int32_t i = 0; i < body->spot_count; i++)
    w->moved[i] = -1;
  add_inside(w, number);
  for (int32_t i = 0; i < body->other_count; i++)
    if (i < body->inside_count)
      add_inside(w, body->others[i]);
    else
      add_other(w, body->others[i]);
  if (w->depth <= body->depth)
    w->depth = body->depth + 1;
  for (int32_t i = 0; i < body->step_count; i++) {
    const Step *from = &body->steps[i];
    w->spot = move_spot(w, body, from->spot, outer);
    if (from->op == RETURN_NONE_OPERATION || from->op == RETURN_N_OPERATION) {
      if (from->op == RETURN_N_OPERATION)
        copy(w, into, from->a + by, from->size);
      if (i + 1 < body->step_count)
        jump(w, JUMP_OPERATION, 0, 0, end);
      continue;
    }
    Step *it = step(w, (Operation)from->op);
    int32_t here = it->spot;
    *it = *from;
    it->spot = here;
    const char *form = operations[from->op].form;
    if (form[0] == 'W' || form[0] == 'R')
      it->a += by;
    if (form[0] && (form[2] == 'W' || form[2] == 'R'))
      it->b += by;
    if (form[0] && form[2] && (form[4] == 'W' || form[4] == 'R'))
      it->c += by;
    if (operations[from->op].traits & CALL)
      it->b += by;
    if (it->to >= 0)
      it->to += labels;
    it->about += by;
  }
  w->spot = outer;
  label(w, end);
}

static const Body *body_of(Writer *w, Function *function);

// The function has been laid out, and its arguments stand where they belong.
static void call_function(Writer *w, Function *function, uint32_t into) {
  const Body *body = body_of(w, function);
  if (body && body->depth < MOST_DEEP &&
      w->step_count + body->step_count < MOST_STEPS &&
      w->out + body->extent < MOST_JOINED) {
    write_in(w, function->number, body, into);
    return;
  }
  Step *it = simple(w, CALL_FUNCTION_OPERATION, into, w->out, 0);
  it->wide = (uint64_t)(uintptr_t)function;
  it->size = function->result_size;
  it->taken = function->taken;
}

static uint32_t result_into(Writer *w, int32_t number, int32_t type,
                            uint32_t *size) {
  uint32_t into = of_type(w, number, type_at(w, type));
  *size = type == TCS_NONE ? 0 : type_at(w, type)->size;
  return into;
}

// The arguments for a method or a Func, whose registers nobody knows. They
// follow from the types alone.
static uint32_t pass(Writer *w, const Signature *signature,
                     const Instruction *it, uint32_t at) {
  if (it->count != signature->parameter_count)
    bad(&w->reader, "%s calls something with %d arguments", w->routine->name,
        it->count);
  for (int32_t i = 0; i < it->count; i++) {
    const TcsType *type = type_at(w, signature->parameters[i]);
    at = aligned(at, type->align < 4 ? 4 : type->align);
    copy(w, w->out + at, read_type_of(w, list_of(w, it)[i], type), type->size);
    at += type->size;
  }
  return at;
}

static void call(Writer *w, const Instruction *it) {
  Function *function = callee(w, it->v[1], 0);
  const Routine *routine = w->program->routines[it->v[1]];
  if (it->count != routine->parameter_count)
    bad(&w->reader, "%s calls %s with %d arguments", w->routine->name,
        routine->name, it->count);
  uint32_t size;
  uint32_t into = result_into(w, it->v[0], routine->result, &size);
  for (int32_t i = 0; i < it->count; i++) {
    const TcsType *type = type_at(w, routine->types[i]);
    copy(w, w->out + function->offsets[i],
         read_type_of(w, list_of(w, it)[i], type), type->size);
  }
  call_function(w, function, into);
}

static void call_external(Writer *w, const Instruction *it) {
  int32_t number = it->v[1];
  if (number < 0 || number >= w->program->external_count ||
      !w->program->externals[number]->name[0])
    bad(&w->reader, "there is no external %d", number);
  const External *external = w->program->externals[number];
  const Signature *signature = &external->signature;
  if (it->count != signature->parameter_count)
    bad(&w->reader, "%s calls %s with %d arguments", w->routine->name,
        external->name, it->count);
  uint32_t size;
  uint32_t into = result_into(w, it->v[0], signature->result, &size);
  // The C function sees where its arguments stand, so the result must not come
  // there.
  bool is_argument = false;
  for (int32_t i = 0; i < it->count; i++) {
    const TcsType *type = type_at(w, signature->parameters[i]);
    uint32_t from = read_type_of(w, list_of(w, it)[i], type);
    simple(w, ARGUMENT_OPERATION, from, 0, 0)->size = type->size;
    is_argument |= list_of(w, it)[i] == it->v[0];
  }
  uint32_t result = is_argument ? w->out : into;
  Step *call =
      simple(w, CALL_EXTERNAL_OPERATION, result, 0, (uint32_t)it->count);
  call->d = (uint32_t)number;
  call->size = size;
  if (is_argument && size)
    copy(w, into, result, size);
}

static void new_func(Writer *w, const Instruction *it, uint32_t *storage) {
  const TcsType *type = of_kind(w, it->v[0], TCS_FUNC, "a Func");
  int32_t keeps = it->count;
  Function *function = callee(w, it->v[1], keeps);
  function->is_lambda = true;
  const Routine *routine = w->program->routines[it->v[1]];
  const Signature *signature = &shape_of(w, type)->methods[0];
  bool is_right =
      routine->result == signature->result &&
      routine->parameter_count - keeps == signature->parameter_count;
  for (int32_t i = 0; is_right && i < signature->parameter_count; i++)
    is_right = routine->types[keeps + i] == signature->parameters[i];
  if (!is_right)
    bad(&w->reader, "%s is not a %s", routine->name, type->name);
  uint32_t at = *storage;
  uint32_t size = KEEPS + function->keep_size;
  *storage = aligned(at + size, 8);
  begin(w, at, size);
  for (int32_t i = 0; i < keeps; i++) {
    const TcsType *kept = type_at(w, routine->types[i]);
    copy(w, at + KEEPS + (function->offsets[i] - function->keep_at),
         read_type_of(w, list_of(w, it)[i], kept), kept->size);
    w->steps[w->step_count - 1].is_kept = true;
  }
  Step *make = simple(w, NEW_FUNC_OPERATION, place(w, it->v[0]), at, 0);
  make->size = size;
  make->wide = (uint64_t)(uintptr_t)function;
}

// Each NewFuncOp has its own place in the frame, so that it holds as long as
// the function runs.
static uint32_t func_space(Writer *w) {
  uint64_t whole = w->function->frame_size;
  for (int32_t i = 0; i < w->routine->instruction_count; i++) {
    const Instruction *it = &w->instructions[i];
    if (it->kind == NEW_FUNC_OP)
      whole += aligned(KEEPS + laid_out(w, it->v[1], it->count)->keep_size, 8);
    if (whole > MOST_FRAME)
      bad(&w->reader, "%s needs too much memory for its lambdas",
          w->routine->name);
  }
  return (uint32_t)whole;
}

static int compare_targets(const void *a, const void *b) {
  int32_t x = *(const int32_t *)a, y = *(const int32_t *)b;
  return x < y ? -1 : x > y;
}

static void switch_by(Writer *w, const Instruction *it) {
  const TcsType *type = any(w, it->v[0]);
  uint32_t on = read_type_of(w, it->v[0], type);
  int32_t otherwise = to_instruction(w, it->v[1]);
  int32_t *rows = w->lists.all + it->list;
  int32_t count = it->count;
  for (int32_t i = 0; i < count; i++)
    to_instruction(w, rows[i * 2 + 1]);
  if (count > 1)
    qsort(rows, (size_t)count, 2 * sizeof(int32_t), compare_targets);
  for (int32_t i = 1; i < count; i++)
    if (rows[i * 2] == rows[i * 2 - 2])
      bad(&w->reader, "%s has two ways for %d", w->routine->name, rows[i * 2]);
  if (type->kind == TCS_MAYBE && tcs_is_pointer(type->of)) {
    for (int32_t i = 0; i < count; i++)
      if (rows[i * 2] == 0 || rows[i * 2] == 1)
        jump(w, rows[i * 2] ? JUMP_THERE_OPERATION : JUMP_NULL_OPERATION, on, 0,
             rows[i * 2 + 1]);
    jump(w, JUMP_OPERATION, 0, 0, otherwise);
    return;
  }
  int32_t cases = 0; // how many there are, when they are 0, 1, 2, ...
  switch (type->kind) {
  case TCS_BYTE:
    simple(w, BYTE_TO_INT_OPERATION, w->out, on, 0);
    on = w->out;
    break;
  case TCS_INT:
  case TCS_ENUM:
    break;
  case TCS_UNION:
    cases = type->member_count;
    break;
  case TCS_MAYBE:
    cases = 2;
    break;
  default:
    wrong(w, type, "something to switch on");
  }
  // Behind all others there is only one case left.
  int32_t left = -1;
  if (cases == count + 1 &&
      (count == 0 || (rows[0] >= 0 && rows[count * 2 - 2] < cases)))
    for (left = 0; left < count && rows[left * 2] == left;)
      left++;
  int64_t range = count ? (int64_t)rows[count * 2 - 2] - rows[0] + 1 : 0;
  Step *last;
  if (count > 3 && range <= (int64_t)count * 4 + 16) {
    last = jump(w, SWITCH_OPERATION, on, (uint32_t)rows[0], otherwise);
    last->c = (uint32_t)range;
    int32_t at = w->step_count - 1;
    for (int32_t i = 0, number = rows[0]; i < count; number++) {
      bool is_here = rows[i * 2] == number;
      Step *row = jump(w, TARGET_OPERATION, 0, 0,
                       is_here ? rows[i * 2 + 1] : otherwise);
      if (is_here) {
        row->knows = true;
        row->about = on;
        row->known = number;
        i++;
      }
      if (number == INT32_MAX)
        break;
    }
    last = &w->steps[at];
  } else {
    for (int32_t i = 0; i < count; i++)
      jump(w, JUMP_EQUAL_INT_K_OPERATION, on, (uint32_t)rows[i * 2],
           rows[i * 2 + 1]);
    last = jump(w, JUMP_OPERATION, 0, 0, otherwise);
  }
  if (left >= 0) {
    last->knows = true;
    last->about = on;
    last->known = left;
  }
}

// What an instruction does to the way of the program, for the check.
static void edges(Writer *w, const Instruction *it, int32_t at) {
  int32_t *edge = &w->edges[at * 2];
  edge[0] = -1;
  edge[1] = -2;
  switch (it->kind) {
  case JUMP_OP:
    edge[0] = it->v[0];
    break;
  case JUMP_IF_OP:
    edge[1] = it->v[2];
    break;
  case SWITCH_OP:
    edge[0] = it->v[1];
    edge[1] = -3 - w->target_count;
    w->targets =
        grown(&w->reader, w->targets, &w->target_space,
              (int64_t)w->target_count + it->count + 1, sizeof(int32_t));
    w->targets[w->target_count++] = it->count;
    for (int32_t i = 0; i < it->count; i++)
      w->targets[w->target_count++] = list_of(w, it)[i * 2 + 1];
    break;
  case RETURN_OP:
  case STOP_OP:
    edge[0] = -2;
    break;
  default:
    break;
  }
}

static void store_into(Writer *w, Operation op, uint32_t a, uint32_t b,
                       uint32_t c, const TcsType *type) {
  Step *it = simple(w, op, a, b, c);
  it->size = type->size;
  it->has_pointers = type->has_pointers;
}

static void write_instruction(Writer *w, const Instruction *it,
                              uint32_t *storage) {
  const int32_t *v = it->v;
  const TcsProgram *program = &w->program->base;
  Use *use = w->use;
  switch (it->kind) {
  case INT_OP: {
    const TcsType *type = any(w, v[0]);
    use->into = v[0];
    if (type->kind == TCS_BOOL || type->kind == TCS_BYTE) {
      if (v[1] < 0 || v[1] > (type->kind == TCS_BOOL ? 1 : 255))
        bad(&w->reader, "%s has the %s %d", w->routine->name, type->name, v[1]);
      simple(w, BYTE_OPERATION, place(w, v[0]), (uint32_t)v[1], 0);
    } else {
      if (type->kind != TCS_INT && type->kind != TCS_ENUM)
        wrong(w, type, "an int");
      set_int(w, place(w, v[0]), v[1]);
    }
    break;
  }
  case LONG_OP:
  case DOUBLE_OP: {
    use->into = v[0];
    Step *wide = step(w, WIDE_OPERATION);
    wide->a = of_plain(w, v[0], it->kind == LONG_OP ? TCS_LONG : TCS_DOUBLE);
    wide->wide = (uint64_t)it->wide;
    break;
  }
  case FLOAT_OP:
    use->into = v[0];
    set_int(w, of_plain(w, v[0], TCS_FLOAT), (int32_t)(uint32_t)it->wide);
    break;
  case STRING_OP:
    use->into = v[0];
    make_string(w, it);
    break;
  case COPY_OP: {
    const TcsType *type = any(w, v[0]);
    use->into = v[0];
    copy(w, place(w, v[0]), read_type_of(w, v[1], type), type->size);
    break;
  }
  case LOAD_STATIC_OP:
  case STORE_STATIC_OP: {
    bool is_load = it->kind == LOAD_STATIC_OP;
    int32_t number = is_load ? v[1] : v[0];
    if (number < 0 || number >= program->static_count ||
        !program->statics[number].name[0])
      bad(&w->reader, "there is no static %d", number);
    const TcsStatic *one = &program->statics[number];
    if (is_load) {
      use->into = v[0];
      simple(w, LOAD_STATIC_N_OPERATION, of_type(w, v[0], one->type),
             one->offset, 0)
          ->size = one->type->size;
    } else {
      simple(w, STORE_STATIC_N_OPERATION, read_type_of(w, v[1], one->type),
             one->offset, 0)
          ->size = one->type->size;
    }
    break;
  }
  case LOAD_FIELD_OP: {
    const TcsType *type = of_kind(w, v[1], TCS_CLASS, "an object");
    const TcsMember *field = &type->members[field_of(w, v[1], v[2])];
    use->into = v[0];
    uint32_t from = read_type_of(w, v[1], type);
    simple(w, LOAD_N_OPERATION, of_type(w, v[0], field->type), from,
           field->offset)
        ->size = field->type->size;
    break;
  }
  case STORE_FIELD_OP: {
    const TcsType *type = of_kind(w, v[0], TCS_CLASS, "an object");
    int32_t number = field_of(w, v[0], v[1]);
    const TcsMember *field = &type->members[number];
    uint32_t from = read_type_of(w, v[2], field->type);
    // An object that is being made may be written to before it is whole. The
    // check looks at that.
    if (w->made[v[0]] >= 0) {
      use->object = v[0];
      use->field = number;
    } else {
      reads(w, use, v[0]);
    }
    store_into(w, STORE_N_OPERATION, place(w, v[0]), field->offset, from,
               field->type);
    break;
  }
  case LOAD_PART_OP: {
    const TcsType *type = of_kind(w, v[1], TCS_VALUE, "a value with parts");
    const TcsMember *part = member(w, type, v[2]);
    use->into = v[0];
    copy(w, of_type(w, v[0], part->type),
         read_type_of(w, v[1], type) + part->offset, part->type->size);
    break;
  }
  case LOAD_ITEM_OP: {
    const TcsType *type = of_kind(w, v[1], TCS_LIST, "a list");
    use->into = v[0];
    uint32_t list = read_type_of(w, v[1], type);
    uint32_t number = read_plain(w, v[2], TCS_INT);
    Step *load = simple(w, ITEM_PART_N_OPERATION, of_type(w, v[0], type->of),
                        list, number);
    load->size = load->d = type->of->size;
    break;
  }
  case STORE_ITEM_OP:
  case INSERT_ITEM_OP: {
    const TcsType *type = of_kind(w, v[0], TCS_LIST, "a list");
    uint32_t list = read_type_of(w, v[0], type);
    uint32_t number = read_plain(w, v[1], TCS_INT);
    uint32_t from = read_type_of(w, v[2], type->of);
    store_into(
        w, it->kind == STORE_ITEM_OP ? SET_ITEM_N_OPERATION : INSERT_OPERATION,
        list, number, from, type->of);
    break;
  }
  case LOAD_COUNT_OP: {
    const TcsType *type = of_kind(w, v[1], TCS_LIST, "a list");
    use->into = v[0];
    simple(w, LOAD_N_OPERATION, of_plain(w, v[0], TCS_INT),
           read_type_of(w, v[1], type), offsetof(TcsList, count))
        ->size = 4;
    break;
  }
  case LOAD_CASE_OP:
    use->into = v[0];
    load_case(w, it);
    break;
  case ADD_ITEM_OP: {
    const TcsType *type = of_kind(w, v[0], TCS_LIST, "a list");
    uint32_t list = read_type_of(w, v[0], type);
    store_into(w, ADD_ITEM_N_OPERATION, list, read_type_of(w, v[1], type->of),
               0, type->of);
    break;
  }
  case ADD_ITEMS_OP: {
    const TcsType *type = of_kind(w, v[0], TCS_LIST, "a list");
    uint32_t list = read_type_of(w, v[0], type);
    simple(w, APPEND_OPERATION, list, read_type_of(w, v[1], type), 0);
    break;
  }
  case REMOVE_ITEM_OP: {
    const TcsType *type = of_kind(w, v[0], TCS_LIST, "a list");
    uint32_t list = read_type_of(w, v[0], type);
    simple(w, REMOVE_OPERATION, list, read_plain(w, v[1], TCS_INT), 0);
    break;
  }
  case CLEAR_LIST_OP:
    of_kind(w, v[0], TCS_LIST, "a list");
    simple(w, CLEAR_OPERATION, read_type_of(w, v[0], any(w, v[0])), 0, 0);
    break;
  case ARITHMETIC_OP:
    use->into = v[0];
    arithmetic(w, it);
    break;
  case NEGATE_OP: {
    TcsKind kind = kind_of_number(w, v[1]);
    use->into = v[0];
    if (kind == TCS_BYTE)
      bad(&w->reader, "%s has arithmetic that there is not", w->routine->name);
    simple(w,
           kind == TCS_INT     ? NEGATE_INT_OPERATION
           : kind == TCS_LONG  ? NEGATE_LONG_OPERATION
           : kind == TCS_FLOAT ? NEGATE_FLOAT_OPERATION
                               : NEGATE_DOUBLE_OPERATION,
           of_plain(w, v[0], kind), read_plain(w, v[2], kind), 0);
    break;
  }
  case CONVERT_OP:
    use->into = v[0];
    convert(w, it);
    break;
  case COMPARE_OP:
    use->into = v[0];
    compare(w, it);
    break;
  case EQUAL_OP:
    use->into = v[0];
    equal(w, it);
    break;
  case NOT_OP:
    use->into = v[0];
    simple(w, NOT_OPERATION, of_plain(w, v[0], TCS_BOOL),
           read_plain(w, v[1], TCS_BOOL), 0);
    break;
  case NEW_VALUE_OP:
    use->into = v[0];
    new_value(w, it);
    break;
  case NEW_CASE_OP:
    use->into = v[0];
    new_case(w, it);
    break;
  case NEW_OBJECT_OP: {
    const TcsType *type = of_kind(w, v[0], TCS_CLASS, "an object");
    Function *maker = callee(w, shape_of(w, type)->maker, 0);
    use->into = v[0];
    use->makes = true;
    uint32_t into = place(w, v[0]);
    simple(w, NEW_OBJECT_OPERATION, into, (uint32_t)number_of(w, type),
           type->object_size);
    if (w->is_watched)
      simple(w, ZERO_OBJECT_OPERATION, into, type->object_size, 0);
    copy(w, w->out + maker->offsets[0], into, sizeof(void *));
    call_function(w, maker, w->out);
    break;
  }
  case NEW_LIST_OP: {
    const TcsType *type = of_kind(w, v[0], TCS_LIST, "a list");
    use->into = v[0];
    uint32_t size = type->of->size;
    if ((uint64_t)it->count * size > MOST_FRAME)
      bad(&w->reader, "%s makes a list with too many items", w->routine->name);
    begin(w, w->out, (uint32_t)it->count * size);
    for (int32_t i = 0; i < it->count; i++)
      copy(w, w->out + (uint32_t)i * size,
           read_type_of(w, list_of(w, it)[i], type->of), size);
    simple(w, NEW_LIST_OPERATION, place(w, v[0]), w->out,
           (uint32_t)number_of(w, type))
        ->size = (uint32_t)it->count * size;
    break;
  }
  case NEW_FILLED_OP: {
    const TcsType *type = of_kind(w, v[0], TCS_LIST, "a list");
    use->into = v[0];
    uint32_t item = read_type_of(w, v[1], type->of);
    uint32_t count = read_plain(w, v[2], TCS_INT);
    Step *fill = simple(w, NEW_FILLED_OPERATION, place(w, v[0]), count, item);
    fill->size = type->of->size;
    fill->d = (uint32_t)number_of(w, type);
    break;
  }
  case NEW_STRING_OP: {
    use->into = v[0];
    uint32_t size = sizeof(void *);
    begin(w, w->out, (uint32_t)it->count * size);
    for (int32_t i = 0; i < it->count; i++)
      copy(w, w->out + (uint32_t)i * size,
           read_plain(w, list_of(w, it)[i], TCS_STRING), size);
    simple(w, NEW_STRING_OPERATION, of_plain(w, v[0], TCS_STRING), w->out,
           (uint32_t)it->count)
        ->size = (uint32_t)it->count * size;
    break;
  }
  case NEW_FUNC_OP:
    use->into = v[0];
    new_func(w, it, storage);
    break;
  case IS_CASE_OP:
    use->into = v[0];
    is_case(w, it);
    break;
  case ENUM_NUMBER_OP: {
    const TcsType *type = of_kind(w, v[1], TCS_ENUM, "an enum");
    use->into = v[0];
    copy(w, of_plain(w, v[0], TCS_INT), read_type_of(w, v[1], type), 4);
    break;
  }
  case AS_INTERFACE_OP: {
    const TcsType *type = of_kind(w, v[1], TCS_CLASS, "an object");
    const TcsType *interface = of_kind(w, v[0], TCS_INTERFACE, "an interface");
    const Shape *shape = shape_of(w, type);
    use->into = v[0];
    int32_t i = 0;
    while (i < shape->implementation_count &&
           shape->implementations[i].interface != number_of(w, interface))
      i++;
    if (i == shape->implementation_count)
      bad(&w->reader, "%s does not implement %s", type->name, interface->name);
    copy(w, place(w, v[0]), read_type_of(w, v[1], type), sizeof(void *));
    break;
  }
  case CALL_OP:
    use->into = v[0];
    call(w, it);
    break;
  case CALL_EXTERNAL_OP:
    use->into = v[0];
    call_external(w, it);
    break;
  case CALL_INTERFACE_OP: {
    const TcsType *type = of_kind(w, v[1], TCS_INTERFACE, "an interface");
    const Shape *shape = shape_of(w, type);
    if (v[2] < 0 || v[2] >= shape->method_count)
      bad(&w->reader, "%s has no method %d", type->name, v[2]);
    const Signature *method = &shape->methods[v[2]];
    use->into = v[0];
    uint32_t size;
    uint32_t into = result_into(w, v[0], method->result, &size);
    copy(w, w->out + (uint32_t)sizeof(Frame), read_type_of(w, v[1], type),
         sizeof(void *));
    uint32_t taken =
        pass(w, method, it, (uint32_t)(sizeof(Frame) + sizeof(void *)));
    int32_t first = w->program->types->first_method[number_of(w, type)];
    Step *call = simple(w, CALL_INTERFACE_OPERATION, into, w->out,
                        (uint32_t)(first + v[2]));
    call->size = size;
    call->taken = taken;
    break;
  }
  case CALL_FUNC_OP: {
    const TcsType *type = of_kind(w, v[1], TCS_FUNC, "a Func");
    const Signature *signature = &shape_of(w, type)->methods[0];
    use->into = v[0];
    uint32_t size;
    uint32_t into = result_into(w, v[0], signature->result, &size);
    uint32_t func = read_type_of(w, v[1], type);
    uint32_t taken = pass(w, signature, it, sizeof(Frame));
    Step *call = simple(w, CALL_FUNC_OPERATION, into, w->out, func);
    call->size = size;
    call->taken = taken;
    break;
  }
  case JUMP_OP:
    jump(w, JUMP_OPERATION, 0, 0, to_instruction(w, v[0]));
    break;
  case JUMP_IF_OP:
    jump(w, v[1] ? JUMP_TRUE_OPERATION : JUMP_FALSE_OPERATION,
         read_plain(w, v[0], TCS_BOOL), 0, to_instruction(w, v[2]));
    break;
  case SWITCH_OP:
    switch_by(w, it);
    break;
  case RETURN_OP: {
    const TcsType *type = type_at(w, w->routine->result);
    uint32_t from = read_type_of(w, v[0], type);
    if (type->kind == TCS_NONE) {
      step(w, RETURN_NONE_OPERATION);
    } else {
      simple(w, RETURN_N_OPERATION, from, 0, 0)->size = type->size;
    }
    use->returns = true;
    break;
  }
  default:
    simple(w, STOP_OPERATION, read_plain(w, v[0], TCS_STRING), 0, 0);
  }
}

// ---- The check that nothing is read before it is set, by the instructions
//
// Each register has a bit: set on every way here. A register that a NewObjectOp
// sets, and the first one of a Maker, have one more for each field, so that
// nobody sees an object with a field that has no value yet.

typedef struct Block {
  int32_t first, end;
  bool is_reached;
} Block;

static void set_bit(uint64_t *bits, int32_t at) {
  bits[at / 64] |= UINT64_C(1) << (at % 64);
}
static void clear_bit(uint64_t *bits, int32_t at) {
  bits[at / 64] &= ~(UINT64_C(1) << (at % 64));
}
static bool has_bit(const uint64_t *bits, int32_t at) {
  return bits[at / 64] >> (at % 64) & 1;
}

// Whether what makes an object has to give the member a value, and not the
// Maker.
static bool is_required(const Writer *w, int32_t number, int32_t member) {
  const Shape *shape = w->program->shapes[w->routine->types[number]];
  int32_t part = member; // or behind it, for what is gone is no member
  while (shape->parts[part].member != member)
    part++;
  return shape->parts[part].is_required;
}

static int32_t field_count(const Writer *w, int32_t number) {
  return type_at(w, w->routine->types[number])->member_count;
}

static void give_bits(Writer *w, int32_t number) {
  if (w->made[number] >= 0)
    return;
  if ((int64_t)w->bit_count + field_count(w, number) > MOST_BITS)
    bad(&w->reader, "%s is too large", w->routine->name);
  w->made[number] = w->bit_count;
  w->bit_count += field_count(w, number);
}

// Reads one instruction with what is known before it. With `checks`, whatever
// it reads has to be there.
static void follow_use(Writer *w, const Use *use, uint64_t *bits, bool checks) {
  const Routine *routine = w->routine;
  for (int32_t i = 0; checks && i < use->read_count; i++) {
    int32_t number = w->reads[use->read + i];
    if (routine->types[number] == TCS_NONE)
      continue;
    bool is_there = has_bit(bits, number);
    if (is_there && w->made[number] >= 0)
      for (int32_t k = 0; is_there && k < field_count(w, number); k++)
        is_there = has_bit(bits, w->made[number] + k);
    if (!is_there)
      bad(&w->reader, "%s reads register %d before it is set", routine->name,
          number);
  }
  if (use->object >= 0) {
    if (checks && !has_bit(bits, use->object))
      bad(&w->reader, "%s reads register %d before it is set", routine->name,
          use->object);
    set_bit(bits, w->made[use->object] + use->field);
  }
  if (checks && use->returns && w->is_maker)
    for (int32_t k = 0; k < field_count(w, 0); k++)
      if (!is_required(w, 0, k) && !has_bit(bits, w->made[0] + k))
        bad(&w->reader, "%s leaves %s without a value", routine->name,
            type_at(w, routine->types[0])->members[k].name);
  if (use->into >= 0) {
    if (use->into == 0 && w->is_maker)
      bad(&w->reader, "%s puts something else in the place of its object",
          routine->name);
    set_bit(bits, use->into);
    if (w->made[use->into] >= 0)
      for (int32_t k = 0; k < field_count(w, use->into); k++) {
        if (use->makes && is_required(w, use->into, k))
          clear_bit(bits, w->made[use->into] + k);
        else
          set_bit(bits, w->made[use->into] + k);
      }
  }
}

static bool meet(uint64_t *into, const uint64_t *from, int32_t words) {
  bool has_changed = false;
  for (int32_t i = 0; i < words; i++) {
    uint64_t both = into[i] & from[i];
    has_changed |= both != into[i];
    into[i] = both;
  }
  return has_changed;
}

static int32_t find_blocks(Writer *w) {
  int32_t count = w->routine->instruction_count;
  const int32_t *edge = w->edges;
  int32_t *block_at = w->blocks = grown(&w->reader, w->blocks, &w->block_space,
                                        (int64_t)count + 1, sizeof(int32_t));
  memset(block_at, 0, ((size_t)count + 1) * sizeof(int32_t));
  for (int32_t i = 0; i < count; i++) {
    bool ends = edge[i * 2] != -1 || edge[i * 2 + 1] != -2;
    for (int32_t k = 0; k < 2; k++) {
      int32_t to = edge[i * 2 + k];
      if (to >= 0)
        block_at[to] = 1;
      if (to <= -3)
        for (int32_t n = 0; n < w->targets[-3 - to]; n++)
          block_at[w->targets[-3 - to + 1 + n]] = 1;
    }
    if (ends)
      block_at[i + 1] = 1;
  }
  block_at[0] = 1;
  int32_t blocks = 0;
  for (int32_t i = 0; i < count; i++) {
    blocks += block_at[i];
    block_at[i] = blocks - 1;
  }
  return blocks;
}

// What is known behind an instruction holds where it goes to. False when that
// lies behind it and was not new.
static bool go_to(Writer *w, int32_t from, int32_t to, const uint64_t *bits,
                  int32_t words, bool *is_reached) {
  int32_t next = w->blocks[to];
  bool is_new = !is_reached[next];
  is_reached[next] = true;
  is_new |= meet(w->bits + (size_t)next * (size_t)words, bits, words);
  return is_new && to <= from;
}

static void check_uses(Writer *w) {
  const Routine *routine = w->routine;
  int32_t count = routine->instruction_count;
  int32_t blocks = find_blocks(w);
  const int32_t *block_at = w->blocks, *edge = w->edges;
  int32_t words = w->bit_count / 64 + 1;
  int64_t reached = blocks / 8 + 1; // as many words behind the bits
  int64_t whole = (int64_t)words * (blocks + 1) + reached;
  if (whole * 64 > MOST_BITS)
    bad(&w->reader, "%s is too large", routine->name);
  w->bits = grown(&w->reader, w->bits, &w->bit_space, whole, sizeof(uint64_t));
  uint64_t *all = w->bits, *bits = all + (size_t)words * (size_t)blocks;
  bool *is_reached = (bool *)(void *)(bits + words);
  memset(all, 0xFF, (size_t)words * (size_t)blocks * sizeof(uint64_t));
  memset(all, 0, (size_t)words * sizeof(uint64_t));
  memset(is_reached, 0, (size_t)blocks);
  for (int32_t i = 0; i < routine->parameter_count; i++) {
    set_bit(all, i);
    if (w->made[i] >= 0)
      for (int32_t k = 0; k < field_count(w, i); k++)
        if (!(w->is_maker && i == 0) || is_required(w, i, k))
          set_bit(all, w->made[i] + k);
  }
  is_reached[0] = true;
  // Once more only when a jump back has brought something new.
  for (bool again = true; again;) {
    again = false;
    for (int32_t i = 0; i < count;) {
      int32_t block = block_at[i];
      int32_t end = i;
      while (end < count && block_at[end] == block)
        end++;
      if (!is_reached[block]) {
        i = end;
        continue;
      }
      memcpy(bits, all + (size_t)block * (size_t)words,
             (size_t)words * sizeof(uint64_t));
      for (; i < end; i++)
        follow_use(w, &w->uses[i], bits, false);
      int32_t last = end - 1;
      // The last instruction never goes on, so there is one behind this.
      if (edge[last * 2] == -1)
        again |= go_to(w, last, end, bits, words, is_reached);
      for (int32_t k = 0; k < 2; k++) {
        int32_t to = edge[last * 2 + k];
        if (to >= 0)
          again |= go_to(w, last, to, bits, words, is_reached);
        for (int32_t n = 0; to <= -3 && n < w->targets[-3 - to]; n++)
          again |= go_to(w, last, w->targets[-3 - to + 1 + n], bits, words,
                         is_reached);
      }
    }
  }
  for (int32_t i = 0; i < count; i++) {
    int32_t block = block_at[i];
    if (!is_reached[block])
      continue;
    if (i == 0 || block_at[i - 1] != block)
      memcpy(bits, all + (size_t)block * (size_t)words,
             (size_t)words * sizeof(uint64_t));
    follow_use(w, &w->uses[i], bits, true);
  }
}

// ---- What the steps read and set

static uint32_t bytes_of(const Step *it, char size) {
  switch (size) {
  case '1':
    return 1;
  case '4':
    return 4;
  case '8':
    return 8;
  case 'p':
    return sizeof(void *);
  default:
    return it->size;
  }
}

// The register that is operand number `at` of the step, when it is one.
static uint32_t *operand(Step *it, int32_t at) {
  return at == 0 ? &it->a : at == 1 ? &it->b : &it->c;
}

typedef struct Range {
  uint32_t at, end;
} Range;

static bool overlap(uint32_t at, uint32_t end, uint32_t other,
                    uint32_t other_end) {
  return at < other_end && other < end;
}

static Range set_by(const Step *it) {
  const char *form = operations[it->op].form;
  if (form[0] != 'W')
    return (Range){0, 0};
  return (Range){it->a, it->a + bytes_of(it, form[1])};
}

static bool is_jump(const Step *it) {
  return it->to >= 0 && it->op != LABEL_OPERATION;
}

static void drop(Step *it) {
  it->op = GONE_OPERATION;
  it->to = -1;
}

static void count_uses(Writer *w) {
  for (int32_t i = 0; i < w->label_count; i++)
    w->labels[i].uses = w->labels[i].fact_count = 0;
  for (int32_t i = 0; i < w->step_count; i++)
    if (is_jump(&w->steps[i]))
      w->labels[w->steps[i].to].uses++;
}

static void find_extent(Writer *w) {
  uint32_t extent = w->out;
  for (int32_t i = 0; i < w->step_count; i++) {
    const Step *it = &w->steps[i];
    const char *form = operations[it->op].form;
    for (int32_t k = 0; k < 3 && form[k * 2]; k++)
      if (form[k * 2] == 'W' || form[k * 2] == 'R') {
        uint32_t end = *operand((Step *)it, k) + bytes_of(it, form[k * 2 + 1]);
        if (end > extent)
          extent = end;
      }
    if (operations[it->op].traits & CALL && it->b + it->taken > extent)
      extent = it->b + it->taken;
  }
  w->extent = aligned(extent, 8);
}

// ---- Forwards: from where a value came

static void forget(Writer *w, uint32_t at, uint32_t end) {
  int32_t kept = 0;
  for (int32_t i = 0; i < w->fact_count; i++) {
    Fact *it = &w->facts[i];
    if (overlap(it->at, it->at + it->size, at, end) ||
        (it->kind == SAME && overlap(it->from, it->from + it->size, at, end)))
      continue;
    w->facts[kept++] = *it;
  }
  w->fact_count = kept;
}

static void learn(Writer *w, FactKind kind, uint32_t at, uint32_t size,
                  uint32_t from, uint64_t value) {
  if (w->fact_count == FACTS) {
    memmove(w->facts, w->facts + 1, (FACTS - 1) * sizeof(Fact));
    w->fact_count--;
  }
  w->facts[w->fact_count++] = (Fact){kind, at, size, from, value};
}

static uint32_t came_from(const Writer *w, uint32_t at, uint32_t size) {
  for (int32_t i = w->fact_count - 1; i >= 0; i--) {
    const Fact *it = &w->facts[i];
    if (it->kind == SAME && at >= it->at && at + size <= it->at + it->size)
      return it->from + (at - it->at);
  }
  return at;
}

static const Fact *fact(const Writer *w, FactKind kind, uint32_t at,
                        uint32_t size) {
  for (int32_t i = w->fact_count - 1; i >= 0; i--) {
    const Fact *it = &w->facts[i];
    if (it->kind == kind && it->at == at && it->size == size)
      return it;
  }
  return NULL;
}

static bool constant_int(const Writer *w, uint32_t at, int32_t *value) {
  const Fact *it = fact(w, CONSTANT, at, 4);
  if (it)
    *value = (int32_t)(uint32_t)it->value;
  return it != NULL;
}

static uint32_t bits_of(float value) {
  uint32_t bits;
  memcpy(&bits, &value, sizeof bits);
  return bits;
}

static float float_of(uint32_t bits) {
  float value;
  memcpy(&value, &bits, sizeof value);
  return value;
}

// An operation with a constant on the right.
static void with_constants(Writer *w, Step *it) {
  int32_t left, right;
  switch (it->op) {
  case ADD_INT_OPERATION:
  case MULTIPLY_INT_OPERATION:
  case AND_INT_OPERATION:
  case EQUAL_INT_OPERATION:
  case UNEQUAL_INT_OPERATION:
  case ADD_FLOAT_OPERATION:
  case MULTIPLY_FLOAT_OPERATION:
    if (constant_int(w, it->b, &left) && !constant_int(w, it->c, &right)) {
      uint32_t other = it->b;
      it->b = it->c;
      it->c = other;
    }
    break;
  default:
    break;
  }
  switch (it->op) {
#define WITH(operation, with, value)                                           \
  case operation:                                                              \
    if (constant_int(w, it->c, &right)) {                                      \
      it->op = with;                                                           \
      it->c = (uint32_t)(value);                                               \
    }                                                                          \
    break;
    WITH(ADD_INT_OPERATION, ADD_INT_K_OPERATION, right)
    WITH(SUBTRACT_INT_OPERATION, ADD_INT_K_OPERATION, 0u - (uint32_t)right)
    WITH(MULTIPLY_INT_OPERATION, MULTIPLY_INT_K_OPERATION, right)
    WITH(AND_INT_OPERATION, AND_INT_K_OPERATION, right)
    WITH(SHIFT_LEFT_INT_OPERATION, SHIFT_LEFT_INT_K_OPERATION, right & 31)
    WITH(SHIFT_RIGHT_INT_OPERATION, SHIFT_RIGHT_INT_K_OPERATION, right & 31)
    WITH(SHIFT_RIGHT_UNSIGNED_INT_OPERATION,
         SHIFT_RIGHT_UNSIGNED_INT_K_OPERATION, right & 31)
    WITH(EQUAL_INT_OPERATION, EQUAL_INT_K_OPERATION, right)
    WITH(UNEQUAL_INT_OPERATION, UNEQUAL_INT_K_OPERATION, right)
    WITH(ADD_FLOAT_OPERATION, ADD_FLOAT_K_OPERATION, right)
    WITH(SUBTRACT_FLOAT_OPERATION, ADD_FLOAT_K_OPERATION,
         bits_of(-float_of((uint32_t)right)))
    WITH(MULTIPLY_FLOAT_OPERATION, MULTIPLY_FLOAT_K_OPERATION, right)
#undef WITH
  case DIVIDE_INT_OPERATION:
  case REMAINDER_INT_OPERATION:
    if (constant_int(w, it->c, &right) && right != 0 && right != -1) {
      it->op = it->op == DIVIDE_INT_OPERATION ? DIVIDE_INT_K_OPERATION
                                              : REMAINDER_INT_K_OPERATION;
      it->c = (uint32_t)right;
    }
    break;
  case STORE_N_OPERATION: {
    const Fact *value = fact(w, CONSTANT, it->c, it->size);
    if (value && (it->size == 4 || it->size == 1) && !it->has_pointers) {
      it->op = it->size == 4 ? STORE_INT_OPERATION : STORE_BYTE_OPERATION;
      it->c = (uint32_t)value->value;
    }
    break;
  }
  case COPY_N_OPERATION: {
    const Fact *value = fact(w, CONSTANT, it->b, it->size);
    if (value && it->size == 8) {
      it->op = WIDE_OPERATION;
      it->wide = value->value;
    } else if (value) {
      it->op = it->size == 4 ? INT_OPERATION : BYTE_OPERATION;
      it->b = (uint32_t)value->value;
    }
    break;
  }
  default:
    break;
  }
}

// A jump by the outcome of the comparison right before it becomes a jump that
// compares.
static void with_comparison(Writer *w, Step *it, int32_t before) {
  while (before >= 0 && w->steps[before].op == GONE_OPERATION)
    before--;
  bool wanted = it->op == JUMP_TRUE_OPERATION;
  if (before < 0)
    return;
  const Step *from = &w->steps[before];
  if (from->a != it->a || operations[from->op].form[0] != 'W' ||
      operations[from->op].form[1] != '1')
    return;
  uint32_t b = from->b, c = from->c;
  // What was compared has to be still there: a bool can stand where another one
  // was.
  const char *form = operations[from->op].form;
  for (int32_t k = 1; k < 3 && form[k * 2]; k++)
    if (form[k * 2] == 'R') {
      uint32_t at = *operand((Step *)from, k);
      if (overlap(from->a, from->a + 1, at,
                  at + bytes_of(from, form[k * 2 + 1])))
        return;
    }
  switch (from->op) {
#define RELATIONS(kind, not_less, not_less_or_equal, swaps)                    \
  case EQUAL_##kind##_OPERATION:                                               \
  case UNEQUAL_##kind##_OPERATION:                                             \
    it->op = (from->op == EQUAL_##kind##_OPERATION) == wanted                  \
                 ? JUMP_EQUAL_##kind##_OPERATION                               \
                 : JUMP_UNEQUAL_##kind##_OPERATION;                            \
    it->a = b;                                                                 \
    it->b = c;                                                                 \
    break;                                                                     \
  case LESS_##kind##_OPERATION:                                                \
  case LESS_OR_EQUAL_##kind##_OPERATION: {                                     \
    bool is_less = from->op == LESS_##kind##_OPERATION;                        \
    it->op = wanted    ? (is_less ? JUMP_LESS_##kind##_OPERATION               \
                                  : JUMP_LESS_OR_EQUAL_##kind##_OPERATION)     \
             : is_less ? not_less                                              \
                       : not_less_or_equal;                                    \
    it->a = wanted || !swaps ? b : c;                                          \
    it->b = wanted || !swaps ? c : b;                                          \
    break;                                                                     \
  }
    RELATIONS(INT, JUMP_LESS_OR_EQUAL_INT_OPERATION, JUMP_LESS_INT_OPERATION,
              true)
    RELATIONS(LONG, JUMP_LESS_OR_EQUAL_LONG_OPERATION, JUMP_LESS_LONG_OPERATION,
              true)
    RELATIONS(FLOAT, JUMP_NOT_LESS_FLOAT_OPERATION,
              JUMP_NOT_LESS_OR_EQUAL_FLOAT_OPERATION, false)
    RELATIONS(DOUBLE, JUMP_NOT_LESS_DOUBLE_OPERATION,
              JUMP_NOT_LESS_OR_EQUAL_DOUBLE_OPERATION, false)
#undef RELATIONS
  case EQUAL_INT_K_OPERATION:
  case UNEQUAL_INT_K_OPERATION:
    it->op = (from->op == EQUAL_INT_K_OPERATION) == wanted
                 ? JUMP_EQUAL_INT_K_OPERATION
                 : JUMP_UNEQUAL_INT_K_OPERATION;
    it->a = b;
    it->b = c;
    break;
  case IS_NULL_OPERATION:
  case IS_THERE_OPERATION:
    it->op = (from->op == IS_NULL_OPERATION) == wanted ? JUMP_NULL_OPERATION
                                                       : JUMP_THERE_OPERATION;
    it->a = b;
    break;
  case NOT_OPERATION:
    it->op = wanted ? JUMP_FALSE_OPERATION : JUMP_TRUE_OPERATION;
    it->a = b;
    break;
  default:
    break;
  }
}

static void jump_with_constant(Writer *w, Step *it, int32_t before) {
  int32_t value = 0;
  bool on_left = constant_int(w, it->a, &value);
  bool on_right = !on_left && constant_int(w, it->b, &value);
  uint16_t op;
  switch (it->op) {
  case JUMP_EQUAL_INT_OPERATION:
    op = JUMP_EQUAL_INT_K_OPERATION;
    break;
  case JUMP_UNEQUAL_INT_OPERATION:
    op = JUMP_UNEQUAL_INT_K_OPERATION;
    break;
  case JUMP_LESS_INT_OPERATION:
    op = on_left ? JUMP_GREATER_INT_K_OPERATION : JUMP_LESS_INT_K_OPERATION;
    // The end of nearly every loop over a list.
    while (before >= 0 && w->steps[before].op == GONE_OPERATION)
      before--;
    // The comparison stands in between, and will go.
    if (before > 0 && w->steps[before].op == LESS_INT_OPERATION &&
        w->steps[before].c == it->b) {
      before--;
      while (before >= 0 && w->steps[before].op == GONE_OPERATION)
        before--;
      const Step *count = before >= 0 ? &w->steps[before] : NULL;
      if (count && count->op == LOAD_N_OPERATION && count->size == 4 &&
          count->c == offsetof(TcsList, count) && count->a == it->b &&
          !overlap(count->a, count->a + 4, it->a, it->a + 4) &&
          !overlap(count->a, count->a + 4, count->b,
                   count->b + (uint32_t)sizeof(void *))) {
        it->op = JUMP_LESS_COUNT_OPERATION;
        it->b = count->b;
        return;
      }
    }
    break;
  case JUMP_LESS_OR_EQUAL_INT_OPERATION:
    op = on_left ? JUMP_GREATER_OR_EQUAL_INT_K_OPERATION
                 : JUMP_LESS_OR_EQUAL_INT_K_OPERATION;
    break;
  default:
    return;
  }
  if (!on_left && !on_right)
    return;
  it->op = op;
  if (on_left)
    it->a = it->b;
  it->b = (uint32_t)value;
}

// A jump whose outcome is known already.
static void decide(Writer *w, Step *it) {
  int32_t taken = -1;
  const Fact *value;
  int32_t number;
  switch (it->op) {
  case JUMP_TRUE_OPERATION:
  case JUMP_FALSE_OPERATION:
    value = fact(w, CONSTANT, it->a, 1);
    if (value)
      taken = (value->value != 0) == (it->op == JUMP_TRUE_OPERATION);
    break;
  case JUMP_EQUAL_INT_K_OPERATION:
  case JUMP_UNEQUAL_INT_K_OPERATION:
    if (constant_int(w, it->a, &number))
      taken =
          (number == (int32_t)it->b) == (it->op == JUMP_EQUAL_INT_K_OPERATION);
    break;
  case JUMP_NULL_OPERATION:
  case JUMP_THERE_OPERATION:
    if (fact(w, THERE, it->a, sizeof(void *)))
      taken = it->op == JUMP_THERE_OPERATION;
    break;
  default:
    break;
  }
  if (taken == 0) {
    w->labels[it->to].uses--;
    drop(it);
  }
  if (taken == 1) {
    it->op = JUMP_OPERATION;
    it->a = it->b = it->c = 0;
  }
}

// What is known at a jump holds behind it too when no other way leads there.
// `was` is where the number stood before it was looked up.
static void carry(Writer *w, const Step *it, uint32_t was) {
  Label *to = &w->labels[it->to];
  if (to->uses != 1)
    return;
  w->carried =
      grown(&w->reader, w->carried, &w->carried_space,
            (int64_t)w->carried_count + w->fact_count + 2, sizeof(Fact));
  Fact *facts = &w->carried[w->carried_count];
  int32_t count = 0;
  if (it->knows) {
    facts[count++] = (Fact){CONSTANT, was, 4, 0, (uint32_t)it->known};
    if (was != it->about)
      facts[count++] = (Fact){CONSTANT, it->about, 4, 0, (uint32_t)it->known};
  } else if (it->op == JUMP_EQUAL_INT_K_OPERATION) {
    facts[count++] = (Fact){CONSTANT, was, 4, 0, it->b};
    if (was != it->a)
      facts[count++] = (Fact){CONSTANT, it->a, 4, 0, it->b};
  } else if (it->op == JUMP_THERE_OPERATION) {
    facts[count++] = (Fact){THERE, was, sizeof(void *), 0, 0};
    if (was != it->a)
      facts[count++] = (Fact){THERE, it->a, sizeof(void *), 0, 0};
  }
  memcpy(facts + count, w->facts, (size_t)w->fact_count * sizeof(Fact));
  to->fact = w->carried_count;
  to->fact_count = count + w->fact_count;
  w->carried_count += to->fact_count;
}

static void forwards(Writer *w) {
  count_uses(w);
  w->fact_count = w->carried_count = 0;
  bool is_reached = true;
  for (int32_t i = 0; i < w->step_count; i++) {
    Step *it = &w->steps[i];
    if (it->op == GONE_OPERATION)
      continue;
    if (it->op == LABEL_OPERATION) {
      const Label *here = &w->labels[it->to];
      if (here->uses == 0) {
        drop(it);
        continue;
      }
      w->fact_count = 0;
      if (!is_reached && here->uses == 1 && here->fact_count) {
        w->fact_count =
            here->fact_count < FACTS ? here->fact_count : (int32_t)FACTS;
        memcpy(w->facts, &w->carried[here->fact],
               (size_t)w->fact_count * sizeof(Fact));
      }
      is_reached = true;
      continue;
    }
    if (!is_reached) {
      // The rows of a table stand behind the jump that reads them.
      if (it->op == TARGET_OPERATION && i > 0 &&
          (w->steps[i - 1].op == SWITCH_OPERATION ||
           w->steps[i - 1].op == TARGET_OPERATION)) {
        continue; // carry has seen it
      }
      if (is_jump(it))
        w->labels[it->to].uses--;
      drop(it);
      continue;
    }
    if (it->op == JUMP_TRUE_OPERATION || it->op == JUMP_FALSE_OPERATION)
      with_comparison(w, it, i - 1);
    uint32_t was = it->a;
    const char *form = operations[it->op].form;
    for (int32_t k = 0; k < 3 && form[k * 2]; k++)
      if (form[k * 2] == 'R') {
        uint32_t *from = operand(it, k);
        *from = came_from(w, *from, bytes_of(it, form[k * 2 + 1]));
      }
    if (is_jump(it)) {
      jump_with_constant(w, it, i - 1);
      decide(w, it);
      if (it->op == GONE_OPERATION)
        continue;
      if (it->knows) {
        was = it->about;
        it->about = came_from(w, it->about, 4);
      }
      carry(w, it, was);
      // The rows behind it are about the same number.
      if (it->op == SWITCH_OPERATION)
        for (int32_t k = i + 1;
             k < w->step_count && w->steps[k].op == TARGET_OPERATION; k++) {
          Step *row = &w->steps[k];
          uint32_t on = row->about;
          row->about = it->a;
          carry(w, row, on);
        }
    } else {
      with_constants(w, it);
    }
    int32_t value = 0;
    if (it->op == CHECK_CASE_OPERATION && constant_int(w, it->a, &value) &&
        value == (int32_t)it->b) {
      drop(it);
      continue;
    }
    if (it->op == CHECK_THERE_OPERATION &&
        fact(w, THERE, it->a, sizeof(void *))) {
      drop(it);
      continue;
    }
    if (it->op == COPY_N_OPERATION &&
        (it->a == it->b || came_from(w, it->a, it->size) == it->b)) {
      drop(it);
      continue;
    }
    Range set = set_by(it);
    if (set.end > set.at)
      forget(w, set.at, set.end);
    if (operations[it->op].traits & CALL)
      forget(w, it->b, UINT32_MAX);
    if (operations[it->op].traits & END)
      is_reached = false;
    switch (it->op) {
    case COPY_N_OPERATION:
      if (!overlap(it->a, it->a + it->size, it->b, it->b + it->size))
        learn(w, SAME, it->a, it->size, it->b, 0);
      break;
    case INT_OPERATION:
      learn(w, CONSTANT, it->a, 4, 0, it->b);
      break;
    case BYTE_OPERATION:
      learn(w, CONSTANT, it->a, 1, 0, it->b);
      break;
    case WIDE_OPERATION:
      learn(w, CONSTANT, it->a, 8, 0, it->wide);
      break;
    case POINTER_OPERATION:
      if (it->wide)
        learn(w, THERE, it->a, sizeof(void *), 0, 0);
      break;
    case CHECK_CASE_OPERATION:
    case JUMP_UNEQUAL_INT_K_OPERATION:
      learn(w, CONSTANT, it->a, 4, 0, it->b);
      break;
    case CHECK_THERE_OPERATION:
    case JUMP_NULL_OPERATION:
      learn(w, THERE, it->a, sizeof(void *), 0, 0);
      break;
    default:
      break;
    }
  }
}

// ---- Backwards: to where a value goes

static void mark(uint64_t *bits, uint32_t at, uint32_t end, bool on) {
  while (at < end) {
    uint32_t word = at / 64, from = at % 64;
    uint32_t count = 64 - from < end - at ? 64 - from : end - at;
    uint64_t mask = (count == 64 ? ~UINT64_C(0) : (UINT64_C(1) << count) - 1)
                    << from;
    if (on)
      bits[word] |= mask;
    else
      bits[word] &= ~mask;
    at += count;
  }
}

static bool is_live(const uint64_t *bits, uint32_t at, uint32_t end) {
  while (at < end) {
    uint32_t word = at / 64, from = at % 64;
    uint32_t count = 64 - from < end - at ? 64 - from : end - at;
    uint64_t mask = (count == 64 ? ~UINT64_C(0) : (UINT64_C(1) << count) - 1)
                    << from;
    if (bits[word] & mask)
      return true;
    at += count;
  }
  return false;
}

static uint64_t *live_at(Writer *w, int32_t to, int32_t words) {
  return w->live + (size_t)w->labels[to].live * (size_t)words;
}

static void join_live(uint64_t *into, const uint64_t *from, int32_t words) {
  for (int32_t i = 0; i < words; i++)
    into[i] |= from[i];
}

// What is read later, as it is before the step.
static void step_back(Writer *w, int32_t i, uint64_t *live, int32_t words) {
  const Step *it = &w->steps[i];
  int traits = operations[it->op].traits;
  bool is_row = i + 1 < w->step_count && w->steps[i + 1].op == TARGET_OPERATION;
  if (traits & END && !is_row)
    memset(live, 0, (size_t)words * sizeof(uint64_t));
  if (is_jump(it))
    join_live(live, live_at(w, it->to, words), words);
  Range set = set_by(it);
  if (traits & PURE && !is_live(live, set.at, set.end))
    return;
  mark(live, set.at, set.end, false);
  if (traits & CALL) {
    mark(live, it->b, w->extent, false);
    mark(live, it->b + (uint32_t)sizeof(Frame), it->b + it->taken, true);
  }
  const char *form = operations[it->op].form;
  for (int32_t k = 0; k < 3 && form[k * 2]; k++)
    if (form[k * 2] == 'R') {
      uint32_t at = *operand((Step *)it, k);
      mark(live, at, at + bytes_of(it, form[k * 2 + 1]), true);
    }
}

// A part of what the BEGIN is about is now made earlier, by the step number
// `first`. So the BEGIN goes in front of that one, unless what stood there
// before is read in between: then it is left out, for it only says what is not
// needed.
static void begin_before(Writer *w, int32_t at, int32_t first, uint32_t to,
                         uint32_t to_end) {
  Step it = w->steps[at];
  drop(&w->steps[at]);
  for (int32_t i = first; i < at; i++) {
    const Step *other = &w->steps[i];
    const char *form = operations[other->op].form;
    if (operations[other->op].traits & CALL &&
        overlap(other->b, other->b + other->taken, it.a, it.a + it.size))
      return;
    for (int32_t k = 0; k < 3 && form[k * 2]; k++) {
      if (form[k * 2] != 'R')
        continue;
      uint32_t read = *operand((Step *)other, k);
      uint32_t end = read + bytes_of(other, form[k * 2 + 1]);
      if (overlap(read, end, it.a, it.a + it.size) &&
          (i == first || read < to || end > to_end))
        return;
    }
  }
  memmove(&w->steps[first + 1], &w->steps[first],
          (size_t)(at - first) * sizeof(Step));
  w->steps[first] = it;
}

// The value that the copy number `at` takes from T to D was made not far
// before, and nobody else needs it: then it is made in D at once.
static bool join_copy(Writer *w, int32_t at, const uint64_t *live) {
  Step *the_copy = &w->steps[at];
  uint32_t size = the_copy->size;
  uint32_t to = the_copy->a, to_end = to + size;
  uint32_t from = the_copy->b, from_end = from + size;
  if (the_copy->is_kept || is_live(live, from, from_end) ||
      overlap(to, to_end, from, from_end))
    return false;
  int32_t first = -1;
  int32_t looked = 0;
  for (int32_t i = at - 1; i >= 0 && first < 0; i--) {
    const Step *it = &w->steps[i];
    if (it->op == GONE_OPERATION)
      continue;
    if (++looked > LOOK_BACK || it->op == LABEL_OPERATION || is_jump(it) ||
        operations[it->op].traits & END)
      return false;
    Range set = set_by(it);
    bool is_all = set.at == from && set.end == from_end;
    if (it->op == BEGIN_OPERATION && set.at <= from && set.end >= from_end)
      is_all = true;
    if (set.end > set.at) {
      if (!is_all && overlap(set.at, set.end, from, from_end) &&
          (set.at < from || set.end > from_end))
        return false;
      if (overlap(set.at, set.end, to, to_end) && it->op != BEGIN_OPERATION)
        return false;
    }
    // The frame of a call lies there. Only what it gives back comes later.
    if (operations[it->op].traits & CALL && !is_all &&
        (to_end > it->b || from_end > it->b))
      return false;
    const char *form = operations[it->op].form;
    for (int32_t k = 0; k < 3 && form[k * 2]; k++) {
      if (form[k * 2] != 'R')
        continue;
      uint32_t read = *operand((Step *)it, k);
      uint32_t end = read + bytes_of(it, form[k * 2 + 1]);
      if (overlap(read, end, to, to_end) && !is_all)
        return false;
      if (!is_all && overlap(read, end, from, from_end) &&
          (read < from || end > from_end))
        return false;
    }
    if (is_all)
      first = i;
  }
  if (first < 0)
    return false;
  // What C writes must not lie where its arguments are.
  if (w->steps[first].op == CALL_EXTERNAL_OPERATION)
    for (int32_t i = first - 1;
         i >= 0 && (w->steps[i].op == ARGUMENT_OPERATION ||
                    w->steps[i].op == GONE_OPERATION);
         i--)
      if (w->steps[i].op == ARGUMENT_OPERATION &&
          overlap(w->steps[i].a, w->steps[i].a + w->steps[i].size, to, to_end))
        return false;
  for (int32_t i = first; i < at; i++) {
    Step *it = &w->steps[i];
    const char *form = operations[it->op].form;
    if (it->op == BEGIN_OPERATION) {
      if (overlap(it->a, it->a + it->size, to, to_end))
        begin_before(w, i, first, to, to_end);
      else if (i == first && it->a == from && it->size == size)
        it->a = to;
      continue;
    }
    for (int32_t k = 0; k < 3 && form[k * 2]; k++) {
      if (form[k * 2] != 'R' && form[k * 2] != 'W')
        continue;
      if (i == first && form[k * 2] == 'R')
        continue; // what stood there before
      uint32_t *place = operand(it, k);
      if (*place >= from && *place + bytes_of(it, form[k * 2 + 1]) <= from_end)
        *place += to - from;
    }
  }
  drop(the_copy);
  return true;
}

// Loads no more than what is read later.
static void load_less(Step *it, const uint64_t *live) {
  if (it->op != COPY_N_OPERATION && it->op != LOAD_N_OPERATION &&
      it->op != LOAD_STATIC_N_OPERATION && it->op != ITEM_PART_N_OPERATION)
    return;
  uint32_t low = 0, high = it->size;
  while (low < high && !is_live(live, it->a + low, it->a + low + 1))
    low++;
  while (high > low && !is_live(live, it->a + high - 1, it->a + high))
    high--;
  if (high - low == it->size)
    return;
  if (it->op == ITEM_PART_N_OPERATION) {
    // Only these sizes can begin inside of an item.
    static const uint32_t sizes[] = {1, 4, 8, 12, 16};
    uint32_t size = 0;
    for (int32_t i = 0; i < 5 && size == 0; i++)
      if (sizes[i] >= high - low)
        size = sizes[i];
    if (size == 0 || size > it->size || it->d > 0xFFFF)
      return;
    if (low + size > it->size)
      low = it->size - size;
    high = low + size;
    it->part += low;
  } else if (it->op == LOAD_N_OPERATION) {
    it->c += low;
  } else {
    it->b += low;
  }
  it->a += low;
  it->size = high - low;
}

// The rows of the labels, and whether there is a jump back.
static bool find_labels(Writer *w, int32_t *rows) {
  bool has_loops = false;
  for (int32_t i = 0; i < w->label_count; i++) {
    w->labels[i].live = -1;
    w->labels[i].is_loop = false;
  }
  for (int32_t i = 0; i < w->step_count; i++) {
    const Step *it = &w->steps[i];
    if (it->op == LABEL_OPERATION)
      w->labels[it->to].live = (*rows)++;
    else if (is_jump(it) && w->labels[it->to].live >= 0)
      has_loops = w->labels[it->to].is_loop = true;
  }
  return has_loops;
}

// What is read behind each label, by way of the jumps back too.
static void find_live(Writer *w, uint64_t *live, int32_t words) {
  for (bool again = true; again;) {
    again = false;
    memset(live, 0, (size_t)words * sizeof(uint64_t));
    for (int32_t i = w->step_count - 1; i >= 0; i--) {
      const Step *it = &w->steps[i];
      if (it->op != LABEL_OPERATION) {
        step_back(w, i, live, words);
        continue;
      }
      uint64_t *here = live_at(w, it->to, words);
      bool is_new = false;
      for (int32_t k = 0; k < words; k++) {
        is_new |= (live[k] & ~here[k]) != 0;
        here[k] |= live[k];
      }
      again |= is_new && w->labels[it->to].is_loop;
    }
  }
}

static void backwards(Writer *w) {
  find_extent(w);
  int32_t rows = 0;
  bool has_loops = find_labels(w, &rows);
  int32_t words = (int32_t)(w->extent / 64 + 1);
  if (w->extent > MOST_JOINED || (int64_t)words * (rows + 1) * 64 > MOST_BITS)
    return;
  size_t whole = (size_t)words * (size_t)(rows + 1);
  w->live = grown(&w->reader, w->live, &w->live_space, (int64_t)whole,
                  sizeof(uint64_t));
  memset(w->live, 0, whole * sizeof(uint64_t));
  uint64_t *live = w->live + (size_t)rows * (size_t)words;
  if (has_loops)
    find_live(w, live, words);
  memset(live, 0, (size_t)words * sizeof(uint64_t));
  for (int32_t i = w->step_count - 1; i >= 0; i--) {
    Step *it = &w->steps[i];
    if (it->op == GONE_OPERATION)
      continue;
    if (it->op == LABEL_OPERATION) {
      if (!has_loops) // Every jump to it is still to come.
        memcpy(live_at(w, it->to, words), live,
               (size_t)words * sizeof(uint64_t));
      continue;
    }
    Range set = set_by(it);
    if (operations[it->op].traits & PURE && !is_live(live, set.at, set.end)) {
      // A BEGIN says where a value starts to be made, also when each byte of it
      // is set later.
      if (it->op != BEGIN_OPERATION)
        drop(it);
      continue;
    }
    load_less(it, live);
    if (it->op == COPY_N_OPERATION && join_copy(w, i, live))
      continue;
    step_back(w, i, live, words);
  }
}

static void squeeze(Writer *w) {
  int32_t kept = 0;
  for (int32_t i = 0; i < w->step_count; i++)
    if (w->steps[i].op != GONE_OPERATION)
      w->steps[kept++] = w->steps[i];
  w->step_count = kept;
}

// ---- Steps to Code

static Operation sized(const Step *it) {
  // By how much the one with N stands behind the others.
  uint32_t back = it->size == 1    ? 5
                  : it->size == 4  ? 4
                  : it->size == 8  ? 3
                  : it->size == 12 ? 2
                  : it->size == 16 ? 1
                                   : 0;
  switch (it->op) {
  case STORE_N_OPERATION:
    if (it->has_pointers)
      return it->size == sizeof(void *) ? STORE_POINTER_OPERATION
                                        : STORE_POINTERS_OPERATION;
    break;
  case SET_ITEM_N_OPERATION:
    if (it->has_pointers)
      return it->size == sizeof(void *) ? SET_ITEM_POINTER_OPERATION
                                        : SET_ITEM_POINTERS_OPERATION;
    break;
  case ADD_ITEM_N_OPERATION:
    if (it->has_pointers)
      return it->size == sizeof(void *) ? ADD_ITEM_POINTER_OPERATION
                                        : ADD_ITEM_POINTERS_OPERATION;
    break;
  case ITEM_PART_N_OPERATION:
    if (it->size == it->d)
      return (Operation)(ITEM_N_OPERATION - back);
    break;
  case COPY_N_OPERATION:
  case LOAD_STATIC_N_OPERATION:
  case STORE_STATIC_N_OPERATION:
  case LOAD_N_OPERATION:
  case RETURN_N_OPERATION:
    break;
  default:
    return (Operation)it->op;
  }
  return (Operation)(it->op - back);
}

static Code *add_code(Writer *w, const Step *it, Operation op) {
  if (w->code_count == w->code_space || w->code_count == w->spot_of_space) {
    int64_t need = (int64_t)w->code_count + 1;
    w->code = grown(&w->reader, w->code, &w->code_space, need, sizeof(Code));
    w->spot_of =
        grown(&w->reader, w->spot_of, &w->spot_of_space, need, sizeof(int32_t));
  }
  w->spot_of[w->code_count] = it->spot;
  Code *code = &w->code[w->code_count++];
  set_op(code, op);
  code->a = it->a;
  code->b = it->b;
  code->c = it->c;
  code->d = it->d;
  return code;
}

static bool is_next(const Writer *w, int32_t i, int32_t to) {
  for (i++; i < w->step_count; i++) {
    if (w->steps[i].op != LABEL_OPERATION && w->steps[i].op != BEGIN_OPERATION)
      return false;
    if (w->steps[i].op == LABEL_OPERATION && w->steps[i].to == to)
      return true;
  }
  return false;
}

// What it needs of the stack.
static uint32_t emit(Writer *w) {
  w->code_count = 0;
  find_extent(w);
  uint32_t array = w->extent, need = w->extent;
  // First with labels in the place of jumps, whose Code is written down in `at`
  // of the steps.
  for (int32_t i = 0; i < w->step_count; i++) {
    const Step *it = &w->steps[i];
    if (it->op == LABEL_OPERATION) {
      w->labels[it->to].at = w->code_count;
      continue;
    }
    if (it->op == BEGIN_OPERATION || it->op == GONE_OPERATION ||
        it->op == ARGUMENT_OPERATION ||
        (it->op == JUMP_OPERATION && is_next(w, i, it->to)))
      continue;
    Operation op = sized(it);
    Code *code = add_code(w, it, op);
    const char *form = operations[op].form;
    for (int32_t k = 0; is_jump(it) && k < 4 && form[k * 2]; k++)
      if (form[k * 2] == 'J')
        *(k == 0   ? &code->a
          : k == 1 ? &code->b
          : k == 2 ? &code->c
                   : &code->d) = (uint32_t)it->to;
    switch (it->op) {
    case WIDE_OPERATION:
    case POINTER_OPERATION:
    case NEW_FUNC_OPERATION:
    case CALL_FUNCTION_OPERATION:
      set_wide(code, it->wide);
      break;
    case ITEM_PART_N_OPERATION:
      code->d = it->d | (op >= ITEM_PART_1_OPERATION ? it->part << 16 : 0);
      break;
    case COPY_N_OPERATION:
    case LOAD_STATIC_N_OPERATION:
    case STORE_STATIC_N_OPERATION:
    case LOAD_N_OPERATION:
    case STORE_N_OPERATION:
    case SET_ITEM_N_OPERATION:
    case ADD_ITEM_N_OPERATION:
    case INSERT_OPERATION:
    case RETURN_N_OPERATION:
    case NEW_BOX_OPERATION:
    case NEW_LIST_OPERATION:
      code->d = it->size;
      break;
    case CALL_EXTERNAL_OPERATION: {
      code->b = array;
      if (it->size == 0)
        code->a = 0;
      uint32_t end = array + it->c * (uint32_t)sizeof(void *);
      if (end > need)
        need = end;
      int32_t first = i;
      for (uint32_t left = it->c; left > 0;)
        left -= w->steps[--first].op == ARGUMENT_OPERATION;
      for (; first < i; first++)
        if (w->steps[first].op == ARGUMENT_OPERATION)
          add_code(w, &w->steps[first], ARGUMENT_OPERATION);
      break;
    }
    default:
      break;
    }
  }
  // Then each jump gets how far it is.
  int32_t at = 0;
  for (int32_t i = 0; i < w->step_count; i++) {
    const Step *it = &w->steps[i];
    if (it->op == LABEL_OPERATION || it->op == BEGIN_OPERATION ||
        it->op == GONE_OPERATION ||
        (it->op == JUMP_OPERATION && is_next(w, i, it->to)))
      continue;
    if (is_jump(it)) {
      const char *form = operations[it->op].form;
      Code *code = &w->code[at];
      for (int32_t k = 0; k < 4 && form[k * 2]; k++)
        if (form[k * 2] == 'J')
          *(k == 0   ? &code->a
            : k == 1 ? &code->b
            : k == 2 ? &code->c
                     : &code->d) = (uint32_t)(w->labels[it->to].at - at);
    }
    at++;
  }
  return aligned(need, 8);
}

// ---- What a function that is watched does besides

static int32_t add_text(Writer *w, const char *text, int32_t count) {
  int32_t at = w->text_count;
  w->text =
      grown(&w->reader, w->text, &w->text_space, (int64_t)at + count + 1, 1);
  memcpy(w->text + at, text, (size_t)count);
  w->text[at + count] = 0;
  w->text_count += count + 1;
  return at;
}

static void read_names(Writer *w) {
  const Routine *routine = w->routine;
  w->names = grown(&w->reader, w->names, &w->name_space,
                   routine->register_count, sizeof(int32_t));
  Reader reader = w->reader;
  reader.at = routine->registers;
  for (int32_t i = 0; i < routine->register_count; i++) {
    int32_t count = read_count(&reader);
    w->names[i] = add_text(w, (const char *)reader.at, count);
    reader.at += count;
    read_int(&reader);
  }
}

static const char *name_of(const Writer *w, int32_t number) {
  return w->text + w->names[number];
}

// Where a loop begins again, its statement is there again.
static void find_again(Writer *w) {
  int32_t count = w->routine->instruction_count;
  w->is_again =
      grown(&w->reader, w->is_again, &w->again_space, count, sizeof(bool));
  memset(w->is_again, 0, (size_t)count * sizeof(bool));
  for (int32_t i = 0; i < count; i++) {
    const Instruction *it = &w->instructions[i];
    int32_t to = it->kind == JUMP_OP      ? it->v[0]
                 : it->kind == JUMP_IF_OP ? it->v[2]
                                          : count;
    if (to >= 0 && to <= i)
      w->is_again[to] = true;
  }
}

static void begin_watched(Writer *w) {
  const Routine *routine = w->routine;
  const Function *function = w->function;
  read_names(w);
  find_again(w);
  for (int32_t i = 0; i < routine->parameter_count && !w->self; i++)
    if (strcmp(name_of(w, i), "this") == 0 &&
        type_at(w, routine->types[i])->kind == TCS_CLASS)
      w->self = place(w, i);
  // Whoever looks at a register before it is set finds nothing there.
  uint32_t from = function->keep_size ? function->keep_at + function->keep_size
                                      : function->taken;
  if (from < function->frame_size)
    simple(w, ZERO_FRAME_OPERATION, from, function->frame_size - from, 0);
}

static void mark_statement(Writer *w) {
  w->marks = grown(&w->reader, w->marks, &w->mark_space,
                   (int64_t)w->mark_count + 1, sizeof(int32_t));
  w->mark = w->mark_count++;
  w->marks[w->mark] = w->spot;
  simple(w, MARK_OPERATION, (uint32_t)w->mark, w->self, 0);
}

static void note_value(Writer *w, const char *name, int32_t number) {
  const TcsType *type = any(w, number);
  if (type->kind == TCS_FUNC || type->kind == TCS_NONE ||
      (type->kind == TCS_MAYBE && type->of->kind == TCS_FUNC) ||
      w->values_size + type->size > MOST_VALUES)
    return;
  int64_t need = (int64_t)w->site_count + 1;
  w->sites = grown(&w->reader, w->sites, &w->site_space, need, sizeof(Site));
  w->site_names = grown(&w->reader, w->site_names, &w->site_name_space, need,
                        sizeof(int32_t));
  w->sites[w->site_count] = (Site){.spot = w->spot, .type = type};
  bool is_own = name >= w->text && name < w->text + w->text_count;
  w->site_names[w->site_count] = is_own
                                     ? (int32_t)(name - w->text)
                                     : add_text(w, name, (int32_t)strlen(name));
  simple(w, VALUE_OPERATION, (uint32_t)w->site_count++, place(w, number), 0)
      ->size = type->size;
  w->values_size += aligned(type->size, 8);
}

// Behind an instruction: what it has put where the writer can see it, and that
// the statement goes on after a call.
static void watch_instruction(Writer *w, const Instruction *it, int32_t into) {
  const int32_t *v = it->v;
  switch (it->kind) {
  case NEW_OBJECT_OP:
  case CALL_OP:
  case CALL_EXTERNAL_OP:
  case CALL_INTERFACE_OP:
  case CALL_FUNC_OP:
    simple(w, MARK_AGAIN_OPERATION, (uint32_t)w->mark, w->self, 0);
    break;
  case STORE_STATIC_OP:
    note_value(w, w->program->base.statics[v[0]].name, v[1]);
    break;
  case STORE_FIELD_OP:
    note_value(w, member(w, any(w, v[0]), v[1])->name, v[2]);
    break;
  case STORE_ITEM_OP:
    note_value(w, "[]", v[2]);
    break;
  default:
    break;
  }
  if (into >= 0 && name_of(w, into)[0])
    note_value(w, name_of(w, into), into);
}

// ---- A function

static void read_all(Writer *w) {
  int32_t count = w->routine->instruction_count;
  w->instructions = grown(&w->reader, w->instructions, &w->instruction_space,
                          count, sizeof(Instruction));
  w->lists.count = 0;
  Reader reader = w->reader;
  reader.at = w->routine->instructions;
  for (int32_t i = 0; i < count; i++)
    read_instruction(&reader, &w->instructions[i], &w->lists);
}

static void begin_function(Writer *w, Function *function) {
  const Routine *routine = w->program->routines[function->number];
  int32_t count = routine->instruction_count;
  w->function = function;
  w->routine = routine;
  w->reader.end = routine->batch->end;
  w->step_count = w->label_count = w->spot_count = w->depth = 0;
  w->inside_count = w->other_count = 0;
  w->read_count = w->target_count = 0;
  w->text_count = w->mark_count = w->site_count = 0;
  w->values_size = w->self = 0;
  const Shape *of = routine->parameter_count == 1
                        ? w->program->shapes[routine->types[0]]
                        : NULL;
  w->is_maker = of && of->kind == TCS_CLASS && of->maker == function->number;
  w->uses = grown(&w->reader, w->uses, &w->use_space, count, sizeof(Use));
  w->edges = grown(&w->reader, w->edges, &w->edge_space, (int64_t)count * 2,
                   sizeof(int32_t));
  w->made = grown(&w->reader, w->made, &w->made_space, routine->register_count,
                  sizeof(int32_t));
  w->bit_count = routine->register_count;
  for (int32_t i = 0; i < routine->register_count; i++)
    w->made[i] = -1;
  if (w->is_maker)
    give_bits(w, 0);
  read_all(w);
  // Which registers new objects come into has to be known before the first
  // store.
  for (int32_t i = 0; i < count; i++)
    if (w->instructions[i].kind == NEW_OBJECT_OP) {
      of_kind(w, w->instructions[i].v[0], TCS_CLASS, "an object");
      give_bits(w, w->instructions[i].v[0]);
    }
  if (!function->offsets)
    laid_out(w, function->number, function->keeps);
}

// The steps of the function, as few as they can be.
static void write_steps(Writer *w, Function *function) {
  begin_function(w, function);
  const Routine *routine = w->routine;
  int32_t count = routine->instruction_count;
  uint32_t storage = function->frame_size;
  w->out = func_space(w);
  new_labels(w, count);
  Reader places = w->reader;
  places.at = routine->places;
  if (w->is_watched)
    begin_watched(w);
  for (int32_t i = 0; i < count; i++) {
    const Instruction *it = &w->instructions[i];
    int32_t before = i ? w->spot : -1;
    Spot spot = {.function = function->number, .caller = -1};
    spot.start = read_int(&places);
    spot.end = read_int(&places);
    w->spot = add_spot(w, &spot);
    w->use = &w->uses[i];
    *w->use = (Use){.into = -1, .read = w->read_count, .object = -1};
    label(w, i);
    if (w->is_watched && (w->spot != before || w->is_again[i]))
      mark_statement(w);
    write_instruction(w, it, &storage);
    if (w->is_watched)
      watch_instruction(w, it, w->use->into);
    edges(w, it, i);
  }
  if (count == 0 || w->edges[count * 2 - 2] == -1)
    bad(&w->reader, "%s goes on behind its last instruction", routine->name);
  check_uses(w);
  for (int32_t i = 0; w->joins && i < 2; i++) {
    forwards(w);
    squeeze(w);
    backwards(w);
    squeeze(w);
  }
}

// ---- What is left of it

// One piece of memory for several things. Without memory it is only measured.
typedef struct Parts {
  char *memory;
  size_t size;
} Parts;

static void *part(Parts *parts, int64_t count, size_t size) {
  void *at = parts->memory ? parts->memory + parts->size : NULL;
  parts->size += ((size_t)count * size + 7) & ~(size_t)7;
  return at;
}

static void put_numbers(int32_t *to, const int32_t *from, int32_t count) {
  if (count)
    memcpy(to, from, (size_t)count * sizeof(int32_t));
}

static Written *place_written(const Writer *w, Parts *parts, char **values) {
  Written at = {.code_count = w->code_count,
                .spot_count = w->spot_count,
                .inside_count = w->inside_count,
                .other_count = w->inside_count + w->other_count,
                .mark_count = w->mark_count,
                .site_count = w->site_count};
  Written *written = part(parts, 1, sizeof(Written));
  at.code = part(parts, (int64_t)w->code_count + 1, sizeof(Code));
  at.spot_of = part(parts, w->code_count, sizeof(int32_t));
  at.spots = part(parts, w->spot_count, sizeof(Spot));
  at.others = part(parts, at.other_count, sizeof(int32_t));
  at.marks = part(parts, w->mark_count, sizeof(Mark));
  at.sites = part(parts, w->site_count, sizeof(Site));
  *values = part(parts, w->values_size, 1);
  if (w->is_watched) {
    at.names = part(parts, w->routine->register_count, sizeof(const char *));
    at.text = part(parts, w->text_count, 1);
  }
  if (written)
    *written = at;
  return written;
}

static void fill_watched(const Writer *w, Written *to, char *values) {
  int32_t number = w->function->number;
  if (w->text_count)
    memcpy(to->text, w->text, (size_t)w->text_count);
  for (int32_t i = 0; i < w->routine->register_count; i++)
    to->names[i] = to->text + w->names[i];
  for (int32_t i = 0; i < w->mark_count; i++)
    to->marks[i] = (Mark){.spot = w->marks[i], .function = number};
  for (int32_t i = 0; i < w->site_count; i++) {
    to->sites[i] = w->sites[i];
    to->sites[i].function = number;
    to->sites[i].name = to->text + w->site_names[i];
    to->sites[i].value = values;
    values += aligned(w->sites[i].type->size, 8);
  }
  for (int32_t i = 0; i < to->code_count; i++) {
    Code *code = &to->code[i];
    if (is_op(code, MARK_OPERATION) || is_op(code, MARK_AGAIN_OPERATION))
      set_wide(code, (uintptr_t)&to->marks[code->a]);
    if (is_op(code, VALUE_OPERATION))
      set_wide(code, (uintptr_t)&to->sites[code->a]);
  }
}

static void write_code(Writer *w) {
  uint32_t need = emit(w);
  Parts parts = {0};
  char *values;
  place_written(w, &parts, &values);
  parts.memory = calloc(1, parts.size);
  parts.size = 0;
  if (!parts.memory)
    bad(&w->reader, "out of memory");
  Written *written = place_written(w, &parts, &values);
  memcpy(written->code, w->code, (size_t)w->code_count * sizeof(Code));
  put_numbers(written->spot_of, w->spot_of, w->code_count);
  memcpy(written->spots, w->spots, (size_t)w->spot_count * sizeof(Spot));
  put_numbers(written->others, w->inside, w->inside_count);
  put_numbers(written->others + w->inside_count, w->others, w->other_count);
  if (w->is_watched)
    fill_watched(w, written, values);
  Function *function = w->function;
  Code *owner = &written->code[w->code_count];
  set_op(owner, OWNER_OPERATION);
  set_wide(owner, (uintptr_t)function);
  function->written = written;
  function->code = written->code;
  function->need = need;
  if (w->is_watched)
    vm_set_breaks(w->vm, written);
}

static Body *place_body(const Writer *w, Parts *parts, bool has_steps) {
  Body at = {.step_count = has_steps ? w->step_count : 0,
             .extent = w->extent,
             .depth = w->depth,
             .spot_count = has_steps ? w->spot_count : 0,
             .inside_count = w->inside_count,
             .other_count = w->inside_count + w->other_count};
  Body *body = part(parts, 1, sizeof(Body));
  at.spots = part(parts, at.spot_count, sizeof(Spot));
  at.others = part(parts, at.other_count, sizeof(int32_t));
  if (has_steps)
    at.steps = part(parts, at.step_count, sizeof(Step));
  if (body)
    *body = at;
  return body;
}

// NULL without memory.
static Body *keep_body(Writer *w, bool is_good) {
  int32_t count = 0;
  for (int32_t i = 0; i < w->step_count; i++)
    count +=
        w->steps[i].op != BEGIN_OPERATION && w->steps[i].op != LABEL_OPERATION;
  bool has_steps = is_good && count <= MOST_INLINE;
  Parts parts = {0};
  place_body(w, &parts, has_steps);
  parts.memory = calloc(1, parts.size);
  parts.size = 0;
  if (!parts.memory)
    return NULL;
  Body *body = place_body(w, &parts, has_steps);
  put_numbers(body->others, w->inside, w->inside_count);
  put_numbers(body->others + w->inside_count, w->others, w->other_count);
  if (!has_steps)
    return body;
  memcpy(body->spots, w->spots, (size_t)w->spot_count * sizeof(Spot));
  memcpy(body->steps, w->steps, (size_t)w->step_count * sizeof(Step));
  // Only the labels that are still there, numbered anew.
  for (int32_t i = 0; i < w->step_count; i++)
    if (w->steps[i].op == LABEL_OPERATION)
      w->labels[w->steps[i].to].live = body->label_count++;
  for (int32_t i = 0; i < w->step_count; i++)
    if (w->steps[i].to >= 0)
      body->steps[i].to = w->labels[w->steps[i].to].live;
  return body;
}

// ---- Writers

// The one that writes what goes into the function of `outer`, or the first one.
static Writer *writer_in(Vm *vm, Writer *outer) {
  Writer **at = outer ? &outer->inner : &vm->writer;
  if (!*at)
    *at = calloc(1, sizeof(Writer));
  if (*at)
    (*at)->level = outer ? outer->level + 1 : 0;
  return *at;
}

static void begin_writer(Writer *w, Vm *vm, jmp_buf *back, char *why) {
  w->reader = (Reader){.back = back, .why = why};
  w->vm = vm;
  w->program = vm->program;
  w->types = vm->program->base.types;
  w->is_watched = false;
  w->joins = true;
}

static bool try_body(Writer *w, Vm *vm, Function *function) {
  jmp_buf back;
  char why[WHY];
  begin_writer(w, vm, &back, why);
  if (setjmp(back) != 0)
    return false;
  write_steps(w, function);
  find_extent(w);
  return true;
}

static const Body *body_of(Writer *w, Function *function) {
  if (!w->joins)
    return NULL;
  if (!function->body) {
    const Routine *routine = w->program->routines[function->number];
    if (w->level == MOST_DEEP || routine->instruction_count > MOST_READ ||
        vm_is_watched(w->vm, function->number))
      return NULL;
    Writer *inner = writer_in(w->vm, w);
    if (!inner)
      return NULL;
    function->body = &being_made;
    function->body = keep_body(inner, try_body(inner, w->vm, function));
  }
  return function->body && function->body->steps ? function->body : NULL;
}

static bool say_no_memory(char *why) {
  strcpy(why, "out of memory");
  return false;
}

bool vm_write(Vm *vm, Function *function, char *why) {
  Writer *w = writer_in(vm, NULL);
  if (!w)
    return say_no_memory(why);
  jmp_buf back;
  begin_writer(w, vm, &back, why);
  w->is_watched = vm_is_watched(vm, function->number);
  w->joins = !w->is_watched;
  if (setjmp(back) != 0)
    return false;
  write_steps(w, function);
  write_code(w);
  return true;
}

Function *vm_callable(Vm *vm, int32_t number, char *why) {
  if (number >= 0 && number < vm->function_count) {
    Function *function = function_at(vm, number);
    if (function->keeps == 0 && function->offsets)
      return function;
  }
  Writer *w = writer_in(vm, NULL);
  if (!w) {
    say_no_memory(why);
    return NULL;
  }
  jmp_buf back;
  begin_writer(w, vm, &back, why);
  if (setjmp(back) != 0)
    return NULL;
  return laid_out(w, number, 0);
}

static void free_writers(Writer *w) {
  while (w) {
    void *all[] = {
        w->instructions, w->lists.all, w->steps,  w->labels,  w->spots,
        w->moved,        w->inside,    w->others, w->carried, w->live,
        w->uses,         w->reads,     w->edges,  w->targets, w->made,
        w->blocks,       w->bits,      w->code,   w->spot_of, w->is_again,
        w->names,        w->text,      w->marks,  w->sites,   w->site_names};
    for (size_t i = 0; i < sizeof all / sizeof all[0]; i++)
      free(all[i]);
    Writer *inner = w->inner;
    free(w);
    w = inner;
  }
}

// ---- All functions

static void forget_code_of(Function *function) {
  if (function->written)
    for (int32_t i = 0; i < function->written->site_count; i++)
      free(function->written->sites[i].text.bytes);
  free(function->written);
  free(function->body);
  function->written = NULL;
  function->body = NULL;
  function->code = &function->first;
  function->need =
      aligned(function->keep_size ? function->keep_at + function->keep_size
                                  : function->taken,
              8);
}

static void forget_registers_of(Function *function) {
  free(function->offsets);
  function->offsets = NULL;
}

static void forget_function(Function *function) {
  forget_code_of(function);
  forget_registers_of(function);
  function->keeps = -1;
  function->is_lambda = false;
}

void vm_forget_code(Vm *vm) {
  for (int32_t i = 0; i < vm->function_count; i++)
    forget_code_of(function_at(vm, i));
}

static bool more_functions(Vm *vm, int32_t count) {
  int32_t pieces = (vm->function_count + FUNCTIONS - 1) / FUNCTIONS;
  int32_t need = (int32_t)(((int64_t)count + FUNCTIONS - 1) / FUNCTIONS);
  if (need <= pieces)
    return true;
  Function **functions =
      realloc(vm->functions, (size_t)need * sizeof(Function *));
  if (!functions)
    return false;
  vm->functions = functions;
  for (; pieces < need; pieces++) {
    Function *piece = calloc(FUNCTIONS, sizeof(Function));
    if (!piece)
      return false;
    functions[pieces] = piece;
    for (int32_t i = 0; i < FUNCTIONS; i++) {
      Function *function = &piece[i];
      function->number = vm->function_count++;
      function->keeps = -1;
      set_op(&function->first, WRITE_OPERATION);
      set_wide(&function->first, (uintptr_t)function);
      function->code = &function->first;
    }
  }
  return true;
}

static int32_t least(int32_t a, int32_t b) { return a < b ? a : b; }

// Code names types by their numbers, and has their layout in it. Whether one of
// the types is laid out as it was, so far as that does not come from the types
// of its members.
static bool has_same_layout(const Program *was, const Program *now, int32_t i) {
  const TcsType *one = &was->base.types[i], *other = &now->base.types[i];
  if (was->shapes[i] != now->shapes[i] || one->size != other->size ||
      one->align != other->align || one->object_size != other->object_size ||
      was->types->first_method[i] != now->types->first_method[i])
    return false;
  for (int32_t k = 0; k < one->member_count && one->kind != TCS_INTERFACE; k++)
    if (one->members[k].offset != other->members[k].offset)
      return false;
  return true;
}

// Whether a value or an item of the type has something of another type in it.
static bool holds_other(const Program *now, const bool *is_other, int32_t i) {
  const TcsType *type = &now->base.types[i], *all = now->base.types;
  if (type->kind == TCS_LIST)
    return is_other[type->of - all];
  if (type->kind != TCS_VALUE && type->kind != TCS_MAYBE &&
      type->kind != TCS_UNION)
    return false;
  for (int32_t k = 0; k < type->member_count; k++)
    if (is_other[type->members[k].type - all])
      return true;
  return false;
}

// The types on which no code can count any more. NULL without memory.
static bool *other_types(const Program *was, const Program *now) {
  int32_t before = was->base.type_count, count = now->base.type_count;
  bool *is_other = calloc((size_t)(before > count ? before : count) + 1, 1);
  if (!is_other || was->types == now->types)
    return is_other;
  for (int32_t i = 0; i < before; i++)
    is_other[i] = i >= count || !has_same_layout(was, now, i);
  // Until nothing changes, for a type can stand before those that it is made
  // of.
  for (bool is_done = false; !is_done;) {
    is_done = true;
    for (int32_t i = 0; i < before && i < count; i++)
      if (!is_other[i] && holds_other(now, is_other, i)) {
        is_other[i] = true;
        is_done = false;
      }
  }
  return is_other;
}

// Of the first registers and the result. The first ones are the parameters.
static bool names_other(const Routine *routine, int32_t registers,
                        const bool *is_other) {
  for (int32_t i = 0; i < registers; i++)
    if (is_other[routine->types[i]])
      return true;
  return is_other[routine->result];
}

// Whether something else that code names by its place is another one now.
static bool has_other_places(const Program *was, const Program *now,
                             const bool *is_other) {
  int32_t statics = least(was->base.static_count, now->base.static_count);
  int32_t externals = least(was->external_count, now->external_count);
  for (int32_t i = 0; i < statics; i++) {
    int32_t type = was->statics[i]->type;
    // Code that uses a static has a register of its type.
    if (was->base.statics[i].offset != now->base.statics[i].offset &&
        type == now->statics[i]->type && !is_other[type])
      return true;
  }
  return externals > 0 &&
         memcmp(was->externals, now->externals,
                (size_t)externals * sizeof(was->externals[0])) != 0;
}

enum { OTHER_CODE = 1, OTHER_FORM = 2 };

static bool counts_on_changed(const Vm *vm, const int32_t *others,
                              int32_t inside, int32_t count) {
  for (int32_t i = 0; i < count; i++)
    if (function_at(vm, others[i])->change >=
        (i < inside ? OTHER_CODE : OTHER_FORM))
      return true;
  return false;
}

// What is watched keeps the last values, and they need the types that there are
// now.
static void name_types_again(const Vm *vm, const Program *was,
                             const Program *now) {
  for (int32_t i = 0; i < vm->function_count; i++) {
    const Written *written = function_at(vm, i)->written;
    for (int32_t k = 0; written && k < written->site_count; k++) {
      const TcsType **type = &written->sites[k].type;
      *type = &now->base.types[*type - was->base.types];
    }
  }
}

static void forget_changed(Vm *vm, const Program *was, const Program *now,
                           const bool *is_other) {
  bool is_changed = false, all_same = was->types == now->types;
  for (int32_t i = 0; i < was->routine_count; i++) {
    const Routine *one = was->routines[i];
    const Routine *other = i < now->routine_count ? now->routines[i] : NULL;
    Function *function = function_at(vm, i);
    if (one == other &&
        (all_same || !names_other(one, one->register_count, is_other)))
      continue;
    // A Func can keep other values with the same parameters.
    bool stays = other && has_same_form(one, other) && !function->is_lambda &&
                 !names_other(one, one->parameter_count, is_other);
    function->change = stays ? OTHER_CODE : OTHER_FORM;
    is_changed = true;
    if (stays) {
      forget_code_of(function);
      forget_registers_of(function);
    } else {
      forget_function(function);
    }
  }
  for (int32_t i = 0; is_changed && i < was->routine_count; i++) {
    Function *function = function_at(vm, i);
    const Written *written = function->written;
    const Body *body = function->body;
    if ((written &&
         counts_on_changed(vm, written->others, written->inside_count,
                           written->other_count)) ||
        (body && counts_on_changed(vm, body->others, body->inside_count,
                                   body->other_count)))
      forget_code_of(function);
  }
  for (int32_t i = 0; is_changed && i < was->routine_count; i++)
    function_at(vm, i)->change = 0;
  if (!all_same)
    name_types_again(vm, was, now);
}

// What a class has for the methods of the interfaces is looked up when it is
// called (vm_run.c). Until then every class has the same empty row.
static void forget_methods(Vm *vm) {
  for (int32_t i = 0; i < vm->method_types; i++)
    if (vm->methods[i] != vm->no_methods) {
      free(vm->methods[i]);
      vm->methods[i] = vm->no_methods;
    }
}

static bool more_methods(Vm *vm, const Program *now) {
  int32_t types = now->base.type_count, methods = now->types->method_count + 1;
  forget_methods(vm);
  if (types <= vm->method_types && methods <= vm->method_space)
    return true;
  types = types > vm->method_types ? types : vm->method_types;
  methods = methods > vm->method_space ? methods : vm->method_space;
  Function ***rows = malloc((size_t)types * sizeof(Function **));
  Function **empty = calloc((size_t)methods, sizeof(Function *));
  if (!rows || !empty) {
    free(rows);
    free(empty);
    return false;
  }
  for (int32_t i = 0; i < types; i++)
    rows[i] = empty;
  free(vm->methods);
  free(vm->no_methods);
  vm->methods = rows;
  vm->no_methods = empty;
  vm->method_types = types;
  vm->method_space = methods;
  return true;
}

bool vm_run_program(Vm *vm, const Program *now) {
  const Program *was = vm->program;
  if (!more_functions(vm, now->routine_count) || !more_methods(vm, now))
    return false;
  // Only programs that Patches have made of the same one have the same numbers.
  bool *is_other =
      was && was->family == now->family ? other_types(was, now) : NULL;
  if (is_other && !has_other_places(was, now, is_other))
    forget_changed(vm, was, now, is_other);
  else
    for (int32_t i = 0; was && i < vm->function_count; i++)
      forget_function(function_at(vm, i));
  free(is_other);
  vm->program = now;
  vm_forget_costs(vm);
  return true;
}

void vm_end_code(Vm *vm) {
  for (int32_t i = 0; i < vm->function_count; i++)
    forget_function(function_at(vm, i));
  for (int32_t i = 0; i < vm->function_count; i += FUNCTIONS)
    free(vm->functions[i / FUNCTIONS]);
  free(vm->functions);
  forget_methods(vm);
  free(vm->methods);
  free(vm->no_methods);
  free(vm->makes_constants);
  free_writers(vm->writer);
  free(vm->texts);
  arena_free(&vm->text_arena);
}

// ---- What initial values may do

static void look_at(Checker *c, Reader *reader, int32_t node) {
  c->open = grown(reader, c->open, &c->open_space, (int64_t)c->open_count + 1,
                  sizeof(int32_t));
  c->open[c->open_count++] = node;
}

static const TcsType *type_of(const Checker *c, Reader *reader,
                              const Routine *routine, int32_t number) {
  if (number < 0 || number >= routine->register_count)
    bad(reader, "%s has no register %d", routine->name, number);
  return &c->program->base.types[routine->types[number]];
}

static void check_function(Checker *c, Reader *reader, const char *what,
                           int32_t number) {
  const Program *program = c->program;
  const Routine *routine = program->routines[number];
  reader->at = routine->instructions;
  reader->end = routine->batch->end;
  for (int32_t i = 0; i < routine->instruction_count; i++) {
    Instruction it;
    c->lists.count = 0;
    read_instruction(reader, &it, &c->lists);
    switch (it.kind) {
    case CALL_OP:
    case NEW_FUNC_OP:
      look_at(c, reader, it.v[1]);
      break;
    case NEW_OBJECT_OP: {
      const TcsType *type = type_of(c, reader, routine, it.v[0]);
      if (type->kind == TCS_CLASS)
        look_at(c, reader, program->shapes[type - program->base.types]->maker);
      break;
    }
    case CALL_INTERFACE_OP:
      look_at(c, reader,
              program->routine_count +
                  (int32_t)(type_of(c, reader, routine, it.v[1]) -
                            program->base.types));
      break;
    case LOAD_STATIC_OP: {
      int32_t from = it.v[1];
      if (from < 0 || from >= program->base.static_count)
        bad(reader, "there is no static %d", from);
      const TcsStatic *read = &program->base.statics[from];
      if (!read->is_readonly ||
          !program->types->is_data[read->type - program->base.types])
        bad(reader, "the initial value of %s reads %s, which can change", what,
            read->name);
      if (!c->has_value[from])
        bad(reader, "the initial value of %s reads %s, which has none yet",
            what, read->name);
      break;
    }
    default:
      break;
    }
  }
}

static void check_interface(Checker *c, Reader *reader, int32_t interface) {
  const Program *program = c->program;
  for (int32_t type = 0; type < program->base.type_count; type++) {
    const Shape *shape = program->shapes[type];
    for (int32_t k = 0; k < shape->implementation_count; k++) {
      const Implementation *one = &shape->implementations[k];
      for (int32_t m = 0;
           one->interface == interface && m < one->function_count; m++)
        look_at(c, reader, one->functions[m]);
    }
  }
}

bool vm_begin_check(Checker *c, const Program *program) {
  *c = (Checker){.program = program};
  c->has_value = calloc((size_t)program->base.static_count + 1, sizeof(bool));
  c->is_seen = calloc((size_t)program->routine_count +
                          (size_t)program->base.type_count + 1,
                      sizeof(bool));
  if (c->has_value && c->is_seen)
    return true;
  vm_end_check(c);
  return false;
}

bool vm_check(Checker *c, int32_t function, const char *what, char *why) {
  jmp_buf back;
  Reader reader = {.back = &back, .why = why};
  if (setjmp(back) != 0)
    return false;
  int32_t functions = c->program->routine_count;
  c->open_count = 0;
  look_at(c, &reader, function);
  while (c->open_count > 0) {
    int32_t at = c->open[--c->open_count];
    if (at < 0 || at >= functions + c->program->base.type_count)
      bad(&reader, "there is no function %d", at);
    if (c->is_seen[at])
      continue;
    if (at < functions)
      check_function(c, &reader, what, at);
    else
      check_interface(c, &reader, at - functions);
    c->is_seen[at] = true;
  }
  return true;
}

void vm_keep_makers(Vm *vm, Checker *c, bool all) {
  int32_t count = least(vm->makes_count, c->program->routine_count);
  for (int32_t i = 0; !all && i < count; i++)
    c->is_seen[i] |= vm->makes_constants[i];
  free(vm->makes_constants);
  vm->makes_constants = c->is_seen;
  vm->makes_count = c->program->routine_count;
  c->is_seen = NULL;
}

void vm_end_check(Checker *c) {
  free(c->has_value);
  free(c->is_seen);
  free(c->open);
  free(c->lists.all);
  *c = (Checker){0};
}
