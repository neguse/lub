// Built into Files.so.
#include <lub/lub_extension.h>
#include <stdio.h>
#include <string.h>

// Those of the SDL that lub has loaded
typedef void (*LogOutput)(void *user, int category, int priority,
                          const char *message);
extern void SDL_GetLogOutputFunction(LogOutput *output, void **user);
extern void SDL_SetLogOutputFunction(LogOutput output, void *user);

static char project[1024];
static LogOutput before;

static void listen(void *user, int category, int priority,
                   const char *message) {
  before(user, category, priority, message);
  FILE *file = strstr(message, "compiling the whole project again")
                   ? fopen(project, "w")
                   : NULL;
  if (!file)
    return;
  fputs("<Project><Compile Remove=\"Child.cs\" /></Project>", file);
  fclose(file);
  SDL_SetLogOutputFunction(before, user);
}

LUB_NATIVE(Files_BreakMeanwhile) {
  (void)into;
  (void)types;
  void *user;
  lub_real_path(heap, (*(TcsString **)arguments[0])->bytes, project,
                sizeof project);
  SDL_GetLogOutputFunction(&before, &user);
  SDL_SetLogOutputFunction(listen, user);
}

LUB_NATIVE(Files_Move) {
  (void)into;
  (void)types;
  char from[1024], to[1024];
  lub_real_path(heap, (*(TcsString **)arguments[0])->bytes, from, sizeof from);
  lub_real_path(heap, (*(TcsString **)arguments[1])->bytes, to, sizeof to);
  if (rename(from, to) != 0)
    tcs_stop(heap, "%s does not become %s", from, to);
}

LUB_EXTENSION(Files, LUB_FUNCTION(Files_Move),
              LUB_FUNCTION(Files_BreakMeanwhile))
