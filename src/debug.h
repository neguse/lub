#pragma once
// Sys.* for a program that runs under the VM: what tcs_vm.h and tcs_state.h
// know of it, as game_host.h asks for it. The user of the GameHost is the
// Player.
#include "game_host.h"

extern const LubDebugHooks debug_hooks;
