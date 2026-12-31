// The heap without a VM. The small program changes its state by chance: under a
// heap that collects now and then, under one that collects everything after
// each call, and under one that the host clears after some of the calls. All
// have to come to the same state.
#include "small_program.h"

static void random_changes(void) {
  int host;
  TcsHeap *lazy = tcs_heap_new(&program, &host);
  TcsHeap *keen = tcs_heap_new(&program, &host);
  TcsHeap *later = tcs_heap_new(&program, &host);
  CHECK(tcs_host(lazy) == &host);
  tcs_stress(keen, true);
  tcs_clear_later(later);
  chance = 1;
  CHECK(tcs_start(later));
  CHECK(later->memory.returns == 0);
  chance = 1;
  CHECK(tcs_start(lazy));
  chance = 1;
  CHECK(tcs_start(keen));
  CHECK(state_of(lazy) == state_of(keen));
  for (int round = 0; round < 400; round++) {
    uint32_t seed = chance;
    bool is_many = round % 50 == 49;
    for (int i = 0; i < 3; i++) {
      TcsHeap *heap = i == 0 ? lazy : i == 1 ? keen : later;
      chance = seed;
      if (is_many)
        CHECK(tcs_game_frame(heap, &games[0], 0.5f));
      else
        CHECK(tcs_main(heap));
    }
    CHECK(state_of(lazy) == state_of(keen));
    CHECK(state_of(lazy) == state_of(later));
    if (round % 7 == 3)
      tcs_clear(later);
    if (round % 10 == 0) {
      CHECK(tcs_heap_check(keen));
      CHECK(round % 30 || tcs_heap_check(later));
      CHECK(tcs_heap_check(lazy));
      CHECK(state_of(lazy) == state_of(keen));
    }
  }
  CHECK(tcs_heap_check(lazy) && tcs_heap_check(keen));
  CHECK(lazy->memory.old_bytes == keen->memory.old_bytes);
  CHECK(lazy->memory.old_blocks == keen->memory.old_blocks);
  tcs_heap_free(lazy);
  tcs_heap_free(keen);
  tcs_heap_free(later);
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
    CHECK(!tcs_game_init(heap, &games[1]));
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

// What a call has given back lies ready for the next one, if it needs as much
// again, and what is in use is not given out twice.
static void room_for_the_next_call(void) {
  enum { MANY = 100000 };
  TcsHeap *heap = tcs_heap_new(&program, NULL);
  chance = 7;
  CHECK(tcs_start(heap));
  void *items = tcs_list(heap, &types[NUMBERS], MANY)->items;
  tcs_collect(heap, false);
  CHECK(tcs_list(heap, &types[NUMBERS], MANY / 4)->items != items);
  TcsList *kept = tcs_list(heap, &types[NUMBERS], MANY - 100);
  CHECK(kept->items == items);
  ((Node **)statics_of(heap)->all->items)[0]->numbers = kept;
  tcs_wrote(heap, ((Node **)statics_of(heap)->all->items)[0]);
  size_t before = heap->memory.old_bytes;
  tcs_collect(heap, false);
  CHECK(heap->memory.old_bytes > before + (MANY - 100) * sizeof(int32_t));
  CHECK(tcs_list(heap, &types[NUMBERS], MANY)->items != items);
  CHECK(tcs_heap_check(heap));
  tcs_collect(heap, false);
  tcs_collect(heap, false); // needed nothing
  for (int i = 0; i < TCS_LARGE_SIZES; i++)
    CHECK(!heap->spare_large[i]);
  tcs_heap_free(heap);
}

// The memory of any items that are whole words, one behind the other.
static void memory_behind_floats(void) {
  typedef struct Bat {
    int32_t level;
    bool is_red;
  } Bat;
  static const TcsType bat = {.name = "Test.Bat",
                              .kind = TCS_VALUE,
                              .size = sizeof(Bat),
                              .align = _Alignof(Bat)};
  static const TcsType bats = {.name = "TinySystem.List<Test.Bat>",
                               .kind = TCS_LIST,
                               .size = sizeof(void *),
                               .align = _Alignof(void *),
                               .has_pointers = true,
                               .of = &bat};
  static const TcsType floats = {.name = "TinySystem.List<float>",
                                 .kind = TCS_LIST,
                                 .size = sizeof(void *),
                                 .align = _Alignof(void *),
                                 .has_pointers = true,
                                 .of = &types[TCS_FLOAT]};
  TcsHeap *heap = tcs_heap_new(&program, NULL);
  TcsList *words = tcs_list(heap, &floats, 3);
  ((float *)words->items)[2] = 2.5f;
  TcsList *from = tcs_list(heap, &bats, 2);
  Bat *all = from->items;
  all[1] = (Bat){0x3FC00000, true};
  tcs_list_append_memory(heap, words, from);
  float *at = words->items;
  CHECK(words->count == 7 && at[2] == 2.5f && at[3] == 0 && at[5] == 1.5f);
  CHECK(*(bool *)&at[6] && !*(bool *)&at[4]);
  tcs_list_append_memory(heap, words, tcs_list(heap, &bats, 0));
  CHECK(words->count == 7);
  tcs_list_append_memory(heap, words, words);
  at = words->items;
  CHECK(words->count == 14 && at[9] == 2.5f && at[12] == 1.5f);
  tcs_heap_free(heap);
}

int main(void) {
  random_changes();
  memory_behind_floats();
  room_for_the_next_call();
  collects_by_itself();
  stops();
  watching();
  strings();
  puts("heap: ok");
}
