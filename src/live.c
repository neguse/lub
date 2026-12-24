// A program that is being edited (vm_origin.h): what the project says is new
// goes to the compiler, what the compiler makes of it goes to the VM, and the
// player goes on in the program that comes out. All of it happens in one call
// at the border of a frame.
#include "compiler.h"
#include "extension.h"
#include "project.h"
#include "tcs-vm/tcs_vm.h"
#include "vm_origin.h"
#include <SDL3/SDL.h>
#include <stdlib.h>
#include <string.h>

// Several files are often written one after the other, and one of them with
// more than one stroke. What is wrong in between nobody wants to read.
#define SETTLED_MS 100

typedef struct Live {
  Origin origin;
  Project *project;
  Compiler *compiler;
  // The C that the program can call. A patch looks its new functions up here
  Externals externals;
  // What the next patch goes to. NULL: the compiler and the VM begin anew
  Program *newest;
  // Where the game's own sources are: "Game.cs", "Core/", "../shared/"
  char **folders;
  int32_t folder_count;
  bool has_built;    // once, with whatever result
  bool is_broken;    // the .csproj has mistakes
  uint64_t looked;   // when the last change was seen, in ms
  ReloadEnd trouble; // errors that wait until nothing has changed for a while
  BuildError *errors;
  int32_t error_count;
  // The names of the files that have changed since the last program
  char changed[256];
  int32_t changed_count;
} Live;

static void forget_errors(Live *live) {
  for (int32_t i = 0; i < live->error_count; i++) {
    SDL_free((void *)live->errors[i].path);
    SDL_free((void *)live->errors[i].text);
  }
  free(live->errors);
  live->errors = NULL;
  live->error_count = 0;
  live->trouble = RELOAD_NONE;
}

static void keep_errors(Live *live, ReloadEnd end, const BuildError *errors,
                        int32_t count) {
  forget_errors(live);
  live->trouble = end;
  live->errors = (BuildError *)calloc((size_t)count + 1, sizeof(BuildError));
  for (int32_t i = 0; live->errors && i < count; i++)
    live->errors[live->error_count++] =
        (BuildError){SDL_strdup(errors[i].path), errors[i].line,
                     errors[i].column, SDL_strdup(errors[i].text)};
}

static void keep_error(Live *live, ReloadEnd end, const char *text) {
  keep_errors(live, end, &(BuildError){"", 0, 0, text}, 1);
}

// Names for the line in the log: Game.cs, World.cs and 18 more. A file that
// had errors in between has changed twice.
static void name_changed(Live *live, const ProjectChange *change) {
  static const int32_t most = 3;
  char *more = strstr(live->changed, " and ");
  if (more)
    *more = 0;
  for (int32_t i = 0; i < change->count; i++) {
    const char *slash = strrchr(change->files[i].path, '/');
    const char *name = slash ? slash + 1 : change->files[i].path;
    const char *was = strstr(live->changed, name);
    if (was && (was == live->changed || was[-1] == ' '))
      continue;
    if (live->changed_count++ >= most)
      continue;
    SDL_strlcat(live->changed, live->changed_count > 1 ? ", " : "",
                sizeof live->changed);
    SDL_strlcat(live->changed, name, sizeof live->changed);
  }
  if (live->changed_count > most) {
    char text[32];
    SDL_snprintf(text, sizeof text, " and %d more",
                 (int)(live->changed_count - most));
    SDL_strlcat(live->changed, text, sizeof live->changed);
  }
}

static void forget_folders(Live *live) {
  for (int32_t i = 0; i < live->folder_count; i++)
    SDL_free(live->folders[i]);
  live->folder_count = 0;
}

// The first name of each path, and all of ../../shared/
static void find_folders(Live *live) {
  forget_folders(live);
  int32_t count;
  const SourceText *sources = project_sources(live->project, &count);
  for (int32_t i = 0; i < count; i++) {
    if (sources[i].is_library || !sources[i].text)
      continue;
    const char *path = sources[i].path, *end = path;
    do
      end += strcspn(end, "/") + (end[strcspn(end, "/")] == '/');
    while (end[-1] == '/' && end - path >= 3 &&
           strncmp(end - 3, "../", 3) == 0);
    size_t size = (size_t)(end - path);
    bool is_known = false;
    for (int32_t k = 0; k < live->folder_count && !is_known; k++)
      is_known = strlen(live->folders[k]) == size &&
                 strncmp(live->folders[k], path, size) == 0;
    char **more = is_known
                      ? NULL
                      : (char **)realloc(live->folders,
                                         sizeof(char *) *
                                             (size_t)(live->folder_count + 1));
    if (!more)
      continue;
    live->folders = more;
    if ((more[live->folder_count] = SDL_strndup(path, size)))
      live->folder_count++;
  }
}

static int32_t folders(Origin *origin, const char *const **out) {
  Live *live = (Live *)origin;
  find_folders(live);
  *out = (const char *const *)live->folders;
  return live->folder_count;
}

static bool is_known(const Live *live, const ProjectChange *change) {
  bool is_same = live->error_count == change->error_count;
  for (int32_t i = 0; is_same && i < change->error_count; i++)
    is_same = strcmp(live->errors[i].path, change->errors[i].path) == 0 &&
              strcmp(live->errors[i].text, change->errors[i].text) == 0;
  return is_same;
}

// The compiler and the VM have the same picture of the program only as long as
// each patch arrives. After one that did not, both begin anew.
static void begin_anew(Live *live) {
  program_drop(live->newest);
  live->newest = NULL;
  compiler_free(live->compiler);
  live->compiler = compiler_new();
}

// The next X.ref.cs of the game, from the source at on. NULL after the last.
static const char *next_reference(const Live *live, int32_t *at) {
  int32_t count;
  const SourceText *sources = project_sources(live->project, &count);
  while (*at < count) {
    int32_t i = (*at)++;
    const char *file = project_file(live->project, i);
    size_t size = file ? strlen(file) : 0;
    if (!sources[i].is_library && sources[i].text && size > 7 &&
        strcmp(file + size - 7, ".ref.cs") == 0)
      return file;
  }
  return NULL;
}

// The first X.ref.cs whose C was built since the program was loaded. NULL when
// there is none. After a patch that program would go on with the C from before,
// which may take something else than the X.ref.cs says now.
static const char *find_new_c(const Live *live) {
  const char *file;
  for (int32_t at = 0; (file = next_reference(live, &at));)
    if (externals_is_old(&live->externals, file))
      return file;
  return NULL;
}

// The first program, or the next one after a patch.
static TcsProgram *next_program(Live *live, const Build *build, char **why) {
  if (live->newest)
    return tcs_vm_patch(live->newest->tcs, build->bytes, build->size, why);
  externals_free(&live->externals);
  externals_begin(&live->externals);
  const char *file;
  for (int32_t at = 0; (file = next_reference(live, &at));)
    externals_add_beside(&live->externals, file);
  return tcs_vm_load(build->bytes, build->size, live->externals.items,
                     live->externals.count, why);
}

// Looks at the files, for the compiler that is there now. false when the
// .csproj has mistakes, which are kept then.
static bool look(Live *live, ProjectChange *change) {
  *change = project_change(live->project, compiler_is_new(live->compiler));
  bool was_broken = live->is_broken;
  live->is_broken = change->error_count > 0;
  // A project that is broken is looked at again and again
  if (live->is_broken && was_broken && is_known(live, change))
    return false;
  if (live->is_broken || change->count)
    live->looked = SDL_GetTicks();
  if (live->is_broken)
    keep_errors(live, RELOAD_BUILD_FAILED, change->errors, change->error_count);
  return !live->is_broken;
}

// Builds what has changed. NULL when there are errors, which are kept then.
static Program *build(Live *live) {
  bool was_broken = live->is_broken;
  ProjectChange change;
  if (!look(live, &change))
    return NULL;
  if (!change.count)
    return was_broken ? live->newest : NULL;
  name_changed(live, &change);
  const char *of = live->newest ? find_new_c(live) : NULL;
  if (of) {
    SDL_Log("lub: compiling the whole project again, because the library of %s "
            "is new",
            of);
    begin_anew(live);
    if (!look(live, &change))
      return NULL;
  }
  bool is_new = compiler_is_new(live->compiler);
  Build made = compiler_build(live->compiler, change.files, change.count);
  char *why = NULL;
  TcsProgram *tcs = made.bytes ? next_program(live, &made, &why) : NULL;
  bool has_stopped = compiler_is_new(live->compiler);
  if (!is_new && !tcs && (made.bytes || has_stopped)) {
    // The change needs C that is not there, or tcs has a bug in what it has
    // kept from before. The log says why, because this is slower than a patch
    SDL_Log("lub: compiling the whole project again, because %s%s",
            has_stopped ? ""
                        : "the program that runs can not take the change: ",
            has_stopped ? made.errors[0].text
            : why       ? why
                        : "out of memory");
    free(why);
    why = NULL;
    begin_anew(live);
    if (!look(live, &change))
      return NULL;
    made = compiler_build(live->compiler, change.files, change.count);
    tcs = made.bytes ? next_program(live, &made, &why) : NULL;
  }
  if (!made.bytes) {
    keep_errors(live, RELOAD_BUILD_FAILED, made.errors, made.error_count);
    return NULL;
  }
  Program *program = tcs ? program_of_vm(tcs) : NULL;
  if (!program) {
    keep_error(live, RELOAD_FAILED, why ? why : "out of memory");
    free(why);
    begin_anew(live);
    return NULL;
  }
  program_drop(live->newest);
  live->newest = program;
  return program;
}

static void update(Origin *origin, Player *player) {
  Live *live = (Live *)origin;
  // Before the question: a change after it is seen only by the next call, and
  // the build below can take longer than the whole wait
  uint64_t asked = SDL_GetTicks();
  if (project_may_have_changed(live->project)) {
    uint64_t began = SDL_GetTicksNS();
    Program *program = build(live);
    char *why = NULL;
    if (program && player_take(player, program, live->changed, began, &why)) {
      forget_errors(live);
      live->changed[0] = 0;
      live->changed_count = 0;
    } else if (program) {
      keep_error(live, RELOAD_FAILED, why ? why : "out of memory");
      free(why);
    }
  }
  // The first time nobody is in the middle of writing
  if (live->trouble != RELOAD_NONE &&
      (!live->has_built || asked >= live->looked + SETTLED_MS)) {
    player_refuse(player, live->trouble, live->errors, live->error_count);
    live->trouble = RELOAD_NONE;
  }
  live->has_built = true;
}

static void close_live(Origin *origin) {
  Live *live = (Live *)origin;
  program_drop(live->newest);
  compiler_free(live->compiler);
  project_free(live->project);
  externals_free(&live->externals);
  forget_errors(live);
  forget_folders(live);
  free(live->folders);
  free(live);
}

Origin *live_open(const char *csproj) {
  Live *live = (Live *)calloc(1, sizeof(Live));
  if (!live)
    return NULL;
  live->origin = (Origin){update, close_live, folders, true};
  live->project = project_new(csproj);
  live->compiler = compiler_new();
  return &live->origin;
}

Project *live_project(Origin *origin) {
  return origin->update == update ? ((Live *)origin)->project : NULL;
}

void live_edit(Origin *origin, const char *path, const char *text) {
  Project *project = live_project(origin);
  if (project)
    project_edit(project, path, text);
}
