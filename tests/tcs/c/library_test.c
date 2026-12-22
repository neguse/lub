// Reads calls of the standard library and what .NET says to them from the
// standard input, makes the same calls here, and says where the two differ.
//
// The input is a row of blocks: the name of a function as a string, the number
// of calls, and for each call its arguments and its result. Numbers are written
// as they lie in memory, a string or a list as the number of its bytes or items
// and these, and a T? as one byte, 0 or 1, and the value.
#include "library_test.h"
#include "tcs_heap.h"

#include <stdio.h>
#include <stdlib.h>

enum { MOST_PARAMETERS = 4, MOST_SHOWN = 20 };

typedef union Value {
  int64_t align;
  void *pointer;
  char bytes[32];
} Value;

static int64_t made, different;

TcsString *TinySystem_Outside_Scrub(TcsHeap *heap, TcsList *bytes) {
  return tcs_string(heap, bytes->items, bytes->count);
}

static void read_bytes(void *into, size_t count) {
  if (fread(into, 1, count, stdin) != count) {
    fprintf(stderr, "library_test: the input ends too early\n");
    exit(2);
  }
}

static int32_t read_int(void) {
  int32_t value;
  read_bytes(&value, sizeof value);
  return value;
}

static void read_value(TcsHeap *heap, const TcsType *type, char *into) {
  switch (type->kind) {
  case TCS_STRING: {
    TcsString *text = tcs_string_space(heap, (size_t)read_int());
    read_bytes(text->bytes, (size_t)text->count);
    *(TcsString **)(void *)into = text;
    return;
  }
  case TCS_LIST: {
    TcsList *list = tcs_list(heap, type, read_int());
    for (int32_t i = 0; i < list->count; i++)
      read_value(heap, type->of,
                 (char *)list->items + (size_t)i * type->of->size);
    *(TcsList **)(void *)into = list;
    return;
  }
  case TCS_MAYBE: {
    char has;
    read_bytes(&has, 1);
    memset(into, 0, type->size);
    if (!has)
      return;
    if (!tcs_is_pointer(type->of))
      *(int32_t *)(void *)into = 1;
    read_value(heap, type->of, into + type->members[0].offset);
    return;
  }
  case TCS_VALUE:
    for (int32_t i = 0; i < type->member_count; i++)
      read_value(heap, type->members[i].type, into + type->members[i].offset);
    return;
  default:
    read_bytes(into, type->size);
  }
}

// Numbers have to have the same bits, except that one NaN is as good as
// another.
static bool same(const TcsType *type, const char *a, const char *b) {
  switch (type->kind) {
  case TCS_FLOAT: {
    float x = *(const float *)(const void *)a,
          y = *(const float *)(const void *)b;
    return (x != x && y != y) || memcmp(a, b, sizeof x) == 0;
  }
  case TCS_DOUBLE: {
    double x = *(const double *)(const void *)a,
           y = *(const double *)(const void *)b;
    return (x != x && y != y) || memcmp(a, b, sizeof x) == 0;
  }
  case TCS_STRING: {
    const TcsString *x = *(TcsString *const *)(const void *)a,
                    *y = *(TcsString *const *)(const void *)b;
    return x->count == y->count && x->bytes[x->count] == 0 &&
           memcmp(x->bytes, y->bytes, (size_t)x->count) == 0;
  }
  case TCS_LIST: {
    const TcsList *x = *(TcsList *const *)(const void *)a,
                  *y = *(TcsList *const *)(const void *)b;
    if (x->count != y->count)
      return false;
    for (int32_t i = 0; i < x->count; i++) {
      size_t at = (size_t)i * type->of->size;
      if (!same(type->of, (const char *)x->items + at,
                (const char *)y->items + at))
        return false;
    }
    return true;
  }
  case TCS_MAYBE: {
    size_t at = type->members[0].offset;
    if (tcs_is_pointer(type->of)) {
      const void *x = *(void *const *)(const void *)a,
                 *y = *(void *const *)(const void *)b;
      return x && y ? same(type->of, a, b) : x == y;
    }
    int32_t x = *(const int32_t *)(const void *)a,
            y = *(const int32_t *)(const void *)b;
    return x == y && (x == 0 || same(type->of, a + at, b + at));
  }
  case TCS_VALUE:
    for (int32_t i = 0; i < type->member_count; i++) {
      const TcsMember *part = &type->members[i];
      if (!same(part->type, a + part->offset, b + part->offset))
        return false;
    }
    return true;
  default:
    return memcmp(a, b, type->size) == 0;
  }
}

static void show(const TcsType *type, const char *value) {
  switch (type->kind) {
  case TCS_BOOL:
    fputs(*value ? "true" : "false", stderr);
    return;
  case TCS_BYTE:
    fprintf(stderr, "%d", *(const uint8_t *)(const void *)value);
    return;
  case TCS_INT:
    fprintf(stderr, "%d", *(const int32_t *)(const void *)value);
    return;
  case TCS_LONG:
    fprintf(stderr, "%lld", (long long)*(const int64_t *)(const void *)value);
    return;
  case TCS_FLOAT:
    fprintf(stderr, "%a (%.9g)", *(const float *)(const void *)value,
            *(const float *)(const void *)value);
    return;
  case TCS_DOUBLE:
    fprintf(stderr, "%a (%.17g)", *(const double *)(const void *)value,
            *(const double *)(const void *)value);
    return;
  case TCS_STRING: {
    const TcsString *text = *(TcsString *const *)(const void *)value;
    fputc('"', stderr);
    for (int32_t i = 0; i < text->count; i++) {
      unsigned char c = (unsigned char)text->bytes[i];
      fprintf(stderr, c >= 0x20 && c < 0x7F ? "%c" : "\\x%02X", c);
    }
    fputc('"', stderr);
    return;
  }
  case TCS_LIST: {
    const TcsList *list = *(TcsList *const *)(const void *)value;
    fputc('[', stderr);
    for (int32_t i = 0; i < list->count; i++) {
      if (i > 0)
        fputs(", ", stderr);
      show(type->of, (const char *)list->items + (size_t)i * type->of->size);
    }
    fputc(']', stderr);
    return;
  }
  case TCS_MAYBE:
    if (tcs_is_pointer(type->of) ? *(void *const *)(const void *)value == NULL
                                 : *(const int32_t *)(const void *)value == 0)
      fputs("null", stderr);
    else
      show(type->of, value + type->members[0].offset);
    return;
  case TCS_VALUE:
    fputc('(', stderr);
    for (int32_t i = 0; i < type->member_count; i++) {
      if (i > 0)
        fputs(", ", stderr);
      show(type->members[i].type, value + type->members[i].offset);
    }
    fputc(')', stderr);
    return;
  default:
    fputs("?", stderr);
  }
}

typedef struct Work {
  const Call *call;
  int32_t count;
} Work;

static void make_calls(TcsHeap *heap, void *context, void *into,
                       void *const *unused) {
  (void)into;
  (void)unused;
  const Work *work = context;
  const TcsSignature *signature = &work->call->types;
  for (int32_t i = 0; i < work->count; i++) {
    Value values[MOST_PARAMETERS], wanted, got;
    void *arguments[MOST_PARAMETERS];
    for (int32_t p = 0; p < signature->parameter_count; p++) {
      arguments[p] = &values[p];
      read_value(heap, signature->parameters[p], values[p].bytes);
    }
    read_value(heap, signature->result, wanted.bytes);
    memset(&got, 0xAA, sizeof got);
    work->call->call(heap, &got, arguments, signature);
    made++;
    if (same(signature->result, got.bytes, wanted.bytes))
      continue;
    if (++different > MOST_SHOWN)
      continue;
    fprintf(stderr, "%s(", work->call->name);
    for (int32_t p = 0; p < signature->parameter_count; p++) {
      if (p > 0)
        fputs(", ", stderr);
      show(signature->parameters[p], values[p].bytes);
    }
    fputs(")\n  C:    ", stderr);
    show(signature->result, got.bytes);
    fputs("\n  .NET: ", stderr);
    show(signature->result, wanted.bytes);
    fputs("\n", stderr);
  }
}

static void nothing(TcsHeap *heap) { (void)heap; }

int main(int argc, char **argv) {
  bool stress = argc > 1 && strcmp(argv[1], "--stress") == 0;
  TcsProgram program = {
      .types = types, .type_count = type_count, .main = -1, .start = nothing};
  TcsHeap *heap = tcs_heap_new(&program, NULL);
  if (stress)
    tcs_stress(heap, true);
  int32_t length;
  while (fread(&length, sizeof length, 1, stdin) == 1) {
    char name[100];
    if (length < 0 || length >= (int32_t)sizeof name)
      return 2;
    read_bytes(name, (size_t)length);
    name[length] = 0;
    Work work = {NULL, read_int()};
    for (int32_t i = 0; i < call_count; i++)
      if (strcmp(calls[i].name, name) == 0)
        work.call = &calls[i];
    if (work.call == NULL) {
      fprintf(stderr, "library_test: there is no %s in C\n", name);
      return 2;
    }
    if (!tcs_enter(heap, make_calls, &work, NULL, NULL)) {
      fprintf(stderr, "%s stopped: %s\n", name, tcs_stopped(heap)->text);
      return 1;
    }
  }
  tcs_heap_free(heap);
  printf("%lld calls, %lld differ\n", (long long)made, (long long)different);
  return made == 0 || different > 0;
}
