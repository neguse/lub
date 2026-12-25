// --control in the frame loop (src/controller.h). The program that drives lub
// sends one command per line on stdin and reads one line per answer or event
// on stdout; on the web the page passes the lines to lub_control and takes the
// lines lub writes with Module.onControlLine. Commands run in order, each over
// as many iterations as it takes.
// No frame runs and no reload is applied unless a command says so, and the
// input comes only from the commands, so with --fixed-dt the same commands give
// the same frames.
#include "controller.h"
#include "api_internal.h"
#include "app.h"
#include "control.h"
#include "game_host.h"
#include "log.h"
#include "watchdog.h"
#include <SDL3/SDL.h>
#include <errno.h>
#include <stdio.h>
#include <string.h>
#ifdef _WIN32
#include <fcntl.h>
#include <io.h>
#elif defined(__EMSCRIPTEN__)
#include <emscripten.h>
#else
#include <signal.h>
#include <unistd.h>
#endif

// A line from the program, not yet taken
typedef struct ControlPending {
  struct ControlPending *next;
  size_t len;
  char text[];
} ControlPending;

typedef struct Controller {
  bool on;
  LubContext *ctx;
  ControlPlayer player;
  Control devices;
  // The command being run (RUN, WAIT_RELOAD, WAIT_LOG)
  ControlCmd cmd;
  bool busy;
  // quit came: it is answered when lub ends, after the lines of the last frame
  bool quitting;
  // RUN, WAIT_LOG: frames still to run
  int32_t left;
  // RUN: the last frame is scheduled for capture, and the frames are done
  bool capture_scheduled, capturing;
  // WAIT_RELOAD: SDL_GetTicks at which it gives up (0: never)
  uint64_t deadline;
  // WAIT_LOG: the first line with the text
  char *match;
  // Input for the next frame
  InputEvent *queue;
  int32_t nqueue, capqueue;
  // What the game has written of a line that has no newline yet
  char *partial;
  size_t partial_len, partial_cap;
  ControlLine line;
  // The lines from the program, in order, and whether no more will come (the
  // end of stdin; the page never ends them)
  ControlPending *head, *tail;
  bool eof;
#ifndef __EMSCRIPTEN__
  // The stdout of the lines (-1 once it cannot be written), and the lock of
  // writing a line to it: the watchdog of the game's hooks writes the last
  // answer from a thread of its own (control_hang)
  int out;
  SDL_Mutex *writing;
  // The reader of stdin is a thread of its own
  SDL_Mutex *lock;
  SDL_Condition *arrived;
#endif
} Controller;

static Controller g_ctl;

bool control_on(void) { return g_ctl.on; }

// The frame a line belongs to: the frame running, or outside a frame, the
// number of frames run so far
static int64_t control_frame(void) {
  App *app = lub_api_app(g_ctl.ctx);
  return (int64_t)app->frame_index + (app->proc->in_frame ? 1 : 0);
}

#ifdef __EMSCRIPTEN__
// The page takes each line with Module.onControlLine (web/player/main.ts)
// clang-format off
EM_JS(void, control_line_to_page, (const char *text, size_t len), {
  if (Module["onControlLine"])
    Module["onControlLine"](UTF8ToString(text, len));
})
// clang-format on
#endif

#ifndef __EMSCRIPTEN__
// Writes the line whole to stdout, under g_ctl.writing. A write that waits on
// a full pipe is cut short by a signal (SDL's SIGINT and SIGTERM handlers do
// not restart it), and it goes on with the rest, so that the line the program
// reads next is never lost or cut. false if stdout cannot be written.
static bool control_write_line(const ControlLine *l) {
  for (size_t done = 0; !l->failed && g_ctl.out >= 0 && done < l->len;) {
#ifdef _WIN32
    int n = _write(g_ctl.out, l->p + done, (unsigned)(l->len - done));
#else
    ssize_t n = write(g_ctl.out, l->p + done, l->len - done);
    if (n < 0 && errno == EINTR)
      continue;
#endif
    if (n <= 0)
      return false;
    done += (size_t)n;
  }
  return true;
}
#endif

// Writes the line. If stdout cannot be written, no program reads the answers,
// so lub ends with exit code 1, but keeps that of an end that has begun.
static void control_send(void) {
  ControlLine *l = &g_ctl.line;
#ifdef __EMSCRIPTEN__
  // The page's callback runs before this returns, so the lines reach the page
  // in the order lub writes them
  if (!l->failed)
    control_line_to_page(l->p, l->len);
#else
  control_line_printf(l, "\n");
  // A game that writes lines inside a hook waits here while the program does
  // not read them, which is not the game being stuck
  watchdog_wait_begin();
  SDL_LockMutex(g_ctl.writing);
  if (!control_write_line(l) && g_ctl.out >= 0) {
    log_error("lub: --control cannot write to stdout: %s", strerror(errno));
    g_ctl.out = -1;
    if (!game_host_quits(lub_api_app(g_ctl.ctx)))
      lub_app_quit(g_ctl.ctx, 1);
  }
  SDL_UnlockMutex(g_ctl.writing);
  watchdog_wait_end();
#endif
  control_line_reset(l);
}

static void control_ok(void) {
  control_line_printf(&g_ctl.line, "{\"ok\":true,\"frame\":%lld}",
                      (long long)control_frame());
  control_send();
}

static void control_log_line(const char *text, size_t len) {
  if (g_ctl.busy && g_ctl.cmd.kind == CONTROL_WAIT_LOG && !g_ctl.match &&
      SDL_strstr(text, g_ctl.cmd.text))
    g_ctl.match = SDL_strndup(text, len);
  control_line_printf(&g_ctl.line,
                      "{\"event\":\"log\",\"frame\":%lld,\"text\":",
                      (long long)control_frame());
  control_line_string(&g_ctl.line, text, len);
  control_line_printf(&g_ctl.line, "}");
  control_send();
}

void control_fault(const char *in, const char *text) {
  control_line_printf(&g_ctl.line,
                      "{\"event\":\"error\",\"frame\":%lld,\"in\":",
                      (long long)control_frame());
  control_line_string(&g_ctl.line, in, strlen(in));
  control_line_printf(&g_ctl.line, ",\"text\":");
  control_line_string(&g_ctl.line, text, strlen(text));
  control_line_printf(&g_ctl.line, "}");
  control_send();
}

void control_write(void *user, const char *text, size_t len) {
  (void)user;
  for (size_t i = 0; i < len; i++) {
    if (text[i] == '\n') {
      control_log_line(g_ctl.partial ? g_ctl.partial : "", g_ctl.partial_len);
      g_ctl.partial_len = 0;
      continue;
    }
    if (g_ctl.partial_len + 2 > g_ctl.partial_cap) {
      size_t cap = g_ctl.partial_cap ? g_ctl.partial_cap * 2 : 256;
      char *g = (char *)SDL_realloc(g_ctl.partial, cap);
      if (!g)
        continue;
      g_ctl.partial = g;
      g_ctl.partial_cap = cap;
    }
    g_ctl.partial[g_ctl.partial_len++] = text[i];
    g_ctl.partial[g_ctl.partial_len] = '\0';
  }
}

static void control_digest(void *user, uint64_t frame, uint64_t hash) {
  (void)user;
  control_line_printf(
      &g_ctl.line, "{\"event\":\"digest\",\"frame\":%lld,\"hash\":\"%016llx\"}",
      (long long)frame + 1, (unsigned long long)hash);
  control_send();
}

// The queue of lines is shared with the reader of stdin on native; the page
// calls lub_control on the thread of the frame loop
static void queue_lock(void) {
#ifndef __EMSCRIPTEN__
  SDL_LockMutex(g_ctl.lock);
#endif
}

static void queue_unlock(void) {
#ifndef __EMSCRIPTEN__
  SDL_UnlockMutex(g_ctl.lock);
#endif
}

// Queues one line. False if there is no memory for it.
static bool control_arrive(const char *text, size_t len) {
  if (len > 0 && text[len - 1] == '\r')
    len--;
  ControlPending *line =
      (ControlPending *)SDL_malloc(sizeof(ControlPending) + len + 1);
  if (!line)
    return false;
  line->next = NULL;
  line->len = len;
  memcpy(line->text, text, len);
  line->text[len] = '\0';
  queue_lock();
  if (g_ctl.tail)
    g_ctl.tail->next = line;
  else
    g_ctl.head = line;
  g_ctl.tail = line;
#ifndef __EMSCRIPTEN__
  SDL_SignalCondition(g_ctl.arrived);
#endif
  queue_unlock();
  return true;
}

#ifdef __EMSCRIPTEN__
// The page's end of the protocol (web/player/main.ts): queues one command line
// of len bytes (UTF-8, no newline; a NUL is a byte of it, as on stdin), which
// runs as the frame loop takes it. Lines that come before --control started
// wait for it. False if lub has no memory for the line: it never runs, and no
// answer comes for it.
EMSCRIPTEN_KEEPALIVE bool lub_control(const char *text, size_t len) {
  return control_arrive(text, len);
}

#else
// Reads stdin into lines for the frame loop. Every line is answered, a blank
// one too: a program that waits for one answer per line would hang on a line
// that gets none. At the end of stdin the run ends as with quit.
// It reads the file descriptor, not the FILE: a thread blocked in getc holds
// the lock of stdin, and exit, which flushes every FILE, would wait for it.
static int SDLCALL control_reader(void *data) {
  (void)data;
  char *buf = NULL;
  size_t len = 0, cap = 0;
  for (;;) {
    if (len + 4096 > cap) {
      cap = cap ? cap * 2 : 8192;
      char *g = (char *)SDL_realloc(buf, cap);
      if (!g)
        break;
      buf = g;
    }
#ifdef _WIN32
    int n = _read(0, buf + len, 4096);
#else
    int n = (int)read(0, buf + len, 4096);
    // A signal is not the end of stdin
    if (n < 0 && errno == EINTR)
      continue;
#endif
    if (n <= 0)
      break;
    len += (size_t)n;
    size_t start = 0;
    for (size_t i = len - (size_t)n; i < len; i++) {
      if (buf[i] != '\n')
        continue;
      control_arrive(buf + start, i - start);
      start = i + 1;
    }
    memmove(buf, buf + start, len - start);
    len -= start;
  }
  // Text after the last newline is a line too
  if (len)
    control_arrive(buf, len);
  SDL_free(buf);
  SDL_LockMutex(g_ctl.lock);
  g_ctl.eof = true;
  SDL_SignalCondition(g_ctl.arrived);
  SDL_UnlockMutex(g_ctl.lock);
  return 0;
}
#endif

static bool control_input_ended(void) {
  queue_lock();
  bool eof = g_ctl.eof;
  queue_unlock();
  return eof;
}

// The next line (free it with SDL_free), waiting a little for one on native
// (on the web the browser paces the loop). NULL if none came; *eof then says
// whether none will.
static ControlPending *control_take(bool *eof) {
  queue_lock();
#ifndef __EMSCRIPTEN__
  if (!g_ctl.head && !g_ctl.eof)
    SDL_WaitConditionTimeout(g_ctl.arrived, g_ctl.lock, 10);
#endif
  ControlPending *line = g_ctl.head;
  if (line) {
    g_ctl.head = line->next;
    if (!g_ctl.head)
      g_ctl.tail = NULL;
  }
  *eof = !line && g_ctl.eof;
  queue_unlock();
  return line;
}

bool control_drained(void) {
  queue_lock();
  bool drained = g_ctl.eof && !g_ctl.head;
  queue_unlock();
  return drained;
}

// Native: stdout is kept for the lines, and whatever else writes to it goes to
// stderr; a thread reads stdin
static bool control_open_stdio(void) {
#ifdef __EMSCRIPTEN__
  return true;
#else
  fflush(stdout);
#ifdef _WIN32
  _setmode(0, _O_BINARY);
  g_ctl.out = _dup(_fileno(stdout));
  if (g_ctl.out >= 0)
    _setmode(g_ctl.out, _O_BINARY);
  bool moved = g_ctl.out >= 0 && _dup2(_fileno(stderr), _fileno(stdout)) == 0;
#else
  // Once nobody reads the lines, a write fails, and lub ends as control_send
  // says. SIGPIPE would end it first, but only where the program that starts
  // lub does not ignore it
  signal(SIGPIPE, SIG_IGN);
  g_ctl.out = dup(fileno(stdout));
  bool moved = g_ctl.out >= 0 && dup2(fileno(stderr), fileno(stdout)) >= 0;
#endif
  if (!moved) {
    log_error("lub: --control cannot keep stdout for its lines");
    return false;
  }
  g_ctl.writing = SDL_CreateMutex();
  g_ctl.lock = SDL_CreateMutex();
  g_ctl.arrived = SDL_CreateCondition();
  SDL_Thread *reader =
      g_ctl.writing && g_ctl.lock && g_ctl.arrived
          ? SDL_CreateThread(control_reader, "lub_control", NULL)
          : NULL;
  if (!reader) {
    log_error("lub: --control cannot read stdin: %s", SDL_GetError());
    return false;
  }
  // It blocks on stdin until the end, so nobody waits for it
  SDL_DetachThread(reader);
  return true;
#endif
}

// Called from SDL_AppInit, before SDL reads SDL_MAIN_CALLBACK_RATE
bool control_start(LubContext *ctx, const ControlPlayer *player) {
  if (!control_open_stdio())
    return false;
  // Only the commands pace the frames, so the frame loop keeps SDL's default
  // pace whatever SDL_MAIN_CALLBACK_RATE says: with waitevent it would wait
  // for an OS event before taking a line, and on the web the page takes lub as
  // running only while it iterates once in each of the browser's frames
  // (web/player/main.ts), which a timer of any rate breaks
  SDL_SetHintWithPriority(SDL_HINT_MAIN_CALLBACK_RATE, "0", SDL_HINT_OVERRIDE);
  App *app = lub_api_app(ctx);
  g_ctl.on = true;
  g_ctl.ctx = ctx;
  g_ctl.player = *player;
  app->proc->controlled = true;
  app->digest.sink = control_digest;
  memset(&app->input, 0, sizeof(app->input));
  input_fold(&app->input, &(InputEvent){.kind = INPUT_FOCUS_GAINED});
  return true;
}

static void control_finish(void) {
  control_cmd_free(&g_ctl.cmd);
  SDL_free(g_ctl.match);
  g_ctl.match = NULL;
  g_ctl.busy = false;
  g_ctl.capture_scheduled = g_ctl.capturing = false;
}

// The answer is the last line, so a program that reads up to it has read
// everything: what the game wrote without a newline at the end is a line too,
// and goes before it. The causes of the end that cut a command short are the
// game's App.Quit, the closed window and a signal.
void control_end(void) {
  if (!g_ctl.on)
    return;
  if (g_ctl.partial_len) {
    control_log_line(g_ctl.partial, g_ctl.partial_len);
    g_ctl.partial_len = 0;
  }
  if (g_ctl.quitting)
    control_ok();
  if (g_ctl.busy) {
    control_line_error(&g_ctl.line, control_frame(), "lub ended (exit code %d)",
                       (int)lub_host_exit_code(g_ctl.ctx));
    control_send();
    control_finish();
  }
}

#ifndef __EMSCRIPTEN__
void control_hang(const char *error) {
  if (!g_ctl.on)
    return;
  // The main thread is in a hook of the game and has not left it, so what it
  // writes between hooks holds still. The command the program waits on is the
  // one that runs, quit (answered when lub ends), or the next line not taken
  // yet: the first build runs Init before any line is taken
  bool waited_on = g_ctl.busy || g_ctl.quitting;
  if (!waited_on) {
    queue_lock();
    waited_on = g_ctl.head != NULL;
    queue_unlock();
  }
  // Kept until lub ends, so that no line comes after this one
  SDL_LockMutex(g_ctl.writing);
  if (!waited_on)
    return;
  ControlLine line = {0};
  control_line_error(&line, control_frame(), "%s", error);
  control_line_printf(&line, "\n");
  control_write_line(&line);
  control_line_free(&line);
}
#endif

// One frame with the queued input. The input reaches the game as the OS's
// does. It is given once even if the frame has to start again.
static bool control_step(void) {
  App *app = lub_api_app(g_ctl.ctx);
  for (int32_t i = 0; i < g_ctl.nqueue; i++)
    game_host_input(app, &g_ctl.queue[i]);
  g_ctl.nqueue = 0;
  return g_ctl.player.frame(g_ctl.player.user);
}

static void control_queue(const ControlCmd *cmd) {
  if (g_ctl.nqueue + cmd->nevents > g_ctl.capqueue) {
    int32_t cap = g_ctl.capqueue ? g_ctl.capqueue : 16;
    while (cap < g_ctl.nqueue + cmd->nevents)
      cap *= 2;
    InputEvent *g =
        (InputEvent *)SDL_realloc(g_ctl.queue, (size_t)cap * sizeof(*g));
    if (!g) {
      control_line_error(&g_ctl.line, control_frame(), "out of memory");
      control_send();
      return;
    }
    g_ctl.queue = g;
    g_ctl.capqueue = cap;
  }
  memcpy(g_ctl.queue + g_ctl.nqueue, cmd->events,
         (size_t)cmd->nevents * sizeof(InputEvent));
  g_ctl.nqueue += cmd->nevents;
  g_ctl.devices = cmd->devices;
  control_ok();
}

static void control_inspect(const ControlCmd *cmd) {
  App *app = lub_api_app(g_ctl.ctx);
  // Only the tcs VM player keeps the value tree (Sys.Inspect)
  if (!app->host.debug || !app->host.debug->inspect) {
    control_line_error(&g_ctl.line, control_frame(),
                       "this player cannot inspect (the tcs VM player can)");
    control_send();
    return;
  }
  const LubInspectNode *nodes = NULL;
  int32_t n = 0;
  LubStr path = {cmd->path, (int32_t)strlen(cmd->path)};
  if (!app->host.debug->inspect(app, app, path, cmd->offset, cmd->count, &nodes,
                                &n)) {
    control_line_error(&g_ctl.line, control_frame(),
                       "no value to inspect at \"%s\"", cmd->path);
    control_send();
    return;
  }
  ControlLine *l = &g_ctl.line;
  control_line_printf(l, "{\"ok\":true,\"frame\":%lld,\"nodes\":[",
                      (long long)control_frame());
  for (int32_t i = 0; i < n; i++) {
    const LubInspectNode *node = &nodes[i];
    control_line_printf(l, "%s{\"path\":", i ? "," : "");
    control_line_string(l, node->path.ptr, (size_t)node->path.len);
    control_line_printf(l, ",\"name\":");
    control_line_string(l, node->name.ptr, (size_t)node->name.len);
    control_line_printf(l, ",\"text\":");
    control_line_string(l, node->text.ptr, (size_t)node->text.len);
    control_line_printf(l, ",\"type\":");
    control_line_string(l, node->type.ptr, (size_t)node->type.len);
    control_line_printf(l, ",\"id\":");
    control_line_string(l, node->id.ptr, (size_t)node->id.len);
    control_line_printf(l, ",\"count\":%d,\"cycle\":%s}", (int)node->count,
                        node->cycle ? "true" : "false");
  }
  control_line_printf(l, "]}");
  control_send();
}

// Whether the PNG of a capture can be written at path. It is checked before
// the frames run, so that a run whose capture cannot be written fails without
// running any. The file system is left as it was.
static bool control_writable(const char *path) {
  bool existed = SDL_GetPathInfo(path, NULL);
  SDL_IOStream *io = SDL_IOFromFile(path, "ab");
  if (!io)
    return false;
  SDL_CloseIO(io);
  if (!existed)
    SDL_RemovePath(path);
  return true;
}

// A command that needs the game, before it started: fails with why
static void control_unstarted(const char *why, const char *errors) {
  ControlLine *l = &g_ctl.line;
  control_line_printf(l,
                      "{\"ok\":false,\"error\":\"the game has not started: ");
  control_line_printf(l, "%s\",\"errors\":", why);
  control_line_string(l, errors ? errors : "", errors ? strlen(errors) : 0);
  control_line_printf(l, ",\"frame\":%lld}", (long long)control_frame());
  control_send();
}

static void control_begin(const char *text, size_t len) {
  char error[512];
  ControlCmd cmd;
  if (!control_parse(&g_ctl.devices, text, len, &cmd, error, sizeof error)) {
    control_line_error(&g_ctl.line, control_frame(), "%s", error);
    control_send();
    return;
  }
  const char *errors = NULL;
  const char *unstarted =
      g_ctl.player.unstarted
          ? g_ctl.player.unstarted(g_ctl.player.user, &errors)
          : NULL;
  if (unstarted && (cmd.kind == CONTROL_RUN || cmd.kind == CONTROL_WAIT_LOG ||
                    cmd.kind == CONTROL_INSPECT)) {
    control_unstarted(unstarted, errors);
    control_cmd_free(&cmd);
    return;
  }
  if (cmd.kind == CONTROL_WAIT_RELOAD && !g_ctl.player.reload) {
    control_line_error(&g_ctl.line, control_frame(),
                       "this game does not reload");
    control_send();
    control_cmd_free(&cmd);
    return;
  }
  if (cmd.capture && !control_writable(cmd.capture)) {
    control_line_error(&g_ctl.line, control_frame(),
                       "the capture cannot be written: %s", SDL_GetError());
    control_send();
    control_cmd_free(&cmd);
    return;
  }
  switch (cmd.kind) {
  case CONTROL_INPUT:
    control_queue(&cmd);
    control_cmd_free(&cmd);
    return;
  case CONTROL_INSPECT:
    control_inspect(&cmd);
    control_cmd_free(&cmd);
    return;
  case CONTROL_QUIT:
    g_ctl.quitting = true;
    control_cmd_free(&cmd);
    lub_api_app(g_ctl.ctx)->proc->quit_requested = true;
    return;
  case CONTROL_RUN:
  case CONTROL_WAIT_LOG:
  case CONTROL_WAIT_RELOAD:
    g_ctl.cmd = cmd;
    g_ctl.busy = true;
    g_ctl.left = cmd.frames;
    g_ctl.deadline =
        cmd.timeout > 0 ? SDL_GetTicks() + (uint64_t)(cmd.timeout * 1000.0) : 0;
    return;
  }
}

static const char *const reload_ends[] = {"", "applied", "build_failed",
                                          "restarted", "failed"};

static void control_wait_reload(void) {
  // Once stdin has ended no program is left to wait for the reload, and lub
  // must not outlive it waiting on the files
  if (control_input_ended()) {
    control_line_error(&g_ctl.line, control_frame(),
                       "stdin ended, so no reload is waited for");
    control_send();
    control_finish();
    return;
  }
  const char *why = NULL;
  ReloadEnd end = g_ctl.player.reload(g_ctl.player.user, &why);
  if (end != RELOAD_NONE) {
    ControlLine *l = &g_ctl.line;
    control_line_printf(l, "{\"ok\":true,\"frame\":%lld,\"reload\":\"%s\"",
                        (long long)control_frame(), reload_ends[end]);
    if (why) {
      control_line_printf(l, ",\"errors\":");
      control_line_string(l, why, strlen(why));
    }
    control_line_printf(l, "}");
    control_send();
    control_finish();
    return;
  }
  if (g_ctl.deadline && SDL_GetTicks() >= g_ctl.deadline) {
    control_line_error(&g_ctl.line, control_frame(),
                       "no reload ended in %g seconds", g_ctl.cmd.timeout);
    control_send();
    control_finish();
    return;
  }
#ifndef __EMSCRIPTEN__
  // On the web the browser paces the loop, and a delay would only spin
  SDL_Delay(1);
#endif
}

// RUN and WAIT_LOG: one frame per call, then the capture of RUN
static void control_frames(void) {
  ControlCmd *cmd = &g_ctl.cmd;
  Process *proc = lub_api_app(g_ctl.ctx)->proc;
  if (!g_ctl.capturing && g_ctl.left > 0) {
    if (cmd->capture && g_ctl.left == 1 && !g_ctl.capture_scheduled) {
      capture_schedule_exact(&proc->capture, cmd->capture,
                             proc->frame_index + 1);
      g_ctl.capture_scheduled = true;
    }
    if (control_step())
      g_ctl.left--;
    if (cmd->kind == CONTROL_WAIT_LOG && g_ctl.match) {
      control_line_printf(&g_ctl.line, "{\"ok\":true,\"frame\":%lld,\"text\":",
                          (long long)control_frame());
      control_line_string(&g_ctl.line, g_ctl.match, strlen(g_ctl.match));
      control_line_printf(&g_ctl.line, "}");
      control_send();
      control_finish();
      return;
    }
    if (g_ctl.left > 0)
      return;
    // No line with the text in the frames: they ran, and the answer has no
    // "text"
    if (cmd->kind == CONTROL_WAIT_LOG) {
      control_ok();
      control_finish();
      return;
    }
    g_ctl.capturing = cmd->capture != NULL;
  }
  if (g_ctl.capturing && proc->capture.outcome == CAPTURE_NONE) {
    // Writes the PNG once the GPU has the pixels
    process_frame_waits_for_gpu(proc);
    if (proc->capture.outcome == CAPTURE_NONE)
      return;
  }
  if (g_ctl.capturing && proc->capture.outcome == CAPTURE_FAILED)
    control_line_error(&g_ctl.line, control_frame(),
                       "the capture of frame %lld failed (see the log)",
                       (long long)control_frame());
  else
    control_line_printf(&g_ctl.line, "{\"ok\":true,\"frame\":%lld}",
                        (long long)control_frame());
  control_send();
  control_finish();
}

void control_iterate(void) {
  Process *proc = lub_api_app(g_ctl.ctx)->proc;
  if (!g_ctl.busy) {
    bool eof = false;
    ControlPending *line = control_take(&eof);
    if (line)
      control_begin(line->text, line->len);
    else if (eof)
      proc->quit_requested = true;
    SDL_free(line);
  }
  if (g_ctl.busy && !game_host_quits(lub_api_app(g_ctl.ctx))) {
    if (g_ctl.cmd.kind == CONTROL_WAIT_RELOAD)
      control_wait_reload();
    else
      control_frames();
  }
}
