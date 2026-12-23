#pragma once
// State of the immediate-mode layer over Box2D.
// Its functions are lub_phys2d_* in include/lub/lub_api.h.
#include "phys_common.h"

#define PHYS2D_WORLD_BUCKETS 256u

typedef struct PhysState {
  struct PhysEntry *worlds[PHYS2D_WORLD_BUCKETS];
  PhysHandles handles;
  // Above 0 while Step runs a function of the game, which must not call back
  // into the world that is being solved.
  int callback_depth;
} PhysState;

void phys2d_state_init(PhysState *state);
void phys2d_state_shutdown(PhysState *state);
// See app_forget_versions
void phys2d_state_forget_versions(PhysState *state, int64_t after);
