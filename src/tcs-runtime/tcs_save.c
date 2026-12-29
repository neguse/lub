// Saving a state and loading it.
//
// First stand the values of the statics, then the contents of the things they
// lead to, in the order in which they were first met. A reference is the number
// of the thing in that order, from 1. Where a thing is met for the first time,
// its number is the next one, so that the reader knows to make it. A string
// stands where it is used. In front of a long list of numbers there are zeros,
// up to where the next part begins (TCS_STATE_PART).
#include "tcs_heap.h"
#include "tcs_state.h"
#include "utf8/tcs_utf8.h"

#include <stdlib.h>

enum {
  VERSION = 2,
  MOST_THINGS = (1 << (32 - TCS_NUMBER)) - 1,
  MOST_NUMBER = 5 // bytes of a number
};
enum { NO_MEMORY = 1, TOO_MANY, DAMAGED }; // what goes through a longjmp
static const char mark[4] = {'t', 'c', 's', 's'};

// What saving has to know about a type.
typedef struct Form {
  uint32_t most; // no value takes more bytes, the text of strings not counted.
                 // Each takes at least one, so that a count is never larger
                 // than the bytes behind it
  bool is_plain; // the bytes are those in memory
  bool is_known;
} Form;

static const Form *form_of(Form *forms, const TcsProgram *program,
                           const TcsType *type) {
  Form *form = &forms[type - program->types];
  if (form->is_known)
    return form;
  form->is_known = true;
  switch (type->kind) {
  case TCS_BOOL:
  case TCS_BYTE:
  case TCS_INT:
  case TCS_LONG:
  case TCS_FLOAT:
  case TCS_DOUBLE:
  case TCS_ENUM:
    form->most = type->size;
    form->is_plain = true;
    break;
  case TCS_VALUE: {
    uint32_t size = 0;
    form->is_plain = true;
    for (int32_t i = 0; i < type->member_count; i++) {
      const Form *part = form_of(forms, program, type->members[i].type);
      form->is_plain &= part->is_plain && type->members[i].offset == size;
      form->most += part->most;
      size += type->members[i].type->size;
    }
    form->is_plain &= size == type->size;
    if (type->member_count == 0)
      form->most = 1;
    break;
  }
  case TCS_MAYBE:
    form->most = 1 + form_of(forms, program, type->of)->most;
    break;
  case TCS_UNION:
    for (int32_t i = 0; i < type->member_count; i++) {
      uint32_t most = MOST_NUMBER;
      if (!type->members[i].is_boxed)
        most = form_of(forms, program, type->members[i].type)->most;
      if (form->most < MOST_NUMBER + most)
        form->most = MOST_NUMBER + most;
    }
    break;
  case TCS_NONE:
  case TCS_FUNC:
    break;
  default: // a string, or a reference and the class behind it
    form->most = 2 * MOST_NUMBER;
  }
  return form;
}

static uint64_t mixed(uint64_t all, uint64_t more) {
  all = (all ^ more) * 0x9E3779B97F4A7C15u;
  return all ^ (all >> 32);
}

static uint64_t mixed_text(uint64_t all, const char *text) {
  for (; *text; text++)
    all = (all ^ (unsigned char)*text) * 0x100000001B3u;
  return mixed(all, 0);
}

static uint64_t mixed_type(uint64_t all, const TcsProgram *program,
                           const TcsType *type) {
  return mixed(all, type ? (uint64_t)(type - program->types) + 1 : 0);
}

// The types and the statics of a program in one number: the bytes of a state
// mean something only to a program that has the same one. They say of which
// class each object is, so which classes an interface has is no part of it.
static uint64_t fingerprint_of(const TcsProgram *program) {
  uint64_t all = (uint64_t)program->type_count;
  for (int32_t i = 0; i < program->type_count; i++) {
    const TcsType *type = &program->types[i];
    all = mixed_text(mixed(all, type->kind), type->name);
    all = mixed_type(all, program, type->of);
    if (type->kind == TCS_INTERFACE)
      continue;
    all = mixed(all, (uint64_t)type->member_count);
    for (int32_t k = 0; k < type->member_count; k++) {
      const TcsMember *member = &type->members[k];
      all = mixed_text(mixed(all, (uint32_t)member->number), member->name);
      all = mixed_type(mixed(all, member->is_boxed), program, member->type);
    }
  }
  for (int32_t i = 0; i < program->static_count; i++) {
    all = mixed_text(all, program->statics[i].name);
    all = mixed_type(all, program, program->statics[i].type);
  }
  return all;
}

// The forms of all types, and the fingerprint, which are worked out once.
static const Form *prepared(TcsHeap *heap) {
  if (heap->forms)
    return heap->forms;
  const TcsProgram *program = heap->program;
  Form *forms = calloc((size_t)program->type_count, sizeof(Form));
  if (!forms)
    return NULL;
  for (int32_t i = 0; i < program->type_count; i++)
    form_of(forms, program, &program->types[i]);
  heap->forms = forms;
  heap->fingerprint = fingerprint_of(program);
  return forms;
}

const char *tcs_why(TcsHeap *heap) {
  return heap->why ? heap->why : "out of memory";
}

// How many zeros are in front of the items of a list that take `size` bytes.
// `at` is how far they are from the beginning of the state.
static size_t zeros_before(const Form *item, size_t size, size_t at) {
  if (!item->is_plain || size < TCS_STATE_PART)
    return 0;
  return (TCS_STATE_PART - at % TCS_STATE_PART) % TCS_STATE_PART;
}

// ---- Saving

typedef struct Saver {
  const TcsType *types;
  const Form *forms;
  TcsBytes *into;
  uint8_t *at, *end;
  size_t reserve; // so much more the value takes that is being written
  TcsBlock **things;
  int32_t count, space;
  jmp_buf back;
} Saver;

TCS_COLD static void more_room(Saver *saver, size_t size) {
  TcsBytes *into = saver->into;
  size_t used = saver->at ? (size_t)(saver->at - into->bytes) : 0;
  size_t space = into->space * 2 + size + 4096;
  uint8_t *bytes = realloc(into->bytes, space);
  if (!bytes)
    longjmp(saver->back, NO_MEMORY);
  into->bytes = bytes;
  into->space = space;
  saver->at = bytes + used;
  saver->end = bytes + space;
}

static inline void need(Saver *saver, size_t size) {
  if (TCS_UNLIKELY(size > (size_t)(saver->end - saver->at)))
    more_room(saver, size);
}

static inline void put_number(Saver *saver, uint32_t number) {
  while (number >= 0x80) {
    *saver->at++ = (uint8_t)(number | 0x80);
    number >>= 7;
  }
  *saver->at++ = (uint8_t)number;
}

static void put_string(Saver *saver, const TcsString *string) {
  size_t count = (size_t)string->count;
  need(saver, count + saver->reserve);
  put_number(saver, (uint32_t)count);
  memcpy(saver->at, string->bytes, count);
  saver->at += count;
}

// `is_open`: the class of the object is not known from where it stands.
static inline void put_thing(Saver *saver, void *pointer, bool is_open) {
  TcsBlock *block = TCS_BLOCK(pointer);
  uint32_t number = block->flags >> TCS_NUMBER;
  if (number) {
    put_number(saver, number);
    return;
  }
  if (TCS_UNLIKELY(saver->count == saver->space)) {
    int32_t space = saver->space * 2 + 1024;
    if (space > MOST_THINGS)
      space = MOST_THINGS;
    if (space == saver->count)
      longjmp(saver->back, TOO_MANY);
    TcsBlock **things =
        realloc(saver->things, (size_t)space * sizeof(TcsBlock *));
    if (!things)
      longjmp(saver->back, NO_MEMORY);
    saver->things = things;
    saver->space = space;
  }
  saver->things[saver->count++] = block;
  number = (uint32_t)saver->count;
  block->flags |= number << TCS_NUMBER;
  put_number(saver, number);
  if (is_open)
    put_number(saver, (uint32_t)(block->of.type - saver->types));
}

static void put_value(Saver *saver, const TcsType *type, const char *at) {
  if (saver->forms[type - saver->types].is_plain) {
    memcpy(saver->at, at, type->size);
    saver->at += type->size;
    return;
  }
  switch (type->kind) {
  case TCS_STRING:
    put_string(saver, *(TcsString *const *)(const void *)at);
    return;
  case TCS_CLASS:
  case TCS_LIST:
  case TCS_INTERFACE:
    put_thing(saver, *(void *const *)(const void *)at,
              type->kind == TCS_INTERFACE);
    return;
  case TCS_VALUE:
    if (type->member_count == 0)
      *saver->at++ = 0;
    for (int32_t i = 0; i < type->member_count; i++)
      put_value(saver, type->members[i].type, at + type->members[i].offset);
    return;
  case TCS_MAYBE: {
    bool has = tcs_is_pointer(type->of)
                   ? *(void *const *)(const void *)at != NULL
                   : *(const int32_t *)(const void *)at != 0;
    *saver->at++ = has;
    if (has)
      put_value(saver, type->of, at + type->members[0].offset);
    return;
  }
  case TCS_UNION: {
    int32_t which = *(const int32_t *)(const void *)at;
    const TcsMember *member = &type->members[which];
    put_number(saver, (uint32_t)which);
    if (member->is_boxed)
      put_thing(saver, *(void *const *)(const void *)(at + member->offset),
                false);
    else
      put_value(saver, member->type, at + member->offset);
    return;
  }
  default:
    return;
  }
}

static void put_object(Saver *saver, const TcsBlock *block) {
  const TcsType *type = block->of.type;
  const char *at = (const char *)(block + 1);
  need(saver, saver->reserve = MOST_NUMBER);
  put_number(saver, block->id);
  for (int32_t i = 0; i < type->member_count; i++) {
    const TcsMember *field = &type->members[i];
    const Form *form = &saver->forms[field->type - saver->types];
    need(saver, saver->reserve = form->most);
    put_value(saver, field->type, at + field->offset);
  }
}

static void put_list(Saver *saver, const TcsList *list, const TcsType *item) {
  const Form *form = &saver->forms[item - saver->types];
  need(saver, MOST_NUMBER);
  put_number(saver, (uint32_t)list->count);
  if (form->is_plain) {
    size_t size = (size_t)list->count * item->size;
    size_t zeros =
        zeros_before(form, size, (size_t)(saver->at - saver->into->bytes));
    need(saver, zeros + size);
    memset(saver->at, 0, zeros);
    saver->at += zeros;
    if (size)
      memcpy(saver->at, list->items, size);
    saver->at += size;
    return;
  }
  saver->reserve = form->most;
  for (int32_t i = 0; i < list->count; i++) {
    need(saver, form->most);
    put_value(saver, item, (const char *)list->items + (size_t)i * item->size);
  }
}

static void put_all(Saver *saver, const TcsHeap *heap) {
  const TcsProgram *program = heap->program;
  need(saver, sizeof mark + MOST_NUMBER * 2 + sizeof heap->fingerprint);
  memcpy(saver->at, mark, sizeof mark);
  saver->at += sizeof mark;
  put_number(saver, VERSION);
  memcpy(saver->at, &heap->fingerprint, sizeof heap->fingerprint);
  saver->at += sizeof heap->fingerprint;
  put_number(saver, heap->last_id);
  for (int32_t i = 0; i < program->static_count; i++) {
    const TcsStatic *one = &program->statics[i];
    need(saver, saver->reserve = saver->forms[one->type - saver->types].most);
    put_value(saver, one->type, heap->statics + one->offset);
  }
  for (int32_t i = 0; i < saver->count; i++) {
    const TcsBlock *block = saver->things[i];
    const TcsType *type = block->of.type;
    if (type->kind == TCS_CLASS) {
      put_object(saver, block);
    } else if (type->kind == TCS_LIST) {
      put_list(saver, (const TcsList *)(const void *)(block + 1), type->of);
    } else {
      need(saver, saver->reserve = saver->forms[type - saver->types].most);
      put_value(saver, type, (const char *)(block + 1));
    }
  }
}

static int run_saver(Saver *saver, const TcsHeap *heap) {
  int failure = setjmp(saver->back);
  if (failure == 0)
    put_all(saver, heap);
  return failure;
}

static bool is_idle(TcsHeap *heap, const char *what) {
  bool is_idle = !heap->entry && !heap->paused;
  if (!is_idle)
    tcs_because(heap, "a state can not be %s while the program runs", what);
  return is_idle;
}

bool tcs_save(TcsHeap *heap, TcsBytes *into) {
  if (!is_idle(heap, "saved"))
    return false;
  if (!heap->started) {
    tcs_because(heap, "the program has not been started");
    return false;
  }
  tcs_because(heap, "out of memory");
  Saver saver = {.types = heap->program->types,
                 .forms = prepared(heap),
                 .into = into,
                 .at = into->bytes,
                 .end = into->bytes + into->space};
  if (!saver.forms)
    return false;
  int failure = run_saver(&saver, heap);
  if (failure == 0)
    into->size = (size_t)(saver.at - into->bytes);
  else if (failure == TOO_MANY)
    tcs_because(heap, "the state has more than %d things", (int)MOST_THINGS);
  for (int32_t i = 0; i < saver.count; i++)
    saver.things[i]->flags &= (1u << TCS_NUMBER) - 1;
  free(saver.things);
  return failure == 0;
}

// ---- Loading. Everything is made in a heap of its own first.

enum { SHARED = 256 };

typedef struct Loader {
  TcsHeap *heap; // the new one
  const uint8_t *begin, *at, *end;
  const Form *forms;
  void **things;
  int32_t count, space;
  const TcsString *shared[SHARED]; // equal strings become one
  jmp_buf back;
} Loader;

TCS_COLD static void damaged(Loader *loader) { longjmp(loader->back, DAMAGED); }

static inline const uint8_t *get(Loader *loader, size_t size) {
  if (TCS_UNLIKELY(size > (size_t)(loader->end - loader->at)))
    damaged(loader);
  const uint8_t *at = loader->at;
  loader->at += size;
  return at;
}

static uint32_t get_number(Loader *loader) {
  uint32_t number = 0;
  for (int shift = 0; shift < 35; shift += 7) {
    uint8_t byte = *get(loader, 1);
    number |= (uint32_t)(byte & 0x7F) << shift;
    if (byte < 0x80)
      return number;
  }
  damaged(loader);
  return 0;
}

static bool get_bool(Loader *loader) {
  uint8_t byte = *get(loader, 1);
  if (byte > 1)
    damaged(loader);
  return byte;
}

static void *made(Loader *loader, const TcsType *type, size_t size,
                  uint32_t flags) {
  void *thing = tcs_take_old(loader->heap, type, size, flags);
  if (!thing)
    longjmp(loader->back, NO_MEMORY);
  return thing;
}

static const TcsString *get_string(Loader *loader) {
  uint32_t count = get_number(loader);
  const uint8_t *bytes = get(loader, count);
  uint32_t hash = count;
  for (uint32_t i = 0; i < count && i < 16; i++)
    hash = (hash ^ bytes[i]) * 16777619u;
  const TcsString **shared = &loader->shared[(hash ^ hash >> 16) % SHARED];
  if (*shared && (uint32_t)(*shared)->count == count &&
      memcmp((*shared)->bytes, bytes, count) == 0)
    return *shared;
  if (count > INT32_MAX - 1 || !tcs_utf8_is_valid(bytes, count))
    damaged(loader);
  TcsString *string = made(loader, tcs_string_type(loader->heap),
                           sizeof(TcsString) + (size_t)count + 1, 0);
  string->count = (int32_t)count;
  memcpy(string->bytes, bytes, count);
  string->bytes[count] = 0;
  *shared = string;
  return string;
}

static bool has_class(const TcsType *interface, const TcsType *type) {
  for (int32_t i = 0; i < interface->member_count; i++)
    if (interface->members[i].type == type)
      return true;
  return false;
}

static void *get_thing(Loader *loader, const TcsType *type) {
  uint32_t number = get_number(loader);
  if (number == 0 || number > (uint32_t)loader->count + 1)
    damaged(loader);
  if (number <= (uint32_t)loader->count) {
    void *thing = loader->things[number - 1];
    const TcsType *own = tcs_type_of(thing);
    if (type->kind == TCS_INTERFACE ? !has_class(type, own) : own != type)
      damaged(loader);
    return thing;
  }
  if (type->kind == TCS_INTERFACE) {
    const TcsProgram *program = loader->heap->program;
    uint32_t class = get_number(loader);
    if (class >= (uint32_t)program->type_count ||
        !has_class(type, &program->types[class]))
      damaged(loader);
    type = &program->types[class];
  }
  if (loader->count == loader->space) {
    int32_t space = loader->space * 2 + 1024;
    void **things = realloc(loader->things, (size_t)space * sizeof(void *));
    if (!things)
      longjmp(loader->back, NO_MEMORY);
    loader->things = things;
    loader->space = space;
  }
  size_t size = type->kind == TCS_CLASS  ? type->object_size
                : type->kind == TCS_LIST ? sizeof(TcsList)
                                         : type->size;
  void *thing = made(loader, type, size, 0);
  loader->things[loader->count++] = thing;
  return thing;
}

static void get_value(Loader *loader, const TcsType *type, char *at) {
  if (type->kind == TCS_BOOL) {
    *(bool *)(void *)at = get_bool(loader);
    return;
  }
  // A bool has to be looked at, so of what is plain only a single number is
  // copied here.
  switch (type->kind) {
  case TCS_BYTE:
  case TCS_INT:
  case TCS_LONG:
  case TCS_FLOAT:
  case TCS_DOUBLE:
  case TCS_ENUM:
    memcpy(at, get(loader, type->size), type->size);
    return;
  case TCS_STRING:
    *(const TcsString **)(void *)at = get_string(loader);
    return;
  case TCS_CLASS:
  case TCS_LIST:
  case TCS_INTERFACE:
    *(void **)(void *)at = get_thing(loader, type);
    return;
  case TCS_VALUE:
    if (type->member_count == 0)
      *at = (char)*get(loader, 1);
    for (int32_t i = 0; i < type->member_count; i++)
      get_value(loader, type->members[i].type, at + type->members[i].offset);
    return;
  case TCS_MAYBE: {
    memset(at, 0, type->size);
    if (!get_bool(loader))
      return;
    if (!tcs_is_pointer(type->of))
      *(int32_t *)(void *)at = 1;
    get_value(loader, type->of, at + type->members[0].offset);
    return;
  }
  case TCS_UNION: {
    uint32_t which = get_number(loader);
    if (which >= (uint32_t)type->member_count)
      damaged(loader);
    const TcsMember *member = &type->members[which];
    memset(at, 0, type->size);
    *(int32_t *)(void *)at = (int32_t)which;
    if (member->is_boxed)
      *(void **)(void *)(at + member->offset) = get_thing(loader, member->type);
    else
      get_value(loader, member->type, at + member->offset);
    return;
  }
  default:
    return;
  }
}

static bool holds_bool(const TcsType *type) {
  if (type->kind == TCS_BOOL)
    return true;
  if (type->kind == TCS_VALUE)
    for (int32_t i = 0; i < type->member_count; i++)
      if (holds_bool(type->members[i].type))
        return true;
  return false;
}

static void get_list(Loader *loader, TcsList *list, const TcsType *type) {
  const TcsType *item = type->of;
  uint32_t count = get_number(loader);
  if (count > INT32_MAX || count > (size_t)(loader->end - loader->at) ||
      (uint64_t)count * item->size > (uint64_t)PTRDIFF_MAX / 2)
    damaged(loader);
  list->count = list->space = 0;
  list->items = NULL;
  if (count == 0)
    return;
  const Form *form = &loader->forms[item - loader->heap->program->types];
  size_t size = (size_t)count * item->size;
  char *items = made(loader, type, size, TCS_ITEMS);
  list->items = items;
  list->count = list->space = (int32_t)count;
  get(loader, zeros_before(form, size, (size_t)(loader->at - loader->begin)));
  if (form->is_plain && !holds_bool(item)) {
    memcpy(items, get(loader, size), size);
    return;
  }
  for (uint32_t i = 0; i < count; i++)
    get_value(loader, item, items + (size_t)i * item->size);
}

static void get_all(Loader *loader) {
  TcsHeap *heap = loader->heap;
  const TcsProgram *program = heap->program;
  heap->last_id = get_number(loader);
  for (int32_t i = 0; i < program->static_count; i++)
    get_value(loader, program->statics[i].type,
              heap->statics + program->statics[i].offset);
  for (int32_t i = 0; i < loader->count; i++) {
    char *at = loader->things[i];
    const TcsType *type = tcs_type_of(at);
    if (type->kind == TCS_CLASS) {
      uint32_t id = get_number(loader);
      if (id > heap->last_id)
        damaged(loader);
      TCS_BLOCK(at)->id = id;
      for (int32_t k = 0; k < type->member_count; k++)
        get_value(loader, type->members[k].type, at + type->members[k].offset);
    } else if (type->kind == TCS_LIST) {
      get_list(loader, (TcsList *)(void *)at, type);
    } else {
      get_value(loader, type, at);
    }
  }
  if (loader->at != loader->end)
    damaged(loader);
}

static bool load(TcsHeap *heap, Loader *loader) {
  uint64_t fingerprint;
  int failure = setjmp(loader->back);
  if (failure == DAMAGED)
    tcs_because(heap, "the state is damaged");
  if (failure != 0)
    return false;
  if (memcmp(get(loader, sizeof mark), mark, sizeof mark) != 0) {
    tcs_because(heap, "this is not a state that tcs has saved");
    return false;
  }
  if (get_number(loader) != VERSION) {
    tcs_because(heap, "another version of tcs has saved this state");
    return false;
  }
  memcpy(&fingerprint, get(loader, sizeof fingerprint), sizeof fingerprint);
  if (fingerprint != loader->heap->fingerprint) {
    tcs_because(heap, "a program with other types or other statics has saved "
                      "this state");
    return false;
  }
  get_all(loader);
  for (int32_t i = 0; i < heap->watched_count; i++)
    for (int32_t k = 0; k < loader->count; k++)
      if (TCS_BLOCK(loader->things[k])->id == heap->watched[i])
        tcs_watch(loader->heap, heap->watched[i], loader->things[k]);
  loader->heap->started = true;
  return true;
}

// What was worked out about the program goes along, and comes back when the
// heap does not.
static void move_forms(TcsHeap *from, TcsHeap *into) {
  if (from->program != into->program || into->forms)
    return;
  into->forms = from->forms;
  into->fingerprint = from->fingerprint;
  from->forms = NULL;
}

TcsHeap *tcs_load_aside(TcsHeap *heap, const TcsProgram *program,
                        const uint8_t *bytes, size_t size) {
  tcs_because(heap, "out of memory");
  Loader loader = {.begin = bytes, .at = bytes, .end = bytes + size};
  loader.heap = tcs_heap_aside(heap, program);
  if (!loader.heap)
    return NULL;
  move_forms(heap, loader.heap);
  loader.forms = prepared(loader.heap);
  bool is_good = loader.forms && load(heap, &loader);
  free(loader.things);
  if (is_good)
    return loader.heap;
  move_forms(loader.heap, heap);
  tcs_heap_free(loader.heap);
  return NULL;
}

bool tcs_load(TcsHeap *heap, const uint8_t *bytes, size_t size) {
  if (!is_idle(heap, "loaded"))
    return false;
  TcsHeap *from = tcs_load_aside(heap, heap->program, bytes, size);
  if (from)
    tcs_heap_replace(heap, from);
  return from != NULL;
}
