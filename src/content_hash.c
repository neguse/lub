#include "content_hash.h"

#include <string.h>

static uint64_t mixed(uint64_t hash, uint64_t word) {
  hash = (hash ^ word) * 0x9E3779B97F4A7C15ULL;
  return hash ^ hash >> 32; // The product moves bits up only
}

uint64_t content_hash(const void *data, size_t size) {
  const uint8_t *at = (const uint8_t *)data;
  uint64_t hash = 14695981039346656037ULL;
  uint64_t word;
  size_t left = size;
  // 8 bytes at a time: a song or a model has millions of them, and is hashed in
  // the frame that declares or reads it
  for (; left >= sizeof(word); left -= sizeof(word), at += sizeof(word)) {
    memcpy(&word, at, sizeof(word));
    hash = mixed(hash, word);
  }
  if (left) {
    word = 0;
    memcpy(&word, at, left);
    hash = mixed(hash, word);
  }
  // The same contents with zeros behind them are others
  return mixed(hash, size);
}
