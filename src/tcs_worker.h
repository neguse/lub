#pragma once
// The one thread that runs the tcs compiler of this process
// (src/tcs_compiler.h). Everything else talks to it through queues: a caller
// posts a job and, for a call, waits for its result; a watched .csproj gets
// its builds as frames that the player takes without blocking.
#include "tcs_compiler.h"
#include "vm_project.h"
#include <stdbool.h>

typedef enum TcsFrameKind {
  // The first build that passed. The module is at the project's out_tcsb, and
  // the body is empty
  TCS_FRAME_MODULE,
  // A change that cannot be migrated with a diff. The module is at out_tcsb,
  // and later diffs target a VM started from it.
  // The body is newline-terminated reason lines
  TCS_FRAME_RESTART_REQUIRED,
  // A diff for the running VM: the body is the batch for tvm_apply_batch. The
  // module after it is at out_tcsb
  TCS_FRAME_VM_BATCH,
  // A build with compile errors: out_tcsb stays as the previous build.
  // The body is newline-terminated diagnostic lines
  TCS_FRAME_BUILD_FAILED,
  // A change applied with the next VM_BATCH but worth reporting (e.g. a change
  // to an instance field initializer). The body is newline-terminated lines
  TCS_FRAME_RELOAD_NOTES,
} TcsFrameKind;

typedef struct TcsWatch TcsWatch;

// A .csproj that the worker builds again each time its inputs change
typedef struct TcsPipeline {
  TcsWatch *watch; // the worker's; NULL once stopped
} TcsPipeline;

// Hands the project to the worker, which builds it now and again on every
// change of its inputs. The worker owns the project from here, whatever this
// returns (the caller does not close it). Frames are taken with
// tcs_pipeline_next_frame.
bool tcs_vm_pipeline_start(TcsPipeline *p, VmProject *project);
// Takes the next frame of the builds, in order, without blocking. *out is
// allocated with SDL_malloc (NUL-terminated), and the caller frees it with
// SDL_free.
bool tcs_pipeline_next_frame(TcsPipeline *p, TcsFrameKind *kind, char **out,
                             size_t *out_len);
// Lets go of the project without waiting. The worker closes its session after
// the build it may be running.
void tcs_pipeline_stop(TcsPipeline *p);

// Runs `tcs check <args>` and waits for it. Diagnostics go to stderr.
// true if there are no diagnostics.
bool tcs_check_run(const char *const *args, int nargs);

// Runs one request of src/tcs/Cli/Sessions.cs and waits for its reply (what
// tcs_compiler_session returns, malloc'd). NULL if the worker cannot run.
char *tcs_session_call(const TcsWord *words, int nwords, size_t *len);

// Ends the worker before the process ends: waits for the job it is running
// (at most one build), so that nothing it writes lands after lub removed its
// state directory. Jobs posted after this are dropped.
void tcs_worker_stop(void);
