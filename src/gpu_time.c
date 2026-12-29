#include "gpu_time.h"
#include "api_internal.h"
#include "app.h"
#include "backend.h"
#include <SDL3/SDL.h>
#include <string.h>

// Number of frames to wait for timestamps (more than the backend's frames in
// flight plus the asynchronous readback delay). Passes of a frame that comes
// around again without its timestamps arriving are output with time -1
#define GPU_TIME_FRAMES 8
// Number of passes kept until they are taken (any beyond this are dropped)
#define GPU_TIME_KEEP 4096

typedef struct GpuPassRec {
  // The app that began the pass and takes it (used to separate them when
  // taking. Only compared, never dereferenced). NULL if it was not counting, or
  // no longer exists: the pass is only for g_profile
  const App *owner;
  char site[160];
  char target[64];
  int32_t draws;
} GpuPassRec;

typedef struct GpuFrame {
  uint64_t frame;
  bool used;
  bool waiting; // The backend wrote timestamps (waiting for gpu_time_resolved)
  uint32_t n;
  GpuPassRec passes[GPU_TIME_PASSES];
} GpuFrame;

typedef struct GpuDone {
  GpuPassRec rec;
  bool timed;
  float seconds;
} GpuDone;

typedef struct GpuDoneList {
  GpuDone *p;
  int32_t n, cap;
} GpuDoneList;

// Number of apps that are counting (App.gpu_time_on). If there is at least one,
// or g_profile, the backend prepares timestamps
static int g_on;
static ProfileState *g_profile;
static GpuFrame g_frames[GPU_TIME_FRAMES];
static GpuPassRec *g_cur; // The pass being recorded (NULL if none)
static uint32_t g_cur_index;
static GpuDoneList g_pending; // Passes that arrived and were not taken yet

void gpu_time_enable(App *app, bool on) {
  if (on && !app->gpu_time_on)
    app->gpu_time_from = app->proc->frame_index + (app->proc->in_frame ? 1 : 0);
  if (on != app->gpu_time_on)
    g_on += on ? 1 : -1;
  app->gpu_time_on = on;
}

void gpu_time_profile(ProfileState *p) { g_profile = p; }

bool gpu_time_enabled(void) { return g_on > 0 || g_profile; }

static void copy_str(char *dst, size_t cap, const char *src) {
  SDL_strlcpy(dst, src ? src : "", cap);
}

static bool counts(const App *app) {
  return app->gpu_time_on && app->proc->frame_index >= app->gpu_time_from;
}

// A pass without a render target name is a pass internal to lub (the Gfx.Pick
// redraw)
static bool wants(App *app, const char *target) {
  return (g_profile || counts(app)) && app->proc->in_frame && target;
}

bool gpu_time_wants_pass(App *app) { return wants(app, app->pass.label); }

static void flush(GpuFrame *f, const uint64_t *ns, uint32_t count);

void gpu_time_pass_begin(App *app, const char *target) {
  g_cur = NULL;
  if (!wants(app, target))
    return;
  bool is_counted = counts(app);
  // Finding the line takes time, and --profile does not tell it
  char site[sizeof(g_cur->site)] = "";
  if (is_counted && app->host.debug && app->host.debug->profile_site)
    app->host.debug->profile_site(app, site, sizeof site);
  GpuFrame *f = &g_frames[app->proc->frame_index % GPU_TIME_FRAMES];
  if (f->used && f->frame != app->proc->frame_index)
    flush(f, NULL, 0);
  if (!f->used) {
    f->used = true;
    f->waiting = false;
    f->frame = app->proc->frame_index;
    f->n = 0;
  }
  if (f->n >= GPU_TIME_PASSES)
    return;
  g_cur_index = f->n++;
  g_cur = &f->passes[g_cur_index];
  g_cur->owner = is_counted ? app : NULL;
  copy_str(g_cur->site, sizeof g_cur->site, site);
  copy_str(g_cur->target, sizeof g_cur->target, target);
  g_cur->draws = 0;
  if (g_backend->timestamp && g_backend->timestamp(app->proc, 2 * g_cur_index))
    f->waiting = true;
}

void gpu_time_pass_end(App *app) {
  if (g_cur && g_backend->timestamp)
    g_backend->timestamp(app->proc, 2 * g_cur_index + 1);
  g_cur = NULL;
}

void gpu_time_draw(App *app) {
  (void)app;
  if (g_cur)
    g_cur->draws++;
}

static void push_done(const GpuPassRec *rec, bool timed, float seconds) {
  GpuDoneList *l = &g_pending;
  if (l->n == l->cap) {
    if (l->cap >= GPU_TIME_KEEP)
      return;
    int32_t cap = l->cap ? l->cap * 2 : 64;
    GpuDone *p = (GpuDone *)SDL_realloc(l->p, (size_t)cap * sizeof(GpuDone));
    if (!p)
      return;
    l->p = p;
    l->cap = cap;
  }
  l->p[l->n].rec = *rec;
  l->p[l->n].timed = timed;
  l->p[l->n].seconds = seconds;
  l->n++;
}

// Output the frame's passes and free the frame. If ns is NULL, they have no
// time
static void flush(GpuFrame *f, const uint64_t *ns, uint32_t count) {
  for (uint32_t i = 0; i < f->n; i++) {
    uint64_t b = ns && 2 * i < count ? ns[2 * i] : GPU_TIME_NONE;
    uint64_t e = ns && 2 * i + 1 < count ? ns[2 * i + 1] : GPU_TIME_NONE;
    bool timed = b != GPU_TIME_NONE && e != GPU_TIME_NONE && e >= b;
    uint64_t took = timed ? e - b : 0;
    const GpuPassRec *pass = &f->passes[i];
    if (g_profile)
      profile_pass(g_profile, pass->target, pass->draws, timed, took);
    if (pass->owner)
      push_done(pass, timed, (float)((double)took / 1e9));
  }
  f->used = false;
  f->n = 0;
}

void gpu_time_frame_end(Process *proc) {
  g_cur = NULL;
  GpuFrame *f = &g_frames[proc->frame_index % GPU_TIME_FRAMES];
  if (f->used && f->frame == proc->frame_index && !f->waiting)
    flush(f, NULL, 0);
}

void gpu_time_resolved(uint64_t frame, const uint64_t *ns, uint32_t count) {
  GpuFrame *f = &g_frames[frame % GPU_TIME_FRAMES];
  if (f->used && f->frame == frame && f->waiting)
    flush(f, ns, count);
}

void gpu_time_take(const App *app, App *asker, const LubGpuPass **out,
                   int32_t *count) {
  int32_t n = 0, kept = 0;
  for (int32_t i = 0; i < g_pending.n; i++)
    n += g_pending.p[i].rec.owner == app;
  LubGpuPass *taken =
      (LubGpuPass *)lub_api_frame_memory(asker, (size_t)n * sizeof(*taken));
  n = 0;
  for (int32_t i = 0; i < g_pending.n; i++) {
    const GpuDone *d = &g_pending.p[i];
    if (d->rec.owner == app)
      taken[n++] = (LubGpuPass){lub_api_frame_str(asker, d->rec.site),
                                lub_api_frame_str(asker, d->rec.target),
                                d->timed, d->seconds, d->rec.draws};
    else
      g_pending.p[kept++] = *d;
  }
  g_pending.n = kept;
  *out = taken;
  *count = n;
}

// The app is ending: stop counting and drop the passes not taken yet
void gpu_time_forget(App *app) {
  gpu_time_enable(app, false);
  int32_t kept = 0;
  for (int32_t i = 0; i < g_pending.n; i++)
    if (g_pending.p[i].rec.owner != app)
      g_pending.p[kept++] = g_pending.p[i];
  g_pending.n = kept;
  for (int k = 0; k < GPU_TIME_FRAMES; k++)
    for (uint32_t i = 0; i < g_frames[k].n; i++)
      if (g_frames[k].passes[i].owner == app)
        g_frames[k].passes[i].owner = NULL;
}
