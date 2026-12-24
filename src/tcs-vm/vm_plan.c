// What becomes of a state when another program is put under it: the rules of
// chapter 16 of docs/tcs/language.md, as far as they follow from the two
// programs alone. vm_move.c carries it out, and what depends on the state
// stands here as something that it meets or does not meet.
//
// The two programs come from the same Session and have the same number for the
// same name, or they know nothing of each other. The types and the statics go
// by their names, so both are one case. What is gone has the name "" and is
// like nothing.
#include "vm.h"

#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>

static const char library[] = "TinySystem.", inside[] = "TinyInside.";
static const char asks_rehash[] = "TinyInside.IRehash";

typedef struct Planner {
  Reader reader; // for its arena, and for the way back
  Plan *plan;
  const Program *was, *now;
} Planner;

#if defined(__GNUC__) || defined(__clang__)
__attribute__((format(printf, 2, 3)))
#endif
static const char *text(Planner *p, const char *format, ...) {
  va_list values;
  va_start(values, format);
  int length = vsnprintf(NULL, 0, format, values);
  va_end(values);
  size_t size = (size_t)(length > 0 ? length : 0) + 1;
  char *to = take_room(&p->reader, size, 1);
  va_start(values, format);
  vsnprintf(to, size, format, values);
  va_end(values);
  return to;
}

const Reason *vm_reason(Arena *arena, const char *text, const char *name,
                        int32_t words) {
  Reason *made = arena_take(arena, sizeof(Reason));
  char *to = made ? arena_take(arena, strlen(name) + 1) : NULL;
  if (!to)
    return NULL;
  // Type arguments have words of their own
  char *end = to;
  int32_t depth = 0;
  for (; *name; name++) {
    depth += *name == '<';
    if (depth == 0)
      *end++ = *name;
    depth -= *name == '>';
  }
  while (end > to && (end[-1] != '.' || --words > 0))
    end--;
  *made = (Reason){text, end};
  return made;
}

static const Reason *reason(Planner *p, const char *text, const char *name,
                            int32_t words) {
  const Reason *made = vm_reason(p->reader.arena, text, name, words);
  if (!made)
    bad(&p->reader, "out of memory");
  return made;
}

// ---- Which one is which

// The numbers of the new ones by their names.
typedef struct Names {
  const char *(*name)(const Program *program, int32_t number);
  int32_t *rows; // a number + 1, or 0
  uint32_t space;
} Names;

static const char *type_name(const Program *program, int32_t number) {
  return program->shapes[number]->name;
}
static const char *static_name(const Program *program, int32_t number) {
  return program->statics[number]->name;
}

static int32_t *row_of(const Names *names, const Program *program,
                       const char *name) {
  uint32_t at = 2166136261u;
  for (const char *it = name; *it; it++)
    at = (at ^ (uint8_t)*it) * 16777619u;
  for (;; at++) {
    int32_t *row = &names->rows[at & (names->space - 1)];
    if (*row == 0 || strcmp(names->name(program, *row - 1), name) == 0)
      return row;
  }
}

// For each of the first program the one of that name in the second one, or -1.
static int32_t *match(Planner *p, const Program *from, int32_t from_count,
                      const Program *to, int32_t to_count,
                      const char *(*name)(const Program *, int32_t)) {
  int32_t *numbers =
      take_room(&p->reader, (size_t)from_count + 1, sizeof(int32_t));
  if (from->family == to->family) {
    for (int32_t i = 0; i < from_count; i++)
      numbers[i] = i < to_count && name(from, i)[0] && name(to, i)[0] ? i : -1;
    return numbers;
  }
  Names names = {.name = name, .space = 16};
  while (names.space < (uint32_t)to_count * 2)
    names.space *= 2;
  names.rows = take_room(&p->reader, names.space, sizeof(int32_t));
  for (int32_t i = 0; i < to_count; i++)
    if (name(to, i)[0])
      *row_of(&names, to, name(to, i)) = i + 1;
  for (int32_t i = 0; i < from_count; i++)
    numbers[i] = name(from, i)[0] ? *row_of(&names, to, name(from, i)) - 1 : -1;
  return numbers;
}

// The part, the field or the name of an enum with this name, or -1. It mostly
// stands where it stood.
static int32_t part_of(const Shape *shape, const char *name, int32_t near) {
  if (near < shape->part_count && strcmp(shape->parts[near].name, name) == 0)
    return near;
  for (int32_t i = 0; i < shape->part_count; i++)
    if (strcmp(shape->parts[i].name, name) == 0)
      return i;
  return -1;
}

// ---- Types

static const char *kind_of(const Shape *shape) {
  switch (shape->kind) {
  case TCS_ENUM:
    return "an enum";
  case TCS_VALUE:
    return "a record struct";
  case TCS_UNION:
    return "a union";
  case TCS_CLASS:
    return "a class";
  case TCS_INTERFACE:
    return "an interface";
  default:
    return "another kind of type";
  }
}

static void new_entries(Planner *p, TypePlan *to, int32_t count) {
  to->entry_count = count;
  to->entries = take_room(&p->reader, (size_t)count, sizeof(Entry));
}

static void plan_enum(Planner *p, TypePlan *to, const Shape *was,
                      const Shape *now) {
  if (now->part_count == 0) {
    to->type = NULL;
    to->why = text(p, "%s has no names", now->name);
    return;
  }
  new_entries(p, to, was->part_count);
  for (int32_t i = 0; i < was->part_count; i++) {
    int32_t there = part_of(now, was->parts[i].name, i);
    Entry *entry = &to->entries[i];
    if (there >= 0) {
      *entry = (Entry){.kind = TO, .number = now->parts[there].number};
      to->is_same &= entry->number == was->parts[i].number;
      continue;
    }
    to->is_same = false;
    *entry = (Entry){.kind = INSTEAD, .number = now->parts[0].number};
    entry->why = reason(p,
                        text(p, "%s.%s is gone, so it is %s now", was->name,
                             was->parts[i].name, now->parts[0].name),
                        was->name, 1);
  }
}

static void plan_union(Planner *p, TypePlan *to, const Shape *was,
                       const Shape *now) {
  new_entries(p, to, was->part_count);
  for (int32_t i = 0; i < was->part_count; i++) {
    int32_t type = p->plan->type_to[was->parts[i].type];
    int32_t there = 0;
    while (there < now->part_count && now->parts[there].type != type)
      there++;
    if (there < now->part_count) {
      to->entries[i] = (Entry){.kind = TO, .number = there};
      to->is_same &= there == i;
      continue;
    }
    to->is_same = false;
    p->plan->can_go = true;
    to->entries[i] = (Entry){
        .kind = GONE,
        .why = reason(p,
                      text(p, "%s is no %s any more",
                           type_name(p->was, was->parts[i].type), was->name),
                      was->name, 1)};
  }
}

// Where the parts of a value and the fields of an object come from.
static void plan_parts(Planner *p, TypePlan *to, const Shape *was,
                       const Shape *now) {
  bool is_class = now->kind == TCS_CLASS;
  new_entries(p, to, now->member_count);
  to->is_same &= was->member_count == now->member_count;
  for (int32_t i = 0; i < now->part_count; i++) {
    const Part *part = &now->parts[i];
    if (part->member < 0)
      continue;
    Entry *entry = &to->entries[part->member];
    entry->initial = !is_class ? part->number : now->maker;
    if (part->is_required)
      entry->initial = -1;
    int32_t from = part_of(was, part->name, i);
    if (from >= 0 && p->plan->type_to[was->parts[from].type] == part->type) {
      entry->kind = FROM;
      entry->number = was->parts[from].member;
      to->is_same &= entry->number == part->member;
      continue;
    }
    to->is_same = false;
    const char *what = from >= 0 ? "has another type" : "is new";
    const char *name = text(p, "%s.%s", now->name, part->name);
    entry->kind = entry->initial < 0 ? LOST : INITIAL;
    if (entry->kind == LOST)
      entry->why =
          reason(p,
                 text(p, "%s %s, and there is no %s for it", name, what,
                      is_class ? "initial value" : "default value"),
                 name, 2);
    else if (from >= 0)
      entry->why = reason(p, text(p, "%s %s", name, what), name, 2);
  }
}

static int32_t rehash_of(const Program *program, const Shape *shape) {
  for (int32_t i = 0; i < shape->implementation_count; i++) {
    const Implementation *one = &shape->implementations[i];
    if (strcmp(type_name(program, one->interface), asks_rehash) == 0 &&
        one->function_count == 1 &&
        program->routines[one->functions[0]]->result == TCS_INT &&
        program->routines[one->functions[0]]->parameter_count == 1)
      return one->functions[0];
  }
  return -1;
}

// What a type of the library is made of is its own business. The parts have to
// fit each other, and nobody but the library knows how.
static void plan_library(Planner *p, TypePlan *to, const Shape *now) {
  to->is_library = strncmp(now->name, library, sizeof library - 1) == 0 ||
                   strncmp(now->name, inside, sizeof inside - 1) == 0;
  if (!to->is_library || to->is_same)
    return;
  to->gone =
      reason(p, text(p, "%s is made of other parts now", now->name), "", 1);
  p->plan->can_go = true;
}

static void plan_class(Planner *p, TypePlan *to, const Shape *was,
                       const Shape *now) {
  plan_parts(p, to, was, now);
  plan_library(p, to, now);
  to->is_same = true; // To hold the object is to hold the same one.
  to->rehash = rehash_of(p->now, now);
}

static void plan_type(Planner *p, int32_t number) {
  TypePlan *to = &p->plan->types[number];
  const Shape *was = p->was->shapes[number];
  int32_t there = p->plan->type_to[number];
  to->rehash = -1;
  if (there < 0) {
    to->why = text(p, "%s is gone", was->name);
    return;
  }
  const Shape *now = p->now->shapes[there];
  if (was->kind != now->kind) {
    to->why =
        text(p, "%s was %s and is %s", was->name, kind_of(was), kind_of(now));
    return;
  }
  to->type = &p->now->base.types[there];
  to->is_same = true;
  switch (was->kind) {
  case TCS_ENUM:
    plan_enum(p, to, was, now);
    break;
  case TCS_UNION:
    plan_union(p, to, was, now);
    break;
  case TCS_VALUE:
    plan_parts(p, to, was, now);
    plan_library(p, to, now);
    break;
  case TCS_CLASS:
    plan_class(p, to, was, now);
    break;
  case TCS_MAYBE:
  case TCS_LIST:
    // Always so, unless a program names its types in a way of its own.
    if (p->plan->type_to[was->of] != now->of &&
        p->plan->type_to[was->of] >= 0) {
      to->type = NULL;
      to->is_same = false;
      to->why = text(p, "%s is made of something else", was->name);
    }
    break;
  default:
    break;
  }
}

static bool has_interface(const Shape *class, int32_t interface) {
  for (int32_t i = 0; i < class->implementation_count; i++)
    if (class->implementations[i].interface == interface)
      return true;
  return false;
}

// The classes whose objects an interface had, and that it can not have now.
static void plan_interface(Planner *p, int32_t number) {
  TypePlan *to = &p->plan->types[number];
  const TcsType *was = &p->was->base.types[number];
  if (!to->type)
    return;
  int32_t interface = p->plan->type_to[number];
  to->refusals =
      take_room(&p->reader, (size_t)was->member_count, sizeof(Refusal));
  for (int32_t i = 0; i < was->member_count; i++) {
    int32_t class = (int32_t)(was->members[i].type - p->was->base.types);
    if (class >= p->was->base.type_count)
      continue; // Only a later program with the same types has it.
    const TypePlan *own = &p->plan->types[class];
    const char *why = own->why;
    if (own->type) {
      if (has_interface(p->now->shapes[p->plan->type_to[class]], interface))
        continue;
      why = text(p, "%s is no %s any more", own->type->name, to->type->name);
    }
    to->refusals[to->refusal_count++] = (Refusal){class, why};
  }
}

// A value is the same only when all that is in it is. This is the type in it
// that is not, or -1.
static int32_t other_in(const Plan *plan, const TcsType *type) {
  const TcsType *types = plan->was->base.types;
  if (type->kind == TCS_LIST && !plan->types[type->of - types].is_same)
    return (int32_t)(type->of - types);
  if (type->kind != TCS_VALUE && type->kind != TCS_MAYBE &&
      type->kind != TCS_UNION)
    return -1;
  for (int32_t i = 0; i < type->member_count; i++)
    if (!plan->types[type->members[i].type - types].is_same)
      return (int32_t)(type->members[i].type - types);
  return -1;
}

// Whether both have the same size and their members the same places. Another
// case behind those of a union can move all of them.
static bool has_same_layout(const TcsType *was, const TcsType *now) {
  if (was->size != now->size)
    return false;
  for (int32_t i = 0; i < was->member_count && i < now->member_count; i++)
    if (was->members[i].offset != now->members[i].offset ||
        was->members[i].is_boxed != now->members[i].is_boxed)
      return false;
  return true;
}

static bool is_made_of_copies(const Plan *plan, const TcsType *type) {
  if (type->kind != TCS_VALUE && type->kind != TCS_MAYBE &&
      type->kind != TCS_UNION)
    return true;
  for (int32_t i = 0; i < type->member_count; i++)
    if (!plan->types[type->members[i].type - plan->was->base.types].is_copy)
      return false;
  return true;
}

static void find_copies(const Plan *plan) {
  const TcsType *types = plan->was->base.types;
  int32_t count = plan->was->base.type_count;
  for (int32_t i = 0; i < count; i++) {
    TypePlan *it = &plan->types[i];
    it->is_copy = it->is_same && it->type && !types[i].has_pointers &&
                  has_same_layout(&types[i], it->type);
  }
  for (bool is_done = false; !is_done;) {
    is_done = true;
    for (int32_t i = 0; i < count; i++)
      if (plan->types[i].is_copy && !is_made_of_copies(plan, &types[i]))
        plan->types[i].is_copy = is_done = false;
  }
}

static void find_same(const Plan *plan) {
  int32_t count = plan->was->base.type_count;
  for (int32_t i = 0; i < count; i++)
    plan->types[i].changed = i;
  // Until nothing changes, for a type can stand before those that it is made
  // of.
  for (bool is_done = false; !is_done;) {
    is_done = true;
    for (int32_t i = 0; i < count; i++) {
      TypePlan *it = &plan->types[i];
      int32_t other =
          it->is_same ? other_in(plan, &plan->was->base.types[i]) : -1;
      if (other < 0)
        continue;
      it->is_same = is_done = false;
      it->changed = plan->types[other].changed;
    }
  }
}

// A key counts as another one when anything in the object can be: that costs a
// little time, and never leaves a key where nobody finds it.
static bool has_same_fields(const Plan *plan, const TcsType *class) {
  for (int32_t i = 0; i < class->member_count; i++)
    if (!plan->types[class->members[i].type - plan->was->base.types].is_same)
      return false;
  return true;
}

static void plan_types(Planner *p) {
  Plan *plan = p->plan;
  int32_t count = p->was->base.type_count;
  plan->type_to =
      match(p, p->was, count, p->now, p->now->base.type_count, type_name);
  for (int32_t i = 0; i <= TCS_STRING; i++)
    plan->type_to[i] = i;
  plan->types = take_room(&p->reader, (size_t)count, sizeof(TypePlan));
  for (int32_t i = 0; i < count; i++)
    plan_type(p, i);
  for (int32_t i = 0; i < count; i++)
    if (p->was->shapes[i]->kind == TCS_INTERFACE)
      plan_interface(p, i);
  find_same(plan);
  find_copies(plan);
  for (int32_t i = 0; i < count; i++)
    if (plan->types[i].rehash >= 0 &&
        has_same_fields(plan, &p->was->base.types[i]))
      plan->types[i].rehash = -1;
}

// ---- Statics

static bool is_constant(const Program *program, const Static *one) {
  return one->is_readonly && program->types->is_data[one->type];
}

// Why the static has to begin again, whatever it holds. NULL: it does not.
static const char *why_again(const Planner *p, const Static *old,
                             const Static *now) {
  const Plan *plan = p->plan;
  if ((plan->type_to ? plan->type_to[old->type] : old->type) != now->type)
    return "it has another type";
  if (old != now && strcmp(old->written, now->written) != 0)
    return "what stands behind its = is something else";
  if (is_constant(p->now, now) && !is_constant(p->was, old))
    return "it is readonly";
  return NULL;
}

static void plan_statics(Planner *p, bool renews) {
  Plan *plan = p->plan;
  const Program *was = p->was, *now = p->now;
  int32_t count = now->base.static_count;
  plan->statics = take_room(&p->reader, (size_t)count, sizeof(StaticPlan));
  const int32_t *from =
      match(p, now, count, was, was->base.static_count, static_name);
  for (int32_t i = 0; i < count; i++) {
    const Static *one = now->statics[i];
    StaticPlan *to = &plan->statics[i];
    if (!one->name[0])
      continue;
    to->from = from[i];
    const Static *old = to->from < 0 ? NULL : was->statics[to->from];
    const char *why = old ? why_again(p, old, one) : NULL;
    if (why)
      to->why = reason(p, why, one->name, 2);
    to->is_constant = is_constant(now, one);
    to->is_made = to->is_constant && (renews || old != one);
    // One that was gone in between has another place.
    plan->has_changes |=
        !old || to->why || to->is_made ||
        was->base.statics[to->from].offset != now->base.statics[i].offset;
  }
}

// The static in which the object of a game stands (GameWriter.cs), or -1.
static int32_t static_of_game(const Program *program, const char *game) {
  static const char front[] = "game(";
  size_t length = strlen(game);
  for (int32_t i = 0; i < program->base.static_count; i++) {
    const char *name = program->statics[i]->name;
    if (strncmp(name, front, sizeof front - 1) == 0 &&
        strncmp(name + sizeof front - 1, game, length) == 0 &&
        strcmp(name + sizeof front - 1 + length, ")") == 0)
      return i;
  }
  return -1;
}

static void plan_games(Planner *p) {
  Plan *plan = p->plan;
  int32_t count = p->was->base.game_count;
  plan->lost_games = take_room(&p->reader, (size_t)count, sizeof(LostGame));
  for (int32_t i = 0; i < count; i++) {
    const char *name = p->was->base.games[i].name;
    int32_t number = static_of_game(p->was, name);
    if (number >= 0 && static_of_game(p->now, name) < 0)
      plan->lost_games[plan->lost_game_count++] =
          (LostGame){number, text(p, "there is no game %s any more", name)};
  }
}

static bool try_plan(Planner *p, bool renews) {
  jmp_buf back;
  p->reader.back = &back;
  if (setjmp(back) != 0)
    return false;
  if (p->was->types != p->now->types)
    plan_types(p);
  plan_statics(p, renews);
  plan_games(p);
  return true;
}

bool vm_make_plan(Plan *plan, const Program *was, const Program *now,
                  bool renews) {
  char why[WHY];
  *plan = (Plan){.was = was, .now = now};
  Planner planner = {.reader = {.arena = &plan->arena, .why = why},
                     .plan = plan,
                     .was = was,
                     .now = now};
  if (try_plan(&planner, renews))
    return true;
  arena_free(&plan->arena);
  return false;
}
