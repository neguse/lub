// Looking at the state of a program, and changing it by hand.
#include "fmt/tcs_fmt.h"
#include "tcs_heap.h"
#include "tcs_state.h"

#include <stdio.h>
#include <stdlib.h>

enum {
  SHORT_STRING = 40, // bytes of a string that TcsNode.text shows
  SHORT_VALUE = 4,   // parts that a value may have to be shown whole, and
                     // fields that are shown of an object
  MOST_NAME = 64,
  MOST_OUTSIDE = 128, // objects that a path goes through
  MOST_STEPS = 16     // that tcs_write_path writes
};

// ---- Text. Without memory it stays as long as it is.

static void put(TcsBytes *into, const char *text, size_t count) {
  if (count + 1 > into->space - into->size) {
    size_t space = into->space * 2 + count + 64;
    uint8_t *bytes = realloc(into->bytes, space);
    if (!bytes)
      return;
    into->bytes = bytes;
    into->space = space;
  }
  memcpy(into->bytes + into->size, text, count);
  into->size += count;
  into->bytes[into->size] = 0;
}

static void put_z(TcsBytes *into, const char *text) {
  put(into, text, strlen(text));
}

static void put_int(TcsBytes *into, int64_t number) {
  char text[TCS_NUMBER_MAX];
  put(into, text, tcs_format_long(number, text));
}

static const char *text_of(const TcsBytes *bytes) {
  return bytes->bytes ? (const char *)bytes->bytes : "";
}

// Without the namespaces: List<Cell> for TinySystem.List<Cave.Cell>.
static void put_short_name(TcsBytes *into, const char *name) {
  const char *word = name;
  for (const char *at = name;; at++) {
    bool is_in_word =
        (*at >= 'a' && *at <= 'z') || (*at >= 'A' && *at <= 'Z') ||
        (*at >= '0' && *at <= '9') || *at == '_' || (unsigned char)*at >= 0x80;
    if (is_in_word)
      continue;
    if (*at == '.') {
      word = at + 1;
      continue;
    }
    put(into, word, (size_t)(at - word) + (*at != 0));
    if (*at == 0)
      return;
    word = at + 1;
  }
}

static void put_string(TcsBytes *into, const TcsString *string, int32_t most) {
  int32_t count = string->count;
  bool is_cut = count > most;
  if (is_cut)
    for (count = most; count > 0 && (string->bytes[count] & 0xC0) == 0x80;)
      count--;
  put(into, "\"", 1);
  for (int32_t i = 0; i < count; i++) {
    unsigned char byte = (unsigned char)string->bytes[i];
    char escape[8];
    if (byte == '"' || byte == '\\')
      snprintf(escape, sizeof escape, "\\%c", byte);
    else if (byte == '\n')
      strcpy(escape, "\\n");
    else if (byte == '\r')
      strcpy(escape, "\\r");
    else if (byte == '\t')
      strcpy(escape, "\\t");
    else if (byte < 0x20)
      snprintf(escape, sizeof escape, "\\u%04x", byte);
    else {
      put(into, string->bytes + i, 1);
      continue;
    }
    put_z(into, escape);
  }
  put_z(into, is_cut ? "\xE2\x80\xA6\"" : "\"");
}

// ---- Places

typedef struct Place {
  const TcsType *type;
  char *at;
  void *owner; // the object, the list or the boxed value it lies in
} Place;

static void *pointer_at(const Place *place) {
  return *(void **)(void *)place->at;
}

// The containers of the standard library that are written in TinyC# show what
// they contain.
typedef enum Container { NONE, DICTIONARY, HASH_SET, QUEUE, GRID } Container;

static const TcsMember *field_of(const TcsType *type, const char *name,
                                 TcsKind kind) {
  for (int32_t i = 0; i < type->member_count; i++)
    if (strcmp(type->members[i].name, name) == 0)
      return type->members[i].type->kind == kind ? &type->members[i] : NULL;
  return NULL;
}

static TcsList *list_in(const char *object, const char *name) {
  const TcsMember *field = field_of(tcs_type_of(object), name, TCS_LIST);
  return *(TcsList *const *)(const void *)(object + field->offset);
}

static int32_t *int_at(const char *object, const char *name) {
  const TcsMember *field = field_of(tcs_type_of(object), name, TCS_INT);
  return (int32_t *)(void *)(object + field->offset);
}
static int32_t int_in(const char *object, const char *name) {
  return *int_at(object, name);
}

static bool begins(const char *text, const char *with) {
  return strncmp(text, with, strlen(with)) == 0;
}

static Container container_of(const TcsType *type) {
  if (type->kind != TCS_CLASS || !begins(type->name, "TinySystem."))
    return NONE;
  const char *name = type->name + strlen("TinySystem.");
  if (begins(name, "Dictionary<")) {
    const TcsMember *links = field_of(type, "links", TCS_LIST),
                    *heads = field_of(type, "heads", TCS_LIST);
    if (links && field_of(links->type->of, "Next", TCS_INT) &&
        field_of(links->type->of, "Hash", TCS_INT) && heads &&
        heads->type->of->kind == TCS_INT && field_of(type, "keys", TCS_LIST) &&
        field_of(type, "values", TCS_LIST) &&
        field_of(type, "removed", TCS_INT))
      return DICTIONARY;
  } else if (begins(name, "HashSet<")) {
    const TcsMember *items = field_of(type, "items", TCS_CLASS);
    if (items && container_of(items->type) == DICTIONARY)
      return HASH_SET;
  } else if (begins(name, "Queue<")) {
    if (field_of(type, "items", TCS_LIST) && field_of(type, "first", TCS_INT))
      return QUEUE;
  } else if (begins(name, "Grid<")) {
    if (field_of(type, "cells", TCS_LIST) && field_of(type, "width", TCS_INT) &&
        field_of(type, "height", TCS_INT))
      return GRID;
  }
  return NONE;
}

static char *items_of_set(const char *set);

// Whether the lists of a container fit each other. Those of a state that has
// been damaged may not.
static bool is_whole(Container container, const char *object) {
  switch (container) {
  case DICTIONARY: {
    int32_t count = list_in(object, "links")->count;
    return list_in(object, "keys")->count == count &&
           list_in(object, "values")->count == count &&
           list_in(object, "heads")->count > 0;
  }
  case HASH_SET:
    return is_whole(DICTIONARY, items_of_set(object));
  case QUEUE: {
    int32_t first = int_in(object, "first");
    return first >= 0 && first <= list_in(object, "items")->count;
  }
  default:
    return true;
  }
}

// The same for an object. One that is not finished has lists that are not there
// yet: it is shown like any other object.
static Container container_in(const char *object) {
  const TcsType *type = tcs_type_of(object);
  Container container = container_of(type);
  if (container == NONE)
    return NONE;
  for (int32_t i = 0; i < type->member_count; i++)
    if (tcs_is_pointer(type->members[i].type) &&
        !*(void *const *)(const void *)(object + type->members[i].offset))
      return NONE;
  if (container == HASH_SET && container_in(items_of_set(object)) == NONE)
    return NONE;
  return is_whole(container, object) ? container : NONE;
}

// The dictionary that a set keeps its items in.
static char *items_of_set(const char *set) {
  const TcsMember *items = field_of(tcs_type_of(set), "items", TCS_CLASS);
  return *(char *const *)(const void *)(set + items->offset);
}

static bool is_entry(const TcsList *links, int32_t at) {
  const TcsType *link = tcs_type_of(links)->of;
  const char *item = (const char *)links->items + (size_t)at * link->size;
  return *(const int32_t *)(const void *)(item + field_of(link, "Next", TCS_INT)
                                                     ->offset) >= 0;
}

static Place item_of(TcsList *list, int32_t at) {
  const TcsType *type = tcs_type_of(list)->of;
  return (Place){type, (char *)list->items + (size_t)at * type->size, list};
}

// What a place holds once every T?, union and interface is looked through: a
// value with parts, an object, a list or something that has nothing inside. Of
// an object and a list, `at` is the thing itself. The type is NULL where
// nothing is: null, or a local that has no value yet.
static Place open(Place place) {
  for (;;) {
    switch (place.type->kind) {
    case TCS_MAYBE:
      if (!tcs_is_pointer(place.type->of) && !*(int32_t *)(void *)place.at)
        return (Place){0};
      place.at += place.type->members[0].offset;
      place.type = place.type->of;
      break;
    case TCS_UNION: {
      const TcsMember *member =
          &place.type->members[*(int32_t *)(void *)place.at];
      place.at += member->offset;
      place.type = member->type;
      if (member->is_boxed) {
        place.owner = place.at = pointer_at(&place);
        if (!place.at)
          return (Place){0};
      }
      break;
    }
    case TCS_CLASS:
    case TCS_INTERFACE:
    case TCS_LIST: {
      char *thing = pointer_at(&place);
      if (!thing)
        return (Place){0};
      return (Place){tcs_type_of(thing), thing, thing};
    }
    default:
      return place;
    }
  }
}

// ---- The value as text

static int32_t size_of_container(Container container, const char *object) {
  switch (container) {
  case DICTIONARY: {
    const TcsList *links = list_in(object, "links");
    int32_t count = 0;
    for (int32_t i = 0; i < links->count; i++)
      count += is_entry(links, i);
    return count;
  }
  case HASH_SET:
    return size_of_container(DICTIONARY, items_of_set(object));
  case QUEUE:
    return list_in(object, "items")->count - int_in(object, "first");
  case GRID:
    return list_in(object, "cells")->count;
  default:
    return tcs_type_of(object)->member_count;
  }
}

static bool is_simple(const TcsType *type) {
  return (type->kind >= TCS_BOOL && type->kind <= TCS_DOUBLE) ||
         type->kind == TCS_ENUM;
}

static bool is_short(const TcsType *type) {
  if (type->member_count > SHORT_VALUE)
    return false;
  for (int32_t i = 0; i < type->member_count; i++)
    if (!is_simple(type->members[i].type))
      return false;
  return true;
}

static void put_value(TcsBytes *into, TcsHeap *heap, const TcsType *type,
                      const char *at);

// Of an object, the first fields that hold a number, a word or a short value.
static void put_fields(TcsBytes *into, const TcsType *type, const char *at) {
  int32_t shown = 0;
  bool is_more = false;
  for (int32_t i = 0; i < type->member_count; i++) {
    const TcsMember *field = &type->members[i];
    const TcsType *of =
        field->type->kind == TCS_MAYBE ? field->type->of : field->type;
    if (of->kind == TCS_NONE) // it is gone
      continue;
    if (shown == SHORT_VALUE || !(is_simple(of) || of->kind == TCS_STRING ||
                                  (of->kind == TCS_VALUE && is_short(of)))) {
      is_more = true;
      continue;
    }
    put_z(into, shown++ > 0 ? ", " : " { ");
    put_z(into, field->name);
    put_z(into, " = ");
    put_value(into, NULL, field->type, at + field->offset);
  }
  if (shown > 0)
    put_z(into, is_more ? ", \xE2\x80\xA6 }" : " }");
}

// `heap` is given for the text of a key: that is whole, and no other key has
// the same one.
static void put_value(TcsBytes *into, TcsHeap *heap, const TcsType *type,
                      const char *at) {
  char number[TCS_NUMBER_MAX];
  Place inside = open((Place){type, (char *)at, NULL});
  if (!inside.type) {
    put_z(into, type->kind == TCS_MAYBE ? "null" : "-");
    return;
  }
  type = inside.type;
  at = inside.at;
  switch (type->kind) {
  case TCS_NONE:
    put_z(into, "none");
    return;
  case TCS_BOOL:
    put_z(into, *(const bool *)(const void *)at ? "true" : "false");
    return;
  case TCS_BYTE:
    put_int(into, *(const uint8_t *)at);
    return;
  case TCS_INT:
    put_int(into, *(const int32_t *)(const void *)at);
    return;
  case TCS_LONG:
    put_int(into, *(const int64_t *)(const void *)at);
    return;
  case TCS_FLOAT:
    put(into, number,
        tcs_format_float(*(const float *)(const void *)at, number));
    return;
  case TCS_DOUBLE:
    put(into, number,
        tcs_format_double(*(const double *)(const void *)at, number));
    return;
  case TCS_STRING: {
    const TcsString *string = *(TcsString *const *)(const void *)at;
    if (string)
      put_string(into, string, heap ? INT32_MAX : SHORT_STRING);
    else
      put_z(into, "-");
    return;
  }
  case TCS_ENUM: {
    int32_t value = *(const int32_t *)(const void *)at;
    for (int32_t i = 0; i < type->member_count; i++)
      if (type->members[i].number == value) {
        put_short_name(into, type->name);
        put(into, ".", 1);
        put_z(into, type->members[i].name);
        return;
      }
    put_int(into, value);
    return;
  }
  case TCS_VALUE: {
    bool is_tuple = type->name[0] == '(';
    if (!is_tuple)
      put_short_name(into, type->name);
    if (type->member_count == 0 || (!heap && !is_short(type))) {
      if (is_tuple)
        put_z(into, "(\xE2\x80\xA6)");
      return;
    }
    put_z(into, is_tuple ? "(" : " { ");
    for (int32_t i = 0; i < type->member_count; i++) {
      const TcsMember *part = &type->members[i];
      if (i > 0)
        put_z(into, ", ");
      if (!is_tuple) {
        put_z(into, part->name);
        put_z(into, " = ");
      }
      put_value(into, heap, part->type, at + part->offset);
    }
    put_z(into, is_tuple ? ")" : " }");
    return;
  }
  case TCS_LIST:
    put(into, "[", 1);
    put_int(into, ((const TcsList *)(const void *)at)->count);
    put(into, "]", 1);
    return;
  case TCS_CLASS: {
    Container container = container_in(at);
    if (container == NONE) {
      put_short_name(into, type->name);
      if (heap) {
        put(into, "#", 1);
        put_int(into, tcs_id(heap, (void *)at));
      } else {
        put_fields(into, type, at);
      }
    } else if (container == GRID) {
      put(into, "[", 1);
      put_int(into, int_in(at, "width"));
      put_z(into, ", ");
      put_int(into, int_in(at, "height"));
      put(into, "]", 1);
    } else {
      put(into, container == QUEUE ? "[" : "{", 1);
      put_int(into, size_of_container(container, at));
      put(into, container == QUEUE ? "]" : "}", 1);
    }
    return;
  }
  default:
    return;
  }
}

void tcs_write_value(const TcsType *type, const char *at, TcsBytes *into) {
  put_value(into, NULL, type, at);
}

// ---- What is inside of a place

typedef struct Inside {
  TcsHeap *heap;
  Place of; // opened
  Container container;
  int32_t next, end; // of the container, counted with what was removed
} Inside;

static Inside look_inside(TcsHeap *heap, Place place) {
  Inside inside = {.heap = heap, .of = open(place)};
  const TcsType *type = inside.of.type;
  if (!type)
    return inside;
  if (type->kind == TCS_VALUE || type->kind == TCS_CLASS)
    inside.end = type->member_count;
  if (type->kind == TCS_LIST)
    inside.end = ((TcsList *)(void *)inside.of.at)->count;
  if (type->kind == TCS_CLASS)
    inside.container = container_in(inside.of.at);
  char *object = inside.of.at;
  switch (inside.container) {
  case HASH_SET:
    inside.end = list_in(items_of_set(object), "links")->count;
    break;
  case DICTIONARY:
    inside.end = list_in(object, "links")->count;
    break;
  case QUEUE:
    inside.end = list_in(object, "items")->count;
    inside.next = int_in(object, "first");
    break;
  case GRID:
    inside.end = list_in(object, "cells")->count;
    break;
  default:
    break;
  }
  return inside;
}

static void move_item(const TcsList *list, int32_t from, int32_t to) {
  size_t size = tcs_type_of(list)->of->size;
  char *items = list->items;
  if (from != to)
    memcpy(items + (size_t)to * size, items + (size_t)from * size, size);
}

void tcs_tidy(void *object) {
  switch (container_in(object)) {
  case QUEUE: {
    TcsList *items = list_in(object, "items");
    int32_t *first = int_at(object, "first");
    for (int32_t i = *first; i < items->count; i++)
      move_item(items, i, i - *first);
    items->count -= *first;
    *first = 0;
    return;
  }
  case DICTIONARY: {
    if (int_in(object, "removed") == 0)
      return;
    TcsList *links = list_in(object, "links"), *keys = list_in(object, "keys"),
            *values = list_in(object, "values"),
            *heads = list_in(object, "heads");
    const TcsType *link = tcs_type_of(links)->of;
    int32_t *first = (int32_t *)(void *)heads->items;
    memset(first, 0, (size_t)heads->count * sizeof(int32_t));
    int32_t count = 0;
    for (int32_t i = 0; i < links->count; i++) {
      if (!is_entry(links, i))
        continue;
      move_item(links, i, count);
      move_item(keys, i, count);
      move_item(values, i, count);
      char *at = item_of(links, count).at;
      int32_t hash =
          *(int32_t *)(void *)(at + field_of(link, "Hash", TCS_INT)->offset);
      int32_t *head = &first[hash & (heads->count - 1)];
      *(int32_t *)(void *)(at + field_of(link, "Next", TCS_INT)->offset) =
          *head;
      *head = ++count;
    }
    links->count = keys->count = values->count = count;
    *int_at(object, "removed") = 0;
    return;
  }
  default:
    return;
  }
}

// Where item number `at` of the container is written in its path.
static void put_key(TcsBytes *into, TcsHeap *heap, Container container,
                    char *object, int32_t at) {
  put(into, "[", 1);
  switch (container) {
  case HASH_SET:
    object = items_of_set(object);
    // fallthrough
  case DICTIONARY: {
    Place key = item_of(list_in(object, "keys"), at);
    put_value(into, heap, key.type, key.at);
    break;
  }
  case QUEUE:
    put_int(into, at - int_in(object, "first"));
    break;
  case GRID: {
    int32_t width = int_in(object, "width");
    put_int(into, width > 0 ? at % width : 0);
    put_z(into, ", ");
    put_int(into, width > 0 ? at / width : 0);
    break;
  }
  default:
    put_int(into, at);
  }
  put(into, "]", 1);
}

// The next one, with its part of the path if `name` is given.
static bool next_inside(Inside *inside, Place *place, TcsBytes *name) {
  char *object = inside->of.at;
  const TcsType *type = inside->of.type;
  if (inside->container == DICTIONARY || inside->container == HASH_SET) {
    if (inside->container == HASH_SET)
      object = items_of_set(object);
    const TcsList *links = list_in(object, "links");
    while (inside->next < inside->end && !is_entry(links, inside->next))
      inside->next++;
  }
  if (inside->next >= inside->end)
    return false;
  int32_t at = inside->next++;
  if (name)
    name->size = 0;
  switch (inside->container) {
  case NONE:
    if (type->kind != TCS_LIST) {
      const TcsMember *member = &type->members[at];
      *place = (Place){member->type, object + member->offset, inside->of.owner};
      if (name)
        put_z(name, member->name);
      return true;
    }
    *place = item_of((TcsList *)(void *)object, at);
    break;
  case DICTIONARY:
    *place = item_of(list_in(object, "values"), at);
    break;
  case HASH_SET:
    *place = item_of(list_in(object, "keys"), at);
    break;
  case QUEUE:
    *place = item_of(list_in(object, "items"), at);
    break;
  case GRID:
    *place = item_of(list_in(object, "cells"), at);
    break;
  }
  if (name)
    put_key(name, inside->heap, inside->container, inside->of.at, at);
  return true;
}

static int32_t count_inside(Place place) {
  Place of = open(place);
  if (!of.type)
    return 0;
  if (of.type->kind == TCS_LIST)
    return ((TcsList *)(void *)of.at)->count;
  if (of.type->kind == TCS_CLASS)
    return size_of_container(container_in(of.at), of.at);
  return of.type->kind == TCS_VALUE ? of.type->member_count : 0;
}

// ---- From a path to a place

// How long the name of the class is in the whole name of a static. 0 when it
// stands alone.
static size_t class_in(const char *name) {
  size_t length = 0;
  int depth = 0;
  for (size_t i = 0; name[i]; i++) {
    if (name[i] == '(' || name[i] == '<')
      depth++;
    if (name[i] == ')' || name[i] == '>')
      depth--;
    if (name[i] == '.' && depth == 0)
      length = i;
  }
  return length;
}

static const char *name_in_class(const char *name) {
  size_t length = class_in(name);
  return length ? name + length + 1 : name;
}

typedef struct Path {
  TcsHeap *heap;
  const char *rest;
  bool is_to_set; // what is shared gets a copy of its own on the way
  const void *outside[MOST_OUTSIDE]; // the objects it goes through
  int32_t outside_count;
} Path;

// "12:" at the start, and how long that is. 0 for none.
static size_t frame_in(const char *path, int32_t *frame) {
  size_t length = 0;
  int64_t number = 0;
  while (path[length] >= '0' && path[length] <= '9' && length < 9)
    number = number * 10 + (path[length++] - '0');
  *frame = (int32_t)number;
  return length > 0 && path[length] == ':' ? length + 1 : 0;
}

static bool is_end(char byte) {
  return byte == 0 || byte == '.' || byte == '[';
}

static char *local_at(TcsHeap *heap, int32_t frame, int32_t number,
                      const char **name, const TcsType **type) {
  if (!heap->program->local)
    return NULL;
  return heap->program->local(heap, frame, number, name, type);
}

// The static or the local that the path starts with.
static bool find_start(Path *path, Place *place) {
  TcsHeap *heap = path->heap;
  int32_t frame;
  size_t length = frame_in(path->rest, &frame);
  if (length > 0) {
    const char *name, *rest = path->rest + length;
    const TcsType *type;
    char *at;
    bool is_found = false;
    // Of two locals of one name the later one is the one inside.
    for (int32_t i = 0; (at = local_at(heap, frame, i, &name, &type)); i++) {
      size_t size = strlen(name);
      if (size > 0 && strncmp(rest, name, size) == 0 && is_end(rest[size])) {
        *place = (Place){type, at, NULL};
        path->rest = rest + size;
        is_found = true;
      }
    }
    return is_found;
  }
  const TcsProgram *program = heap->program;
  const TcsStatic *found = NULL;
  for (int32_t i = 0; i < program->static_count; i++) {
    size_t size = strlen(program->statics[i].name);
    if (size > length &&
        strncmp(path->rest, program->statics[i].name, size) == 0 &&
        is_end(path->rest[size])) {
      found = &program->statics[i];
      length = size;
    }
  }
  if (!found)
    return false;
  *place = (Place){found->type, heap->statics + found->offset, NULL};
  path->rest += length;
  return true;
}

// The end of what stands between [ and ], or NULL.
static const char *end_of_key(const char *at) {
  int depth = 0;
  bool is_quoted = false;
  for (; *at; at++) {
    if (is_quoted) {
      if (*at == '\\' && at[1])
        at++;
      else if (*at == '"')
        is_quoted = false;
    } else if (*at == '"') {
      is_quoted = true;
    } else if (*at == '[') {
      depth++;
    } else if (*at == ']' && depth-- == 0) {
      return at;
    }
  }
  return NULL;
}

// A boxed value never changes, so more than one union may hold it.
static void unshare(TcsHeap *heap, Place place) {
  while (place.type->kind == TCS_MAYBE || place.type->kind == TCS_UNION) {
    if (place.type->kind == TCS_MAYBE) {
      if (tcs_is_pointer(place.type->of) || !*(int32_t *)(void *)place.at)
        return;
      place.at += place.type->members[0].offset;
      place.type = place.type->of;
      continue;
    }
    const TcsMember *member =
        &place.type->members[*(int32_t *)(void *)place.at];
    place.at += member->offset;
    place.type = member->type;
    if (!member->is_boxed)
      continue;
    void *copy = tcs_take(heap, member->type, member->type->size);
    memcpy(copy, pointer_at(&place), member->type->size);
    memcpy(place.at, &copy, sizeof copy);
    if (place.owner)
      tcs_wrote(heap, place.owner);
    place.owner = place.at = copy;
  }
}

static bool step(Path *path, Place *place) {
  if (path->is_to_set)
    unshare(path->heap, *place);
  Inside inside = look_inside(path->heap, *place);
  if (!inside.of.type)
    return false;
  if (inside.of.type->kind == TCS_CLASS && path->outside_count < MOST_OUTSIDE)
    path->outside[path->outside_count++] = inside.of.at;
  const char *start = ++path->rest;
  if (start[-1] == '.') {
    if (inside.container != NONE || inside.of.type->kind == TCS_LIST)
      return false;
    while (!is_end(*path->rest))
      path->rest++;
    size_t length = (size_t)(path->rest - start);
    for (int32_t i = 0; i < inside.end; i++) {
      const char *name = inside.of.type->members[i].name;
      if (strlen(name) == length && memcmp(name, start, length) == 0) {
        inside.next = i;
        return next_inside(&inside, place, NULL);
      }
    }
    return false;
  }
  const char *end = end_of_key(start);
  if (start[-1] != '[' || !end ||
      (inside.container == NONE && inside.of.type->kind != TCS_LIST))
    return false;
  path->rest = end + 1;
  size_t length = (size_t)(end - start);
  if (inside.container == NONE || inside.container == QUEUE) {
    int64_t at;
    if (!tcs_parse_long(start, length, 0, INT32_MAX, &at) ||
        at >= inside.end - inside.next)
      return false;
    inside.next += (int32_t)at;
    return next_inside(&inside, place, NULL);
  }
  if (inside.container == GRID) {
    int32_t width = int_in(inside.of.at, "width");
    int64_t x, y;
    const char *comma = memchr(start, ',', length);
    if (!comma)
      return false;
    const char *second = comma[1] == ' ' ? comma + 2 : comma + 1;
    if (!tcs_parse_long(start, (size_t)(comma - start), 0, width - 1, &x) ||
        !tcs_parse_long(second, (size_t)(end - second), 0, INT32_MAX, &y) ||
        y * width + x >= inside.end)
      return false;
    inside.next = (int32_t)(y * width + x);
    return next_inside(&inside, place, NULL);
  }
  TcsBytes key = {0};
  bool is_found = false;
  while (!is_found && next_inside(&inside, place, &key))
    is_found =
        key.size == length + 2 && memcmp(key.bytes + 1, start, length) == 0;
  free(key.bytes);
  // Another key would stand in the wrong place of the dictionary.
  return is_found && !(path->is_to_set && inside.container == HASH_SET);
}

static bool find(Path *path, Place *place) {
  if (!find_start(path, place))
    return false;
  while (*path->rest)
    if (!step(path, place))
      return false;
  return true;
}

static bool leads_nowhere(TcsHeap *heap, const char *path) {
  tcs_because(heap, "nothing is at %s", path);
  return false;
}

// ---- Handing over

typedef struct Texts {
  TcsBytes path, name, value;
} Texts;

static void free_texts(Texts *texts) {
  free(texts->path.bytes);
  free(texts->name.bytes);
  free(texts->value.bytes);
}

static void hand_over(const Path *path, Place place, Texts *texts,
                      TcsTakeNode take, void *context) {
  Place of = open(place);
  bool is_object = of.type && of.type->kind == TCS_CLASS;
  texts->value.size = 0;
  put_value(&texts->value, NULL, place.type, place.at);
  TcsNode node = {.path = text_of(&texts->path),
                  .name = text_of(&texts->name),
                  .text = text_of(&texts->value),
                  .type = is_object ? of.type->name : place.type->name,
                  .count = count_inside(place)};
  if (is_object) {
    node.id = tcs_id(path->heap, of.at);
    for (int32_t i = 0; i < path->outside_count; i++)
      node.is_outside |= path->outside[i] == of.at;
  }
  take(context, &node);
}

// `texts.name` is the last part, and `texts.path` holds `size` bytes in front
// of it.
static void put_last(Texts *texts, size_t size) {
  texts->path.size = size;
  if (size > 0 && texts->name.size > 0 && texts->name.bytes[0] != '[' &&
      texts->path.bytes[size - 1] != ':')
    put(&texts->path, ".", 1);
  put(&texts->path, text_of(&texts->name), texts->name.size);
}

static void look_at_locals(Path *path, int32_t frame, int32_t from,
                           int32_t count, Texts *texts, TcsTakeNode take,
                           void *context) {
  const char *name;
  const TcsType *type;
  char *at;
  size_t size = texts->path.size;
  for (int32_t i = 0;
       count > 0 && (at = local_at(path->heap, frame, i, &name, &type)); i++) {
    if (name[0] == 0 || from-- > 0)
      continue;
    texts->name.size = 0;
    put_z(&texts->name, name);
    put_last(texts, size);
    hand_over(path, (Place){type, at, NULL}, texts, take, context);
    count--;
  }
}

// The statics that no class has are the games.
static void look_at_games(Path *path, int32_t *from, int32_t *count,
                          Texts *texts, TcsTakeNode take, void *context) {
  const TcsProgram *program = path->heap->program;
  for (int32_t i = 0; i < program->static_count && *count > 0; i++) {
    const TcsStatic *one = &program->statics[i];
    if (!one->name[0] || class_in(one->name) > 0 || (*from)-- > 0)
      continue;
    (*count)--;
    texts->name.size = 0;
    put_z(&texts->name, one->name);
    put_last(texts, 0);
    hand_over(path, (Place){one->type, path->heap->statics + one->offset, 0},
              texts, take, context);
  }
}

// A class that has statics.
typedef struct Class {
  const TcsStatic *first;
  size_t length; // of the name of the class, with which that of `first` begins
  int32_t inside;
} Class;

// All of them, in the order of their first statics.
typedef struct Classes {
  Class *all;
  int32_t count;
  int32_t *rows; // by the hash of the name: a number + 1, or 0
  uint32_t space;
} Classes;

static int32_t *row_of(const Classes *classes, const char *name,
                       size_t length) {
  uint32_t at = 2166136261u;
  for (size_t i = 0; i < length; i++)
    at = (at ^ (uint8_t)name[i]) * 16777619u;
  for (;; at++) {
    int32_t *row = &classes->rows[at & (classes->space - 1)];
    const Class *one = &classes->all[*row ? *row - 1 : 0];
    if (*row == 0 ||
        (one->length == length && memcmp(one->first->name, name, length) == 0))
      return row;
  }
}

// lider asks for the classes in every frame, and a big game has thousands of
// statics. So none of them is compared with all the others.
static Classes classes_of(const TcsProgram *program) {
  Classes classes = {.space = 16};
  while (classes.space < (uint32_t)program->static_count * 2)
    classes.space *= 2;
  classes.all = calloc((size_t)program->static_count + 1, sizeof(Class));
  classes.rows = calloc(classes.space, sizeof(int32_t));
  if (!classes.all || !classes.rows)
    return classes;
  for (int32_t i = 0; i < program->static_count; i++) {
    const TcsStatic *one = &program->statics[i];
    size_t length = class_in(one->name);
    if (length == 0)
      continue;
    int32_t *row = row_of(&classes, one->name, length);
    if (*row == 0) {
      classes.all[classes.count++] = (Class){one, length, 0};
      *row = classes.count;
    }
    classes.all[*row - 1].inside++;
  }
  return classes;
}

static void look_at_classes(Path *path, int32_t from, int32_t count,
                            Texts *texts, TcsTakeNode take, void *context) {
  look_at_games(path, &from, &count, texts, take, context);
  Classes classes = classes_of(path->heap->program);
  for (int32_t i = from > 0 ? from : 0; i < classes.count && count > 0; i++) {
    const Class *one = &classes.all[i];
    count--;
    texts->name.size = 0;
    put(&texts->name, one->first->name, one->length);
    put_last(texts, 0);
    TcsNode node = {.path = text_of(&texts->path),
                    .name = text_of(&texts->name),
                    .text = "",
                    .type = "",
                    .count = one->inside,
                    .file = one->first->file};
    take(context, &node);
  }
  free(classes.all);
  free(classes.rows);
}

static bool look_at_statics(Path *path, const char *name, int32_t from,
                            int32_t count, Texts *texts, TcsTakeNode take,
                            void *context) {
  const TcsProgram *program = path->heap->program;
  size_t length = strlen(name);
  bool is_found = false;
  for (int32_t i = 0; i < program->static_count; i++) {
    const TcsStatic *one = &program->statics[i];
    if (strncmp(one->name, name, length) != 0 || class_in(one->name) != length)
      continue;
    is_found = true;
    if (from-- > 0 || count <= 0)
      continue;
    count--;
    texts->name.size = 0;
    put_z(&texts->name, name_in_class(one->name));
    put_last(texts, length);
    hand_over(path, (Place){one->type, path->heap->statics + one->offset, 0},
              texts, take, context);
  }
  return is_found;
}

bool tcs_look(TcsHeap *heap, const char *text, int32_t from, int32_t count,
              TcsTakeNode take, void *context) {
  Path path = {.heap = heap, .rest = text};
  Texts texts = {0};
  Place place;
  int32_t frame;
  const char *name;
  const TcsType *type;
  bool is_found = true;
  put_z(&texts.path, text);
  if (from < 0)
    from = 0;
  size_t length = frame_in(text, &frame);
  if (length > 0 && text[length] == 0) {
    is_found = local_at(heap, frame, 0, &name, &type) != NULL;
    look_at_locals(&path, frame, from, count, &texts, take, context);
  } else if (!text[0]) {
    look_at_classes(&path, from, count, &texts, take, context);
  } else if (find(&path, &place)) {
    Inside inside = look_inside(heap, place);
    if (inside.of.type && inside.of.type->kind == TCS_CLASS &&
        path.outside_count < MOST_OUTSIDE)
      path.outside[path.outside_count++] = inside.of.at;
    bool is_dense =
        inside.container != DICTIONARY && inside.container != HASH_SET;
    if (is_dense) {
      inside.next =
          from > inside.end - inside.next ? inside.end : inside.next + from;
      from = 0;
    }
    size_t size = texts.path.size;
    while (count > 0 &&
           next_inside(&inside, &place, from > 0 ? NULL : &texts.name)) {
      if (from-- > 0)
        continue;
      count--;
      put_last(&texts, size);
      hand_over(&path, place, &texts, take, context);
    }
  } else {
    is_found = look_at_statics(&path, text, from, count, &texts, take, context);
  }
  free_texts(&texts);
  return is_found || leads_nowhere(heap, text);
}

bool tcs_look_at(TcsHeap *heap, const char *text, TcsTakeNode take,
                 void *context) {
  Path path = {.heap = heap, .rest = text};
  Texts texts = {0};
  Place place;
  if (!find(&path, &place))
    return leads_nowhere(heap, text);
  put_z(&texts.path, text);
  const char *last = text;
  for (const char *at = text; *at; at++) {
    const char *end = *at == '[' ? end_of_key(at + 1) : NULL;
    if (*at == '.' || *at == ':')
      last = at + 1;
    if (end) {
      last = at;
      at = end;
    }
  }
  put_z(&texts.name, last);
  hand_over(&path, place, &texts, take, context);
  free_texts(&texts);
  return true;
}

// ---- Walking over all that is alive

typedef struct Walker {
  TcsWalk *walk;
  int32_t holder, depth;
  const char *start; // offsets count from here
  bool strings;
  bool is_full;
} Walker;

static void meet(Walker *walker, const char *at) {
  void *pointer = *(void *const *)(const void *)at;
  TcsWalk *walk = walker->walk;
  if (!pointer)
    return;
  TcsBlock *block = TCS_BLOCK(pointer);
  if (block->flags >> TCS_NUMBER || block->flags & TCS_CONSTANT)
    return;
  if (walk->count == walk->space) {
    int32_t space = walk->space * 2 + 256;
    TcsFound *found = space < 1 << (32 - TCS_NUMBER)
                          ? realloc(walk->found, (size_t)space * sizeof *found)
                          : NULL;
    walker->is_full |= !found;
    if (!found)
      return;
    walk->found = found;
    walk->space = space;
  }
  walk->found[walk->count++] =
      (TcsFound){.block = block,
                 .offset = (size_t)(at - walker->start),
                 .holder = walker->holder,
                 .depth = walker->depth + 1};
  block->flags |= (uint32_t)walk->count << TCS_NUMBER;
}

static void meet_all(Walker *walker, const TcsType *type, const char *at) {
  if (!type->has_pointers)
    return;
  switch (type->kind) {
  case TCS_CLASS:
  case TCS_INTERFACE:
  case TCS_LIST:
    meet(walker, at);
    return;
  case TCS_STRING:
    if (walker->strings)
      meet(walker, at);
    return;
  case TCS_VALUE:
    for (int32_t i = 0; i < type->member_count; i++)
      meet_all(walker, type->members[i].type, at + type->members[i].offset);
    return;
  case TCS_MAYBE:
    if (tcs_is_pointer(type->of) || *(const int32_t *)(const void *)at)
      meet_all(walker, type->of, at + type->members[0].offset);
    return;
  case TCS_UNION: {
    const TcsMember *member =
        &type->members[*(const int32_t *)(const void *)at];
    if (member->is_boxed)
      meet(walker, at + member->offset);
    else
      meet_all(walker, member->type, at + member->offset);
    return;
  }
  default:
    return;
  }
}

// The first `items` of the list number `number`. What was taken out of the
// container that it is a part of can still stand in it.
static void meet_items(Walker *walker, int32_t number, int32_t items) {
  const TcsFound *all = walker->walk->found, *found = &all[number];
  const TcsList *list = (const TcsList *)(const void *)(found->block + 1),
                *links = NULL;
  const TcsType *of = found->block->of.type->of;
  int32_t at = 0;
  if (!of->has_pointers)
    return;
  if (found->holder >= 0) {
    const char *object = (const char *)(all[found->holder].block + 1);
    Container container = container_in(object);
    if (container == QUEUE)
      at = int_in(object, "first");
    if (container == DICTIONARY && int_in(object, "removed") > 0)
      links = list_in(object, "links");
  }
  walker->start = list->items;
  for (; at < list->count && items > 0; at++) {
    if (links && !is_entry(links, at))
      continue;
    meet_all(walker, of, walker->start + (size_t)at * of->size);
    items--;
  }
}

bool tcs_walk(TcsHeap *heap, TcsWalk *walk, int32_t depth, int32_t items,
              bool strings) {
  const TcsProgram *program = heap->program;
  *walk = (TcsWalk){.heap = heap};
  Walker walker = {.walk = walk, .strings = strings};
  for (int32_t i = 0; i < program->static_count && depth > 0; i++) {
    walker.holder = -1 - i;
    walker.start = heap->statics + program->statics[i].offset;
    meet_all(&walker, program->statics[i].type, walker.start);
  }
  for (int32_t i = 0; i < walk->count; i++) {
    TcsBlock *block = walk->found[i].block;
    const TcsType *type = block->of.type;
    walker.holder = i;
    walker.depth = walk->found[i].depth;
    if (walker.depth >= depth)
      break;
    if (type->kind == TCS_STRING)
      continue;
    walker.start = (const char *)(block + 1);
    if (type->kind == TCS_LIST)
      meet_items(&walker, i, items);
    else if (type->kind != TCS_CLASS)
      meet_all(&walker, type, walker.start);
    for (int32_t k = 0; type->kind == TCS_CLASS && k < type->member_count; k++)
      meet_all(&walker, type->members[k].type,
               walker.start + type->members[k].offset);
  }
  if (walker.is_full)
    tcs_walk_end(walk);
  return !walker.is_full;
}

void tcs_walk_end(TcsWalk *walk) {
  for (int32_t i = 0; i < walk->count; i++)
    walk->found[i].block->flags &= (1u << TCS_NUMBER) - 1;
  free(walk->found);
  *walk = (TcsWalk){0};
}

// The names down to what lies `offset` bytes into a value, or to the `until`
// that lies there.
static void put_inner(TcsBytes *into, const TcsType *type, const char *at,
                      size_t offset, bool is_object, const TcsType *until) {
  while (is_object || type != until) {
    const TcsMember *member = NULL;
    if (type->kind == TCS_VALUE || is_object) {
      for (int32_t i = 0; i < type->member_count; i++)
        if (type->members[i].offset <= offset)
          member = &type->members[i];
      if (!member)
        return;
      if (into->size > 0)
        put(into, ".", 1);
      put_z(into, member->name);
    } else if (type->kind == TCS_MAYBE && !tcs_is_pointer(type->of)) {
      member = &type->members[0];
    } else if (type->kind == TCS_UNION) {
      member = &type->members[*(const int32_t *)(const void *)at];
      if (member->is_boxed)
        return;
    }
    if (!member || offset < member->offset)
      return;
    is_object = false;
    type = member->type;
    at += member->offset;
    offset -= member->offset;
  }
}

// What a thing belongs to: the container of the library that a list is a part
// of, which is not seen itself, or else the thing.
static int32_t whole_of(const TcsWalk *walk, int32_t number,
                        Container *container) {
  const TcsFound *all = walk->found;
  *container = NONE;
  int32_t object = all[number].holder;
  if (all[number].block->of.type->kind != TCS_LIST || object < 0 ||
      all[object].block->of.type->kind != TCS_CLASS)
    return number;
  *container = container_in((char *)(all[object].block + 1));
  if (*container == NONE)
    return number;
  int32_t set = all[object].holder;
  if (*container == DICTIONARY && set >= 0 &&
      container_of(all[set].block->of.type) == HASH_SET) {
    *container = HASH_SET;
    return set;
  }
  return object;
}

// The part of the path that lies in the thing.
static void put_step(TcsBytes *into, const TcsWalk *walk, int32_t number,
                     size_t offset, const TcsType *until) {
  TcsBlock *block = walk->found[number].block;
  const TcsType *type = block->of.type;
  char *at = (char *)(block + 1);
  if (type->kind != TCS_LIST) {
    // The fields of a container are not seen either.
    if (container_of(type) == NONE)
      put_inner(into, type, at, offset, type->kind == TCS_CLASS, until);
    return;
  }
  Container container;
  int32_t whole = whole_of(walk, number, &container);
  size_t size = type->of->size;
  put_key(into, walk->heap, container, (char *)(walk->found[whole].block + 1),
          (int32_t)(offset / size));
  put_inner(into, type->of,
            (const char *)((const TcsList *)(const void *)at)->items +
                offset / size * size,
            offset % size, false, until);
}

void tcs_write_path(const TcsWalk *walk, int32_t holder, size_t offset,
                    const TcsType *type, TcsBytes *into) {
  TcsFound steps[MOST_STEPS]; // the last ones, from the place on
  TcsFound step = {.holder = holder, .offset = offset};
  int32_t count = 0;
  for (Container container; step.holder >= 0; count++) {
    if (count < MOST_STEPS)
      steps[count] = step;
    step = walk->found[whole_of(walk, step.holder, &container)];
  }
  const TcsStatic *one = &walk->heap->program->statics[-1 - step.holder];
  put_z(into, one->name);
  put_inner(into, one->type, walk->heap->statics + one->offset, step.offset,
            false, count > 0 ? NULL : type);
  if (count > MOST_STEPS) {
    put_z(into, ".…");
    count = MOST_STEPS;
  }
  while (count-- > 0)
    put_step(into, walk, steps[count].holder, steps[count].offset,
             count > 0 ? NULL : type);
}

bool tcs_objects(TcsHeap *heap, int32_t depth, int32_t items, TcsTakeNode take,
                 void *context) {
  TcsWalk walk;
  tcs_because(heap, "out of memory");
  if (!tcs_walk(heap, &walk, depth, items, false))
    return false;
  TcsBytes path = {0};
  for (int32_t i = 0; i < walk.count; i++) {
    const TcsFound *found = &walk.found[i];
    const TcsType *type = found->block->of.type;
    if (type->kind != TCS_CLASS || container_of(type) != NONE)
      continue;
    path.size = 0;
    tcs_write_path(&walk, found->holder, found->offset, NULL, &path);
    TcsNode node = {.path = text_of(&path),
                    .name = "",
                    .text = "",
                    .type = type->name,
                    .id = tcs_id(heap, found->block + 1),
                    .count = type->member_count};
    take(context, &node);
  }
  free(path.bytes);
  tcs_walk_end(&walk);
  return true;
}

// ---- Watching

uint32_t tcs_watch_at(TcsHeap *heap, const char *text) {
  Path path = {.heap = heap, .rest = text};
  Place place;
  if (!find(&path, &place)) {
    leads_nowhere(heap, text);
    return 0;
  }
  place = open(place);
  if (!place.type || place.type->kind != TCS_CLASS) {
    tcs_because(heap, "no object is at %s", text);
    return 0;
  }
  uint32_t id = tcs_id(heap, place.at);
  tcs_watch(heap, id, place.at);
  return id;
}

bool tcs_is_alive(TcsHeap *heap, uint32_t id) {
  return tcs_watched(heap, id) != NULL;
}

// ---- Changing it

static bool set_number(const TcsType *type, char *at, const char *text) {
  size_t length = strlen(text);
  int64_t whole;
  switch (type->kind) {
  case TCS_BYTE:
    if (!tcs_parse_long(text, length, 0, 255, &whole))
      return false;
    *(uint8_t *)at = (uint8_t)whole;
    return true;
  case TCS_INT:
    if (!tcs_parse_long(text, length, INT32_MIN, INT32_MAX, &whole))
      return false;
    *(int32_t *)(void *)at = (int32_t)whole;
    return true;
  case TCS_LONG:
    return tcs_parse_long(text, length, INT64_MIN, INT64_MAX,
                          (int64_t *)(void *)at);
  case TCS_FLOAT:
    return tcs_parse_float(text, length, (float *)(void *)at);
  default:
    return tcs_parse_double(text, length, (double *)(void *)at);
  }
}

static bool set_enum(const TcsType *type, char *at, const char *text) {
  const char *dot = strrchr(text, '.');
  const char *name = dot ? dot + 1 : text;
  int64_t number = 0;
  bool is_number =
      tcs_parse_long(text, strlen(text), INT32_MIN, INT32_MAX, &number);
  for (int32_t i = 0; i < type->member_count; i++)
    if (is_number ? type->members[i].number == number
                  : strcmp(type->members[i].name, name) == 0) {
      *(int32_t *)(void *)at = type->members[i].number;
      return true;
    }
  return false;
}

static bool set_string(TcsHeap *heap, char *at, const char *text) {
  size_t length = strlen(text);
  if (length < 2 || length > INT32_MAX || text[0] != '"' ||
      text[length - 1] != '"')
    return false;
  char *bytes = malloc(length);
  if (!bytes)
    return false;
  int32_t count = 0;
  bool is_good = true;
  for (size_t i = 1; i < length - 1; i++) {
    char byte = text[i];
    if (byte == '"')
      is_good = false;
    if (byte == '\\') {
      byte = text[++i];
      if (i == length - 1)
        is_good = false;
      else if (byte == 'n' || byte == 'r' || byte == 't')
        byte = byte == 'n' ? '\n' : byte == 'r' ? '\r' : '\t';
      else if (byte != '"' && byte != '\\')
        is_good = false;
    }
    bytes[count++] = byte;
  }
  if (is_good)
    *(TcsString **)(void *)at = tcs_string(heap, bytes, count);
  free(bytes);
  return is_good;
}

typedef struct Setting {
  const char *path, *text;
  bool is_done;
} Setting;

static void set(TcsHeap *heap, void *context, void *into,
                void *const *arguments) {
  (void)into;
  (void)arguments;
  Setting *setting = context;
  Path path = {.heap = heap, .rest = setting->path, .is_to_set = true};
  Place place;
  if (!find(&path, &place)) {
    leads_nowhere(heap, setting->path);
    return;
  }
  const TcsType *type = place.type;
  const char *text = setting->text;
  char *at = place.at;
  if (type->kind == TCS_MAYBE) {
    if (strcmp(text, "null") == 0) {
      memset(at, 0, type->size);
      setting->is_done = true;
      return;
    }
    type = type->of;
    at += place.type->members[0].offset;
  }
  uint64_t before = 0;
  if (is_simple(type))
    memcpy(&before, at, type->size);
  if (type->kind == TCS_BOOL) {
    setting->is_done = strcmp(text, "true") == 0 || strcmp(text, "false") == 0;
    if (setting->is_done)
      *(bool *)(void *)at = text[0] == 't';
  } else if (type->kind == TCS_ENUM) {
    setting->is_done = set_enum(type, at, text);
  } else if (type->kind == TCS_STRING) {
    setting->is_done = set_string(heap, at, text);
  } else if (is_simple(type)) {
    setting->is_done = set_number(type, at, text);
    if (!setting->is_done)
      memcpy(at, &before, type->size);
  } else {
    tcs_because(heap, "a %s can not be set, only what is inside of it",
                place.type->name);
    return;
  }
  if (!setting->is_done) {
    tcs_because(heap, "%s is no value of the type %s", text, place.type->name);
    return;
  }
  if (place.type->kind == TCS_MAYBE && !tcs_is_pointer(type))
    *(int32_t *)(void *)place.at = 1;
  if (place.owner)
    tcs_wrote(heap, place.owner);
}

bool tcs_set(TcsHeap *heap, const char *path, const char *text) {
  Setting setting = {path, text, false};
  if (!tcs_enter(heap, set, &setting, NULL, NULL))
    tcs_because(heap, "%s", tcs_stopped(heap)->text);
  return setting.is_done;
}

// ---- JSON

typedef struct Json {
  TcsHeap *heap;
  TcsBytes *into;
  int32_t items;
  const void *outside[MOST_NAME];
  int32_t outside_count;
} Json;

static void put_json_text(TcsBytes *into, const char *text) {
  put(into, "\"", 1);
  for (; *text; text++) {
    if (*text == '"' || *text == '\\')
      put(into, "\\", 1);
    put(into, text, 1);
  }
  put(into, "\"", 1);
}

static void put_json(Json *json, Place place, int32_t depth);

static void put_member(Json *json, bool *is_first, const char *name) {
  if (!*is_first)
    put(json->into, ",", 1);
  *is_first = false;
  put_json_text(json->into, name);
  put(json->into, ":", 1);
}

static void put_members(Json *json, const Place *of, bool *is_first,
                        int32_t depth) {
  for (int32_t i = 0; i < of->type->member_count; i++) {
    const TcsMember *member = &of->type->members[i];
    char number[16];
    snprintf(number, sizeof number, "Item%d", (int)(i + 1));
    put_member(json, is_first, member->name[0] ? member->name : number);
    put_json(json, (Place){member->type, of->at + member->offset, NULL},
             depth - 1);
  }
}

static void put_items(Json *json, Place of, int32_t depth) {
  Inside inside = look_inside(json->heap, of);
  Place place;
  bool is_first = true;
  char *object = inside.of.at;
  put(json->into, "[", 1);
  for (int32_t i = 0; i < json->items && next_inside(&inside, &place, NULL);
       i++) {
    if (!is_first)
      put(json->into, ",", 1);
    is_first = false;
    if (inside.container == DICTIONARY) {
      put_z(json->into, "{\"key\":");
      put_json(json, item_of(list_in(object, "keys"), inside.next - 1),
               depth - 1);
      put_z(json->into, ",\"value\":");
    }
    put_json(json, place, depth - 1);
    if (inside.container == DICTIONARY)
      put(json->into, "}", 1);
  }
  put(json->into, "]", 1);
}

// What stands for items that are too deep down.
static void put_count(Json *json, int32_t count) {
  put_z(json->into, "{\"$count\":");
  put_int(json->into, count);
  put(json->into, "}", 1);
}

static void put_object(Json *json, const Place *of, int32_t depth) {
  bool is_first = true;
  Container container = container_in(of->at);
  if (container != NONE && depth <= 0) {
    put_count(json, size_of_container(container, of->at));
    return;
  }
  if (container != NONE && container != GRID) {
    put_items(json, (Place){of->type, (char *)&of->at, NULL}, depth);
    return;
  }
  put(json->into, "{", 1);
  if (container == GRID) {
    put_z(json->into, "\"width\":");
    put_int(json->into, int_in(of->at, "width"));
    put_z(json->into, ",\"height\":");
    put_int(json->into, int_in(of->at, "height"));
    put_z(json->into, ",\"cells\":");
    put_items(json, (Place){of->type, (char *)&of->at, NULL}, depth);
    put(json->into, "}", 1);
    return;
  }
  put_member(json, &is_first, "$type");
  put_json_text(json->into, of->type->name);
  put_member(json, &is_first, "$id");
  put_int(json->into, tcs_id(json->heap, of->at));
  bool is_open = depth > 0 && json->outside_count < MOST_NAME;
  for (int32_t i = 0; i < json->outside_count; i++)
    is_open &= json->outside[i] != of->at;
  if (is_open) {
    json->outside[json->outside_count++] = of->at;
    put_members(json, of, &is_first, depth);
    json->outside_count--;
  }
  put(json->into, "}", 1);
}

static void put_json(Json *json, Place place, int32_t depth) {
  // The case of a union has to be known, so that one is not looked through.
  if (place.type->kind == TCS_MAYBE) {
    bool has = tcs_is_pointer(place.type->of)
                   ? pointer_at(&place) != NULL
                   : *(int32_t *)(void *)place.at != 0;
    if (!has) {
      put_z(json->into, "null");
      return;
    }
    place.at += place.type->members[0].offset;
    place.type = place.type->of;
  }
  bool is_first = true;
  const char *name = NULL;
  if (place.type->kind == TCS_UNION) {
    name = place.type->members[*(int32_t *)(void *)place.at].name;
    put(json->into, "{", 1);
    put_member(json, &is_first, "$case");
    put_json_text(json->into, name);
  }
  place.owner = NULL; // until a box is opened
  Place of = open(place);
  if (!of.type) {
    if (name)
      put(json->into, "}", 1);
    else
      put_z(json->into, "null");
    return;
  }
  if (name && of.type->kind == TCS_VALUE) {
    // One in a box can have another one of its kind inside.
    if (depth > 0 || !of.owner)
      put_members(json, &of, &is_first, depth);
    put(json->into, "}", 1);
    return;
  }
  if (name && of.type->kind != TCS_NONE)
    put_member(json, &is_first, "value");
  switch (of.type->kind) {
  case TCS_VALUE:
    put(json->into, "{", 1);
    put_members(json, &of, &is_first, depth);
    put(json->into, "}", 1);
    break;
  case TCS_CLASS:
    put_object(json, &of, depth);
    break;
  case TCS_LIST:
    if (depth > 0)
      put_items(json, (Place){of.type, (char *)&of.at, NULL}, depth);
    else
      put_count(json, ((TcsList *)(void *)of.at)->count);
    break;
  case TCS_NONE:
    if (!name)
      put_z(json->into, "null");
    break;
  case TCS_STRING: {
    const TcsString *string = *(TcsString *const *)(const void *)of.at;
    if (string)
      put_string(json->into, string, INT32_MAX);
    else
      put_z(json->into, "null");
    break;
  }
  default: {
    size_t start = json->into->size;
    put_value(json->into, NULL, of.type, of.at);
    // A name of an enum, NaN and Infinity are no JSON as they stand.
    const char *text = text_of(json->into) + start;
    const char *digit = *text == '-' ? text + 1 : text;
    if (of.type->kind == TCS_BOOL || (*digit >= '0' && *digit <= '9'))
      break;
    TcsBytes word = {0};
    put_z(&word, text);
    json->into->size = start;
    put_json_text(json->into, text_of(&word));
    free(word.bytes);
  }
  }
  if (name)
    put(json->into, "}", 1);
}

bool tcs_write_json(TcsHeap *heap, const char *text, int32_t depth,
                    int32_t items, TcsBytes *into) {
  Json json = {.heap = heap, .into = into, .items = items};
  Path path = {.heap = heap, .rest = text};
  Place place;
  into->size = 0;
  if (text[0]) {
    if (!find(&path, &place))
      return leads_nowhere(heap, text);
    put_json(&json, place, depth);
    return true;
  }
  bool is_first = true;
  put(into, "{", 1);
  for (int32_t i = 0; i < heap->program->static_count; i++) {
    const TcsStatic *one = &heap->program->statics[i];
    if (!one->name[0])
      continue;
    put_member(&json, &is_first, one->name);
    put_json(&json, (Place){one->type, heap->statics + one->offset, NULL},
             depth - 1);
  }
  put(into, "}", 1);
  return true;
}
