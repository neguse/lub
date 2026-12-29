#include "profile.h"
#include <SDL3/SDL.h>
#include <inttypes.h>
#include <string.h>

static double ns_to_ms(uint64_t ns) { return (double)ns / 1000000.0; }

static int find_scope(ProfileState *p, const char *name) {
  for (int i = 0; i < p->scope_count; ++i) {
    if (SDL_strcmp(p->scopes[i].name, name) == 0)
      return i;
  }
  if (p->scope_count >= LUB_PROFILE_MAX_SCOPES)
    return -1;
  int i = p->scope_count++;
  SDL_strlcpy(p->scopes[i].name, name, sizeof(p->scopes[i].name));
  p->scopes[i].total_ns = 0;
  p->scopes[i].max_ns = 0;
  p->scopes[i].calls = 0;
  return i;
}

static ProfilePassStats *find_target(ProfileState *p, const char *target) {
  for (int i = 0; i < p->target_count; ++i) {
    if (SDL_strcmp(p->passes[i].target, target) == 0)
      return &p->passes[i];
  }
  if (p->target_count >= LUB_PROFILE_MAX_TARGETS)
    return NULL;
  ProfilePassStats *passes = &p->passes[p->target_count++];
  SDL_strlcpy(passes->target, target, sizeof(passes->target));
  return passes;
}

// What count measured times come to
static void write_times(char *out, size_t cap, const ProfileState *p,
                        uint64_t count, uint64_t total_ns, uint64_t max_ns) {
  double total_ms = ns_to_ms(total_ns);
  SDL_snprintf(out, cap, " total_ms=%.3f avg_ms=%.3f max_ms=%.3f pct=%.1f",
               total_ms, count > 0 ? total_ms / count : 0.0, ns_to_ms(max_ns),
               p->frame_total_ns > 0
                   ? (double)total_ns * 100.0 / (double)p->frame_total_ns
                   : 0.0);
}

static void report(const ProfileState *p, const char *label, uint64_t frame) {
  char times[128];
  SDL_Log("LUB_PROFILE label=%s frame=%" PRIu64 " frames=%" PRIu64
          " avg_frame_ms=%.3f max_frame_ms=%.3f",
          label, frame, p->frames, ns_to_ms(p->frame_total_ns) / p->frames,
          ns_to_ms(p->frame_max_ns));
  for (int i = 0; i < p->scope_count; ++i) {
    const ProfileScopeStats *scope = &p->scopes[i];
    write_times(times, sizeof(times), p, scope->calls, scope->total_ns,
                scope->max_ns);
    SDL_Log("LUB_PROFILE_SCOPE label=%s name=%s calls=%" PRIu64 "%s", label,
            scope->name, scope->calls, times);
  }
  for (int i = 0; i < p->target_count; ++i) {
    const ProfilePassStats *passes = &p->passes[i];
    // A 0 would read as a pass that takes no time
    times[0] = '\0';
    if (passes->timed > 0)
      write_times(times, sizeof(times), p, passes->timed, passes->total_ns,
                  passes->max_ns);
    SDL_Log("LUB_PROFILE_PASS label=%s target=%s calls=%" PRIu64
            " draws=%" PRIu64 " timed=%" PRIu64 "%s",
            label, passes->target, passes->calls, passes->draws, passes->timed,
            times);
  }
}

void profile_state_init(ProfileState *p, uint64_t every) {
  memset(p, 0, sizeof(*p));
  p->every = every;
}

void profile_frame_begin(ProfileState *p) {
  if (!p->every)
    return;
  p->in_frame = true;
  p->frame_start_ns = SDL_GetTicksNS();
}

void profile_frame_end(ProfileState *p, uint64_t frame) {
  if (!p->in_frame)
    return;
  uint64_t dt = SDL_GetTicksNS() - p->frame_start_ns;
  p->frame_total_ns += dt;
  if (dt > p->frame_max_ns)
    p->frame_max_ns = dt;
  p->frames++;
  p->in_frame = false;
  p->stack_count = 0;
  if (p->frames < p->every)
    return;
  report(p, "every", frame);
  profile_state_init(p, p->every);
}

void profile_pass(ProfileState *p, const char *target, int32_t draws,
                  bool timed, uint64_t ns) {
  ProfilePassStats *passes = find_target(p, target);
  if (!passes)
    return;
  passes->calls++;
  passes->draws += (uint64_t)draws;
  if (!timed)
    return;
  passes->timed++;
  passes->total_ns += ns;
  if (ns > passes->max_ns)
    passes->max_ns = ns;
}

void profile_end(ProfileState *p, uint64_t frame) {
  if (p->frames)
    report(p, "exit", frame);
}

void profile_begin_scope(ProfileState *p, const char *name) {
  if (!p->in_frame || !name || !name[0])
    return;
  if (p->stack_count >= LUB_PROFILE_STACK_MAX)
    return;
  int scope = find_scope(p, name);
  if (scope < 0)
    return;
  ProfileStackEntry *entry = &p->stack[p->stack_count++];
  entry->scope_index = scope;
  entry->start_ns = SDL_GetTicksNS();
}

void profile_end_scope(ProfileState *p, const char *name) {
  if (!p->in_frame || p->stack_count <= 0)
    return;
  int stack_index = name && name[0] ? -1 : p->stack_count - 1;
  if (name && name[0]) {
    for (int i = p->stack_count - 1; i >= 0; --i) {
      ProfileStackEntry *entry = &p->stack[i];
      if (SDL_strcmp(p->scopes[entry->scope_index].name, name) == 0) {
        stack_index = i;
        break;
      }
    }
  }
  if (stack_index < 0)
    return;
  ProfileStackEntry entry = p->stack[stack_index];
  p->stack_count = stack_index;
  uint64_t dt = SDL_GetTicksNS() - entry.start_ns;
  ProfileScopeStats *scope = &p->scopes[entry.scope_index];
  scope->total_ns += dt;
  if (dt > scope->max_ns)
    scope->max_ns = dt;
  scope->calls++;
}
