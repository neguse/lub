#include "tcs_library.h"

#include "fmt/tcs_fmt.h"
#include "tcs_heap.h"
#include "utf8/tcs_utf8.h"

#include <stdio.h>

static const unsigned char *utf8(const TcsString *text) {
  return (const unsigned char *)text->bytes;
}

// Bytes that are known to be whole characters
static TcsString *string_of(TcsHeap *heap, const char *bytes, size_t count) {
  TcsString *text = tcs_string_space(heap, count);
  memcpy(text->bytes, bytes, count);
  return text;
}

// A length that may be more than a size_t can say, which stops as any string
// that is too long.
static TcsString *string_space(TcsHeap *heap, uint64_t count) {
  return tcs_string_space(heap, count > SIZE_MAX ? SIZE_MAX : (size_t)count);
}

static TcsString **strings(TcsList *list) { return list->items; }

// ---- Looking

int32_t TinySystem_Texts_Code(TcsHeap *heap, TcsString *text, int32_t at) {
  (void)heap;
  return (int32_t)tcs_utf8_code(utf8(text) + at);
}

static size_t find(const TcsString *text, const TcsString *part, size_t from) {
  return tcs_utf8_find(text->bytes, (size_t)text->count, part->bytes,
                       (size_t)part->count, from);
}

int32_t TinySystem_Texts_Find(TcsHeap *heap, TcsString *text, TcsString *part,
                              int32_t from) {
  (void)heap;
  size_t at = find(text, part, (size_t)from);
  return at > (size_t)text->count ? -1 : (int32_t)at;
}

int32_t TinySystem_Texts_FindLast(TcsHeap *heap, TcsString *text,
                                  TcsString *part) {
  (void)heap;
  size_t at = tcs_utf8_find_last(text->bytes, (size_t)text->count, part->bytes,
                                 (size_t)part->count);
  return at > (size_t)text->count ? -1 : (int32_t)at;
}

bool TinySystem_Texts_Contains(TcsHeap *heap, TcsString *text,
                               TcsString *part) {
  return TinySystem_Texts_Find(heap, text, part, 0) >= 0;
}

// ---- From and to bytes and characters

TcsList *TinySystem_Texts_Chars(TcsHeap *heap, const TcsType *type,
                                TcsString *text) {
  const unsigned char *bytes = utf8(text);
  int32_t count = 0;
  for (int32_t i = 0; i < text->count; i++)
    count += (bytes[i] & 0xC0) != 0x80;
  TcsList *chars = tcs_list(heap, type, count);
  for (size_t at = 0, i = 0, size; i < (size_t)count; i++, at += size) {
    size = tcs_utf8_size(bytes[at]);
    strings(chars)[i] = string_of(heap, text->bytes + at, size);
  }
  return chars;
}

TcsList *TinySystem_Texts_Utf8(TcsHeap *heap, const TcsType *type,
                               TcsString *text) {
  TcsList *bytes = tcs_list(heap, type, text->count);
  if (text->count > 0)
    memcpy(bytes->items, text->bytes, (size_t)text->count);
  return bytes;
}

TcsString *TinySystem_Texts_ToTextOrNull(TcsHeap *heap, TcsList *bytes) {
  if (!tcs_utf8_is_valid(bytes->items, (size_t)bytes->count))
    return NULL;
  return bytes->count == 0
             ? tcs_string_space(heap, 0)
             : string_of(heap, bytes->items, (size_t)bytes->count);
}

TcsString *TinySystem_Texts_OfCode(TcsHeap *heap, int32_t code) {
  unsigned char bytes[4];
  size_t count = tcs_utf8_encode((uint32_t)code, bytes);
  return string_of(heap, (const char *)bytes, count);
}

// ---- New strings out of old ones

TcsString *TinySystem_Texts_Part(TcsHeap *heap, TcsString *text, int32_t from,
                                 int32_t count) {
  return count == text->count
             ? text
             : string_of(heap, text->bytes + from, (size_t)count);
}

// How often `part` stands in the text, each one behind the one before
static size_t times(const TcsString *text, const TcsString *part) {
  size_t count = 0;
  for (size_t at = 0; (at = find(text, part, at)) <= (size_t)text->count;
       at += (size_t)part->count)
    count++;
  return count;
}

TcsString *TinySystem_Texts_Replaced(TcsHeap *heap, TcsString *text,
                                     TcsString *part, TcsString *other) {
  size_t count = times(text, part), from = 0;
  if (count == 0)
    return text;
  uint64_t length = (uint64_t)text->count - count * (uint64_t)part->count +
                    count * (uint64_t)other->count;
  TcsString *made = string_space(heap, length);
  char *to = made->bytes;
  for (; count > 0; count--) {
    size_t at = find(text, part, from);
    memcpy(to, text->bytes + from, at - from);
    to += at - from;
    memcpy(to, other->bytes, (size_t)other->count);
    to += other->count;
    from = at + (size_t)part->count;
  }
  memcpy(to, text->bytes + from, (size_t)text->count - from);
  return made;
}

TcsString *TinySystem_Texts_Trim(TcsHeap *heap, TcsString *text) {
  const unsigned char *bytes = utf8(text);
  size_t from = 0, end = (size_t)text->count;
  while (from < end && tcs_utf8_is_space(tcs_utf8_code(bytes + from)))
    from += tcs_utf8_size(bytes[from]);
  while (from < end) {
    size_t at = end - 1;
    while ((bytes[at] & 0xC0) == 0x80)
      at--;
    if (!tcs_utf8_is_space(tcs_utf8_code(bytes + at)))
      break;
    end = at;
  }
  return TinySystem_Texts_Part(heap, text, (int32_t)from,
                               (int32_t)(end - from));
}

// Moves the letters from `first` on, 26 of them, by `by`.
static TcsString *with_letters(TcsHeap *heap, TcsString *text, char first,
                               int by) {
  TcsString *made = tcs_string_space(heap, (size_t)text->count);
  for (int32_t i = 0; i < text->count; i++) {
    char c = text->bytes[i];
    made->bytes[i] = c >= first && c <= first + 25 ? (char)(c + by) : c;
  }
  return made;
}

TcsString *TinySystem_Texts_ToLowerAscii(TcsHeap *heap, TcsString *text) {
  return with_letters(heap, text, 'A', 'a' - 'A');
}

TcsString *TinySystem_Texts_ToUpperAscii(TcsHeap *heap, TcsString *text) {
  return with_letters(heap, text, 'a', 'A' - 'a');
}

TcsList *TinySystem_Texts_SplitBy(TcsHeap *heap, const TcsType *type,
                                  TcsString *text, TcsString *mark) {
  size_t marks = mark->count == 0 ? 0 : times(text, mark), from = 0;
  TcsList *parts = tcs_list(heap, type, (int32_t)marks + 1);
  for (size_t i = 0; i < marks; i++) {
    size_t at = find(text, mark, from);
    strings(parts)[i] = string_of(heap, text->bytes + from, at - from);
    from = at + (size_t)mark->count;
  }
  strings(parts)[marks] = TinySystem_Texts_Part(
      heap, text, (int32_t)from, (int32_t)((size_t)text->count - from));
  return parts;
}

void TinySystem_Texts_Cut(TcsHeap *heap, void *into, TcsString *text,
                          TcsString *mark) {
  struct {
    int32_t has;
    struct {
      TcsString *before, *after;
    } value;
  } cut;
  memset(&cut, 0, sizeof cut);
  int32_t at = TinySystem_Texts_Find(heap, text, mark, 0);
  if (at >= 0) {
    int32_t behind = at + mark->count;
    cut.has = 1;
    cut.value.before = TinySystem_Texts_Part(heap, text, 0, at);
    cut.value.after =
        TinySystem_Texts_Part(heap, text, behind, text->count - behind);
  }
  memcpy(into, &cut, sizeof cut);
}

TcsString *TinySystem_Texts_Join(TcsHeap *heap, TcsList *parts,
                                 TcsString *between) {
  uint64_t count = 0;
  for (int32_t i = 0; i < parts->count; i++)
    count += (uint64_t)strings(parts)[i]->count +
             (i > 0 ? (uint64_t)between->count : 0);
  TcsString *made = string_space(heap, count);
  char *to = made->bytes;
  for (int32_t i = 0; i < parts->count; i++) {
    const TcsString *part = strings(parts)[i];
    if (i > 0) {
      memcpy(to, between->bytes, (size_t)between->count);
      to += between->count;
    }
    memcpy(to, part->bytes, (size_t)part->count);
    to += part->count;
  }
  return made;
}

// ---- Numbers

#define NUMBER_OR_NULL(type, read)                                             \
  struct {                                                                     \
    int32_t has;                                                               \
    type value;                                                                \
  } number;                                                                    \
  memset(&number, 0, sizeof number);                                           \
  number.has = read;                                                           \
  if (!number.has)                                                             \
    memset(&number, 0, sizeof number);                                         \
  memcpy(into, &number, sizeof number)

void TinySystem_Texts_ToIntOrNull(TcsHeap *heap, void *into, TcsString *text) {
  (void)heap;
  int64_t wide = 0;
  bool has = tcs_parse_long(text->bytes, (size_t)text->count, INT32_MIN,
                            INT32_MAX, &wide);
  NUMBER_OR_NULL(int32_t, (number.value = (int32_t)wide, has));
}

void TinySystem_Texts_ToLongOrNull(TcsHeap *heap, void *into, TcsString *text) {
  (void)heap;
  NUMBER_OR_NULL(int64_t, tcs_parse_long(text->bytes, (size_t)text->count,
                                         INT64_MIN, INT64_MAX, &number.value));
}

void TinySystem_Texts_ToFloatOrNull(TcsHeap *heap, void *into,
                                    TcsString *text) {
  (void)heap;
  NUMBER_OR_NULL(
      float, tcs_parse_float(text->bytes, (size_t)text->count, &number.value));
}

void TinySystem_Texts_ToDoubleOrNull(TcsHeap *heap, void *into,
                                     TcsString *text) {
  (void)heap;
  NUMBER_OR_NULL(double, tcs_parse_double(text->bytes, (size_t)text->count,
                                          &number.value));
}

TcsString *TinyInside_Show_Int(TcsHeap *heap, int32_t value) {
  return TinyInside_Show_Long(heap, value);
}

TcsString *TinyInside_Show_Long(TcsHeap *heap, int64_t value) {
  char text[TCS_NUMBER_MAX];
  return string_of(heap, text, tcs_format_long(value, text));
}

TcsString *TinyInside_Show_Float(TcsHeap *heap, float value) {
  char text[TCS_NUMBER_MAX];
  return string_of(heap, text, tcs_format_float(value, text));
}

TcsString *TinyInside_Show_Double(TcsHeap *heap, double value) {
  char text[TCS_NUMBER_MAX];
  return string_of(heap, text, tcs_format_double(value, text));
}

TcsString *TinyInside_Show_FloatFixed(TcsHeap *heap, float value,
                                      int32_t digits) {
  return TinyInside_Show_DoubleFixed(heap, value, digits);
}

TcsString *TinyInside_Show_DoubleFixed(TcsHeap *heap, double value,
                                       int32_t digits) {
  TcsFixed fixed;
  tcs_fix(&fixed, value, digits);
  TcsString *text = tcs_string_space(heap, tcs_fixed_length(&fixed));
  tcs_fixed_write(&fixed, text->bytes);
  return text;
}

TcsString *TinyInside_Show_LongDecimal(TcsHeap *heap, int64_t value,
                                       int32_t digits) {
  TcsString *text = tcs_string_space(heap, tcs_decimal_length(value, digits));
  tcs_decimal_write(value, digits, text->bytes);
  return text;
}

static TcsString *hex(TcsHeap *heap, uint64_t bits, int32_t digits) {
  TcsString *text = tcs_string_space(heap, tcs_hex_length(bits, digits));
  tcs_hex_write(bits, digits, text->bytes);
  return text;
}

TcsString *TinyInside_Show_IntHex(TcsHeap *heap, int32_t value,
                                  int32_t digits) {
  return hex(heap, (uint32_t)value, digits);
}

TcsString *TinyInside_Show_LongHex(TcsHeap *heap, int64_t value,
                                   int32_t digits) {
  return hex(heap, (uint64_t)value, digits);
}

// ---- Keys

static uint64_t mixed(uint64_t hash, uint64_t part, uint64_t odd) {
  hash = (hash ^ part) * odd;
  return hash ^ hash >> 32;
}

// Fewer than eight bytes, with zeros behind them. A memcpy of so many as there
// are would make the processor wait for each of its pieces.
static uint64_t last_bytes(const char *at, size_t left) {
  if (left >= 4) {
    uint32_t first, last;
    memcpy(&first, at, 4);
    memcpy(&last, at + left - 4, 4);
    return first | (uint64_t)last << (left - 4) * 8;
  }
  const unsigned char *byte = (const unsigned char *)at;
  return byte[0] | (uint64_t)byte[left / 2] << left / 2 * 8 |
         (uint64_t)byte[left - 1] << (left - 1) * 8;
}

int32_t TinyInside_Primitives_HashString(TcsHeap *heap, TcsString *value) {
  (void)heap;
  const uint64_t odd = 0x9E3779B97F4A7C15u;
  const char *at = value->bytes;
  size_t left = (size_t)value->count;
  uint64_t hash = left * odd;
  for (; left >= 8; at += 8, left -= 8) {
    uint64_t part;
    memcpy(&part, at, 8);
    hash = mixed(hash, part, odd);
  }
  if (left > 0)
    hash = mixed(hash, last_bytes(at, left), odd);
  // A product mixes upwards only, and a dictionary looks at the lowest bits.
  return (int32_t)(hash * odd >> 32);
}

int32_t TinyInside_Primitives_HashObject(TcsHeap *heap, void *value) {
  // The numbers go up by one, so the low bits differ as they are.
  return (int32_t)tcs_id(heap, value);
}

int32_t TinyInside_Primitives_OrderString(TcsHeap *heap, TcsString *a,
                                          TcsString *b) {
  (void)heap;
  int order = memcmp(a->bytes, b->bytes,
                     (size_t)(a->count < b->count ? a->count : b->count));
  if (order != 0)
    return order < 0 ? -1 : 1;
  return (a->count > b->count) - (a->count < b->count);
}

// ---- Console

void TinySystem_Console_WriteLine(TcsHeap *heap, TcsString *text) {
  if (heap->write) {
    heap->write(heap->host, text->bytes, text->count);
    return;
  }
  fwrite(text->bytes, 1, (size_t)text->count, stdout);
  putchar('\n');
  fflush(stdout);
}
