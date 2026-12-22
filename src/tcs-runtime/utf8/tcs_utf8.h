/* The UTF-8 of strings. A TcsString always holds whole characters, so only
   what comes from outside has to be decoded with care; the rest goes by the
   first byte. */
#ifndef TCS_UTF8_H
#define TCS_UTF8_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

/* Bytes that may be anything. Reads the first character and returns how many
   bytes it takes; `length` is 1 or more. What is not UTF-8 is read as U+FFFD,
   in the same pieces as .NET reads it: as many bytes as could still have become
   a character. */
size_t tcs_utf8_decode(const unsigned char *s, size_t length, uint32_t *code);

bool tcs_utf8_is_valid(const unsigned char *s, size_t length);

/* The length after every piece that is not UTF-8 has become U+FFFD, and the
   bytes. */
size_t tcs_utf8_scrub_length(const unsigned char *s, size_t length);
void tcs_utf8_scrub(const unsigned char *s, size_t length, unsigned char *out);

/* Whole characters from here on. */

/* The size of the character that begins with this byte. */
static inline size_t tcs_utf8_size(unsigned char first) {
  return first < 0x80 ? 1 : first < 0xE0 ? 2 : first < 0xF0 ? 3 : 4;
}

/* The number of the character at `s`, and the bytes of a character. */
uint32_t tcs_utf8_code(const unsigned char *s);
size_t tcs_utf8_encode(uint32_t code, unsigned char out[4]);

/* What Unicode calls white space, as char.IsWhiteSpace of .NET. */
bool tcs_utf8_is_space(uint32_t code);

/* The place of the first `part` from `from` on, and of the last one; `length`
   and more when there is none. */
size_t tcs_utf8_find(const char *text, size_t length, const char *part,
                     size_t part_length, size_t from);
size_t tcs_utf8_find_last(const char *text, size_t length, const char *part,
                          size_t part_length);

#endif
