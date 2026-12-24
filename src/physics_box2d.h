#pragma once
// State of the immediate-mode layer over Box2D.
// Its functions are lub_phys2d_* in include/lub/lub_api.h.
#include "phys_common.h"
#include "versions.h"

#define PHYS2D_WORLD_BUCKETS 256u

typedef struct PhysState {
  struct PhysEntry *worlds[PHYS2D_WORLD_BUCKETS];
  PhysHandles handles;
  Versions *versions; // of the app
  // Above 0 while Step runs a function of the game, which must not call back
  // into the world that is being solved.
  int callback_depth;
} PhysState;

void phys2d_state_init(PhysState *state, Versions *versions);
void phys2d_state_shutdown(PhysState *state);
