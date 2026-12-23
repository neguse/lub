// The C of Toy.ref.cs, written against tcs.h alone like the C of an engine.
#include "tcs.h"

#include <string.h>

#define NATIVE(name)                                                           \
  void name(TcsHeap *heap, void *into, void *const *arguments,                 \
            const TcsSignature *types);                                        \
  void name(TcsHeap *heap, void *into, void *const *arguments,                 \
            const TcsSignature *types)
#define UNUSED (void)heap, (void)into, (void)arguments, (void)types
#define ARGUMENT(type, number) (*(type *)arguments[number])
#define RESULT(type) (*(type *)into)

typedef struct Point {
  uint8_t small;
  double y;
  bool is_on;
} Point;
typedef struct MaybePoint {
  int32_t has;
  Point value;
} MaybePoint;
typedef struct Named {
  TcsString *name;
  Point at;
  int32_t side;
} Named;
typedef struct MaybeNamed {
  int32_t has;
  Named value;
} MaybeNamed;
typedef struct MaybeInt {
  int32_t has, value;
} MaybeInt;
typedef struct Shape {
  int32_t which;
  union {
    int32_t radius;
    Named named;
    int32_t number;
    TcsString *text;
    TcsList *numbers;
  } of;
} Shape;
typedef struct Options Options;
struct Options {
  uint8_t width;
  TcsString *title;
  TcsList *points;
  MaybePoint at;
  Options *next;
  Shape shape;
};
typedef struct Canvas {
  int32_t id;
} Canvas;

enum { LEFT, RIGHT = 5, UP };

static int lines;

static TcsString *twice(TcsHeap *heap, const TcsString *text) {
  char bytes[200];
  memcpy(bytes, text->bytes, (size_t)text->count);
  memcpy(bytes + text->count, text->bytes, (size_t)text->count);
  return tcs_string(heap, bytes, text->count * 2);
}

NATIVE(Lub_Engine_Reset) {
  UNUSED;
  lines = 0;
}
NATIVE(Lub_Engine_Not) {
  UNUSED;
  RESULT(bool) = !ARGUMENT(bool, 0);
}
NATIVE(Lub_Engine_NextByte) {
  UNUSED;
  RESULT(uint8_t) = (uint8_t)(ARGUMENT(uint8_t, 0) + 1);
}
NATIVE(Lub_Engine_NextInt) {
  UNUSED;
  RESULT(int32_t) = ARGUMENT(int32_t, 0) + 1;
}
NATIVE(Lub_Engine_NextLong) {
  UNUSED;
  RESULT(int64_t) = ARGUMENT(int64_t, 0) + 1;
}
NATIVE(Lub_Engine_HalfFloat) {
  UNUSED;
  RESULT(float) = ARGUMENT(float, 0) / 2;
}
NATIVE(Lub_Engine_HalfDouble) {
  UNUSED;
  RESULT(double) = ARGUMENT(double, 0) / 2;
}
NATIVE(Lub_Engine_Twice) {
  UNUSED;
  RESULT(TcsString *) = twice(heap, ARGUMENT(TcsString *, 0));
}
NATIVE(Lub_Engine_Other) {
  UNUSED;
  RESULT(int32_t) = ARGUMENT(int32_t, 0) == UP ? LEFT : UP;
}
NATIVE(Lub_Engine_Moved) {
  UNUSED;
  Point point = ARGUMENT(Point, 0);
  int32_t by = ARGUMENT(int32_t, 1);
  RESULT(Point) =
      (Point){(uint8_t)(point.small + by), point.y + by, !point.is_on};
}
NATIVE(Lub_Engine_NamedOrNull) {
  UNUSED;
  TcsString *name = ARGUMENT(TcsString *, 0);
  MaybePoint at = ARGUMENT(MaybePoint, 1);
  MaybeNamed made = {0};
  if (name->count > 0) {
    made.has = 1;
    made.value.name = name;
    if (at.has)
      made.value.at = at.value;
    made.value.side = at.has ? RIGHT : LEFT;
  }
  RESULT(MaybeNamed) = made;
}
NATIVE(Lub_Engine_TextOrNull) {
  UNUSED;
  TcsString *text = ARGUMENT(TcsString *, 0);
  RESULT(TcsString *) = text ? NULL : tcs_string_z(heap, "it was null");
}
NATIVE(Lub_Engine_NumberOrNull) {
  UNUSED;
  MaybeInt number = ARGUMENT(MaybeInt, 0);
  RESULT(MaybeInt) = number.has ? (MaybeInt){0, 0} : (MaybeInt){1, -1};
}
// A ring becomes a list of what it holds, and a list becomes a ring; the others
// change in themselves.
NATIVE(Lub_Engine_Turned) {
  UNUSED;
  Shape shape = ARGUMENT(Shape, 0);
  switch (shape.which) {
  case 0: {
    TcsList *numbers = tcs_list(heap, types->result->members[4].type, 2);
    ((int32_t *)numbers->items)[0] = shape.of.radius;
    ((int32_t *)numbers->items)[1] = shape.of.radius + 1;
    shape.which = 4;
    shape.of.numbers = numbers;
    break;
  }
  case 1:
    shape.of.named.name = twice(heap, shape.of.named.name);
    break;
  case 2:
    shape.of.number = -shape.of.number;
    break;
  case 3:
    shape.of.text = twice(heap, shape.of.text);
    break;
  default:
    shape.of.radius = shape.of.numbers->count;
    shape.which = 0;
    break;
  }
  RESULT(Shape) = shape;
}
static TcsList *many(TcsHeap *heap, const TcsType *type, int32_t count,
                     TcsString *name) {
  TcsList *all = tcs_list(heap, type, count);
  for (int32_t i = 0; i < count; i++)
    ((Named *)all->items)[i] = (Named){i % 2 ? twice(heap, name) : name,
                                       {(uint8_t)i, i * 0.5, true},
                                       i % 2 ? RIGHT : UP};
  return all;
}
NATIVE(Lub_Engine_Many) {
  UNUSED;
  RESULT(TcsList *) =
      many(heap, types->result, ARGUMENT(int32_t, 0), ARGUMENT(TcsString *, 1));
}
static int32_t sum(const TcsList *numbers) {
  int32_t all = 0;
  for (int32_t i = 0; i < numbers->count; i++)
    all += ((int32_t *)numbers->items)[i];
  return all;
}
NATIVE(Lub_Engine_Sum) {
  UNUSED;
  RESULT(int32_t) = sum(ARGUMENT(TcsList *, 0));
}
NATIVE(Lub_Engine_PutSum) {
  UNUSED;
  TcsList *numbers = ARGUMENT(TcsList *, 0);
  ((int32_t *)numbers->items)[numbers->count - 1] = sum(numbers);
}
NATIVE(Lub_Engine_PutNamed) {
  UNUSED;
  TcsList *all = ARGUMENT(TcsList *, 0);
  ((Named *)all->items)[all->count - 1].name =
      twice(heap, ARGUMENT(TcsString *, 1));
  tcs_stored(heap, all);
}
NATIVE(Lub_Engine_Grown) {
  UNUSED;
  Options *options = ARGUMENT(Options *, 0);
  const TcsMember *fields = types->result->members;
  options->width++;
  options->title = tcs_string_z(heap, "grown");
  TcsList *points = tcs_list(heap, fields[2].type, options->points->count);
  for (int32_t i = 0; i < points->count; i++) {
    ((Point *)points->items)[i] = ((Point *)options->points->items)[i];
    ((Point *)points->items)[i].is_on = true;
  }
  options->points = points;
  options->at = (MaybePoint){1, ((Point *)points->items)[0]};
  Options *next = tcs_object(heap, types->result);
  *next = *options;
  next->next = NULL;
  next->title = tcs_string_z(heap, "next");
  options->next = next;
  options->shape.which = 1;
  options->shape.of.named =
      (Named){tcs_string_z(heap, "of the engine"), {1, 2, true}, UP};
  tcs_stored(heap, options);
  RESULT(Options *) = options;
}
NATIVE(Lub_Engine_NewOrNull) {
  UNUSED;
  if (!ARGUMENT(bool, 0)) {
    RESULT(Options *) = NULL;
    return;
  }
  const TcsType *type = types->result->of; // the result is an Options?
  Options *made = tcs_object(heap, type);
  made->width = 200;
  made->title = tcs_string_z(heap, "made");
  made->points = tcs_list(heap, type->members[2].type, 0);
  made->at = (MaybePoint){0};
  made->next = NULL;
  made->shape = (Shape){.which = 2, .of.number = 11};
  RESULT(Options *) = made;
}
NATIVE(Lub_Engine_Apply) {
  UNUSED;
  int32_t value = ARGUMENT(int32_t, 1);
  for (int32_t i = ARGUMENT(int32_t, 1); i > 0; i--) {
    int32_t given = value;
    if (!tcs_call_func(heap, ARGUMENT(TcsFunc *, 0), &value,
                       (void *const[]){&given}))
      return;
  }
  RESULT(int32_t) = value;
}
NATIVE(Lub_Engine_Told) {
  UNUSED;
  Named named = {tcs_string_z(heap, "told"), {1, 2.5, false}, RIGHT};
  TcsString *more = ARGUMENT(TcsString *, 1);
  tcs_call_func(heap, ARGUMENT(TcsFunc *, 0), into,
                (void *const[]){&named, &more});
}
NATIVE(Lub_Engine_Run) {
  UNUSED;
  TcsFunc *make = ARGUMENT(TcsFunc *, 0);
  TcsList *all = ARGUMENT(TcsList *, 1);
  if (make)
    tcs_call_func(heap, make, all->items, NULL);
}
NATIVE(Lub_Engine_Broken) {
  UNUSED;
  tcs_stop(heap, "engine: %s", ARGUMENT(TcsString *, 0)->bytes);
}
NATIVE(Lub_Engine_Runs) {
  UNUSED;
  RESULT(int32_t) = ++*(int32_t *)tcs_host(heap);
}
NATIVE(Lub_Canvas_Draw) {
  UNUSED;
  lines += ARGUMENT(Canvas *, 0)->id * 100 +
           ARGUMENT(TcsString *, 1)->count * 10 + ARGUMENT(int32_t, 2);
}
NATIVE(Lub_Canvas_Lines) {
  UNUSED;
  RESULT(int32_t) = lines;
}

// For the VM, which finds C by its name.
#define ROW(name) {#name, name}
extern const TcsExternal toy_externals[];
extern const int32_t toy_external_count;
const TcsExternal toy_externals[] = {
    ROW(Lub_Engine_Reset),        ROW(Lub_Engine_Not),
    ROW(Lub_Engine_NextByte),     ROW(Lub_Engine_NextInt),
    ROW(Lub_Engine_NextLong),     ROW(Lub_Engine_HalfFloat),
    ROW(Lub_Engine_HalfDouble),   ROW(Lub_Engine_Twice),
    ROW(Lub_Engine_Other),        ROW(Lub_Engine_Moved),
    ROW(Lub_Engine_NamedOrNull),  ROW(Lub_Engine_TextOrNull),
    ROW(Lub_Engine_NumberOrNull), ROW(Lub_Engine_Turned),
    ROW(Lub_Engine_Many),         ROW(Lub_Engine_Sum),
    ROW(Lub_Engine_PutSum),       ROW(Lub_Engine_PutNamed),
    ROW(Lub_Engine_Grown),        ROW(Lub_Engine_NewOrNull),
    ROW(Lub_Engine_Apply),        ROW(Lub_Engine_Told),
    ROW(Lub_Engine_Run),          ROW(Lub_Engine_Broken),
    ROW(Lub_Engine_Runs),         ROW(Lub_Canvas_Draw),
    ROW(Lub_Canvas_Lines),
};
const int32_t toy_external_count = sizeof toy_externals / sizeof *toy_externals;
