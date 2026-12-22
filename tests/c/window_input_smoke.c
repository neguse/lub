// Checks Input.Focused and Input.CaptureMouse with an SDL offscreen window.
// An offscreen window has input focus and does not support relative mouse mode.
// CaptureMouse returns false when it could not be applied, and releasing it
// succeeds.
#include "api_internal.h"
#include "game_host.h"
#include <stdio.h>

static int failures;

static void check(bool ok, const char *message) {
  if (!ok) {
    fprintf(stderr, "FAIL: %s (%s)\n", message, SDL_GetError());
    ++failures;
  }
}

int main(void) {
  SDL_SetHint(SDL_HINT_VIDEO_DRIVER, "offscreen");
  LubContext *ctx = lub_host_create(NULL);
  check(ctx != NULL, "lub_host_create");
  if (!ctx)
    return 1;
  SDL_Window *window = lub_api_app(ctx)->proc->window;
  SDL_Event event;
  while (SDL_PollEvent(&event))
    game_host_sdl_event(lub_api_app(ctx), &event);
  bool out = false;
  check(lub_input_focused(ctx, &out) == LUB_OK && out,
        "the offscreen window has input focus");
  check(lub_input_capture_mouse(ctx, true) == LUB_OK &&
            lub_input_mouse_captured(ctx, &out) == LUB_OK && !out &&
            !SDL_GetWindowRelativeMouseMode(window),
        "the mouse is not captured where offscreen cannot do it");
  check(lub_input_capture_mouse(ctx, false) == LUB_OK, "release is accepted");
  lub_host_destroy(ctx);
  if (!failures)
    puts("window input smoke: PASS");
  return failures ? 1 : 0;
}
