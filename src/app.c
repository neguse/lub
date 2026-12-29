#include "app.h"
#include "api_internal.h"
#include "backend.h"
#include "gpu_stats.h"
#include "gpu_time.h"
#include "log.h"
#include "physics_box2d.h"
#include "physics_box3d.h"
#include "pick.h"
#include <SDL3/SDL.h>
#include <math.h>
#include <stdlib.h>
#include <string.h>

// Selected in app_backend_init; NULL until then. All GPU work goes through
// g_backend->xxx() after that point.
const RenderBackend *g_backend = NULL;

// Default backend when unspecified = the most direct implementation for that
// platform.
#if defined(__EMSCRIPTEN__)
#define LUB_DEFAULT_BACKEND BACKEND_WEBGPU
#elif defined(_WIN32)
#define LUB_DEFAULT_BACKEND BACKEND_D3D12
#elif defined(__ANDROID__) && defined(LUB_HAS_OPENXR)
// The Android player is for VR headsets (Meta Quest)
#define LUB_DEFAULT_BACKEND BACKEND_OPENXR
#elif defined(__linux__)
#define LUB_DEFAULT_BACKEND BACKEND_VULKAN
#elif defined(__APPLE__)
#define LUB_DEFAULT_BACKEND BACKEND_METAL
#else
#define LUB_DEFAULT_BACKEND BACKEND_SDLGPU
#endif

#ifndef __EMSCRIPTEN__
// vulkan / sdlgpu (Vulkan driver) require a Vulkan-capable surface.
// d3d12 does not use Vulkan, so drop the flag so that a window can be created
// even in environments without a Vulkan ICD (CI without a GPU, etc.). metal
// uses a view with a CAMetalLayer and draws Retina / iPhone screens at physical
// pixels.
static SDL_WindowFlags window_flags_for_backend(BackendKind kind) {
  if (kind == BACKEND_OPENXR)
    return SDL_WINDOW_HIDDEN;
  SDL_WindowFlags flags = SDL_WINDOW_RESIZABLE;
  if (kind == BACKEND_METAL)
    flags |= SDL_WINDOW_METAL | SDL_WINDOW_HIGH_PIXEL_DENSITY;
  else if (kind != BACKEND_D3D12)
    flags |= SDL_WINDOW_VULKAN;
#ifdef SDL_PLATFORM_IOS
  // On iPhone, the window always covers the whole screen.
  // Making it fullscreen hides the status bar.
  flags |= SDL_WINDOW_FULLSCREEN;
#endif
  return flags;
}
#endif

// SDL moves its position of a hidden cursor along with the mouse, and shows the
// cursor again where that ended.
// The browser shows it where it was hidden, and so does lub everywhere.
// The motion comes here before SDL adds it to the position, so it goes on as an
// event of its own and leaves the position alone.
static void SDLCALL hidden_motion(void *user, Uint64 time, SDL_Window *window,
                                  SDL_MouseID mouse, float *x, float *y) {
  (void)user;
  (void)window;
  (void)mouse;
  if (*x == 0.0f && *y == 0.0f)
    return;
  SDL_Event moved = {.motion = {.type = SDL_EVENT_MOUSE_MOTION,
                                .timestamp = time,
                                .xrel = *x,
                                .yrel = *y}};
  SDL_GetMouseState(&moved.motion.x, &moved.motion.y);
  SDL_PushEvent(&moved);
  *x = *y = 0.0f;
}

bool process_init(Process *proc, LubStr backend, bool headless) {
  memset(proc, 0, sizeof(*proc));
  // The host's choice is read here so that the window fits it. Without one,
  // App.Config may still choose (after the window is created).
  proc->backend.kind = LUB_DEFAULT_BACKEND;
#ifndef __EMSCRIPTEN__
  // Export draws nothing, so it ignores the choice
  if (!export_active() && backend.len > 0) {
    char error[1024];
    if (!backend_choice_parse(backend, &proc->backend, error, sizeof(error))) {
      log_error("--backend: %s", error);
      return false;
    }
    proc->backend_from_host = true;
  }
  backend_choice_set_vk_drivers(&proc->backend);
#else
  (void)backend;
#endif

  proc->phase = APP_PHASE_PRE_BACKEND;
  capture_state_init(&proc->capture);
  if (headless)
    return true;
  const char *title =
      SDL_GetAppMetadataProperty(SDL_PROP_APP_METADATA_NAME_STRING);
#ifdef __EMSCRIPTEN__
  // The window is the box that the CSS of the page gives the canvas, and has
  // this size only on a page that gives it none.
  proc->window =
      SDL_CreateWindow(title, LUB_DEFAULT_WINDOW_W, LUB_DEFAULT_WINDOW_H,
                       SDL_WINDOW_RESIZABLE | SDL_WINDOW_HIGH_PIXEL_DENSITY);
#else
  proc->window =
      SDL_CreateWindow(title, LUB_DEFAULT_WINDOW_W, LUB_DEFAULT_WINDOW_H,
                       window_flags_for_backend(proc->backend.kind));
#endif
  if (!proc->window) {
    log_error("SDL_CreateWindow failed: %s", SDL_GetError());
    return false;
  }
  SDL_SetRelativeMouseTransform(hidden_motion, NULL);
  return true;
}

// Destroying them while frames in flight still use them is left to the
// backend's destroy_image, as for any image.
static void process_release_main(Process *proc) {
  if (proc->main_color)
    g_backend->destroy_image(proc->main_color);
  if (proc->main_depth)
    g_backend->destroy_image(proc->main_depth);
  proc->main_color = proc->main_depth = 0;
  proc->last_w = proc->last_h = 0;
}

static void process_ensure_main(Process *proc, int w, int h) {
  if (w <= 0 || h <= 0 ||
      (proc->main_color && proc->last_w == w && proc->last_h == h))
    return;
  process_release_main(proc);
  ImageDesc color = {
      .fmt = g_backend->main_format, .w = w, .h = h, .render_target = true};
  ImageDesc depth = {
      .fmt = SGL_PF_DEPTH24_STENCIL8, .w = w, .h = h, .render_target = true};
  proc->main_color = g_backend->make_image(&color);
  proc->main_depth = g_backend->make_image(&depth);
  if (!proc->main_color || !proc->main_depth) {
    log_error("main image %dx%d could not be made", w, h);
    process_release_main(proc);
    return;
  }
  proc->last_w = w;
  proc->last_h = h;
}

void process_shutdown(Process *proc) {
  capture_state_shutdown(&proc->capture);
  if (g_backend) {
    process_release_main(proc);
    g_backend->shutdown(proc);
  }
  gpu_stats_shutdown(proc->frame_index, g_backend ? g_backend->name : NULL);
  if (proc->window)
    SDL_DestroyWindow(proc->window);
  proc->window = NULL;
  audio_device_destroy(proc->audio_device);
  proc->audio_device = NULL;
}

bool app_init(App *app, Process *proc, App *opened_by) {
  memset(app, 0, sizeof(*app));
  app->proc = proc;
  app->opened_by = opened_by;
  pass_state_init(&app->pass);
  pass_state_set_app(&app->pass, app);
  res_table_init(&app->res, &proc->res_next_handle, &app->versions);
  pipeline_cache_init(&app->pip_cache);
  app->declare_epoch = 1;
  app_begin(app);
  return true;
}

void app_begin(App *app) {
  app->in_init = true;
  app->just_loaded = true;
  // What App.Config sets
  app->readback_depth = 8;
  app->resource_sweep_after_frames = 120;
  app->readback_fixed_latency = app->proc->readback_fixed_latency;
  if (!app->opened_by)
    app->proc->max_density = 0.0f;
  app_size(app, &app->told_w, &app->told_h);
  phys2d_state_shutdown(&app->phys);
  phys2d_state_init(&app->phys, &app->versions);
  phys3d_state_shutdown(&app->phys3);
  phys3d_state_init(&app->phys3, &app->versions);
  api_app_shutdown(app);
  // Answers to questions of the game that was here before
  api_gfx_drop_reads(app);
  pick_shutdown(app);
  free(app->error);
  app->error = NULL;
  if (app->audio)
    audio_master_volume(app->audio, 1.0f);
  api_input_release_mouse(app);
  versions_set_back(&app->versions, &(Versions){0});
}

void app_size(App *app, int *w, int *h) {
  int x, y;
  *w = app->main_w;
  *h = app->main_h;
  if (!app->opened_by)
    process_main_rect(app->proc, &x, &y, w, h);
  if (*w <= 0)
    *w = 1280;
  if (*h <= 0)
    *h = 720;
}

void app_add_event(App *app, const LubInputEvent *e) {
  if (app->nevents == app->capevents) {
    int32_t cap = app->capevents ? app->capevents * 2 : 32;
    LubInputEvent *events =
        (LubInputEvent *)realloc(app->events, (size_t)cap * sizeof(*events));
    if (!events)
      return;
    app->events = events;
    app->capevents = cap;
  }
  app->events[app->nevents++] = *e;
}

// Many things change the size: the window, its safe area, the density cap and
// the fixed size of App.Config, the target of App.Step, and a state that knows
// another one. So it is compared here instead of taken from where it changes.
void app_tell_size(App *app) {
  int w, h;
  app_size(app, &w, &h);
  if (w == app->told_w && h == app->told_h)
    return;
  app->told_w = w;
  app->told_h = h;
  LubInputEvent event = {.which = LUB_INPUT_EVENT_WINDOW_RESIZE_EVENT};
  event.of.window_resize_event = (LubWindowResizeEvent){w, h};
  app_add_event(app, &event);
}

bool app_backend_init(App *app) {
  const BackendChoice *choice = &app->proc->backend;
  const char *name = backend_kind_name(choice->kind);
  bool is_vulkan =
      choice->kind == BACKEND_VULKAN || choice->kind == BACKEND_OPENXR;
  if (app->proc->gpu_validation && !is_vulkan &&
      choice->kind != BACKEND_D3D12 && choice->kind != BACKEND_SDLGPU) {
    log_error("lub: --gpu-validation needs the backend vulkan, openxr, d3d12 "
              "or sdlgpu, not %s",
              name);
    return false;
  }
  if (app->proc->vulkan_render_pass && !is_vulkan) {
    log_error("lub: --vulkan-render-pass needs the backend vulkan or openxr, "
              "not %s",
              name);
    return false;
  }
#ifndef __EMSCRIPTEN__
  // App.Config may have replaced the choice process_init made
  backend_choice_set_vk_drivers(choice);
  // An XR headset or a browser page is where these draw
  if (!app->proc->window && !export_active() &&
      (choice->kind == BACKEND_OPENXR || choice->kind == BACKEND_WEBGPU)) {
    log_error("backend '%s' cannot draw without a window (--headless)",
              backend_kind_name(choice->kind));
    return false;
  }
  // If App.Config overrides the backend after the window is created, the window
  // may lack SDL_WINDOW_VULKAN. Recreate it only in that case (the reverse — an
  // extra flag — is harmless, so leave it).
  SDL_WindowFlags want = window_flags_for_backend(choice->kind);
  if (app->proc->window && (want & SDL_WINDOW_VULKAN) &&
      !(SDL_GetWindowFlags(app->proc->window) & SDL_WINDOW_VULKAN)) {
    int w = 0, h = 0;
    SDL_GetWindowSize(app->proc->window, &w, &h);
    SDL_DestroyWindow(app->proc->window);
    app->proc->window = SDL_CreateWindow(
        SDL_GetAppMetadataProperty(SDL_PROP_APP_METADATA_NAME_STRING), w, h,
        want);
    if (!app->proc->window) {
      log_error("SDL_CreateWindow (vulkan-capable) failed: %s", SDL_GetError());
      return false;
    }
  }

  if (export_active()) {
    // Export does not depend on the backend (--backend or App.Config)
    g_backend = &g_backend_export;
  } else {
    switch (choice->kind) {
    case BACKEND_SDLGPU:
      g_backend = &g_backend_sdlgpu;
      break;
    case BACKEND_D3D12:
#if defined(_WIN32)
      g_backend = &g_backend_d3d12;
      break;
#else
      log_error("backend 'd3d12' is Windows-only");
      return false;
#endif
    case BACKEND_VULKAN:
    case BACKEND_OPENXR:
#if defined(LUB_HAS_VULKAN)
      g_backend = &g_backend_vulkan;
      break;
#else
      log_error("backend '%s' is not available in this build",
                backend_kind_name(choice->kind));
      return false;
#endif
    case BACKEND_METAL:
#if defined(__APPLE__)
      g_backend = &g_backend_metal;
      break;
#else
      log_error("backend 'metal' is Apple-only");
      return false;
#endif
    case BACKEND_WEBGPU:
      log_error("backend 'webgpu' is web-only");
      return false;
    }
  }
#else
  // wasm build: webgpu backend only (the choice is ignored).
  g_backend = &g_backend_webgpu;
#endif
  SDL_Log("backend selected: %s%s%s",
          choice->kind == BACKEND_OPENXR ? "openxr" : g_backend->name,
          choice->device == BACKEND_DEVICE_WARP     ? ", device warp"
          : choice->device == BACKEND_DEVICE_VK_ICD ? ", Vulkan ICD "
                                                    : "",
          choice->device == BACKEND_DEVICE_VK_ICD ? choice->vk_driver_files
                                                  : "");
  if (!g_backend->init(app->proc)) {
    log_error("backend init failed");
    return false;
  }
  app->proc->phase = APP_PHASE_POST_BACKEND;
  return true;
}

bool process_frame_waits_for_gpu(Process *proc) {
  if (!capture_state_in_flight(&proc->capture))
    return false;
  if (capture_state_finish(&proc->capture, false) && proc->capture.then_exit)
    proc->capture_then_exit = true;
  return true;
}

void process_frame_begin(Process *proc, int *out_w, int *out_h) {
  int w = 0, h = 0;
  g_backend->begin_frame(proc, &w, &h);
  if (proc->fixed_w > 0 && proc->fixed_h > 0) {
    w = proc->fixed_w;
    h = proc->fixed_h;
  }
  process_ensure_main(proc, w, h);
  proc->in_frame = true;
  if (out_w)
    *out_w = proc->last_w;
  if (out_h)
    *out_h = proc->last_h;
}

// Recount fps every second
static void process_count_fps(Process *proc) {
  uint64_t now_ns;
  if (proc->fixed_frame_dt > 0.0) {
    proc->fps_fixed_ns += (uint64_t)(proc->fixed_frame_dt * 1e9 + 0.5);
    now_ns = proc->fps_fixed_ns;
  } else {
    now_ns = SDL_GetTicksNS();
  }
  if (proc->fps_last_ns == 0) {
    proc->fps_last_ns = now_ns;
    proc->fps_frame_count = 0;
    return;
  }
  proc->fps_frame_count++;
  uint64_t elapsed_ns = now_ns - proc->fps_last_ns;
  if (elapsed_ns < 1000000000ULL)
    return;
  if (proc->fixed_frame_dt > 0.0) {
    // fixed dt comes from a float, so 1/dt is off from 60 or 80 by about 1e-6.
    // Round to 1e-3 to get a clean value
    proc->actual_fps = floor(1000.0 / proc->fixed_frame_dt + 0.5) / 1000.0;
  } else {
    proc->actual_fps =
        (double)proc->fps_frame_count * 1000000000.0 / (double)elapsed_ns;
  }
  proc->fps_last_ns = now_ns;
  proc->fps_frame_count = 0;
}

void process_frame_submit(Process *proc) {
  gpu_time_frame_end(proc);
  // The readback is recorded into the frame, so it reads what the frame drew
  if (capture_state_drain(&proc->capture, proc) && proc->capture.then_exit)
    proc->capture_then_exit = true;
  g_backend->end_frame(proc);
  proc->in_frame = false;
  process_count_fps(proc);
  // A backend that cannot block finishes it at a later frame boundary
  // (process_frame_waits_for_gpu)
  if (capture_state_in_flight(&proc->capture) &&
      !g_backend->cannot_block_on_gpu &&
      capture_state_finish(&proc->capture, true) && proc->capture.then_exit)
    proc->capture_then_exit = true;
}

void process_frame_end(Process *proc) {
  proc->frame_index++;
  gpu_stats_frame(proc->frame_index, g_backend ? g_backend->name : NULL);
}

bool app_frame_waits_for_gpu(App *app) {
  if (!g_backend || !g_backend->cannot_block_on_gpu)
    return false;
  // In the guaranteed mode, readback and pick need the results to deliver in
  // this frame
  return app->readback_fixed_latency &&
         !(api_gfx_readbacks_due_ready(app) && pick_due_ready(app));
}

static void app_on_shader_release(void *ctx, uintptr_t old_shader) {
  App *app = (App *)ctx;
  pipeline_cache_invalidate_shader(&app->pip_cache, old_shader);
}

void app_frame_end(App *app) {
  // Sweep of snds / readback queues declared by key.
  // The PCM of retired snds is reclaimed afterwards by audio_state_frame_end.
  api_audio_frame_end(app);
  api_gfx_frame_end(app);
  if (app->audio) {
    audio_state_frame_end(app->audio, app->proc->frame_dt);
  }
  if (app->resource_sweep_after_frames > 0) {
    int64_t cf = app->resource_frame;
    int64_t thr = (int64_t)app->resource_sweep_after_frames;
    // Pipelines first: invalidate_shader (called by res sweep) walks the
    // same buckets, so ordering avoids touching freed entries.
    pipeline_cache_sweep(&app->pip_cache, cf, thr);
    res_table_sweep(&app->res, cf, thr, app_on_shader_release, app);
  }
  // Reclaim the backing data of frame-scoped views
  app_frame_garbage_drain(app);
  digest_frame_end(app);
  app->just_loaded = false;
  if (!app->stopped)
    app->resource_frame++;
  app->frame_index++;
}

bool app_set_args(App *app, LubStr args) {
  int32_t n = 0;
  for (int32_t i = 0; i < args.len; i++)
    n += args.ptr[i] == '\0';
  app->args_text = (char *)malloc((size_t)args.len);
  app->args = (LubStr *)calloc((size_t)(n ? n : 1), sizeof(LubStr));
  if (!app->args_text || !app->args)
    return false;
  memcpy(app->args_text, args.ptr, (size_t)args.len);
  for (int32_t at = 0; app->nargs < n;) {
    int32_t len = (int32_t)strlen(app->args_text + at);
    app->args[app->nargs++] = (LubStr){app->args_text + at, len};
    at += len + 1;
  }
  return true;
}

void app_shutdown(App *app) {
  // Close opened apps while the backend still exists
  api_app_shutdown(app);
  api_input_release_mouse(app);
  free(app->args);
  free(app->args_text);
  app->args = NULL;
  app->args_text = NULL;
  app->nargs = 0;
  free(app->events);
  app->events = NULL;
  app->nevents = app->capevents = 0;
  free(app->error);
  app->error = NULL;
  gpu_time_forget(app);
  pick_shutdown(app);
  // Pipelines reference shaders, so destroy pipelines before resources.
  pipeline_cache_shutdown(&app->pip_cache);
  api_gfx_shutdown(
      app); // readback queues (including the backend's readback requests)
  api_audio_shutdown(app);
  app_frame_garbage_free(app);
  api_io_shutdown(app);
  audio_state_destroy(app->audio);
  app->audio = NULL;
  phys3d_state_shutdown(&app->phys3);
  phys2d_state_shutdown(&app->phys);
  res_table_shutdown(&app->res);
  versions_free(&app->versions);
}
