// State of Phys3d, the layer over Box3D.
// The API is lub_phys3d_* in include/lub/lub_api.h.
#pragma once
#include "phys_common.h"
#include "versions.h"

#define PHYS3D_WORLD_BUCKETS 256

typedef struct Phys3dState {
  struct Phys3dEntry *worlds[PHYS3D_WORLD_BUCKETS]; // Phys3dWorld
  PhysHandles handles;
  Versions *versions; // of the app
  // > 0 while Step runs a function of the game: no function of Phys3d may be
  // called then.
  int callback_depth;
} Phys3dState;

void phys3d_state_init(Phys3dState *state, Versions *versions);
void phys3d_state_shutdown(Phys3dState *state);
