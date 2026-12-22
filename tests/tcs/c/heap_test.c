// The heap without a VM: a program written by hand in C, with every kind of
// type that holds pointers. It changes its state by chance, once under a heap
// that collects now and then and once under one that collects everything after
// each call. Both have to come to the same state.
#include "check.h"
#include "tcs_heap.h"

typedef struct Leaf {
  TcsString *name;
} Leaf;
typedef struct Tree Tree;
typedef struct Fork Fork;
struct Tree {
  int32_t which;
  union {
    Leaf leaf;
    Fork *fork;
  } of;
};
struct Fork {
  Tree left, right;
  int64_t weight;
};
typedef struct Cell {
  int32_t x;
  TcsString *name;
  struct {
    int32_t has;
    Tree value;
  } tree;
} Cell;
typedef struct Node Node;
struct Node {
  bool is_red;
  double size;
  Node *next;  // Node?
  Node *actor; // IActor
  Tree tree;
  Cell cell;
  TcsList *cells;   // List<Cell>
  TcsList *nodes;   // List<Node>
  TcsList *numbers; // List<int>
};
typedef struct Statics {
  Node *first;
  TcsList *all;
  Tree tree;
  int32_t steps;
} Statics;

enum {
  LEAF = TCS_STRING + 1,
  FORK,
  TREE,
  MAYBE_TREE,
  CELL,
  ACTOR,
  NODE,
  MAYBE_NODE,
  CELLS,
  NODES,
  NUMBERS,
  TYPES
};
extern const TcsType types[TYPES];

#define COUNT(array) (int32_t)(sizeof(array) / sizeof(array[0]))
#define PLAIN(text, k, t, p)                                                   \
  {.name = text,                                                               \
   .kind = k,                                                                  \
   .size = sizeof(t),                                                          \
   .align = _Alignof(t),                                                       \
   .has_pointers = p}
static const TcsMember leaf_parts[] = {
    {"Name", &types[TCS_STRING], offsetof(Leaf, name), 0, false}};
static const TcsMember fork_parts[] = {
    {"Left", &types[TREE], offsetof(Fork, left), 0, false},
    {"Right", &types[TREE], offsetof(Fork, right), 0, false},
    {"Weight", &types[TCS_LONG], offsetof(Fork, weight), 0, false}};
static const TcsMember tree_cases[] = {
    {"Leaf", &types[LEAF], offsetof(Tree, of), 0, false},
    {"Fork", &types[FORK], offsetof(Tree, of), 0, true}};
static const TcsMember maybe_tree[] = {
    {"", &types[TREE], offsetof(Cell, tree.value) - offsetof(Cell, tree), 0,
     false}};
static const TcsMember cell_parts[] = {
    {"X", &types[TCS_INT], offsetof(Cell, x), 0, false},
    {"Name", &types[TCS_STRING], offsetof(Cell, name), 0, false},
    {"Tree", &types[MAYBE_TREE], offsetof(Cell, tree), 0, false}};
static const TcsMember maybe_node[] = {{"", &types[NODE], 0, 0, false}};
static const TcsMember node_fields[] = {
    {"IsRed", &types[TCS_BOOL], offsetof(Node, is_red), 0, false},
    {"Size", &types[TCS_DOUBLE], offsetof(Node, size), 0, false},
    {"Next", &types[MAYBE_NODE], offsetof(Node, next), 0, false},
    {"Actor", &types[ACTOR], offsetof(Node, actor), 0, false},
    {"Tree", &types[TREE], offsetof(Node, tree), 0, false},
    {"Cell", &types[CELL], offsetof(Node, cell), 0, false},
    {"Cells", &types[CELLS], offsetof(Node, cells), 0, false},
    {"Nodes", &types[NODES], offsetof(Node, nodes), 0, false},
    {"Numbers", &types[NUMBERS], offsetof(Node, numbers), 0, false}};

const TcsType types[TYPES] = {
    PLAIN("none", TCS_NONE, char, false),
    PLAIN("bool", TCS_BOOL, bool, false),
    PLAIN("byte", TCS_BYTE, uint8_t, false),
    PLAIN("int", TCS_INT, int32_t, false),
    PLAIN("long", TCS_LONG, int64_t, false),
    PLAIN("float", TCS_FLOAT, float, false),
    PLAIN("double", TCS_DOUBLE, double, false),
    PLAIN("string", TCS_STRING, void *, true),
    [LEAF] = {"Test.Leaf", TCS_VALUE, sizeof(Leaf), _Alignof(Leaf), 0, true,
              NULL, leaf_parts, COUNT(leaf_parts)},
    [FORK] = {"Test.Fork", TCS_VALUE, sizeof(Fork), _Alignof(Fork), 0, true,
              NULL, fork_parts, COUNT(fork_parts)},
    [TREE] = {"Test.Tree", TCS_UNION, sizeof(Tree), _Alignof(Tree), 0, true,
              NULL, tree_cases, COUNT(tree_cases)},
    [MAYBE_TREE] = {"Test.Tree?", TCS_MAYBE,
                    sizeof(Cell) - offsetof(Cell, tree), _Alignof(Tree), 0,
                    true, &types[TREE], maybe_tree, 1},
    [CELL] = {"Test.Cell", TCS_VALUE, sizeof(Cell), _Alignof(Cell), 0, true,
              NULL, cell_parts, COUNT(cell_parts)},
    [ACTOR] = {"Test.IActor", TCS_INTERFACE, sizeof(void *), _Alignof(void *),
               0, true, NULL, NULL, 0},
    [NODE] = {"Test.Node", TCS_CLASS, sizeof(void *), _Alignof(void *),
              sizeof(Node), true, NULL, node_fields, COUNT(node_fields)},
    [MAYBE_NODE] = {"Test.Node?", TCS_MAYBE, sizeof(void *), _Alignof(void *),
                    0, true, &types[NODE], maybe_node, 1},
    [CELLS] = {"TinySystem.List<Test.Cell>", TCS_LIST, sizeof(void *),
               _Alignof(void *), 0, true, &types[CELL], NULL, 0},
    [NODES] = {"TinySystem.List<Test.Node>", TCS_LIST, sizeof(void *),
               _Alignof(void *), 0, true, &types[NODE], NULL, 0},
    [NUMBERS] = {"TinySystem.List<int>", TCS_LIST, sizeof(void *),
                 _Alignof(void *), 0, true, &types[TCS_INT], NULL, 0},
};

static const TcsStatic statics[] = {
    {"Test.first", &types[MAYBE_NODE], offsetof(Statics, first), false},
    {"Test.all", &types[NODES], offsetof(Statics, all), false},
    {"Test.tree", &types[TREE], offsetof(Statics, tree), false},
    {"Test.steps", &types[TCS_INT], offsetof(Statics, steps), false}};

// ---- The program

static struct {
  TcsBlock block;
  int32_t count;
  char bytes[9];
} constant = {{.flags = TCS_CONSTANT}, 8, "constant"};

static uint32_t chance;
static uint32_t by_chance(uint32_t below) {
  chance = chance * 1664525u + 1013904223u;
  return (chance >> 8) % below;
}

static Statics *statics_of(TcsHeap *heap) {
  return (Statics *)(void *)heap->statics;
}

static TcsString *some_string(TcsHeap *heap) {
  if (by_chance(4) == 0)
    return (TcsString *)&constant.count;
  char text[600];
  int length = (int)(by_chance(20) == 0 ? by_chance(600) : by_chance(12));
  for (int i = 0; i < length; i++)
    text[i] = (char)('a' + by_chance(26));
  return tcs_string(heap, text, length);
}

static Tree some_tree(TcsHeap *heap, int depth) {
  Tree tree;
  if (depth == 0 || by_chance(3) == 0) {
    tree.which = 0;
    tree.of.leaf.name = some_string(heap);
    return tree;
  }
  Fork fork;
  fork.left = some_tree(heap, depth - 1);
  fork.right = some_tree(heap, depth - 1);
  fork.weight = by_chance(1000);
  tree.which = 1;
  tree.of.fork = tcs_take(heap, &types[FORK], sizeof fork);
  *tree.of.fork = fork;
  return tree;
}

static Cell some_cell(TcsHeap *heap) {
  Cell cell;
  cell.x = (int32_t)by_chance(100);
  cell.name = some_string(heap);
  cell.tree.has = by_chance(2) == 0;
  if (cell.tree.has)
    cell.tree.value = some_tree(heap, 2);
  return cell;
}

static Node *some_node(TcsHeap *heap) {
  Node *node = tcs_object(heap, &types[NODE]);
  node->is_red = by_chance(2) == 0;
  node->size = by_chance(1000) / 8.0;
  node->next = NULL;
  node->actor = node;
  node->tree = some_tree(heap, 3);
  node->cell = some_cell(heap);
  node->cells = tcs_list_space(heap, &types[CELLS], 0);
  node->nodes = tcs_list(heap, &types[NODES], 0);
  node->numbers = tcs_list(heap, &types[NUMBERS], (int32_t)by_chance(3));
  return node;
}

static void add_node(TcsHeap *heap, TcsList *list, Node *node) {
  if (list->count == list->space)
    tcs_list_grow(heap, list, 1);
  ((Node **)list->items)[list->count++] = node;
  tcs_wrote(heap, list);
}

static Node *pick(TcsHeap *heap) {
  TcsList *all = statics_of(heap)->all;
  return ((Node **)all->items)[by_chance((uint32_t)all->count)];
}

static void start(TcsHeap *heap) {
  Statics *s = statics_of(heap);
  s->all = tcs_list(heap, &types[NODES], 0);
  s->first = NULL;
  s->tree = some_tree(heap, 1);
  s->steps = 0;
  add_node(heap, s->all, some_node(heap));
}

static void step(TcsHeap *heap) {
  Statics *s = statics_of(heap);
  s->steps++;
  Node *node = pick(heap);
  switch (by_chance(13)) {
  case 0:
  case 1:
    add_node(heap, s->all, some_node(heap));
    break;
  case 2:
    if (s->all->count > 40)
      tcs_list_close(s->all, (int32_t)by_chance((uint32_t)s->all->count));
    break;
  case 3:
    node->next = by_chance(3) == 0 ? NULL : pick(heap);
    tcs_stored(heap, node);
    break;
  case 4:
    node->tree = some_tree(heap, 5);
    tcs_stored(heap, node);
    break;
  case 5: {
    Cell cell = some_cell(heap);
    int32_t at = (int32_t)by_chance((uint32_t)node->cells->count + 1);
    *(Cell *)tcs_list_gap(heap, node->cells, at) = cell;
    tcs_wrote(heap, node->cells);
    break;
  }
  case 6:
    if (node->cells->count > 0)
      tcs_list_close(node->cells,
                     (int32_t)by_chance((uint32_t)node->cells->count));
    break;
  case 7:
    add_node(heap, node->nodes, pick(heap));
    break;
  case 8:
    if (node->nodes->count > 0)
      ((Node **)node->nodes->items)[0] = some_node(heap);
    tcs_wrote(heap, node->nodes);
    break;
  case 9:
    // Past the size from which a thing has memory of its own, now and then.
    for (uint32_t i = 0; i < 3000; i++) {
      if (node->numbers->count == node->numbers->space)
        tcs_list_grow(heap, node->numbers, 1);
      ((int32_t *)node->numbers->items)[node->numbers->count++] = (int32_t)i;
    }
    break;
  case 10:
    if (node->numbers->count < 100000)
      tcs_list_append(heap, node->numbers, pick(heap)->numbers);
    tcs_list_append(heap, node->cells,
                    node->cells->count < 50 ? node->cells : pick(heap)->cells);
    break;
  case 11:
    node->numbers->count = 0;
    node->actor = pick(heap);
    s->first = pick(heap);
    tcs_stored(heap, node);
    break;
  default:
    s->tree = some_tree(heap, 4);
  }
}

enum { STEP, MANY, STOP, STOP_IN_FUNC };

static void call(TcsHeap *heap, int32_t function, void *into,
                 void *const *arguments);

static void func_stops(TcsHeap *heap, TcsFunc *func, void *into,
                       void *const *arguments) {
  (void)func;
  (void)into;
  int32_t depth = *(int32_t *)arguments[0];
  step(heap);
  if (depth > 0) {
    // As the glue of the engine does it: a function in C that calls the Func,
    // whose caller sees `stopping`.
    TcsFunc inner = {func_stops, sizeof(int32_t)};
    int32_t less = depth - 1, result = 77;
    void *inner_arguments[] = {&less};
    CHECK(!tcs_call_func(heap, &inner, &result, inner_arguments));
    CHECK(result == 0 && heap->stopping);
    CHECK(!tcs_call_func(heap, &inner, &result, inner_arguments));
    tcs_stop_on(heap);
  }
  tcs_stop(heap, "deep down: %d", 42);
}

static void func_adds(TcsHeap *heap, TcsFunc *func, void *into,
                      void *const *arguments) {
  (void)heap;
  (void)func;
  *(int32_t *)into = *(int32_t *)arguments[0] + 1;
}

static void call(TcsHeap *heap, int32_t function, void *into,
                 void *const *arguments) {
  (void)into;
  (void)arguments;
  switch (function) {
  case STEP:
    step(heap);
    break;
  case MANY:
    for (int i = 0; i < 300; i++)
      step(heap);
    break;
  case STOP:
    step(heap);
    heap->place = 1;
    tcs_stop(heap, "%s %d", "the bug number", 7);
  case STOP_IN_FUNC: {
    TcsFunc adds = {func_adds, sizeof(int32_t)};
    int32_t value = 3, result = 0;
    void *given[] = {&value};
    CHECK(tcs_call_func(heap, &adds, &result, given) && result == 4);
    TcsFunc stops = {func_stops, sizeof(int32_t)};
    CHECK(!tcs_call_func(heap, &stops, &result, given) && result == 0);
    CHECK(heap->stopping);
    tcs_stop_on(heap);
  }
  }
}

static const TcsCaller places[] = {
    {"Test.Step", {"Test.cs", 0, 0, 1, 1}},
    {"Test.Stop", {"Test.cs", 10, 20, 3, 5}},
};
static const TcsGame games[] = {{"Test.Game", STEP, MANY},
                                {"Test.Stops", STOP, STOP_IN_FUNC}};
static const TcsProgram program = {
    .types = types,
    .type_count = TYPES,
    .statics = statics,
    .static_count = COUNT(statics),
    .statics_size = sizeof(Statics),
    .games = games,
    .game_count = COUNT(games),
    .main = STEP,
    .start = start,
    .call = call,
    .places = places,
};

// ---- The state as one number, by what the program can see of it: which object
// is which, but no address.

static uint64_t mixed(uint64_t sum, uint64_t value) {
  return (sum ^ value) * 0x100000001B3u;
}

static uint64_t of_string(uint64_t sum, const TcsString *string) {
  sum = mixed(sum, (uint64_t)string->count);
  for (int32_t i = 0; i <= string->count; i++)
    sum = mixed(sum, (uint8_t)string->bytes[i]);
  return sum;
}

static uint64_t of_tree(uint64_t sum, const Tree *tree) {
  sum = mixed(sum, (uint64_t)tree->which);
  if (tree->which == 0)
    return of_string(sum, tree->of.leaf.name);
  sum = of_tree(sum, &tree->of.fork->left);
  sum = of_tree(sum, &tree->of.fork->right);
  return mixed(sum, (uint64_t)tree->of.fork->weight);
}

static uint64_t of_cell(uint64_t sum, const Cell *cell) {
  sum = of_string(mixed(sum, (uint64_t)cell->x), cell->name);
  sum = mixed(sum, (uint64_t)cell->tree.has);
  return cell->tree.has ? of_tree(sum, &cell->tree.value) : sum;
}

static uint64_t of_node(TcsHeap *heap, uint64_t sum, Node *node, int depth) {
  if (!node)
    return mixed(sum, 1);
  sum = mixed(sum, tcs_id(heap, node));
  if (depth == 0)
    return sum;
  sum = mixed(sum, node->is_red);
  sum = mixed(sum, (uint64_t)(node->size * 8));
  sum = of_node(heap, sum, node->next, depth - 1);
  sum = of_node(heap, sum, node->actor, 0);
  sum = of_tree(sum, &node->tree);
  sum = of_cell(sum, &node->cell);
  for (int32_t i = 0; i < node->cells->count; i++)
    sum = of_cell(sum, (Cell *)node->cells->items + i);
  for (int32_t i = 0; i < node->nodes->count; i++)
    sum = of_node(heap, sum, ((Node **)node->nodes->items)[i], 0);
  for (int32_t i = 0; i < node->numbers->count; i++)
    sum = mixed(sum, (uint64_t)((int32_t *)node->numbers->items)[i]);
  return sum;
}

static uint64_t state_of(TcsHeap *heap) {
  Statics *s = statics_of(heap);
  uint64_t sum = mixed(14695981039346656037u, (uint64_t)s->steps);
  sum = of_tree(sum, &s->tree);
  sum = of_node(heap, sum, s->first, 2);
  for (int32_t i = 0; i < s->all->count; i++)
    sum = of_node(heap, sum, ((Node **)s->all->items)[i], 1);
  return sum;
}

// ---- The tests

static void random_changes(void) {
  int host;
  TcsHeap *lazy = tcs_heap_new(&program, &host);
  TcsHeap *keen = tcs_heap_new(&program, &host);
  CHECK(tcs_host(lazy) == &host);
  tcs_stress(keen, true);
  chance = 1;
  CHECK(tcs_start(lazy));
  chance = 1;
  CHECK(tcs_start(keen));
  CHECK(state_of(lazy) == state_of(keen));
  for (int round = 0; round < 400; round++) {
    uint32_t seed = chance;
    bool is_many = round % 50 == 49;
    for (int i = 0; i < 2; i++) {
      TcsHeap *heap = i == 0 ? lazy : keen;
      chance = seed;
      if (is_many)
        CHECK(tcs_game_frame(heap, &games[0], 0.5f));
      else
        CHECK(tcs_main(heap));
    }
    CHECK(state_of(lazy) == state_of(keen));
    if (round % 10 == 0) {
      CHECK(tcs_heap_check(keen));
      CHECK(tcs_heap_check(lazy));
      CHECK(state_of(lazy) == state_of(keen));
    }
  }
  CHECK(tcs_heap_check(lazy) && tcs_heap_check(keen));
  CHECK(lazy->memory.old_bytes == keen->memory.old_bytes);
  CHECK(lazy->memory.old_blocks == keen->memory.old_blocks);
  tcs_heap_free(lazy);
  tcs_heap_free(keen);
}

static void collects_by_itself(void) {
  TcsHeap *heap = tcs_heap_new(&program, NULL);
  chance = 5;
  CHECK(tcs_start(heap));
  for (int round = 0; round < 60; round++)
    CHECK(tcs_game_frame(heap, &games[0], 0));
  CHECK(heap->memory.collections > 0);
  CHECK(heap->memory.collections < 60);
  CHECK(heap->memory.old_bytes < 64 * 1024 * 1024);
  CHECK(tcs_heap_check(heap));
  tcs_heap_free(heap);
}

static void stops(void) {
  TcsHeap *heap = tcs_heap_new(&program, NULL);
  tcs_stress(heap, true);
  chance = 9;
  CHECK(tcs_start(heap));
  CHECK(tcs_stopped(heap) == NULL);
  for (int round = 0; round < 20; round++) {
    CHECK(!tcs_game_start(heap, &games[1]));
    const TcsStop *stop = tcs_stopped(heap);
    CHECK(stop && strcmp(stop->text, "the bug number 7") == 0);
    CHECK(stop->caller_count == 1);
    CHECK(strcmp(stop->callers[0].function, "Test.Stop") == 0);
    CHECK(stop->callers[0].at.line == 3);
    // The state stays, and the program can go on.
    CHECK(tcs_heap_check(heap));
    CHECK(tcs_main(heap));
    CHECK(tcs_stopped(heap) == NULL);
    CHECK(!tcs_game_frame(heap, &games[1], 0));
    CHECK(strcmp(tcs_stopped(heap)->text, "deep down: 42") == 0);
    CHECK(!heap->stopping && !heap->entry);
    CHECK(tcs_heap_check(heap));
  }
  heap->new_most = 1000;
  tcs_stress(heap, false);
  CHECK(!tcs_game_frame(heap, &games[0], 0));
  CHECK(strcmp(tcs_stopped(heap)->text, "out of memory") == 0);
  CHECK(tcs_heap_check(heap));
  tcs_heap_free(heap);
}

static void watching(void) {
  TcsHeap *heap = tcs_heap_new(&program, NULL);
  chance = 3;
  CHECK(tcs_start(heap));
  Node *node = ((Node **)statics_of(heap)->all->items)[0];
  uint32_t id = tcs_id(heap, node);
  CHECK(id != 0 && tcs_id(heap, node) == id);
  tcs_watch(heap, id, node);
  tcs_collect(heap, true);
  CHECK(tcs_watched(heap, id) == node);
  statics_of(heap)->all->count = 0;
  tcs_collect(heap, true);
  CHECK(tcs_watched(heap, id) == NULL);
  tcs_heap_free(heap);
}

static void strings(void) {
  TcsHeap *heap = tcs_heap_new(&program, NULL);
  TcsString *broken = tcs_string(heap, "a\xFFz", 3);
  CHECK(broken->count == 5 && memcmp(broken->bytes, "a\xEF\xBF\xBDz", 6) == 0);
  TcsString *empty = tcs_string(heap, NULL, 0);
  CHECK(empty->count == 0 && empty->bytes[0] == 0);
  CHECK(strcmp(tcs_string_z(heap, "ab")->bytes, "ab") == 0);
  tcs_heap_free(heap);
}

int main(void) {
  random_changes();
  collects_by_itself();
  stops();
  watching();
  strings();
  puts("heap: ok");
}
