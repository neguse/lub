// Puts a program in the place of another one while the state goes on, as the
// plan says (vm_plan.c).
//
// When the types are the same, the state stays where it is, and only the
// statics that begin again get another value. When they are not, the state is
// built a second time, in a heap of its own under the new program, and the old
// one is only read. Either way, when something can not go on, everything is as
// it was.
//
// The code of the new program runs while the objects are not whole yet, but
// only its initial values, and these read nothing but constants (Checker).
#include "vm.h"

#include "tcs_c.h"

#include <stdio.h>
#include <stdlib.h>

// What an old thing has become.
typedef struct Thing {
  void *made;         // NULL until something that goes on holds it. Of a value
                      // that is not boxed any more: itself
  const Reason *gone; // a list, an object of the library or a boxed value that
                      // has nowhere to go
} Thing;

typedef struct Note {
  const Reason *why;
  const char *end; // what stands there now
  TcsBytes path;   // of the first place
  int32_t count;
  int64_t keys;   // that went
  bool is_static; // it is about this static and nothing else
} Note;

typedef struct Mover {
  TcsHeap *from, *into; // the same one when the state stays where it is
  const char *statics;  // the old ones
  const Plan *plan;
  bool *is_changed; // the statics that have another value now
  Checker checker;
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
  Arena texts;   // for them
  TcsBytes lost; // why it does not go on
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
  return thing;
}

static const TypePlan *plan_of(const Mover *m, const TcsType *type) {
  return &m->plan->types[type - m->plan->was->base.types];
}

// ---- What the writer is told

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

static Note *new_note(Mover *m, const Reason *why, const char *end) {
  if (m->note_count == m->note_space) {
    int32_t space = m->note_space * 2 + 8;
    m->notes = room_for(m, m->notes, (size_t)space, sizeof(Note));
    m->note_space = space;
  }
  Note *made = &m->notes[m->note_count++];
  *made = (Note){.why = why, .end = end, .count = 1};
  return made;
}

// The same thing about many places is said once.
static Note *note_at(Mover *m, int32_t holder, size_t offset,
                     const TcsType *type, const Reason *why, const char *end) {
  for (int32_t i = 0; i < m->note_count; i++)
    if (m->notes[i].why->text == why->text && m->notes[i].end == end &&
        !m->notes[i].is_static &&
        strcmp(m->notes[i].why->declared, why->declared) == 0) {
      m->notes[i].count++;
      return &m->notes[i];
    }
  Note *made = new_note(m, why, end);
  tcs_write_path(&m->walk, holder, offset, type, &made->path);
  return made;
}

static void note_static(Mover *m, const Static *one, const Reason *why,
                        const char *end) {
  Note *made = new_note(m, why, end);
  made->is_static = true;
  put_text(&made->path, one->name);
}

static void note(Mover *m, const TcsType *type, const char *at,
                 const Reason *why, const char *end) {
  note_at(m, m->holder, (size_t)(at - m->start), type, why, end);
}

static const Reason *reason(Mover *m, const char *text, const char *name,
                            int32_t words) {
  const Reason *made = vm_reason(&m->texts, text, name, words);
  if (!made)
    tcs_stop(m->into, "out of memory");
  return made;
}

static const char again[] = ", so it has its initial value again";
static const char initial_now[] = ", so it has its initial value";
static const char default_now[] = ", so it has its default value";
static const char null_now[] = ", so it is null now";
static const char same_keys[] = " have become the same as others and are gone";

static const char *path_of(const Note *note) {
  return note->path.bytes ? (const char *)note->path.bytes : "";
}

static void put_note(const Note *note, TcsBytes *into) {
  char number[48];
  put_text(into, path_of(note));
  if (note->count > 1) {
    snprintf(number, sizeof number, " and %d more", (int)note->count - 1);
    put_text(into, number);
  }
  put_text(into, ": ");
  if (note->keys) {
    snprintf(number, sizeof number, "%lld of the keys", (long long)note->keys);
    put_text(into, number);
  }
  put_text(into, note->why->text);
  put_text(into, note->end);
}

// ---- Running the new program

static void check(Mover *m, int32_t function, const char *what) {
  char why[WHY];
  if (!m->checker.is_seen[function] &&
      !vm_check(&m->checker, function, what, why))
    tcs_stop(m->into, "%s", why);
}

static void run(Mover *m, int32_t function, void *into,
                void *const *arguments) {
  vm_call(m->into, function, into, arguments);
  if (m->filling)
    tcs_wrote(m->into, m->filling);
}

static void run_initial(Mover *m, int32_t function, const char *what,
                        void *into) {
  check(m, function, what);
  run(m, function, into, NULL);
}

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

static int32_t int_at(const char *at) {
  return *(const int32_t *)(const void *)at;
}
static void *pointer_at(const char *at) {
  return *(void *const *)(const void *)at;
}
static bool is_there(const TcsType *maybe, const char *at) {
  return tcs_is_pointer(maybe->of) ? pointer_at(at) != NULL : int_at(at) != 0;
}

// Why the state can not go on, whatever else is in it. NULL: it may.
static const char *why_lost(const TcsHeap *from, const Plan *plan) {
  for (int32_t i = 0; i < plan->lost_game_count; i++) {
    const LostGame *game = &plan->lost_games[i];
    const TcsStatic *one = &plan->was->base.statics[game->number];
    if (is_there(one->type, from->statics + one->offset))
      return game->why;
  }
  return NULL;
}

// ---- What has nowhere to go

static const Reason *gone_object(Mover *m, const TypePlan *plan,
                                 const char *at) {
  if (!plan->type)
    return NULL;
  return plan->gone ? plan->gone : thing_of(m, pointer_at(at), at)->gone;
}

// Why the value has nowhere to go where it stands, or NULL when it can go on.
// What is made of other values goes when one of them does, unless there is
// something to put in the place of that one. What becomes of a list, of an
// object of the library and of a boxed value is known from find_gone. A value
// with which the whole state is lost has not gone.
static const Reason *gone(Mover *m, const TcsType *type, const char *at) {
  const TypePlan *plan = plan_of(m, type);
  const Reason *why = plan->gone;
  if (why || !plan->type || plan->is_copy)
    return why;
  switch (type->kind) {
  case TCS_VALUE:
    for (int32_t i = 0; i < plan->entry_count; i++) {
      const Entry *entry = &plan->entries[i];
      if (entry->kind != FROM)
        continue;
      const TcsMember *part = &type->members[entry->number];
      const Reason *one = gone(m, part->type, at + part->offset);
      if (one && entry->initial < 0)
        why = one;
    }
    return why;
  case TCS_MAYBE:
    if (is_there(type, at))
      gone(m, type->of, at + type->members[0].offset);
    return NULL;
  case TCS_UNION: {
    int32_t which = int_at(at);
    const TcsMember *member = &type->members[which];
    if (plan->entries[which].kind == GONE)
      return plan->entries[which].why;
    at += member->offset;
    if (!member->is_boxed)
      return gone(m, member->type, at);
    return thing_of(m, pointer_at(at), at)->gone;
  }
  case TCS_LIST:
    return thing_of(m, pointer_at(at), at)->gone;
  case TCS_CLASS:
    return gone_object(m, plan, at);
  case TCS_INTERFACE:
    return gone_object(m, plan_of(m, tcs_type_of(pointer_at(at))), at);
  default:
    return NULL;
  }
}

static const Reason *gone_inside(Mover *m, int32_t number) {
  TcsBlock *block = m->walk.found[number].block;
  const TcsType *type = block->of.type;
  const char *at = (const char *)(block + 1);
  const Reason *why = NULL;
  m->holder = number;
  m->start = at;
  if (type->kind == TCS_CLASS) {
    const TypePlan *plan = plan_of(m, type);
    if (plan->is_library)
      tcs_tidy(block + 1);
    for (int32_t i = 0; i < plan->entry_count; i++) {
      const Entry *entry = &plan->entries[i];
      if (entry->kind != FROM)
        continue;
      const TcsMember *field = &type->members[entry->number];
      const Reason *one = gone(m, field->type, at + field->offset);
      if (one && plan->is_library)
        why = one;
    }
    return why;
  }
  if (type->kind != TCS_LIST)
    return gone(m, type, at);
  const TcsList *list = (const TcsList *)(const void *)at;
  if (plan_of(m, type->of)->is_copy)
    return NULL;
  m->start = list->items;
  for (int32_t i = 0; i < list->count; i++) {
    const Reason *one =
        gone(m, type->of, m->start + (size_t)i * type->of->size);
    if (one)
      why = one;
  }
  return why;
}

static const TcsStatic *old_static(Mover *m, int32_t number) {
  m->holder = -1 - number;
  const TcsStatic *one = &m->plan->was->base.statics[number];
  m->start = m->statics + one->offset;
  return one;
}

// Finds the things that go. Each can make those go that hold it, so it is asked
// until nothing changes. What holds a thing mostly has the lower number.
static void find_gone(Mover *m) {
  for (int32_t i = 0; i < m->plan->now->base.static_count; i++) {
    const StaticPlan *plan = &m->plan->statics[i];
    if (plan->from >= 0 && !plan->why && !plan->is_constant &&
        m->plan->now->statics[i]->name[0]) {
      const TcsType *type = old_static(m, plan->from)->type;
      gone(m, type, m->start);
    }
  }
  for (int32_t i = 0; i < m->walk.count; i++) {
    const Reason *why = gone_inside(m, i);
    m->things[i].gone = why;
  }
  for (bool is_done = false; !is_done;) {
    is_done = true;
    for (int32_t i = m->walk.count; i-- > 0;) {
      const Reason *why = m->things[i].gone ? NULL : gone_inside(m, i);
      if (why) {
        m->things[i].gone = why;
        is_done = false;
      }
    }
  }
}

static const Reason *why_gone(Mover *m, const TcsType *type, const char *at) {
  return m->plan->can_go ? gone(m, type, at) : NULL;
}

// ---- Moving

static TcsString *move_string(Mover *m, const char *at) {
  TcsString *was = pointer_at(at);
  // The Vm goes on, and what stands in its code with it.
  if (TCS_BLOCK(was)->flags & TCS_CONSTANT)
    return was;
  Thing *thing = thing_of(m, was, at);
  if (!thing->made) {
    size_t size = sizeof(TcsString) + (size_t)was->count + 1;
    thing->made = new_thing(m, tcs_string_type(m->into), size, 0);
    memcpy(thing->made, was, size);
  }
  return thing->made;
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
  // A stop looks into everything as it is then.
  thing->made = memset(new_thing(m, type, size, 0), 0, size);
  TCS_BLOCK(thing->made)->id = TCS_BLOCK(was)->id;
  set_place(m, thing, at);
  m->queue[m->queue_count++] = (int32_t)(thing - m->things);
  return thing->made;
}

static void *move_object(Mover *m, const TypePlan *interface, const char *at) {
  const TcsType *type = tcs_type_of(pointer_at(at));
  const TypePlan *plan = plan_of(m, type);
  int32_t number = (int32_t)(type - m->plan->was->base.types);
  for (int32_t i = 0; interface && i < interface->refusal_count; i++)
    if (interface->refusals[i].class == number)
      lose(m, NULL, at, interface->refusals[i].why);
  if (!plan->type)
    lose(m, NULL, at, plan->why);
  return move_thing(m, plan->type, at);
}

static const Entry *entry_of_name(const TypePlan *plan, const TcsType *type,
                                  int32_t number) {
  if (number >= 0 && number < type->member_count &&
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
    const TcsMember *into = &plan->type->members[i];
    if (entry->kind == LOST)
      lose(m, type, at, entry->why->text);
    if (entry->kind == FROM) {
      const TcsMember *was = &type->members[entry->number];
      const Reason *why = why_gone(m, was->type, at + was->offset);
      if (!why) {
        move_value(m, was->type, at + was->offset, to + into->offset);
        continue;
      }
      note(m, was->type, at + was->offset, why, default_now);
    } else if (entry->why) {
      note(m, type, at, entry->why, default_now);
    }
    run_initial(m, entry->initial, into->name, to + into->offset);
  }
}

static void move_case(Mover *m, const TcsType *type, const TypePlan *plan,
                      const char *at, char *to) {
  int32_t which = int_at(at);
  int32_t number = plan->entries[which].number;
  const TcsMember *was = &type->members[which],
                  *now = &plan->type->members[number];
  *(int32_t *)(void *)to = number;
  at += was->offset;
  to += now->offset;
  if (was->is_boxed && now->is_boxed) {
    if (!plan_of(m, was->type)->type)
      lose(m, NULL, at, plan_of(m, was->type)->why);
    *(void **)(void *)to = move_thing(m, now->type, at);
    return;
  }
  void *filling = m->filling;
  int32_t holder = m->holder;
  const char *start = m->start;
  if (now->is_boxed) {
    m->filling = new_thing(m, now->type, now->type->size, 0);
    memset(m->filling, 0, now->type->size);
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
  if (plan->is_copy) {
    memcpy(to, at, type->size);
    return;
  }
  if (!plan->type)
    lose(m, type, at, plan->why);
  switch (type->kind) {
  case TCS_STRING:
    *(TcsString **)(void *)to = move_string(m, at);
    return;
  case TCS_ENUM: {
    int32_t number = int_at(at);
    const Entry *entry = entry_of_name(plan, type, number);
    *(int32_t *)(void *)to = entry ? entry->number : number;
    if (entry && entry->kind == INSTEAD)
      note(m, type, at, entry->why, "");
    return;
  }
  case TCS_VALUE:
    move_parts(m, type, plan, at, to);
    return;
  case TCS_MAYBE: {
    if (!is_there(type, at))
      return;
    const char *of = at + type->members[0].offset;
    const Reason *why = why_gone(m, type->of, of);
    if (why) {
      note(m, type, at, why, null_now);
      return;
    }
    if (!tcs_is_pointer(plan->type->of))
      *(int32_t *)(void *)to = 1;
    move_value(m, type->of, of, to + plan->type->members[0].offset);
    return;
  }
  case TCS_UNION:
    move_case(m, type, plan, at, to);
    return;
  case TCS_LIST:
    *(void **)(void *)to = move_thing(m, plan->type, at);
    return;
  case TCS_CLASS:
    *(void **)(void *)to = move_object(m, NULL, at);
    return;
  case TCS_INTERFACE:
    *(void **)(void *)to = move_object(m, plan, at);
    return;
  default:
    memcpy(to, at, type->size);
  }
}

static void fill_list(Mover *m, const TcsType *type, const TcsList *was,
                      TcsList *now) {
  const TcsType *item = type->of, *item_now = tcs_type_of(now)->of;
  if (was->count == 0)
    return;
  uint64_t size = (uint64_t)was->count * item_now->size;
  if (size > (uint64_t)PTRDIFF_MAX / 2)
    tcs_stop(m->into, "out of memory");
  char *items = new_thing(m, tcs_type_of(now), (size_t)size, TCS_ITEMS);
  m->start = was->items;
  bool is_copy = plan_of(m, item)->is_copy;
  if (is_copy)
    memcpy(items, was->items, (size_t)size);
  else
    memset(items, 0, (size_t)size);
  now->items = items;
  now->count = now->space = was->count;
  for (int32_t i = 0; !is_copy && i < was->count; i++)
    move_value(m, item, m->start + (size_t)i * item->size,
               items + (size_t)i * item_now->size);
}

static void fill_object(Mover *m, const TcsType *type, const char *was,
                        char *now) {
  const TypePlan *plan = plan_of(m, type);
  char *made = NULL; // another one, to get initial values from
  for (int32_t i = 0; i < plan->entry_count; i++) {
    const Entry *entry = &plan->entries[i];
    const TcsMember *into = &plan->type->members[i];
    if (entry->kind == LOST)
      lose_at(m, m->walk.found[m->holder].holder,
              m->walk.found[m->holder].offset, NULL, entry->why->text);
    if (entry->kind == FROM) {
      const TcsMember *from = &type->members[entry->number];
      const Reason *why = why_gone(m, from->type, was + from->offset);
      if (!why) {
        move_value(m, from->type, was + from->offset, now + into->offset);
        continue;
      }
      if (entry->initial < 0)
        lose(m, from->type, was + from->offset, why->text);
      note(m, from->type, was + from->offset, why, again);
    } else if (entry->why) {
      note_at(m, m->walk.found[m->holder].holder,
              m->walk.found[m->holder].offset, NULL, entry->why, initial_now);
    }
    if (!made) {
      check(m, entry->initial, plan->type->name);
      made = tcs_take(m->into, plan->type, plan->type->object_size);
      memset(made, 0, plan->type->object_size);
      void *argument = made;
      run(m, entry->initial, NULL, (void *[]){&argument});
    }
    memcpy(now + into->offset, made + into->offset, into->type->size);
  }
}

static void fill(Mover *m, int32_t number) {
  TcsBlock *block = m->walk.found[number].block;
  const TcsType *type = block->of.type;
  const char *was = (const char *)(block + 1);
  m->holder = number;
  m->start = was;
  m->filling = m->things[number].made;
  if (type->kind == TCS_CLASS && plan_of(m, type)->is_library)
    tcs_tidy(block + 1);
  if (type->kind == TCS_CLASS)
    fill_object(m, type, was, m->filling);
  else if (type->kind == TCS_LIST)
    fill_list(m, type, (const TcsList *)(const void *)was, m->filling);
  else
    move_value(m, type, was, m->filling);
}

// The type whose declaration makes the keys of a Dictionary others. They stand
// in its field `keys`.
static const char *changed_key(const Mover *m, const TcsType *type) {
  for (int32_t i = 0; i < type->member_count; i++)
    if (strcmp(type->members[i].name, "keys") == 0 &&
        type->members[i].type->kind == TCS_LIST) {
      const TypePlan *key = plan_of(m, type->members[i].type->of);
      return m->plan->was->base.types[key->changed].name;
    }
  return "";
}

// Puts the keys in order whose hash can be another one now.
static void rehash(Mover *m) {
  m->filling = NULL;
  for (int32_t i = 0; i < m->queue_count; i++) {
    const TcsFound *found = &m->walk.found[m->queue[i]];
    const TcsType *type = found->block->of.type;
    if (type->kind != TCS_CLASS || plan_of(m, type)->rehash < 0)
      continue;
    int32_t went = 0;
    void *object = m->things[m->queue[i]].made;
    run(m, plan_of(m, type)->rehash, &went, (void *[]){&object});
    if (went > 0)
      note_at(m, found->holder, found->offset, NULL,
              reason(m, same_keys, changed_key(m, type), 1), "")
          ->keys += went;
  }
}

// ---- Statics

static bool is_same(const Mover *m, const TcsType *was, const char *at,
                    const TcsType *now, const char *to);

static bool has_same_parts(const Mover *m, const TcsType *was, const char *at,
                           const TcsType *now, const char *to) {
  const TypePlan *plan = m->plan->types ? plan_of(m, was) : NULL;
  for (int32_t i = 0; i < now->member_count; i++) {
    int32_t from = i;
    if (plan && plan->entries[i].kind != FROM)
      return false;
    if (plan)
      from = plan->entries[i].number;
    if (!is_same(m, was->members[from].type, at + was->members[from].offset,
                 now->members[i].type, to + now->members[i].offset))
      return false;
  }
  return true;
}

// Whether a constant of the old program is one of the new one.
static bool is_same(const Mover *m, const TcsType *was, const char *at,
                    const TcsType *now, const char *to) {
  const TypePlan *plan = m->plan->types ? plan_of(m, was) : NULL;
  if ((plan ? plan->type : was) != now)
    return false;
  switch (was->kind) {
  case TCS_STRING: {
    const TcsString *one = pointer_at(at), *other = pointer_at(to);
    return one == other ||
           (one->count == other->count &&
            memcmp(one->bytes, other->bytes, (size_t)one->count) == 0);
  }
  case TCS_ENUM: {
    const Entry *entry = plan ? entry_of_name(plan, was, int_at(at)) : NULL;
    return (entry ? entry->number : int_at(at)) == int_at(to) &&
           !(entry && entry->kind == INSTEAD);
  }
  case TCS_VALUE:
    return has_same_parts(m, was, at, now, to);
  case TCS_MAYBE:
    if (is_there(was, at) != is_there(now, to))
      return false;
    return !is_there(was, at) ||
           is_same(m, was->of, at + was->members[0].offset, now->of,
                   to + now->members[0].offset);
  case TCS_UNION: {
    int32_t which = int_at(at), number = which;
    if (plan && plan->entries[which].kind != TO)
      return false;
    if (plan)
      number = plan->entries[which].number;
    if (number != int_at(to))
      return false;
    const TcsMember *one = &was->members[which], *other = &now->members[number];
    at += one->offset;
    to += other->offset;
    return is_same(m, one->type, one->is_boxed ? pointer_at(at) : at,
                   other->type, other->is_boxed ? pointer_at(to) : to);
  }
  default:
    return memcmp(at, to, was->size) == 0;
  }
}

// The constants come first: other initial values read them.
static void make_constants(Mover *m) {
  const Program *now = m->plan->now;
  for (int32_t i = 0; i < now->order_count; i++) {
    int32_t number = now->static_order[i];
    const StaticPlan *plan = &m->plan->statics[number];
    const Static *one = now->statics[number];
    const TcsStatic *into = &now->base.statics[number];
    char *to = m->into->statics + into->offset;
    if (!plan->is_constant)
      continue;
    m->checker.has_value[number] = true;
    const TcsType *type =
        plan->from < 0 ? NULL : old_static(m, plan->from)->type;
    if (!plan->is_made) {
      memcpy(to, m->start, into->type->size);
      continue;
    }
    m->filling = NULL;
    m->checker.has_value[number] = false;
    run_initial(m, one->initial, one->name, to);
    m->checker.has_value[number] = true;
    m->is_changed[number] =
        !type || !is_same(m, type, m->start, into->type, to);
    // Until now it was no constant, so the value that it had was state.
    if (type && m->is_changed[number] &&
        !m->plan->was->statics[plan->from]->is_readonly)
      note_static(m, one, plan->why, initial_now);
  }
}

// Why the static begins again though its own text is what it was: it is made
// from a constant that has changed.
static const Reason *why_read(Mover *m, const Static *one) {
  for (int32_t i = 0; i < one->read_count; i++) {
    if (!m->is_changed[one->reads[i]])
      continue;
    const char *name = m->plan->now->statics[one->reads[i]]->name;
    static const char end[] = ", which it is made from, has another value";
    size_t length = strlen(name);
    char *why = arena_take(&m->texts, length + sizeof end);
    if (!why)
      tcs_stop(m->into, "out of memory");
    memcpy(why, name, length);
    memcpy(why + length, end, sizeof end);
    return reason(m, why, name, 2);
  }
  return NULL;
}

static void move_static(Mover *m, int32_t number) {
  const Program *now = m->plan->now;
  const StaticPlan *plan = &m->plan->statics[number];
  const Static *one = now->statics[number];
  char *to = m->into->statics + now->base.statics[number].offset;
  if (plan->from >= 0) {
    const TcsType *type = old_static(m, plan->from)->type;
    const Reason *why = plan->why;
    if (!why)
      why = why_read(m, one);
    if (!why)
      why = why_gone(m, type, m->start);
    if (!why && m->plan->types)
      move_value(m, type, m->start, to);
    else if (!why)
      memcpy(to, m->start, type->size);
    if (!why)
      return;
    m->is_changed[number] = true;
    note_static(m, one, why, again);
  }
  m->filling = NULL;
  run_initial(m, one->initial, one->name, to);
}

static void move_statics(Mover *m) {
  const Program *now = m->plan->now;
  for (int32_t i = 0; i < now->order_count; i++)
    if (!m->plan->statics[now->static_order[i]].is_constant)
      move_static(m, now->static_order[i]);
}

static void go_over(TcsHeap *heap, void *context, void *into,
                    void *const *arguments) {
  (void)heap;
  (void)into;
  (void)arguments;
  Mover *m = context;
  make_constants(m);
  if (m->plan->can_go)
    find_gone(m);
  move_statics(m);
  for (int32_t i = 0; i < m->queue_count; i++)
    fill(m, m->queue[i]);
  if (m->plan->types)
    rehash(m);
}

// ---- One program for another

static bool begin_move(Mover *m, TcsHeap *heap, TcsHeap *from,
                       const Plan *plan) {
  m->from = from;
  m->statics = from->statics;
  m->plan = plan;
  m->walk.heap = from;
  m->is_changed =
      calloc((size_t)plan->now->base.static_count + 1, sizeof(bool));
  if (m->is_changed && vm_begin_check(&m->checker, plan->now))
    return true;
  tcs_because(heap, "out of memory");
  return false;
}

static void end_move(Mover *m) {
  tcs_walk_end(&m->walk);
  free(m->things);
  free(m->queue);
  free(m->lost.bytes);
  free(m->is_changed);
  vm_end_check(&m->checker);
  for (int32_t i = 0; i < m->note_count; i++)
    free(m->notes[i].path.bytes);
  free(m->notes);
  arena_free(&m->texts);
}

static void say_why(TcsHeap *heap, TcsHeap *into) {
  const TcsStop *stop = tcs_stopped(into);
  if (stop->caller_count == 0) {
    tcs_because(heap, "%s", stop->text);
    return;
  }
  const TcsCaller *first = &stop->callers[stop->caller_count - 1];
  tcs_because(heap, "%s:%d: an initial value stops: %s", first->at.path,
              (int)first->at.line, stop->text);
}

static void put_program(TcsHeap *heap, const Program *program, char *statics) {
  heap->program = &program->base;
  heap->statics = statics;
  free(heap->forms);
  heap->forms = NULL;
}

// The Vm of `heap` runs code in another one for a while. What the reload makes
// is no work of the program.
static void lend(TcsHeap *heap, TcsHeap *other) {
  vm_of(heap)->heap = other;
  other->runner = vm_of(heap);
  vm_count_made(vm_of(heap), false);
}
static void take_back(TcsHeap *heap, TcsHeap *other) {
  vm_count_made(vm_of(heap), true);
  vm_of(heap)->heap = heap;
  if (other != heap)
    other->runner = NULL;
}

// The types are the same, and `from` keeps what it holds. False when an initial
// value stops; then `from` is as it was.
static bool renew(Mover *m, TcsHeap *heap) {
  const Program *was = m->plan->was, *now = m->plan->now;
  TcsHeap *from = m->from;
  char *before = from->statics;
  char *statics = calloc(1, now->base.statics_size + 1u);
  if (!statics) {
    tcs_because(heap, "out of memory");
    return false;
  }
  m->into = from;
  put_program(from, now, statics);
  lend(heap, from);
  from->started = false; // It can not pause here.
  bool is_good = tcs_try(from, go_over, m, NULL, NULL);
  from->started = true;
  if (is_good) {
    free(before);
  } else {
    say_why(heap, from);
    from->has_stopped = false;
    put_program(from, was, before);
    free(statics);
  }
  tcs_finish(from);
  take_back(heap, from);
  return is_good;
}

// The state of m->from under the new program, in a new heap. NULL when it can
// not go on.
static TcsHeap *move(Mover *m, TcsHeap *heap) {
  TcsHeap *into = tcs_heap_aside(&m->plan->now->base);
  if (!into) {
    tcs_because(heap, "out of memory");
    return NULL;
  }
  m->into = into;
  into->host = heap->host;
  into->write = heap->write;
  into->new_most = heap->new_most;
  into->last_id = m->from->last_id;
  lend(heap, into);
  bool is_good = tcs_enter(into, go_over, m, NULL, NULL);
  take_back(heap, into);
  if (!is_good) {
    say_why(heap, into);
    tcs_heap_free(into);
    return NULL;
  }
  into->started = true;
  for (int32_t i = 0; i < heap->watched_count; i++)
    for (int32_t k = 0; k < m->walk.count; k++)
      if (m->things[k].made && m->walk.found[k].block->id == heap->watched[i])
        tcs_watch(into, heap->watched[i], m->things[k].made);
  return into;
}

static bool may_differ(const Vm *vm, const Program *was, const Program *now) {
  if (was->types != now->types || !vm->makes_constants)
    return true;
  for (int32_t i = 0; i < vm->makes_count; i++)
    if (vm->makes_constants[i] &&
        (i >= was->routine_count || i >= now->routine_count ||
         was->routines[i] != now->routines[i]))
      return true;
  return false;
}

static void forget_notes(Vm *vm) {
  arena_free(&vm->note_arena);
  vm->notes = NULL;
  vm->note_count = 0;
}

static const char *kept_text(Vm *vm, const char *text) {
  size_t size = strlen(text) + 1;
  char *to = arena_take(&vm->note_arena, size);
  return to ? memcpy(to, text, size) : "";
}

static void keep_notes(Vm *vm, const Mover *m) {
  forget_notes(vm);
  if (m->note_count == 0)
    return;
  vm->notes =
      arena_take(&vm->note_arena, (size_t)m->note_count * sizeof(TcsNote));
  if (!vm->notes)
    return;
  vm->note_count = m->note_count;
  TcsBytes line = {0};
  for (int32_t i = 0; i < m->note_count; i++) {
    const Note *note = &m->notes[i];
    line.size = 0;
    put_note(note, &line);
    vm->notes[i] =
        (TcsNote){kept_text(vm, path_of(note)), note->count - 1,
                  kept_text(vm, note->why->declared),
                  kept_text(vm, line.bytes ? (const char *)line.bytes : "")};
  }
  free(line.bytes);
}

// `from` holds the state now: the heap itself, or one aside, which is given
// back. The Vm runs the new program already.
static bool go_on(TcsHeap *heap, TcsHeap *from, const Plan *plan, bool renews) {
  Mover m = {0};
  TcsHeap *into = from;
  const char *lost = why_lost(from, plan);
  if (lost)
    tcs_because(heap, "%s", lost);
  bool is_good = !lost && begin_move(&m, heap, from, plan);
  if (is_good && plan->types)
    is_good = (into = move(&m, heap)) != NULL;
  else if (is_good && plan->has_changes)
    is_good = renew(&m, heap);
  else if (is_good)
    put_program(from, plan->now, from->statics);
  if (is_good) {
    keep_notes(vm_of(heap), &m);
    vm_keep_makers(vm_of(heap), &m.checker, renews);
  }
  end_move(&m);
  if (is_good && into != heap)
    tcs_heap_replace(heap, into);
  if (from != heap && (!is_good || into != from))
    tcs_heap_free(from);
  return is_good;
}

static bool is_idle(TcsHeap *heap) {
  bool runs = heap->entry || heap->paused;
  if (runs)
    tcs_because(heap, "the program can not be changed while it runs");
  return !runs;
}

bool tcs_vm_reload(TcsHeap *heap, const TcsProgram *program) {
  if (!is_idle(heap))
    return false;
  if (!heap->started) {
    tcs_because(heap, "the program has not been started");
    return false;
  }
  Vm *vm = vm_of(heap);
  const Program *was = vm->program, *now = program_of(program);
  bool renews = may_differ(vm, was, now);
  Plan plan;
  if (!vm_make_plan(&plan, was, now, renews)) {
    tcs_because(heap, "out of memory");
    return false;
  }
  bool is_good = vm_run_program(vm, now);
  if (!is_good)
    tcs_because(heap, "out of memory");
  is_good = is_good && go_on(heap, heap, &plan, renews);
  if (!is_good)
    vm_run_program(vm, was);
  arena_free(&plan.arena);
  return is_good;
}

bool tcs_vm_load_state(TcsHeap *heap, const TcsProgram *program,
                       const uint8_t *state, size_t size) {
  if (!is_idle(heap))
    return false;
  TcsHeap *from = tcs_load_aside(heap, program, state, size);
  if (!from)
    return false;
  if (program == heap->program) {
    tcs_heap_replace(heap, from);
    forget_notes(vm_of(heap));
    return true;
  }
  Plan plan;
  if (!vm_make_plan(&plan, program_of(program), vm_of(heap)->program, true)) {
    tcs_heap_free(from);
    tcs_because(heap, "out of memory");
    return false;
  }
  bool is_good = go_on(heap, from, &plan, true);
  arena_free(&plan.arena);
  return is_good;
}

const TcsNote *tcs_vm_notes(TcsHeap *heap, int32_t *count) {
  *count = vm_of(heap)->note_count;
  return vm_of(heap)->notes;
}
