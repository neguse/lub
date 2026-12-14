/* ---- array / List / Dictionary ---- */
static TcsArray *tcs_array_new(int32_t length, size_t element_size,
                               const TcsLayout *layout) {
  TcsArray *array;
  if (length < 0)
    tcs_fault(TCS_FAULT_NEGATIVE_ARRAY_LENGTH);
  if ((size_t)length > (SIZE_MAX - sizeof(*array)) / element_size)
    tcs_fault(TCS_FAULT_ALLOCATION_OVERFLOW);
  array = tcs_gc_alloc(TCS_KIND_ARRAY, layout,
                       sizeof(*array) + (size_t)length * element_size);
  array->length = (size_t)length;
  array->element_size = element_size;
  return array;
}

static void *tcs_array_at(TcsArray *array, int32_t index) {
  tcs_nonnull(array);
  if (index < 0 || (size_t)index >= array->length)
    tcs_fault(TCS_FAULT_BOUNDS);
  return array->data + (size_t)index * array->element_size;
}

static int32_t tcs_array_length(TcsArray *array) {
  tcs_nonnull(array);
  if (array->length > INT32_MAX)
    tcs_fault(TCS_FAULT_ARRAY_LENGTH_OVERFLOW);
  return (int32_t)array->length;
}

/* The heap of the containers of the generated C (runtime/containers): their
 * storage is raw and young, as any allocation */
static void *tcs_heap_storage(TcsHeap *heap, size_t size) {
  (void)heap;
  return tcs_alloc(size);
}
static TcsHeap tcs_heap = {tcs_heap_storage};

static TcsList *tcs_list_new(size_t element_size, const TcsLayout *layout) {
  TcsList *list = tcs_gc_alloc(TCS_KIND_LIST, layout, sizeof(*list));
  tcs_list_init(list, (uint32_t)element_size);
  return list;
}

static void tcs_list_reserve_or_fault(TcsList *list, int32_t capacity) {
  TcsFault fault;
  if (!tcs_list_reserve(&tcs_heap, list, capacity, &fault))
    tcs_fault(fault);
  tcs_wb(list);
}

/* `list.Add(value)`. refs: the elements hold references */
static void tcs_list_add_or_fault(TcsList *list, const void *value, bool refs) {
  int32_t capacity;
  void *at;
  TcsFault fault;
  tcs_nonnull(list);
  capacity = list->capacity;
  if (!tcs_list_add(&tcs_heap, list, &at, &fault))
    tcs_fault(fault);
  memcpy(at, value, list->element_size);
  /* The list holds new storage, or a new reference */
  if (refs || list->capacity != capacity)
    tcs_wb(list);
}

static void *tcs_list_at_or_fault(TcsList *list, int32_t index) {
  void *at;
  TcsFault fault;
  tcs_nonnull(list);
  if (!tcs_list_at(list, index, &at, &fault))
    tcs_fault(fault);
  return at;
}

static void *tcs_list_set_at_or_fault(TcsList *list, int32_t index) {
  void *at;
  TcsFault fault;
  tcs_nonnull(list);
  if (!tcs_list_set_at(list, index, &at, &fault))
    tcs_fault(fault);
  return at;
}

/* foreach over a List: faults when the list changed since version and length
 * were read */
static void tcs_list_check_or_fault(TcsList *list, uint32_t version,
                                    int32_t length) {
  TcsFault fault;
  if (!tcs_list_check(list, version, length, &fault))
    tcs_fault(fault);
}

static int32_t tcs_list_length(TcsList *list) {
  tcs_nonnull(list);
  return list->length;
}

static void tcs_list_clear_or_fault(TcsList *list) {
  tcs_nonnull(list);
  tcs_list_clear(list);
}

static void tcs_list_remove_at_or_fault(TcsList *list, int32_t index) {
  TcsFault fault;
  tcs_nonnull(list);
  if (!tcs_list_remove_at(list, index, &fault))
    tcs_fault(fault);
}

static void tcs_list_insert_or_fault(TcsList *list, int32_t index,
                                     const void *value) {
  void *at;
  TcsFault fault;
  tcs_nonnull(list);
  if (!tcs_list_insert(&tcs_heap, list, index, &at, &fault))
    tcs_fault(fault);
  memcpy(at, value, list->element_size);
  tcs_wb(list);
}

static TcsList *tcs_list_get_range_or_fault(TcsList *list, int32_t index,
                                            int32_t count) {
  TcsList *range;
  TcsFault fault;
  tcs_nonnull(list);
  range = tcs_list_new(list->element_size, TCS_GC_HEADER(list)->layout);
  if (!tcs_list_get_range(&tcs_heap, list, index, count, range, &fault))
    tcs_fault(fault);
  return range;
}

static TcsArray *tcs_list_to_array(TcsList *list) {
  TcsArray *array;
  tcs_nonnull(list);
  array = tcs_array_new(list->length, list->element_size,
                        TCS_GC_HEADER(list)->layout);
  if (list->length != 0)
    memcpy(array->data, list->data, (size_t)list->length * list->element_size);
  return array;
}

/* A Queue is a List at the start of the object, so the GC walks it as one */
static TcsQueue *tcs_queue_new(size_t element_size, const TcsLayout *layout) {
  TcsQueue *queue = tcs_gc_alloc(TCS_KIND_LIST, layout, sizeof(*queue));
  tcs_queue_init(queue, (uint32_t)element_size);
  return queue;
}

/* `queue.Enqueue(value)`. refs: the elements hold references */
static void tcs_queue_enqueue_or_fault(TcsQueue *queue, const void *value,
                                       bool refs) {
  int32_t capacity;
  void *at;
  TcsFault fault;
  tcs_nonnull(queue);
  capacity = queue->items.capacity;
  if (!tcs_queue_enqueue(&tcs_heap, queue, &at, &fault))
    tcs_fault(fault);
  memcpy(at, value, queue->items.element_size);
  /* The queue holds new storage, or a new reference */
  if (refs || queue->items.capacity != capacity)
    tcs_wb(queue);
}

static void *tcs_queue_front_or_fault(TcsQueue *queue) {
  void *at;
  TcsFault fault;
  tcs_nonnull(queue);
  if (!tcs_queue_front(queue, &at, &fault))
    tcs_fault(fault);
  return at;
}

static void tcs_queue_dequeue_or_fault(TcsQueue *queue) {
  TcsFault fault;
  tcs_nonnull(queue);
  if (!tcs_queue_dequeue(queue, &fault))
    tcs_fault(fault);
}

static void tcs_queue_clear_or_fault(TcsQueue *queue) {
  tcs_nonnull(queue);
  tcs_queue_clear(queue);
}

static int32_t tcs_queue_count_or_fault(TcsQueue *queue) {
  tcs_nonnull(queue);
  return tcs_queue_count(queue);
}

static void *tcs_queue_at_or_fault(TcsQueue *queue, int32_t index) {
  void *at;
  TcsFault fault;
  tcs_nonnull(queue);
  if (!tcs_queue_at(queue, index, &at, &fault))
    tcs_fault(fault);
  return at;
}

/* foreach over a Queue: faults when the queue changed since the version of its
 * items and its count were read */
static void tcs_queue_check_or_fault(TcsQueue *queue, uint32_t version,
                                     int32_t count) {
  TcsFault fault;
  if (!tcs_queue_check(queue, version, count, &fault))
    tcs_fault(fault);
}

static TcsDict *tcs_dict_new(int32_t key_kind, size_t value_size,
                             const TcsLayout *layout) {
  TcsDict *dict = tcs_gc_alloc(TCS_KIND_DICT, layout, sizeof(*dict));
  dict->key_kind = key_kind;
  dict->value_size = value_size;
  dict->frame = tcs_gc_frames;
  return dict;
}

/* Head of an external data class (the host handle follows type_id) */
typedef struct TcsHandleObject {
  uint32_t type_id;
  uint64_t host_value;
} TcsHandleObject;
#define TCS_HANDLE_VALUE(ptr)                                                  \
  (((const TcsHandleObject *)(const void *)(ptr))->host_value)

static uint32_t tcs_dict_hash(TcsDict *dict, int32_t key_i, TcsString *key_s) {
  uint32_t h = 2166136261u;
  if (dict->key_kind == 2 || dict->key_kind == 3) {
    uint64_t value = dict->key_kind == 2 ? TCS_HANDLE_VALUE(key_s)
                                         : (uint64_t)(uintptr_t)key_s;
    int i;
    for (i = 0; i < 8; i++)
      h = (h ^ (uint32_t)((value >> (8 * i)) & 0xFF)) * 16777619u;
  } else if (dict->key_kind == 1) {
    size_t i;
    for (i = 0; i < key_s->length; i++)
      h = (h ^ (unsigned char)key_s->data[i]) * 16777619u;
  } else {
    int i;
    for (i = 0; i < 4; i++)
      h = (h ^ (((uint32_t)key_i >> (8 * i)) & 0xFF)) * 16777619u;
  }
  return h;
}

static bool tcs_dict_key_equal(TcsDict *dict, TcsDictNode *node, int32_t key_i,
                               TcsString *key_s) {
  switch (dict->key_kind) {
  case 0:
    return node->key_i == key_i;
  case 1:
    return tcs_string_equal(node->key_s, key_s);
  case 2:
    return node->key_s == key_s ||
           (TCS_HANDLE_VALUE(key_s) != 0 &&
            TCS_HANDLE_VALUE(node->key_s) == TCS_HANDLE_VALUE(key_s));
  default:
    return node->key_s == key_s;
  }
}

/* The hash of key_kind 3 is the address, and a young key changes address when
   promoted at a boundary.
   On the first operation after the frame that inserted a young key, buckets
   are rebuilt with the current addresses.
   All nodes and keys of a dict that crossed a boundary are promoted, so only
   old nodes are linked together and no barrier is needed */
static void tcs_dict_refresh(TcsDict *dict) {
  size_t i;
  if (!dict->has_young || dict->frame == tcs_gc_frames)
    return;
  memset(dict->buckets, 0, dict->bucket_count * sizeof(*dict->buckets));
  for (i = 0; i < dict->order_len; i++) {
    TcsDictNode *node = dict->order[i];
    size_t bucket;
    if (node == NULL)
      continue;
    bucket = tcs_dict_hash(dict, node->key_i, node->key_s) % dict->bucket_count;
    node->next = dict->buckets[bucket];
    dict->buckets[bucket] = node;
  }
  dict->has_young = false;
  dict->frame = tcs_gc_frames;
}

static TcsDictNode *tcs_dict_find(TcsDict *dict, int32_t key_i,
                                  TcsString *key_s) {
  TcsDictNode *node;
  tcs_nonnull(dict);
  if (dict->key_kind != 0)
    tcs_nonnull(key_s);
  if (dict->bucket_count == 0)
    return NULL;
  tcs_dict_refresh(dict);
  node = dict->buckets[tcs_dict_hash(dict, key_i, key_s) % dict->bucket_count];
  for (; node != NULL; node = node->next)
    if (tcs_dict_key_equal(dict, node, key_i, key_s))
      return node;
  return NULL;
}

static void tcs_dict_grow(TcsDict *dict) {
  size_t count = dict->bucket_count == 0 ? 16 : dict->bucket_count * 2;
  TcsDictNode **buckets;
  size_t i;
  if (count > SIZE_MAX / sizeof(*buckets))
    tcs_fault(TCS_FAULT_ALLOCATION_OVERFLOW);
  buckets = tcs_alloc(count * sizeof(*buckets));
  for (i = 0; i < dict->bucket_count; i++) {
    TcsDictNode *node = dict->buckets[i];
    while (node != NULL) {
      TcsDictNode *next = node->next;
      size_t bucket = tcs_dict_hash(dict, node->key_i, node->key_s) % count;
      node->next = buckets[bucket];
      /* The next of an old node can point to a young node */
      tcs_wb(node);
      buckets[bucket] = node;
      node = next;
    }
  }
  dict->buckets = buckets;
  dict->bucket_count = count;
  tcs_wb(dict);
}

/* When order is full, compact the holes (keeping the order) and grow */
static void tcs_dict_order_grow(TcsDict *dict) {
  size_t cap = (size_t)dict->count * 2 > 8 ? (size_t)dict->count * 2 : 8;
  size_t i;
  size_t n = 0;
  TcsDictNode **order;
  if (cap > SIZE_MAX / sizeof(*order))
    tcs_fault(TCS_FAULT_ALLOCATION_OVERFLOW);
  order = tcs_alloc(cap * sizeof(*order));
  for (i = 0; i < dict->order_len; i++) {
    if (dict->order[i] == NULL)
      continue;
    dict->order[i]->order_index = n;
    order[n++] = dict->order[i];
  }
  dict->order = order;
  dict->order_len = n;
  dict->order_cap = cap;
  tcs_wb(dict);
}

/* Adds a node for a key that is not in dict and returns its value slot */
static void *tcs_dict_insert(TcsDict *dict, int32_t key_i, TcsString *key_s) {
  TcsDictNode *node;
  size_t bucket;
  if ((size_t)dict->count + 1 > dict->bucket_count * 2)
    tcs_dict_grow(dict);
  node = tcs_gc_alloc(TCS_KIND_DICT_NODE, TCS_GC_HEADER(dict)->layout,
                      sizeof(*node) + dict->value_size);
  node->key_i = key_i;
  node->key_s = key_s;
  if (dict->key_kind == 3 &&
      !(TCS_GC_HEADER(key_s)->flags & (TCS_GC_OLD | TCS_GC_STATIC))) {
    dict->has_young = true;
    dict->frame = tcs_gc_frames;
  }
  bucket = tcs_dict_hash(dict, key_i, key_s) % dict->bucket_count;
  node->next = dict->buckets[bucket];
  dict->buckets[bucket] = node;
  if (dict->order_len == dict->order_cap)
    tcs_dict_order_grow(dict);
  node->order_index = dict->order_len;
  dict->order[dict->order_len++] = node;
  dict->version++;
  dict->count++;
  tcs_wb(dict);
  return node->value;
}

/* `dict[key] = value`: the value slot of the key, added when it is missing */
static void *tcs_dict_put(TcsDict *dict, int32_t key_i, TcsString *key_s) {
  TcsDictNode *node = tcs_dict_find(dict, key_i, key_s);
  /* The caller writes to the returned value slot: an existing node is
   * registered as owner */
  if (node != NULL) {
    tcs_wb(node);
    return node->value;
  }
  return tcs_dict_insert(dict, key_i, key_s);
}

/* `dict.Add(key, value)`: the value slot of a new key. A key that is already
 * there faults (.NET throws ArgumentException) */
static void *tcs_dict_add(TcsDict *dict, int32_t key_i, TcsString *key_s) {
  if (tcs_dict_find(dict, key_i, key_s) != NULL)
    tcs_fault(TCS_FAULT_DUPLICATE_KEY);
  return tcs_dict_insert(dict, key_i, key_s);
}

static void *tcs_dict_at(TcsDict *dict, int32_t key_i, TcsString *key_s) {
  TcsDictNode *node = tcs_dict_find(dict, key_i, key_s);
  if (node == NULL)
    tcs_fault(TCS_FAULT_KEY_NOT_FOUND);
  return node->value;
}

static bool tcs_dict_contains(TcsDict *dict, int32_t key_i, TcsString *key_s) {
  return tcs_dict_find(dict, key_i, key_s) != NULL;
}

static bool tcs_dict_tryget(TcsDict *dict, int32_t key_i, TcsString *key_s,
                            void *out_value, const void *fallback) {
  TcsDictNode *node = tcs_dict_find(dict, key_i, key_s);
  memcpy(out_value, node != NULL ? node->value : fallback, dict->value_size);
  return node != NULL;
}

/* No barrier is needed for relinking: put adds young nodes at the head of the
   chain, and grow marks all nodes dirty. Behind a non-dirty old node there are
   only old nodes, so old→young references do not increase (keep this premise
   when changing put / grow) */
static bool tcs_dict_remove(TcsDict *dict, int32_t key_i, TcsString *key_s) {
  TcsDictNode **link;
  tcs_nonnull(dict);
  if (dict->key_kind != 0)
    tcs_nonnull(key_s);
  if (dict->bucket_count == 0)
    return false;
  tcs_dict_refresh(dict);
  link = &dict->buckets[tcs_dict_hash(dict, key_i, key_s) % dict->bucket_count];
  for (; *link != NULL; link = &(*link)->next) {
    if (tcs_dict_key_equal(dict, *link, key_i, key_s)) {
      dict->order[(*link)->order_index] = NULL;
      *link = (*link)->next;
      dict->count--;
      return true;
    }
  }
  return false;
}

/* Copy of a node (key and value). Detaches the foreach
   KeyValuePair captured by a closure from changes to the original Dictionary */
static TcsDictNode *tcs_dict_node_copy(TcsDict *dict, TcsDictNode *node) {
  TcsDictNode *copy =
      tcs_gc_alloc(TCS_KIND_DICT_NODE, TCS_GC_HEADER(dict)->layout,
                   sizeof(*copy) + dict->value_size);
  copy->next = NULL;
  copy->key_i = node->key_i;
  copy->key_s = node->key_s;
  memcpy(copy->value, node->value, dict->value_size);
  return copy;
}

static int32_t tcs_dict_count(TcsDict *dict) {
  tcs_nonnull(dict);
  return dict->count;
}
