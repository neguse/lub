// Puts a program in the place of another one while the state goes on, as a plan
// says (src/tcs/Contract/Plan.cs).
//
// The state is built a second time, in a heap of its own under the new program.
// The old one is only read, so when something can not go on, the new heap is
// given back and nothing has happened.
//
// The code of the new program runs while the objects are not whole yet, but
// only its initial values, and these read nothing but data (check_initials in
// vm_code.c).
#include "vm.h"

#include "tcs_c.h"

#include <stdio.h>
#include <stdlib.h>

// ---- The plan, read and checked: what it says fits both programs

typedef enum PlanKind {
  LOST,
  GONE,
  AS_IT_IS,
  ENUM_PLAN,
  VALUE_PLAN,
  MAYBE_PLAN,
  UNION_PLAN,
  LIST_PLAN,
  CLASS_PLAN,
  BY_ITS_CLASS,
  PLAN_KINDS
} PlanKind;

// What a name, a case, a part or a field becomes, or from where it comes.
typedef enum EntryKind {
  TO,
  INSTEAD,
  ENTRY_GONE,
  FROM,
  FILL,
  AS_MADE,
  ENTRY_LOST,
  REFUSED // `number` is a class
} EntryKind;

typedef struct Entry {
  EntryKind kind;
  int32_t number;
  const char *why;
} Entry;

typedef struct TypePlan {
  PlanKind kind;
  const TcsType *type; // of the new program
  const char *why;
  Entry *entries;
  int32_t entry_count;
  int32_t renew; // of a class: a function, or -1
  bool is_copy;  // the new value has the same bytes, and no pointer in it
} TypePlan;

typedef struct Plan {
  const Module *was, *now;
  int32_t *statics; // for each new one the number of the old one, or -1
  TypePlan *types;  // for each old one
  const char **notes;
  int32_t note_count;
  bool can_go;    // there is something in it that says `gone`
  bool can_renew; // or a function that puts an object in order
} Plan;

static int32_t number_in(const Module *module, const TcsType *type) {
  return (int32_t)(type - module->types);
}

static void read_entries(Reader *reader, Plan *plan, TypePlan *type,
                         const EntryKind *kinds, int32_t kind_count) {
  type->entry_count = read_count(reader);
  type->entries = take(reader, (size_t)type->entry_count, sizeof(Entry));
  for (int32_t i = 0; i < type->entry_count; i++) {
    Entry *entry = &type->entries[i];
    entry->kind = kinds[read_below(reader, kind_count, "entry")];
    if (entry->kind != AS_MADE && entry->kind != ENTRY_GONE &&
        entry->kind != ENTRY_LOST)
      entry->number = read_int(reader);
    if (entry->kind == INSTEAD || entry->kind == ENTRY_GONE ||
        entry->kind == ENTRY_LOST)
      entry->why = read_string(reader, NULL);
    plan->can_go |= entry->kind == ENTRY_GONE;
  }
}

static void read_type_plan(Reader *reader, Plan *plan, TypePlan *type) {
  static const EntryKind names[] = {TO, INSTEAD}, cases[] = {TO, ENTRY_GONE},
                         parts[] = {FROM, FILL, ENTRY_LOST},
                         fields[] = {FROM, AS_MADE, ENTRY_LOST};
  type->kind = (PlanKind)read_below(reader, PLAN_KINDS, "plan");
  if (type->kind == LOST || type->kind == GONE) {
    type->why = read_string(reader, NULL);
    plan->can_go |= type->kind == GONE;
    return;
  }
  if (type->kind == AS_IT_IS)
    return;
  type->type =
      &plan->now
           ->types[read_below(reader, plan->now->program.type_count, "type")];
  switch (type->kind) {
  case ENUM_PLAN:
    read_entries(reader, plan, type, names, 2);
    break;
  case VALUE_PLAN:
    read_entries(reader, plan, type, parts, 3);
    break;
  case UNION_PLAN:
    read_entries(reader, plan, type, cases, 2);
    break;
  case CLASS_PLAN:
    read_entries(reader, plan, type, fields, 3);
    type->renew = -1;
    if (read_bool(reader)) {
      type->renew = read_below(reader, plan->now->routine_count, "function");
      plan->can_renew = true;
    }
    break;
  case BY_ITS_CLASS:
    type->entry_count = read_count(reader);
    type->entries = take(reader, (size_t)type->entry_count, sizeof(Entry));
    for (int32_t i = 0; i < type->entry_count; i++) {
      type->entries[i].kind = REFUSED;
      type->entries[i].number =
          read_below(reader, plan->was->program.type_count, "class");
      type->entries[i].why = read_string(reader, NULL);
    }
    break;
  default:
    break;
  }
}

#if defined(__GNUC__) || defined(__clang__)
__attribute__((noreturn, cold))
#elif defined(_MSC_VER)
__declspec(noreturn)
#endif
static void does_not_fit(Reader *reader, const char *name) {
  bad(reader, "the plan does not fit the programs: %s", name);
}

static void has_to(Reader *reader, bool is_so, const char *name) {
  if (!is_so)
    does_not_fit(reader, name);
}

static bool in_range(int32_t number, int32_t count) {
  return number >= 0 && number < count;
}

// Whether a value of an old type becomes one of the new type, if it can go on
// at all.
static bool leads_to(const Plan *plan, const TcsType *was, const TcsType *now) {
  const TypePlan *type = &plan->types[number_in(plan->was, was)];
  if (type->kind == LOST || type->kind == GONE)
    return true;
  if (type->kind == AS_IT_IS)
    return number_in(plan->was, was) == number_in(plan->now, now);
  return type->type == now;
}

static const Shape *shape_of(const Module *module, const TcsType *type) {
  return &module->shapes[number_in(module, type)];
}

static bool has_interface(const TcsType *interface, const TcsType *type) {
  for (int32_t i = 0; i < interface->member_count; i++)
    if (interface->members[i].type == type)
      return true;
  return false;
}

static const Entry *refusal(const TypePlan *interface, int32_t class) {
  for (int32_t i = 0; i < interface->entry_count; i++)
    if (interface->entries[i].number == class)
      return &interface->entries[i];
  return NULL;
}

static void check_members(Reader *reader, const Plan *plan, const TcsType *was,
                          const TypePlan *type) {
  const TcsType *now = type->type;
  const Shape *shape = shape_of(plan->now, now);
  has_to(reader, type->entry_count == now->member_count, was->name);
  for (int32_t i = 0; i < type->entry_count; i++) {
    const Entry *entry = &type->entries[i];
    const TcsMember *into = &now->members[i];
    if (entry->kind == FROM)
      has_to(reader,
             in_range(entry->number, was->member_count) &&
                 leads_to(plan, was->members[entry->number].type, into->type),
             was->name);
    if (entry->kind == FILL)
      has_to(reader, entry->number >= 0 && entry->number == shape->defaults[i],
             was->name);
    if (entry->kind == AS_MADE)
      has_to(reader, !shape->required[i], was->name);
  }
}

static void check_type_plan(Reader *reader, const Plan *plan, int32_t number) {
  static const TcsKind kinds[PLAN_KINDS] = {
      [ENUM_PLAN] = TCS_ENUM,        [VALUE_PLAN] = TCS_VALUE,
      [MAYBE_PLAN] = TCS_MAYBE,      [UNION_PLAN] = TCS_UNION,
      [LIST_PLAN] = TCS_LIST,        [CLASS_PLAN] = TCS_CLASS,
      [BY_ITS_CLASS] = TCS_INTERFACE};
  const TypePlan *type = &plan->types[number];
  const TcsType *was = &plan->was->types[number], *now = type->type;
  if (type->kind == LOST || type->kind == GONE)
    return;
  if (type->kind == AS_IT_IS) {
    has_to(reader, was->kind <= TCS_STRING, was->name);
    return;
  }
  has_to(reader, was->kind == kinds[type->kind] && now->kind == was->kind,
         was->name);
  switch (type->kind) {
  case ENUM_PLAN:
    has_to(reader, type->entry_count == was->member_count, was->name);
    for (int32_t i = 0; i < type->entry_count; i++) {
      bool is_there = false;
      for (int32_t k = 0; k < now->member_count && !is_there; k++)
        is_there = now->members[k].number == type->entries[i].number;
      has_to(reader, is_there, was->name);
    }
    break;
  case UNION_PLAN:
    has_to(reader, type->entry_count == was->member_count, was->name);
    for (int32_t i = 0; i < type->entry_count; i++)
      if (type->entries[i].kind == TO)
        has_to(reader,
               in_range(type->entries[i].number, now->member_count) &&
                   leads_to(plan, was->members[i].type,
                            now->members[type->entries[i].number].type),
               was->name);
    break;
  case VALUE_PLAN:
    check_members(reader, plan, was, type);
    break;
  case CLASS_PLAN:
    check_members(reader, plan, was, type);
    if (type->renew >= 0)
      function_like(reader, plan->now, type->renew, was->name,
                    number_in(plan->now, now), TCS_NONE);
    break;
  case MAYBE_PLAN:
  case LIST_PLAN:
    has_to(reader, leads_to(plan, was->of, now->of), was->name);
    break;
  default:
    for (int32_t i = 0; i < was->member_count; i++) {
      int32_t class = number_in(plan->was, was->members[i].type);
      const TypePlan *own = &plan->types[class];
      has_to(reader,
             own->kind != CLASS_PLAN || refusal(type, class) ||
                 has_interface(now, own->type),
             was->name);
    }
  }
}

// Values of such a type can be copied many at a time. It goes round until
// nothing changes, since a type can stand before those that it is made of.
static bool is_copy(const Plan *plan, int32_t number) {
  const TypePlan *type = &plan->types[number];
  const TcsType *was = &plan->was->types[number], *now = type->type;
  if (type->kind == AS_IT_IS)
    return !was->has_pointers;
  if (type->kind != ENUM_PLAN && type->kind != VALUE_PLAN)
    return false;
  if (now->size != was->size || now->member_count != was->member_count)
    return false;
  for (int32_t i = 0; i < type->entry_count; i++) {
    const Entry *entry = &type->entries[i];
    if (type->kind == ENUM_PLAN) {
      if (entry->kind != TO || entry->number != was->members[i].number)
        return false;
      continue;
    }
    if (entry->kind != FROM ||
        was->members[entry->number].offset != now->members[i].offset ||
        !plan->types[number_in(plan->was, was->members[entry->number].type)]
             .is_copy)
      return false;
  }
  return true;
}

static void read_plan(Reader *reader, Plan *plan) {
  const Module *was = plan->was, *now = plan->now;
  read_mark(reader, "a plan");
  int32_t statics = now->program.static_count, types = was->program.type_count;
  has_to(reader, read_int(reader) == statics, "statics");
  plan->statics = take(reader, (size_t)statics, sizeof(int32_t));
  for (int32_t i = 0; i < statics; i++)
    plan->statics[i] =
        read_below(reader, 2, "plan") == 0
            ? read_below(reader, was->program.static_count, "static")
            : -1;
  has_to(reader, read_int(reader) == types, "types");
  plan->types = take(reader, (size_t)types, sizeof(TypePlan));
  for (int32_t i = 0; i < types; i++)
    read_type_plan(reader, plan, &plan->types[i]);
  plan->note_count = read_count(reader);
  plan->notes = take(reader, (size_t)plan->note_count, sizeof(const char *));
  for (int32_t i = 0; i < plan->note_count; i++)
    plan->notes[i] = read_string(reader, NULL);
  if (reader->at != reader->end)
    bad(reader, "the plan goes on behind its end");
  for (int32_t i = 0; i < types; i++)
    check_type_plan(reader, plan, i);
  for (int32_t i = 0; i < statics; i++)
    has_to(reader,
           plan->statics[i] < 0 ||
               leads_to(plan, was->program.statics[plan->statics[i]].type,
                        now->program.statics[i].type),
           now->program.statics[i].name);
  for (bool is_done = false; !is_done;) {
    is_done = true;
    for (int32_t i = 0; i < types; i++)
      if (!plan->types[i].is_copy && is_copy(plan, i)) {
        plan->types[i].is_copy = true;
        is_done = false;
      }
  }
}

// ---- The work

enum { CONSTANTS = 256 };

// What an old thing has become.
typedef struct Thing {
  void *made;       // NULL until something that goes on holds it. Of a value
                    // that is not boxed any more: itself
  const char *gone; // a list or a boxed value that can not go on
} Thing;

typedef struct Note {
  const char *why, *end; // `end` says what stands there now
  char *path;            // of the first place
  int32_t count;
} Note;

typedef struct Mover {
  TcsHeap *from, *into;
  const Plan *plan;
  TcsWalk walk; // the old things. Each has its number + 1 in its block
  Thing *things;
  int32_t thing_space;
  int32_t *queue; // the numbers of those that are made and not filled yet
  int32_t queue_count;
  // Where the value that is being moved stands in the old state, as TcsFound
  // has it, and what in the new one gets it.
  int32_t holder;
  const char *start;
  void *filling;
  Note *notes;
  int32_t note_count, note_space;
  TcsBytes lost; // why it does not go on
  struct {
    const TcsString *was;
    TcsString *made;
  } constants[CONSTANTS];
} Mover;

static void *room_for(Mover *m, void *array, size_t count, size_t size) {
  void *larger = realloc(array, count * size);
  if (!larger)
    tcs_stop(m->into, "out of memory");
  return larger;
}

static void *new_thing(Mover *m, const TcsType *type, size_t size,
                       uint32_t flags) {
  void *thing = tcs_take_old(m->into, type, size, flags);
  if (!thing)
    tcs_stop(m->into, "out of memory");
  // A stop looks into everything as it is then.
  return memset(thing, 0, size);
}

static const TypePlan *plan_of(const Mover *m, const TcsType *type) {
  return &m->plan->types[number_in(m->plan->was, type)];
}

static void put_text(TcsBytes *into, const char *text) {
  size_t length = strlen(text);
  if (into->space - into->size <= length) {
    size_t space = (into->size + length) * 2 + 64;
    uint8_t *bytes = realloc(into->bytes, space);
    if (!bytes)
      return;
    into->bytes = bytes;
    into->space = space;
  }
  memcpy(into->bytes + into->size, text, length + 1);
  into->size += length;
}

TCS_STOPS static void lose_at(Mover *m, int32_t holder, size_t offset,
                              const TcsType *type, const char *why) {
  tcs_write_path(&m->walk, holder, offset, type, &m->lost);
  put_text(&m->lost, ": ");
  put_text(&m->lost, why);
  tcs_stop(m->into, "%s", m->lost.bytes ? (char *)m->lost.bytes : why);
}

// The state can not go on, because of the `type` at `at`.
TCS_STOPS static void lose(Mover *m, const TcsType *type, const char *at,
                           const char *why) {
  lose_at(m, m->holder, (size_t)(at - m->start), type, why);
}

static void note(Mover *m, const TcsType *type, const char *at, const char *why,
                 const char *end) {
  for (int32_t i = 0; i < m->note_count; i++)
    if (m->notes[i].why == why && m->notes[i].end == end) {
      m->notes[i].count++;
      return;
    }
  if (m->note_count == m->note_space) {
    m->note_space = m->note_space * 2 + 8;
    m->notes = room_for(m, m->notes, (size_t)m->note_space, sizeof(Note));
  }
  TcsBytes path = {0};
  tcs_write_path(&m->walk, m->holder, (size_t)(at - m->start), type, &path);
  m->notes[m->note_count++] =
      (Note){.why = why, .end = end, .path = (char *)path.bytes, .count = 1};
}

static const char again[] = ", so it has its initial value again";
static const char null_now[] = ", so it is null now";

// ---- The old things

static Thing *thing_of(Mover *m, const void *thing, const char *at) {
  TcsBlock *block = TCS_BLOCK(thing);
  if (block->flags >> TCS_NUMBER)
    return &m->things[(block->flags >> TCS_NUMBER) - 1];
  if (m->walk.count == m->walk.space) {
    int32_t space = m->walk.space * 2 + 1024;
    if (space >= 1 << (32 - TCS_NUMBER))
      tcs_stop(m->into, "out of memory");
    m->things = room_for(m, m->things, (size_t)space, sizeof(Thing));
    m->queue = room_for(m, m->queue, (size_t)space, sizeof(int32_t));
    m->walk.found = room_for(m, m->walk.found, (size_t)space, sizeof(TcsFound));
    m->walk.space = space;
  }
  int32_t number = m->walk.count++;
  m->things[number] = (Thing){0};
  m->walk.found[number] = (TcsFound){
      .block = block, .holder = m->holder, .offset = (size_t)(at - m->start)};
  block->flags |= (uint32_t)(number + 1) << TCS_NUMBER;
  return &m->things[number];
}

static bool is_there(const TcsType *maybe, const char *at) {
  return tcs_is_pointer(maybe->of) ? *(void *const *)(const void *)at != NULL
                                   : *(const int32_t *)(const void *)at != 0;
}

static void *pointer_at(const char *at) {
  return *(void *const *)(const void *)at;
}

// Why the value can not go on where it stands, or NULL when it can. What is
// made of other values goes when one of them does, unless there is something to
// put in the place of that one. Whether a list or a boxed value goes is known
// from find_gone.
static const char *gone(Mover *m, const TcsType *type, const char *at) {
  const TypePlan *plan = plan_of(m, type);
  const char *why = NULL;
  switch (plan->kind) {
  case GONE:
    return plan->why;
  case VALUE_PLAN:
    for (int32_t i = 0; i < plan->entry_count; i++) {
      const Entry *entry = &plan->entries[i];
      if (entry->kind != FROM)
        continue;
      const TcsMember *part = &type->members[entry->number];
      const char *one = gone(m, part->type, at + part->offset);
      if (one && shape_of(m->plan->now, plan->type)->defaults[i] < 0)
        why = one;
    }
    return why;
  case MAYBE_PLAN:
    if (is_there(type, at))
      gone(m, type->of, at + type->members[0].offset);
    return NULL;
  case UNION_PLAN: {
    int32_t which = *(const int32_t *)(const void *)at;
    const TcsMember *member = &type->members[which];
    if (plan->entries[which].kind == ENTRY_GONE)
      return plan->entries[which].why;
    at += member->offset;
    if (!member->is_boxed)
      return gone(m, member->type, at);
    return thing_of(m, pointer_at(at), at)->gone;
  }
  case LIST_PLAN:
    return thing_of(m, pointer_at(at), at)->gone;
  case CLASS_PLAN:
    thing_of(m, pointer_at(at), at);
    return NULL;
  case BY_ITS_CLASS: {
    const TypePlan *own = plan_of(m, tcs_type_of(pointer_at(at)));
    if (own->kind == GONE)
      return own->why;
    if (own->kind == CLASS_PLAN)
      thing_of(m, pointer_at(at), at);
    return NULL;
  }
  default:
    return NULL;
  }
}

static const char *gone_inside(Mover *m, int32_t number) {
  TcsBlock *block = m->walk.found[number].block;
  const TcsType *type = block->of.type;
  const char *at = (const char *)(block + 1);
  const char *why = NULL;
  if (type->kind == TCS_CLASS) {
    const TypePlan *plan = plan_of(m, type);
    for (int32_t i = 0; i < plan->entry_count; i++)
      if (plan->entries[i].kind == FROM) {
        const TcsMember *field = &type->members[plan->entries[i].number];
        gone(m, field->type, at + field->offset);
      }
    return NULL;
  }
  if (type->kind != TCS_LIST)
    return gone(m, type, at);
  const TcsList *list = (const TcsList *)(const void *)at;
  if (plan_of(m, type->of)->is_copy)
    return NULL;
  for (int32_t i = 0; i < list->count; i++) {
    const char *one = gone(
        m, type->of, (const char *)list->items + (size_t)i * type->of->size);
    if (one)
      why = one;
  }
  return why;
}

// Finds the lists and boxed values that go. Each can make those go that hold
// it, so it is asked until nothing changes. What holds a thing mostly has the
// lower number.
static void find_gone(Mover *m) {
  const TcsProgram *was = &m->plan->was->program;
  for (int32_t i = 0; i < m->plan->now->program.static_count; i++)
    if (m->plan->statics[i] >= 0) {
      const TcsStatic *one = &was->statics[m->plan->statics[i]];
      gone(m, one->type, m->from->statics + one->offset);
    }
  for (int32_t i = 0; i < m->walk.count; i++)
    m->things[i].gone = gone_inside(m, i);
  for (bool is_done = false; !is_done;) {
    is_done = true;
    for (int32_t i = m->walk.count; i-- > 0;)
      if (!m->things[i].gone && (m->things[i].gone = gone_inside(m, i)))
        is_done = false;
  }
}

// ---- Moving

static TcsString *move_string(Mover *m, const char *at) {
  const TcsString *was = pointer_at(at);
  TcsString **known, *first = NULL;
  if (TCS_BLOCK(was)->flags & TCS_CONSTANT) {
    // It belongs to the old program, which goes.
    size_t place = ((uintptr_t)was >> 3 ^ (uintptr_t)was >> 11) % CONSTANTS;
    if (m->constants[place].was != was)
      m->constants[place].made = NULL;
    m->constants[place].was = was;
    known = &m->constants[place].made;
    first = *known;
  } else {
    known = (TcsString **)&thing_of(m, was, at)->made;
    first = *known;
  }
  if (first)
    return first;
  size_t size = sizeof(TcsString) + (size_t)was->count + 1;
  TcsString *made = new_thing(m, tcs_string_type(m->into), size, 0);
  memcpy(made, was, size);
  return *known = made;
}

// The first way to a thing that goes on is the one that the writer is told.
static void set_place(Mover *m, const Thing *thing, const char *at) {
  TcsFound *found = &m->walk.found[thing - m->things];
  found->holder = m->holder;
  found->offset = (size_t)(at - m->start);
}

// The thing in the new state that an old one becomes. It is filled later.
static void *move_thing(Mover *m, const TcsType *type, const char *at) {
  void *was = pointer_at(at);
  Thing *thing = thing_of(m, was, at);
  if (thing->made)
    return thing->made;
  size_t size = type->kind == TCS_CLASS  ? type->object_size
                : type->kind == TCS_LIST ? sizeof(TcsList)
                                         : type->size;
  thing->made = new_thing(m, type, size, 0);
  TCS_BLOCK(thing->made)->id = TCS_BLOCK(was)->id;
  set_place(m, thing, at);
  m->queue[m->queue_count++] = (int32_t)(thing - m->things);
  return thing->made;
}

static void *move_object(Mover *m, const TypePlan *interface, const char *at) {
  const TcsType *type = tcs_type_of(pointer_at(at));
  const TypePlan *plan = plan_of(m, type);
  const Entry *refused =
      interface ? refusal(interface, number_in(m->plan->was, type)) : NULL;
  if (refused)
    lose(m, NULL, at, refused->why);
  if (plan->kind != CLASS_PLAN)
    lose(m, NULL, at, plan->why);
  return move_thing(m, plan->type, at);
}

static void run(Mover *m, int32_t function, void *into,
                void *const *arguments) {
  vm_call(m->into, function, into, arguments);
  if (m->filling)
    tcs_wrote(m->into, m->filling);
}

static const Entry *entry_of_name(const TypePlan *plan, const TcsType *type,
                                  int32_t number) {
  if (in_range(number, type->member_count) &&
      type->members[number].number == number)
    return &plan->entries[number];
  for (int32_t i = 0; i < type->member_count; i++)
    if (type->members[i].number == number)
      return &plan->entries[i];
  return NULL;
}

static void move_value(Mover *m, const TcsType *type, const char *at, char *to);

static void move_parts(Mover *m, const TcsType *type, const TypePlan *plan,
                       const char *at, char *to) {
  for (int32_t i = 0; i < plan->entry_count; i++) {
    const Entry *entry = &plan->entries[i];
    char *part = to + plan->type->members[i].offset;
    if (entry->kind == ENTRY_LOST)
      lose(m, type, at, entry->why);
    if (entry->kind == FROM) {
      const TcsMember *was = &type->members[entry->number];
      const char *why =
          m->plan->can_go ? gone(m, was->type, at + was->offset) : NULL;
      if (!why) {
        move_value(m, was->type, at + was->offset, part);
        continue;
      }
      note(m, was->type, at + was->offset, why, again);
    }
    run(m, shape_of(m->plan->now, plan->type)->defaults[i], part, NULL);
  }
}

static void move_case(Mover *m, const TcsType *type, const TypePlan *plan,
                      const char *at, char *to) {
  int32_t which = *(const int32_t *)(const void *)at;
  int32_t number = plan->entries[which].number;
  const TcsMember *was = &type->members[which],
                  *now = &plan->type->members[number];
  *(int32_t *)(void *)to = number;
  at += was->offset;
  to += now->offset;
  if (was->is_boxed && now->is_boxed) {
    *(void **)(void *)to = move_thing(m, now->type, at);
    return;
  }
  void *filling = m->filling;
  int32_t holder = m->holder;
  const char *start = m->start;
  if (now->is_boxed) {
    m->filling = new_thing(m, now->type, now->type->size, 0);
    *(void **)(void *)to = m->filling;
    to = m->filling;
  }
  if (was->is_boxed) {
    Thing *box = thing_of(m, pointer_at(at), at);
    if (!box->made)
      set_place(m, box, at);
    box->made = pointer_at(at);
    m->holder = (int32_t)(box - m->things);
    m->start = at = pointer_at(at);
  }
  move_value(m, was->type, at, to);
  m->filling = filling;
  m->holder = holder;
  m->start = start;
}

// Puts what stands at `at` in the old state to `to`, where nothing is yet. It
// has been asked whether it is gone.
static void move_value(Mover *m, const TcsType *type, const char *at,
                       char *to) {
  const TypePlan *plan = plan_of(m, type);
  switch (plan->kind) {
  case AS_IT_IS:
    if (type->kind == TCS_STRING)
      *(TcsString **)(void *)to = move_string(m, at);
    else
      memcpy(to, at, type->size);
    return;
  case ENUM_PLAN: {
    int32_t number = *(const int32_t *)(const void *)at;
    const Entry *entry = entry_of_name(plan, type, number);
    *(int32_t *)(void *)to = entry ? entry->number : number;
    if (entry && entry->kind == INSTEAD)
      note(m, type, at, entry->why, "");
    return;
  }
  case VALUE_PLAN:
    if (plan->is_copy)
      memcpy(to, at, type->size);
    else
      move_parts(m, type, plan, at, to);
    return;
  case MAYBE_PLAN: {
    if (!is_there(type, at))
      return;
    const char *of = at + type->members[0].offset;
    const char *why = m->plan->can_go ? gone(m, type->of, of) : NULL;
    if (why) {
      note(m, type, at, why, null_now);
      return;
    }
    if (!tcs_is_pointer(plan->type->of))
      *(int32_t *)(void *)to = 1;
    move_value(m, type->of, of, to + plan->type->members[0].offset);
    return;
  }
  case UNION_PLAN:
    move_case(m, type, plan, at, to);
    return;
  case LIST_PLAN:
    *(void **)(void *)to = move_thing(m, plan->type, at);
    return;
  case CLASS_PLAN:
    *(void **)(void *)to = move_object(m, NULL, at);
    return;
  case BY_ITS_CLASS:
    *(void **)(void *)to = move_object(m, plan, at);
    return;
  default:
    lose(m, type, at, plan->why);
  }
}

static void fill_list(Mover *m, const TcsType *type, const TcsList *was,
                      TcsList *now) {
  const TcsType *item = type->of, *item_now = tcs_type_of(now)->of;
  if (was->count == 0)
    return;
  size_t size = (size_t)was->count * item_now->size;
  if ((uint64_t)was->count * item_now->size > (uint64_t)PTRDIFF_MAX / 2)
    tcs_stop(m->into, "out of memory");
  char *items = new_thing(m, tcs_type_of(now), size, TCS_ITEMS);
  now->items = items;
  now->count = now->space = was->count;
  m->start = was->items;
  if (plan_of(m, item)->is_copy) {
    memcpy(items, was->items, size);
    return;
  }
  for (int32_t i = 0; i < was->count; i++)
    move_value(m, item, m->start + (size_t)i * item->size,
               items + (size_t)i * item_now->size);
}

static void fill_object(Mover *m, const TcsType *type, const char *was,
                        char *now) {
  const TypePlan *plan = plan_of(m, type);
  const Shape *shape = shape_of(m->plan->now, plan->type);
  char *made = NULL; // another one, to get initial values from
  for (int32_t i = 0; i < plan->entry_count; i++) {
    const Entry *entry = &plan->entries[i];
    const TcsMember *into = &plan->type->members[i];
    if (entry->kind == ENTRY_LOST)
      lose_at(m, m->walk.found[m->holder].holder,
              m->walk.found[m->holder].offset, NULL, entry->why);
    if (entry->kind == FROM) {
      const TcsMember *from = &type->members[entry->number];
      const char *why =
          m->plan->can_go ? gone(m, from->type, was + from->offset) : NULL;
      if (!why) {
        move_value(m, from->type, was + from->offset, now + into->offset);
        continue;
      }
      if (shape->required[i])
        lose(m, from->type, was + from->offset, why);
      note(m, from->type, was + from->offset, why, again);
    }
    if (!made) {
      made = tcs_take(m->into, plan->type, plan->type->object_size);
      memset(made, 0, plan->type->object_size);
      void *argument = made;
      run(m, shape->maker, NULL, (void *[]){&argument});
    }
    memcpy(now + into->offset, made + into->offset, into->type->size);
  }
}

static void move_statics(Mover *m) {
  const Module *now = m->plan->now;
  for (int32_t i = 0; i < now->program.static_count; i++) {
    int32_t number = now->static_order[i];
    char *to = m->into->statics + now->program.statics[number].offset;
    const char *why = NULL;
    m->filling = NULL;
    if (m->plan->statics[number] >= 0) {
      m->holder = -1 - m->plan->statics[number];
      const TcsStatic *was =
          &m->plan->was->program.statics[m->plan->statics[number]];
      m->start = m->from->statics + was->offset;
      why = m->plan->can_go ? gone(m, was->type, m->start) : NULL;
      if (!why) {
        move_value(m, was->type, m->start, to);
        continue;
      }
      note(m, was->type, m->start, why, again);
    }
    run(m, now->initials[number].function, to, NULL);
  }
}

static void move_all(TcsHeap *heap, void *context, void *into,
                     void *const *arguments) {
  (void)heap;
  (void)into;
  (void)arguments;
  Mover *m = context;
  if (m->plan->can_go)
    find_gone(m);
  move_statics(m);
  for (int32_t i = 0; i < m->queue_count; i++) {
    int32_t number = m->queue[i];
    const TcsBlock *block = m->walk.found[number].block;
    const char *was = (const char *)(block + 1);
    m->holder = number;
    m->start = was;
    m->filling = m->things[number].made;
    if (block->of.type->kind == TCS_CLASS)
      fill_object(m, block->of.type, was, m->filling);
    else if (block->of.type->kind == TCS_LIST)
      fill_list(m, block->of.type, (const TcsList *)(const void *)was,
                m->filling);
    else
      move_value(m, block->of.type, was, m->filling);
  }
  for (int32_t i = 0; m->plan->can_renew && i < m->queue_count; i++) {
    const TcsType *type = m->walk.found[m->queue[i]].block->of.type;
    void *object = m->things[m->queue[i]].made;
    m->filling = NULL;
    if (type->kind == TCS_CLASS && plan_of(m, type)->renew >= 0)
      run(m, plan_of(m, type)->renew, NULL, (void *[]){&object});
  }
}

// ---- For the host

static void put_notes(const Mover *m, TcsBytes *into) {
  for (int32_t i = 0; i < m->plan->note_count; i++) {
    put_text(into, m->plan->notes[i]);
    put_text(into, "\n");
  }
  for (int32_t i = 0; i < m->note_count; i++) {
    const Note *note = &m->notes[i];
    put_text(into, note->path ? note->path : "");
    if (note->count > 1) {
      char more[32];
      snprintf(more, sizeof more, " and %d more", (int)note->count - 1);
      put_text(into, more);
    }
    put_text(into, ": ");
    put_text(into, note->why);
    put_text(into, note->end);
    put_text(into, "\n");
  }
}

// What is left of the walk when it is over, however it ended.
static void end_move(Mover *m) {
  tcs_walk_end(&m->walk);
  free(m->things);
  free(m->queue);
  free(m->lost.bytes);
  for (int32_t i = 0; i < m->note_count; i++)
    free(m->notes[i].path);
  free(m->notes);
}

// The state of `from`, of the program plan->was, in a new heap of plan->now.
// NULL when it can not go on; then tcs_why of `heap` says why.
static TcsHeap *moved(TcsHeap *heap, TcsHeap *from, const Plan *plan,
                      TcsBytes *notes) {
  Mover *m = calloc(1, sizeof *m);
  TcsHeap *into = m ? tcs_heap_new(&plan->now->program, heap->host) : NULL;
  if (!into) {
    free(m);
    return NULL;
  }
  m->from = from;
  m->into = into;
  m->plan = plan;
  m->walk.heap = from;
  into->write = heap->write;
  into->last_id = from->last_id;
  bool is_good = tcs_enter(into, move_all, m, NULL, NULL);
  if (is_good) {
    into->started = true;
    put_notes(m, notes);
    for (int32_t i = 0; i < heap->watched_count; i++)
      for (int32_t k = 0; k < m->walk.count; k++)
        if (m->things[k].made && m->walk.found[k].block->id == heap->watched[i])
          tcs_watch(into, heap->watched[i], m->things[k].made);
  } else {
    const TcsStop *stop = tcs_stopped(into);
    if (stop->caller_count > 0) {
      const TcsCaller *first = &stop->callers[stop->caller_count - 1];
      tcs_because(heap, "%s:%d: an initial value stops: %s", first->at.path,
                  (int)first->at.line, stop->text);
    } else {
      tcs_because(heap, "%s", stop->text);
    }
  }
  end_move(m);
  free(m);
  if (is_good)
    return into;
  tcs_heap_free(into);
  return NULL;
}

// A plan, with the memory that it stands in.
typedef struct Read {
  Arena arena, scratch;
  char why[WHY];
  jmp_buf back;
  Plan plan;
} Read;

static bool read_into(Read *read, const uint8_t *bytes, size_t size) {
  if (setjmp(read->back) != 0)
    return false;
  Reader reader = {.at = bytes,
                   .end = bytes + size,
                   .arena = &read->arena,
                   .scratch = &read->scratch,
                   .back = &read->back,
                   .why = read->why};
  read_plan(&reader, &read->plan);
  return true;
}

static bool is_idle(TcsHeap *heap) {
  bool runs = heap->entry || heap->paused;
  if (runs)
    tcs_because(heap, "the program can not be changed while it runs");
  else if (!heap->started)
    tcs_because(heap, "the program has not been started");
  return !runs && heap->started;
}

// `from` is the heap that holds the state now.
static bool move(TcsHeap *heap, TcsHeap *from, const TcsProgram *now,
                 const uint8_t *plan, size_t size) {
  Read *it = calloc(1, sizeof *it);
  TcsBytes notes = {0};
  TcsHeap *into = NULL;
  tcs_because(heap, "out of memory");
  if (!it)
    return false;
  it->plan.was = (const Module *)(const void *)from->program;
  it->plan.now = (const Module *)(const void *)now;
  if (read_into(it, plan, size))
    into = moved(heap, from, &it->plan, &notes);
  else
    tcs_because(heap, "%s", it->why);
  arena_free(&it->arena);
  arena_free(&it->scratch);
  free(it);
  if (!into)
    return false;
  tcs_heap_replace(heap, into);
  Vm *vm = vm_of(heap);
  vm_run_program(vm, now);
  free(vm->notes);
  vm->notes = (char *)notes.bytes;
  return true;
}

bool tcs_vm_reload(TcsHeap *heap, const TcsProgram *now, const uint8_t *plan,
                   size_t size) {
  return is_idle(heap) && move(heap, heap, now, plan, size);
}

bool tcs_vm_load_state(TcsHeap *heap, const TcsProgram *was,
                       const uint8_t *plan, size_t plan_size,
                       const uint8_t *state, size_t state_size) {
  if (!is_idle(heap))
    return false;
  TcsHeap *from = tcs_heap_aside(was);
  if (!from) {
    tcs_because(heap, "out of memory");
    return false;
  }
  bool is_good = tcs_load(from, state, state_size);
  if (!is_good)
    tcs_because(heap, "%s", tcs_why(from));
  is_good = is_good && move(heap, from, heap->program, plan, plan_size);
  tcs_heap_free(from);
  return is_good;
}

const char *tcs_vm_notes(TcsHeap *heap) {
  const char *notes = vm_of(heap)->notes;
  return notes ? notes : "";
}
