/* Implementation of tcs_enum.h. */
#include "tcs_enum.h"

static uint32_t tcs_enum_slot(const TcsEnum *e, int32_t value) {
  uint32_t h = (uint32_t)value * 0x9E3779B1u;
  return (h ^ (h >> 15)) % TCS_ENUM_SLOTS(e->count);
}

/* The member that names value when the names are not combined. .NET searches
 * linearly up to 32 members (the first of equal values) and with a binary
 * search above that (whichever of equal values the search meets) */
static uint32_t tcs_enum_single(const TcsEnum *e, uint32_t first) {
  uint32_t key = (uint32_t)e->values[first];
  uint32_t lo = 0, hi = e->count;
  if (e->count <= 32)
    return first;
  while (lo < hi) {
    uint32_t mid = lo + ((hi - 1 - lo) >> 1);
    uint32_t v = (uint32_t)e->values[mid];
    if (v == key)
      return mid;
    if (v < key)
      lo = mid + 1;
    else
      hi = mid;
  }
  return first;
}

/* Fills the slots. A [Flags] enum names an exact value with the last member of
 * that value (what taking the bits from the highest member down finds first),
 * other enums with tcs_enum_single */
static void tcs_enum_index(TcsEnum *e) {
  for (uint32_t i = 0; i < e->count; i++) {
    int32_t value = e->values[i];
    uint32_t at = tcs_enum_slot(e, value);
    bool combined = (e->flags & TCS_ENUM_FLAGS) != 0;
    while (e->slots[at] != 0 && e->values[e->slots[at] - 1] != value)
      at = (at + 1) % TCS_ENUM_SLOTS(e->count);
    if (e->slots[at] == 0 || combined)
      e->slots[at] = (combined ? i : tcs_enum_single(e, i)) + 1;
  }
  e->indexed = true;
}

/* The member the slots hold for value. false when no member has the value */
static bool tcs_enum_find(TcsEnum *e, int32_t value, uint32_t *member) {
  uint32_t at;
  if (e->count == 0)
    return false;
  if (!e->indexed)
    tcs_enum_index(e);
  at = tcs_enum_slot(e, value);
  while (e->slots[at] != 0) {
    if (e->values[e->slots[at] - 1] == value) {
      *member = e->slots[at] - 1;
      return true;
    }
    at = (at + 1) % TCS_ENUM_SLOTS(e->count);
  }
  return false;
}

TCS_ENUM_API uint32_t tcs_enum_names(TcsEnum *e, int32_t value, bool combine,
                                     uint32_t out[TCS_ENUM_MAX_NAMES]) {
  bool is_flags = (e->flags & TCS_ENUM_FLAGS) != 0;
  uint32_t rest = (uint32_t)value;
  uint32_t n = 0;
  if (!combine && !is_flags)
    return tcs_enum_find(e, value, &out[0]) ? 1 : 0;
  /* 0 is a name only when the first member is 0 */
  if (value == 0) {
    out[0] = 0;
    return e->count > 0 && e->values[0] == 0 ? 1 : 0;
  }
  if (is_flags && tcs_enum_find(e, value, &out[0]))
    return 1;
  /* Takes the contained bits from the highest member down */
  for (uint32_t i = e->count; i > 0 && rest != 0; i--) {
    uint32_t cur = (uint32_t)e->values[i - 1];
    if (cur != 0 && (rest & cur) == cur) {
      rest &= ~cur;
      out[n++] = i - 1;
    }
  }
  if (rest != 0)
    return 0;
  for (uint32_t i = 0; i < n / 2; i++) {
    uint32_t t = out[i];
    out[i] = out[n - 1 - i];
    out[n - 1 - i] = t;
  }
  return n;
}
