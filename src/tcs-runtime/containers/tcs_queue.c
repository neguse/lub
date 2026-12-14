/* Queue<T> of tcs_containers.h */
#include "tcs_containers.h"

/* When the storage is full and at least half of it is free space before head,
 * the elements move to the front instead of growing (amortized O(1)) */
TCS_CONTAINERS_API TcsFault tcs_queue_enqueue(TcsHeap *heap, TcsQueue *queue,
                                              void **at) {
  TcsList *items = &queue->items;
  if (items->length == items->capacity && queue->head != 0 &&
      queue->head >= items->length - queue->head) {
    int32_t rest = items->length - queue->head;
    memmove(items->data, tcs_list_item(items, queue->head),
            (size_t)rest * items->element_size);
    memset(tcs_list_item(items, rest), 0,
           (size_t)queue->head * items->element_size);
    items->length = rest;
    queue->head = 0;
  }
  items->version++;
  return tcs_list_add(heap, items, at);
}

TCS_CONTAINERS_API TcsFault tcs_queue_dequeue(TcsQueue *queue) {
  void *front;
  TcsFault f = tcs_queue_front(queue, &front);
  if (f != TCS_FAULT_NONE)
    return f;
  memset(front, 0, queue->items.element_size);
  queue->items.version++;
  if (++queue->head == queue->items.length) {
    queue->items.length = 0;
    queue->head = 0;
  }
  return TCS_FAULT_NONE;
}

TCS_CONTAINERS_API void tcs_queue_clear(TcsQueue *queue) {
  tcs_list_clear(&queue->items);
  queue->head = 0;
}
