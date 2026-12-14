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
/* A young object moves when it is promoted at the next frame boundary */
static bool tcs_heap_moves(TcsHeap *heap, const void *object) {
  (void)heap;
  return !(TCS_GC_HEADER(object)->flags & (TCS_GC_OLD | TCS_GC_STATIC));
}
static uint32_t tcs_heap_epoch(TcsHeap *heap) {
  (void)heap;
  return (uint32_t)tcs_gc_frames;
}
static TcsHeap tcs_heap = {tcs_heap_storage, tcs_heap_moves, tcs_heap_epoch};

static TcsList *tcs_list_new(size_t element_size, const TcsLayout *layout) {
  TcsList *list = tcs_gc_alloc(TCS_KIND_LIST, layout, sizeof(*list));
  tcs_list_init(list, (uint32_t)element_size);
  return list;
}

/* Sets the length; new elements are zero. The list may hold new storage */
static void tcs_list_resize_or_fault(TcsList *list, int32_t length) {
  TcsFault fault;
  if ((fault = tcs_list_resize(&tcs_heap, list, length)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  tcs_wb(list);
}

/* `list.Add(value)`. size is the size of an element, given as a constant so
 * that the copy is a store; refs: the elements hold references */
static inline void tcs_list_add_or_fault(TcsList *list, const void *value,
                                         size_t size, bool refs) {
  int32_t capacity;
  void *at;
  TcsFault fault;
  tcs_nonnull(list);
  capacity = list->capacity;
  if ((fault = tcs_list_add(&tcs_heap, list, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  memcpy(at, value, size);
  /* The list holds new storage, or a new reference */
  if (refs || list->capacity != capacity)
    tcs_wb(list);
}

static void *tcs_list_at_or_fault(TcsList *list, int32_t index) {
  void *at;
  TcsFault fault;
  tcs_nonnull(list);
  if ((fault = tcs_list_at(list, index, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  return at;
}

static void *tcs_list_set_at_or_fault(TcsList *list, int32_t index) {
  void *at;
  TcsFault fault;
  tcs_nonnull(list);
  if ((fault = tcs_list_set_at(list, index, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  return at;
}

/* foreach over a List: faults when the list changed since version and length
 * were read */
static void tcs_list_check_or_fault(TcsList *list, uint32_t version,
                                    int32_t length) {
  TcsFault fault;
  if ((fault = tcs_list_check(list, version, length)) != TCS_FAULT_NONE)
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
  if ((fault = tcs_list_remove_at(list, index)) != TCS_FAULT_NONE)
    tcs_fault(fault);
}

static void tcs_list_insert_or_fault(TcsList *list, int32_t index,
                                     const void *value, size_t size) {
  void *at;
  TcsFault fault;
  tcs_nonnull(list);
  if ((fault = tcs_list_insert(&tcs_heap, list, index, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  memcpy(at, value, size);
  tcs_wb(list);
}

static TcsList *tcs_list_get_range_or_fault(TcsList *list, int32_t index,
                                            int32_t count) {
  TcsList *range;
  TcsFault fault;
  tcs_nonnull(list);
  range = tcs_list_new(list->element_size, TCS_GC_HEADER(list)->layout);
  if ((fault = tcs_list_get_range(&tcs_heap, list, index, count, range)) !=
      TCS_FAULT_NONE)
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
                                       size_t size, bool refs) {
  int32_t capacity;
  void *at;
  TcsFault fault;
  tcs_nonnull(queue);
  capacity = queue->items.capacity;
  if ((fault = tcs_queue_enqueue(&tcs_heap, queue, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  memcpy(at, value, size);
  /* The queue holds new storage, or a new reference */
  if (refs || queue->items.capacity != capacity)
    tcs_wb(queue);
}

static void *tcs_queue_front_or_fault(TcsQueue *queue) {
  void *at;
  TcsFault fault;
  tcs_nonnull(queue);
  if ((fault = tcs_queue_front(queue, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  return at;
}

static void tcs_queue_dequeue_or_fault(TcsQueue *queue) {
  TcsFault fault;
  tcs_nonnull(queue);
  if ((fault = tcs_queue_dequeue(queue)) != TCS_FAULT_NONE)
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
  if ((fault = tcs_queue_at(queue, index, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  return at;
}

/* foreach over a Queue: faults when the queue changed since the version of its
 * items and its count were read */
static void tcs_queue_check_or_fault(TcsQueue *queue, uint32_t version,
                                     int32_t count) {
  TcsFault fault;
  if ((fault = tcs_queue_check(queue, version, count)) != TCS_FAULT_NONE)
    tcs_fault(fault);
}

/* A Dictionary of the generated C. The GC walks the key (when it is a
 * reference) and the value (layout) of each live entry */
static TcsDict *tcs_dict_new(int32_t key_kind, size_t value_size,
                             const TcsLayout *layout) {
  TcsDict *dict = tcs_gc_alloc(TCS_KIND_DICT, layout, sizeof(*dict));
  tcs_dict_init(dict, (uint8_t)key_kind, (uint32_t)value_size, false);
  return dict;
}

/* A HashSet: a TcsDict with no value */
static TcsDict *tcs_hashset_new(int32_t key_kind) {
  TcsDict *set = tcs_gc_alloc(TCS_KIND_DICT, NULL, sizeof(*set));
  tcs_dict_init(set, (uint8_t)key_kind, 0, true);
  return set;
}

/* The key of an int-like key (an int, an enum, a char, a bool) and of a
 * reference */
static TcsKey tcs_key_i(int32_t value) {
  TcsKey key;
  key.p = NULL;
  key.i = value;
  return key;
}

static TcsKey tcs_key_p(const void *value) {
  TcsKey key;
  key.p = (void *)value;
  return key;
}

/* `dict[key] = value`: the place of the value, which the caller writes. The
 * dictionary may hold new storage, a new key or the value to come */
static void *tcs_dict_put_or_fault(TcsDict *dict, TcsKey key) {
  int32_t at;
  bool added;
  TcsFault fault;
  tcs_nonnull(dict);
  if ((fault = tcs_dict_put(&tcs_heap, dict, key, &at, &added)) !=
      TCS_FAULT_NONE)
    tcs_fault(fault);
  tcs_wb(dict);
  return tcs_dict_value(dict, at);
}

/* `dict.Add(key, value)`: the place of the value, which the caller writes */
static void *tcs_dict_add_or_fault(TcsDict *dict, TcsKey key) {
  int32_t at;
  TcsFault fault;
  tcs_nonnull(dict);
  if ((fault = tcs_dict_add(&tcs_heap, dict, key, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  tcs_wb(dict);
  return tcs_dict_value(dict, at);
}

static void *tcs_dict_at_or_fault(TcsDict *dict, TcsKey key) {
  int32_t at;
  TcsFault fault;
  tcs_nonnull(dict);
  if ((fault = tcs_dict_at(&tcs_heap, dict, key, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  return tcs_dict_value(dict, at);
}

static bool tcs_dict_contains_or_fault(TcsDict *dict, TcsKey key) {
  int32_t at;
  TcsFault fault;
  tcs_nonnull(dict);
  if ((fault = tcs_dict_find(&tcs_heap, dict, key, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  return at >= 0;
}

/* `dict.TryGetValue(key, out value)`: a missing key gives fallback */
static bool tcs_dict_tryget_or_fault(TcsDict *dict, TcsKey key, void *out_value,
                                     const void *fallback) {
  int32_t at;
  TcsFault fault;
  tcs_nonnull(dict);
  if ((fault = tcs_dict_find(&tcs_heap, dict, key, &at)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  memcpy(out_value, at >= 0 ? tcs_dict_value(dict, at) : fallback,
         dict->value_size);
  return at >= 0;
}

static bool tcs_dict_remove_or_fault(TcsDict *dict, TcsKey key) {
  bool removed;
  TcsFault fault;
  tcs_nonnull(dict);
  if ((fault = tcs_dict_remove(&tcs_heap, dict, key, &removed)) !=
      TCS_FAULT_NONE)
    tcs_fault(fault);
  return removed;
}

static void tcs_dict_clear_or_fault(TcsDict *dict) {
  tcs_nonnull(dict);
  tcs_dict_clear(dict);
}

static int32_t tcs_dict_count_or_fault(TcsDict *dict) {
  tcs_nonnull(dict);
  return dict->count;
}

/* foreach over a Dictionary: faults when a key was added or the dictionary
 * cleared since version was read */
static void tcs_dict_check_or_fault(TcsDict *dict, uint32_t version) {
  TcsFault fault;
  if ((fault = tcs_dict_check(dict, version)) != TCS_FAULT_NONE)
    tcs_fault(fault);
}

/* A KeyValuePair of a foreach that a closure captures: its entry alone, so
 * that later changes to the Dictionary do not reach it */
static TcsDict *tcs_dict_entry_copy_or_fault(TcsDict *dict, int32_t index) {
  TcsDict *copy =
      tcs_gc_alloc(TCS_KIND_DICT, TCS_GC_HEADER(dict)->layout, sizeof(*copy));
  TcsFault fault;
  if ((fault = tcs_dict_copy_entry(&tcs_heap, dict, index, copy)) !=
      TCS_FAULT_NONE)
    tcs_fault(fault);
  return copy;
}

/* `dict.Keys` and the elements of a HashSet: a List of elements of
 * element_size bytes (layout) */
static TcsList *tcs_dict_keys_or_fault(TcsDict *dict, size_t element_size,
                                       const TcsLayout *layout) {
  TcsList *keys;
  TcsFault fault;
  tcs_nonnull(dict);
  keys = tcs_list_new(element_size, layout);
  if ((fault = tcs_dict_keys(&tcs_heap, dict, keys)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  return keys;
}

static TcsList *tcs_dict_values_or_fault(TcsDict *dict) {
  TcsList *values;
  TcsFault fault;
  tcs_nonnull(dict);
  values = tcs_list_new(dict->value_size, TCS_GC_HEADER(dict)->layout);
  if ((fault = tcs_dict_values(&tcs_heap, dict, values)) != TCS_FAULT_NONE)
    tcs_fault(fault);
  return values;
}

/* `set.Add(item)`: whether the item was added */
static bool tcs_hashset_add_or_fault(TcsDict *set, TcsKey key) {
  int32_t at;
  bool added;
  TcsFault fault;
  tcs_nonnull(set);
  if ((fault = tcs_dict_put(&tcs_heap, set, key, &at, &added)) !=
      TCS_FAULT_NONE)
    tcs_fault(fault);
  tcs_wb(set);
  return added;
}
