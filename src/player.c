// A program that runs (player.h).
#include "player.h"
#include "api_internal.h"
#include "game_host.h"
#include "log.h"
#include "path_util.h"
#include "watchdog.h"
#include <SDL3/SDL.h>
#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#ifdef _WIN32
#include <io.h>
#else
#include <unistd.h>
#endif

// Text that grows. {0} is an empty one.
typedef struct Text {
  char *text;
  size_t size, space;
} Text;

struct Player {
  App *app;
  Origin *origin;
  char entry[256], name[256]; // of the game (player_new)
  char title[FILES_PATH_MAX]; // what the log calls it
  Observer *observer;
  // The newest program. The heap runs an older one until a restart
  Program *newest;
  Program *program;
  TcsHeap *heap;
  bool is_running; // the statics and the game have their first values
  TcsGame game;
  int32_t reloads, restarts;
  uint64_t restart_for; // when the change came that asks for a restart, or 0
  char *restart_why;    // why the state can not go on with it, or NULL
  BuildError *errors;
  int32_t error_count;
  Text error_text;
  TcsNote *notes; // of the last reload or restart
  int32_t note_count;
  ReloadEnd end;     // of the last update or restart
  ReloadEnd trouble; // why there is no newer program, or RELOAD_NONE
};

static void add_text(Text *to, const char *format, ...) {
  va_list values;
  va_start(values, format);
  int size = vsnprintf(NULL, 0, format, values);
  va_end(values);
  if (size < 0)
    return;
  if (to->size + (size_t)size + 1 > to->space) {
    size_t space = (to->size + (size_t)size + 1) * 2;
    char *more = (char *)realloc(to->text, space);
    if (!more)
      return;
    to->text = more;
    to->space = space;
  }
  va_start(values, format);
  vsnprintf(to->text + to->size, to->space - to->size, format, values);
  va_end(values);
  to->size += (size_t)size;
}

static const char *text_of(const Text *text) {
  return text->size ? text->text : "";
}

static void clear_text(Text *text) {
  text->size = 0;
  if (text->text)
    text->text[0] = 0;
}

// ---- Programs

Program *program_new(const TcsProgram *tcs, const ProgramOps *ops) {
  Program *program = (Program *)malloc(sizeof(Program));
  if (program)
    *program = (Program){tcs, ops, 1};
  else if (ops)
    ops->unload((TcsProgram *)tcs);
  return program;
}

Program *program_keep(Program *program) {
  if (program)
    program->uses++;
  return program;
}

void program_drop(Program *program) {
  if (!program || --program->uses > 0)
    return;
  if (program->ops)
    program->ops->unload((TcsProgram *)program->tcs);
  free(program);
}

// The name that says which game a start gives (player_new).
static const char *asked_name(const Player *p) {
  return p->entry[0] ? p->entry : p->name;
}

// The name is that of the game without its namespace.
static bool is_short_for(const char *name, const TcsGame *game) {
  const char *dot = strrchr(game->name, '.');
  return dot && strcmp(dot + 1, name) == 0;
}

// The game that runs, in a later program.
static bool find_running(const Player *p, const TcsProgram *program,
                         TcsGame *out) {
  int32_t count;
  const TcsGame *games = tcs_games(program, &count);
  for (int32_t i = 0; p->is_running && i < count; i++)
    if (strcmp(games[i].name, p->game.name) == 0) {
      *out = games[i];
      return true;
    }
  return false;
}

// How many games a start could give. *out is the one when it is 1.
static int32_t find_games(const Player *p, const TcsProgram *program,
                          TcsGame *out) {
  int32_t count, found = 0;
  const TcsGame *games = tcs_games(program, &count);
  const char *name = asked_name(p);
  bool is_only = count == 1 && !p->entry[0];
  for (int32_t i = 0; i < count; i++)
    if (is_only || strcmp(games[i].name, name) == 0) {
      *out = games[i];
      return 1;
    }
  for (int32_t i = 0; i < count; i++)
    if (is_short_for(name, &games[i])) {
      *out = games[i];
      found++;
    }
  return found;
}

// ---- Calls into the game

// The call that runs in player_thread, for a crash. An app that the game opened
// runs inside a call of the game.
static const Player *running;
static const char *running_what;

static void put_caller(void *context, const TcsCaller *caller, uint32_t self) {
  (void)self;
  if (caller->at.line > 0) // as in put_site
    add_text((Text *)context, "\n  at %s (%s:%d)", caller->function,
             caller->at.path, (int)caller->at.line);
}

// Behind a call that gave false: the bug goes to the log, to App.TakeError and
// to --control.
static void stopped(Player *p, const char *what) {
  const TcsStop *stop = tcs_stopped(p->heap);
  Text text = {0};
  add_text(&text, "%s", stop ? stop->text : "for no reason that is known");
  for (int32_t i = 0; stop && i < stop->caller_count; i++)
    put_caller(&text, &stop->callers[i], 0);
  lub_host_stopped(lub_api_ctx(p->app), what, lub_str_c(text_of(&text)));
  free(text.text);
}

typedef enum Call { INITIAL_VALUES, INIT, FRAME } Call;
static const char *const call_names[] = {"the initial values", "Init", "Frame"};

static bool call(Player *p, Call which, float dt) {
  const Player *outer = running;
  const char *outer_what = running_what;
  running = p;
  running_what = call_names[which];
  if (p->observer)
    p->observer->before(p->observer, p->heap);
  watchdog_enter(running_what);
  bool went_well = which == INITIAL_VALUES
                       ? tcs_start(p->heap) && tcs_game_make(p->heap, &p->game)
                   : which == INIT ? tcs_game_init(p->heap, &p->game)
                                   : tcs_game_frame(p->heap, &p->game, dt);
  watchdog_leave();
  running = outer;
  running_what = outer_what;
  if (!went_well)
    stopped(p, call_names[which]);
  return went_well;
}

static void write_line(void *host, const char *line, int32_t count) {
  control_write(host, line, (size_t)count);
  control_write(host, "\n", 1);
}

static void end_heap(Player *p) {
  if (p->observer && p->heap)
    p->observer->ends(p->observer, p->heap);
  tcs_heap_free(p->heap);
  p->heap = NULL;
  p->is_running = false;
}

// Starts a heap of its own for the newest program, in the place of the one
// that is there.
static bool start(Player *p, TcsGame game) {
  end_heap(p);
  p->game = game;
  program_drop(p->program);
  p->program = program_keep(p->newest);
  p->heap = tcs_heap_new(p->program->tcs, lub_api_ctx(p->app));
  if (!p->heap) {
    log_error("lub: out of memory");
    return false;
  }
  if (control_on())
    tcs_on_write(p->heap, write_line);
  game_host_begins(p->app);
  p->is_running = call(p, INITIAL_VALUES, 0);
  if (p->is_running)
    call(p, INIT, 0);
  return p->is_running;
}

// ---- What the origin says

static void forget_errors(Player *p) {
  for (int32_t i = 0; i < p->error_count; i++) {
    SDL_free((void *)p->errors[i].path);
    SDL_free((void *)p->errors[i].text);
  }
  free(p->errors);
  p->errors = NULL;
  p->error_count = 0;
  clear_text(&p->error_text);
  p->trouble = RELOAD_NONE;
}

// Of many errors, the log and the answers to --control have the first ones,
// which often are the cause of the others. The status has them all
static const int32_t MOST_TOLD = 20;

void player_refuse(Player *p, ReloadEnd end, const BuildError *errors,
                   int32_t count) {
  forget_errors(p);
  p->errors = (BuildError *)calloc((size_t)count + 1, sizeof(BuildError));
  for (int32_t i = 0; p->errors && i < count; i++) {
    const BuildError *e = &errors[i];
    p->errors[p->error_count++] = (BuildError){SDL_strdup(e->path), e->line,
                                               e->column, SDL_strdup(e->text)};
    if (i >= MOST_TOLD)
      continue;
    if (e->line > 0)
      add_text(&p->error_text, "%s(%d,%d): error: ", e->path, (int)e->line,
               (int)e->column);
    else if (e->path[0])
      add_text(&p->error_text, "%s: error: ", e->path);
    add_text(&p->error_text, "%s\n", e->text);
  }
  if (count > MOST_TOLD)
    add_text(&p->error_text, "and %d more\n", (int)(count - MOST_TOLD));
  log_error("lub: %s %s, because of this:\n%s", p->title,
            p->is_running ? "goes on as it was" : "can not start",
            text_of(&p->error_text));
  p->end = p->trouble = end;
}

static void forget_notes(Player *p) {
  for (int32_t i = 0; i < p->note_count; i++) {
    SDL_free((void *)p->notes[i].path);
    SDL_free((void *)p->notes[i].declared);
    SDL_free((void *)p->notes[i].text);
  }
  free(p->notes);
  p->notes = NULL;
  p->note_count = 0;
}

static void keep_notes(Player *p, const TcsNote *notes, int32_t count) {
  forget_notes(p);
  p->notes = (TcsNote *)calloc((size_t)count + 1, sizeof(TcsNote));
  for (int32_t i = 0; p->notes && i < count; i++)
    p->notes[p->note_count++] =
        (TcsNote){SDL_strdup(notes[i].path), notes[i].more,
                  SDL_strdup(notes[i].declared), SDL_strdup(notes[i].text)};
}

static void forget_restart(Player *p) {
  p->restart_for = 0;
  SDL_free(p->restart_why);
  p->restart_why = NULL;
}

// Why find_games does not find one. NULL without memory.
static char *why_no_game(const Player *p, const TcsProgram *program) {
  int32_t count;
  const TcsGame *games = tcs_games(program, &count);
  const char *name = asked_name(p);
  TcsGame game;
  bool are_several = find_games(p, program, &game) > 1;
  Text why = {0};
  if (!count)
    add_text(&why, "there is no game in the program, a class : IGame");
  else if (are_several)
    add_text(&why,
             "there are several classes %s : IGame, and --entry says which one "
             "to run: ",
             name);
  else if (p->entry[0])
    add_text(&why,
             "there is no class %s : IGame. The games of the program: ", name);
  else
    add_text(&why,
             "the program has several games, and none is called %s: --entry "
             "says which one to run: ",
             name);
  const char *between = "";
  for (int32_t i = 0; i < count; i++) {
    if (are_several && !is_short_for(name, &games[i]))
      continue;
    add_text(&why, "%s%s", between, games[i].name);
    between = ", ";
  }
  return why.text;
}

bool player_take(Player *p, Program *program, const char *changed,
                 uint64_t began, char **why) {
  TcsGame game;
  if (!find_running(p, program->tcs, &game) &&
      find_games(p, program->tcs, &game) != 1) {
    *why = why_no_game(p, program->tcs);
    return false;
  }
  forget_errors(p);
  program_drop(p->newest);
  p->newest = program_keep(program);
  if (!p->is_running) {
    p->restart_for = began;
    player_restart(p);
    return true;
  }
  if (!program->ops->reload(p->heap, program->tcs)) {
    // A game that ends does not start over for a change. If it asked for that,
    // App.Status would give the change as the reason of a later App.Restart,
    // which starts the newest program anyway
    if (game_host_quits(p->app))
      return true;
    SDL_Log("lub: %s: %s starts again, because its state can not go on: %s",
            changed, p->title, tcs_why(p->heap));
    p->app->restart_requested = true;
    forget_restart(p);
    p->restart_for = began;
    p->restart_why = SDL_strdup(tcs_why(p->heap));
    return true;
  }
  program_drop(p->program);
  p->program = program_keep(program);
  p->game = game;
  p->reloads++;
  p->end = RELOAD_APPLIED;
  game_host_reloaded(p->app);
  // They are the heap's, which has others after an App.Load
  int32_t count;
  const TcsNote *notes = program->ops->notes(p->heap, &count);
  keep_notes(p, notes, count);
  Text lines = {0};
  for (int32_t i = 0; i < p->note_count; i++)
    add_text(&lines, "\n%s", p->notes[i].text);
  SDL_Log("lub: reloaded %s (%.1f ms)%s", changed,
          (double)(SDL_GetTicksNS() - began) / 1e6, text_of(&lines));
  free(lines.text);
  return true;
}

void player_take_only(Player *p, Program *program, const char *name,
                      uint64_t began, char *why) {
  if (!program || !player_take(p, program, name, began, &why))
    player_refuse(p, RELOAD_FAILED,
                  &(BuildError){program ? "" : name, 0, 0,
                                why ? why : "there is no memory for it"},
                  1);
  program_drop(program);
  free(why);
}

// ---- player.h

Player *player_new(App *app, Origin *origin, const char *entry,
                   const char *module) {
  Player *p = (Player *)calloc(1, sizeof(Player));
  if (!p)
    return NULL;
  p->app = app;
  p->origin = origin;
  SDL_strlcpy(p->entry, entry, sizeof p->entry);
  path_basename_noext(module, p->name, sizeof p->name);
  SDL_strlcpy(p->title, app->opened_by ? module : "the game", sizeof p->title);
  return p;
}

void player_free(Player *p) {
  if (!p)
    return;
  end_heap(p);
  if (p->observer)
    p->observer->free(p->observer);
  program_drop(p->program);
  program_drop(p->newest);
  p->origin->free(p->origin);
  forget_errors(p);
  free(p->error_text.text);
  forget_notes(p);
  forget_restart(p);
  free(p);
}

void player_update(Player *p) {
  p->end = RELOAD_NONE;
  p->origin->update(p->origin, p);
}

bool player_frame(Player *p, float dt) {
  p->app->in_init = false;
  return p->is_running && call(p, FRAME, dt);
}

void player_restart(Player *p) {
  if (!p->newest)
    return;
  // The one that a start gives. If that is not clear, because the program got
  // another class of that name since, it is the one that runs.
  TcsGame game;
  if (find_games(p, p->newest->tcs, &game) != 1 &&
      !find_running(p, p->newest->tcs, &game)) {
    char *why = why_no_game(p, p->newest->tcs);
    player_refuse(p, RELOAD_FAILED,
                  &(BuildError){"", 0, 0, why ? why : "out of memory"}, 1);
    free(why);
    forget_restart(p);
    return;
  }
  bool is_first = !p->heap;
  p->end = start(p, game) ? RELOAD_RESTARTED : RELOAD_FAILED;
  keep_notes(p, &(TcsNote){.path = "", .declared = "", .text = p->restart_why},
             p->restart_why != NULL);
  if (!is_first && p->end == RELOAD_RESTARTED) {
    p->restarts++;
    if (p->restart_for)
      SDL_Log("lub: restarted (%.1f ms)",
              (double)(SDL_GetTicksNS() - p->restart_for) / 1e6);
    else
      SDL_Log("lub: restarted");
  }
  forget_restart(p);
}

TcsHeap *player_heap(const Player *p) { return p->is_running ? p->heap : NULL; }
Program *player_program(const Player *p) { return p->program; }

int32_t player_folders(Player *p, const char *const **out) {
  static const char *const all[] = {""};
  *out = all;
  return p->origin->folders ? p->origin->folders(p->origin, out) : 1;
}

void player_observe(Player *p, Observer *observer) { p->observer = observer; }
Observer *player_observer(const Player *p) { return p->observer; }

ReloadEnd player_end(const Player *p, const char **errors) {
  *errors = p->error_count            ? text_of(&p->error_text)
            : p->end == RELOAD_FAILED ? p->app->error // it stopped as it began
                                      : NULL;
  return p->end;
}

const char *player_unstarted(Player *p, const char **errors) {
  if (p->is_running)
    return NULL;
  *errors = p->error_count ? text_of(&p->error_text) : p->app->error;
  return p->trouble == RELOAD_BUILD_FAILED ? "its build has errors"
         : p->heap                         ? "its initial values stopped"
                                           : "there is no program";
}

PlayerStatus player_status(const Player *p) {
  return (PlayerStatus){p->is_running,  p->reloads, p->restarts,  p->errors,
                        p->error_count, p->notes,   p->note_count};
}

// ---- Where the game is

typedef struct Sites {
  char *out;
  size_t size, used;
} Sites;

static void put_site(void *context, const TcsCaller *caller, uint32_t self) {
  Sites *sites = (Sites *)context;
  if (caller->at.line <= 0) // the call into the game itself
    return;
  char id[16] = "";
  if (self)
    snprintf(id, sizeof id, "\t%u", (unsigned)self);
  int size = snprintf(sites->out + sites->used, sites->size - sites->used,
                      "%s%s:%d%s", sites->used ? "\n" : "", caller->at.path,
                      (int)caller->at.line, id);
  if (size > 0 && (size_t)size < sites->size - sites->used)
    sites->used += (size_t)size;
  else
    sites->out[sites->used] = 0; // what does not fit is left out
}

void player_call_sites(void *player, char *out, size_t size) {
  const Player *p = (const Player *)player;
  out[0] = 0;
  if (p->program && p->program->ops)
    p->program->ops->stack(p->heap, put_site, &(Sites){out, size, 0});
}

// ---- When the process crashes

// Below here no function takes memory or a lock, which may be what is broken or
// what the crash holds.

static SDL_ThreadID player_thread;

static void print(const char *text) {
#ifdef _WIN32
  _write(2, text, (unsigned)strlen(text));
#else
  ssize_t written = write(2, text, strlen(text));
  (void)written;
#endif
}

static void print_number(int32_t number) {
  char digits[12];
  char *at = digits + sizeof digits - 1;
  *at = 0;
  do
    *--at = (char)('0' + number % 10);
  while ((number /= 10) > 0);
  print(at);
}

static void print_caller(void *context, const TcsCaller *caller,
                         uint32_t self) {
  (void)context;
  (void)self;
  if (caller->at.line <= 0) // as in put_site
    return;
  print("  at ");
  print(caller->function);
  print(" (");
  print(caller->at.path);
  print(":");
  print_number(caller->at.line);
  print(")\n");
}

static void crashed(int number) {
  const Player *p = SDL_GetCurrentThreadID() == player_thread ? running : NULL;
  print("lub: crashed (signal ");
  print_number(number);
  print(p ? ") in " : ") outside of the game");
  print(p ? running_what : "");
  print("\n");
  if (p && p->program->ops)
    p->program->ops->stack(p->heap, print_caller, NULL);
  raise(number);
}

// The handler is gone while it runs, and the signal is not held back: what it
// looks at can be broken too, and a second crash has to end the process. macOS
// runs an instruction that crashes again and again while its signal is held
// back.
static void catch_crash(int number) {
#ifdef _WIN32
  signal(number, crashed);
#else
  sigaction(number,
            &(struct sigaction){.sa_handler = crashed,
                                .sa_flags = (int)SA_RESETHAND | SA_NODEFER},
            NULL);
#endif
}

void player_catch_crashes(void) {
  player_thread = SDL_GetCurrentThreadID();
  catch_crash(SIGSEGV);
  catch_crash(SIGFPE);
  catch_crash(SIGILL);
}
