#pragma once
// tcs in this process: the C that `tcs c` made of src/tcs, a program behind
// tcs.h like any other. A Compiler is one run of it, and has one program that
// is being edited. Two versions of a game are two compilers.
//
// It touches no file and no window, and one thread at a time may use it. What a
// build leaves behind goes away on a thread of its own, so nobody waits for it.
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

typedef struct Compiler Compiler;

// A source file as it is now. `text` NULL: it is not there any more.
typedef struct SourceText {
  const char *path;
  const char *text;
  size_t size;
  bool is_library; // the standard library, the engine, an extension
} SourceText;

// Something that the writer has to change. Line and column count from 1, and a
// column is a character; 0 and 0 when it is about the file as a whole. The path
// is "" when it is about none.
typedef struct BuildError {
  const char *path;
  int32_t line, column;
  const char *text;
} BuildError;

typedef struct Build {
  // What brings a VM up to date that has taken the bytes of all builds of this
  // compiler before (tcs_vm.h). NULL when there are errors.
  const uint8_t *bytes;
  size_t size;
  const BuildError *errors;
  int32_t error_count;
} Build;

// `forms`: what it writes the functions for the GPU in, by the names that tcs
// has for its --gpu, NULL behind the last. It has to stay. NULL: as tcs does
// without being told.
Compiler *compiler_new(const char *const *forms);
void compiler_free(Compiler *compiler);

// The next build is given every file, not only those that changed: nothing was
// built yet, or tcs stopped for a bug of its own.
bool compiler_is_new(const Compiler *compiler);

// Builds the program with what changed since the last build. The answer is good
// until the next one.
Build compiler_build(Compiler *compiler, const SourceText *changed,
                     int32_t count);

// The text of a file with its white space as `tcs format` has it. NULL bytes
// without errors: the text stays as it is. It asks nothing of a program that
// was built, and what builds one is better not kept waiting: format with a
// compiler of its own.
Build compiler_format(Compiler *compiler, const SourceText *file);
