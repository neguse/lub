// The lider player: lub's tcs VM player (library) with lider's native
// extension (jamo) and lub's tcs compiler (src/tcs_extension.c
// of lub) linked statically. Native and web (emscripten) are both built from
// the same main (native/CMakeLists.txt). Arguments and behavior are the same
// as lub's lub_vm (lider_player Game.csproj).
#include <lub/lub_vm_main.h>

// native/jamo/vm_jamo.c (CMake renames the entry point), and lub's
// src/tcs_extension.c
bool lub_vm_extension_jamo(const LubVmExtensionApi *api, TvmVm *vm);
bool lub_vm_extension_tcs(const LubVmExtensionApi *api, TvmVm *vm);

static const LubVmExtensionFn extensions[] = {lub_vm_extension_jamo,
                                              lub_vm_extension_tcs};
static const LubVmConfig config = {extensions, 2};

LUB_VM_MAIN(&config)
