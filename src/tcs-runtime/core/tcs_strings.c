/* ---- string ---- */
static TcsString *tcs_string_from_bytes(const unsigned char *data,
                                        size_t length) {
  return tcs_string_new(data, length);
}

static TcsString *tcs_string_map_case(TcsString *s, int upper) {
  TcsString *result;
  size_t i;
  tcs_nonnull(s);
  result = tcs_string_new(s->data, s->length);
  for (i = 0; i < result->length; i++) {
    unsigned char c = result->data[i];
    if (upper && c >= 'a' && c <= 'z')
      result->data[i] = (unsigned char)(c - 32);
    if (!upper && c >= 'A' && c <= 'Z')
      result->data[i] = (unsigned char)(c + 32);
  }
  return result;
}

/* plain find: the first position where sub appears in s at or after offset from
   (in bytes, -1 if none). An empty sub gives from itself */
static int64_t tcs_string_find(TcsString *s, TcsString *sub, size_t from) {
  size_t i;
  if (from > s->length)
    return -1;
  if (sub->length == 0)
    return (int64_t)from;
  if (sub->length > s->length)
    return -1;
  for (i = from; i + sub->length <= s->length; i++)
    if (memcmp(s->data + i, sub->data, sub->length) == 0)
      return (int64_t)i;
  return -1;
}

static bool tcs_string_contains(TcsString *s, TcsString *sub) {
  tcs_nonnull(s);
  tcs_nonnull(sub);
  return tcs_string_find(s, sub, 0) >= 0;
}

static TcsString *tcs_string_replace(TcsString *s, TcsString *old,
                                     TcsString *replacement) {
  size_t capacity;
  size_t length = 0;
  unsigned char *buffer;
  size_t pos = 0;
  TcsString *result;
  size_t replacement_length;
  tcs_nonnull(s);
  tcs_nonnull(old);
  if (old->length == 0)
    tcs_fault(TCS_FAULT_EMPTY_OLD_VALUE);
  /* A null replacement string deletes the matches (.NET String.Replace) */
  replacement_length = replacement == NULL ? 0 : replacement->length;
  capacity = s->length + 16;
  buffer = malloc(capacity);
  if (buffer == NULL)
    tcs_fault(TCS_FAULT_ALLOCATION);
  while (true) {
    int64_t found = tcs_string_find(s, old, pos);
    size_t copy = found < 0 ? s->length - pos : (size_t)found - pos;
    size_t need = length + copy + replacement_length;
    if (need > capacity) {
      unsigned char *grown;
      while (need > capacity)
        capacity *= 2;
      grown = realloc(buffer, capacity);
      if (grown == NULL)
        tcs_fault(TCS_FAULT_ALLOCATION);
      buffer = grown;
    }
    memcpy(buffer + length, s->data + pos, copy);
    length += copy;
    if (found < 0)
      break;
    if (replacement_length != 0)
      memcpy(buffer + length, replacement->data, replacement_length);
    length += replacement_length;
    pos = (size_t)found + old->length;
  }
  result = tcs_string_new(buffer, length);
  free(buffer);
  return result;
}

static bool tcs_string_starts_with(TcsString *s, TcsString *prefix) {
  tcs_nonnull(s);
  tcs_nonnull(prefix);
  return prefix->length <= s->length &&
         memcmp(s->data, prefix->data, prefix->length) == 0;
}

static bool tcs_string_ends_with(TcsString *s, TcsString *suffix) {
  tcs_nonnull(s);
  tcs_nonnull(suffix);
  if (suffix->length == 0)
    return true;
  return suffix->length <= s->length &&
         memcmp(s->data + s->length - suffix->length, suffix->data,
                suffix->length) == 0;
}

static TcsString *tcs_string_trim(TcsString *s) {
  size_t from;
  size_t to;
  tcs_nonnull(s);
  tcs_utf8_trim(s->data, s->length, &from, &to);
  return tcs_string_new(s->data + from, to - from);
}

static bool tcs_string_is_null_or_empty(TcsString *s) {
  return s == NULL || s->length == 0;
}

/* .NET ordinal (UTF-16 code unit order).
   UTF-8 byte order is code point order, and it differs from UTF-16 order only
   between U+10000 and above (lead byte F0-F4, surrogates D800-DBFF in UTF-16)
   and U+E000-U+FFFF (lead byte EE-EF). Reverse the result only when the first
   differing bytes are those two kinds of lead byte */
static int tcs_string_compare(TcsString *left, TcsString *right) {
  size_t n;
  size_t i;
  tcs_nonnull(left);
  tcs_nonnull(right);
  n = left->length < right->length ? left->length : right->length;
  for (i = 0; i < n; i++) {
    unsigned char a = left->data[i];
    unsigned char b = right->data[i];
    if (a == b)
      continue;
    if (a >= 0xF0 && a <= 0xF4 && b >= 0xEE && b <= 0xEF)
      return -1;
    if (b >= 0xF0 && b <= 0xF4 && a >= 0xEE && a <= 0xEF)
      return 1;
    return a < b ? -1 : 1;
  }
  return left->length < right->length   ? -1
         : left->length > right->length ? 1
                                        : 0;
}

/* string.CompareOrdinal. The value is only used in comparisons with 0 (TCS1001
   CompareOrdinalValue), so it returns -1 / 0 / 1. null is less than any other
   string */
static int32_t tcs_string_compare_ordinal(TcsString *left, TcsString *right) {
  if (left == NULL)
    return right == NULL ? 0 : -1;
  if (right == NULL)
    return 1;
  return tcs_string_compare(left, right);
}

/* String.Split: no sep → split on single whitespace chars (the same set as
   char.IsWhiteSpace), empty sep → {str}. C# returns string[], so it is returned
   as an array */
static TcsArray *tcs_string_split(TcsString *s, TcsString *sep, int has_sep) {
  TcsList *result;
  size_t pos = 0;
  tcs_nonnull(s);
  result = tcs_list_new(sizeof(TcsString *), &tcs_layout_ptr);
  if (has_sep && (sep == NULL || sep->length == 0)) {
    tcs_list_add(result, &s, sizeof(s), &tcs_layout_ptr);
    return tcs_list_to_array(result);
  }
  while (true) {
    int64_t found = -1;
    size_t stop = 0;
    TcsString *piece;
    if (has_sep) {
      found = tcs_string_find(s, sep, pos);
      if (found >= 0)
        stop = (size_t)found + sep->length;
    } else {
      size_t start;
      if (tcs_utf8_find_white_space(s->data, s->length, pos, &start, &stop))
        found = (int64_t)start;
    }
    if (found < 0) {
      piece = tcs_string_new(s->data + pos, s->length - pos);
      tcs_list_add(result, &piece, sizeof(piece), &tcs_layout_ptr);
      return tcs_list_to_array(result);
    }
    piece = tcs_string_new(s->data + pos, (size_t)found - pos);
    tcs_list_add(result, &piece, sizeof(piece), &tcs_layout_ptr);
    pos = stop;
  }
}

static int32_t tcs_string_rune_count(TcsString *s) {
  tcs_nonnull(s);
  return tcs_utf8_rune_count(s->data, s->length);
}

static TcsString *tcs_string_rune_substring(TcsString *s, int32_t start,
                                            int32_t count) {
  size_t from, to;
  tcs_nonnull(s);
  if (!tcs_utf8_rune_range(s->data, s->length, start, count, &from, &to))
    tcs_fault(TCS_FAULT_RUNE_SUBSTRING);
  return tcs_string_new(s->data + from, to - from);
}

/* TinySystem.Text.Utf8Bytes: a value pointing at [start, start + length) of the
 * string text. The default value has text NULL and length 0 */
static int32_t tcs_utf8_bytes_text_length(TcsString *s) {
  tcs_nonnull(s);
  if (s->length > INT32_MAX)
    tcs_fault(TCS_FAULT_STRING_LENGTH_OVERFLOW);
  return (int32_t)s->length;
}

static int32_t tcs_utf8_bytes_at(TcsString *text, int32_t start, int32_t length,
                                 int32_t index) {
  if (index < 0 || index >= length)
    tcs_fault(TCS_FAULT_BOUNDS);
  return text->data[start + index];
}

static void tcs_utf8_bytes_check_slice(int32_t length, int32_t start,
                                       int32_t count) {
  if (start < 0 || count < 0 || start > length || count > length - start)
    tcs_fault(TCS_FAULT_UTF8_BYTES_SLICE);
}

static TcsString *tcs_utf8_bytes_to_string(TcsString *text, int32_t start,
                                           int32_t length) {
  const unsigned char *data;
  TcsString *result;
  if (length == 0)
    return tcs_string_new(NULL, 0);
  data = text->data + start;
  result = tcs_string_new(NULL, tcs_utf8_scrub_length(data, (size_t)length));
  tcs_utf8_scrub(data, (size_t)length, result->data);
  return result;
}

static size_t tcs_string_length_add(size_t total, size_t length) {
  if (length > SIZE_MAX - total)
    tcs_fault(TCS_FAULT_STRING_LENGTH_OVERFLOW);
  return total + length;
}

/* Alignment of an interpolation hole (`{x,width}`; tcs_align_* in
   runtime/fmt). A null string is an empty string */
static TcsString *tcs_string_align(TcsString *s, int32_t width) {
  const char *text = s != NULL ? (const char *)s->data : NULL;
  size_t length = s != NULL ? s->length : 0;
  size_t total;
  TcsString *result;
  if (!tcs_align_length(text, length, width, &total))
    tcs_fault(TCS_FAULT_STRING_LENGTH_OVERFLOW);
  if (total == length && s != NULL)
    return s;
  result = tcs_string_new(NULL, total);
  tcs_align_write(text, length, width, (char *)result->data);
  return result;
}

/* ---- string.Join ---- */
/* The joining is tcs_join_* (runtime/fmt); text gives the text of an element
 */
static TcsString *tcs_string_join_text(const char *sep, size_t sep_length,
                                       size_t count, TcsJoinText text,
                                       void *ctx) {
  size_t total;
  TcsString *result;
  if (!tcs_join_length(sep_length, count, text, ctx, &total))
    tcs_fault(TCS_FAULT_STRING_LENGTH_OVERFLOW);
  result = tcs_string_new(NULL, total);
  tcs_join_write(sep, sep_length, count, text, ctx, (char *)result->data);
  return result;
}

/* A null separator is an empty string (same as .NET) */
static TcsString *tcs_string_join(TcsString *sep, size_t count,
                                  TcsJoinText text, void *ctx) {
  return tcs_string_join_text(sep != NULL ? (const char *)sep->data : NULL,
                              sep != NULL ? sep->length : 0, count, text, ctx);
}

/* Element of an array of strings. A null element is an empty string */
static size_t tcs_join_string_text(void *ctx, size_t index, char *scratch,
                                   const char **text) {
  TcsString *s = ((TcsString **)ctx)[index];
  (void)scratch;
  *text = s != NULL ? (const char *)s->data : NULL;
  return s != NULL ? s->length : 0;
}

static TcsString *tcs_string_join_strings(TcsString *sep, TcsString **items,
                                          size_t count) {
  return tcs_string_join(sep, count, tcs_join_string_text, items);
}

/* Elements that are values of one kind (TCS_VALUE_*), stringified as in
 * concatenation */
static TcsString *tcs_string_join_values(TcsString *sep, const void *data,
                                         size_t count, int kind) {
  TcsJoinValues values = {kind, data};
  return tcs_string_join(sep, count, tcs_join_value_text, &values);
}

/* The number for an enum value that no name can represent. A uint enum is
   written as unsigned */
static size_t tcs_enum_number_text(int32_t value, const TcsEnum *e,
                                   char out[TCS_FORMAT_I32_MAX]) {
  return (e->flags & TCS_ENUM_UNSIGNED) != 0
             ? tcs_format_u32((uint32_t)value, out)
             : tcs_format_i32(value, out);
}

static TcsString *tcs_enum_number(int32_t value, bool is_unsigned) {
  TcsEnum e = {NULL, 0, is_unsigned ? TCS_ENUM_UNSIGNED : 0, NULL, false};
  char buffer[TCS_FORMAT_I32_MAX];
  size_t length = tcs_enum_number_text(value, &e, buffer);
  return tcs_string_new((const unsigned char *)buffer, length);
}

/* The members of a combination (tcs_enum_names gave more than one) */
typedef struct TcsEnumCombination {
  TcsString *const *names;
  const uint32_t *found;
} TcsEnumCombination;

static size_t tcs_enum_combination_text(void *ctx, size_t index, char *scratch,
                                        const char **text) {
  const TcsEnumCombination *c = ctx;
  TcsString *name = c->names[c->found[index]];
  (void)scratch;
  *text = (const char *)name->data;
  return name->length;
}

/* Enum stringification (Enum.ToString). tcs_enum_names (runtime/model) picks
   the members; names are their strings in the same order. One name is returned
   as it is, a combination is the names joined with ", ", and a value no name
   can express is a number */
static TcsString *tcs_enum_format(int32_t value, TcsEnum *e,
                                  TcsString *const *names, bool combine) {
  uint32_t found[TCS_ENUM_MAX_NAMES];
  uint32_t count = tcs_enum_names(e, value, combine, found);
  TcsEnumCombination combination = {names, found};
  if (count == 0)
    return tcs_enum_number(value, (e->flags & TCS_ENUM_UNSIGNED) != 0);
  if (count == 1)
    return names[found[0]];
  return tcs_string_join_text(", ", 2, count, tcs_enum_combination_text,
                              &combination);
}

/* Elements that are values of an enum. The text of a combination does not fit
   the scratch of the join, so it is written to spelled, which holds every name
   of the enum joined */
typedef struct TcsJoinEnum {
  const int32_t *data;
  TcsEnum *e;
  TcsString *const *names;
  char *spelled;
} TcsJoinEnum;

static size_t tcs_join_enum_text(void *ctx, size_t index, char *scratch,
                                 const char **text) {
  const TcsJoinEnum *j = ctx;
  uint32_t found[TCS_ENUM_MAX_NAMES];
  uint32_t count = tcs_enum_names(j->e, j->data[index], false, found);
  TcsEnumCombination combination = {j->names, found};
  if (count == 0) {
    *text = scratch;
    return tcs_enum_number_text(j->data[index], j->e, scratch);
  }
  if (count == 1)
    return tcs_enum_combination_text(&combination, 0, scratch, text);
  {
    size_t length = 0;
    tcs_join_length(2, count, tcs_enum_combination_text, &combination, &length);
    tcs_join_write(", ", 2, count, tcs_enum_combination_text, &combination,
                   j->spelled);
    *text = j->spelled;
    return length;
  }
}

static TcsString *tcs_string_join_enum(TcsString *sep, const int32_t *data,
                                       size_t count, TcsEnum *e,
                                       TcsString *const *names) {
  TcsJoinEnum join = {data, e, names, NULL};
  TcsString *result;
  size_t room = 1;
  uint32_t i;
  for (i = 0; i < e->count; i++)
    room =
        tcs_string_length_add(room, tcs_string_length_add(names[i]->length, 2));
  join.spelled = malloc(room);
  if (join.spelled == NULL)
    tcs_fault(TCS_FAULT_ALLOCATION);
  result = tcs_string_join(sep, count, tcs_join_enum_text, &join);
  free(join.spelled);
  return result;
}

/* int.Parse / float.Parse: the parsing in runtime/fmt. A string that cannot be
 * parsed faults */
static int32_t tcs_parse_i32_or_fault(TcsString *s) {
  int32_t value;
  tcs_nonnull(s);
  if (!tcs_parse_i32((const char *)s->data, s->length, &value))
    tcs_fault(TCS_FAULT_NUMBER_FORMAT);
  return value;
}

static float tcs_parse_f32_or_fault(TcsString *s) {
  float value;
  tcs_nonnull(s);
  if (!tcs_parse_f32((const char *)s->data, s->length, &value))
    tcs_fault(TCS_FAULT_NUMBER_FORMAT);
  return value;
}

/* int.TryParse / float.TryParse: (found, value or fallback). A null string
 * fails (Parse faults on null) */
static bool tcs_try_parse_i32(TcsString *s, int32_t *out, int32_t fallback) {
  if (s != NULL && tcs_parse_i32((const char *)s->data, s->length, out))
    return true;
  *out = fallback;
  return false;
}

static bool tcs_try_parse_f32(TcsString *s, float *out, float fallback) {
  if (s != NULL && tcs_parse_f32((const char *)s->data, s->length, out))
    return true;
  *out = fallback;
  return false;
}

/* EnumerateRunes: reads one char from position *pos (in bytes). Invalid
 * sequences give U+FFFD (runtime/utf8) */
static int32_t tcs_utf8_next(TcsString *s, size_t *pos) {
  uint32_t rune;
  *pos += tcs_utf8_decode(s->data + *pos, s->length - *pos, &rune);
  return (int32_t)rune;
}
