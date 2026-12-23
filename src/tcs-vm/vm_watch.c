// Watching a program while it runs, and pausing it.
//
// In a function that is watched each statement has a Mark, and each value that
// a variable gets is kept until someone takes it. So its code is another one,
// and all code is written again when somebody begins to watch.
#include "vm.h"

#include <stdlib.h>

// ---- What is watched

static bool is_file_watched(const Vm *vm, const char *path) {
  for (int32_t i = 0; i < vm->folder_count; i++)
    if (strncmp(path, vm->folders[i], strlen(vm->folders[i])) == 0)
      return true;
  return false;
}

bool vm_is_watched(const Vm *vm, int32_t function) {
  if (!vm->is_watching)
    return false;
  int32_t file = vm->program->homes[function].file;
  return file >= 0 && is_file_watched(vm, vm->program->files[file]->path);
}

static const Written *written_of(const Vm *vm, int32_t function) {
  return function_at(vm, function)->written;
}

static TcsPlace place_of(const Vm *vm, int32_t function, int32_t spot) {
  return vm_place(vm->program, function,
                  &written_of(vm, function)->spots[spot]);
}

static TcsPlace place_of_mark(const Vm *vm, const Mark *mark) {
  return place_of(vm, mark->function, mark->spot);
}

static int compare_lines(const TcsPlace *a, const TcsPlace *b) {
  int by_path = a->path == b->path ? 0 : strcmp(a->path, b->path);
  return by_path ? by_path : (a->line > b->line) - (a->line < b->line);
}

// ---- Where to pause

// The first line from `line` on that has a statement in the function, or 0.
static int32_t line_in(const Program *program, int32_t function, int32_t line) {
  const Routine *routine = program->routines[function];
  char why[WHY];
  jmp_buf back;
  Reader places = {.at = routine->places,
                   .end = routine->batch->end,
                   .back = &back,
                   .why = why};
  if (setjmp(back) != 0)
    return 0; // The places are damaged, and the function can not run.
  int32_t best = 0, before = -1;
  for (int32_t i = 0; i < routine->instruction_count; i++) {
    Spot spot = {.start = read_int(&places)};
    read_int(&places);
    if (spot.start == before)
      continue;
    before = spot.start;
    int32_t at = vm_place(program, function, &spot).line;
    if (at >= line && (best == 0 || at < best))
      best = at;
  }
  return best;
}

// The same in all functions of the file.
static int32_t line_from(const Vm *vm, const char *path, int32_t line) {
  const Program *program = vm->program;
  int32_t best = 0;
  if (!vm->is_watching || !is_file_watched(vm, path))
    return 0;
  for (int32_t i = 0; i < program->routine_count; i++) {
    int32_t file = program->homes[i].file;
    if (file < 0 || strcmp(program->files[file]->path, path) != 0)
      continue;
    int32_t at = line_in(program, i, line);
    if (at > 0 && (best == 0 || at < best))
      best = at;
  }
  return best;
}

static int32_t line_of(const Vm *vm, Break *it) {
  if (it->at < 0)
    it->at = line_from(vm, it->path, it->line);
  return it->at;
}

void vm_set_breaks(Vm *vm, const Written *written) {
  for (int32_t i = 0; i < written->mark_count; i++) {
    Mark *mark = &written->marks[i];
    TcsPlace at = place_of_mark(vm, mark);
    bool is_there = false;
    for (int32_t k = 0; k < vm->break_count && !is_there; k++)
      is_there = at.line == line_of(vm, &vm->breaks[k]) &&
                 strcmp(at.path, vm->breaks[k].path) == 0;
    mark->flags =
        (uint8_t)((mark->flags & ~BREAK_HERE) | (is_there ? BREAK_HERE : 0));
  }
}

static void set_all_breaks(Vm *vm) {
  for (int32_t i = 0; vm->is_watching && i < vm->function_count; i++)
    if (written_of(vm, i))
      vm_set_breaks(vm, written_of(vm, i));
}

void vm_forget_costs(Vm *vm) {
  vm->made_count = 0;
  vm->mark = NULL;
  vm->skips = false;
  vm->kept_count = 0;
  if (vm->kept_space)
    memset(vm->kept, 0, (size_t)vm->kept_space * sizeof(Kept));
  for (int32_t i = 0; i < vm->break_count; i++)
    vm->breaks[i].at = -1;
  if (vm->break_count > 0)
    set_all_breaks(vm);
}

static void free_folders(Vm *vm) {
  for (int32_t i = 0; i < vm->folder_count; i++)
    free(vm->folders[i]);
  free(vm->folders);
  vm->folders = NULL;
  vm->folder_count = 0;
}

void vm_end_watch(Vm *vm) {
  free_folders(vm);
  for (int32_t i = 0; i < vm->break_count; i++)
    free(vm->breaks[i].path);
  free(vm->breaks);
  free(vm->made);
  free(vm->kept);
}

static char *copy_of(const char *text) {
  size_t size = strlen(text) + 1;
  char *copy = malloc(size);
  return copy ? memcpy(copy, text, size) : NULL;
}

static void set_cares(Vm *vm, int32_t bits, bool on) {
  if (on)
    atomic_set_bits(&vm->cares, bits);
  else
    atomic_clear_bits(&vm->cares, bits);
}

void vm_count_made(Vm *vm, bool on) {
  set_cares(vm, COUNTS, on && vm->watches & (TCS_COSTS | TCS_KEPT));
}

bool tcs_vm_watch(TcsHeap *heap, const char *const *paths, int32_t count,
                  int32_t watches) {
  Vm *vm = vm_of(heap);
  if (heap->entry || heap->paused)
    return false;
  bool is_same = vm->folder_count == count;
  for (int32_t i = 0; is_same && i < count; i++)
    is_same = strcmp(paths[i], vm->folders[i]) == 0;
  vm->watches = count ? watches : 0;
  vm_count_made(vm, true);
  if (is_same)
    return true;
  free_folders(vm);
  vm->folders = calloc((size_t)count + 1, sizeof(char *));
  while (vm->folders && vm->folder_count < count &&
         (vm->folders[vm->folder_count] = copy_of(paths[vm->folder_count])))
    vm->folder_count++;
  bool is_good = vm->folders && vm->folder_count == count;
  if (!is_good)
    free_folders(vm);
  vm->is_watching = vm->folder_count > 0;
  vm_forget_code(vm);
  return is_good;
}

void tcs_vm_watch_only(TcsHeap *heap, uint32_t id) {
  Vm *vm = vm_of(heap);
  vm->only = id;
  set_cares(vm, ONLY, id != 0);
}

int32_t tcs_vm_break(TcsHeap *heap, const char *path, int32_t line, bool on) {
  Vm *vm = vm_of(heap);
  int32_t at = 0;
  while (at < vm->break_count && (vm->breaks[at].line != line ||
                                  strcmp(vm->breaks[at].path, path) != 0))
    at++;
  bool is_known = at < vm->break_count;
  if (on && !is_known) {
    Break *breaks =
        realloc(vm->breaks, ((size_t)vm->break_count + 1) * sizeof(Break));
    char *copy = copy_of(path);
    if (breaks)
      vm->breaks = breaks;
    if (!breaks || !copy) {
      free(copy);
      return 0;
    }
    vm->breaks[vm->break_count++] = (Break){copy, line, -1};
  }
  int32_t found = on || is_known ? line_of(vm, &vm->breaks[at]) : 0;
  if (!on && is_known) {
    free(vm->breaks[at].path);
    vm->breaks[at] = vm->breaks[--vm->break_count];
  }
  set_all_breaks(vm);
  set_cares(vm, BREAKS, vm->break_count > 0);
  return found;
}

// ---- What a statement cost

void tcs_vm_tick(TcsHeap *heap, int32_t microseconds) {
  Vm *vm = vm_of(heap);
  atomic_add(&vm->waited, microseconds);
  atomic_set_bits(&vm->cares, TICKED);
}

static void count_made(void *context, TcsBlock *block, size_t size) {
  Vm *vm = context;
  if (!vm->mark)
    return;
  vm->mark->made++;
  vm->mark->made_bytes += size;
  if (!(vm->watches & TCS_KEPT))
    return;
  const char *from = (const char *)block;
  Made *last = vm->made_count ? &vm->made[vm->made_count - 1] : NULL;
  if (last && last->to == from && last->mark == vm->mark) {
    last->to += size;
    return;
  }
  if (vm->made_count == vm->made_space) {
    int32_t space = vm->made_space * 2 + 256;
    Made *made = realloc(vm->made, (size_t)space * sizeof(Made));
    if (!made)
      return;
    vm->made = made;
    vm->made_space = space;
  }
  vm->made[vm->made_count++] = (Made){from, from + size, vm->mark};
}

// Before another statement gets its turn: what has come together belongs to the
// one that ran.
static void account(Vm *vm) {
  int32_t cares = atomic_read(&vm->cares);
  if (cares & TICKED) {
    atomic_clear_bits(&vm->cares, TICKED);
    int32_t waited = atomic_take(&vm->waited);
    if (vm->mark && vm->watches & TCS_COSTS)
      vm->mark->time += waited;
  }
  if (cares & COUNTS) {
    TcsNewAt now = tcs_new_at(vm->heap);
    if (now.room != vm->new_at.room || now.large != vm->new_at.large)
      tcs_each_new(vm->heap, vm->new_at, count_made, vm);
    vm->new_at = now;
  }
}

static void go_to(Vm *vm, Mark *mark, uint32_t self) {
  account(vm);
  vm->mark = mark;
  vm->skips = false;
  if (self && vm->only_object) {
    const void *object = *(void **)(void *)(vm->frame + self);
    vm->skips = object != vm->only_object &&
                tcs_type_of(object) == tcs_type_of(vm->only_object);
  }
}

bool vm_meet(Vm *vm, Mark *mark, uint32_t self) {
  go_to(vm, mark, self);
  if (!vm->skips)
    mark->flags |= RAN;
  if (!vm->heap->started)
    return false;
  bool is_wanted = mark->flags & BREAK_HERE || vm->frame <= vm->step_to;
  if (vm->depth > 1) {
    if (is_wanted)
      set_cares(vm, ASKED, true);
    return false;
  }
  if (!is_wanted && !(atomic_read(&vm->cares) & ASKED))
    return false;
  vm_step(vm, NULL);
  set_cares(vm, ASKED, false);
  return true;
}

void vm_meet_again(Vm *vm, Mark *mark, uint32_t self) { go_to(vm, mark, self); }

void vm_step(Vm *vm, const char *to) {
  vm->step_to = to;
  set_cares(vm, STEPS, to != NULL);
}

// ---- What stays

static int compare_made(const void *a, const void *b) {
  const char *x = ((const Made *)a)->from, *y = ((const Made *)b)->from;
  return (x > y) - (x < y);
}

static const Mark *made_by(const Vm *vm, const TcsBlock *block) {
  const char *at = (const char *)block;
  int32_t low = 0, high = vm->made_count;
  while (high - low > 1) {
    int32_t middle = low + (high - low) / 2;
    if (vm->made[middle].from <= at)
      low = middle;
    else
      high = middle;
  }
  return vm->made_count && at >= vm->made[low].from && at < vm->made[low].to
             ? vm->made[low].mark
             : NULL;
}

static Kept *row_of(Kept *rows, int32_t space, const Kept *key) {
  uintptr_t holder =
      key->field ? (uintptr_t)key->field : (uintptr_t)key->held_by;
  uintptr_t mark = (uintptr_t)key->mark;
  size_t at = mark >> 3 ^ mark >> 12 ^ holder >> 3 ^ holder >> 13;
  for (;; at++) {
    Kept *row = &rows[at & ((size_t)space - 1)];
    if (!row->mark || (row->mark == key->mark && row->field == key->field &&
                       row->held_by == key->held_by))
      return row;
  }
}

static void add_kept(Vm *vm, Kept key, const TcsBlock *block) {
  key.mark = made_by(vm, block);
  if (!key.mark)
    return;
  if (vm->kept_count * 2 >= vm->kept_space) {
    int32_t space = vm->kept_space ? vm->kept_space * 2 : 256;
    Kept *rows = calloc((size_t)space, sizeof(Kept));
    if (!rows)
      return;
    for (int32_t i = 0; i < vm->kept_space; i++)
      if (vm->kept[i].mark)
        *row_of(rows, space, &vm->kept[i]) = vm->kept[i];
    free(vm->kept);
    vm->kept = rows;
    vm->kept_space = space;
  }
  Kept *row = row_of(vm->kept, vm->kept_space, &key);
  if (!row->mark) {
    *row = key;
    vm->kept_count++;
  }
  row->count++;
  row->bytes += tcs_block_size(block);
}

// The field or the static that a thing found at `at` hangs on.
static Kept held_by(const Vm *vm, const TcsFound *at, const TcsWalk *walk) {
  if (at->holder < 0)
    return (Kept){.held_by = &vm->program->base.statics[-1 - at->holder]};
  const TcsType *type = walk->found[at->holder].block->of.type;
  const TcsMember *field = type->members;
  for (int32_t i = 1; i < type->member_count; i++)
    if (type->members[i].offset <= at->offset)
      field = &type->members[i];
  return (Kept){.type = type, .field = field};
}

// Things that are new, lists and the containers of the library are passed by on
// the way from a thing to who holds it.
static bool is_holder(const TcsBlock *block) {
  return block->flags & TCS_OLD && block->of.type->kind == TCS_CLASS &&
         strncmp(block->of.type->name, "TinySystem.", 11) != 0;
}

static void find_kept(Vm *vm) {
  TcsWalk walk;
  if (vm->made_count == 0 ||
      !tcs_walk(vm->heap, &walk, INT32_MAX, INT32_MAX, true))
    return;
  qsort(vm->made, (size_t)vm->made_count, sizeof(Made), compare_made);
  int32_t *outer = malloc(((size_t)walk.count + 1) * sizeof(int32_t));
  for (int32_t i = 0; outer && i < walk.count; i++) {
    const TcsFound *found = &walk.found[i];
    // Who holds something was found before it.
    outer[i] = found->holder < 0 || is_holder(walk.found[found->holder].block)
                   ? i
                   : outer[found->holder];
    const TcsBlock *block = found->block;
    const TcsList *list = block->of.type->kind == TCS_LIST
                              ? (const TcsList *)(const void *)(block + 1)
                              : NULL;
    bool has_new_items =
        list && list->items && !(TCS_BLOCK(list->items)->flags & TCS_OLD);
    if (block->flags & TCS_OLD && !has_new_items)
      continue;
    Kept key = held_by(vm, &walk.found[outer[i]], &walk);
    if (!(block->flags & TCS_OLD))
      add_kept(vm, key, block);
    if (has_new_items)
      add_kept(vm, key, TCS_BLOCK(list->items));
  }
  free(outer);
  tcs_walk_end(&walk);
}

// ---- The start and the end of a call of the host

enum { RAW = 1, TEXT = 2 }; // of Site.has_value

void vm_begins(Vm *vm) {
  vm->has_begun = true;
  atomic_take(&vm->waited);
  vm->mark = NULL;
  vm->skips = false;
  vm->new_at = tcs_new_at(vm->heap);
  vm->only_object = vm->only ? tcs_watched(vm->heap, vm->only) : NULL;
}

// A pointer is good only until the collection, so its text is made now.
static void write_texts(const Vm *vm) {
  for (int32_t i = 0; i < vm->function_count; i++) {
    const Written *written = written_of(vm, i);
    for (int32_t k = 0; written && k < written->site_count; k++) {
      Site *site = &written->sites[k];
      if (site->has_value != RAW || !site->type->has_pointers)
        continue;
      site->text.size = 0;
      tcs_write_value(site->type, site->value, &site->text);
      site->has_value = TEXT;
    }
  }
}

void vm_ends(Vm *vm) {
  // C can make something without a call into the program.
  if (!vm->has_begun)
    return;
  vm->has_begun = false;
  account(vm);
  if (vm->watches & TCS_KEPT)
    find_kept(vm);
  if (vm->watches & TCS_LINES)
    write_texts(vm);
  vm->made_count = 0;
  vm->mark = NULL;
  vm_step(vm, NULL);
}

// ---- Taking

// Several marks can stand in one line, and it is handed over once.
typedef struct Lines {
  TcsLine *all;
  int32_t count, space;
} Lines;

static void add_line(Lines *lines, const TcsLine *line) {
  if (lines->count == lines->space) {
    int32_t space = lines->space * 2 + 64;
    TcsLine *all = realloc(lines->all, (size_t)space * sizeof(TcsLine));
    if (!all)
      return;
    lines->all = all;
    lines->space = space;
  }
  lines->all[lines->count++] = *line;
}

static int compare_two(const void *a, const void *b) {
  const TcsLine *one = a, *other = b;
  int by_path = one->path == other->path ? 0 : strcmp(one->path, other->path);
  return by_path ? by_path
                 : (one->line > other->line) - (one->line < other->line);
}

static void take_all(Lines *lines, TcsTakeLine take, void *context) {
  if (lines->count > 1)
    qsort(lines->all, (size_t)lines->count, sizeof(TcsLine), compare_two);
  for (int32_t i = 0; i < lines->count;) {
    TcsLine line = lines->all[i];
    while (++i < lines->count && compare_two(&line, &lines->all[i]) == 0) {
      line.microseconds += lines->all[i].microseconds;
      line.made += lines->all[i].made;
      line.bytes += lines->all[i].bytes;
    }
    take(context, &line);
  }
  free(lines->all);
}

void tcs_vm_take_lines(TcsHeap *heap, TcsTakeLine take, void *context) {
  const Vm *vm = vm_of(heap);
  Lines lines = {0};
  for (int32_t i = 0; i < vm->function_count; i++) {
    const Written *written = written_of(vm, i);
    for (int32_t k = 0; written && k < written->mark_count; k++) {
      Mark *mark = &written->marks[k];
      if (!(mark->flags & RAN))
        continue;
      mark->flags &= (uint8_t)~RAN;
      TcsPlace at = place_of_mark(vm, mark);
      add_line(&lines, &(TcsLine){.path = at.path, .line = at.line});
    }
  }
  take_all(&lines, take, context);
}

void tcs_vm_take_costs(TcsHeap *heap, TcsTakeLine take, void *context) {
  const Vm *vm = vm_of(heap);
  Lines lines = {0};
  for (int32_t i = 0; i < vm->function_count; i++) {
    const Written *written = written_of(vm, i);
    for (int32_t k = 0; written && k < written->mark_count; k++) {
      Mark *mark = &written->marks[k];
      if (!mark->time && !mark->made)
        continue;
      TcsPlace at = place_of_mark(vm, mark);
      add_line(&lines, &(TcsLine){.path = at.path,
                                  .line = at.line,
                                  .microseconds = mark->time,
                                  .made = mark->made,
                                  .bytes = mark->made_bytes});
      mark->time = mark->made = 0;
      mark->made_bytes = 0;
    }
  }
  take_all(&lines, take, context);
}

void tcs_vm_take_values(TcsHeap *heap, TcsTakeValue take, void *context) {
  const Vm *vm = vm_of(heap);
  for (int32_t i = 0; i < vm->function_count; i++) {
    const Written *written = written_of(vm, i);
    for (int32_t k = 0; written && k < written->site_count; k++) {
      Site *site = &written->sites[k];
      if (!site->has_value)
        continue;
      if (site->has_value == RAW) {
        site->text.size = 0;
        tcs_write_value(site->type, site->value, &site->text);
      }
      site->has_value = 0;
      const char *text = (const char *)site->text.bytes;
      TcsValue value = {.at = place_of(vm, i, site->spot),
                        .name = site->name,
                        .text = text ? text : ""};
      take(context, &value);
    }
  }
}

typedef struct KeptAt {
  TcsPlace at;
  const Kept *row;
} KeptAt;

static int compare_kept(const void *a, const void *b) {
  const KeptAt *one = a, *other = b;
  int by_line = compare_lines(&one->at, &other->at);
  if (by_line)
    return by_line;
  uintptr_t x = one->row->field ? (uintptr_t)one->row->field
                                : (uintptr_t)one->row->held_by;
  uintptr_t y = other->row->field ? (uintptr_t)other->row->field
                                  : (uintptr_t)other->row->held_by;
  return (x > y) - (x < y);
}

// Cave.World.Enemies, or the name of a static. The text goes into `into`.
static const char *name_of_holder(const Kept *row, TcsBytes *into) {
  if (!row->field)
    return row->held_by->name;
  size_t length = strlen(row->type->name) + strlen(row->field->name) + 2;
  if (into->space < length) {
    uint8_t *bytes = realloc(into->bytes, length * 2);
    if (!bytes)
      return row->field->name;
    into->bytes = bytes;
    into->space = length * 2;
  }
  char *text = (char *)into->bytes;
  strcpy(text, row->type->name);
  strcat(text, ".");
  strcat(text, row->field->name);
  return text;
}

void tcs_vm_take_kept(TcsHeap *heap, TcsTakeKept take, void *context) {
  Vm *vm = vm_of(heap);
  KeptAt *all = malloc(((size_t)vm->kept_count + 1) * sizeof(KeptAt));
  int32_t count = 0;
  for (int32_t i = 0; all && i < vm->kept_space; i++)
    if (vm->kept[i].mark)
      all[count++] =
          (KeptAt){place_of_mark(vm, vm->kept[i].mark), &vm->kept[i]};
  if (count > 1)
    qsort(all, (size_t)count, sizeof(KeptAt), compare_kept);
  TcsBytes name = {0};
  for (int32_t i = 0; i < count;) {
    const KeptAt *first = &all[i];
    TcsKept kept = {.path = first->at.path,
                    .line = first->at.line,
                    .holder = name_of_holder(first->row, &name)};
    for (; i < count && compare_kept(first, &all[i]) == 0; i++) {
      kept.count += all[i].row->count;
      kept.bytes += all[i].row->bytes;
    }
    take(context, &kept);
  }
  free(name.bytes);
  free(all);
  if (vm->kept_space)
    memset(vm->kept, 0, (size_t)vm->kept_space * sizeof(Kept));
  vm->kept_count = 0;
}

// ---- Pausing

bool tcs_vm_is_paused(const TcsHeap *heap) { return heap->paused; }

static void nothing(TcsHeap *heap, void *context, void *into,
                    void *const *arguments) {
  (void)heap;
  (void)context;
  (void)into;
  (void)arguments;
}

void tcs_vm_give_up(TcsHeap *heap) {
  if (!heap->paused)
    return;
  heap->paused = false;
  tcs_enter(heap, nothing, NULL, NULL, NULL);
}

void tcs_vm_stack(TcsHeap *heap, TcsTakeCaller take, void *context) {
  const Vm *vm = vm_of(heap);
  const Program *program = vm->program;
  Callers all = vm_callers_of(vm);
  while (vm_next_caller(&all)) {
    const Function *function = all.function;
    const Routine *routine = program->routines[function->number];
    const char **names = function->written->names;
    uint32_t self = 0;
    for (int32_t i = 0; names && !self && i < routine->parameter_count; i++)
      if (strcmp(names[i], "this") == 0 &&
          program->base.types[routine->types[i]].kind == TCS_CLASS)
        self =
            tcs_id(heap, *(void **)(void *)(all.frame + function->offsets[i]));
    TcsCaller caller = {routine->name,
                        vm_place(program, function->number, all.spot)};
    take(context, &caller, self);
  }
}

char *vm_local(TcsHeap *heap, int32_t number, int32_t local, const char **name,
               const TcsType **type) {
  const Vm *vm = vm_of(heap);
  Callers all = vm_callers_of(vm);
  do {
    if (!vm_next_caller(&all))
      return NULL;
  } while (number-- > 0);
  // Only when it is watched, all of its registers mean something.
  const Function *function = all.function;
  const Routine *routine = vm->program->routines[function->number];
  if (!function->written->names || local < 0 ||
      local >= routine->register_count)
    return NULL;
  *name = function->written->names[local];
  *type = &vm->program->base.types[routine->types[local]];
  return all.frame + function->offsets[local];
}
