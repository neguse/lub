// Watching a program while it runs, and pausing it.
//
// For this the program becomes Code a second time. In the functions that are
// watched each statement has a mark, and each value that a variable gets is
// kept until someone takes it. Between two calls of the host the VM goes from
// one Code to the other.
#include "vm.h"

#include <stdlib.h>

// ---- The second Code

static bool begins_with_one(const Vm *vm, const char *path) {
  for (int32_t i = 0; i < vm->folder_count; i++)
    if (strncmp(path, vm->folders[i], strlen(vm->folders[i])) == 0)
      return true;
  return false;
}

static int compare_lines(const TcsPlace *a, const TcsPlace *b) {
  int by_path = a->path == b->path ? 0 : strcmp(a->path, b->path);
  return by_path ? by_path : (a->line > b->line) - (a->line < b->line);
}

typedef struct ByLine {
  TcsPlace at;
  int32_t mark;
} ByLine;

static int compare_marks(const void *a, const void *b) {
  int by_line =
      compare_lines(&((const ByLine *)a)->at, &((const ByLine *)b)->at);
  int32_t x = ((const ByLine *)a)->mark, y = ((const ByLine *)b)->mark;
  return by_line ? by_line : (x > y) - (x < y);
}

static TcsPlace place_of_mark(const Vm *vm, const Watch *watch, int32_t mark) {
  return vm_place(vm->module, &watch->set.spots[watch->marks[mark]]);
}

// The marks of one line go by the first one of them.
static void sort_marks(const Vm *vm, Watch *watch, Reader *reader) {
  int32_t count = watch->mark_count;
  int32_t space = 0;
  ByLine *sorted = grown(reader, NULL, &space, count, sizeof(ByLine));
  for (int32_t i = 1; i < count; i++)
    sorted[i] = (ByLine){place_of_mark(vm, watch, i), i};
  qsort(sorted + 1, (size_t)count - 1, sizeof(ByLine), compare_marks);
  watch->by_line = take(reader, (size_t)count, sizeof(int32_t));
  watch->first = take(reader, (size_t)count, sizeof(int32_t));
  for (int32_t i = 1; i < count; i++) {
    bool is_same =
        i > 1 && compare_lines(&sorted[i - 1].at, &sorted[i].at) == 0;
    watch->by_line[i] = sorted[i].mark;
    watch->first[sorted[i].mark] =
        is_same ? watch->first[sorted[i - 1].mark] : sorted[i].mark;
  }
}

static bool make_watch(const Vm *vm, Watch *watch) {
  jmp_buf back;
  char why[WHY];
  if (setjmp(back) != 0)
    return false;
  // Nothing of the module is changed: other heaps may run it.
  Module *module = (Module *)(uintptr_t)vm->module;
  Reader reader = {.arena = &watch->arena,
                   .scratch = &watch->scratch,
                   .module = module,
                   .back = &back,
                   .why = why};
  reader.at = module->bytes;
  reader.end = module->bytes + module->size;
  watch->is_watched = take(&reader, (size_t)module->file_count, sizeof(bool));
  for (int32_t i = 0; i < module->file_count; i++)
    watch->is_watched[i] = begins_with_one(vm, module->files[i].path);
  watch->mark_count = 1;
  watch->marks = grown(&reader, NULL, &watch->mark_space, 1, sizeof(int32_t));
  write_code(&reader, &watch->set, true, watch);
  size_t marks = (size_t)watch->mark_count, sites = (size_t)watch->site_count;
  int32_t *kept_marks = take(&reader, marks, sizeof(int32_t));
  memcpy(kept_marks, watch->marks, marks * sizeof(int32_t));
  watch->marks = kept_marks;
  Site *kept_sites = take(&reader, sites, sizeof(Site));
  if (sites)
    memcpy(kept_sites, watch->sites, sites * sizeof(Site));
  watch->sites = kept_sites;
  watch->flags = take(&reader, marks, 1);
  watch->time = take(&reader, marks, sizeof(int32_t));
  watch->made = take(&reader, marks, sizeof(int32_t));
  watch->made_bytes = take(&reader, marks, sizeof(uint64_t));
  watch->values = take(&reader, watch->values_size + 1u, 1);
  watch->has_value = take(&reader, sites + 1, 1);
  watch->texts = take(&reader, sites, sizeof(TcsBytes));
  sort_marks(vm, watch, &reader);
  arena_free(&watch->scratch);
  return true;
}

static void free_watch(Watch *watch) {
  if (!watch)
    return;
  for (int32_t i = 0; watch->texts && i < watch->site_count; i++)
    free(watch->texts[i].bytes);
  arena_free(&watch->arena);
  arena_free(&watch->scratch);
  free(watch);
}

static int32_t apply_break(const Vm *vm, const Break *it, bool on) {
  const Watch *watch = vm->watch;
  int32_t first = 0;
  TcsPlace at = {0};
  for (int32_t i = 1; i < watch->mark_count; i++) {
    int32_t mark = watch->by_line[i];
    if (!first) {
      at = place_of_mark(vm, watch, mark);
      if (at.line < it->line || strcmp(at.path, it->path) != 0)
        continue;
      first = mark;
    } else if (watch->first[mark] != first) {
      break;
    }
    watch->flags[mark] =
        (uint8_t)((watch->flags[mark] & ~BREAK_HERE) | (on ? BREAK_HERE : 0));
  }
  return first ? at.line : 0;
}

static void forget_costs(Vm *vm) {
  vm->made_count = 0;
  vm->mark = 0;
  vm->skips = false;
  vm->kept_count = 0;
  if (vm->kept_space)
    memset(vm->kept, 0, (size_t)vm->kept_space * sizeof(Kept));
}

void vm_watch_again(Vm *vm) {
  free_watch(vm->watch);
  forget_costs(vm);
  vm->watch = calloc(1, sizeof(Watch));
  if (!vm->watch || !make_watch(vm, vm->watch)) {
    free_watch(vm->watch);
    vm->watch = NULL;
    vm->set = &vm->module->plain;
    return;
  }
  vm->set = &vm->watch->set;
  for (int32_t i = 0; i < vm->break_count; i++)
    apply_break(vm, &vm->breaks[i], true);
}

static void free_folders(Vm *vm) {
  for (int32_t i = 0; i < vm->folder_count; i++)
    free(vm->folders[i]);
  free(vm->folders);
  vm->folders = NULL;
  vm->folder_count = 0;
}

void vm_end_watch(Vm *vm) {
  free_watch(vm->watch);
  vm->watch = NULL;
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

bool tcs_vm_watch(TcsHeap *heap, const char *const *paths, int32_t count,
                  int32_t watches) {
  Vm *vm = vm_of(heap);
  if (heap->entry || heap->paused)
    return false;
  bool is_same = vm->watch && vm->folder_count == count;
  for (int32_t i = 0; is_same && i < count; i++)
    is_same = strcmp(paths[i], vm->folders[i]) == 0;
  vm->watches = count ? watches : 0;
  set_cares(vm, COUNTS, (vm->watches & (TCS_COSTS | TCS_KEPT)) != 0);
  if (is_same)
    return true;
  free_folders(vm);
  if (count == 0) {
    free_watch(vm->watch);
    vm->watch = NULL;
    vm->set = &vm->module->plain;
    return true;
  }
  vm->folders = calloc((size_t)count, sizeof(char *));
  for (; vm->folders && vm->folder_count < count; vm->folder_count++)
    if (!(vm->folders[vm->folder_count] = copy_of(paths[vm->folder_count])))
      break;
  if (vm->folder_count == count)
    vm_watch_again(vm);
  return vm->watch != NULL;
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
    vm->breaks[vm->break_count++] = (Break){copy, line};
  }
  int32_t found = 0;
  if (vm->watch && (on || is_known))
    found = apply_break(vm, &vm->breaks[at], on);
  if (!on && is_known) {
    free(vm->breaks[at].path);
    vm->breaks[at] = vm->breaks[--vm->break_count];
  }
  // Two of them can have come to the same line.
  for (int32_t i = 0; !on && vm->watch && i < vm->break_count; i++)
    apply_break(vm, &vm->breaks[i], true);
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
  Watch *watch = vm->watch;
  if (!vm->mark)
    return;
  watch->made[watch->first[vm->mark]]++;
  watch->made_bytes[watch->first[vm->mark]] += size;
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
      vm->watch->time[vm->watch->first[vm->mark]] += waited;
  }
  if (cares & COUNTS) {
    TcsNewAt now = tcs_new_at(vm->heap);
    if (now.room != vm->new_at.room || now.large != vm->new_at.large)
      tcs_each_new(vm->heap, vm->new_at, count_made, vm);
    vm->new_at = now;
  }
}

static void go_to(Vm *vm, int32_t mark, uint32_t self) {
  account(vm);
  vm->mark = mark;
  vm->skips = false;
  if (self && vm->only_object) {
    const void *object = *(void **)(void *)(vm->frame + self);
    vm->skips = object != vm->only_object &&
                tcs_type_of(object) == tcs_type_of(vm->only_object);
  }
}

bool vm_meet(Vm *vm, int32_t mark, uint32_t self) {
  go_to(vm, mark, self);
  uint8_t *flags = &vm->watch->flags[mark];
  if (!vm->skips)
    *flags |= RAN;
  if (!vm->heap->started)
    return false;
  if (vm->depth > 1) {
    if (*flags & BREAK_HERE)
      vm_step(vm, vm->stack_end);
    return false;
  }
  if (!(*flags & BREAK_HERE) && vm->frame > vm->step_to)
    return false;
  vm_step(vm, NULL);
  return true;
}

void vm_meet_again(Vm *vm, int32_t mark, uint32_t self) {
  go_to(vm, mark, self);
}

void vm_step(Vm *vm, const char *to) {
  vm->step_to = to;
  set_cares(vm, STEPS, to != NULL);
}

// ---- What stays

static int compare_made(const void *a, const void *b) {
  const char *x = ((const Made *)a)->from, *y = ((const Made *)b)->from;
  return (x > y) - (x < y);
}

static int32_t made_by(const Vm *vm, const TcsBlock *block) {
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
             : 0;
}

static Kept *row_of(Kept *rows, int32_t space, const Kept *key) {
  uintptr_t holder =
      key->field ? (uintptr_t)key->field : (uintptr_t)key->held_by;
  size_t at = (size_t)key->mark * 2654435761u ^ holder >> 3 ^ holder >> 13;
  for (;; at++) {
    Kept *row = &rows[at & ((size_t)space - 1)];
    if (row->mark == 0 || (row->mark == key->mark && row->field == key->field &&
                           row->held_by == key->held_by))
      return row;
  }
}

static void add_kept(Vm *vm, Kept key, const TcsBlock *block) {
  int32_t mark = made_by(vm, block);
  if (mark == 0)
    return;
  key.mark = vm->watch->first[mark];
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
  if (row->mark == 0) {
    *row = key;
    vm->kept_count++;
  }
  row->count++;
  row->bytes += tcs_block_size(block);
}

// The field or the static that a thing found at `at` hangs on.
static Kept held_by(const Vm *vm, const TcsFound *at, const TcsWalk *walk) {
  if (at->holder < 0)
    return (Kept){.held_by = &vm->module->program.statics[-1 - at->holder]};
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

enum { RAW = 1, TEXT = 2 }; // of Watch.has_value

void vm_begins(Vm *vm) {
  atomic_take(&vm->waited);
  vm->mark = 0;
  vm->skips = false;
  vm->new_at = tcs_new_at(vm->heap);
  vm->only_object = vm->only ? tcs_watched(vm->heap, vm->only) : NULL;
}

// A pointer is good only until the collection, so its text is made now.
static void write_texts(Watch *watch) {
  for (int32_t i = 0; i < watch->site_count; i++) {
    const Site *site = &watch->sites[i];
    if (watch->has_value[i] != RAW || !site->type->has_pointers)
      continue;
    watch->texts[i].size = 0;
    tcs_write_value(site->type, watch->values + site->offset, &watch->texts[i]);
    watch->has_value[i] = TEXT;
  }
}

void vm_ended(TcsHeap *heap) {
  Vm *vm = vm_of(heap);
  if (!vm || !vm->watch)
    return;
  account(vm);
  if (vm->watches & TCS_KEPT)
    find_kept(vm);
  if (vm->watches & TCS_LINES)
    write_texts(vm->watch);
  vm->made_count = 0;
  vm->mark = 0;
  vm_step(vm, NULL);
}

// ---- Taking

void tcs_vm_take_lines(TcsHeap *heap, TcsTakeLine take, void *context) {
  const Vm *vm = vm_of(heap);
  Watch *watch = vm->watch;
  if (!watch)
    return;
  for (int32_t i = 1; i < watch->mark_count; i++)
    if (watch->flags[i] & RAN) {
      watch->flags[i] &= (uint8_t)~RAN;
      watch->flags[watch->first[i]] |= LINE_RAN;
    }
  for (int32_t i = 1; i < watch->mark_count; i++) {
    if (!(watch->flags[i] & LINE_RAN))
      continue;
    watch->flags[i] &= (uint8_t)~LINE_RAN;
    TcsPlace at = place_of_mark(vm, watch, i);
    take(context, &(TcsLine){.path = at.path, .line = at.line});
  }
}

void tcs_vm_take_costs(TcsHeap *heap, TcsTakeLine take, void *context) {
  const Vm *vm = vm_of(heap);
  Watch *watch = vm->watch;
  for (int32_t i = 1; watch && i < watch->mark_count; i++) {
    if (!watch->time[i] && !watch->made[i])
      continue;
    TcsPlace at = place_of_mark(vm, watch, i);
    TcsLine line = {.path = at.path,
                    .line = at.line,
                    .microseconds = watch->time[i],
                    .made = watch->made[i],
                    .bytes = watch->made_bytes[i]};
    watch->time[i] = watch->made[i] = 0;
    watch->made_bytes[i] = 0;
    take(context, &line);
  }
}

void tcs_vm_take_values(TcsHeap *heap, TcsTakeValue take, void *context) {
  const Vm *vm = vm_of(heap);
  Watch *watch = vm->watch;
  TcsBytes text = {0};
  for (int32_t i = 0; watch && i < watch->site_count; i++) {
    const Site *site = &watch->sites[i];
    const TcsBytes *now = &watch->texts[i];
    if (!watch->has_value[i])
      continue;
    if (watch->has_value[i] == RAW) {
      text.size = 0;
      tcs_write_value(site->type, watch->values + site->offset, &text);
      now = &text;
    }
    watch->has_value[i] = 0;
    TcsValue value = {.at = vm_place(vm->module, &watch->set.spots[site->spot]),
                      .name = site->name,
                      .text = now->bytes ? (const char *)now->bytes : ""};
    take(context, &value);
  }
  free(text.bytes);
}

void tcs_vm_take_kept(TcsHeap *heap, TcsTakeKept take, void *context) {
  Vm *vm = vm_of(heap);
  TcsBytes name = {0};
  for (int32_t i = 0; vm->watch && i < vm->kept_space; i++) {
    const Kept *row = &vm->kept[i];
    if (!row->mark)
      continue;
    TcsPlace at = place_of_mark(vm, vm->watch, row->mark);
    TcsKept kept = {.path = at.path,
                    .line = at.line,
                    .count = row->count,
                    .bytes = row->bytes};
    if (row->field) {
      size_t length = strlen(row->type->name) + strlen(row->field->name) + 2;
      if (name.space < length) {
        free(name.bytes);
        name.space = length * 2;
        name.bytes = malloc(name.space);
        if (!name.bytes)
          return;
      }
      char *text = (char *)name.bytes;
      strcpy(text, row->type->name);
      strcat(text, ".");
      strcat(text, row->field->name);
      kept.holder = text;
    } else {
      kept.holder = row->held_by->name;
    }
    take(context, &kept);
  }
  free(name.bytes);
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
  Vm *vm = vm_of(heap);
  if (!heap->paused)
    return;
  heap->paused = false;
  vm->pc = NULL;
  vm->frame = NULL;
  tcs_enter(heap, nothing, NULL, NULL, NULL);
}

// The routine of a frame, when it is watched and all of its registers mean
// something.
static const Routine *watched_routine(const Vm *vm, const Spot *spot,
                                      const char *frame) {
  if (!frame || !vm->watch || !vm->watch->is_watched[spot->file])
    return NULL;
  return &vm->module->routines[spot->function];
}

void tcs_vm_stack(TcsHeap *heap, TcsTakeCaller take, void *context) {
  const Vm *vm = vm_of(heap);
  Callers all = vm_first_caller(vm);
  const Spot *spot;
  char *frame;
  while (vm_next_caller(&all, &spot, &frame)) {
    const Routine *routine = watched_routine(vm, spot, frame);
    uint32_t self = 0;
    for (int32_t i = 0; routine && !self && i < routine->parameter_count; i++)
      if (strcmp(routine->registers[i].name, "this") == 0 &&
          vm->module->types[routine->registers[i].type].kind == TCS_CLASS)
        self = tcs_id(heap,
                      *(void **)(void *)(frame + routine->registers[i].offset));
    TcsCaller caller = {vm->module->routines[spot->function].name,
                        vm_place(vm->module, spot)};
    take(context, &caller, self);
  }
}

char *vm_local(TcsHeap *heap, int32_t number, int32_t local, const char **name,
               const TcsType **type) {
  const Vm *vm = vm_of(heap);
  Callers all = vm_first_caller(vm);
  const Spot *spot;
  char *frame;
  do {
    if (!vm_next_caller(&all, &spot, &frame))
      return NULL;
  } while (number-- > 0);
  const Routine *routine = watched_routine(vm, spot, frame);
  if (!routine || local < 0 || local >= routine->register_count)
    return NULL;
  const Register *it = &routine->registers[local];
  *name = it->name;
  *type = &vm->module->types[it->type];
  return frame + it->offset;
}
