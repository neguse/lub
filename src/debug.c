// Sys.* for a program that runs under the VM (debug.h).
#include "debug.h"
#include "api_internal.h"
#include "player.h"
#include "tcs-vm/tcs_vm.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

#define TICK_US 250
#define MOST_TICK_US 1000000
#define PAUSES 64

typedef struct Pin {
  char *key;
  uint32_t id;
} Pin;

// The thread that measures the lines, and all that it may look at.
typedef struct Ticker {
  SDL_Thread *thread;
  TcsHeap *heap;
  SDL_AtomicInt ends;
} Ticker;

// What is wanted from the program of a player. The VM is told in front of the
// next call into the game: nobody can tell it while a call is under way, as
// when a game looks at itself, and it has to be told again for each new heap.
typedef struct Debug {
  Observer observer;
  Player *player;
  bool is_on;      // lines are watched
  int32_t watches; // TcsWatch
  bool is_told;
  const Program *program; // that ran when the VM was told
  TcsHeap *heap;          // and the one that the ids of the pins are of
  Pin *pins;
  int32_t pin_count;
  uint32_t only; // the thing whose class leaves out the lines of the others
  LubGcPause pauses[PAUSES]; // a ring
  int32_t pause_count, pause_first;
  uint64_t collecting; // since when
  Ticker ticker;
} Debug;

static void forget_pins(Debug *d) {
  for (int32_t i = 0; i < d->pin_count; i++)
    SDL_free(d->pins[i].key);
  d->pin_count = 0;
}

static void collects(void *host, bool begins) {
  const App *app = lub_api_app((LubContext *)host);
  Debug *d = (Debug *)player_observer((const Player *)app->host.user);
  if (!d)
    return;
  uint64_t now = SDL_GetTicksNS();
  if (begins) {
    d->collecting = now;
    return;
  }
  if (d->pause_count == PAUSES) {
    d->pause_first = (d->pause_first + 1) % PAUSES;
    d->pause_count--;
  }
  d->pauses[(d->pause_first + d->pause_count++) % PAUSES] =
      (LubGcPause){(float)((double)(now - d->collecting) / 1e9),
                   (int32_t)SDL_min(tcs_memory(d->heap)->old_bytes, INT32_MAX)};
}

// ---- The time of the lines

static int SDLCALL tick(void *data) {
  Ticker *t = (Ticker *)data;
  uint64_t told = SDL_GetTicksNS();
  while (!SDL_GetAtomicInt(&t->ends)) {
    SDL_DelayPrecise(TICK_US * SDL_NS_PER_US);
    uint64_t gone = (SDL_GetTicksNS() - told) / SDL_NS_PER_US;
    told += gone * SDL_NS_PER_US;
    // Whoever is later than this stood still with the whole process, as in a
    // debugger or a laptop that sleeps, and no line ran so long
    tcs_vm_tick(t->heap, (int32_t)SDL_min(gone, MOST_TICK_US));
  }
  return 0;
}

static void end_ticker(Ticker *t) {
  if (!t->thread)
    return;
  SDL_SetAtomicInt(&t->ends, 1);
  SDL_WaitThread(t->thread, NULL);
  *t = (Ticker){0};
}

static void begin_ticker(Ticker *t, TcsHeap *heap) {
  end_ticker(t);
#ifndef __EMSCRIPTEN__
  t->heap = heap;
  t->thread = SDL_CreateThread(tick, "lub profiler", t);
#else
  (void)heap;
#endif
}

// ---- The observer of the player

static void before(Observer *observer, TcsHeap *heap) {
  Debug *d = (Debug *)observer;
  const Program *program = player_program(d->player);
  if (d->is_told && d->heap == heap && d->program == program)
    return;
  const char *const *folders;
  int32_t count = player_folders(d->player, &folders);
  tcs_vm_watch(heap, folders, d->is_on ? count : 0, d->watches);
  bool counts = (d->watches & TCS_COSTS) != 0;
  tcs_on_collect(heap, counts ? collects : NULL);
  d->heap = heap;
  d->program = program;
  d->is_told = true;
  if (counts)
    begin_ticker(&d->ticker, heap);
  else
    end_ticker(&d->ticker);
}

static void ends(Observer *observer, TcsHeap *heap) {
  Debug *d = (Debug *)observer;
  (void)heap;
  end_ticker(&d->ticker);
  forget_pins(d);
  d->only = 0;
  d->heap = NULL;
  d->is_told = false;
}

static void free_debug(Observer *observer) {
  Debug *d = (Debug *)observer;
  forget_pins(d);
  free(d->pins);
  free(d);
}

// What is there of the app, from the first question on. NULL without memory.
static Debug *debug_of(const App *of) {
  Player *player = (Player *)of->host.user;
  Debug *d = (Debug *)player_observer(player);
  if (!d && (d = (Debug *)calloc(1, sizeof(Debug)))) {
    d->observer = (Observer){before, ends, free_debug};
    d->player = player;
    player_observe(player, &d->observer);
  }
  return d;
}

// Watches lines from now on, and what else is asked for. The heap, or NULL when
// it has nothing to tell yet.
static TcsHeap *watched(const App *of, int32_t watches) {
  Debug *d = debug_of(of);
  if (!d)
    return NULL;
  if (!d->is_on || (d->watches & watches) != watches) {
    d->is_on = true;
    d->watches |= watches;
    d->is_told = false;
    return NULL;
  }
  return player_heap(d->player);
}

static TcsHeap *heap_of(const App *of) {
  return player_heap((const Player *)of->host.user);
}

// ---- Lists for the app that asks

typedef struct List {
  App *asker;
  void *items;
  int32_t count, space;
} List;

static void *next_item(List *list, size_t size) {
  if (list->count == list->space) {
    int32_t space = list->space ? list->space * 2 : 64;
    void *more = lub_api_frame_memory(list->asker, size * (size_t)space);
    if (list->count)
      memcpy(more, list->items, size * (size_t)list->count);
    list->items = more;
    list->space = space;
  }
  return (char *)list->items + size * (size_t)list->count++;
}

static LubStr site_of(App *asker, const char *path, int32_t line) {
  char text[FILES_PATH_MAX];
  SDL_snprintf(text, sizeof text, "%s:%d", path, (int)line);
  return lub_api_frame_str(asker, text);
}

static LubStr id_text(App *asker, uint32_t id) {
  char text[16] = "";
  if (id)
    SDL_snprintf(text, sizeof text, "%u", (unsigned)id);
  return lub_api_frame_str(asker, text);
}

// ---- Lines and values

static Pin *pin_of(Debug *d, LubStr key) {
  for (int32_t i = 0; i < d->pin_count; i++)
    if (strlen(d->pins[i].key) == (size_t)key.len &&
        memcmp(d->pins[i].key, key.ptr, (size_t)key.len) == 0)
      return &d->pins[i];
  return NULL;
}

static void add_line(void *context, const TcsLine *line) {
  List *list = (List *)context;
  *(LubStr *)next_item(list, sizeof(LubStr)) =
      site_of(list->asker, line->path, line->line);
}

static void drop_line(void *context, const TcsLine *line) {
  (void)context;
  (void)line;
}

static void drop_value(void *context, const TcsValue *value) {
  (void)context;
  (void)value;
}

// Who ran a line is known only while it runs, so the lines and the values from
// before are gone when they were not left out for this thing.
static void narrow(Debug *d, TcsHeap *heap, uint32_t id) {
  if (id == d->only)
    return;
  if (id) {
    tcs_vm_take_lines(heap, drop_line, NULL);
    tcs_vm_take_values(heap, drop_value, NULL);
  }
  tcs_vm_watch_only(heap, id);
  d->only = id;
}

static void take_trace(App *of, App *asker, LubStr key, const LubStr **out,
                       int32_t *count) {
  List list = {asker, NULL, 0, 0};
  TcsHeap *heap = watched(of, 0), *any = heap_of(of);
  Debug *d = debug_of(of);
  const Pin *pin = d ? pin_of(d, key) : NULL;
  if (d && any)
    narrow(d, any, pin ? pin->id : 0);
  if (heap)
    tcs_vm_take_lines(heap, add_line, &list);
  *out = (const LubStr *)list.items;
  *count = list.count;
}

static void add_value(void *context, const TcsValue *value) {
  List *list = (List *)context;
  char site[FILES_PATH_MAX];
  SDL_snprintf(site, sizeof site, "%s:%d:%d:%s", value->at.path,
               (int)value->at.line, (int)value->at.column, value->name);
  LubTraceValue *item = (LubTraceValue *)next_item(list, sizeof(LubTraceValue));
  *item = (LubTraceValue){lub_api_frame_str(list->asker, site),
                          lub_api_frame_str(list->asker, value->text)};
}

static void take_values(App *of, App *asker, const LubTraceValue **out,
                        int32_t *count) {
  List list = {asker, NULL, 0, 0};
  TcsHeap *heap = watched(of, TCS_LINES);
  if (heap)
    tcs_vm_take_values(heap, add_value, &list);
  *out = (const LubTraceValue *)list.items;
  *count = list.count;
}

// ---- The tree of values

static void add_node(void *context, const TcsNode *node) {
  List *list = (List *)context;
  App *asker = list->asker;
  LubInspectNode *item =
      (LubInspectNode *)next_item(list, sizeof(LubInspectNode));
  *item = (LubInspectNode){lub_api_frame_str(asker, node->path),
                           lub_api_frame_str(asker, node->name),
                           lub_api_frame_str(asker, node->text),
                           lub_api_frame_str(asker, node->type),
                           id_text(asker, node->id),
                           node->count,
                           node->is_outside};
}

// The libraries are in every program under these names (project.h).
static bool is_library(const char *file) {
  return file && (strncmp(file, "cs-lib/", 7) == 0 ||
                  strncmp(file, "tcs-system/", 11) == 0);
}

typedef struct Roots {
  List *list;
  int32_t from, count;
} Roots;

// The statics of the libraries are found by their path only.
static void add_root(void *context, const TcsNode *node) {
  Roots *roots = (Roots *)context;
  if (is_library(node->file) || roots->from-- > 0 || roots->count <= 0)
    return;
  roots->count--;
  add_node(roots->list, node);
}

static bool inspect(App *of, App *asker, LubStr path, int32_t offset,
                    int32_t count, const LubInspectNode **out, int32_t *n) {
  char *text = SDL_strndup(path.ptr, (size_t)path.len);
  TcsHeap *heap = heap_of(of);
  List list = {asker, NULL, 0, 0};
  Roots roots = {&list, offset, count};
  bool is_there =
      heap && text &&
      (text[0] ? tcs_look(heap, text, offset, count, add_node, &list)
               : tcs_look(heap, "", 0, INT32_MAX, add_root, &roots));
  SDL_free(text);
  *out = (const LubInspectNode *)list.items;
  *n = list.count;
  return is_there;
}

static void add_instance(void *context, const TcsNode *node) {
  List *list = (List *)context;
  LubInspectInstance *item =
      (LubInspectInstance *)next_item(list, sizeof(LubInspectInstance));
  *item = (LubInspectInstance){lub_api_frame_str(list->asker, node->type),
                               lub_api_frame_str(list->asker, node->path),
                               id_text(list->asker, node->id)};
}

static void inspect_instances(App *of, App *asker, int32_t max_depth,
                              int32_t max_children,
                              const LubInspectInstance **out, int32_t *n) {
  TcsHeap *heap = heap_of(of);
  List list = {asker, NULL, 0, 0};
  if (heap)
    tcs_objects(heap, max_depth, max_children, add_instance, &list);
  *out = (const LubInspectInstance *)list.items;
  *n = list.count;
}

static void inspect_pin(App *of, LubStr key, LubStr path) {
  Debug *d = debug_of(of);
  TcsHeap *heap = heap_of(of);
  if (!d || !heap)
    return;
  char *text = SDL_strndup(path.ptr, (size_t)path.len);
  uint32_t id = text ? tcs_watch_at(heap, text) : 0;
  SDL_free(text);
  Pin *pin = pin_of(d, key);
  if (pin && pin->id != id) {
    uint32_t was = pin->id;
    pin->id = 0;
    if (was && was == d->only)
      narrow(d, heap, id);
    bool is_used = false; // under another key
    for (int32_t i = 0; i < d->pin_count; i++)
      is_used = is_used || d->pins[i].id == was;
    if (was && !is_used)
      tcs_unwatch(heap, was);
  }
  if (!pin && id) {
    Pin *more =
        (Pin *)realloc(d->pins, sizeof(Pin) * (size_t)(d->pin_count + 1));
    char *name = SDL_strndup(key.ptr, (size_t)key.len);
    if (more)
      d->pins = more;
    if (!more || !name) {
      SDL_free(name);
      return;
    }
    pin = &d->pins[d->pin_count++];
    pin->key = name;
  }
  if (pin)
    pin->id = id;
}

static bool inspect_pinned(App *of, LubStr key, LubStr id) {
  Debug *d = debug_of(of);
  TcsHeap *heap = heap_of(of);
  const Pin *pin = d && heap ? pin_of(d, key) : NULL;
  char text[16] = "";
  if (pin && pin->id)
    SDL_snprintf(text, sizeof text, "%u", (unsigned)pin->id);
  return text[0] && strlen(text) == (size_t)id.len &&
         memcmp(text, id.ptr, (size_t)id.len) == 0 &&
         tcs_is_alive(heap, pin->id);
}

static bool inspect_set(App *of, LubStr path, LubStr text, char *error,
                        size_t error_size) {
  TcsHeap *heap = heap_of(of);
  char *where = SDL_strndup(path.ptr, (size_t)path.len);
  char *what = SDL_strndup(text.ptr, (size_t)text.len);
  bool is_set = heap && where && what && tcs_set(heap, where, what);
  if (!is_set)
    SDL_strlcpy(error, heap ? tcs_why(heap) : "the app does not run",
                error_size);
  SDL_free(where);
  SDL_free(what);
  return is_set;
}

// ---- What the program costs

static void profile_lines(App *of, bool on) {
  Debug *d = debug_of(of);
  if (!d)
    return;
  int32_t costs = TCS_COSTS | TCS_KEPT;
  int32_t watches = on ? d->watches | costs : d->watches & ~costs;
  if (watches == d->watches)
    return;
  d->is_on = true;
  d->watches = watches;
  d->is_told = false;
  d->pause_count = 0;
}

static TcsHeap *profiled(const App *of) {
  const Debug *d = debug_of(of);
  return d && (d->watches & TCS_COSTS) ? player_heap(d->player) : NULL;
}

static void add_costs(void *context, const TcsLine *line) {
  List *list = (List *)context;
  LubProfileLine *item =
      (LubProfileLine *)next_item(list, sizeof(LubProfileLine));
  *item = (LubProfileLine){site_of(list->asker, line->path, line->line),
                           (float)((double)line->microseconds / 1e6),
                           (int32_t)line->bytes, line->made};
}

static void take_profile(App *of, App *asker, const LubProfileLine **out,
                         int32_t *count) {
  List list = {asker, NULL, 0, 0};
  TcsHeap *heap = profiled(of);
  if (heap)
    tcs_vm_take_costs(heap, add_costs, &list);
  *out = (const LubProfileLine *)list.items;
  *count = list.count;
}

static void take_gc_pauses(App *of, App *asker, const LubGcPause **out,
                           int32_t *count) {
  Debug *d = debug_of(of);
  int32_t n = d ? d->pause_count : 0;
  LubGcPause *pauses = (LubGcPause *)lub_api_frame_memory(
      asker, (size_t)(n + 1) * sizeof(LubGcPause));
  for (int32_t i = 0; i < n; i++)
    pauses[i] = d->pauses[(d->pause_first + i) % PAUSES];
  if (d)
    d->pause_count = 0;
  *out = pauses;
  *count = n;
}

static void add_kept(void *context, const TcsKept *kept) {
  List *list = (List *)context;
  LubKeptObject *item = (LubKeptObject *)next_item(list, sizeof(LubKeptObject));
  *item = (LubKeptObject){site_of(list->asker, kept->path, kept->line),
                          lub_api_frame_str(list->asker, kept->holder),
                          kept->count, (int32_t)kept->bytes};
}

static void take_kept(App *of, App *asker, const LubKeptObject **out,
                      int32_t *count) {
  List list = {asker, NULL, 0, 0};
  TcsHeap *heap = profiled(of);
  if (heap)
    tcs_vm_take_kept(heap, add_kept, &list);
  *out = (const LubKeptObject *)list.items;
  *count = list.count;
}

typedef struct Site {
  char *out;
  size_t size;
  bool is_found;
} Site;

static void take_site(void *context, const TcsCaller *caller, uint32_t self) {
  (void)self;
  Site *site = (Site *)context;
  if (site->is_found || caller->at.line <= 0)
    return;
  site->is_found = true;
  SDL_snprintf(site->out, site->size, "%s:%d", caller->at.path,
               (int)caller->at.line);
}

static bool profile_site(App *of, char *out, size_t size) {
  Site site = {out, size, false};
  TcsHeap *heap = profiled(of);
  if (heap)
    tcs_vm_stack(heap, take_site, &site);
  return site.is_found;
}

const LubDebugHooks debug_hooks = {.take_trace = take_trace,
                                   .take_values = take_values,
                                   .inspect = inspect,
                                   .inspect_instances = inspect_instances,
                                   .inspect_pin = inspect_pin,
                                   .inspect_pinned = inspect_pinned,
                                   .inspect_set = inspect_set,
                                   .profile_lines = profile_lines,
                                   .take_profile = take_profile,
                                   .take_gc_pauses = take_gc_pauses,
                                   .take_kept = take_kept,
                                   .profile_site = profile_site};
