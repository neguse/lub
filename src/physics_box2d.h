#pragma once
// State of the Box2D immediate-mode layer.
// The API is lub_phys2d_* in include/lub/lub_api.h, the tcs VM surface is
// src/gen/vm_api_gen.c (generated code).
#include "phys_common.h"
#include <stdbool.h>
#include <stdint.h>

typedef struct PhysWorld PhysWorld;

#define PHYS2D_WORLD_BUCKETS 256

typedef struct PhysDebugArray {
  float *items;
  int count;
  int cap;
} PhysDebugArray;

typedef struct PhysDebugBuffer {
  PhysDebugArray segments;
  PhysDebugArray circles;
  PhysDebugArray capsules;
  PhysDebugArray polygons;
  PhysDebugArray points;
  bool failed;
} PhysDebugBuffer;

typedef struct PhysState {
  PhysWorld *worlds[PHYS2D_WORLD_BUCKETS];
  PhysHandles handles;
  // Reentry depth of callbacks (filter / pre_solve / friction / restitution /
  // query visitor). While > 0, APIs that change physics are rejected.
  int callback_depth;
  PhysScratch scratch;
  PhysDebugBuffer debug;
} PhysState;

void phys2d_state_init(PhysState *state);
void phys2d_state_shutdown(PhysState *state);

// Saved copy of the worlds of a state (App.Save / App.Load).
// Writes every world into bytes (free with SDL_free). Call between steps.
// false if out of memory.
bool phys2d_state_save(PhysState *state, uint8_t **bytes, size_t *size);
// Builds the worlds written by phys2d_state_save in out (not initialized
// before the call). The handles are the ones the worlds had when they were
// written. false if the bytes cannot be read, and out is then empty.
bool phys2d_state_read(PhysState *out, const uint8_t *bytes, size_t size);
// Replaces the worlds of state with the worlds of from. from becomes empty.
void phys2d_state_take(PhysState *state, PhysState *from);
