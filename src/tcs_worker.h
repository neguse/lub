#pragma once
// The one thread that runs the tcs compiler of this process
// (src/tcs_compiler.h). Everything else talks to it through a queue: callers
// post a job and wait for its result.
#include "tcs_compiler.h"
#include <stdbool.h>

// Runs `tcs check <args>` and waits for it. Diagnostics go to stderr.
// true if there are no diagnostics.
bool tcs_check_run(const char *const *args, int nargs);

// Runs one request of src/tcs/Cli/Sessions.cs and waits for its reply (what
// tcs_compiler_session returns, malloc'd).
char *tcs_session_call(const TcsWord *words, int nwords, size_t *len);

// Ends the worker before the process ends: waits for the job it is running,
// so that nothing it writes lands after lub removed its state directory.
// Nothing is posted after this.
void tcs_worker_stop(void);
