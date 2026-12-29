// The title of the window is the name of the project, and SDL has it as the
// name of the app, which is what the backend and the OpenXR runtime are told.
#include "api_internal.h"
#include <stdio.h>
#include <string.h>

static const char name[] = "箱庭 Cave 2.0";

static int failures;

static void expect(const char *what, const char *got) {
  if (got && strcmp(got, name) == 0)
    return;
  fprintf(stderr, "FAIL: %s is \"%s\", want \"%s\"\n", what,
          got ? got : "(none)", name);
  ++failures;
}

int main(void) {
  char csproj[512];
  SDL_snprintf(csproj, sizeof(csproj), "%s%s.csproj", SDL_GetBasePath(), name);
  static const char text[] = "<Project />";
  if (!SDL_SaveFile(csproj, text, strlen(text))) {
    fprintf(stderr, "FAIL: %s: %s\n", csproj, SDL_GetError());
    return 1;
  }
  SDL_SetHint(SDL_HINT_VIDEO_DRIVER, "offscreen");
  LubHostOpts opts = {.project = lub_str_c(csproj)};
  LubContext *ctx = lub_host_create(&opts);
  SDL_RemovePath(csproj);
  if (!ctx)
    return 1;
  expect("the title of the window",
         SDL_GetWindowTitle(lub_api_app(ctx)->proc->window));
  expect("the name of the app",
         SDL_GetAppMetadataProperty(SDL_PROP_APP_METADATA_NAME_STRING));
  lub_host_destroy(ctx);
  if (!failures)
    puts("app name smoke: PASS");
  return failures ? 1 : 0;
}
