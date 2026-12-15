// The worker thread of the tcs compiler (src/tcs_worker.h).
// The compiler is not reentrant and keeps its state in statics
// (src/tcs_compiler.h), so this thread is the only one that calls it. The
// other threads only post jobs to the queue and wait on their results; the
// lock is never held while the compiler runs.
#include "tcs_worker.h"
#include <SDL3/SDL.h>
#include <stdlib.h>

// tcs recurses deeply on nested code. The main thread of the tcs CLI has the
// OS default (8 MiB on Linux), and a new thread may get far less (512 KiB on
// macOS), so the worker asks for its own
#define WORKER_STACK_BYTES (16 * 1024 * 1024)

typedef enum TcsJobKind {
  TCS_JOB_SESSION, // a Sessions request (lider's Tcs.Call)
  TCS_JOB_CHECK,   // `tcs check` (lub check)
} TcsJobKind;

// A job a caller posted and waits on. It lives on the caller's stack.
typedef struct TcsJob {
  struct TcsJob *next;
  TcsJobKind kind;
  const TcsWord *words;
  int nwords;
  // The result, guarded by g.lock
  bool done;
  char *reply;
  size_t reply_len;
  int code;
} TcsJob;

static struct {
  SDL_InitState init;
  SDL_Thread *thread;
  // Guards jobs, last_job, quit, and the results of the jobs
  SDL_Mutex *lock;
  SDL_Condition *posted;   // to the worker: a job was posted, or quit is set
  SDL_Condition *finished; // to the callers: a job is done
  TcsJob *jobs, *last_job; // posted and not taken yet, in order
  bool quit;
} g;

static void run(TcsJob *job) {
  char *reply = NULL;
  size_t len = 0;
  int code = 0;
  if (job->kind == TCS_JOB_SESSION) {
    bool faulted;
    reply = tcs_compiler_session(job->words, job->nwords, &len, &faulted);
  } else {
    code = tcs_compiler_check(job->words, job->nwords);
  }
  // Once done is set, the caller may return and the job is gone
  SDL_LockMutex(g.lock);
  job->reply = reply;
  job->reply_len = len;
  job->code = code;
  job->done = true;
  SDL_BroadcastCondition(g.finished);
  SDL_UnlockMutex(g.lock);
}

static int SDLCALL worker_main(void *unused) {
  (void)unused;
  for (;;) {
    SDL_LockMutex(g.lock);
    while (!g.jobs && !g.quit)
      SDL_WaitCondition(g.posted, g.lock);
    TcsJob *jobs = g.jobs;
    g.jobs = g.last_job = NULL;
    bool quit = g.quit;
    SDL_UnlockMutex(g.lock);
    while (jobs) {
      TcsJob *next = jobs->next;
      run(jobs);
      jobs = next;
    }
    if (quit)
      return 0;
  }
}

// Starts the worker at the first job. false (logged) if it cannot run
static bool worker_ready(void) {
  if (SDL_ShouldInit(&g.init)) {
    g.lock = SDL_CreateMutex();
    g.posted = SDL_CreateCondition();
    g.finished = SDL_CreateCondition();
    if (g.lock && g.posted && g.finished) {
      SDL_PropertiesID props = SDL_CreateProperties();
      SDL_SetPointerProperty(props,
                             SDL_PROP_THREAD_CREATE_ENTRY_FUNCTION_POINTER,
                             (void *)worker_main);
      SDL_SetStringProperty(props, SDL_PROP_THREAD_CREATE_NAME_STRING,
                            "lub_tcs");
      SDL_SetNumberProperty(props, SDL_PROP_THREAD_CREATE_STACKSIZE_NUMBER,
                            WORKER_STACK_BYTES);
      g.thread = SDL_CreateThreadWithProperties(props);
      SDL_DestroyProperties(props);
    }
    if (!g.thread)
      SDL_Log("tcs: cannot start the compiler thread: %s", SDL_GetError());
    SDL_SetInitialized(&g.init, true);
  }
  return g.thread != NULL;
}

// Posts the job and waits until the worker ran it
static bool call(TcsJob *job) {
  if (!worker_ready())
    return false;
  SDL_LockMutex(g.lock);
  if (g.last_job)
    g.last_job->next = job;
  else
    g.jobs = job;
  g.last_job = job;
  SDL_SignalCondition(g.posted);
  while (!job->done)
    SDL_WaitCondition(g.finished, g.lock);
  SDL_UnlockMutex(g.lock);
  return true;
}

bool tcs_check_run(const char *const *args, int nargs) {
  TcsWord *words = (TcsWord *)SDL_malloc(sizeof(TcsWord) * (size_t)(nargs + 1));
  if (!words)
    return false;
  for (int i = 0; i < nargs; i++)
    words[i] = (TcsWord){args[i], SDL_strlen(args[i])};
  TcsJob job = {.kind = TCS_JOB_CHECK, .words = words, .nwords = nargs};
  bool ran = call(&job);
  SDL_free(words);
  return ran && job.code == 0;
}

char *tcs_session_call(const TcsWord *words, int nwords, size_t *len) {
  TcsJob job = {.kind = TCS_JOB_SESSION, .words = words, .nwords = nwords};
  if (!call(&job))
    return NULL;
  *len = job.reply_len;
  return job.reply;
}

void tcs_worker_stop(void) {
  if (!SDL_ShouldQuit(&g.init))
    return;
  if (g.thread) {
    SDL_LockMutex(g.lock);
    g.quit = true;
    SDL_SignalCondition(g.posted);
    SDL_UnlockMutex(g.lock);
    SDL_WaitThread(g.thread, NULL);
    g.thread = NULL;
  }
  SDL_DestroyCondition(g.finished);
  SDL_DestroyCondition(g.posted);
  SDL_DestroyMutex(g.lock);
  SDL_SetInitialized(&g.init, false);
}
