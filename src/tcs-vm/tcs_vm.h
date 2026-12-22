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

// From any thread: the call of the host that is under way stops with this text,
// a constant, as if it had met a bug.
void tcs_vm_interrupt(TcsHeap *heap, const char *text);

#ifdef __cplusplus
}
#endif
#endif
