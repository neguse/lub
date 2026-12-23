// State of Phys3d, the layer over Box3D.
// The API is lub_phys3d_* in include/lub/lub_api.h.
#pragma once
#include "phys_common.h"

#define PHYS3D_WORLD_BUCKETS 256

typedef struct Phys3dState {
  struct Phys3dEntry *worlds[PHYS3D_WORLD_BUCKETS]; // Phys3dWorld
  PhysHandles handles;
  // > 0 while Step runs a function of the game: no function of Phys3d may be
  // called then.
  int callback_depth;
} Phys3dState;

void phys3d_state_init(Phys3dState *state);
void phys3d_state_shutdown(Phys3dState *state);
// See app_forget_versions
void phys3d_state_forget_versions(Phys3dState *state, int64_t after);
