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

// A name that can stand at a place of the program (compiler_names).
typedef struct NameText {
  const char *name;       // as it is written there: Speed, Kind.Bat, radius:
  const char *kind;       // a word for people: field, method, record struct
  const char *parameters; // of a method: (Vec3 at, float r = 1), of a type: <T>
  const char *then; // what always stands behind it there: the ( of a method
  const char *type; // of the value, or of what the method gives
  const char *doc;  // its /// lines
  bool fits;        // whether it is of the type that the place asks for
  // Where it is declared, as in BuildError. "" for what the language has
  const char *path;
  int32_t line, column;
} NameText;

// The call whose ( ) a place is in
typedef struct CallText {
  const char *name;              // of the method, or `new Vec3`
  const char *const *parameters; // each as it is written: float r = 1
  int32_t parameter_count;
  int32_t at;      // the one that is written there, from 0. -1: none is left
  const char *doc; // its /// lines
  int32_t others;  // methods of the same name
} CallText;

typedef struct NameTexts {
  const NameText *names; // the likely ones first
  int32_t count;
  bool only_names;      // no number, text or truth can be written there
  const CallText *call; // NULL: it is in none
  // Why there are none, where somebody could expect some, or a bug of tcs
  const BuildError *errors;
  int32_t error_count;
} NameTexts;

// `forms`: what it writes the functions for the GPU in, by the names that tcs
// has for its --gpu, NULL behind the last. It has to stay. NULL: as tcs does
// without being told.
Compiler *compiler_new(const char *const *forms);
void compiler_free(Compiler *compiler);

// The next question is given every file, not only those that changed: there was
// none yet, or tcs stopped for a bug of its own.
bool compiler_is_new(const Compiler *compiler);

// Builds the program with what changed since the last build. The answer is good
// until the next one.
Build compiler_build(Compiler *compiler, const SourceText *changed,
                     int32_t count);

// Which names can stand where one begins, at a line and a column of a file, in
// the program with what changed since the last question. The files say what
// stands in the editor, so ask with a compiler of its own: the one that builds
// has the files that are saved. The answer is good until the next one.
NameTexts compiler_names(Compiler *compiler, const char *path, int32_t line,
                         int32_t column, const SourceText *changed,
                         int32_t count);

// The text of a file with its white space as `tcs format` has it. NULL bytes
// without errors: the text stays as it is. It asks nothing of a program that
// was built, and what builds one is better not kept waiting: format with a
// compiler of its own.
Build compiler_format(Compiler *compiler, const SourceText *file);
