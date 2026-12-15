#pragma once
// The tcs compiler of this process: src/tcs converted to C by `tcs c --lib`
// (the build runs src/tcs/to-c.sh) and linked in, with the library shipped
// with tcs (src/tcs/shipped.txt) embedded.
// Its state is the static data of the one translation unit that includes the
// generated C, and it is not reentrant, so exactly one thread calls these
// functions: the worker of src/tcs_build.c, or on the web, where there are no
// threads, the main thread.
// A fault inside the compiler does not end the process: the request that
// faulted fails, and the compiler takes the next one.
#include <stdbool.h>
#include <stddef.h>

#ifdef __cplusplus
extern "C" {
#endif

// One word of a request (not NUL-terminated; a source text may hold any byte)
typedef struct TcsWord {
  const char *data;
  size_t len;
} TcsWord;

// Runs one request of src/tcs/Cli/Sessions.cs (open, update, close; the
// sessions stay open between calls) and returns its reply lines.
// The reply is malloc'd and NUL-terminated; *len does not count the NUL.
// When tcs faulted, the reply is an error and *faulted is set: the session of
// the request is in an unknown state, so its owner opens it again.
char *tcs_compiler_session(const TcsWord *words, int nwords, size_t *len,
                           bool *faulted);

// Runs `tcs check <args>` and returns its exit code (0: no diagnostics).
// The diagnostics go to stderr.
int tcs_compiler_check(const TcsWord *args, int nargs);

#ifdef __cplusplus
}
#endif
