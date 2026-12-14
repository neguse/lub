/* List<T> of tcs_containers.h */
#include "tcs_containers.h"

TCS_CONTAINERS_API bool tcs_list_reserve(TcsHeap *heap, TcsList *list,
                                         int32_t capacity, TcsFault *fault) {
  void *grown;
  if (capacity <= list->capacity)
    return true;
  if (list->element_size != 0 &&
      (size_t)capacity > SIZE_MAX / list->element_size) {
    *fault = TCS_FAULT_ALLOCATION_OVERFLOW;
    return false;
  }
  grown = heap->storage(heap, (size_t)capacity * list->element_size);
  if (grown == NULL) {
    *fault = TCS_FAULT_ALLOCATION;
    return false;
  }
  if (list->length != 0)
    memcpy(grown, list->data, (size_t)list->length * list->element_size);
  list->data = grown;
  list->capacity = capacity;
  return true;
}

TCS_CONTAINERS_API bool tcs_list_grow(TcsHeap *heap, TcsList *list,
                                      TcsFault *fault) {
  int32_t capacity = list->capacity;
  if (capacity == INT32_MAX) {
    *fault = TCS_FAULT_LIST_LENGTH_OVERFLOW;
    return false;
  }
  capacity = capacity == 0              ? 4
             : capacity > INT32_MAX / 2 ? INT32_MAX
                                        : capacity * 2;
  return tcs_list_reserve(heap, list, capacity, fault);
}

TCS_CONTAINERS_API bool tcs_list_insert(TcsHeap *heap, TcsList *list,
                                        int32_t index, void **at,
                                        TcsFault *fault) {
  unsigned char *place;
  void *end;
  if (index < 0 || index > list->length) {
    *fault = TCS_FAULT_BOUNDS;
    return false;
  }
  if (!tcs_list_add(heap, list, &end, fault))
    return false;
  place = tcs_list_item(list, index);
  memmove(place + list->element_size, place,
          (size_t)(list->length - 1 - index) * list->element_size);
  memset(place, 0, list->element_size);
  *at = place;
  return true;
}

/* The elements after the end are zero, so that a collection finds no stale
 * reference in the storage */
TCS_CONTAINERS_API bool tcs_list_remove_at(TcsList *list, int32_t index,
                                           TcsFault *fault) {
  unsigned char *place;
  if ((uint32_t)index >= (uint32_t)list->length) {
    *fault = TCS_FAULT_BOUNDS;
    return false;
  }
  place = tcs_list_item(list, index);
  memmove(place, place + list->element_size,
          (size_t)(list->length - index - 1) * list->element_size);
  list->length--;
  list->version++;
  memset(tcs_list_item(list, list->length), 0, list->element_size);
  return true;
}

TCS_CONTAINERS_API void tcs_list_clear(TcsList *list) {
  if (list->length != 0)
    memset(list->data, 0, (size_t)list->length * list->element_size);
  list->length = 0;
  list->version++;
}

TCS_CONTAINERS_API void tcs_list_truncate(TcsList *list, int32_t length) {
  if (length >= list->length)
    return;
  memset(tcs_list_item(list, length), 0,
         (size_t)(list->length - length) * list->element_size);
  list->length = length;
  list->version++;
}

TCS_CONTAINERS_API bool tcs_list_resize(TcsHeap *heap, TcsList *list,
                                        int32_t length, TcsFault *fault) {
  if (length < 0) {
    *fault = TCS_FAULT_BOUNDS;
    return false;
  }
  if (length < list->length) {
    tcs_list_truncate(list, length);
    return true;
  }
  if (!tcs_list_reserve(heap, list, length, fault))
    return false;
  list->length = length;
  return true;
}

TCS_CONTAINERS_API bool tcs_list_relayout(TcsHeap *heap, TcsList *list,
                                          uint32_t element_size, TcsMoveFn move,
                                          void *ctx, TcsFault *fault) {
  unsigned char *data = NULL;
  int32_t at;
  if (list->capacity != 0) {
    if (element_size != 0 && (size_t)list->capacity > SIZE_MAX / element_size) {
      *fault = TCS_FAULT_ALLOCATION_OVERFLOW;
      return false;
    }
    data = heap->storage(heap, (size_t)list->capacity * element_size);
    if (data == NULL) {
      *fault = TCS_FAULT_ALLOCATION;
      return false;
    }
  }
  for (at = 0; at < list->length; at++)
    move(ctx, tcs_list_item(list, at), data + (size_t)at * element_size);
  list->data = data;
  list->element_size = element_size;
  return true;
}

TCS_CONTAINERS_API bool tcs_list_get_range(TcsHeap *heap, const TcsList *list,
                                           int32_t index, int32_t count,
                                           TcsList *to, TcsFault *fault) {
  if (index < 0 || count < 0 || index > list->length ||
      count > list->length - index) {
    *fault = TCS_FAULT_LIST_RANGE;
    return false;
  }
  if (!tcs_list_reserve(heap, to, count, fault))
    return false;
  if (count != 0)
    memcpy(to->data, tcs_list_item(list, index),
           (size_t)count * list->element_size);
  to->length = count;
  return true;
}

TCS_CONTAINERS_API bool tcs_list_sort(TcsList *list, int32_t start,
                                      void *scratch, TcsSortCompare compare,
                                      void *ctx, TcsFault *fault) {
  list->version++;
  if (list->length - start < 2)
    return true;
  /* An inconsistent comparison made the scan leave the range. .NET throws
   * there (IndexOutOfRangeException) */
  if (tcs_sort(tcs_list_item(list, start), (size_t)(list->length - start),
               list->element_size, scratch, compare,
               ctx) == TCS_SORT_INCONSISTENT) {
    *fault = TCS_FAULT_SORT_COMPARER;
    return false;
  }
  return true;
}
