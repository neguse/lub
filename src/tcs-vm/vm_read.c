// The bytes of a Patch as a program. What stands in the tables is checked here;
// what stands in a function, when it becomes Code (vm_code.c).
#include "vm.h"

#include "vm_library.h"

#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>

enum {
  VERSION = 5,
  MOST_DEPTH = 100, // values in values; walks over a value call themselves
  MOST_METHODS = 1 << 16,
  // Bytes of one value, of an object or of all statics. Bind lets nothing
  // through that takes more (MostSideBySide in src/tcs/Bind/Bulk.cs).
  MOST_SIZE = 16 * 1024 * 1024
};

struct Piece {
  Piece *next;
  size_t used, size;
  uint64_t bytes[];
};

void *arena_take(Arena *arena, size_t size) {
  size = (size + 7) & ~(size_t)7;
  Piece *piece = arena->pieces;
  if (!piece || piece->size - piece->used < size) {
    if (arena->next < 2048)
      arena->next = 2048;
    bool is_large = size > arena->next / 2;
    size_t space = is_large ? size : arena->next;
    if (space > (size_t)PTRDIFF_MAX - sizeof(Piece))
      return NULL;
    Piece *more = calloc(1, sizeof(Piece) + space);
    if (!more)
      return NULL;
    more->size = space;
    // A large piece is full at once. The one that still has room stays in
    // front.
    if (is_large && piece) {
      more->next = piece->next;
      piece->next = more;
    } else {
      more->next = piece;
      arena->pieces = more;
    }
    if (!is_large && arena->next < 1 << 20)
      arena->next *= 2;
    piece = more;
  }
  void *at = (char *)piece->bytes + piece->used;
  piece->used += size;
  return at;
}

void arena_free(Arena *arena) {
  for (Piece *piece = arena->pieces, *next; piece; piece = next) {
    next = piece->next;
    free(piece);
  }
  *arena = (Arena){0};
}

void bad(Reader *reader, const char *format, ...) {
  va_list values;
  va_start(values, format);
  vsnprintf(reader->why, WHY, format, values);
  va_end(values);
  longjmp(*reader->back, 1);
}

void *take_room(Reader *reader, size_t count, size_t size) {
  if (count == 0)
    return NULL;
  void *at = count > (size_t)PTRDIFF_MAX / size
                 ? NULL
                 : arena_take(reader->arena, count * size);
  if (!at)
    bad(reader, "out of memory");
  return at;
}

void *grown(Reader *reader, void *array, int32_t *space, int64_t need,
            size_t item) {
  if (need <= *space)
    return array;
  int64_t more = need + need / 2 + 16;
  void *to = more > INT32_MAX || (uint64_t)more * item > (uint64_t)PTRDIFF_MAX
                 ? NULL
                 : realloc(array, (size_t)more * item);
  if (!to)
    bad(reader, "out of memory");
  *space = (int32_t)more;
  return to;
}

// ---- Plain values, by the table in chapter 7 of docs/tcs/design.md

static uint64_t read_number(Reader *reader, int bits) {
  uint64_t number = 0;
  for (int shift = 0;; shift += 7) {
    if (reader->at == reader->end)
      bad(reader, "the bytes end too early");
    uint8_t byte = *reader->at++;
    if (shift + 7 > bits && byte >> (bits - shift))
      bad(reader, "a number is too large");
    number |= (uint64_t)(byte & 127) << shift;
    if (byte < 128)
      return number;
  }
}

int32_t read_int(Reader *reader) {
  uint32_t number = (uint32_t)read_number(reader, 32);
  return (int32_t)(number >> 1 ^ (0u - (number & 1)));
}

int64_t read_long(Reader *reader) {
  uint64_t number = read_number(reader, 64);
  return (int64_t)(number >> 1 ^ (0u - (number & 1)));
}

void read_bytes(Reader *reader, void *into, size_t count) {
  if ((size_t)(reader->end - reader->at) < count)
    bad(reader, "the bytes end too early");
  memcpy(into, reader->at, count);
  reader->at += count;
}

bool read_bool(Reader *reader) {
  uint8_t byte;
  read_bytes(reader, &byte, 1);
  if (byte > 1)
    bad(reader, "a bool is neither true nor false");
  return byte;
}

int32_t read_below(Reader *reader, int32_t below, const char *what) {
  int32_t number = read_int(reader);
  if (number < 0 || number >= below)
    bad(reader, "there is no %s %d", what, number);
  return number;
}

int32_t read_count(Reader *reader) {
  int32_t count = read_int(reader);
  if (count < 0 || count > reader->end - reader->at)
    bad(reader, "the bytes end too early");
  return count;
}

const char *read_string(Reader *reader, int32_t *count) {
  int32_t length = read_count(reader);
  char *text = take_room(reader, (size_t)length + 1, 1);
  read_bytes(reader, text, (size_t)length);
  if (count)
    *count = length;
  return text;
}

// So many numbers, whatever they are.
static void skip_numbers(Reader *reader, int64_t count) {
  const uint8_t *at = reader->at, *end = reader->end;
  while (count > 0) {
    if (at == end)
      bad(reader, "the bytes end too early");
    count -= *at++ < 128;
  }
  reader->at = at;
}

static void skip_bytes(Reader *reader, int32_t count) {
  if (count > reader->end - reader->at)
    bad(reader, "the bytes end too early");
  reader->at += count;
}

static const int32_t *read_numbers(Reader *reader, int32_t *count,
                                   int32_t below, const char *what) {
  *count = read_count(reader);
  int32_t *numbers = take_room(reader, (size_t)*count, sizeof(int32_t));
  for (int32_t i = 0; i < *count; i++)
    numbers[i] = read_below(reader, below, what);
  return numbers;
}

// ---- Instructions

// i a number, b a bool, L F D a constant, s a string, * numbers, t the targets
// of a switch.
static const char *const forms[INSTRUCTION_KINDS] = {
    // IntOp to LoadCaseOp
    "ii", "iL", "iF", "iD", "is", "ii", "ii", "ii", "iii", "iii", "iii", "iii",
    "iii", "ii", "iii",
    // AddItemOp to NotOp
    "ii", "ii", "ii", "iii", "ii", "i", "iiiii", "iii", "iiii", "iiiii", "iii",
    "ii",
    // NewValueOp to AsInterfaceOp
    "i*", "iii", "i", "i*", "iii", "i*", "ii*", "iii", "ii", "ii",
    // CallOp to StopOp
    "ii*", "ii*", "iii*", "ii*", "i", "ibi", "iti", "i", "i"};

static void read_list(Reader *reader, Instruction *into, Numbers *lists,
                      int32_t each) {
  into->count = read_count(reader);
  int64_t numbers = (int64_t)into->count * each;
  lists->all = grown(reader, lists->all, &lists->space,
                     (int64_t)lists->count + numbers, sizeof(int32_t));
  into->list = lists->count;
  for (int64_t i = 0; i < numbers; i++)
    lists->all[lists->count++] = read_int(reader);
}

void read_instruction(Reader *reader, Instruction *into, Numbers *lists) {
  into->kind = read_below(reader, INSTRUCTION_KINDS, "instruction");
  into->count = 0;
  into->list = lists->count;
  int32_t n = 0;
  for (const char *form = forms[into->kind]; *form; form++) {
    switch (*form) {
    case 'i':
      into->v[n++] = read_int(reader);
      break;
    case 'b':
      into->v[n++] = read_bool(reader);
      break;
    case 'L':
      into->wide = read_long(reader);
      break;
    case 'F': {
      uint32_t bits;
      read_bytes(reader, &bits, sizeof bits);
      into->wide = bits;
      break;
    }
    case 'D':
      read_bytes(reader, &into->wide, sizeof into->wide);
      break;
    case 's':
      into->count = read_count(reader);
      into->text = (const char *)reader->at;
      reader->at += into->count;
      break;
    case '*':
      read_list(reader, into, lists, 1);
      break;
    default:
      read_list(reader, into, lists, 2);
    }
  }
}

static void skip_instruction(Reader *reader) {
  const char *form =
      forms[read_below(reader, INSTRUCTION_KINDS, "instruction")];
  for (; *form; form++) {
    switch (*form) {
    case 'F':
      skip_bytes(reader, 4);
      break;
    case 'D':
      skip_bytes(reader, 8);
      break;
    case 's':
      skip_bytes(reader, read_count(reader));
      break;
    case '*':
      skip_numbers(reader, read_count(reader));
      break;
    case 't':
      skip_numbers(reader, (int64_t)read_count(reader) * 2);
      break;
    default: // a bool is a byte like a small number
      skip_numbers(reader, 1);
    }
  }
}

// ---- A program that is being made of another one

typedef struct Maker {
  Reader reader;
  Family *family;
  Batch *batch;
  Program *program;
  const Program *was; // NULL for the first one
  int32_t *types;     // the numbers of those that the Patch gives
  int32_t type_count;
  bool has_other_types;  // the state may hold something of a type that is
                         // another one now, or gone
  bool has_lost_types;   // one that there was is gone
  bool has_other_tables; // a table may name a function of another form now
} Maker;

// The entries of a table that the Patch gives, one behind the other.
typedef struct Table {
  int32_t before, count, given;
  int32_t last;
} Table;

static Table read_table(Maker *m, int32_t before, const char *what) {
  Reader *reader = &m->reader;
  Table table = {.before = before, .last = -1};
  table.count = read_int(reader);
  table.given = read_count(reader);
  if (table.count < before || table.count - before > table.given)
    bad(reader, "the patch does not hold every %s that is new", what);
  return table;
}

// The number of the next entry. Every new one has to be there.
static int32_t read_next(Maker *m, Table *table, const char *what) {
  int32_t number = read_below(&m->reader, table->count, what);
  if (number <= table->last ||
      (number > table->before && number != table->last + 1))
    bad(&m->reader, "the patch does not hold every %s that is new", what);
  return table->last = number;
}

static void end_table(Maker *m, const Table *table, const char *what) {
  if (table->count > table->before && table->last != table->count - 1)
    bad(&m->reader, "the patch does not hold every %s that is new", what);
}

// A list of the program with what stood in the one before.
static void *list_of(Maker *m, const void *before, int32_t before_count,
                     int32_t count, size_t size) {
  void *list = NULL;
  if (count > 0)
    list = arena_take(&m->program->arena, (size_t)count * size);
  if (count > 0 && !list)
    bad(&m->reader, "out of memory");
  if (before_count > 0)
    memcpy(list, before, (size_t)before_count * size);
  return list;
}

static void replaces(Maker *m, const Batch *batch) {
  if (batch)
    m->program->held[batch->row].entries--;
  m->program->held[m->batch->row].entries++;
}

// ---- Types

static bool is_gone(const Shape *shape, int32_t number) {
  return number > TCS_STRING && !shape->name[0];
}

static int32_t has_type(Maker *m, int32_t number) {
  if (is_gone(m->program->shapes[number], number))
    bad(&m->reader, "type %d is gone, and something still has it", number);
  return number;
}

// In a type, which may stand in front of the ones that it has.
static int32_t read_later(Maker *m) {
  return read_below(&m->reader, m->program->base.type_count, "type");
}
static int32_t read_type(Maker *m) { return has_type(m, read_later(m)); }

static int32_t read_function(Maker *m) {
  // How many functions there are comes later in the bytes: check_tables looks
  // at it.
  return read_below(&m->reader, INT32_MAX, "function");
}

static Signature read_signature(Maker *m) {
  Signature signature;
  signature.parameters = read_numbers(&m->reader, &signature.parameter_count,
                                      m->program->base.type_count, "type");
  signature.result = read_later(m);
  return signature;
}

static void has_signature(Maker *m, const Signature *signature) {
  for (int32_t i = 0; i < signature->parameter_count; i++)
    has_type(m, signature->parameters[i]);
  has_type(m, signature->result);
}

static void has_parts(Maker *m, const Shape *shape) {
  if (shape->kind != TCS_ENUM)
    for (int32_t i = 0; i < shape->part_count; i++)
      has_type(m, shape->parts[i].type);
  has_type(m, shape->of);
  for (int32_t i = 0; i < shape->method_count; i++)
    has_signature(m, &shape->methods[i]);
  for (int32_t i = 0; i < shape->implementation_count; i++)
    has_type(m, shape->implementations[i].interface);
}

static const Shape *read_shape(Maker *m, int32_t number) {
  static const TcsKind kinds[] = {TCS_NONE,      TCS_ENUM,  TCS_VALUE,
                                  TCS_MAYBE,     TCS_UNION, TCS_CLASS,
                                  TCS_INTERFACE, TCS_LIST,  TCS_FUNC};
  Reader *reader = &m->reader;
  Shape *shape = take_room(reader, 1, sizeof(Shape));
  shape->batch = m->batch;
  shape->name = read_string(reader, NULL);
  shape->maker = -1;
  shape->kind = kinds[read_below(reader, 9, "shape")];
  if (shape->kind == TCS_NONE)
    shape->kind = (TcsKind)read_below(reader, TCS_STRING + 1, "plain type");
  Part *parts = NULL;
  switch (shape->kind) {
  case TCS_ENUM:
  case TCS_VALUE:
  case TCS_UNION:
  case TCS_CLASS:
    shape->part_count = read_count(reader);
    shape->parts = parts =
        take_room(reader, (size_t)shape->part_count, sizeof(Part));
    for (int32_t i = 0; i < shape->part_count; i++) {
      parts[i].name = shape->kind == TCS_UNION ? "" : read_string(reader, NULL);
      bool is_there = shape->kind != TCS_CLASS || parts[i].name[0];
      parts[i].member = is_there ? shape->member_count++ : -1;
      if (shape->kind == TCS_ENUM) {
        parts[i].number = read_int(reader);
        continue;
      }
      parts[i].type = read_later(m);
      parts[i].number = -1;
      if (shape->kind == TCS_VALUE)
        parts[i].number = read_bool(reader) ? read_function(m) : -1;
      if (shape->kind == TCS_UNION)
        parts[i].is_boxed = read_bool(reader);
      if (shape->kind == TCS_CLASS)
        parts[i].is_required = read_bool(reader);
    }
    break;
  case TCS_MAYBE:
  case TCS_LIST:
    shape->of = read_later(m);
    break;
  case TCS_INTERFACE:
  case TCS_FUNC: {
    shape->method_count = shape->kind == TCS_FUNC ? 1 : read_count(reader);
    Signature *methods =
        take_room(reader, (size_t)shape->method_count, sizeof(Signature));
    for (int32_t i = 0; i < shape->method_count; i++)
      methods[i] = read_signature(m);
    shape->methods = methods;
    break;
  }
  default:
    break;
  }
  if (shape->kind == TCS_CLASS) {
    shape->maker = read_function(m);
    shape->implementation_count = read_count(reader);
    Implementation *all = take_room(reader, (size_t)shape->implementation_count,
                                    sizeof(Implementation));
    for (int32_t i = 0; i < shape->implementation_count; i++) {
      all[i].interface = read_later(m);
      all[i].functions =
          read_numbers(reader, &all[i].function_count, INT32_MAX, "function");
    }
    shape->implementations = all;
  }
  if (is_gone(shape, number)) {
    *shape = (Shape){.name = "", .batch = m->batch, .maker = -1};
    return shape;
  }
  if ((number <= TCS_STRING) != (shape->kind <= TCS_STRING) ||
      (number <= TCS_STRING && (int32_t)shape->kind != number))
    bad(reader, "type %d stands in the wrong place", number);
  if (shape->kind == TCS_UNION && shape->part_count == 0)
    bad(reader, "%s has no cases", shape->name);
  return shape;
}

static void read_types(Maker *m) {
  Program *program = m->program;
  int32_t before = m->was ? m->was->base.type_count : 0;
  Table table = read_table(m, before, "type");
  if (table.count <= TCS_STRING)
    bad(&m->reader, "the plain types are missing");
  program->base.type_count = table.count;
  program->shapes = list_of(m, m->was ? m->was->shapes : NULL, before,
                            table.count, sizeof(const Shape *));
  m->types = take_room(&m->reader, (size_t)table.given, sizeof(int32_t));
  m->type_count = table.given;
  for (int32_t i = 0; i < table.given; i++) {
    int32_t number = m->types[i] = read_next(m, &table, "type");
    const Shape *was = program->shapes[number];
    const Shape *now = program->shapes[number] = read_shape(m, number);
    replaces(m, was ? was->batch : NULL);
    m->has_other_tables = true;
    // A state of the program from before the type went may still be there.
    if (was && is_gone(was, number) && !is_gone(now, number))
      m->has_other_types = true;
    if (!was || is_gone(was, number))
      continue;
    // What is alive can only be of a type that is gone when a place for any
    // object holds it: every other place has a type that leads to its own.
    if (is_gone(now, number))
      m->has_lost_types = true;
    if (!is_gone(now, number) || was->kind == TCS_CLASS)
      m->has_other_types = true;
  }
  end_table(m, &table, "type");
  for (int32_t i = 0; i < table.given; i++)
    has_parts(m, program->shapes[m->types[i]]);
}

// Nothing leads to a type that is gone, so another one can have its number.
static void check_lost(Maker *m) {
  const Program *program = m->program;
  for (int32_t i = 0; i < program->base.type_count; i++)
    has_parts(m, program->shapes[i]);
  for (int32_t i = 0; i < program->base.static_count; i++)
    has_type(m, program->statics[i]->type);
  for (int32_t i = 0; i < program->external_count; i++)
    has_signature(m, &program->externals[i]->signature);
  for (int32_t i = 0; i < program->routine_count; i++) {
    const Routine *routine = program->routines[i];
    has_type(m, routine->result);
    for (int32_t k = 0; k < routine->register_count; k++)
      has_type(m, routine->types[k]);
  }
}

// ---- Types in memory

// The alignment that C gives a member, which on some machines is less than
// _Alignof says.
#define IN_STRUCT(type) offsetof(struct In_##type, it)
typedef void *pointer;
#define MEMBER(type)                                                           \
  struct In_##type {                                                           \
    char before;                                                               \
    type it;                                                                   \
  }
MEMBER(bool);
MEMBER(int32_t);
MEMBER(int64_t);
MEMBER(float);
MEMBER(double);
MEMBER(pointer);

static void set_plain(TcsType *type, int32_t plain) {
  static const struct {
    uint32_t size, align;
  } sizes[] = {{1, 1},
               {sizeof(bool), IN_STRUCT(bool)},
               {1, 1},
               {4, IN_STRUCT(int32_t)},
               {8, IN_STRUCT(int64_t)},
               {4, IN_STRUCT(float)},
               {8, IN_STRUCT(double)},
               {sizeof(void *), IN_STRUCT(pointer)}};
  type->kind = (TcsKind)plain;
  type->size = sizes[plain].size;
  type->align = sizes[plain].align;
  type->has_pointers = plain == TCS_STRING;
}

static void set_pointer(TcsType *type, TcsKind kind) {
  type->kind = kind;
  type->size = sizeof(void *);
  type->align = IN_STRUCT(pointer);
  type->has_pointers = kind != TCS_FUNC;
}

static uint32_t aligned(uint32_t at, uint32_t align) {
  return (at + align - 1) & ~(align - 1);
}

typedef struct Layout {
  Maker *maker;
  Reader *reader;
  const Program *program;
  Types *types;
  const int32_t *numbers; // of those that are laid out. The others stand
  int32_t count;
  int32_t method_count; // of the interfaces, with these. The types may be those
                        // of another program too, which must not see it before
                        // the Patch is good
} Layout;

static const TcsType *kept(const Layout *l, const char *in,
                           const TcsType *type) {
  if (is_func(type))
    bad(l->reader, "%s can not hold a %s", in, type->name);
  return type;
}

// What a type is called stays with the types: a program that has no use for the
// type any more may still have them.
static const char *name_of(const Layout *l, const char *name) {
  size_t size = strlen(name) + 1;
  return memcpy(take_room(l->reader, size, 1), name, size);
}

static void begin_type(Layout *l, int32_t number) {
  const Shape *shape = l->program->shapes[number];
  TcsType *all = l->types->all, *type = &all[number];
  *type = (TcsType){.name = name_of(l, shape->name), .kind = shape->kind};
  l->types->depth[number] = 0;
  l->types->is_data[number] = shape->kind < TCS_CLASS;
  l->types->first_method[number] = 0;
  int32_t count = shape->kind == TCS_MAYBE ? 1 : shape->member_count;
  TcsMember *members = take_room(l->reader, (size_t)count, sizeof(TcsMember));
  type->members = members;
  type->member_count = count;
  for (int32_t i = 0; i < shape->part_count; i++) {
    const Part *part = &shape->parts[i];
    if (part->member < 0)
      continue;
    TcsMember *member = &members[part->member];
    const Shape *of =
        shape->kind == TCS_UNION ? l->program->shapes[part->type] : NULL;
    member->name = name_of(l, of ? of->name : part->name);
    if (shape->kind == TCS_ENUM) {
      member->number = part->number;
      continue;
    }
    member->type = &all[part->type];
    member->is_boxed = part->is_boxed;
  }
  switch (shape->kind) {
  case TCS_ENUM:
    type->size = 4;
    type->align = IN_STRUCT(int32_t);
    break;
  case TCS_MAYBE:
    type->of = &all[shape->of];
    members[0] = (TcsMember){.name = "", .type = type->of};
    break;
  case TCS_LIST:
    type->of = &all[shape->of];
    set_pointer(type, TCS_LIST);
    break;
  case TCS_CLASS:
  case TCS_INTERFACE:
  case TCS_FUNC:
    set_pointer(type, shape->kind);
    break;
  case TCS_VALUE:
  case TCS_UNION:
    break;
  default:
    set_plain(type, (int32_t)shape->kind);
  }
  if (shape->kind == TCS_INTERFACE) {
    l->types->first_method[number] = l->method_count;
    if (shape->method_count > MOST_METHODS - l->method_count)
      bad(l->reader, "the program has too many methods of interfaces");
    l->method_count += shape->method_count;
  }
}

static void set_layout(const Layout *l, const TcsType *type, int32_t outside);

static int32_t depth_of(const Layout *l, const TcsType *type, int32_t outside) {
  set_layout(l, type, outside + 1);
  return l->types->depth[type - l->types->all];
}

// Where the parts of a value lie, as C would lay them out. `outside` is the
// number of values this one was reached through.
static void set_layout(const Layout *l, const TcsType *of, int32_t outside) {
  int32_t number = (int32_t)(of - l->types->all);
  TcsType *type = &l->types->all[number];
  int32_t *own = &l->types->depth[number];
  if (*own > 0)
    return;
  if (*own < 0)
    bad(l->reader, "%s holds itself", type->name);
  if (type->kind != TCS_VALUE && type->kind != TCS_MAYBE &&
      type->kind != TCS_UNION) {
    *own = 1;
    return;
  }
  if (outside > MOST_DEPTH)
    bad(l->reader, "%s lies too deep in other values", type->name);
  *own = -1;
  int32_t depth = 0;
  uint32_t size = 0, align = 1;
  TcsMember *members = (TcsMember *)type->members;
  bool is_union = type->kind == TCS_UNION;
  uint32_t head = 0; // of a union and a T?: where the value starts
  if (type->kind == TCS_MAYBE) {
    if (type->of->kind == TCS_MAYBE || type->of->kind == TCS_NONE)
      bad(l->reader, "%s holds what a T? can not hold", type->name);
    if (tcs_is_pointer(type->of)) {
      set_pointer(type, type->of->kind);
      type->kind = TCS_MAYBE;
      *own = 1;
      return;
    }
  }
  for (int32_t i = 0; i < type->member_count; i++) {
    const TcsType *part = kept(l, type->name, members[i].type);
    if (is_union && members[i].is_boxed) {
      if (part->kind != TCS_VALUE && part->kind != TCS_UNION)
        bad(l->reader, "%s has a boxed case that is no value", type->name);
      type->has_pointers = true;
      if (align < IN_STRUCT(pointer))
        align = IN_STRUCT(pointer);
      continue;
    }
    int32_t deep = depth_of(l, part, outside);
    if (deep > depth)
      depth = deep;
    if (align < part->align)
      align = part->align;
    type->has_pointers |= part->has_pointers;
  }
  if (depth >= MOST_DEPTH)
    bad(l->reader, "%s holds values in values in values", type->name);
  if (type->kind != TCS_VALUE) {
    head = aligned(4, align);
    if (align < IN_STRUCT(int32_t))
      align = IN_STRUCT(int32_t);
  }
  for (int32_t i = 0; i < type->member_count; i++) {
    const TcsType *part = members[i].type;
    if (type->kind == TCS_VALUE) {
      size = aligned(size, part->align);
      members[i].offset = size;
      size += part->size;
    } else {
      members[i].offset = head;
      uint32_t here = members[i].is_boxed ? sizeof(void *) : part->size;
      if (size < head + here)
        size = head + here;
    }
    if (size > MOST_SIZE)
      bad(l->reader, "a %s is too large", type->name);
  }
  if (size == 0)
    size = 1;
  type->size = aligned(size, align);
  type->align = align;
  *own = depth + 1;
}

static void set_fields(const Layout *l, TcsType *type) {
  uint32_t size = 0, align = 1;
  TcsMember *fields = (TcsMember *)type->members;
  for (int32_t i = 0; i < type->member_count; i++) {
    const TcsType *field = kept(l, type->name, fields[i].type);
    if (align < field->align)
      align = field->align;
    size = aligned(size, field->align);
    fields[i].offset = size;
    size += field->size;
    if (size > MOST_SIZE)
      bad(l->reader, "a %s is too large", type->name);
  }
  type->object_size = aligned(size ? size : 1, align);
}

static void find_data(const Layout *l) {
  Types *types = l->types;
  for (bool is_done = false; !is_done;) {
    is_done = true;
    for (int32_t i = 0; i < l->count; i++) {
      int32_t number = l->numbers[i];
      const TcsType *type = &types->all[number];
      if (type->kind == TCS_ENUM)
        continue;
      for (int32_t k = 0; types->is_data[number] && k < type->member_count; k++)
        if (!types->is_data[type->members[k].type - types->all])
          types->is_data[number] = is_done = false;
    }
  }
}

// Makes the types those of this program too: what they have for all programs
// together is only set here. Nothing may go wrong behind this. An interface
// names the classes that have it.
static void end_types(const Layout *l) {
  int32_t count = l->program->base.type_count;
  TcsType *all = l->types->all;
  int32_t *more = take_room(l->reader, (size_t)count, sizeof(int32_t));
  TcsMember **classes =
      take_room(l->reader, (size_t)count, sizeof(TcsMember *));
  for (int32_t i = 0; i < l->count; i++) {
    const Shape *shape = l->program->shapes[l->numbers[i]];
    for (int32_t k = 0; k < shape->implementation_count; k++)
      more[shape->implementations[k].interface]++;
  }
  l->reader->arena = &l->types->arena;
  for (int32_t i = 0; i < count; i++) {
    if (more[i] == 0)
      continue;
    int32_t has = all[i].member_count;
    classes[i] =
        take_room(l->reader, (size_t)has + (size_t)more[i], sizeof(TcsMember));
    if (has)
      memcpy(classes[i], all[i].members, (size_t)has * sizeof(TcsMember));
  }
  l->reader->arena = &l->maker->batch->arena;
  for (int32_t i = 0; i < count; i++)
    if (more[i])
      all[i].members = classes[i];
  for (int32_t i = 0; i < l->count; i++) {
    const TcsType *class = &all[l->numbers[i]];
    const Shape *shape = l->program->shapes[l->numbers[i]];
    for (int32_t k = 0; k < shape->implementation_count; k++) {
      int32_t interface = shape->implementations[k].interface;
      classes[interface][all[interface].member_count++] =
          (TcsMember){.name = class->name, .type = class};
    }
  }
  l->types->method_count = l->method_count;
}

static Types *new_types(Maker *m, int32_t count) {
  Reader *reader = &m->reader;
  Types *types = m->program->types = calloc(1, sizeof(Types));
  if (!types)
    bad(reader, "out of memory");
  types->uses = 1;
  reader->arena = &types->arena;
  int32_t space = types->space = count + count / 2 + 64;
  types->all = take_room(reader, (size_t)space, sizeof(TcsType));
  types->is_data = take_room(reader, (size_t)space, sizeof(bool));
  types->depth = take_room(reader, (size_t)space, sizeof(int32_t));
  types->first_method = take_room(reader, (size_t)space, sizeof(int32_t));
  reader->arena = &m->batch->arena;
  return types;
}

// The types of the program before stay when nothing alive can be of one that
// has changed, and new ones come behind them. For that it has to be the last
// program that has them. One that is gone stays too, for those programs.
static Layout lay_out(Maker *m) {
  Program *program = m->program;
  Reader *reader = &m->reader;
  int32_t count = program->base.type_count;
  const Program *was = m->was;
  Layout l = {.maker = m, .reader = reader, .program = program};
  bool stays = was && !m->has_other_types && was->types->last == was &&
               count <= was->types->space;
  int32_t *numbers = take_room(reader, (size_t)(stays ? m->type_count : count),
                               sizeof(int32_t));
  if (stays) {
    program->types = l.types = was->types;
    l.types->uses++;
    for (int32_t i = 0; i < m->type_count; i++) {
      int32_t number = m->types[i];
      if (number >= was->base.type_count ||
          !is_gone(program->shapes[number], number))
        numbers[l.count++] = number;
    }
  } else {
    l.types = new_types(m, count);
    for (; l.count < count; l.count++)
      numbers[l.count] = l.count;
  }
  l.numbers = numbers;
  l.method_count = l.types->method_count;
  program->base.types = l.types->all;
  reader->arena = &l.types->arena;
  for (int32_t i = 0; i < l.count; i++)
    begin_type(&l, numbers[i]);
  for (int32_t i = 0; i < l.count; i++)
    set_layout(&l, &l.types->all[numbers[i]], 0);
  for (int32_t i = 0; i < l.count; i++) {
    TcsType *type = &l.types->all[numbers[i]];
    if (type->kind == TCS_CLASS)
      set_fields(&l, type);
    if (type->kind == TCS_LIST)
      kept(&l, type->name, type->of);
  }
  reader->arena = &m->batch->arena;
  find_data(&l);
  return l;
}

// ---- The rest of the tables

static void read_files(Maker *m) {
  Program *program = m->program;
  Reader *reader = &m->reader;
  int32_t before = m->was ? m->was->file_count : 0;
  Table table = read_table(m, before, "file");
  program->file_count = table.count;
  program->files = list_of(m, m->was ? m->was->files : NULL, before,
                           table.count, sizeof(const File *));
  for (int32_t i = 0; i < table.given; i++) {
    int32_t number = read_next(m, &table, "file");
    replaces(m, number < before ? program->files[number]->batch : NULL);
    File *file = take_room(reader, 1, sizeof(File));
    file->batch = m->batch;
    file->path = read_string(reader, NULL);
    file->lines =
        read_numbers(reader, &file->line_count, INT32_MAX, "first byte");
    program->files[number] = file;
  }
  end_table(m, &table, "file");
}

static void read_statics(Maker *m) {
  Program *program = m->program;
  Reader *reader = &m->reader;
  int32_t before = m->was ? m->was->base.static_count : 0;
  Table table = read_table(m, before, "static");
  program->base.static_count = table.count;
  program->statics = list_of(m, m->was ? m->was->statics : NULL, before,
                             table.count, sizeof(const Static *));
  for (int32_t i = 0; i < table.given; i++) {
    int32_t number = read_next(m, &table, "static");
    replaces(m, number < before ? program->statics[number]->batch : NULL);
    Static *one = take_room(reader, 1, sizeof(Static));
    one->batch = m->batch;
    one->name = read_string(reader, NULL);
    one->type = read_type(m);
    one->is_readonly = read_bool(reader);
    one->initial = read_function(m);
    one->written = read_string(reader, NULL);
    one->reads = read_numbers(reader, &one->read_count, table.count, "static");
    program->statics[number] = one;
    m->has_other_tables = true;
  }
  end_table(m, &table, "static");
}

// Code that is written knows where a static lies. So what is as it was stays
// where it is, as long as the types do.
static void place_statics(Maker *m) {
  Program *program = m->program;
  const Program *was =
      m->was && m->was->types == program->types ? m->was : NULL;
  int32_t count = program->base.static_count;
  TcsStatic *all = list_of(m, NULL, 0, count, sizeof(TcsStatic));
  uint32_t size = was ? was->base.statics_size : 0;
  for (int32_t i = 0; i < count; i++) {
    const Static *one = program->statics[i];
    if (!one->name[0]) {
      all[i] = (TcsStatic){.name = "", .type = &program->base.types[TCS_NONE]};
      continue;
    }
    const TcsType *type = &program->base.types[one->type];
    if (one->initial >= program->routine_count)
      bad(&m->reader, "%s has no initial value", one->name);
    int32_t file = program->homes[one->initial].file;
    all[i] = (TcsStatic){.name = one->name,
                         .type = type,
                         .is_readonly = one->is_readonly,
                         .file = file < 0 ? NULL : program->files[file]->path};
    if (is_func(type))
      bad(&m->reader, "%s can not hold a Func", one->name);
    if (was && i < was->base.static_count && was->statics[i]->name[0] &&
        was->statics[i]->type == one->type) {
      all[i].offset = was->base.statics[i].offset;
      continue;
    }
    all[i].offset = size = aligned(size, type->align);
    size += type->size;
    if (size > MOST_SIZE)
      bad(&m->reader, "the statics are too large");
  }
  program->base.statics = all;
  program->base.statics_size = size;
}

static const Routine *read_routine(Maker *m) {
  Reader *reader = &m->reader;
  Routine *routine = take_room(reader, 1, sizeof(Routine));
  routine->batch = m->batch;
  routine->name = read_string(reader, NULL);
  routine->register_count = read_count(reader);
  int32_t *types =
      take_room(reader, (size_t)routine->register_count, sizeof(int32_t));
  routine->types = types;
  routine->registers = reader->at;
  for (int32_t i = 0; i < routine->register_count; i++) {
    skip_bytes(reader, read_count(reader));
    types[i] = read_type(m);
  }
  routine->parameter_count =
      read_below(reader, INT32_MAX, "number of parameters");
  if (routine->parameter_count > routine->register_count)
    bad(reader, "%s has fewer registers than parameters", routine->name);
  routine->result = read_type(m);
  routine->instruction_count = read_count(reader);
  routine->instructions = reader->at;
  for (int32_t i = 0; i < routine->instruction_count; i++)
    skip_instruction(reader);
  if (read_int(reader) != routine->instruction_count)
    bad(reader, "%s does not have a place for each instruction", routine->name);
  routine->places = reader->at;
  skip_numbers(reader, (int64_t)routine->instruction_count * 2);
  return routine;
}

// Whether both are called in the same way.
static bool has_same_form(const Routine *a, const Routine *b) {
  return a->parameter_count == b->parameter_count && a->result == b->result &&
         (a->parameter_count == 0 ||
          memcmp(a->types, b->types,
                 (size_t)a->parameter_count * sizeof(int32_t)) == 0);
}

static void read_routines(Maker *m) {
  Program *program = m->program;
  int32_t before = m->was ? m->was->routine_count : 0;
  Table table = read_table(m, before, "function");
  program->routine_count = table.count;
  program->routines = list_of(m, m->was ? m->was->routines : NULL, before,
                              table.count, sizeof(const Routine *));
  for (int32_t i = 0; i < table.given; i++) {
    int32_t number = read_next(m, &table, "function");
    const Routine *old = number < before ? program->routines[number] : NULL;
    replaces(m, old ? old->batch : NULL);
    const Routine *now = program->routines[number] = read_routine(m);
    m->has_other_tables |= old && !has_same_form(old, now);
  }
  end_table(m, &table, "function");
}

static void read_homes(Maker *m) {
  Program *program = m->program;
  int32_t before = m->was ? m->was->routine_count : 0;
  Table table = read_table(m, before, "home");
  if (table.count != program->routine_count)
    bad(&m->reader, "not every function has a home");
  program->homes = list_of(m, m->was ? m->was->homes : NULL, before,
                           table.count, sizeof(Home));
  for (int32_t i = 0; i < table.given; i++) {
    int32_t number = read_next(m, &table, "home");
    Home home = {.file = -1};
    if (read_bool(&m->reader)) {
      home.file = read_below(&m->reader, program->file_count, "file");
      home.start = read_int(&m->reader);
    }
    program->homes[number] = home;
  }
  end_table(m, &table, "home");
}

static const char *is_like(const TcsType *type, const char *letters) {
  switch (*letters++) {
  case 'L':
    return type->kind == TCS_LIST ? is_like(type->of, letters) : NULL;
  case '?':
    return type->kind == TCS_MAYBE ? is_like(type->of, letters) : NULL;
  case '(':
    for (int32_t i = 0; *letters != ')'; i++)
      if (type->kind != TCS_VALUE || i == type->member_count ||
          !(letters = is_like(type->members[i].type, letters)))
        return NULL;
    return letters + 1;
  case 'o':
    return type->kind == TCS_CLASS || type->kind == TCS_INTERFACE ||
                   type->kind == TCS_LIST
               ? letters
               : NULL;
  default: {
    static const char plain[] = "vbyilfds";
    return type->kind <= TCS_STRING && plain[type->kind] == letters[-1]
               ? letters
               : NULL;
  }
  }
}

static uint32_t hash_text(const char *text) {
  uint32_t hash = 2166136261u;
  for (; *text; text++)
    hash = (hash ^ (uint8_t)*text) * 16777619u;
  return hash;
}

static Native *native_at(const Family *family, const char *name) {
  uint32_t at = hash_text(name) & (family->native_space - 1);
  while (family->natives[at].name && strcmp(family->natives[at].name, name))
    at = (at + 1) & (family->native_space - 1);
  return &family->natives[at];
}

static void set_natives(Maker *m, const TcsExternal *given, int32_t count) {
  Family *family = m->family;
  int32_t library = 0;
  while (library_functions[library].name)
    library++;
  family->native_space = 16;
  while (family->native_space < (uint32_t)(library + count) * 2)
    family->native_space *= 2;
  m->reader.arena = &family->arena;
  family->natives = take_room(&m->reader, family->native_space, sizeof(Native));
  for (int32_t i = 0; i < count; i++) {
    size_t size = strlen(given[i].name) + 1;
    char *name = take_room(&m->reader, size, 1);
    memcpy(name, given[i].name, size);
    *native_at(family, name) = (Native){.name = name, .call = given[i].call};
  }
  for (int32_t i = 0; i < library; i++) {
    const LibraryFunction *one = &library_functions[i];
    *native_at(family, one->name) = (Native){one->name, one->types, one->call};
  }
  m->reader.arena = &m->batch->arena;
}

// What the function has to be in C. The types it is told live as long as the
// others.
static Called call_of(Maker *m, const External *external) {
  Called called = {0};
  const TcsType *types = m->program->base.types;
  int32_t count = external->signature.parameter_count;
  m->reader.arena = &m->program->types->arena;
  const TcsType **parameters =
      take_room(&m->reader, (size_t)count, sizeof(const TcsType *));
  m->reader.arena = &m->batch->arena;
  for (int32_t k = 0; k < count; k++)
    parameters[k] = &types[external->signature.parameters[k]];
  called.types.parameters = parameters;
  called.types.parameter_count = count;
  called.types.result = &types[external->signature.result];
  if (is_func(called.types.result))
    bad(&m->reader, "%s gives a Func", external->name);
  const Native *native = native_at(m->family, external->name);
  bool is_right = native->name && external->is_runtime == !!native->letters;
  if (is_right && native->letters) {
    const char *letters = is_like(called.types.result, native->letters);
    for (int32_t i = 0; letters && i < count; i++)
      letters = *letters ? is_like(parameters[i], letters) : NULL;
    is_right = letters && !*letters;
  }
  if (!is_right)
    bad(&m->reader, "there is no function %s in C", external->name);
  called.call = native->call;
  return called;
}

static void read_externals(Maker *m) {
  Program *program = m->program;
  Reader *reader = &m->reader;
  int32_t before = m->was ? m->was->external_count : 0;
  Table table = read_table(m, before, "external");
  program->external_count = table.count;
  program->externals = list_of(m, m->was ? m->was->externals : NULL, before,
                               table.count, sizeof(const External *));
  bool is_same = m->was && m->was->types == program->types;
  program->called = list_of(m, is_same ? m->was->called : NULL,
                            is_same ? before : 0, table.count, sizeof(Called));
  for (int32_t i = 0; i < table.given; i++) {
    int32_t number = read_next(m, &table, "external");
    replaces(m, number < before ? program->externals[number]->batch : NULL);
    External *external = take_room(reader, 1, sizeof(External));
    external->batch = m->batch;
    external->name = read_string(reader, NULL);
    external->is_runtime = read_bool(reader);
    external->signature = read_signature(m);
    has_signature(m, &external->signature);
    program->externals[number] = external;
    if (is_same)
      program->called[number] =
          external->name[0] ? call_of(m, external) : (Called){0};
  }
  end_table(m, &table, "external");
  for (int32_t i = 0; !is_same && i < table.count; i++)
    if (program->externals[i]->name[0])
      program->called[i] = call_of(m, program->externals[i]);
}

static void read_order(Maker *m) {
  Program *program = m->program;
  int32_t count = program->base.static_count;
  m->reader.arena = &program->arena;
  program->static_order =
      read_numbers(&m->reader, &program->order_count, count, "static");
  m->reader.arena = &m->batch->arena;
  int32_t there = 0;
  for (int32_t i = 0; i < count; i++)
    there += program->statics[i]->name[0] != 0;
  if (program->order_count != there)
    bad(&m->reader, "the order of the statics is not one of all of them");
  bool *is_there = take_room(&m->reader, (size_t)count, sizeof(bool));
  for (int32_t i = 0; i < there; i++) {
    int32_t number = program->static_order[i];
    if (is_there[number] || !program->statics[number]->name[0])
      bad(&m->reader, "static %d has no place in the order of the statics",
          number);
    is_there[number] = true;
  }
}

// ---- What functions have to be like where a table names one

static bool is_function(const Program *program, int32_t number) {
  return number >= 0 && number < program->routine_count &&
         program->routines[number]->name[0];
}

static void function_like(Maker *m, int32_t number, const char *what,
                          int32_t parameter, int32_t result) {
  if (!is_function(m->program, number))
    bad(&m->reader, "there is no function %d for %s", number, what);
  const Routine *routine = m->program->routines[number];
  if (routine->result != result ||
      routine->parameter_count != (parameter < 0 ? 0 : 1) ||
      (parameter >= 0 && routine->types[0] != parameter))
    bad(&m->reader, "%s is not a function for %s", routine->name, what);
}

static void check_implementation(Maker *m, int32_t class,
                                 const Implementation *one) {
  const Program *program = m->program;
  const Shape *interface = program->shapes[one->interface];
  bool is_right = interface->kind == TCS_INTERFACE &&
                  one->function_count == interface->method_count;
  for (int32_t i = 0; is_right && i < one->function_count; i++) {
    const Signature *method = &interface->methods[i];
    if (!is_function(program, one->functions[i]))
      bad(&m->reader, "there is no function %d", one->functions[i]);
    const Routine *routine = program->routines[one->functions[i]];
    is_right = routine->result == method->result &&
               routine->parameter_count == method->parameter_count + 1 &&
               routine->types[0] == class;
    for (int32_t p = 0; is_right && p < method->parameter_count; p++)
      is_right = routine->types[p + 1] == method->parameters[p];
  }
  if (!is_right)
    bad(&m->reader, "%s does not implement %s", program->shapes[class]->name,
        interface->name);
}

static void check_tables(Maker *m) {
  const Program *program = m->program;
  for (int32_t i = 0; i < program->base.static_count; i++)
    if (program->statics[i]->name[0])
      function_like(m, program->statics[i]->initial, program->statics[i]->name,
                    -1, program->statics[i]->type);
  for (int32_t i = 0; i < program->base.type_count; i++) {
    const Shape *shape = program->shapes[i];
    if (shape->kind == TCS_VALUE)
      for (int32_t k = 0; k < shape->part_count; k++)
        if (shape->parts[k].number >= 0)
          function_like(m, shape->parts[k].number, shape->parts[k].name, -1,
                        shape->parts[k].type);
    if (shape->kind != TCS_CLASS)
      continue;
    function_like(m, shape->maker, shape->name, i, TCS_NONE);
    for (int32_t k = 0; k < shape->implementation_count; k++)
      check_implementation(m, i, &shape->implementations[k]);
  }
}

static void read_games(Maker *m) {
  Program *program = m->program;
  Reader *reader = &m->reader;
  reader->arena = &program->arena;
  int32_t count = read_count(reader);
  TcsGame *games = take_room(reader, (size_t)count, sizeof(TcsGame));
  for (int32_t i = 0; i < count; i++) {
    games[i].name = read_string(reader, NULL);
    games[i].make = read_function(m);
    games[i].init = read_function(m);
    games[i].frame = read_function(m);
    function_like(m, games[i].make, games[i].name, -1, TCS_NONE);
    function_like(m, games[i].init, games[i].name, -1, TCS_NONE);
    function_like(m, games[i].frame, games[i].name, TCS_FLOAT, TCS_NONE);
  }
  program->base.games = games;
  program->base.game_count = count;
  program->base.main = -1;
  if (read_bool(reader)) {
    program->base.main = read_function(m);
    function_like(m, program->base.main, "Main", -1, TCS_NONE);
  }
  reader->arena = &m->batch->arena;
}

// ---- A Patch

static void read_patch(Maker *m, const uint8_t *bytes, size_t size,
                       const TcsExternal *externals, int32_t external_count) {
  Reader *reader = &m->reader;
  Program *program = m->program;
  const Program *was = m->was;
  if (!was)
    set_natives(m, externals, external_count);
  int32_t held = was ? was->held_count : 0;
  program->held =
      list_of(m, was ? was->held : NULL, held, held + 1, sizeof(Held));
  program->held[held].batch = m->batch;
  program->held_count = held + 1;
  for (int32_t i = 0; i <= held; i++)
    program->held[i].batch->row = i;
  // The instructions of the functions are read much later.
  if (size < 5)
    bad(reader, "this is not a program of tcs");
  uint8_t *own = take_room(reader, size, 1);
  memcpy(own, bytes, size);
  reader->at = own;
  reader->end = m->batch->end = own + size;
  char mark[4];
  read_bytes(reader, mark, sizeof mark);
  if (memcmp(mark, "tcsb", 4) != 0)
    bad(reader, "this is not a program of tcs");
  int32_t version = read_int(reader);
  if (version != VERSION)
    bad(reader, "the program has form %d, and this VM reads form %d", version,
        VERSION);
  read_files(m);
  read_types(m);
  Layout layout = lay_out(m);
  read_statics(m);
  read_routines(m);
  read_homes(m);
  place_statics(m);
  read_externals(m);
  read_order(m);
  read_games(m);
  if (reader->at != reader->end)
    bad(reader, "the program goes on behind its end");
  if (m->has_lost_types)
    check_lost(m);
  if (m->has_other_tables)
    check_tables(m);
  if (layout.count > 0)
    end_types(&layout);
}

static void release_types(Types *types) {
  if (!types || --types->uses > 0)
    return;
  arena_free(&types->arena);
  free(types);
}

static void release_batch(Batch *batch) {
  if (--batch->uses > 0)
    return;
  arena_free(&batch->arena);
  free(batch);
}

static void release_family(Family *family) {
  if (--family->uses > 0)
    return;
  arena_free(&family->arena);
  free(family);
}

static bool try_patch(Maker *m, jmp_buf *back, const uint8_t *bytes,
                      size_t size, const TcsExternal *externals,
                      int32_t external_count) {
  if (setjmp(*back) != 0)
    return false;
  read_patch(m, bytes, size, externals, external_count);
  return true;
}

static TcsProgram *apply(const Program *was, const uint8_t *bytes, size_t size,
                         const TcsExternal *externals, int32_t external_count,
                         char **why) {
  char text[WHY] = "out of memory";
  jmp_buf back;
  Program *program = calloc(1, sizeof *program);
  Batch *batch = calloc(1, sizeof *batch);
  Family *family = was ? was->family : calloc(1, sizeof *family);
  Maker m = {.reader = {.arena = batch ? &batch->arena : NULL,
                        .back = &back,
                        .why = text},
             .family = family,
             .batch = batch,
             .program = program,
             .was = was};
  bool is_good = program && batch && family &&
                 try_patch(&m, &back, bytes, size, externals, external_count);
  if (why)
    *why = NULL;
  if (is_good) {
    program->family = family;
    family->uses++;
    int32_t kept = 0;
    for (int32_t i = 0; i < program->held_count; i++)
      if (program->held[i].entries > 0) {
        program->held[i].batch->uses++;
        program->held[kept++] = program->held[i];
      }
    program->held_count = kept;
    if (batch->uses == 0) { // nothing has changed
      arena_free(&batch->arena);
      free(batch);
    }
    program->types->last = program;
    vm_set_program(&program->base);
    return &program->base;
  }
  if (why) {
    *why = malloc(strlen(text) + 1);
    if (*why)
      strcpy(*why, text);
  }
  if (program) {
    release_types(program->types);
    arena_free(&program->arena);
  }
  if (batch)
    arena_free(&batch->arena);
  if (!was && family) {
    arena_free(&family->arena);
    free(family);
  }
  free(program);
  free(batch);
  return NULL;
}

TcsProgram *tcs_vm_load(const uint8_t *bytes, size_t size,
                        const TcsExternal *externals, int32_t external_count,
                        char **why) {
  return apply(NULL, bytes, size, externals, external_count, why);
}

TcsProgram *tcs_vm_patch(const TcsProgram *was, const uint8_t *bytes,
                         size_t size, char **why) {
  return apply(program_of(was), bytes, size, NULL, 0, why);
}

void tcs_vm_unload(TcsProgram *of) {
  if (!of)
    return;
  Program *program = (Program *)(void *)of;
  if (program->types->last == program)
    program->types->last = NULL;
  release_types(program->types);
  for (int32_t i = 0; i < program->held_count; i++)
    release_batch(program->held[i].batch);
  release_family(program->family);
  arena_free(&program->arena);
  free(program);
}
