#pragma once
// The command line of the tcs VM player (src/vm_args.c). The player
// (vm_player.c parse_args) and the lub launcher (main.c, which looks for the
// entry before the player starts) both read it with vm_arg_next, so the
// launcher never takes the value of an option for the entry.
#include <stdbool.h>

typedef enum VmArg {
  VM_ARG_END,        // no arguments left
  VM_ARG_BAD,        // VmArgs.error says why
  VM_ARG_POSITIONAL, // not an option: the entry, or the os of lub export
  VM_ARG_ENTRY,
  VM_ARG_BACKEND,
  VM_ARG_EXTENSION,
  VM_ARG_CAPTURE,
  VM_ARG_CAPTURE_FRAME,
  VM_ARG_FIXED_DT,
  VM_ARG_OUT, // -o of lub export
  VM_ARG_DIGEST,
  VM_ARG_READBACK_FIXED_LATENCY,
  VM_ARG_HEADLESS,
  VM_ARG_CONTROL,
  VM_ARG_COUNT
} VmArg;

typedef struct VmArgs {
  int argc;
  char **argv;
  int next;      // index in argv of the next argument to read
  unsigned seen; // bit (1 << VmArg) of each option with a value read so far
  char error[128];
} VmArgs;

// Reads the argument at args->next, and the value of an option that takes
// one. *value is that value, or the positional argument itself, which is
// argv[args->next - 1].
VmArg vm_arg_next(VmArgs *args, const char **value);
