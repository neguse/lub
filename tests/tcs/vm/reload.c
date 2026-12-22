// Takes a program through its edits, as steps/Steps.cs has written them down:
// `reload [-v] <file>`. -v prints what the writer is told and what Main prints.
//
// After each step the program that the Patches made has to be the same as the
// one that a new Session made, and it has to do the same from a fresh start.
// The state of the running program goes on in three ways that have to come to
// the same: tcs_vm_reload, a saved state loaded into the new program, and a
// state that went through the programs of the new Sessions, which only the
// names connect.
#include "vm.h"

#include <signal.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/time.h>

extern const TcsExternal toy_externals[];
extern const int32_t toy_external_count;

enum {
  LONGEST = 1500,     // milliseconds that a call may take
  MOST_NEW = 1 << 26, // bytes that a call may make
  MOST_PRINTED = 1 << 22,
  MOST_THINGS = 1 << 16 // that are compared
};

static const char *file_name;
static int step_number, failures;

#define FAIL(...)                                                              \
  (failures++, printf("FAIL %s, step %d: ", file_name, step_number),           \
   printf(__VA_ARGS__), printf("\n"))

// ---- Text

typedef struct Text {
  char *all;
  size_t size, space;
} Text;

static void put_bytes(Text *into, const char *bytes, size_t size) {
  if (into->size + size + 1 > into->space) {
    into->space = (into->size + size) * 2 + 256;
    into->all = realloc(into->all, into->space);
  }
  memcpy(into->all + into->size, bytes, size);
  into->size += size;
  into->all[into->size] = 0;
}
static void put(Text *into, const char *format, ...) {
  char text[2000];
  va_list values;
  va_start(values, format);
  int size = vsnprintf(text, sizeof text, format, values);
  va_end(values);
  put_bytes(into, text,
            size < (int)sizeof text ? (size_t)size : sizeof text - 1);
}
static const char *text_of(const Text *text) {
  return text->all ? text->all : "";
}

// Both, from the first line in which they differ.
static void show(const char *what, const char *a, const char *b) {
  const char *line = a;
  int32_t at = 0;
  while (a[at] && a[at] == b[at])
    if (a[at++] == '\n')
      line = a + at;
  FAIL("%s\n  <%.300s>\n  <%.300s>", what, line, b + (line - a));
}

// ---- A program that runs

typedef struct Run {
  int calls; // for engine.c: first
  TcsHeap *heap;
  const TcsProgram *program;
  bool has_begun; // the game
  Text printed;
} Run;

// A call has met a limit of this test, LONGEST or MOST_NEW. Where in the
// program that happens hangs on the machine and on what the heap has held.
static volatile sig_atomic_t was_cut;
static TcsHeap *volatile running;

static void too_long(int signal) {
  (void)signal;
  was_cut = 1;
  if (running)
    tcs_vm_interrupt(running, "too long");
}

static void take_line(void *host, const char *line, int32_t count) {
  Run *run = host;
  if (run->printed.size > MOST_PRINTED)
    return;
  put_bytes(&run->printed, line, (size_t)count);
  put_bytes(&run->printed, "\n", 1);
}

static void set_clock(TcsHeap *heap, int milliseconds) {
  running = heap;
  setitimer(ITIMER_VIRTUAL,
            &(struct itimerval){
                .it_value = {milliseconds / 1000, milliseconds % 1000 * 1000}},
            NULL);
}

static void open_run(Run *run, const TcsProgram *program) {
  *run = (Run){.program = program};
  run->heap = tcs_heap_new(program, run);
  tcs_on_write(run->heap, take_line);
  run->heap->new_most = MOST_NEW;
}

static void close_run(Run *run) {
  tcs_heap_free(run->heap);
  free(run->printed.all);
  *run = (Run){0};
}

static void say_stop(Run *run) {
  const TcsStop *stop = tcs_stopped(run->heap);
  if (strcmp(stop->text, "out of memory") == 0)
    was_cut = 1;
  put(&run->printed, "stopped: %s\n", stop->text);
  for (int32_t i = 0; i < stop->caller_count && i < 20; i++)
    put(&run->printed, "  at %s:%d:%d %s\n", stop->callers[i].at.path,
        (int)stop->callers[i].at.line, (int)stop->callers[i].at.column,
        stop->callers[i].function);
}

static bool start(Run *run) {
  set_clock(run->heap, LONGEST);
  bool is_good = tcs_start(run->heap);
  set_clock(NULL, 0);
  if (!is_good)
    say_stop(run);
  return is_good;
}

// One call of Main, or of the first game.
static void play(Run *run) {
  run->printed.size = 0;
  put_bytes(&run->printed, "", 0);
  int32_t games = 0;
  const TcsGame *game = tcs_games(run->program, &games);
  bool is_good = true;
  set_clock(run->heap, LONGEST);
  if (tcs_has_main(run->program)) {
    is_good = tcs_main(run->heap);
  } else if (games > 0) {
    is_good = run->has_begun ? tcs_game_frame(run->heap, game, 0.125f)
                             : tcs_game_make(run->heap, game) &&
                                   tcs_game_init(run->heap, game);
    run->has_begun = true;
  }
  set_clock(NULL, 0);
  if (!is_good)
    say_stop(run);
  if (!tcs_heap_check(run->heap))
    FAIL("the heap is broken");
}

// ---- The state as text, without a word about numbers and places in memory:
// things are counted as they are met, statics and fields go by their names.

typedef struct Dump {
  TcsHeap *heap;
  Text text;
  void **things;
  int32_t count;
  int32_t *rows; // of things, by their addresses
} Dump;
enum { ROWS = MOST_THINGS * 4 };

static int32_t number_of(Dump *dump, void *thing) {
  uint32_t at = (uint32_t)((uintptr_t)thing >> 3) * 2654435761u;
  for (;; at++) {
    int32_t *row = &dump->rows[at % ROWS];
    if (*row && dump->things[*row - 1] == thing)
      return *row;
    if (*row)
      continue;
    if (dump->count == MOST_THINGS)
      return 0;
    dump->things[dump->count] = thing;
    return *row = ++dump->count;
  }
}

// Behind so much text nothing more is looked at. A tree that holds the same
// tree on both sides is small, and as text it is not.
enum { MOST_TEXT = 1 << 22 };

static void dump_value(Dump *dump, const TcsType *type, const char *at) {
  Text *text = &dump->text;
  if (text->size > MOST_TEXT)
    return;
  void *pointer;
  int32_t number;
  int64_t wide;
  float half;
  double whole;
  switch (type->kind) {
  case TCS_NONE:
    return;
  case TCS_BOOL:
  case TCS_BYTE:
    put(text, "%d", *(const uint8_t *)at);
    return;
  case TCS_INT:
    memcpy(&number, at, 4);
    put(text, "%d", (int)number);
    return;
  case TCS_LONG:
    memcpy(&wide, at, 8);
    put(text, "%lld", (long long)wide);
    return;
  case TCS_FLOAT:
    memcpy(&half, at, 4);
    put(text, "%a", (double)half);
    return;
  case TCS_DOUBLE:
    memcpy(&whole, at, 8);
    put(text, "%a", whole);
    return;
  case TCS_STRING:
    memcpy(&pointer, at, sizeof pointer);
    put(text, "\"");
    put_bytes(text, ((TcsString *)pointer)->bytes,
              (size_t)((TcsString *)pointer)->count);
    put(text, "\"");
    return;
  case TCS_ENUM:
    memcpy(&number, at, 4);
    for (int32_t i = 0; i < type->member_count; i++)
      if (type->members[i].number == number) {
        put(text, "%s", type->members[i].name);
        return;
      }
    put(text, "(%d)", (int)number);
    return;
  case TCS_VALUE:
    put(text, "(");
    for (int32_t i = 0; i < type->member_count; i++) {
      put(text, i ? ", %s: " : "%s: ", type->members[i].name);
      dump_value(dump, type->members[i].type, at + type->members[i].offset);
    }
    put(text, ")");
    return;
  case TCS_MAYBE:
    if (tcs_is_pointer(type->of)) {
      memcpy(&pointer, at, sizeof pointer);
      number = pointer != NULL;
    } else {
      memcpy(&number, at, 4);
    }
    if (number)
      dump_value(dump, type->of, at + type->members[0].offset);
    else
      put(text, "null");
    return;
  case TCS_UNION: {
    memcpy(&number, at, 4);
    const TcsMember *member = &type->members[number];
    at += member->offset;
    put(text, "%s ", member->name);
    if (member->is_boxed) {
      memcpy(&pointer, at, sizeof pointer);
      at = pointer;
    }
    dump_value(dump, member->type, at);
    return;
  }
  default:
    memcpy(&pointer, at, sizeof pointer);
    put(text, "#%d", (int)number_of(dump, pointer));
  }
}

static int by_name(const void *a, const void *b) {
  const TcsMember *one = *(const TcsMember *const *)a,
                  *other = *(const TcsMember *const *)b;
  return strcmp(one->name, other->name);
}
static int by_static_name(const void *a, const void *b) {
  const TcsStatic *one = *(const TcsStatic *const *)a,
                  *other = *(const TcsStatic *const *)b;
  return strcmp(one->name, other->name);
}

static void dump_thing(Dump *dump, int32_t number) {
  const char *at = dump->things[number];
  const TcsType *type = tcs_type_of(at);
  // One way to go on can keep what was taken out of a container.
  tcs_tidy(TCS_BLOCK(at) + 1);
  put(&dump->text, "#%d %s", (int)number + 1, type->name);
  if (type->kind == TCS_LIST) {
    const TcsList *list = (const TcsList *)(const void *)at;
    for (int32_t i = 0; i < list->count; i++) {
      put(&dump->text, i ? ", " : " [");
      dump_value(dump, type->of,
                 (const char *)list->items + (size_t)i * type->of->size);
    }
    put(&dump->text, "]\n");
    return;
  }
  // 0 as long as nobody has asked for it.
  put(&dump->text, " id %d", (int)TCS_BLOCK(at)->id);
  const TcsMember **fields =
      malloc(((size_t)type->member_count + 1) * sizeof *fields);
  for (int32_t i = 0; i < type->member_count; i++)
    fields[i] = &type->members[i];
  qsort(fields, (size_t)type->member_count, sizeof *fields, by_name);
  for (int32_t i = 0; i < type->member_count; i++) {
    put(&dump->text, " %s: ", fields[i]->name);
    dump_value(dump, fields[i]->type, at + fields[i]->offset);
  }
  put(&dump->text, "\n");
  free(fields);
}

static char *dumped(TcsHeap *heap) {
  Dump dump = {.heap = heap,
               .things = calloc(MOST_THINGS, sizeof(void *)),
               .rows = calloc(ROWS, sizeof(int32_t))};
  const TcsProgram *program = heap->program;
  const TcsStatic **statics =
      malloc(((size_t)program->static_count + 1) * sizeof *statics);
  for (int32_t i = 0; i < program->static_count; i++)
    statics[i] = &program->statics[i];
  qsort(statics, (size_t)program->static_count, sizeof *statics,
        by_static_name);
  for (int32_t i = 0; i < program->static_count; i++) {
    if (!statics[i]->name[0])
      continue;
    put(&dump.text, "%s %s: ", statics[i]->type->name, statics[i]->name);
    dump_value(&dump, statics[i]->type, heap->statics + statics[i]->offset);
    put(&dump.text, "\n");
  }
  for (int32_t i = 0; i < dump.count; i++)
    dump_thing(&dump, i);
  free(statics);
  free(dump.things);
  free(dump.rows);
  return dump.text.all ? dump.text.all : calloc(1, 1);
}

static void same_state(const char *what, TcsHeap *a, TcsHeap *b) {
  char *one = dumped(a), *other = dumped(b);
  if (strcmp(one, other) != 0)
    show(what, one, other);
  free(one);
  free(other);
}

// ---- The types as text, by their names

static int by_line(const void *a, const void *b) {
  return strcmp(*(char *const *)a, *(char *const *)b);
}

static char *types_of(const TcsProgram *program) {
  char **lines = malloc(((size_t)program->type_count + 1) * sizeof *lines);
  int32_t count = 0;
  for (int32_t i = 0; i < program->type_count; i++) {
    const TcsType *type = &program->types[i];
    if (!program_of(program)->shapes[i]->name[0])
      continue; // It is gone, though the state may still stand in its table.
    Text line = {0};
    put(&line, "%s kind %d size %d %d %d%s%s:", type->name, (int)type->kind,
        (int)type->size, (int)type->align,
        type->kind == TCS_CLASS ? 0 : (int)type->object_size,
        type->has_pointers ? " with pointers " : " ",
        type->of ? type->of->name : "");
    const TcsMember **members =
        malloc(((size_t)type->member_count + 1) * sizeof *members);
    for (int32_t k = 0; k < type->member_count; k++)
      members[k] = &type->members[k];
    bool by_names = type->kind == TCS_CLASS || type->kind == TCS_INTERFACE;
    if (by_names)
      qsort(members, (size_t)type->member_count, sizeof *members, by_name);
    for (int32_t k = 0; k < type->member_count; k++)
      put(&line, " %s %s %d %d %d", members[k]->name,
          members[k]->type ? members[k]->type->name : "",
          by_names ? 0 : (int)members[k]->offset, (int)members[k]->number,
          members[k]->is_boxed);
    free(members);
    lines[count++] = line.all;
  }
  qsort(lines, (size_t)count, sizeof *lines, by_line);
  Text all = {0};
  for (int32_t i = 0; i < count; i++) {
    put_bytes(&all, lines[i], strlen(lines[i]));
    put(&all, "\n");
    free(lines[i]);
  }
  free(lines);
  return all.all;
}

// ---- A step

typedef enum Told {
  FOR_WRITER, // what the log says
  AS_IT_IS,   // all of the notes
  NO_PLACES,  // which of many is the first one depends on the numbers of the
              // statics
} Told;

// The notes of the heap, a line for each.
static char *notes_of(TcsHeap *heap, Told told) {
  int32_t count;
  const TcsNote *notes = tcs_vm_notes(heap, &count);
  char **lines = calloc((size_t)count + 1, sizeof *lines);
  for (int32_t i = 0; i < count; i++) {
    const TcsNote *note = &notes[i];
    size_t at = strlen(note->path);
    if (strncmp(note->text, note->path, at) != 0)
      FAIL("a note about %s says: %s", note->path, note->text);
    if (note->more > 0)
      at = (size_t)(strchr(note->text + at, ':') - note->text);
    Text line = {0};
    if (told == AS_IT_IS)
      put(&line, "%d more ", (int)note->more);
    if (told == NO_PLACES)
      put(&line, "%d times ", (int)note->more + 1);
    if (told != FOR_WRITER)
      put(&line, "[%s] ", note->declared);
    const char *text = told == NO_PLACES ? note->text + at : note->text;
    put_bytes(&line, text, strlen(text));
    put_bytes(&line, "\n", 1);
    lines[i] = line.all;
  }
  if (told == NO_PLACES)
    qsort(lines, (size_t)count, sizeof *lines, by_line);
  Text all = {0};
  put_bytes(&all, "", 0);
  for (int32_t i = 0; i < count; i++) {
    put_bytes(&all, lines[i], strlen(lines[i]));
    free(lines[i]);
  }
  free(lines);
  return all.all;
}

static void same_text(const char *what, const char *a, const char *b) {
  if (strcmp(a, b) != 0)
    show(what, a, b);
}

static void same_notes(const char *what, TcsHeap *a, TcsHeap *b, Told told) {
  char *one = notes_of(a, told), *other = notes_of(b, told);
  same_text(what, one, other);
  free(one);
  free(other);
}

typedef struct Two {
  TcsProgram *own, *fresh; // by the Patches, and by a new Session
} Two;

// Whether both programs do the same from a fresh start. false when that met a
// limit.
static bool same_start(const Two *now) {
  Run a, b;
  was_cut = 0;
  open_run(&a, now->own);
  open_run(&b, now->fresh);
  bool a_good = start(&a), b_good = start(&b);
  for (int i = 0; i < 2 && a_good && b_good; i++) {
    play(&a);
    play(&b);
    if (!was_cut)
      same_text("it prints something else than a new one", text_of(&a.printed),
                text_of(&b.printed));
  }
  if (!was_cut)
    same_text("it starts in another way than a new one", text_of(&a.printed),
              text_of(&b.printed));
  if (!was_cut && a_good && b_good)
    same_state("it has another state than a new one", a.heap, b.heap);
  close_run(&a);
  close_run(&b);
  return !was_cut;
}

static void begin_again(Run *run, const TcsProgram *program) {
  if (run->heap)
    close_run(run);
  open_run(run, program);
  if (!start(run)) {
    close_run(run);
    return;
  }
  play(run);
}

// The state as the writer of the game sees it.
static void write_all(TcsHeap *heap, TcsBytes *into) {
  if (!tcs_write_json(heap, "", 5, 1000, into))
    FAIL("the state can not be shown: %s", tcs_why(heap));
}

static void go_on(Run *run, const Two *was, const Two *now, bool says) {
  TcsBytes seen = {0}, before = {0}, between = {0}, after = {0};
  write_all(run->heap, &seen);
  tcs_save(run->heap, &before);
  Run through, loaded, named;
  open_run(&through, was->fresh);
  open_run(&loaded, now->own);
  open_run(&named, now->fresh);
  loaded.calls = named.calls = run->calls;
  loaded.has_begun = named.has_begun = run->has_begun;

  if (!tcs_vm_load_state(through.heap, was->own, before.bytes, before.size))
    FAIL("a state does not go to the same program: %s", tcs_why(through.heap));
  else
    same_state("a state is another one in the same program", run->heap,
               through.heap);
  int32_t about_nothing;
  const TcsNote *notes = tcs_vm_notes(through.heap, &about_nothing);
  if (about_nothing)
    FAIL("notes about nothing: %s", notes[0].text);
  tcs_save(through.heap, &between);

  bool by_load =
      tcs_vm_load_state(loaded.heap, was->own, before.bytes, before.size);
  bool by_name =
      tcs_vm_load_state(named.heap, was->fresh, between.bytes, between.size);
  bool is_good = tcs_vm_reload(run->heap, now->own);
  if (is_good != by_load || is_good != by_name)
    FAIL("it goes on in one way and not in another: %d %d %d\n  %s\n  %s\n  %s",
         is_good, by_load, by_name, is_good ? "" : tcs_why(run->heap),
         by_load ? "" : tcs_why(loaded.heap),
         by_name ? "" : tcs_why(named.heap));
  if (is_good && by_load && by_name) {
    run->program = now->own;
    if (says) {
      char *notes_now = notes_of(run->heap, FOR_WRITER);
      fputs(notes_now, stdout);
      free(notes_now);
    }
    if (!tcs_heap_check(run->heap) || !tcs_heap_check(loaded.heap) ||
        !tcs_heap_check(named.heap))
      FAIL("the heap is broken");
    same_notes("other notes from a saved state", run->heap, loaded.heap,
               AS_IT_IS);
    same_notes("the notes are others", run->heap, named.heap, NO_PLACES);
    same_state("a saved state is another one", run->heap, loaded.heap);
    same_state("a state that went by names is another one", run->heap,
               named.heap);
    was_cut = 0;
    tcs_stress(loaded.heap, true);
    play(run);
    play(&loaded);
    play(&named);
    if (says)
      fputs(text_of(&run->printed), stdout);
    if (!was_cut) {
      same_text("a saved state goes on in another way", text_of(&run->printed),
                text_of(&loaded.printed));
      same_text("a state that went by names goes on in another way",
                text_of(&run->printed), text_of(&named.printed));
      same_state("a saved state has become another one", run->heap,
                 loaded.heap);
      same_state("a state that went by names has become another one", run->heap,
                 named.heap);
    }
  } else if (!is_good) {
    if (says)
      printf("again: %s\n", tcs_why(run->heap));
    write_all(run->heap, &after);
    if (after.size != seen.size ||
        memcmp(after.bytes, seen.bytes, after.size) != 0)
      FAIL("the state has changed, though it did not go on");
    play(run);
    if (says)
      fputs(text_of(&run->printed), stdout);
    begin_again(run, now->own);
  }
  close_run(&through);
  close_run(&loaded);
  close_run(&named);
  free(seen.bytes);
  free(before.bytes);
  free(between.bytes);
  free(after.bytes);
}

static TcsProgram *taken(TcsProgram *program, char *why, const char *what) {
  if (!program)
    FAIL("%s: %s", what, why ? why : "out of memory");
  free(why);
  return program;
}

int main(int argc, char **argv) {
  bool says = argc > 2;
  file_name = argv[argc - 1];
  setvbuf(stdout, NULL, _IOLBF, 0); // A sanitizer ends the program at once.
  signal(SIGVTALRM, too_long);
  FILE *file = fopen(file_name, "rb");
  if (!file) {
    perror(file_name);
    return 2;
  }
  Two was = {0};
  Run run = {0};
  size_t own, whole;
  while (failures == 0 && fscanf(file, "step %zu %zu", &own, &whole) == 2) {
    fgetc(file);
    uint8_t *bytes = malloc(own + whole + 1);
    step_number++;
    if (fread(bytes, 1, own + whole, file) != own + whole) {
      printf("%s ends within step %d\n", file_name, step_number);
      return 2;
    }
    char *why = NULL;
    TcsProgram *program = was.own ? tcs_vm_patch(was.own, bytes, own, &why)
                                  : tcs_vm_load(bytes, own, toy_externals,
                                                toy_external_count, &why);
    Two now;
    now.own = taken(program, why, "a patch is refused");
    why = NULL;
    program = tcs_vm_load(bytes + own, whole, toy_externals, toy_external_count,
                          &why);
    now.fresh = taken(program, why, "a program is refused");
    free(bytes);
    if (!now.own || !now.fresh)
      return 1;
    char *one = types_of(now.own), *other = types_of(now.fresh);
    same_text("a type is another one than in a new program", one, other);
    free(one);
    free(other);
    if (!same_start(&now)) {
      if (run.heap)
        close_run(&run);
    } else if (!run.heap) {
      begin_again(&run, now.own);
    } else {
      go_on(&run, &was, &now, says);
    }
    // The program that was goes only now: what is alive must not need it.
    if (was.own) {
      tcs_vm_unload(was.own);
      tcs_vm_unload(was.fresh);
    }
    was = now;
  }
  fclose(file);
  if (run.heap)
    close_run(&run);
  if (was.own) {
    tcs_vm_unload(was.own);
    tcs_vm_unload(was.fresh);
  }
  if (step_number == 0)
    FAIL("no steps");
  return failures ? 1 : 0;
}
