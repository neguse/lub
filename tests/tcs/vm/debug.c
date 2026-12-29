// Does with a program what a debugger does: `debug [-s] <steps> <transcript>`.
// The programs are those that steps/Steps.cs wrote. Of the transcript it takes
// the lines that begin with "> ", does what they say, and writes the transcript
// anew. -s: everything that can move does so after each call.
//
//   watch [lines] [costs] [kept]   the file of the program; `watch all`: the
//                                  library too; `unwatch` ends it
//   only <path>                    leaves out other objects than this one
//   break <line>, unbreak <line>   with the line that it came to
//   pause, interrupt               before the next call
//   main                           calls Main
//   into, over, out, go, give up   when it has paused
//   stack
//   look <path>, inside <path>     a value, and what is inside of it
//   json <depth> [path], objects <depth>
//   set <path> <value>
//   lines, values, costs, kept     what has come together
//   save, load                     a state; `cut <bytes>` leaves only so many,
//                                  and `byte <at> <value>` damages one.
//                                  `load before`: the program before has saved
//                                  it
//   most <bytes>                   that a call may make; 0: no limit
//   edit                           goes on in the next program
//   notes                          what that could not keep, as data
//   heap <number>                  another one with the same program
#include "tcs_c.h"
#include "vm.h"

#include <stdio.h>
#include <stdlib.h>

enum { HEAPS = 3, PROGRAMS = 20, MOST_CALLERS = 10 };

static TcsHeap *heaps[HEAPS], *heap;
static TcsProgram *programs[PROGRAMS];
static int32_t program_count, at_program;
static TcsBytes saved;
static bool stresses;

// ---- What the program calls

#define NATIVE(name)                                                           \
  static void name(TcsHeap *of, void *into, void *const *arguments,            \
                   const TcsSignature *types)
#define UNUSED (void)of, (void)into, (void)arguments, (void)types

static void show_stack(TcsHeap *of);

NATIVE(tick) {
  UNUSED;
  tcs_vm_tick(of, *(int32_t *)arguments[0]);
}
NATIVE(ask_pause) {
  UNUSED;
  tcs_vm_pause(of);
}
NATIVE(ask_end) {
  UNUSED;
  tcs_vm_interrupt(of, "somebody has ended it");
}
NATIVE(call_back) {
  UNUSED;
  tcs_call_func(of, *(TcsFunc **)arguments[0], into, &arguments[1]);
}
NATIVE(sum_of) {
  UNUSED;
  int32_t sum = 0;
  for (int32_t i = 1; i <= *(int32_t *)arguments[1]; i++) {
    int32_t one = -1;
    void *value = &i;
    tcs_call_func(of, *(TcsFunc **)arguments[0], &one, &value);
    sum += one;
  }
  printf("the sum is %d\n", (int)sum);
  *(int32_t *)into = sum;
}
NATIVE(write_stack) {
  UNUSED;
  show_stack(of);
}

static const TcsExternal externals[] = {
    {"Host_Debugger_Tick", tick},         {"Host_Debugger_Pause", ask_pause},
    {"Host_Debugger_Interrupt", ask_end}, {"Host_Debugger_Call", call_back},
    {"Host_Debugger_Stack", write_stack}, {"Host_Debugger_Sum", sum_of},
};

static void write_line(void *host, const char *line, int32_t count) {
  (void)host;
  printf("%.*s\n", (int)count, line);
}

// ---- What is shown

static void show_caller(void *context, const TcsCaller *caller, uint32_t self) {
  int32_t *number = context;
  printf("%d %s %d:%d", (int)(*number)++, caller->function,
         (int)caller->at.line, (int)caller->at.column);
  if (self)
    printf(" of %u", (unsigned)self);
  puts("");
}

static void show_stack(TcsHeap *of) {
  int32_t number = 0;
  tcs_vm_stack(of, show_caller, &number);
}

static void show_result(bool is_good) {
  if (is_good) {
    puts("done");
  } else if (tcs_vm_is_paused(heap)) {
    printf("paused at ");
    show_stack(heap);
  } else {
    const TcsStop *stop = tcs_stopped(heap);
    if (!stop) {
      puts("nothing has paused");
      return;
    }
    printf("stopped: %s\n", stop->text);
    int32_t count = stop->caller_count;
    for (int32_t i = 0; i < count && i < MOST_CALLERS; i++)
      printf("  at %s %d:%d\n", stop->callers[i].function,
             (int)stop->callers[i].at.line, (int)stop->callers[i].at.column);
    if (count > MOST_CALLERS)
      printf("  and %d more\n", (int)(count - MOST_CALLERS));
  }
}

static void show_node(void *context, const TcsNode *node) {
  (void)context;
  if (!node->type[0]) {
    printf("%s has %d in %s\n", node->path, (int)node->count, node->file);
    return;
  }
  printf("%s = %s (%s)", node->path, node->text, node->type);
  if (node->id)
    printf(" id %u", (unsigned)node->id);
  puts("");
}

static void why_not(bool is_good) {
  if (!is_good)
    printf("no: %s\n", tcs_why(heap));
}

static void show_object(void *context, const TcsNode *node) {
  (void)context;
  printf("%s (%s) id %u\n", node->path, node->type, (unsigned)node->id);
}

static void show_json(const char *what) {
  const char *path = strchr(what, ' ');
  TcsBytes json = {0};
  why_not(tcs_write_json(heap, path ? path + 1 : "", atoi(what), 5, &json));
  if (json.size)
    printf("%s\n", (const char *)json.bytes);
  free(json.bytes);
}

static void show_line(void *context, const TcsLine *line) {
  int32_t *count = context;
  printf("%s%d", (*count)++ ? " " : "", (int)line->line);
}

static void show_cost(void *context, const TcsLine *line) {
  (void)context;
  printf("%d: %d microseconds, %d things%s\n", (int)line->line,
         (int)line->microseconds, (int)line->made,
         line->bytes < 16 * (uint64_t)line->made ? ", too few bytes" : "");
}

static void show_kept(void *context, const TcsKept *kept) {
  (void)context;
  printf("%d: %d things in %s%s\n", (int)kept->line, (int)kept->count,
         kept->holder,
         kept->bytes < 16 * (uint64_t)kept->count ? ", too few bytes" : "");
}

typedef struct Values {
  char *lines[1000];
  int32_t count;
} Values;

static void add_value(void *context, const TcsValue *value) {
  Values *values = context;
  char text[500];
  snprintf(text, sizeof text, "%d:%d %s = %s", (int)value->at.line,
           (int)value->at.column, value->name, value->text);
  if (values->count < 1000)
    values->lines[values->count++] = strdup(text);
}

static int by_place(const void *a, const void *b) {
  const char *one = *(char *const *)a, *other = *(char *const *)b;
  int line = 0, column = 0, other_line = 0, other_column = 0;
  sscanf(one, "%d:%d", &line, &column);
  sscanf(other, "%d:%d", &other_line, &other_column);
  return line != other_line       ? line - other_line
         : column != other_column ? column - other_column
                                  : strcmp(one, other);
}

static void show_values(void) {
  Values values = {.count = 0};
  tcs_vm_take_values(heap, add_value, &values);
  qsort(values.lines, (size_t)values.count, sizeof(char *), by_place);
  for (int32_t i = 0; i < values.count; i++) {
    puts(values.lines[i]);
    free(values.lines[i]);
  }
}

// ---- Commands

static TcsHeap *open_heap(void) {
  TcsHeap *made = tcs_heap_new(programs[at_program], NULL);
  tcs_on_write(made, write_line);
  tcs_stress(made, stresses);
  if (!tcs_start(made))
    printf("no start: %s\n", tcs_stopped(made)->text);
  return made;
}

static void edit(void) {
  if (++at_program >= program_count) {
    puts("there is no further program");
    exit(2);
  }
  for (int32_t i = 0; i < HEAPS; i++) {
    if (!heaps[i])
      continue;
    bool is_good = tcs_vm_reload(heaps[i], programs[at_program]);
    int32_t count;
    const TcsNote *notes = tcs_vm_notes(heaps[i], &count);
    for (int32_t k = 0; is_good && heaps[i] == heap && k < count; k++)
      puts(notes[k].text);
    if (!is_good)
      printf("again: %s\n", tcs_why(heaps[i]));
  }
}

static void show_notes(void) {
  int32_t count;
  const TcsNote *notes = tcs_vm_notes(heap, &count);
  for (int32_t i = 0; i < count; i++)
    printf("%s and %d more: %s\n", notes[i].path, (int)notes[i].more,
           notes[i].declared[0] ? notes[i].declared : "of the library");
}

static void watch(const char *what) {
  const char *paths[] = {strstr(what, "all") ? "" : "Cave.cs"};
  int32_t watches = (strstr(what, "lines") ? TCS_LINES : 0) |
                    (strstr(what, "costs") ? TCS_COSTS : 0) |
                    (strstr(what, "kept") ? TCS_KEPT : 0);
  if (!tcs_vm_watch(heap, paths, 1, watches))
    puts("no");
}

static bool is(const char *line, const char *name, const char **rest) {
  size_t length = strlen(name);
  if (strncmp(line, name, length) != 0 || (line[length] && line[length] != ' '))
    return false;
  *rest = line + length + (line[length] == ' ');
  return true;
}

static void obey(const char *line) {
  const char *rest = "";
  int32_t count = 0;
  if (is(line, "watch", &rest)) {
    watch(rest);
  } else if (is(line, "unwatch", &rest)) {
    if (!tcs_vm_watch(heap, NULL, 0, 0))
      puts("no");
  } else if (is(line, "only", &rest)) {
    tcs_vm_watch_only(heap, rest[0] ? tcs_watch_at(heap, rest) : 0);
  } else if (is(line, "break", &rest) || is(line, "unbreak", &rest)) {
    printf("line %d\n",
           (int)tcs_vm_break(heap, "Cave.cs", atoi(rest), line[0] == 'b'));
  } else if (is(line, "pause", &rest)) {
    tcs_vm_pause(heap);
  } else if (is(line, "interrupt", &rest)) {
    tcs_vm_interrupt(heap, "somebody has ended it");
  } else if (is(line, "main", &rest)) {
    show_result(tcs_main(heap));
  } else if (is(line, "go", &rest)) {
    show_result(tcs_vm_go_on(heap, TCS_GO));
  } else if (is(line, "into", &rest)) {
    show_result(tcs_vm_go_on(heap, TCS_INTO));
  } else if (is(line, "over", &rest)) {
    show_result(tcs_vm_go_on(heap, TCS_OVER));
  } else if (is(line, "out", &rest)) {
    show_result(tcs_vm_go_on(heap, TCS_OUT));
  } else if (is(line, "give up", &rest)) {
    tcs_vm_give_up(heap);
  } else if (is(line, "stack", &rest)) {
    show_stack(heap);
  } else if (is(line, "look", &rest)) {
    why_not(tcs_look_at(heap, rest, show_node, NULL));
  } else if (is(line, "inside", &rest)) {
    why_not(tcs_look(heap, rest, 0, 100, show_node, NULL));
  } else if (is(line, "json", &rest)) {
    show_json(rest);
  } else if (is(line, "objects", &rest)) {
    why_not(tcs_objects(heap, atoi(rest), 5, show_object, NULL));
  } else if (is(line, "set", &rest)) {
    const char *end = strchr(rest, ' ');
    char path[200];
    snprintf(path, sizeof path, "%.*s", (int)(end - rest), rest);
    why_not(tcs_set(heap, path, end + 1));
  } else if (is(line, "lines", &rest)) {
    tcs_vm_take_lines(heap, show_line, &count);
    puts("");
  } else if (is(line, "values", &rest)) {
    show_values();
  } else if (is(line, "costs", &rest)) {
    tcs_vm_take_costs(heap, show_cost, NULL);
  } else if (is(line, "kept", &rest)) {
    tcs_vm_take_kept(heap, show_kept, NULL);
  } else if (is(line, "save", &rest)) {
    why_not(tcs_save(heap, &saved));
  } else if (is(line, "cut", &rest)) {
    saved.size = (size_t)atoi(rest);
  } else if (is(line, "byte", &rest)) {
    char *value;
    size_t at = (size_t)strtol(rest, &value, 10);
    if (at < saved.size)
      saved.bytes[at] = (uint8_t)atoi(value);
  } else if (is(line, "load before", &rest)) {
    why_not(tcs_vm_load_state(heap, programs[at_program - 1], saved.bytes,
                              saved.size));
  } else if (is(line, "load", &rest)) {
    why_not(tcs_load(heap, saved.bytes, saved.size));
  } else if (is(line, "most", &rest)) {
    heap->new_most = (size_t)atoi(rest);
  } else if (is(line, "edit", &rest)) {
    edit();
  } else if (is(line, "notes", &rest)) {
    show_notes();
  } else if (is(line, "heap", &rest)) {
    int32_t number = atoi(rest) - 1;
    if (!heaps[number])
      heaps[number] = open_heap();
    heap = heaps[number];
  } else {
    puts("there is no such command");
    exit(2);
  }
}

// ---- The files

static void read_programs(FILE *file) {
  size_t own, whole;
  while (fscanf(file, "step %zu %zu", &own, &whole) == 2) {
    fgetc(file);
    uint8_t *bytes = malloc(own + whole + 1);
    if (fread(bytes, 1, own + whole, file) != own + whole)
      exit(2);
    char *why = NULL;
    TcsProgram *program =
        program_count
            ? tcs_vm_patch(programs[program_count - 1], bytes, own, &why)
            : tcs_vm_load(bytes, own, externals,
                          sizeof externals / sizeof *externals, &why);
    free(bytes);
    if (!program) {
      puts(why);
      exit(2);
    }
    programs[program_count++] = program;
  }
}

int main(int argc, char **argv) {
  stresses = argc > 3;
  setvbuf(stdout, NULL, _IOLBF, 0); // A sanitizer ends the program at once.
  FILE *steps = fopen(argv[argc - 2], "rb"),
       *transcript = fopen(argv[argc - 1], "rb");
  if (!steps || !transcript)
    return 2;
  read_programs(steps);
  fclose(steps);
  heap = heaps[0] = open_heap();
  char line[1000];
  while (fgets(line, sizeof line, transcript)) {
    if (strncmp(line, "> ", 2) != 0)
      continue;
    line[strcspn(line, "\n")] = 0;
    puts(line);
    obey(line + 2);
    if (!tcs_vm_is_paused(heap) && !tcs_heap_check(heap))
      puts("the heap is broken");
  }
  fclose(transcript);
  for (int32_t i = 0; i < HEAPS; i++)
    if (heaps[i])
      tcs_heap_free(heaps[i]);
  for (int32_t i = 0; i < program_count; i++)
    tcs_vm_unload(programs[i]);
  free(saved.bytes);
  return 0;
}
