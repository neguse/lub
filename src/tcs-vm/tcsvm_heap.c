/* The heap of the tcs VM: runtime/core, the C runtime that tcs2c embeds in the
   C it generates, embedded here the same way (its functions are static in this
   file). docs/tcs/object-model.md §10.2 */
#include "tcsvm.h"

#include "../tcs-runtime/containers/tcs_containers.h"
#include "../tcs-runtime/fault/tcs_fault.h"
#include "../tcs-runtime/fmt/tcs_fmt.h"
#include "../tcs-runtime/math/tcs_math.h"
#include "../tcs-runtime/model/tcs_model.h"
#include "../tcs-runtime/random/tcs_random.h"
#include "../tcs-runtime/sort/tcs_sort.h"
#include "../tcs-runtime/utf8/tcs_utf8.h"

#include "../tcs-runtime/core/tcs_prelude.h"

#include "../tcs-runtime/core/tcs_core.c"

#include "../tcs-runtime/core/tcs_gc.c"

#include "../tcs-runtime/core/tcs_collections.c"

#include "../tcs-runtime/core/tcs_types.c"

#include "../tcs-runtime/core/tcs_strings.c"

#include "../tcs-runtime/core/tcs_lib.c"

#include "../tcs-runtime/core/tcs_vmheap.c"

/* A program of the VM has no statics of generated C */
static void tcs_gc_mark_statics(void) {}
static void tcs_gc_forward_statics(void) {}
static void tcs_vmh_visit_statics(TvmSlotFn fn) { (void)fn; }

/* tcsvm_gc.c: the VM collects at its allocation points too */
void tvm_heap_is_own(TvmVm *vm);

void tvm_use_core_heap(TvmVm *vm) {
  tcs_vmh_use_own(vm);
  tvm_heap_is_own(vm);
}
