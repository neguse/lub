#include "vm_args.h"
#include <SDL3/SDL.h>

// Every option of the player. An option with a value names what it takes in
// the error for a missing one. An option with a value given twice is an error,
// since one of the two values would be dropped without a word, unless the
// option collects its values (many).
static const struct {
  const char *name;
  const char *value; // NULL for an option without a value
  bool many;
} k_options[VM_ARG_COUNT] = {
    [VM_ARG_ENTRY] = {"--entry", "CLASS"},
    [VM_ARG_BACKEND] = {"--backend", "<backend>[:<device>]"},
    [VM_ARG_EXTENSION] = {"--extension", "LIB", true},
    [VM_ARG_CAPTURE] = {"--capture", "PNG"},
    [VM_ARG_CAPTURE_FRAME] = {"--capture-frame", "N"},
    [VM_ARG_FIXED_DT] = {"--fixed-dt", "S"},
    [VM_ARG_OUT] = {"-o", "DIR"},
    [VM_ARG_DIGEST] = {"--digest"},
    [VM_ARG_READBACK_FIXED_LATENCY] = {"--readback-fixed-latency"},
    [VM_ARG_HEADLESS] = {"--headless"},
    [VM_ARG_CONTROL] = {"--control"},
};

VmArg vm_arg_next(VmArgs *args, const char **value) {
  if (args->next >= args->argc)
    return VM_ARG_END;
  const char *arg = args->argv[args->next++];
  *value = arg;
  if (arg[0] != '-')
    return VM_ARG_POSITIONAL;
  for (int a = VM_ARG_POSITIONAL + 1; a < VM_ARG_COUNT; a++) {
    if (SDL_strcmp(arg, k_options[a].name) != 0)
      continue;
    if (!k_options[a].value)
      return (VmArg)a;
    // An empty value, or one that starts with '-', is missing too: a script
    // whose variable B was never set passes `--backend "$B"` as an empty
    // value, and `--backend $B --headless` as `--backend --headless`. Taking
    // the next option for the value would fail later with an error that does
    // not name this option. No value lub takes starts with '-': a number is
    // never negative, and a path that does is written ./-x
    if (args->next >= args->argc || !args->argv[args->next][0] ||
        args->argv[args->next][0] == '-') {
      SDL_snprintf(args->error, sizeof(args->error), "%s needs %s", arg,
                   k_options[a].value);
      return VM_ARG_BAD;
    }
    if (!k_options[a].many && (args->seen & (1u << a))) {
      SDL_snprintf(args->error, sizeof(args->error), "%s is given twice", arg);
      return VM_ARG_BAD;
    }
    args->seen |= 1u << a;
    *value = args->argv[args->next++];
    return (VmArg)a;
  }
  SDL_snprintf(args->error, sizeof(args->error), "unknown argument %s", arg);
  return VM_ARG_BAD;
}
