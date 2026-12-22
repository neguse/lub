#include "tcs_utf8.h"

#include <string.h>

size_t tcs_utf8_decode(const unsigned char *s, size_t length, uint32_t *code) {
  unsigned char first = s[0], low = 0x80, high = 0xBF;
  *code = 0xFFFD;
  if (first < 0x80) {
    *code = first;
    return 1;
  }
  if (first < 0xC2 || first > 0xF4)
    return 1;
  /* The second byte has narrower bounds where there would be a longer form of a
     smaller number, half a character of UTF-16, or a number above U+10FFFF. */
  if (first == 0xE0)
    low = 0xA0;
  if (first == 0xED)
    high = 0x9F;
  if (first == 0xF0)
    low = 0x90;
  if (first == 0xF4)
    high = 0x8F;
  size_t size = tcs_utf8_size(first);
  uint32_t value = first & (0x7Fu >> size);
  for (size_t i = 1; i < size; i++) {
    if (i >= length || s[i] < low || s[i] > high)
      return i;
    value = value << 6 | (s[i] & 0x3Fu);
    low = 0x80;
    high = 0xBF;
  }
  *code = value;
  return size;
}

/* A U+FFFD that really stands in the text takes three bytes, EF BF BD. */
static bool is_broken(const unsigned char *s, size_t size, uint32_t code) {
  return code == 0xFFFD && !(size == 3 && s[0] == 0xEF && s[1] == 0xBF);
}

bool tcs_utf8_is_valid(const unsigned char *s, size_t length) {
  uint32_t code;
  size_t at = 0;
  /* Most texts are ASCII from end to end. */
  for (uint64_t eight; length - at >= 8; at += 8) {
    memcpy(&eight, s + at, 8);
    if (eight & UINT64_C(0x8080808080808080))
      break;
  }
  for (size_t size; at < length; at += size) {
    size = tcs_utf8_decode(s + at, length - at, &code);
    if (is_broken(s + at, size, code))
      return false;
  }
  return true;
}

size_t tcs_utf8_scrub_length(const unsigned char *s, size_t length) {
  size_t total = 0;
  uint32_t code;
  for (size_t at = 0, size; at < length; at += size) {
    size = tcs_utf8_decode(s + at, length - at, &code);
    total += is_broken(s + at, size, code) ? 3 : size;
  }
  return total;
}

void tcs_utf8_scrub(const unsigned char *s, size_t length, unsigned char *out) {
  uint32_t code;
  for (size_t at = 0, size; at < length; at += size) {
    size = tcs_utf8_decode(s + at, length - at, &code);
    out += tcs_utf8_encode(code, out);
  }
}

uint32_t tcs_utf8_code(const unsigned char *s) {
  size_t size = tcs_utf8_size(s[0]);
  if (size == 1)
    return s[0];
  uint32_t code = s[0] & (0x7Fu >> size);
  for (size_t i = 1; i < size; i++)
    code = code << 6 | (s[i] & 0x3Fu);
  return code;
}

size_t tcs_utf8_encode(uint32_t code, unsigned char out[4]) {
  if (code < 0x80) {
    out[0] = (unsigned char)code;
    return 1;
  }
  if (code < 0x800) {
    out[0] = (unsigned char)(0xC0 | code >> 6);
    out[1] = (unsigned char)(0x80 | (code & 0x3F));
    return 2;
  }
  if (code < 0x10000) {
    out[0] = (unsigned char)(0xE0 | code >> 12);
    out[1] = (unsigned char)(0x80 | (code >> 6 & 0x3F));
    out[2] = (unsigned char)(0x80 | (code & 0x3F));
    return 3;
  }
  out[0] = (unsigned char)(0xF0 | code >> 18);
  out[1] = (unsigned char)(0x80 | (code >> 12 & 0x3F));
  out[2] = (unsigned char)(0x80 | (code >> 6 & 0x3F));
  out[3] = (unsigned char)(0x80 | (code & 0x3F));
  return 4;
}

bool tcs_utf8_is_space(uint32_t code) {
  return (code >= 0x09 && code <= 0x0D) || code == 0x20 || code == 0x85 ||
         code == 0xA0 || code == 0x1680 || (code >= 0x2000 && code <= 0x200A) ||
         code == 0x2028 || code == 0x2029 || code == 0x202F || code == 0x205F ||
         code == 0x3000;
}

size_t tcs_utf8_find(const char *text, size_t length, const char *part,
                     size_t part_length, size_t from) {
  if (part_length == 0)
    return from;
  while (part_length <= length - from) {
    /* As far as the first byte can stand */
    const char *at =
        memchr(text + from, part[0], length - from - part_length + 1);
    if (!at)
      break;
    if (memcmp(at, part, part_length) == 0)
      return (size_t)(at - text);
    from = (size_t)(at - text) + 1;
  }
  return length + 1;
}

size_t tcs_utf8_find_last(const char *text, size_t length, const char *part,
                          size_t part_length) {
  if (part_length > length)
    return length + 1;
  for (size_t at = length - part_length + 1; at-- > 0;)
    if (memcmp(text + at, part, part_length) == 0)
      return at;
  return length + 1;
}
