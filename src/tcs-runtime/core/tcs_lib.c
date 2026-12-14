/* ---- Math (TinySystem.Math; same semantics as the tcs VM) ---- */
static int32_t tcs_trunc_f32(float value) {
  /* The i32 range is [-2^31, 2^31). -2147483649.0f rounds to -2^31 in f32,
       so the lower bound is compared with >= (NaN is false in both comparisons
     and faults) */
  if (!(value >= -2147483648.0f && value < 2147483648.0f))
    tcs_fault(TCS_FAULT_FLOAT_TO_INT);
  return (int32_t)value;
}

/* float.Equals (EqualityComparer<float>.Default): in addition to ==, NaNs are
   also equal to each other */
static bool tcs_float_equals(float a, float b) {
  return a == b || (a != a && b != b);
}

/* The members of Math that check their arguments (runtime/math/tcs_math.c) */
static int32_t tcs_math_clamp_i32_or_fault(int32_t value, int32_t min,
                                           int32_t max) {
  int32_t result;
  TcsFault fault;
  if (!tcs_math_clamp_i32(value, min, max, &result, &fault))
    tcs_fault(fault);
  return result;
}

static float tcs_math_clamp_f32_or_fault(float value, float min, float max) {
  float result;
  TcsFault fault;
  if (!tcs_math_clamp_f32(value, min, max, &result, &fault))
    tcs_fault(fault);
  return result;
}

static int32_t tcs_math_abs_i32_or_fault(int32_t x) {
  int32_t result;
  TcsFault fault;
  if (!tcs_math_abs_i32(x, &result, &fault))
    tcs_fault(fault);
  return result;
}

static int32_t tcs_math_sign_f32_or_fault(float x) {
  int32_t result;
  TcsFault fault;
  if (!tcs_math_sign_f32(x, &result, &fault))
    tcs_fault(fault);
  return result;
}

static float tcs_math_round_digits_or_fault(float x, int32_t digits) {
  float result;
  TcsFault fault;
  if (!tcs_math_round_digits(x, digits, &result, &fault))
    tcs_fault(fault);
  return result;
}

/* ---- List sort ----
   Sort is the same introsort as .NET's List<T>.Sort (ArraySortHelper<T> in
   dotnet/runtime), down to the order of equal elements and the sequence of
   comparison calls. OrderBy is a stable merge sort. The comparison is the
   lifted function from the generated code */
typedef int (*TcsCompare)(void *ctx, const void *left, const void *right);

/* List.Sort is tcs_sort (runtime/sort). A comparison of the generated C does
   not return when it faults, so it never asks the sort to stop */
typedef struct TcsListCompare {
  TcsCompare compare;
  void *ctx;
} TcsListCompare;

static int tcs_list_sort_compare(void *ctx, const void *left, const void *right,
                                 int *stop) {
  const TcsListCompare *c = ctx;
  (void)stop;
  return c->compare(c->ctx, left, right);
}

/* Sorts list[start..] (for float without a comparer, the rest after moving NaNs
 * to the front) */
static void tcs_list_sort_or_fault(TcsList *list, int32_t start,
                                   TcsCompare compare, void *ctx) {
  TcsListCompare c = {compare, ctx};
  TcsList *scratch;
  TcsFault fault;
  tcs_nonnull(list);
  /* The work area is a List the GC can trace (the comparison closure may
   * allocate) */
  scratch = tcs_list_new(list->element_size, TCS_GC_HEADER(list)->layout);
  tcs_list_resize_or_fault(scratch, 2);
  if ((fault = tcs_list_sort(list, start, scratch->data, tcs_list_sort_compare,
                             &c)) != TCS_FAULT_NONE)
    tcs_fault(fault);
}

/* Preprocessing for Sort of float without a comparer. Returns the number of
 * NaNs */
static int32_t tcs_list_move_nans_to_front(TcsList *list) {
  tcs_nonnull(list);
  return (int32_t)tcs_sort_nans_to_front(list->data, (size_t)list->length);
}

/* copy constructor `new List<T>(source)`: copies the elements by value */
static TcsList *tcs_list_copy(TcsList *list) {
  tcs_nonnull(list);
  return tcs_list_get_range_or_fault(list, 0, list->length);
}

static TcsList *tcs_array_to_list(TcsArray *array) {
  TcsList *list;
  int32_t length;
  tcs_nonnull(array);
  length = tcs_array_length(array);
  list = tcs_list_new(array->element_size, TCS_GC_HEADER(array)->layout);
  tcs_list_resize_or_fault(list, length);
  if (length != 0)
    memcpy(list->data, array->data, (size_t)length * array->element_size);
  return list;
}

/* ---- Random (il-spec §13): the sequence is tcs_random_* (runtime/random)
 * ---- */
/* Instance of TinySystem.Random. A GC object (no pointer slots);
   Shared is a single static (outside the heap, so the GC does not touch it) */
typedef struct TcsRandom {
  uint64_t s[TCS_RANDOM_WORDS];
} TcsRandom;
static const TcsLayout tcs_layout_random = {sizeof(TcsRandom), 0, NULL};
static TcsRandom tcs_rand_shared_state;
static int tcs_rand_shared_seeded;

/* Random.Seed(seed): fixes the sequence of Shared */
static void tcs_random_seed_shared(uint32_t seed) {
  tcs_random_seed(tcs_rand_shared_state.s, seed);
  tcs_rand_shared_seeded = 1;
}

/* Random.Shared (seeded on first reference) */
static TcsRandom *tcs_random_shared(void) {
  if (!tcs_rand_shared_seeded)
    tcs_random_seed_shared(tcs_random_auto_seed());
  return &tcs_rand_shared_state;
}

static TcsRandom *tcs_random_new(uint32_t seed) {
  TcsRandom *r = tcs_gc_new_object(&tcs_layout_random);
  tcs_random_seed(r->s, seed);
  return r;
}

static TcsRandom *tcs_random_new_auto(void) {
  return tcs_random_new(tcs_random_auto_seed());
}

static float tcs_rand_float(TcsRandom *r) { return tcs_random_float(r->s); }

/* Range(min, max): [min, max]. An empty range faults */
static int32_t tcs_rand_range(TcsRandom *r, int32_t min, int32_t max) {
  int32_t value;
  if (!tcs_random_range(r->s, min, max, &value))
    tcs_fault(TCS_FAULT_EMPTY_INTERVAL);
  return value;
}

/* Next(min, max): [min, max). max < min faults */
static int32_t tcs_rand_next(TcsRandom *r, int32_t min, int32_t max) {
  int32_t value;
  if (!tcs_random_next(r->s, min, max, &value))
    tcs_fault(TCS_FAULT_EMPTY_INTERVAL);
  return value;
}

/* ---- char (integer code unit, ASCII tests / conversion; same table as Char in
 * the tcs VM) ---- */
static TcsString *tcs_string_from_byte(int32_t code) {
  unsigned char byte = (unsigned char)code;
  if (code < 0 || code > 255)
    tcs_fault(TCS_FAULT_CHAR_RANGE);
  return tcs_string_new(&byte, 1);
}

static int32_t tcs_char_cast(int32_t value) {
  if (value < 0 || value > 255)
    tcs_fault(TCS_FAULT_CHAR_RANGE);
  return value;
}

/* char.ConvertFromUtf32 (same as the tcs VM; out of range faults with the same
 * message) */
static TcsString *tcs_string_from_codepoint(int32_t code) {
  unsigned char bytes[4];
  size_t length;
  if (code < 0 || code > 0x10FFFF || (code >= 0xD800 && code <= 0xDFFF))
    tcs_fault(TCS_FAULT_UNICODE_SCALAR);
  if (code < 0x80) {
    bytes[0] = (unsigned char)code;
    length = 1;
  } else if (code < 0x800) {
    bytes[0] = (unsigned char)(0xC0 | (code >> 6));
    bytes[1] = (unsigned char)(0x80 | (code & 0x3F));
    length = 2;
  } else if (code < 0x10000) {
    bytes[0] = (unsigned char)(0xE0 | (code >> 12));
    bytes[1] = (unsigned char)(0x80 | ((code >> 6) & 0x3F));
    bytes[2] = (unsigned char)(0x80 | (code & 0x3F));
    length = 3;
  } else {
    bytes[0] = (unsigned char)(0xF0 | (code >> 18));
    bytes[1] = (unsigned char)(0x80 | ((code >> 12) & 0x3F));
    bytes[2] = (unsigned char)(0x80 | ((code >> 6) & 0x3F));
    bytes[3] = (unsigned char)(0x80 | (code & 0x3F));
    length = 4;
  }
  return tcs_string_new(bytes, length);
}

static bool tcs_char_is_digit(int32_t c) { return c >= 48 && c <= 57; }
static bool tcs_char_is_upper(int32_t c) { return c >= 65 && c <= 90; }
static bool tcs_char_is_lower(int32_t c) { return c >= 97 && c <= 122; }
static bool tcs_char_is_letter(int32_t c) {
  return tcs_char_is_upper(c) || tcs_char_is_lower(c);
}
static bool tcs_char_is_letter_or_digit(int32_t c) {
  return tcs_char_is_letter(c) || tcs_char_is_digit(c);
}
static bool tcs_char_is_space(int32_t c) {
  return c == 32 || (c >= 9 && c <= 13);
}
static int32_t tcs_char_to_upper(int32_t c) {
  return tcs_char_is_lower(c) ? c - 32 : c;
}
static int32_t tcs_char_to_lower(int32_t c) {
  return tcs_char_is_upper(c) ? c + 32 : c;
}

/* ---- Console.Write / Environment ---- */
static void tcs_write_string(TcsString *value) {
  /* A null string writes nothing */
  if (value != NULL && value->length != 0)
    tcs_write((const char *)value->data, value->length);
}

static TcsString *tcs_getenv(TcsString *name) {
  char *copy;
  const char *value;
  TcsString *result;
  tcs_nonnull(name);
  copy = malloc(name->length + 1);
  if (copy == NULL)
    tcs_fault(TCS_FAULT_ALLOCATION);
  memcpy(copy, name->data, name->length);
  copy[name->length] = '\0';
  value = getenv(copy);
  free(copy);
  if (value == NULL)
    return NULL;
  result = tcs_string_new((const unsigned char *)value, strlen(value));
  return result;
}
