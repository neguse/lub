#include "log.h"
#include <stdio.h>

#ifdef __EMSCRIPTEN__
// SDL writes every line to stderr, which the pages give to console.error
static void SDLCALL write_line(void *user, int category,
                               SDL_LogPriority priority, const char *line) {
  (void)user;
  (void)category;
  FILE *out = priority >= SDL_LOG_PRIORITY_ERROR ? stderr : stdout;
  fprintf(out, "%s\n", line);
  fflush(out);
}
#endif

void log_start(void) {
  // SDL puts "ERROR: " in front of an error. An editor that reads the lines of
  // `lub check` looks for the file there
  SDL_SetLogPriorityPrefix(SDL_LOG_PRIORITY_ERROR, "");
#ifdef __EMSCRIPTEN__
  SDL_SetLogOutputFunction(write_line, NULL);
#endif
}
