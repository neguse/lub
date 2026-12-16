// The worker thread of the tcs compiler (src/tcs_worker.h).
// The compiler is not reentrant and keeps its state in statics
// (src/tcs_compiler.h), so this thread is the only one that calls it. The
// other threads post jobs to a queue, wait on the results of their calls, and
// take the frames of their watches. The lock is never held while the compiler
// runs or while a file is read.
// A watch is a .csproj the worker builds again on every change: every
// POLL_MS it lists the inputs (vm_project_scan), compares each file's version
// and size (src/files.h) with what its session was given, reads the files that
// changed, and sends them in one Sessions update (src/tcs/Cli/Sessions.cs).
#include "tcs_worker.h"
#include "files.h"
#include <SDL3/SDL.h>
#include <stdlib.h>

#define POLL_MS 100
// A save is often two writes (truncate, then the text), and a build that reads
// between them compiles an empty or half-written file. So a change is built
// only once the inputs look the same on two polls this far apart
#define SETTLE_MS 20
// The state between the two writes is an empty file, and a writer that the OS
// holds there leaves it for longer. A changed file that is empty waits this
// long: one that was really emptied builds that much later, and nothing else
// is lost
#define SETTLE_EMPTY_MS 300

// tcs recurses deeply on nested code. The main thread of the tcs CLI has the
// OS default (8 MiB on Linux), and a new thread may get far less (512 KiB on
// macOS), so the worker asks for its own
#define WORKER_STACK_BYTES (16 * 1024 * 1024)

// A listed input of a watch, as it was at the last build
typedef struct TcsInput {
  char *path;
  int64_t version; // FileStat.version
  uint64_t size;
  // Its session has its text. A file that could not be read is left out until
  // it changes again
  bool given;
} TcsInput;

typedef struct TcsFrame {
  struct TcsFrame *next;
  TcsFrameKind kind;
  char *body;
  size_t len;
} TcsFrame;

typedef enum TcsSessionState {
  TCS_SESSION_NEW,     // not opened yet: the first build opens it
  TCS_SESSION_OPEN,    // holds the inputs: a change is sent as an update
  TCS_SESSION_FAULTED, // tcs faulted in it: the next change opens it again
} TcsSessionState;

struct TcsWatch {
  // The worker's: only the worker thread touches these
  TcsWatch *next;
  VmProject project;
  char name[32];   // of its Sessions session
  char batch[700]; // where Sessions writes the batch of a diff
  TcsInput *inputs;
  int ninputs;
  // The inputs as the last poll found them, when they differed from the last
  // build: the change is built when the next poll finds them the same
  TcsInput *seen;
  int nseen;
  Uint64 seen_at; // SDL_GetTicks when seen was found
  TcsSessionState session;
  bool built; // a build passed (TCS_FRAME_MODULE was sent)
  // Guarded by g.lock: the frames the player has not taken
  TcsFrame *frames, *last_frame;
};

typedef enum TcsJobKind {
  TCS_JOB_WATCH,   // start building a .csproj (the player)
  TCS_JOB_UNWATCH, // stop it (the player)
  TCS_JOB_SESSION, // a Sessions request (lider's Tcs.Call)
  TCS_JOB_CHECK,   // `tcs check` (lub check)
} TcsJobKind;

// WATCH and UNWATCH are allocated and freed by the worker. SESSION and CHECK
// live on the stack of the caller, which waits for done.
typedef struct TcsJob {
  struct TcsJob *next;
  TcsJobKind kind;
  TcsWatch *watch;
  const TcsWord *words;
  int nwords;
  // The result of a call, guarded by g.lock
  bool done;
  char *reply;
  size_t reply_len;
  int code;
} TcsJob;

static struct {
  SDL_InitState init;
  SDL_Thread *thread; // NULL before the first job and after tcs_worker_stop
  // Guards jobs, last_job, quit, the results of the jobs and the frames of the
  // watches
  SDL_Mutex *lock;
  SDL_Condition *posted;   // to the worker: a job was posted, or quit is set
  SDL_Condition *finished; // to the callers: a call is done
  TcsJob *jobs, *last_job; // posted and not taken yet, in order
  bool quit;
} g;

// The worker's list of watches
static TcsWatch *watches;

// ---- Text and requests ----

typedef struct Text {
  char *p;
  size_t len, cap;
} Text;

static bool text_add(Text *t, const char *data, size_t len) {
  if (len >= SIZE_MAX / 2 - t->len)
    return false;
  if (t->len + len + 1 > t->cap) {
    size_t cap = t->cap ? t->cap * 2 : 256;
    while (cap < t->len + len + 1)
      cap *= 2;
    char *grown = (char *)SDL_realloc(t->p, cap);
    if (!grown)
      return false;
    t->p = grown;
    t->cap = cap;
  }
  SDL_memcpy(t->p + t->len, data, len);
  t->len += len;
  t->p[t->len] = '\0';
  return true;
}

// The words of a request, and the texts they point into that it owns
typedef struct Request {
  TcsWord *words;
  int n, cap;
  char **owned;
  int nowned, owned_cap;
  bool failed; // out of memory: the request is not sent
} Request;

static void request_word(Request *r, const char *data, size_t len) {
  if (r->n == r->cap) {
    int cap = r->cap ? r->cap * 2 : 64;
    TcsWord *grown =
        (TcsWord *)SDL_realloc(r->words, sizeof(TcsWord) * (size_t)cap);
    if (!grown) {
      r->failed = true;
      return;
    }
    r->words = grown;
    r->cap = cap;
  }
  r->words[r->n++] = (TcsWord){data, len};
}

static void request_str(Request *r, const char *s) {
  request_word(r, s, SDL_strlen(s));
}

// A word the request owns (freed with it). NULL is a failure
static void request_take(Request *r, char *data, size_t len) {
  if (!data) {
    r->failed = true;
    return;
  }
  if (r->nowned == r->owned_cap) {
    int cap = r->owned_cap ? r->owned_cap * 2 : 64;
    char **grown = (char **)SDL_realloc(r->owned, sizeof(char *) * (size_t)cap);
    if (!grown) {
      SDL_free(data);
      r->failed = true;
      return;
    }
    r->owned = grown;
    r->owned_cap = cap;
  }
  r->owned[r->nowned++] = data;
  request_word(r, data, len);
}

static void request_count(Request *r, int count) {
  char *s = NULL;
  int len = SDL_asprintf(&s, "%d", count);
  request_take(r, s, len < 0 ? 0 : (size_t)len);
}

static void request_free(Request *r) {
  for (int i = 0; i < r->nowned; i++)
    SDL_free(r->owned[i]);
  SDL_free(r->owned);
  SDL_free(r->words);
}

// ---- Watches (worker thread) ----

// The text of a source as tcs reads a file (a UTF-8 BOM is dropped), through
// the file layer (inputs are absolute, or under a mount). NULL if it cannot be
// read
static char *read_source(const char *path, size_t *len, FileError *err) {
  char *text = files_read(NULL, path, len, err);
  if (text && *len >= 3 && SDL_memcmp(text, "\xEF\xBB\xBF", 3) == 0) {
    *len -= 3;
    SDL_memmove(text, text + 3, *len + 1);
  }
  return text;
}

static void push_frame(TcsWatch *w, TcsFrameKind kind, const char *body,
                       size_t len) {
  TcsFrame *f = (TcsFrame *)SDL_malloc(sizeof(TcsFrame));
  char *copy = (char *)SDL_malloc(len + 1);
  if (!f || !copy) {
    SDL_free(f);
    SDL_free(copy);
    SDL_Log("tcs: a build of %s was dropped: out of memory", w->project.entry);
    return;
  }
  if (len)
    SDL_memcpy(copy, body, len);
  copy[len] = '\0';
  *f = (TcsFrame){NULL, kind, copy, len};
  SDL_LockMutex(g.lock);
  if (w->last_frame)
    w->last_frame->next = f;
  else
    w->frames = f;
  w->last_frame = f;
  SDL_UnlockMutex(g.lock);
}

static bool line_is(const char *line, size_t len, const char *prefix,
                    const char **rest) {
  size_t n = SDL_strlen(prefix);
  if (len < n || SDL_memcmp(line, prefix, n) != 0)
    return false;
  *rest = line + n;
  return true;
}

// Turns the reply of a build (the kind, then "error ", "reason " and "note "
// lines) into frames
static void reply_frames(TcsWatch *w, const char *reply) {
  Text errors = {0}, reasons = {0}, notes = {0};
  const char *nl = SDL_strchr(reply, '\n');
  size_t kind_len = nl ? (size_t)(nl - reply) : SDL_strlen(reply);
  for (const char *line = nl ? nl + 1 : NULL; line && *line;) {
    const char *end = SDL_strchr(line, '\n');
    size_t len = end ? (size_t)(end - line) : SDL_strlen(line);
    const char *rest;
    Text *to = line_is(line, len, "error ", &rest)    ? &errors
               : line_is(line, len, "reason ", &rest) ? &reasons
               : line_is(line, len, "note ", &rest)   ? &notes
                                                      : NULL;
    if (to) {
      text_add(to, rest, len - (size_t)(rest - line));
      text_add(to, "\n", 1);
    }
    line = end ? end + 1 : NULL;
  }
#define KIND_IS(name)                                                          \
  (kind_len == sizeof(name) - 1 && SDL_memcmp(reply, name, kind_len) == 0)
  if (KIND_IS("module")) {
    // A second "module" is a session opened again after a fault: the build
    // starts from nothing, so the running VM is made again from it
    static const char again[] =
        "tcs built the project again from its sources\n";
    if (w->built)
      push_frame(w, TCS_FRAME_RESTART_REQUIRED, again, sizeof again - 1);
    else
      push_frame(w, TCS_FRAME_MODULE, "", 0);
    w->built = true;
  } else if (KIND_IS("batch")) {
    size_t size = 0;
    char *batch = (char *)SDL_LoadFile(w->batch, &size);
    SDL_RemovePath(w->batch);
    if (!batch) {
      char why[600];
      SDL_snprintf(why, sizeof why, "the diff could not be read: %s\n",
                   SDL_GetError());
      push_frame(w, TCS_FRAME_RESTART_REQUIRED, why, SDL_strlen(why));
    } else {
      if (notes.len)
        push_frame(w, TCS_FRAME_RELOAD_NOTES, notes.p, notes.len);
      push_frame(w, TCS_FRAME_VM_BATCH, batch, size);
      SDL_free(batch);
    }
  } else if (KIND_IS("restart")) {
    push_frame(w, TCS_FRAME_RESTART_REQUIRED, reasons.p ? reasons.p : "",
               reasons.len);
  } else {
    // The diagnostics go to the log too, where the tcs CLI writes them
    SDL_Log("tcs: %.*s", errors.len ? (int)errors.len - 1 : 16,
            errors.len ? errors.p : "the build failed");
    push_frame(w, TCS_FRAME_BUILD_FAILED, errors.p ? errors.p : "", errors.len);
  }
#undef KIND_IS
  SDL_free(errors.p);
  SDL_free(reasons.p);
  SDL_free(notes.p);
}

static TcsInput *find_input(TcsInput *inputs, int n, const char *path) {
  for (int i = 0; i < n; i++)
    if (SDL_strcmp(inputs[i].path, path) == 0)
      return &inputs[i];
  return NULL;
}

static void free_inputs(TcsInput *inputs, int n) {
  for (int i = 0; i < n; i++)
    SDL_free(inputs[i].path);
  SDL_free(inputs);
}

// The words of open up to the sources: entry, where the results go, the
// exports besides the entry (none), the trace prefixes, and the texts of the
// declaration-only references
static void request_open(Request *r, TcsWatch *w) {
  VmProject *proj = &w->project;
  request_str(r, "open");
  request_str(r, w->name);
  request_str(r, proj->entry);
  request_str(r, proj->out_tcsb);
  request_str(r, w->batch);
  request_count(r, 0);
  request_count(r, proj->trace ? proj->ndirs : 0);
  for (int i = 0; proj->trace && i < proj->ndirs; i++)
    request_str(r, proj->dirs[i]);
  Text refs = {0};
  if (proj->stub[0]) {
    text_add(&refs, proj->stub, SDL_strlen(proj->stub));
    text_add(&refs, "\n", 1);
  }
  if (proj->refs_text)
    text_add(&refs, proj->refs_text, SDL_strlen(proj->refs_text));
  int count = 0;
  for (const char *c = refs.p; c && *c; c++)
    count += *c == '\n';
  request_count(r, count);
  for (const char *line = refs.p; line && *line;) {
    const char *end = SDL_strchr(line, '\n');
    char path[1024];
    SDL_snprintf(path, sizeof path, "%.*s", (int)(end - line), line);
    size_t len = 0;
    FileError err;
    char *text = read_source(path, &len, &err);
    if (!text)
      SDL_Log("tcs: %s", err.text);
    request_take(r, text ? text : SDL_strdup(""), len);
    line = end + 1;
  }
  SDL_free(refs.p);
}

// Whether two lists of inputs name the same files with the same version and
// size (both are in the order of the project's list)
static bool same_inputs(const TcsInput *a, int na, const TcsInput *b, int nb) {
  if (na != nb)
    return false;
  for (int i = 0; i < na; i++)
    if (SDL_strcmp(a[i].path, b[i].path) != 0 || a[i].version != b[i].version ||
        a[i].size != b[i].size)
      return false;
  return true;
}

// The worker's: when the watches are polled next
static Uint64 next_poll;

// Polls again soon: a change waits for its inputs to settle
static void poll_soon(void) {
  Uint64 now = SDL_GetTicks();
  if (next_poll < now || now + SETTLE_MS < next_poll)
    next_poll = now + SETTLE_MS;
}

// Builds the watch if its inputs changed since the last build (or if it never
// built) and have settled
static void build(TcsWatch *w) {
  vm_project_scan(&w->project);
  const char *list = w->project.list_text ? w->project.list_text : "";
  // The listed files that are there now, with their time and size
  int cap = 0;
  for (const char *c = list; *c; c++)
    cap += *c == '\n';
  TcsInput *now = (TcsInput *)SDL_calloc((size_t)cap + 1, sizeof(TcsInput));
  if (!now)
    return;
  int nnow = 0;
  bool changed = false;
  bool emptied = false; // a changed file is empty
  for (const char *line = list; *line;) {
    const char *end = SDL_strchr(line, '\n');
    char *path = SDL_strndup(line, (size_t)(end - line));
    line = end + 1;
    FileStat st;
    if (!path || !files_stat(NULL, path, &st) || st.kind != FILE_REGULAR) {
      SDL_free(path);
      continue;
    }
    TcsInput *old = find_input(w->inputs, w->ninputs, path);
    bool differs = !old || old->version != st.version || old->size != st.size;
    changed = changed || differs;
    emptied = emptied || (differs && st.size == 0);
    now[nnow++] = (TcsInput){path, st.version, st.size, false};
  }
  for (int i = 0; i < w->ninputs && !changed; i++)
    changed = !find_input(now, nnow, w->inputs[i].path);
  if (!changed && w->session != TCS_SESSION_NEW) {
    free_inputs(now, nnow);
    free_inputs(w->seen, w->nseen);
    w->seen = NULL;
    w->nseen = 0;
    return;
  }
  if (!same_inputs(now, nnow, w->seen, w->nseen)) {
    free_inputs(w->seen, w->nseen);
    w->seen = now;
    w->nseen = nnow;
    w->seen_at = SDL_GetTicks();
    poll_soon();
    return;
  }
  if (emptied && SDL_GetTicks() - w->seen_at < SETTLE_EMPTY_MS) {
    free_inputs(now, nnow);
    poll_soon();
    return;
  }
  free_inputs(w->seen, w->nseen);
  w->seen = NULL;
  w->nseen = 0;
  // The sources to give: all of them to open the session, the changed ones to
  // update it
  bool open = w->session != TCS_SESSION_OPEN;
  Request sources = {0};
  for (int i = 0; i < nnow; i++) {
    TcsInput *old = find_input(w->inputs, w->ninputs, now[i].path);
    if (!open && old && old->version == now[i].version &&
        old->size == now[i].size) {
      now[i].given = old->given;
      continue;
    }
    size_t len = 0;
    char *text = read_source(now[i].path, &len, NULL);
    if (!text)
      continue;
    now[i].given = true;
    request_str(&sources, now[i].path);
    request_take(&sources, text, len);
    // Written while it was read: what was read may be a part of it, so this
    // poll builds nothing and the next sees the change again
    FileStat after;
    if (!files_stat(NULL, now[i].path, &after) ||
        after.version != now[i].version || after.size != now[i].size) {
      request_free(&sources);
      free_inputs(now, nnow);
      poll_soon();
      return;
    }
  }
  Request r = {0};
  if (open) {
    request_open(&r, w);
  } else {
    // Removed: what the session has and is not given now
    request_str(&r, "update");
    request_str(&r, w->name);
    int removed = 0;
    for (int pass = 0; pass < 2; pass++) {
      for (int i = 0; i < w->ninputs; i++) {
        TcsInput *in = find_input(now, nnow, w->inputs[i].path);
        if (!w->inputs[i].given || (in && in->given))
          continue;
        if (pass == 0)
          removed++;
        else
          request_str(&r, w->inputs[i].path);
      }
      if (pass == 0)
        request_count(&r, removed);
    }
  }
  for (int i = 0; i < sources.n; i++)
    request_word(&r, sources.words[i].data, sources.words[i].len);
  if (r.failed || sources.failed) {
    SDL_Log("tcs: cannot build %s: out of memory", w->project.entry);
    free_inputs(now, nnow);
  } else {
    size_t len = 0;
    char *reply = tcs_compiler_session(r.words, r.n, &len);
    free_inputs(w->inputs, w->ninputs);
    w->inputs = now;
    w->ninputs = nnow;
    w->session = SDL_strncmp(reply, "faulted\n", 8) == 0 ? TCS_SESSION_FAULTED
                                                         : TCS_SESSION_OPEN;
    reply_frames(w, reply);
    free(reply);
  }
  request_free(&r);
  request_free(&sources);
}

static void watch(TcsWatch *w) {
  w->next = watches;
  watches = w;
  build(w);
}

static void unwatch(TcsWatch *w) {
  for (TcsWatch **at = &watches; *at; at = &(*at)->next) {
    if (*at == w) {
      *at = w->next;
      break;
    }
  }
  if (w->session != TCS_SESSION_NEW) {
    TcsWord words[2] = {{"close", 5}, {w->name, SDL_strlen(w->name)}};
    size_t len;
    free(tcs_compiler_session(words, 2, &len));
  }
  // The player let go of it before posting this, so nothing else reads frames
  while (w->frames) {
    TcsFrame *next = w->frames->next;
    SDL_free(w->frames->body);
    SDL_free(w->frames);
    w->frames = next;
  }
  free_inputs(w->inputs, w->ninputs);
  free_inputs(w->seen, w->nseen);
  vm_project_close(&w->project);
  SDL_free(w);
}

// ---- The thread ----

static void run(TcsJob *job) {
  if (job->kind == TCS_JOB_WATCH || job->kind == TCS_JOB_UNWATCH) {
    if (job->kind == TCS_JOB_WATCH)
      watch(job->watch);
    else
      unwatch(job->watch);
    SDL_free(job);
    return;
  }
  char *reply = NULL;
  size_t len = 0;
  int code = 0;
  if (job->kind == TCS_JOB_SESSION) {
    // A reply of kind faulted tells the owner of the session (lider) to open
    // it again
    reply = tcs_compiler_session(job->words, job->nwords, &len);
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
    Uint64 now = SDL_GetTicks();
    if (!g.jobs && !g.quit && (!watches || now < next_poll))
      SDL_WaitConditionTimeout(g.posted, g.lock,
                               watches ? (Sint32)(next_poll - now) : -1);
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
    if (watches && SDL_GetTicks() >= next_poll) {
      next_poll = SDL_GetTicks() + POLL_MS;
      for (TcsWatch *w = watches; w; w = w->next)
        build(w);
    }
  }
}

// Starts the worker at the first job. false if it cannot run (logged), or
// after tcs_worker_stop
static bool worker_ready(void) {
  if (SDL_ShouldInit(&g.init)) {
    g.lock = SDL_CreateMutex();
    g.posted = SDL_CreateCondition();
    g.finished = SDL_CreateCondition();
    if (g.lock && g.posted && g.finished) {
      // The property is a void *, and ISO C has no cast from a function
      // pointer to one
      union {
        SDL_ThreadFunction fn;
        void *p;
      } entry = {worker_main};
      SDL_PropertiesID props = SDL_CreateProperties();
      SDL_SetPointerProperty(
          props, SDL_PROP_THREAD_CREATE_ENTRY_FUNCTION_POINTER, entry.p);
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

static bool post(TcsJob *job) {
  if (!worker_ready())
    return false;
  SDL_LockMutex(g.lock);
  if (g.last_job)
    g.last_job->next = job;
  else
    g.jobs = job;
  g.last_job = job;
  SDL_SignalCondition(g.posted);
  SDL_UnlockMutex(g.lock);
  return true;
}

// Posts the job and waits until the worker ran it
static bool call(TcsJob *job) {
  if (!post(job))
    return false;
  SDL_LockMutex(g.lock);
  while (!job->done)
    SDL_WaitCondition(g.finished, g.lock);
  SDL_UnlockMutex(g.lock);
  return true;
}

bool tcs_vm_pipeline_start(TcsPipeline *p, VmProject *project) {
  // Each watch has a session of its own. lider names its sessions itself, and
  // none of its names starts with this
  static int count;
  p->watch = NULL;
  TcsWatch *w = (TcsWatch *)SDL_calloc(1, sizeof(TcsWatch));
  TcsJob *job = (TcsJob *)SDL_calloc(1, sizeof(TcsJob));
  if (!w || !job) {
    SDL_free(w);
    SDL_free(job);
    vm_project_close(project);
    return false;
  }
  w->project = *project;
  SDL_snprintf(w->name, sizeof w->name, "lub.watch.%d", ++count);
  size_t n = SDL_strlen(project->out_tcsb);
  size_t stem =
      n > 5 && !SDL_strcmp(project->out_tcsb + n - 5, ".tcsb") ? n - 5 : n;
  SDL_snprintf(w->batch, sizeof w->batch, "%.*s.batch", (int)stem,
               project->out_tcsb);
  *job = (TcsJob){.kind = TCS_JOB_WATCH, .watch = w};
  if (!post(job)) {
    vm_project_close(&w->project);
    SDL_free(w);
    SDL_free(job);
    return false;
  }
  p->watch = w;
  return true;
}

bool tcs_pipeline_next_frame(TcsPipeline *p, TcsFrameKind *kind, char **out,
                             size_t *out_len) {
  if (!p || !p->watch)
    return false;
  SDL_LockMutex(g.lock);
  TcsFrame *f = p->watch->frames;
  if (f) {
    p->watch->frames = f->next;
    if (!f->next)
      p->watch->last_frame = NULL;
  }
  SDL_UnlockMutex(g.lock);
  if (!f)
    return false;
  *kind = f->kind;
  *out = f->body;
  *out_len = f->len;
  SDL_free(f);
  return true;
}

void tcs_pipeline_stop(TcsPipeline *p) {
  if (!p || !p->watch)
    return;
  TcsJob *job = (TcsJob *)SDL_calloc(1, sizeof(TcsJob));
  if (job) {
    *job = (TcsJob){.kind = TCS_JOB_UNWATCH, .watch = p->watch};
    // After tcs_worker_stop nothing runs it: the process is ending
    if (!post(job))
      SDL_free(job);
  }
  p->watch = NULL;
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
  if (!g.thread)
    return;
  SDL_LockMutex(g.lock);
  g.quit = true;
  SDL_SignalCondition(g.posted);
  SDL_UnlockMutex(g.lock);
  SDL_WaitThread(g.thread, NULL);
  // g.init stays initialized, so worker_ready says no from here on
  g.thread = NULL;
}
