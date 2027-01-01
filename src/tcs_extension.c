/* The C of lider's Tcs (lider/src/Tcs.ref.cs): what the editor asks of the tcs
 * in lub (compiler.h). lub links it into the players that carry lider
 * (lub_editor in CMakeLists.txt). */
#include "compiler.h"
#include "project.h"
#include <SDL3/SDL.h>
#include <lub/lub_extension.h>

/* What tcs says about no file is no mistake of the writer but a bug of tcs */
static bool is_bug(const BuildError *error) { return !error->path[0]; }

static void log_bug(const BuildError *errors, int32_t count) {
  if (count > 0 && is_bug(&errors[0]))
    SDL_Log("%s", errors[0].text);
}

LUB_NATIVE(Tcs_Format) {
  (void)types;
  static Compiler *formatter; /* beside the one that holds the game */
  TcsString *text = *(TcsString **)arguments[0];
  SourceText file = {"", text->bytes, (size_t)text->count,
                     *(bool *)arguments[1]};
  if (!formatter)
    formatter = compiler_new(NULL);
  Build made = compiler_format(formatter, &file);
  log_bug(made.errors, made.error_count);
  *(TcsString **)into = made.bytes ? tcs_string(heap, (const char *)made.bytes,
                                                (int32_t)made.size)
                                   : text;
}

/* The program whose code was asked about last, as it stands in the editor */
typedef struct Draft {
  Project *project;
  Compiler *compiler;   /* beside the one that holds the game */
  ProjectChange change; /* what the last look at the project gave */
  char **edited;        /* the files that the editor has and did not save */
  int32_t edited_count;
} Draft;

/* As in Tcs.ref.cs */
typedef struct EditedFile {
  TcsString *path, *text;
} EditedFile;
typedef struct CodeName {
  TcsString *name, *kind, *parameters, *then, *type, *doc;
  bool fits;
  TcsString *path;
  int32_t line, column;
} CodeName;
typedef struct CodeCall {
  TcsString *name;
  TcsList *parameters;
  int32_t at;
  TcsString *doc;
  int32_t others;
} CodeCall;
typedef struct CodeNames {
  TcsList *names;
  TcsString *why;
  bool only_names;
  struct {
    int32_t has;
    CodeCall value;
  } call;
} CodeNames;

static void forget_edited(Draft *draft) {
  for (int32_t i = 0; i < draft->edited_count; i++)
    SDL_free(draft->edited[i]);
  SDL_free(draft->edited);
  draft->edited = NULL;
  draft->edited_count = 0;
}

static void open_draft(Draft *draft, const char *csproj) {
  if (draft->project && SDL_strcmp(project_path(draft->project), csproj) == 0)
    return;
  forget_edited(draft);
  project_free(draft->project);
  compiler_free(draft->compiler);
  draft->project = project_new(csproj);
  draft->compiler = compiler_new(NULL);
  draft->change = (ProjectChange){0};
}

/* These files are not saved, and no others */
static void take_edited(Draft *draft, const TcsList *files) {
  const EditedFile *file = (const EditedFile *)files->items;
  for (int32_t i = 0; i < draft->edited_count; i++) {
    bool is_there = false;
    for (int32_t k = 0; k < files->count && !is_there; k++)
      is_there = SDL_strcmp(file[k].path->bytes, draft->edited[i]) == 0;
    if (!is_there)
      project_edit(draft->project, draft->edited[i], NULL);
  }
  forget_edited(draft);
  draft->edited = (char **)SDL_calloc((size_t)files->count + 1, sizeof(char *));
  if (!draft->edited)
    return;
  for (int32_t i = 0; i < files->count; i++) {
    project_edit(draft->project, file[i].path->bytes, file[i].text->bytes);
    char *path = SDL_strdup(file[i].path->bytes);
    if (path)
      draft->edited[draft->edited_count++] = path;
  }
}

static NameTexts ask(Draft *draft, const char *path, int32_t line,
                     int32_t column) {
  bool is_new = compiler_is_new(draft->compiler);
  ProjectChange *change = &draft->change;
  change->count = 0; /* the compiler has them */
  if (is_new || project_may_have_changed(draft->project))
    *change = project_change(draft->project, is_new);
  /* Which files are the program is not known until the .csproj is repaired */
  if (change->error_count > 0)
    return (NameTexts){.errors = change->errors,
                       .error_count = change->error_count};
  return compiler_names(draft->compiler, path, line, column, change->files,
                        change->count);
}

LUB_NATIVE(Tcs_NamesAt) {
  static Draft draft;
  char csproj[4096];
  NameTexts answer = {0};
  if (lub_real_path(heap, (*(TcsString **)arguments[0])->bytes, csproj,
                    sizeof csproj)) {
    open_draft(&draft, csproj);
    take_edited(&draft, *(TcsList **)arguments[1]);
    answer = ask(&draft, (*(TcsString **)arguments[2])->bytes,
                 *(int32_t *)arguments[3], *(int32_t *)arguments[4]);
  }
  log_bug(answer.errors, answer.error_count);
  CodeNames *made = (CodeNames *)into;
  *made = (CodeNames){0};
  made->names = tcs_list(heap, types->result->members[0].type, answer.count);
  made->why =
      tcs_string_z(heap, answer.error_count > 0 && !is_bug(&answer.errors[0])
                             ? answer.errors[0].text
                             : "");
  made->only_names = answer.only_names;
  if (answer.call) {
    const CallText *call = answer.call;
    const TcsType *of = types->result->members[3].type->of; /* a CodeCall */
    TcsList *parameters =
        tcs_list(heap, of->members[1].type, call->parameter_count);
    for (int32_t i = 0; i < call->parameter_count; i++)
      ((TcsString **)parameters->items)[i] =
          tcs_string_z(heap, call->parameters[i]);
    made->call.has = 1;
    made->call.value =
        (CodeCall){tcs_string_z(heap, call->name), parameters, call->at,
                   tcs_string_z(heap, call->doc), call->others};
  }
  CodeName *names = (CodeName *)made->names->items;
  for (int32_t i = 0; i < answer.count; i++) {
    const NameText *from = &answer.names[i];
    names[i] = (CodeName){tcs_string_z(heap, from->name),
                          tcs_string_z(heap, from->kind),
                          tcs_string_z(heap, from->parameters),
                          tcs_string_z(heap, from->then),
                          tcs_string_z(heap, from->type),
                          tcs_string_z(heap, from->doc),
                          from->fits,
                          tcs_string_z(heap, from->path),
                          from->line,
                          from->column};
  }
}

LUB_EXTENSION(Tcs, LUB_FUNCTION(Tcs_Format), LUB_FUNCTION(Tcs_NamesAt))
