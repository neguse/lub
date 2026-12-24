// Damages programs, patches and saved states, and looks at what the VM makes of
// them: `damage <steps> <first round> <rounds>`. The programs are those that
// steps/Steps.cs wrote. `damage <patches>` takes what steps/Wrong.cs wrote, one
// after another, runs it, and prints what the VM says to each.
//
// Bytes that are damaged are refused, or they are another program or state,
// which then runs, is looked at and is changed like any other. Nothing but the
// sanitizers and tcs_heap_check says what is wrong. Every round is one of its
// own, so `damage <steps> <round> 1` does it again.
#include "vm.h"

#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <sys/time.h>

enum {
  LONGEST = 100,      // milliseconds that a call may take
  MOST_NEW = 1 << 22, // bytes that a call may make
  PROGRAMS = 200
};

typedef struct Bytes {
  uint8_t *all;
  size_t size;
} Bytes;

static const char *file_name;
static long round_number;
static uint32_t dice;

static Bytes patches[PROGRAMS], modules[PROGRAMS];
static TcsProgram *programs[PROGRAMS];
static int program_count;
static long taken, refused, ran, stopped;

// ---- Chance

static uint32_t throw_dice(uint32_t below) {
  dice ^= dice << 13;
  dice ^= dice >> 17;
  dice ^= dice << 5;
  return below ? dice % below : 0;
}

static uint8_t some_byte(uint8_t was) {
  static const uint8_t usual[] = {0, 1, 2, 3, 0x7E, 0x7F, 0x80, 0xFE, 0xFF};
  switch (throw_dice(5)) {
  case 0:
    return (uint8_t)throw_dice(256);
  case 1:
    return was ^ (uint8_t)(1 << throw_dice(8));
  case 2:
    return (uint8_t)(was + 1);
  case 3:
    return (uint8_t)(was - 1);
  default:
    return usual[throw_dice(sizeof usual)];
  }
}

static void make_gap(Bytes *it, size_t at, size_t length) {
  memmove(it->all + at + length, it->all + at, it->size - at);
  it->size += length;
}

enum { MOST_DAMAGE = 3, LONGEST_GAP = 8 };

// Its own memory, which ends where the bytes end.
static Bytes damaged(Bytes of) {
  Bytes it = {malloc(of.size + MOST_DAMAGE * LONGEST_GAP), of.size};
  memcpy(it.all, of.all, of.size);
  for (uint32_t i = 0, count = 1 + throw_dice(MOST_DAMAGE);
       i < count && it.size; i++) {
    size_t at = throw_dice((uint32_t)it.size);
    size_t length = 1 + throw_dice(LONGEST_GAP),
           from = throw_dice((uint32_t)it.size);
    switch (throw_dice(12)) {
    case 0: // less
      if (at + length > it.size)
        length = it.size - at;
      memmove(it.all + at, it.all + at + length, it.size - at - length);
      it.size -= length;
      break;
    case 1: // more
      make_gap(&it, at, length);
      for (size_t k = 0; k < length; k++)
        it.all[at + k] = some_byte(0);
      break;
    case 2: // from elsewhere
      if (at + length <= it.size && from + length <= it.size)
        memmove(it.all + at, it.all + from, length);
      break;
    case 3: // a number becomes a large one, or one that is too large
      make_gap(&it, at, length);
      memset(it.all + at, 0xFF, length);
      break;
    case 4: // cut off
      if (throw_dice(4) == 0)
        it.size = at;
      break;
    default:
      it.all[at] = some_byte(it.all[at]);
    }
  }
  it.all = realloc(it.all, it.size ? it.size : 1);
  return it;
}

// ---- A program that runs

static TcsHeap *volatile running;

static void too_long(int signal) {
  (void)signal;
  if (running)
    tcs_vm_interrupt(running, "too long");
}

static void set_clock(TcsHeap *heap) {
  running = heap;
  int time = heap ? LONGEST * 1000 : 0;
  setitimer(ITIMER_VIRTUAL, &(struct itimerval){.it_value = {0, time}}, NULL);
}

static void take_line(void *host, const char *line, int32_t count) {
  (void)host, (void)line, (void)count;
}
static void take_node(void *context, const TcsNode *node) {
  *(size_t *)context += strlen(node->path) + strlen(node->text);
}
static void take_line_run(void *context, const TcsLine *line) {
  *(size_t *)context += strlen(line->path);
}
static void take_value(void *context, const TcsValue *value) {
  *(size_t *)context += strlen(value->name) + strlen(value->text);
}
static void take_kept(void *context, const TcsKept *kept) {
  *(size_t *)context += strlen(kept->path) + strlen(kept->holder);
}

static void check(TcsHeap *heap) {
  if (tcs_heap_check(heap))
    return;
  printf("%s: the heap is wrong\n", file_name);
  abort();
}

static void look_at(TcsHeap *heap) {
  size_t seen = 0;
  TcsBytes json = {0};
  check(heap);
  tcs_write_json(heap, "", 5, 20, &json);
  tcs_objects(heap, 6, 20, take_node, &seen);
  tcs_vm_take_lines(heap, take_line_run, &seen);
  tcs_vm_take_costs(heap, take_line_run, &seen);
  tcs_vm_take_kept(heap, take_kept, &seen);
  tcs_vm_take_values(heap, take_value, &seen);
  free(json.bytes);
}

// The end of a call, which pauses where started() has set a breakpoint.
static bool ends(TcsHeap *heap, bool is_good) {
  while (!is_good && tcs_vm_is_paused(heap))
    is_good = tcs_vm_go_on(heap, (TcsStep)throw_dice(4));
  return is_good;
}

static void run_once(TcsHeap *heap) {
  int32_t games;
  const TcsGame *game = tcs_games(heap->program, &games);
  set_clock(heap);
  bool is_good = !tcs_has_main(heap->program) || ends(heap, tcs_main(heap));
  if (is_good && games)
    is_good = ends(heap, tcs_game_make(heap, game)) &&
              ends(heap, tcs_game_init(heap, game)) &&
              ends(heap, tcs_game_frame(heap, game, 0.1));
  set_clock(NULL);
  *(is_good ? &ran : &stopped) += 1;
}

static TcsHeap *started(const TcsProgram *program) {
  TcsHeap *heap = tcs_heap_new(program, NULL);
  tcs_on_write(heap, take_line);
  heap->new_most = MOST_NEW;
  if (throw_dice(2))
    tcs_stress(heap, true);
  if (throw_dice(3) == 0) {
    tcs_vm_watch(heap, (const char *[]){"Cave.cs"}, 1,
                 TCS_LINES | TCS_COSTS | TCS_KEPT);
    tcs_vm_break(heap, "Cave.cs", (int32_t)throw_dice(30), true);
  }
  set_clock(heap);
  bool is_good = tcs_start(heap);
  set_clock(NULL);
  if (is_good) {
    run_once(heap);
    look_at(heap);
  }
  return heap;
}

static bool is_taken(const void *it) {
  *(it ? &taken : &refused) += 1;
  return it;
}

// ---- What is damaged

static void damage_module(int at) {
  Bytes bytes = damaged(modules[at]);
  char *why = NULL;
  TcsProgram *program = tcs_vm_load(bytes.all, bytes.size, NULL, 0, &why);
  free(why);
  free(bytes.all);
  if (!is_taken(program))
    return;
  tcs_heap_free(started(program));
  tcs_vm_unload(program);
}

static void damage_patch(int at) {
  Bytes bytes = damaged(patches[at]);
  TcsHeap *heap = started(programs[at - 1]);
  char *why = NULL;
  TcsProgram *program =
      tcs_vm_patch(programs[at - 1], bytes.all, bytes.size, &why);
  free(why);
  free(bytes.all);
  if (is_taken(program) && heap->started) {
    // Code that stays is only right with a Patch that tcs has written.
    vm_forget_code(heap->runner);
    set_clock(heap);
    bool is_good = tcs_vm_reload(heap, program);
    set_clock(NULL);
    look_at(heap);
    run_once(heap);
    // And back.
    vm_forget_code(heap->runner);
    if (is_good && tcs_vm_reload(heap, programs[at - 1]))
      run_once(heap);
    look_at(heap);
  }
  tcs_heap_free(heap);
  tcs_vm_unload(program);
}

static void damage_state(int at) {
  int from = at && throw_dice(2) ? at - 1 : at;
  TcsHeap *heap = started(programs[from]);
  TcsBytes state = {0};
  if (heap->started && tcs_save(heap, &state)) {
    Bytes bytes = damaged((Bytes){state.bytes, state.size});
    TcsHeap *other = started(programs[at]);
    set_clock(other);
    bool is_good =
        tcs_vm_load_state(other, programs[from], bytes.all, bytes.size);
    set_clock(NULL);
    is_taken(is_good ? other : NULL);
    if (other->started) {
      look_at(other);
      run_once(other);
      look_at(other);
    }
    tcs_heap_free(other);
    free(bytes.all);
  }
  free(state.bytes);
  tcs_heap_free(heap);
}

// ---- The rounds

void __sanitizer_set_death_callback(void (*callback)(void))
    __attribute__((weak));

static void say_round(void) {
  printf("FAIL damage %s %ld 1\n", file_name, round_number);
  fflush(stdout);
}

static void abort_round(int signal) {
  (void)signal;
  say_round();
  _Exit(1);
}

static bool read_programs(FILE *file) {
  size_t own, whole;
  while (program_count < PROGRAMS &&
         fscanf(file, "step %zu %zu", &own, &whole) == 2) {
    fgetc(file);
    int at = program_count++;
    patches[at] = (Bytes){malloc(own + 1), own};
    modules[at] = (Bytes){malloc(whole + 1), whole};
    char *why = NULL;
    if (fread(patches[at].all, 1, own, file) != own ||
        fread(modules[at].all, 1, whole, file) != whole)
      return false;
    programs[at] =
        at ? tcs_vm_patch(programs[at - 1], patches[at].all, own, &why)
           : tcs_vm_load(patches[at].all, own, NULL, 0, &why);
    if (!programs[at]) {
      printf("%s: %s\n", file_name, why);
      return false;
    }
  }
  return program_count > 0;
}

static void run_whole(const TcsProgram *program) {
  TcsHeap *heap = tcs_heap_new(program, NULL);
  bool is_good = tcs_start(heap) && tcs_main(heap);
  printf("%s%s\n", is_good ? "it runs" : "stopped: ",
         is_good ? "" : tcs_stopped(heap)->text);
  tcs_heap_free(heap);
}

// A C function of a game, for steps/Wrong.cs.
static void take_all(TcsHeap *heap, void *into, void *const *arguments,
                     const TcsSignature *types) {
  (void)heap, (void)into, (void)arguments, (void)types;
}

// A program, and patches to the last one that was taken.
static int run_wrong(void) {
  FILE *file = fopen(file_name, "rb");
  if (!file)
    return 2;
  const TcsExternal game = {"Game_Take", take_all};
  TcsProgram *program = NULL;
  size_t size;
  while (fscanf(file, "patch %zu", &size) == 1) {
    fgetc(file);
    uint8_t *bytes = malloc(size + 1);
    if (!bytes || fread(bytes, 1, size, file) != size)
      return 2;
    char *why = NULL;
    TcsProgram *next = program ? tcs_vm_patch(program, bytes, size, &why)
                               : tcs_vm_load(bytes, size, &game, 1, &why);
    free(bytes);
    if (next) {
      tcs_vm_unload(program);
      program = next;
      run_whole(program);
    } else {
      printf("refused: %s\n", why);
    }
    free(why);
  }
  fclose(file);
  tcs_vm_unload(program);
  return 0;
}

int main(int argc, char **argv) {
  if (argc < 2)
    return 2;
  file_name = argv[1];
  if (argc < 4)
    return run_wrong();
  FILE *file = fopen(file_name, "rb");
  if (!file || !read_programs(file))
    return 2;
  fclose(file);
  signal(SIGVTALRM, too_long);
  signal(SIGABRT, abort_round);
  if (__sanitizer_set_death_callback)
    __sanitizer_set_death_callback(say_round);
  long first = atol(argv[2]), count = atol(argv[3]);
  for (round_number = first; round_number < first + count; round_number++) {
    dice = (uint32_t)round_number * 2654435761u + 1;
    for (int i = 0; i < 4; i++)
      throw_dice(0);
    int at = (int)throw_dice((uint32_t)program_count);
    switch (throw_dice(at ? 3 : 2)) {
    case 0:
      damage_module(at);
      break;
    case 1:
      damage_state(at);
      break;
    default:
      damage_patch(at);
    }
  }
  printf("%s: %ld taken, %ld refused; calls: %ld good, %ld stopped\n",
         file_name, taken, refused, ran, stopped);
  for (int i = 0; i < program_count; i++) {
    tcs_vm_unload(programs[i]);
    free(patches[i].all);
    free(modules[i].all);
  }
}
