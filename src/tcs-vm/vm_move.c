// Puts another program under the same state.
#include "vm.h"

#include <stdlib.h>

static bool refuse(TcsHeap *heap) {
  tcs_because(heap, "this VM can not put another program under a state");
  return false;
}

TcsProgram *tcs_vm_patch(const TcsProgram *was, const uint8_t *bytes,
                         size_t size, char **why) {
  (void)was, (void)bytes, (void)size;
  static const char text[] = "this VM can not read a second patch";
  if (why) {
    *why = malloc(sizeof text);
    if (*why)
      memcpy(*why, text, sizeof text);
  }
  return NULL;
}

bool tcs_vm_reload(TcsHeap *heap, const TcsProgram *now) {
  (void)now;
  return refuse(heap);
}

bool tcs_vm_load_state(TcsHeap *heap, const TcsProgram *was,
                       const uint8_t *state, size_t size) {
  (void)was, (void)state, (void)size;
  return refuse(heap);
}

const char *tcs_vm_notes(TcsHeap *heap) {
  const char *notes = vm_of(heap)->notes;
  return notes ? notes : "";
}
