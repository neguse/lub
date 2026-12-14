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
static void tcs_list_sort(TcsList *list, size_t start, TcsCompare compare,
                          void *ctx) {
  TcsListCompare c = {compare, ctx};
  TcsList *scratch;
  size_t n;
  tcs_nonnull(list);
  /* Sort counts as a change even when there is nothing to move */
  list->version++;
  n = list->length - start;
  if (n < 2)
    return;
  /* The work area is a List the GC can trace (the comparison closure may
   * allocate) */
  scratch = tcs_list_new(list->element_size, TCS_GC_HEADER(list)->layout);
  tcs_list_reserve(scratch, 2);
  scratch->length = 2;
  /* An inconsistent comparison made the scan leave the range. .NET throws
   * there (IndexOutOfRangeException) */
  if (tcs_sort((unsigned char *)list->data + start * list->element_size, n,
               list->element_size, scratch->data, tcs_list_sort_compare,
               &c) == TCS_SORT_INCONSISTENT)
    tcs_fault(TCS_FAULT_SORT_COMPARER);
}

/* Preprocessing for Sort of float without a comparer. Returns the number of
 * NaNs */
static size_t tcs_list_move_nans_to_front(TcsList *list) {
  tcs_nonnull(list);
  return tcs_sort_nans_to_front(list->data, list->length);
}

/* copy constructor `new List<T>(source)`: copies the elements by value */
static TcsList *tcs_list_copy(TcsList *list) {
  TcsList *copy;
  tcs_nonnull(list);
  copy = tcs_list_new(list->element_size, TCS_GC_HEADER(list)->layout);
  if (list->length != 0) {
    tcs_list_reserve(copy, list->length);
    memcpy(copy->data, list->data, list->length * list->element_size);
    copy->length = list->length;
  }
  return copy;
}

static TcsList *tcs_array_to_list(TcsArray *array) {
  TcsList *list;
  tcs_nonnull(array);
  list = tcs_list_new(array->element_size, TCS_GC_HEADER(array)->layout);
  if (array->length != 0) {
    tcs_list_reserve(list, array->length);
    memcpy(list->data, array->data, array->length * array->element_size);
    list->length = array->length;
  }
  return list;
}

/* ---- HashSet ---- */
static const uint32_t tcs_layout_hashset_offsets[3] = {
    offsetof(TcsHashSet, items), offsetof(TcsHashSet, buckets),
    offsetof(TcsHashSet, nexts)};
static const TcsLayout tcs_layout_hashset = {sizeof(TcsHashSet), 3,
                                             tcs_layout_hashset_offsets};

static TcsHashSet *tcs_hashset_new(int32_t key_kind, size_t element_size,
                                   const TcsLayout *layout) {
  TcsHashSet *set =
      tcs_gc_alloc(TCS_KIND_OBJECT, &tcs_layout_hashset, sizeof(*set));
  set->items = tcs_list_new(element_size, layout);
  set->key_kind = key_kind;
  set->free_head = -1;
  set->frame = tcs_gc_frames;
  return set;
}

static uint32_t tcs_hashset_hash(const TcsHashSet *set, int32_t key_i,
                                 TcsString *key_s) {
  uint32_t h = 2166136261u;
  uint64_t value;
  int i;
  switch (set->key_kind) {
  case 0:
    value = (uint32_t)key_i;
    break;
  case 1:
    if (key_s != NULL) {
      size_t at;
      for (at = 0; at < key_s->length; at++)
        h = (h ^ (unsigned char)key_s->data[at]) * 16777619u;
    }
    return h;
  case 2:
    value = key_s != NULL ? TCS_HANDLE_VALUE(key_s) : 0;
    break;
  default:
    value = (uint64_t)(uintptr_t)key_s;
    break;
  }
  for (i = 0; i < 8; i++)
    h = (h ^ (uint32_t)((value >> (8 * i)) & 0xFF)) * 16777619u;
  return h;
}

/* Sets the slot's element to (key_i, key_s). The element is an i32 or a pointer
 */
static void tcs_hashset_slot_key(const TcsHashSet *set, int32_t slot,
                                 int32_t *key_i, TcsString **key_s) {
  const void *at = (unsigned char *)set->items->data +
                   (size_t)slot * set->items->element_size;
  *key_i = 0;
  *key_s = NULL;
  if (set->key_kind == 0)
    memcpy(key_i, at, sizeof(*key_i));
  else
    memcpy(key_s, at, sizeof(*key_s));
}

static bool tcs_hashset_equal(const TcsHashSet *set, int32_t slot,
                              int32_t key_i, TcsString *key_s) {
  int32_t other_i;
  TcsString *other_s;
  tcs_hashset_slot_key(set, slot, &other_i, &other_s);
  switch (set->key_kind) {
  case 0:
    return other_i == key_i;
  case 1:
    return tcs_string_equal(other_s, key_s);
  case 2:
    return other_s == key_s ||
           (other_s != NULL && key_s != NULL && TCS_HANDLE_VALUE(key_s) != 0 &&
            TCS_HANDLE_VALUE(other_s) == TCS_HANDLE_VALUE(key_s));
  default:
    return other_s == key_s;
  }
}

static void tcs_hashset_link(TcsHashSet *set, int32_t slot) {
  int32_t key_i;
  TcsString *key_s;
  size_t bucket;
  tcs_hashset_slot_key(set, slot, &key_i, &key_s);
  bucket = tcs_hashset_hash(set, key_i, key_s) % set->bucket_count;
  set->nexts[slot] = set->buckets[bucket] - 1;
  set->buckets[bucket] = slot + 1;
}

/* Rebuild buckets (keeping the free chain in nexts) */
static void tcs_hashset_rehash(TcsHashSet *set) {
  int32_t slot;
  memset(set->buckets, 0, set->bucket_count * sizeof(*set->buckets));
  for (slot = 0; (size_t)slot < set->items->length; slot++)
    if (set->nexts[slot] >= -1)
      tcs_hashset_link(set, slot);
  /* After crossing a boundary, all young elements are promoted.
     When rebuilt (grown, compacted) within the same frame, the mark is kept
     because the addresses of the young elements inserted change at the next
     boundary */
  set->has_young = set->has_young && set->frame == tcs_gc_frames;
  set->frame = tcs_gc_frames;
}

static int32_t tcs_hashset_find(TcsHashSet *set, int32_t key_i,
                                TcsString *key_s) {
  int32_t slot;
  tcs_nonnull(set);
  if (set->bucket_count == 0)
    return -1;
  if (set->has_young && set->frame != tcs_gc_frames)
    tcs_hashset_rehash(set);
  slot =
      set->buckets[tcs_hashset_hash(set, key_i, key_s) % set->bucket_count] - 1;
  for (; slot >= 0; slot = set->nexts[slot])
    if (tcs_hashset_equal(set, slot, key_i, key_s))
      return slot;
  return -1;
}

static void tcs_hashset_grow(TcsHashSet *set) {
  size_t count = set->bucket_count == 0 ? 4 : set->bucket_count * 2;
  int32_t *nexts;
  if (count > SIZE_MAX / sizeof(*nexts))
    tcs_fault(TCS_FAULT_ALLOCATION_OVERFLOW);
  nexts = tcs_alloc(count * sizeof(*nexts));
  if (set->bucket_count != 0)
    memcpy(nexts, set->nexts, set->bucket_count * sizeof(*nexts));
  set->nexts = nexts;
  set->buckets = tcs_alloc(count * sizeof(*set->buckets));
  set->bucket_count = count;
  tcs_wb(set);
  tcs_hashset_rehash(set);
}

/* Compact the holes of removed slots (keeping the order) */
static void tcs_hashset_compact(TcsHashSet *set) {
  size_t size = set->items->element_size;
  unsigned char *data = set->items->data;
  size_t slot;
  size_t n = 0;
  for (slot = 0; slot < set->items->length; slot++) {
    if (set->nexts[slot] < -1)
      continue;
    if (n != slot)
      memcpy(data + n * size, data + slot * size, size);
    set->nexts[n] = -1;
    n++;
  }
  memset(data + n * size, 0, (set->items->length - n) * size);
  set->items->length = n;
  set->free_head = -1;
  set->free_count = 0;
  tcs_hashset_rehash(set);
}

static bool tcs_hashset_add(TcsHashSet *set, int32_t key_i, TcsString *key_s,
                            const void *value, const TcsLayout *layout) {
  int32_t slot;
  if (tcs_hashset_find(set, key_i, key_s) >= 0)
    return false;
  /* Insertion order (support-matrix §18): removed slots are not reused; append
   * at the end. When full, compact the holes before growing */
  if (set->items->length == set->bucket_count && set->free_count > 0)
    tcs_hashset_compact(set);
  if (set->items->length == set->bucket_count)
    tcs_hashset_grow(set);
  slot = (int32_t)set->items->length;
  tcs_list_add(set->items, value, set->items->element_size, layout);
  if (set->key_kind == 3 && key_s != NULL &&
      !(TCS_GC_HEADER(key_s)->flags & (TCS_GC_OLD | TCS_GC_STATIC))) {
    set->has_young = true;
    set->frame = tcs_gc_frames;
  }
  tcs_hashset_link(set, slot);
  return true;
}

static bool tcs_hashset_remove(TcsHashSet *set, int32_t key_i,
                               TcsString *key_s) {
  int32_t slot = tcs_hashset_find(set, key_i, key_s);
  int32_t previous = -1;
  int32_t current;
  size_t bucket;
  if (slot < 0)
    return false;
  bucket = tcs_hashset_hash(set, key_i, key_s) % set->bucket_count;
  for (current = set->buckets[bucket] - 1; current != slot;
       current = set->nexts[current])
    previous = current;
  if (previous < 0)
    set->buckets[bucket] = set->nexts[slot] + 1;
  else
    set->nexts[previous] = set->nexts[slot];
  memset((unsigned char *)set->items->data +
             (size_t)slot * set->items->element_size,
         0, set->items->element_size);
  set->nexts[slot] = -3 - set->free_head;
  set->free_head = slot;
  set->free_count++;
  return true;
}

static void tcs_hashset_clear(TcsHashSet *set) {
  tcs_nonnull(set);
  tcs_list_clear(set->items);
  if (set->bucket_count != 0)
    memset(set->buckets, 0, set->bucket_count * sizeof(*set->buckets));
  set->free_head = -1;
  set->free_count = 0;
  set->has_young = false;
}

static int32_t tcs_hashset_count(TcsHashSet *set) {
  tcs_nonnull(set);
  return (int32_t)set->items->length - set->free_count;
}

/* Copy of the current elements that foreach iterates (in slot order) */
static TcsList *tcs_hashset_to_list(TcsHashSet *set) {
  TcsList *list;
  size_t slot;
  size_t size;
  tcs_nonnull(set);
  size = set->items->element_size;
  list = tcs_list_new(size, TCS_GC_HEADER(set->items)->layout);
  tcs_list_reserve(list, set->items->length);
  for (slot = 0; slot < set->items->length; slot++) {
    if (set->nexts[slot] < -1)
      continue;
    memcpy((unsigned char *)list->data + list->length * size,
           (unsigned char *)set->items->data + slot * size, size);
    list->length++;
  }
  return list;
}

/* ---- Dict.Keys / Values ---- */
static TcsList *tcs_dict_keys(TcsDict *dict) {
  TcsList *keys;
  size_t b;
  tcs_nonnull(dict);
  keys = dict->key_kind != 0
             ? tcs_list_new(sizeof(TcsString *), &tcs_layout_ptr)
             : tcs_list_new(sizeof(int32_t), NULL);
  for (b = 0; b < dict->order_len; b++) {
    TcsDictNode *node = dict->order[b];
    if (node == NULL)
      continue;
    if (dict->key_kind != 0)
      tcs_list_add(keys, &node->key_s, sizeof(node->key_s), &tcs_layout_ptr);
    else
      tcs_list_add(keys, &node->key_i, sizeof(node->key_i), NULL);
  }
  return keys;
}

static TcsList *tcs_dict_values(TcsDict *dict) {
  TcsList *values;
  size_t b;
  const TcsLayout *layout;
  tcs_nonnull(dict);
  layout = TCS_GC_HEADER(dict)->layout;
  values = tcs_list_new(dict->value_size, layout);
  for (b = 0; b < dict->order_len; b++)
    if (dict->order[b] != NULL)
      tcs_list_add(values, dict->order[b]->value, dict->value_size, layout);
  return values;
}

static void tcs_dict_clear(TcsDict *dict) {
  tcs_nonnull(dict);
  if (dict->bucket_count != 0)
    memset(dict->buckets, 0, dict->bucket_count * sizeof(*dict->buckets));
  if (dict->order_len != 0)
    memset(dict->order, 0, dict->order_len * sizeof(*dict->order));
  dict->order_len = 0;
  dict->version++;
  dict->count = 0;
  dict->has_young = false;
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
