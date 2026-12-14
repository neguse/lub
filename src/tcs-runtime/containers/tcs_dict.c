/* Dictionary<K, V> and HashSet<T> of tcs_containers.h */
#include "tcs_containers.h"

static uint64_t tcs_key_host_value(const void *object) {
  return ((const TcsKeyHandle *)object)->host_value;
}

static uint32_t tcs_key_hash(const TcsDict *dict, TcsKey key) {
  uint64_t bits;
  uint32_t h;
  switch (dict->key_kind) {
  case TCS_KEY_STRING: {
    const TcsKeyText *text = (const TcsKeyText *)key.p;
    size_t at;
    h = 2166136261u;
    for (at = 0; text != NULL && at < text->length; at++)
      h = (h ^ text->data[at]) * 16777619u;
    return h;
  }
  case TCS_KEY_HANDLE:
    bits = key.p != NULL ? tcs_key_host_value(key.p) : 0;
    break;
  case TCS_KEY_IDENTITY:
    bits = (uint64_t)(uintptr_t)key.p;
    break;
  default:
    bits = (uint32_t)key.i;
    break;
  }
  h = (uint32_t)(bits ^ (bits >> 32)) * 2654435761u;
  return h ^ (h >> 16);
}

static bool tcs_key_equal(const TcsDict *dict, TcsKey a, TcsKey b) {
  switch (dict->key_kind) {
  case TCS_KEY_STRING: {
    const TcsKeyText *x = (const TcsKeyText *)a.p;
    const TcsKeyText *y = (const TcsKeyText *)b.p;
    if (x == NULL || y == NULL)
      return x == y;
    return x->length == y->length &&
           (x->length == 0 || memcmp(x->data, y->data, x->length) == 0);
  }
  case TCS_KEY_HANDLE:
    return a.p == b.p ||
           (a.p != NULL && b.p != NULL && tcs_key_host_value(b.p) != 0 &&
            tcs_key_host_value(a.p) == tcs_key_host_value(b.p));
  case TCS_KEY_IDENTITY:
    return a.p == b.p;
  default:
    return a.i == b.i;
  }
}

/* A Dictionary takes no null key (.NET throws ArgumentNullException) */
static bool tcs_key_ok(const TcsDict *dict, TcsKey key, TcsFault *fault) {
  if (!dict->set && dict->key_kind != TCS_KEY_INT && key.p == NULL) {
    *fault = TCS_FAULT_NULL;
    return false;
  }
  return true;
}

/* Puts every live entry into the empty table */
static void tcs_dict_index(TcsDict *dict) {
  uint32_t mask = (uint32_t)dict->nbuckets - 1;
  int32_t at;
  for (at = 0; at < dict->used; at++) {
    uint32_t i;
    if (!tcs_dict_entry(dict, at)->live)
      continue;
    for (i = tcs_dict_entry(dict, at)->hash & mask; dict->buckets[i] != 0;
         i = (i + 1) & mask)
      ;
    dict->buckets[i] = at + 1;
  }
}

/* The keys that hash by their address were moved: takes their hashes again.
   After a collection that may move objects, none of the keys moves any more,
   until a new key that may */
static void tcs_dict_refresh(TcsHeap *heap, TcsDict *dict) {
  int32_t at;
  if (!dict->movable || heap->epoch(heap) == dict->epoch)
    return;
  dict->movable = false;
  for (at = 0; at < dict->used; at++) {
    TcsDictEntry *entry = tcs_dict_entry(dict, at);
    if (entry->live)
      entry->hash = tcs_key_hash(dict, entry->key);
  }
  memset(dict->buckets, 0, (size_t)dict->nbuckets * sizeof(*dict->buckets));
  tcs_dict_index(dict);
}

/* The bucket of key (where it is, or where it goes) */
static int32_t tcs_dict_probe(const TcsDict *dict, TcsKey key, uint32_t hash,
                              bool *found) {
  uint32_t mask = (uint32_t)dict->nbuckets - 1;
  int32_t removed = -1;
  uint32_t i;
  for (i = hash & mask;; i = (i + 1) & mask) {
    int32_t b = dict->buckets[i];
    TcsDictEntry *entry;
    if (b == 0) {
      *found = false;
      return removed >= 0 ? removed : (int32_t)i;
    }
    if (b < 0) {
      if (removed < 0)
        removed = (int32_t)i;
      continue;
    }
    entry = tcs_dict_entry(dict, b - 1);
    if (entry->hash == hash && tcs_key_equal(dict, entry->key, key)) {
      *found = true;
      return (int32_t)i;
    }
  }
}

/* Lays the live entries out in order at the start of storage for capacity
   entries, and builds the table again. Nothing changes when it fails */
static bool tcs_dict_rebuild(TcsHeap *heap, TcsDict *dict, int32_t capacity,
                             TcsFault *fault) {
  unsigned char *entries;
  int32_t *buckets;
  int32_t nbuckets = 8;
  int32_t at, n = 0;
  if ((size_t)capacity > SIZE_MAX / dict->entry_size ||
      capacity > INT32_MAX / 4) {
    *fault = TCS_FAULT_ALLOCATION_OVERFLOW;
    return false;
  }
  while (nbuckets < capacity * 2)
    nbuckets *= 2;
  entries = heap->storage(heap, (size_t)capacity * dict->entry_size);
  buckets = heap->storage(heap, (size_t)nbuckets * sizeof(*buckets));
  if (entries == NULL || buckets == NULL) {
    *fault = TCS_FAULT_ALLOCATION;
    return false;
  }
  for (at = 0; at < dict->used; at++) {
    if (!tcs_dict_entry(dict, at)->live)
      continue;
    memcpy(entries + (size_t)n * dict->entry_size, tcs_dict_entry(dict, at),
           dict->entry_size);
    n++;
  }
  dict->entries = entries;
  dict->buckets = buckets;
  dict->capacity = capacity;
  dict->nbuckets = nbuckets;
  dict->used = n;
  tcs_dict_index(dict);
  return true;
}

/* Adds key, which is not there, as a new entry at the end */
static bool tcs_dict_insert(TcsHeap *heap, TcsDict *dict, TcsKey key,
                            int32_t *at, TcsFault *fault) {
  uint32_t hash = tcs_key_hash(dict, key);
  TcsDictEntry *entry;
  int32_t bucket;
  bool found;
  if (dict->used == dict->capacity &&
      !tcs_dict_rebuild(heap, dict, dict->count > 2 ? dict->count * 2 : 4,
                        fault))
    return false;
  bucket = tcs_dict_probe(dict, key, hash, &found);
  *at = dict->used++;
  entry = tcs_dict_entry(dict, *at);
  entry->hash = hash;
  entry->live = 1;
  entry->key = key;
  dict->buckets[bucket] = *at + 1;
  dict->count++;
  dict->version++;
  if (dict->key_kind == TCS_KEY_IDENTITY && key.p != NULL && !dict->movable &&
      heap->moves(heap, key.p)) {
    dict->movable = true;
    dict->epoch = heap->epoch(heap);
  }
  return true;
}

/* The entry of key, or -1 */
static int32_t tcs_dict_lookup(TcsHeap *heap, TcsDict *dict, TcsKey key) {
  int32_t bucket;
  bool found;
  if (dict->count == 0)
    return -1;
  tcs_dict_refresh(heap, dict);
  bucket = tcs_dict_probe(dict, key, tcs_key_hash(dict, key), &found);
  return found ? dict->buckets[bucket] - 1 : -1;
}

TCS_CONTAINERS_API bool tcs_dict_find(TcsHeap *heap, TcsDict *dict, TcsKey key,
                                      int32_t *at, TcsFault *fault) {
  if (!tcs_key_ok(dict, key, fault))
    return false;
  *at = tcs_dict_lookup(heap, dict, key);
  return true;
}

TCS_CONTAINERS_API bool tcs_dict_at(TcsHeap *heap, TcsDict *dict, TcsKey key,
                                    int32_t *at, TcsFault *fault) {
  if (!tcs_dict_find(heap, dict, key, at, fault))
    return false;
  if (*at < 0) {
    *fault = TCS_FAULT_KEY_NOT_FOUND;
    return false;
  }
  return true;
}

TCS_CONTAINERS_API bool tcs_dict_put(TcsHeap *heap, TcsDict *dict, TcsKey key,
                                     int32_t *at, bool *added,
                                     TcsFault *fault) {
  if (!tcs_dict_find(heap, dict, key, at, fault))
    return false;
  *added = *at < 0;
  return *at >= 0 || tcs_dict_insert(heap, dict, key, at, fault);
}

TCS_CONTAINERS_API bool tcs_dict_add(TcsHeap *heap, TcsDict *dict, TcsKey key,
                                     int32_t *at, TcsFault *fault) {
  if (!tcs_dict_find(heap, dict, key, at, fault))
    return false;
  if (*at >= 0) {
    *fault = TCS_FAULT_DUPLICATE_KEY;
    return false;
  }
  return tcs_dict_insert(heap, dict, key, at, fault);
}

TCS_CONTAINERS_API bool tcs_dict_remove(TcsHeap *heap, TcsDict *dict,
                                        TcsKey key, bool *removed,
                                        TcsFault *fault) {
  int32_t bucket;
  bool found;
  if (!tcs_key_ok(dict, key, fault))
    return false;
  *removed = false;
  if (dict->count == 0)
    return true;
  tcs_dict_refresh(heap, dict);
  bucket = tcs_dict_probe(dict, key, tcs_key_hash(dict, key), &found);
  if (!found)
    return true;
  /* A hole: the collection finds no reference in it */
  memset(tcs_dict_entry(dict, dict->buckets[bucket] - 1), 0, dict->entry_size);
  dict->buckets[bucket] = -1;
  dict->count--;
  *removed = true;
  return true;
}

TCS_CONTAINERS_API void tcs_dict_clear(TcsDict *dict) {
  if (dict->used != 0)
    memset(dict->entries, 0, (size_t)dict->used * dict->entry_size);
  if (dict->nbuckets != 0)
    memset(dict->buckets, 0, (size_t)dict->nbuckets * sizeof(*dict->buckets));
  dict->count = 0;
  dict->used = 0;
  dict->movable = false;
  dict->version++;
}

TCS_CONTAINERS_API bool tcs_dict_keys(TcsHeap *heap, const TcsDict *dict,
                                      TcsList *to, TcsFault *fault) {
  int32_t at;
  if (!tcs_list_reserve(heap, to, dict->count, fault))
    return false;
  for (at = 0; at < dict->used; at++) {
    const TcsDictEntry *entry = tcs_dict_entry(dict, at);
    unsigned char *place;
    if (!entry->live)
      continue;
    place = tcs_list_item(to, to->length++);
    if (dict->key_kind != TCS_KEY_INT)
      memcpy(place, &entry->key.p, sizeof(entry->key.p));
    else if (to->element_size == 1) /* bool */
      *place = (unsigned char)entry->key.i;
    else
      memcpy(place, &entry->key.i, sizeof(entry->key.i));
  }
  return true;
}

TCS_CONTAINERS_API bool tcs_dict_values(TcsHeap *heap, const TcsDict *dict,
                                        TcsList *to, TcsFault *fault) {
  int32_t at;
  if (!tcs_list_reserve(heap, to, dict->count, fault))
    return false;
  for (at = 0; at < dict->used; at++)
    if (tcs_dict_entry(dict, at)->live)
      memcpy(tcs_list_item(to, to->length++), tcs_dict_value(dict, at),
             to->element_size);
  return true;
}

TCS_CONTAINERS_API bool tcs_dict_copy_entry(TcsHeap *heap, const TcsDict *dict,
                                            int32_t index, TcsDict *to,
                                            TcsFault *fault) {
  void *entries = heap->storage(heap, dict->entry_size);
  if (entries == NULL) {
    *fault = TCS_FAULT_ALLOCATION;
    return false;
  }
  memcpy(entries, tcs_dict_entry(dict, index), dict->entry_size);
  tcs_dict_init(to, dict->key_kind, dict->value_size, dict->set);
  to->entries = entries;
  to->count = to->used = to->capacity = 1;
  return true;
}

TCS_CONTAINERS_API bool tcs_dict_relayout(TcsHeap *heap, TcsDict *dict,
                                          uint32_t value_size, TcsMoveFn move,
                                          void *ctx, TcsFault *fault) {
  uint32_t entry_size = tcs_dict_entry_size(value_size);
  unsigned char *entries = NULL;
  int32_t at;
  if (dict->capacity != 0) {
    if ((size_t)dict->capacity > SIZE_MAX / entry_size) {
      *fault = TCS_FAULT_ALLOCATION_OVERFLOW;
      return false;
    }
    entries = heap->storage(heap, (size_t)dict->capacity * entry_size);
    if (entries == NULL) {
      *fault = TCS_FAULT_ALLOCATION;
      return false;
    }
  }
  /* The indexes stay, so the table stays */
  for (at = 0; at < dict->used; at++) {
    const TcsDictEntry *from = tcs_dict_entry(dict, at);
    TcsDictEntry *to =
        (TcsDictEntry *)(void *)(entries + (size_t)at * entry_size);
    *to = *from;
    if (from->live)
      move(ctx, from + 1, to + 1);
  }
  dict->entries = entries;
  dict->value_size = value_size;
  dict->entry_size = entry_size;
  return true;
}
