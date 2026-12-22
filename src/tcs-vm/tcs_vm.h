// The tcs VM: runs the module that Packer writes, under the same heap and the
// same functions as the C of `tcs c` (tcs.h).
#ifndef TCS_VM_H
#define TCS_VM_H

#include "tcs.h"

#ifdef __cplusplus
extern "C" {
#endif

// Makes a program from the bytes of a module, which are copied. NULL when they
// are damaged, or when an external is missing: then `*why` says so, to be given
// back with free. It needs no heap, so another thread can do it while the game
// runs. Heaps can share a program.
TcsProgram *tcs_vm_load(const uint8_t *bytes, size_t size,
                        const TcsExternal *externals, int32_t external_count,
                        char **why);
// When no heap uses the program any more.
void tcs_vm_unload(TcsProgram *program);

// ---- Another program for the same state. Only while no call of the host is
// under way.

// Puts the program `now` in the place of the one that the heap runs. The state
// moves as `plan` says: the bytes of Packer.PackPlan for what Planner makes of
// the two modules. Objects keep their ids and what tcs_watch_at keeps an eye
// on. False when the state can not go on: nothing has changed, and tcs_why says
// why. Afterwards the heap has no use for the old program any more, and what
// tcs_games gave for it is not good for the heap.
bool tcs_vm_reload(TcsHeap *heap, const TcsProgram *now, const uint8_t *plan,
                   size_t size);

// Puts a state in the place of the one that the heap has, which tcs_save wrote
// when the heap ran the program `was`. `plan` leads from `was` to the program
// that the heap runs now.
bool tcs_vm_load_state(TcsHeap *heap, const TcsProgram *was,
                       const uint8_t *plan, size_t plan_size,
                       const uint8_t *state, size_t state_size);

// What the writer has to know about the last of these that went well: a line
// for each thing that did not stay as it was. "" when all did.
const char *tcs_vm_notes(TcsHeap *heap);

// From any thread: the call of the host that is under way stops with this text,
// a constant, as if it had met a bug.
void tcs_vm_interrupt(TcsHeap *heap, const char *text);

#ifdef __cplusplus
}
#endif
#endif
