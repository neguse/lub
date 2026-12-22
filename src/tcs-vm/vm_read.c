// The bytes of a module as tables. Every number is checked here or in
// vm_code.c, so that nothing has to be checked when the program runs.
#include "vm.h"

#include "vm_library.h"

#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>

enum {
  VERSION = 2,
  MOST_DEPTH = 100, // values in values; walks over a value call themselves
  MOST_SIZE = 16 * 1024 *
      1024 // bytes of one value, of an object or of all statics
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
    size_t space = size > 65536 ? size : 65536;
    if (space > (size_t)PTRDIFF_MAX - sizeof(Piece))
      return NULL;
    piece = calloc(1, sizeof(Piece) + space);
    if (!piece)
      return NULL;
    piece->size = space;
    // A large piece is full at once. The one that still has room stays in
    // front.
    if (arena->pieces && size > 32768) {
      piece->next = arena->pieces->next;
      arena->pieces->next = piece;
    } else {
      piece->next = arena->pieces;
      arena->pieces = piece;
    }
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
  arena->pieces = NULL;
}

void bad(Reader *reader, const char *format, ...) {
  va_list values;
  va_start(values, format);
  vsnprintf(reader->why, WHY, format, values);
  va_end(values);
  longjmp(*reader->back, 1);
}

void *take(Reader *reader, size_t count, size_t size) {
  if (count == 0)
    return NULL;
  void *at = count > (size_t)PTRDIFF_MAX / size
                 ? NULL
                 : arena_take(reader->arena, count * size);
  if (!at)
    bad(reader, "out of memory");
  return at;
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
  char *text = take(reader, (size_t)length + 1, 1);
  read_bytes(reader, text, (size_t)length);
  if (count)
    *count = length;
  return text;
}

static int32_t *read_numbers(Reader *reader, int32_t *count, int32_t below,
                             const char *what) {
  *count = read_count(reader);
  int32_t *numbers = take(reader, (size_t)*count, sizeof(int32_t));
  for (int32_t i = 0; i < *count; i++)
    numbers[i] = read_below(reader, below, what);
  return numbers;
}

static int32_t read_type(Reader *reader) {
  return read_below(reader, reader->module->program.type_count, "type");
}

static int32_t read_function(Reader *reader) {
  // How many functions there are comes later in the bytes: check_functions
  // looks at it.
  return read_below(reader, INT32_MAX, "function");
}

static Signature read_signature(Reader *reader) {
  Signature signature;
  signature.parameters =
      read_numbers(reader, &signature.parameter_count,
                   reader->module->program.type_count, "type");
  signature.result = read_type(reader);
  return signature;
}

// How long a table is. All of its entries follow, each behind its number.
static int32_t read_table(Reader *reader) {
  int32_t count = read_count(reader);
  if (read_int(reader) != count)
    bad(reader, "a part of the program is missing");
  return count;
}

static void read_place(Reader *reader, int32_t number) {
  if (read_int(reader) != number)
    bad(reader, "a part of the program is missing");
}

// ---- Instructions

// i a number, b a bool, L F D a constant, s a string, * numbers, t the targets
// of a switch.
static const char *const forms[INSTRUCTION_KINDS] = {
    // IntOp to LoadCaseOp
    "ii", "iL", "iF", "iD", "is", "ii", "ii", "ii", "iii", "iii", "iii", "iii",
    "iii", "ii", "iii",
    // AddItemOp to NotOp
    "ii", "ii", "iii", "ii", "i", "iiiii", "iii", "iiii", "iiiii", "iii", "ii",
    // NewValueOp to AsInterfaceOp
    "i*", "iii", "i", "i*", "i*", "ii*", "iii", "ii", "ii",
    // CallOp to StopOp
    "ii*", "ii*", "iii*", "ii*", "i", "ibi", "iti", "i", "i"};

void *grown(Reader *reader, void *array, int32_t *space, int64_t need,
            size_t item) {
  if (need <= *space)
    return array;
  int64_t more = need + need / 2 + 16;
  if (more > INT32_MAX)
    bad(reader, "out of memory");
  void *to = arena_take(reader->scratch, (size_t)more * item);
  if (!to)
    bad(reader, "out of memory");
  if (*space > 0)
    memcpy(to, array, (size_t)*space * item);
  *space = (int32_t)more;
  return to;
}

static void read_list(Reader *reader, Instruction *into, int32_t each) {
  into->count = read_count(reader);
  int64_t numbers = (int64_t)into->count * each;
  into->list =
      grown(reader, into->list, &into->space, numbers, sizeof(int32_t));
  for (int64_t i = 0; i < numbers; i++)
    into->list[i] = read_int(reader);
}

void read_instruction(Reader *reader, Instruction *into) {
  into->kind = read_below(reader, INSTRUCTION_KINDS, "instruction");
  into->count = 0;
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
      // Only looked over here. vm_code.c makes the string.
      into->count = read_count(reader);
      into->text = (const char *)reader->at;
      reader->at += into->count;
      break;
    case '*':
      read_list(reader, into, 1);
      break;
    default:
      read_list(reader, into, 2);
    }
  }
}

// ---- Types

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

static void read_type_info(Reader *reader, int32_t number) {
  Module *module = reader->module;
  TcsType *type = &module->types[number];
  Shape *shape = &module->shapes[number];
  type->name = read_string(reader, NULL);
  int32_t kind = read_below(reader, 9, "shape");
  if ((number <= TCS_STRING) != (kind == 0))
    bad(reader, "type %d stands in the wrong place", number);
  switch (kind) {
  case 0:
    if (read_below(reader, TCS_STRING + 1, "plain type") != number)
      bad(reader, "type %d stands in the wrong place", number);
    set_plain(type, number);
    break;
  case 1: {
    type->kind = TCS_ENUM;
    type->size = 4;
    type->align = IN_STRUCT(int32_t);
    type->member_count = read_count(reader);
    TcsMember *names =
        take(reader, (size_t)type->member_count, sizeof(TcsMember));
    for (int32_t i = 0; i < type->member_count; i++) {
      names[i].name = read_string(reader, NULL);
      names[i].number = read_int(reader);
    }
    type->members = names;
    break;
  }
  case 2: {
    type->kind = TCS_VALUE;
    type->member_count = read_count(reader);
    TcsMember *parts =
        take(reader, (size_t)type->member_count, sizeof(TcsMember));
    shape->defaults = take(reader, (size_t)type->member_count, sizeof(int32_t));
    for (int32_t i = 0; i < type->member_count; i++) {
      parts[i].name = read_string(reader, NULL);
      parts[i].type = &module->types[read_type(reader)];
      shape->defaults[i] = read_bool(reader) ? read_function(reader) : -1;
    }
    type->members = parts;
    break;
  }
  case 3: {
    type->kind = TCS_MAYBE;
    type->of = &module->types[read_type(reader)];
    TcsMember *member = take(reader, 1, sizeof(TcsMember));
    member->name = "";
    member->type = type->of;
    type->members = member;
    type->member_count = 1;
    break;
  }
  case 4: {
    type->kind = TCS_UNION;
    type->member_count = read_count(reader);
    if (type->member_count == 0)
      bad(reader, "%s has no cases", type->name);
    TcsMember *cases =
        take(reader, (size_t)type->member_count, sizeof(TcsMember));
    for (int32_t i = 0; i < type->member_count; i++) {
      cases[i].type = &module->types[read_type(reader)];
      cases[i].is_boxed = read_bool(reader);
    }
    type->members = cases;
    break;
  }
  case 5: {
    set_pointer(type, TCS_CLASS);
    type->member_count = read_count(reader);
    TcsMember *fields =
        take(reader, (size_t)type->member_count, sizeof(TcsMember));
    shape->required = take(reader, (size_t)type->member_count, sizeof(bool));
    for (int32_t i = 0; i < type->member_count; i++) {
      fields[i].name = read_string(reader, NULL);
      fields[i].type = &module->types[read_type(reader)];
      shape->required[i] = read_bool(reader);
    }
    type->members = fields;
    shape->maker = read_function(reader);
    shape->implementation_count = read_count(reader);
    shape->implementations = take(reader, (size_t)shape->implementation_count,
                                  sizeof(Implementation));
    for (int32_t i = 0; i < shape->implementation_count; i++) {
      Implementation *one = &shape->implementations[i];
      one->interface = read_type(reader);
      one->functions =
          read_numbers(reader, &one->function_count, INT32_MAX, "function");
    }
    break;
  }
  case 6:
    set_pointer(type, TCS_INTERFACE);
    shape->method_count = read_count(reader);
    shape->methods =
        take(reader, (size_t)shape->method_count, sizeof(Signature));
    for (int32_t i = 0; i < shape->method_count; i++)
      shape->methods[i] = read_signature(reader);
    break;
  case 7:
    set_pointer(type, TCS_LIST);
    type->of = &module->types[read_type(reader)];
    break;
  default:
    set_pointer(type, TCS_FUNC);
    shape->method_count = 1;
    shape->methods = take(reader, 1, sizeof(Signature));
    shape->methods[0] = read_signature(reader);
  }
}

static uint32_t aligned(uint32_t at, uint32_t align) {
  return (at + align - 1) & ~(align - 1);
}

static void set_layout(Reader *reader, const TcsType *type, int32_t outside);

// A Func points into the stack, so it is nowhere but in registers.
static const TcsType *kept(Reader *reader, const TcsType *in,
                           const TcsType *type) {
  if (type->kind == TCS_FUNC ||
      (type->kind == TCS_MAYBE && type->of->kind == TCS_FUNC))
    bad(reader, "%s can not hold a %s", in->name, type->name);
  return type;
}

static int32_t depth_of(Reader *reader, const TcsType *type, int32_t outside) {
  set_layout(reader, type, outside + 1);
  return reader->module->shapes[type - reader->module->types].depth;
}

// Where the parts of a value lie, as C would lay them out. `outside` is the
// number of values this one was reached through.
static void set_layout(Reader *reader, const TcsType *of, int32_t outside) {
  Module *module = reader->module;
  int32_t number = (int32_t)(of - module->types);
  TcsType *type = &module->types[number];
  Shape *shape = &module->shapes[number];
  if (shape->depth > 0)
    return;
  if (shape->depth < 0)
    bad(reader, "%s holds itself", type->name);
  if (type->kind != TCS_VALUE && type->kind != TCS_MAYBE &&
      type->kind != TCS_UNION) {
    shape->depth = 1;
    return;
  }
  if (outside > MOST_DEPTH)
    bad(reader, "%s lies too deep in other values", type->name);
  shape->depth = -1;
  int32_t depth = 0;
  uint32_t size = 0, align = 1;
  TcsMember *members = (TcsMember *)type->members;
  bool is_union = type->kind == TCS_UNION;
  uint32_t head = 0; // of a union and a T?: where the value starts
  if (type->kind == TCS_MAYBE) {
    if (type->of->kind == TCS_MAYBE || type->of->kind == TCS_NONE)
      bad(reader, "%s holds what a T? can not hold", type->name);
    if (tcs_is_pointer(type->of)) {
      TcsKind kind = type->kind;
      set_pointer(type, type->of->kind);
      type->kind = kind;
      type->has_pointers = type->of->kind != TCS_FUNC;
      shape->depth = 1;
      return;
    }
  }
  for (int32_t i = 0; i < type->member_count; i++) {
    const TcsType *part = kept(reader, type, members[i].type);
    if (is_union && members[i].is_boxed) {
      if (part->kind != TCS_VALUE && part->kind != TCS_UNION)
        bad(reader, "%s has a boxed case that is no value", type->name);
      type->has_pointers = true;
      if (align < IN_STRUCT(pointer))
        align = IN_STRUCT(pointer);
      continue;
    }
    int32_t deep = depth_of(reader, part, outside);
    if (deep > depth)
      depth = deep;
    if (align < part->align)
      align = part->align;
    type->has_pointers |= part->has_pointers;
  }
  if (depth >= MOST_DEPTH)
    bad(reader, "%s holds values in values in values", type->name);
  if (type->kind != TCS_VALUE) {
    head = aligned(4, align);
    if (align < IN_STRUCT(int32_t))
      align = IN_STRUCT(int32_t);
  }
  for (int32_t i = 0; i < type->member_count; i++) {
    const TcsType *part = members[i].type;
    if (is_union)
      members[i].name = part->name;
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
      bad(reader, "a %s is too large", type->name);
  }
  if (size == 0)
    size = 1;
  type->size = aligned(size, align);
  type->align = align;
  shape->depth = depth + 1;
}

static void set_fields(Reader *reader, TcsType *type) {
  uint32_t size = 0, align = 1;
  TcsMember *fields = (TcsMember *)type->members;
  for (int32_t i = 0; i < type->member_count; i++) {
    const TcsType *field = kept(reader, type, fields[i].type);
    if (align < field->align)
      align = field->align;
    size = aligned(size, field->align);
    fields[i].offset = size;
    size += field->size;
    if (size > MOST_SIZE)
      bad(reader, "a %s is too large", type->name);
  }
  type->object_size = aligned(size ? size : 1, align);
}

static void find_data(Reader *reader) {
  Module *module = reader->module;
  int32_t count = module->program.type_count;
  module->is_data = take(reader, (size_t)count, sizeof(bool));
  for (int32_t i = 0; i < count; i++)
    module->is_data[i] = module->types[i].kind < TCS_CLASS;
  for (bool is_done = false; !is_done;) {
    is_done = true;
    for (int32_t i = 0; i < count; i++) {
      const TcsType *type = &module->types[i];
      if (type->kind == TCS_ENUM)
        continue;
      for (int32_t k = 0; module->is_data[i] && k < type->member_count; k++)
        if (!module->is_data[type->members[k].type - module->types])
          module->is_data[i] = is_done = false;
    }
  }
}

static void read_types(Reader *reader) {
  Module *module = reader->module;
  int32_t count = read_table(reader);
  if (count <= TCS_STRING)
    bad(reader, "the plain types are missing");
  module->types = take(reader, (size_t)count, sizeof(TcsType));
  module->shapes = take(reader, (size_t)count, sizeof(Shape));
  module->program.types = module->types;
  module->program.type_count = count;
  for (int32_t i = 0; i < count; i++) {
    read_place(reader, i);
    read_type_info(reader, i);
  }
  for (int32_t i = 0; i < count; i++)
    set_layout(reader, &module->types[i], 0);
  for (int32_t i = 0; i < count; i++) {
    if (module->types[i].kind == TCS_CLASS)
      set_fields(reader, &module->types[i]);
    if (module->types[i].kind == TCS_LIST)
      kept(reader, &module->types[i], module->types[i].of);
  }
  find_data(reader);
}

// ---- The rest of the tables

static void read_files(Reader *reader) {
  Module *module = reader->module;
  module->file_count = read_table(reader);
  module->files = take(reader, (size_t)module->file_count, sizeof(File));
  for (int32_t i = 0; i < module->file_count; i++) {
    File *file = &module->files[i];
    read_place(reader, i);
    file->path = read_string(reader, NULL);
    file->lines =
        read_numbers(reader, &file->line_count, INT32_MAX, "first byte");
  }
}

static void read_statics(Reader *reader) {
  Module *module = reader->module;
  int32_t count = read_table(reader);
  TcsStatic *statics = take(reader, (size_t)count, sizeof(TcsStatic));
  module->initials = take(reader, (size_t)count, sizeof(Initial));
  uint32_t size = 0;
  for (int32_t i = 0; i < count; i++) {
    Initial *initial = &module->initials[i];
    read_place(reader, i);
    statics[i].name = read_string(reader, NULL);
    statics[i].type = &module->types[read_type(reader)];
    if (statics[i].type->kind == TCS_FUNC ||
        (statics[i].type->kind == TCS_MAYBE &&
         statics[i].type->of->kind == TCS_FUNC))
      bad(reader, "%s can not hold a Func", statics[i].name);
    statics[i].is_readonly = read_bool(reader);
    statics[i].offset = size = aligned(size, statics[i].type->align);
    size += statics[i].type->size;
    if (size > MOST_SIZE)
      bad(reader, "the statics are too large");
    initial->function = read_function(reader);
    initial->written = read_string(reader, NULL);
    initial->reads =
        read_numbers(reader, &initial->read_count, count, "static");
  }
  module->program.statics = statics;
  module->program.static_count = count;
  module->program.statics_size = size;
}

static void read_order(Reader *reader) {
  Module *module = reader->module;
  int32_t count = module->program.static_count;
  const TcsStatic *statics = module->program.statics;
  int32_t in_order;
  module->static_order = read_numbers(reader, &in_order, count, "static");
  bool *is_there = take(reader, (size_t)count, sizeof(bool));
  if (in_order != count)
    bad(reader, "the order of the statics is not one of all of them");
  for (int32_t i = 0; i < count; i++) {
    if (is_there[module->static_order[i]])
      bad(reader, "%s has two places in the order of the statics",
          statics[module->static_order[i]].name);
    is_there[module->static_order[i]] = true;
  }
}

static void link(Reader *reader, int32_t to) {
  Module *module = reader->module;
  module->links = grown(reader, module->links, &module->link_space,
                        (int64_t)module->link_count + 1, sizeof(int32_t));
  module->links[module->link_count++] = to;
}

static const TcsType *register_type(Reader *reader, const Routine *routine,
                                    int32_t number) {
  if (number < 0 || number >= routine->register_count)
    bad(reader, "%s has no register %d", routine->name, number);
  return &reader->module->types[routine->registers[number].type];
}

// What calls what has to be known before the first function becomes Code.
static void link_all(Reader *reader, const Routine *routine,
                     const Instruction *instruction) {
  Module *module = reader->module;
  const int32_t *v = instruction->v;
  switch (instruction->kind) {
  case LOAD_STATIC_OP:
    if (v[1] < 0 || v[1] >= module->program.static_count)
      bad(reader, "there is no static %d", v[1]);
    link(reader, -1 - v[1]);
    break;
  case NEW_FUNC_OP:
  case CALL_OP:
    if (v[1] < 0 || v[1] >= module->routine_count)
      bad(reader, "there is no function %d", v[1]);
    link(reader, v[1]);
    break;
  case NEW_OBJECT_OP: {
    const TcsType *type = register_type(reader, routine, v[0]);
    if (type->kind != TCS_CLASS)
      bad(reader, "%s makes an object of %s", routine->name, type->name);
    link(reader, module->shapes[type - module->types].maker);
    break;
  }
  case CALL_INTERFACE_OP: {
    const TcsType *type = register_type(reader, routine, v[1]);
    if (type->kind != TCS_INTERFACE)
      bad(reader, "%s asks for a method of %s", routine->name, type->name);
    link(reader, module->routine_count + (int32_t)(type - module->types));
    break;
  }
  default:
    break;
  }
}

static void read_routine(Reader *reader, Routine *routine,
                         Instruction *instruction) {
  Module *module = reader->module;
  routine->name = read_string(reader, NULL);
  routine->register_count = read_count(reader);
  routine->registers =
      take(reader, (size_t)routine->register_count, sizeof(Register));
  for (int32_t i = 0; i < routine->register_count; i++) {
    routine->registers[i].name = read_string(reader, NULL);
    routine->registers[i].type = read_type(reader);
  }
  routine->parameter_count =
      read_below(reader, INT32_MAX, "number of parameters");
  if (routine->parameter_count > routine->register_count)
    bad(reader, "%s has fewer registers than parameters", routine->name);
  routine->result = read_type(reader);
  if (module->types[routine->result].kind == TCS_FUNC)
    bad(reader, "%s gives a Func", routine->name);
  routine->instruction_count = read_count(reader);
  routine->instructions = reader->at;
  routine->link = module->link_count;
  for (int32_t i = 0; i < routine->instruction_count; i++) {
    read_instruction(reader, instruction);
    link_all(reader, routine, instruction);
    if (instruction->kind != NEW_FUNC_OP)
      continue;
    int32_t function = instruction->v[1];
    int32_t *keeps = &module->routines[function].keeps;
    if (*keeps >= 0 && *keeps != instruction->count)
      bad(reader, "function %d keeps two different numbers of values",
          function);
    *keeps = instruction->count;
  }
  routine->link_count = module->link_count - routine->link;
  if (read_int(reader) != routine->instruction_count)
    bad(reader, "%s does not have a place for each instruction", routine->name);
  routine->places = reader->at;
  for (int32_t i = 0; i < routine->instruction_count; i++) {
    read_int(reader);
    read_int(reader);
  }
}

static void read_homes(Reader *reader) {
  Module *module = reader->module;
  if (read_table(reader) != module->routine_count)
    bad(reader, "not every function has a home");
  for (int32_t i = 0; i < module->routine_count; i++) {
    Routine *routine = &module->routines[i];
    read_place(reader, i);
    routine->file = -1;
    if (!read_bool(reader))
      continue;
    routine->file = read_below(reader, module->file_count, "file");
    routine->start = read_int(reader);
  }
}

static void read_routines(Reader *reader) {
  Module *module = reader->module;
  module->routine_count = read_table(reader);
  module->routines =
      take(reader, (size_t)module->routine_count, sizeof(Routine));
  for (int32_t i = 0; i < module->routine_count; i++)
    module->routines[i].keeps = -1;
  Instruction instruction = {0};
  for (int32_t i = 0; i < module->routine_count; i++) {
    read_place(reader, i);
    read_routine(reader, &module->routines[i], &instruction);
  }
  int32_t *links = take(reader, (size_t)module->link_count, sizeof(int32_t));
  if (module->link_count)
    memcpy(links, module->links, (size_t)module->link_count * sizeof(int32_t));
  module->links = links;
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

// The function of the standard library with this name. NULL when there is none,
// or when it takes or gives something else.
static TcsNative find_library(const char *name, const TcsSignature *types) {
  for (const LibraryFunction *it = library_functions; it->name; it++) {
    if (strcmp(it->name, name))
      continue;
    const char *letters = is_like(types->result, it->types);
    for (int32_t i = 0; letters && i < types->parameter_count; i++)
      letters = *letters ? is_like(types->parameters[i], letters) : NULL;
    return letters && !*letters ? it->call : NULL;
  }
  return NULL;
}

static uint32_t hash_text(const char *text) {
  uint32_t hash = 2166136261u;
  for (; *text; text++)
    hash = (hash ^ (uint8_t)*text) * 16777619u;
  return hash;
}

static void read_externals(Reader *reader, const TcsExternal *given,
                           int32_t given_count) {
  Module *module = reader->module;
  uint32_t size = 16;
  while (size < (uint32_t)given_count * 2)
    size *= 2;
  const TcsExternal **by_hash = take(reader, size, sizeof(const TcsExternal *));
  for (int32_t i = 0; i < given_count; i++) {
    uint32_t at = hash_text(given[i].name) & (size - 1);
    while (by_hash[at])
      at = (at + 1) & (size - 1);
    by_hash[at] = &given[i];
  }
  module->external_count = read_table(reader);
  module->externals =
      take(reader, (size_t)module->external_count, sizeof(External));
  for (int32_t i = 0; i < module->external_count; i++) {
    External *external = &module->externals[i];
    read_place(reader, i);
    external->name = read_string(reader, NULL);
    bool is_runtime = read_bool(reader);
    external->signature = read_signature(reader);
    int32_t count = external->signature.parameter_count;
    const TcsType **parameters =
        take(reader, (size_t)count, sizeof(const TcsType *));
    for (int32_t k = 0; k < count; k++)
      parameters[k] = &module->types[external->signature.parameters[k]];
    external->types.parameters = parameters;
    external->types.parameter_count = count;
    external->types.result = &module->types[external->signature.result];
    if (external->types.result->kind == TCS_FUNC)
      bad(reader, "%s gives a Func", external->name);
    if (is_runtime) {
      external->call = find_library(external->name, &external->types);
    } else {
      for (uint32_t at = hash_text(external->name) & (size - 1); by_hash[at];
           at = (at + 1) & (size - 1))
        if (strcmp(by_hash[at]->name, external->name) == 0) {
          external->call = by_hash[at]->call;
          break;
        }
    }
    if (!external->call)
      bad(reader, "there is no function %s in C", external->name);
  }
}

// ---- What functions have to be like where a table names one

void function_like(Reader *reader, const Module *module, int32_t number,
                   const char *what, int32_t parameter, int32_t result) {
  if (number >= module->routine_count)
    bad(reader, "there is no function %d for %s", number, what);
  const Routine *routine = &module->routines[number];
  bool is_right = routine->result == result && routine->keeps <= 0 &&
                  routine->parameter_count == (parameter < 0 ? 0 : 1) &&
                  (parameter < 0 || routine->registers[0].type == parameter);
  if (!is_right)
    bad(reader, "%s is not a function for %s", routine->name, what);
}

static void check_functions(Reader *reader) {
  Module *module = reader->module;
  const TcsProgram *program = &module->program;
  for (int32_t i = 0; i < program->static_count; i++)
    function_like(reader, module, module->initials[i].function,
                  program->statics[i].name, -1,
                  (int32_t)(program->statics[i].type - module->types));
  for (int32_t i = 0; i < program->type_count; i++) {
    const TcsType *type = &module->types[i];
    Shape *shape = &module->shapes[i];
    if (type->kind == TCS_VALUE)
      for (int32_t k = 0; k < type->member_count; k++)
        if (shape->defaults[k] >= 0)
          function_like(reader, module, shape->defaults[k],
                        type->members[k].name, -1,
                        (int32_t)(type->members[k].type - module->types));
    if (type->kind != TCS_CLASS)
      continue;
    function_like(reader, module, shape->maker, type->name, i, TCS_NONE);
    module->routines[shape->maker].is_maker = true;
    for (int32_t k = 0; k < shape->implementation_count; k++) {
      Implementation *one = &shape->implementations[k];
      const Shape *interface = &module->shapes[one->interface];
      if (module->types[one->interface].kind != TCS_INTERFACE ||
          one->function_count != interface->method_count)
        bad(reader, "%s does not implement %s", type->name,
            module->types[one->interface].name);
      for (int32_t m = 0; m < one->function_count; m++) {
        const Signature *method = &interface->methods[m];
        int32_t function = one->functions[m];
        if (function >= module->routine_count)
          bad(reader, "there is no function %d", function);
        const Routine *routine = &module->routines[function];
        bool is_right =
            routine->keeps <= 0 && routine->result == method->result &&
            routine->parameter_count == method->parameter_count + 1 &&
            routine->registers[0].type == i;
        for (int32_t p = 0; is_right && p < method->parameter_count; p++)
          is_right = routine->registers[p + 1].type == method->parameters[p];
        if (!is_right)
          bad(reader, "%s does not implement %s", type->name,
              module->types[one->interface].name);
      }
    }
  }
}

// An interface names the classes that have it.
static void set_classes(Reader *reader) {
  Module *module = reader->module;
  int32_t count = module->program.type_count;
  for (int32_t i = 0; i < count; i++)
    for (int32_t k = 0; k < module->shapes[i].implementation_count; k++)
      module->types[module->shapes[i].implementations[k].interface]
          .member_count++;
  for (int32_t i = 0; i < count; i++) {
    TcsType *type = &module->types[i];
    if (type->kind != TCS_INTERFACE)
      continue;
    type->members = take(reader, (size_t)type->member_count, sizeof(TcsMember));
    type->member_count = 0;
  }
  for (int32_t i = 0; i < count; i++)
    for (int32_t k = 0; k < module->shapes[i].implementation_count; k++) {
      TcsType *type =
          &module->types[module->shapes[i].implementations[k].interface];
      TcsMember *classes = (TcsMember *)type->members;
      classes[type->member_count++] =
          (TcsMember){.name = module->types[i].name, .type = &module->types[i]};
    }
}

static void read_games(Reader *reader) {
  Module *module = reader->module;
  int32_t count = read_count(reader);
  TcsGame *games = take(reader, (size_t)count, sizeof(TcsGame));
  for (int32_t i = 0; i < count; i++) {
    games[i].name = read_string(reader, NULL);
    games[i].start = read_function(reader);
    games[i].frame = read_function(reader);
    function_like(reader, module, games[i].start, games[i].name, -1, TCS_NONE);
    function_like(reader, module, games[i].frame, games[i].name, TCS_FLOAT,
                  TCS_NONE);
  }
  module->program.games = games;
  module->program.game_count = count;
  module->program.main = -1;
  if (read_bool(reader)) {
    module->program.main = read_function(reader);
    function_like(reader, module, module->program.main, "Main", -1, TCS_NONE);
  }
}

void read_mark(Reader *reader, const char *what) {
  char mark[4];
  read_bytes(reader, mark, sizeof mark);
  if (memcmp(mark, "tcsb", 4) != 0)
    bad(reader, "this is not %s of tcs", what);
  int32_t version = read_int(reader);
  if (version != VERSION)
    bad(reader, "%s has form %d, and this VM reads form %d", what, version,
        VERSION);
}

static void read_module(Reader *reader, const TcsExternal *externals,
                        int32_t external_count) {
  read_mark(reader, "a module");
  read_files(reader);
  read_types(reader);
  read_statics(reader);
  read_routines(reader);
  read_homes(reader);
  read_externals(reader, externals, external_count);
  read_order(reader);
  read_games(reader);
  if (read_bool(reader))
    bad(reader, "there is no state yet for a plan");
  if (reader->at != reader->end)
    bad(reader, "the module goes on behind its end");
  check_functions(reader);
  set_classes(reader);
}

TcsProgram *tcs_vm_load(const uint8_t *bytes, size_t size,
                        const TcsExternal *externals, int32_t external_count,
                        char **why) {
  char text[WHY] = "out of memory";
  Module *module = calloc(1, sizeof *module);
  jmp_buf back;
  if (module) {
    if (setjmp(back) == 0) {
      Reader reader = {.arena = &module->arena,
                       .scratch = &module->scratch,
                       .module = module,
                       .back = &back,
                       .why = text};
      module->size = size;
      module->bytes = take(&reader, size + 1, 1);
      memcpy(module->bytes, bytes, size);
      reader.at = module->bytes;
      reader.end = module->bytes + size;
      read_module(&reader, externals, external_count);
      prepare_code(&reader);
      write_code(&reader, &module->plain, true, NULL);
      module->program.start = vm_start;
      module->program.call = vm_call;
      module->program.callers = vm_callers;
      module->program.local = vm_local;
      module->program.ended = vm_ended;
      module->program.attach = vm_attach;
      module->program.detach = vm_detach;
      arena_free(&module->scratch);
      if (why)
        *why = NULL;
      return &module->program;
    }
    tcs_vm_unload(&module->program);
  }
  if (why) {
    *why = malloc(strlen(text) + 1);
    if (*why)
      strcpy(*why, text);
  }
  return NULL;
}

void tcs_vm_unload(TcsProgram *program) {
  if (!program)
    return;
  Module *module = (Module *)(void *)program;
  arena_free(&module->arena);
  arena_free(&module->scratch);
  free(module);
}
