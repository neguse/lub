// Built-in CPU profiler (--profile N). After every N frames it logs one
// LUB_PROFILE line, and a LUB_PROFILE_SCOPE line for each scope in them; at the
// end of the run, the same for the frames that are left.
//
// Runtime always records: runtime.begin_frame, game.frame,
// runtime.pass_guard, runtime.end_frame. Game code adds scopes via
// Profiler.BeginScope / EndScope.
#pragma once
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#define LUB_PROFILE_MAX_SCOPES 128
#define LUB_PROFILE_NAME_LEN 64
#define LUB_PROFILE_STACK_MAX 64

typedef struct ProfileScopeStats {
  char name[LUB_PROFILE_NAME_LEN];
  uint64_t total_ns;
  uint64_t max_ns;
  uint64_t calls;
} ProfileScopeStats;

typedef struct ProfileStackEntry {
  int scope_index;
  uint64_t start_ns;
} ProfileStackEntry;

typedef struct ProfileState {
  uint64_t every;  // --profile. 0: nothing is measured
  bool in_frame;   // scopes count only from the begin of a frame to its end
  uint64_t frames; // since the last report, as all below
  uint64_t frame_start_ns;
  uint64_t frame_total_ns;
  uint64_t frame_max_ns;
  int scope_count;
  int stack_count;
  ProfileScopeStats scopes[LUB_PROFILE_MAX_SCOPES];
  ProfileStackEntry stack[LUB_PROFILE_STACK_MAX];
} ProfileState;

void profile_state_init(ProfileState *p, uint64_t every);
void profile_frame_begin(ProfileState *p);
// frame: the number of the frame, the first being 1
void profile_frame_end(ProfileState *p, uint64_t frame);
void profile_begin_scope(ProfileState *p, const char *name);
void profile_end_scope(ProfileState *p, const char *name);
// The end of the run. frame: the number of the last frame
void profile_end(ProfileState *p, uint64_t frame);
