#include "versions.h"
#include <stdlib.h>
#include <string.h>

// Io makes the number of a file from what is in it, and all of those are below
// 0: one of them stands for the same contents always, whatever is set back.
#define OF_FILE (1ull << 63)

uint64_t version_key(uint64_t of, const char *key) {
  // FNV-1a
  const uint64_t prime = 1099511628211ull;
  uint64_t h = (of ^ 14695981039346656037ull) * prime;
  for (; *key; ++key)
    h = (h ^ (uint8_t)*key) * prime;
  return h ? h : 1;
}

// Where the key stands, or else the free place where it would. NULL if there is
// no table.
static Meaning *find(const Versions *all, uint64_t key) {
  if (all->space == 0)
    return NULL;
  uint32_t mask = all->space - 1;
  uint32_t i = (uint32_t)key & mask;
  while (all->all[i].key != 0 && all->all[i].key != key)
    i = (i + 1) & mask;
  return &all->all[i];
}

static bool grow(Versions *all) {
  Versions more = {.count = all->count,
                   .space = all->space ? all->space * 2 : 64,
                   .turn = all->turn};
  more.all = (Meaning *)calloc(more.space, sizeof(Meaning));
  if (!more.all)
    return false;
  for (uint32_t i = 0; i < all->space; ++i)
    if (all->all[i].key != 0)
      *find(&more, all->all[i].key) = all->all[i];
  free(all->all);
  *all = more;
  return true;
}

bool version_is(const Versions *all, Version *v, int64_t number) {
  if (v->turn != all->turn) {
    v->turn = all->turn;
    if (!(v->held & OF_FILE)) {
      const Meaning *m = find(all, v->key);
      v->number = m && m->contents == v->held ? m->number : VERSION_NONE;
    }
  }
  return v->held != 0 && v->number == number;
}

void version_give(Versions *all, Version *v, int64_t number) {
  static uint64_t last = 0;
  v->number = number;
  v->turn = all->turn;
  if (number < 0 && number != VERSION_EMPTY) {
    v->held = OF_FILE | (uint32_t)number;
    return;
  }
  Meaning *m = find(all, v->key);
  if (m && m->number == number && m->contents != 0) {
    v->held = m->contents;
    return;
  }
  v->held = ++last;
  if (!m || m->key == 0) {
    // Without memory the number is known only until it is set back
    if ((all->count + 1) * 2 > all->space && !grow(all))
      return;
    m = find(all, v->key);
    m->key = v->key;
    ++all->count;
  }
  m->number = number;
  m->contents = v->held;
}

void version_drop(Versions *all, const Version *v) {
  Meaning *m = v->key != 0 ? find(all, v->key) : NULL;
  if (!m || m->key == 0)
    return;
  // Move those behind it up, for the search ends at a free place
  uint32_t mask = all->space - 1;
  uint32_t hole = (uint32_t)(m - all->all);
  for (uint32_t i = (hole + 1) & mask; all->all[i].key != 0;
       i = (i + 1) & mask) {
    uint32_t home = (uint32_t)all->all[i].key & mask;
    if (((i - home) & mask) >= ((i - hole) & mask)) {
      all->all[hole] = all->all[i];
      hole = i;
    }
  }
  all->all[hole] = (Meaning){0};
  --all->count;
}

void versions_copy(Versions *to, const Versions *from) {
  size_t bytes = from->space * sizeof(Meaning);
  if (to->space != from->space) {
    versions_free(to);
    to->all = bytes ? (Meaning *)malloc(bytes) : NULL;
  }
  if (!to->all)
    return;
  memcpy(to->all, from->all, bytes);
  to->count = from->count;
  to->space = from->space;
}

void versions_set_back(Versions *all, const Versions *saved) {
  ++all->turn;
  for (uint32_t i = 0; i < all->space; ++i) {
    Meaning *m = &all->all[i];
    if (m->key == 0)
      continue;
    const Meaning *was = find(saved, m->key);
    m->number = was ? was->number : 0;
    m->contents = was ? was->contents : 0;
  }
}

void versions_free(Versions *all) {
  free(all->all);
  *all = (Versions){0};
}
