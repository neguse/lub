// Saving a state and loading it: the program goes on from a loaded state as it
// would have from the one that was saved, and bytes that are damaged are
// refused.
#include "small_program.h"
#include "tcs_state.h"

static TcsHeap *started(uint32_t seed) {
  TcsHeap *heap = tcs_heap_new(&program, NULL);
  chance = seed;
  CHECK(tcs_start(heap));
  return heap;
}

static void run(TcsHeap *heap, uint32_t seed, int calls) {
  chance = seed;
  for (int i = 0; i < calls; i++)
    CHECK(tcs_game_frame(heap, &games[0], 0));
}

static void goes_on_the_same(void) {
  TcsBytes state = {0}, again = {0};
  TcsHeap *heap = started(1), *other = started(2);
  tcs_stress(other, true);
  for (uint32_t round = 0; round < 30; round++) {
    run(heap, round, 1);
    uint64_t sum = state_of(heap);
    CHECK(tcs_save(heap, &state));
    CHECK(state_of(heap) == sum && tcs_heap_check(heap));
    CHECK(tcs_load(other, state.bytes, state.size));
    CHECK(state_of(other) == sum && tcs_heap_check(other));
    // What was loaded is written the same way.
    CHECK(tcs_save(other, &again));
    CHECK(again.size == state.size);
    CHECK(memcmp(again.bytes, state.bytes, state.size) == 0);
    run(heap, round + 100, 1);
    run(other, round + 100, 1);
    CHECK(state_of(heap) == state_of(other));
    // Back in the heap that it came from.
    CHECK(tcs_load(heap, state.bytes, state.size));
    CHECK(state_of(heap) == sum && tcs_heap_check(heap));
  }
  tcs_heap_free(heap);
  tcs_heap_free(other);
  free(state.bytes);
  free(again.bytes);
}

// What changes in front of a long list does not move the list in the bytes, so
// that all that it fills is the same in both states.
static void long_lists_keep_their_place(void) {
  enum { PARTS = 9 };
  TcsBytes before = {0}, after = {0};
  TcsHeap *heap = started(5);
  Node *node = ((Node **)statics_of(heap)->all->items)[0];
  int32_t count = (PARTS * TCS_STATE_PART + 100) / (int32_t)sizeof(int32_t);
  node->numbers = tcs_list(heap, &types[NUMBERS], count);
  for (int32_t i = 0; i < count; i++)
    ((int32_t *)node->numbers->items)[i] = i;
  node->cell.name = tcs_string_z(heap, "short");
  tcs_wrote(heap, node);
  CHECK(tcs_save(heap, &before));
  node->cell.name = tcs_string_z(heap, "a name that is longer");
  tcs_wrote(heap, node);
  CHECK(tcs_save(heap, &after));
  size_t size = before.size < after.size ? before.size : after.size;
  int same = 0;
  for (size_t at = 0; at + TCS_STATE_PART <= size; at += TCS_STATE_PART)
    same += !memcmp(before.bytes + at, after.bytes + at, TCS_STATE_PART);
  CHECK(same == PARTS);
  uint64_t sum = state_of(heap);
  CHECK(tcs_load(heap, after.bytes, after.size) && state_of(heap) == sum);
  tcs_heap_free(heap);
  free(before.bytes);
  free(after.bytes);
}

static void refuses(void) {
  TcsBytes state = {0};
  TcsHeap *heap = tcs_heap_new(&program, NULL);
  CHECK(!tcs_save(heap, &state));
  CHECK(strcmp(tcs_why(heap), "the program has not been started") == 0);
  CHECK(!tcs_main(heap));
  CHECK(strcmp(tcs_stopped(heap)->text, "the program has not been started") ==
        0);
  tcs_heap_free(heap);

  heap = started(3);
  run(heap, 3, 1);
  CHECK(tcs_save(heap, &state));
  uint64_t sum = state_of(heap);
  // A state is enough to begin with.
  TcsHeap *fresh = tcs_heap_new(&program, NULL);
  CHECK(tcs_load(fresh, state.bytes, state.size));
  CHECK(state_of(fresh) == sum && tcs_main(fresh));
  tcs_heap_free(fresh);

  TcsStatic other_statics[COUNT(statics)];
  memcpy(other_statics, statics, sizeof statics);
  other_statics[3].name = "Test.stops";
  TcsProgram other_program = program;
  other_program.statics = other_statics;
  TcsHeap *other = tcs_heap_new(&other_program, NULL);
  CHECK(!tcs_load(other, state.bytes, state.size));
  CHECK(strcmp(tcs_why(other), "a program with other types or other statics "
                               "has saved this state") == 0);
  tcs_heap_free(other);

  CHECK(!tcs_load(heap, (const uint8_t *)"text", 4));
  CHECK(!tcs_load(heap, state.bytes, 0));
  CHECK(state_of(heap) == sum);
  tcs_heap_free(heap);
  free(state.bytes);
}

// Whatever a byte becomes, the state is refused or is a state that the program
// can go on from.
static void damaged_bytes(void) {
  TcsBytes state = {0};
  TcsHeap *heap = started(4);
  run(heap, 7, 1);
  Statics *s = statics_of(heap);
  // The long lists would take most of the hits.
  for (int32_t i = 0; i < s->all->count; i++) {
    ((Node **)s->all->items)[i]->numbers->count %= 3;
    ((Node **)s->all->items)[i]->flags->count %= 3;
  }
  CHECK(tcs_save(heap, &state));
  uint8_t *bytes = malloc(state.size);
  int taken = 0, refused = 0;
  uint32_t dice = 1;
  for (int round = 0; round < 6000; round++) {
    memcpy(bytes, state.bytes, state.size);
    size_t size = state.size;
    dice = dice * 1664525u + 1013904223u;
    if (dice >> 28 == 0)
      size = (dice >> 4) % state.size;
    for (uint32_t i = 0; i <= (dice >> 8) % 3; i++) {
      dice = dice * 1664525u + 1013904223u;
      uint32_t at = (dice >> 6) % (uint32_t)state.size;
      dice = dice * 1664525u + 1013904223u;
      bytes[at] = dice >> 30 == 0 ? 0xFF : (uint8_t)(dice >> 16);
    }
    TcsHeap *other = tcs_heap_new(&program, NULL);
    if (tcs_load(other, bytes, size)) {
      taken++;
      CHECK(tcs_heap_check(other));
      run(other, dice, 1);
      CHECK(tcs_heap_check(other));
    } else {
      refused++;
    }
    tcs_heap_free(other);
  }
  CHECK(taken > 100 && refused > 100);
  free(bytes);
  free(state.bytes);
  tcs_heap_free(heap);
}

static void watched_objects(void) {
  TcsBytes state = {0};
  TcsHeap *heap = started(3);
  Node *node = ((Node **)statics_of(heap)->all->items)[0];
  uint32_t id = tcs_id(heap, node);
  tcs_watch(heap, id, node);
  CHECK(tcs_save(heap, &state));
  statics_of(heap)->all->count = 0;
  CHECK(tcs_load(heap, state.bytes, state.size));
  node = ((Node **)statics_of(heap)->all->items)[0];
  CHECK(tcs_watched(heap, id) == node && tcs_id(heap, node) == id);
  tcs_collect(heap, true);
  CHECK(tcs_watched(heap, id) == node);
  // One that the state does not have is not there any more.
  tcs_watch(heap, id + 1000, node);
  CHECK(tcs_load(heap, state.bytes, state.size));
  CHECK(tcs_watched(heap, id) && !tcs_watched(heap, id + 1000));
  tcs_heap_free(heap);
  free(state.bytes);
}

int main(void) {
  goes_on_the_same();
  long_lists_keep_their_place();
  refuses();
  damaged_bytes();
  watched_objects();
  puts("state: ok");
}
