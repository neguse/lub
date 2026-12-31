// tcs in this process (compiler.h). The functions below are what tcs asks of
// the machine it runs on (src/tcs/Cli/Host.ref.cs). Here they read the request
// and take the answer in memory.
#include "compiler.h"
#include "tcs-runtime/tcs.h"
#include <SDL3/SDL_thread.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

struct Compiler {
  const char *const *forms; // for the GPU, NULL behind the last
  TcsHeap *heap;
  bool built;           // tcs has got files
  SDL_Thread *clearing; // uses the heap until it has ended
  // The request that runs
  const char *command; // of tcs
  const SourceText *changed;
  int32_t changed_count;
  int32_t next; // the file that tcs is most likely to read now
  int32_t exit_code;
  // The answer. The texts of the errors lie one behind the other.
  bool wrote; // `size` bytes, which may be none
  uint8_t *bytes;
  size_t size, space;
  BuildError *errors;
  int32_t error_count, error_space;
  char **texts;
  int32_t text_count, text_space;
};

static void *more(void *items, int32_t count, int32_t *space, size_t size) {
  if (count < *space)
    return items;
  *space = *space ? *space * 2 : 16;
  items = realloc(items, (size_t)*space * size);
  if (!items)
    abort();
  return items;
}

static const char *keep_text(Compiler *c, const char *text) {
  size_t size = strlen(text) + 1;
  char *copy = (char *)malloc(size);
  if (!copy)
    abort();
  memcpy(copy, text, size);
  c->texts =
      (char **)more(c->texts, c->text_count, &c->text_space, sizeof(char *));
  c->texts[c->text_count++] = copy;
  return copy;
}

static void add_error(Compiler *c, const char *path, int32_t line,
                      int32_t column, const char *text) {
  c->errors = (BuildError *)more(c->errors, c->error_count, &c->error_space,
                                 sizeof(BuildError));
  c->errors[c->error_count++] =
      (BuildError){keep_text(c, path), line, column, keep_text(c, text)};
}

static void forget_answer(Compiler *c) {
  for (int32_t i = 0; i < c->text_count; i++)
    free(c->texts[i]);
  c->text_count = c->error_count = 0;
  c->wrote = false;
  c->size = 0;
}

// ---- What tcs calls

#define NATIVE(name)                                                           \
  void name(TcsHeap *heap, void *into, void *const *arguments,                 \
            const TcsSignature *types);                                        \
  void name(TcsHeap *heap, void *into, void *const *arguments,                 \
            const TcsSignature *types)
#define UNUSED (void)heap, (void)into, (void)arguments, (void)types
#define TEXT(number) ((*(TcsString **)arguments[number])->bytes)
#define NUMBER(number) (*(int32_t *)arguments[number])
#define COMPILER ((Compiler *)tcs_host(heap))

// tcs vm <out> [--gone <path>]... [--gpu <form>]... [[--lib] <file>]...
// tcs format [--lib] <file>
NATIVE(Machine_Host_Arguments) {
  UNUSED;
  Compiler *c = COMPILER;
  bool builds = strcmp(c->command, "vm") == 0;
  int32_t form_count = 0;
  while (builds && c->forms && c->forms[form_count])
    form_count++;
  int32_t count = (builds ? 2 : 1) + form_count * 2;
  for (int32_t i = 0; i < c->changed_count; i++)
    count += !c->changed[i].text || c->changed[i].is_library ? 2 : 1;
  TcsList *all = tcs_list(heap, types->result, count);
  TcsString **word = (TcsString **)all->items;
  *word++ = tcs_string_z(heap, c->command);
  if (builds)
    *word++ = tcs_string_z(heap, "memory");
  for (int32_t i = 0; i < c->changed_count; i++) {
    if (c->changed[i].text)
      continue;
    *word++ = tcs_string_z(heap, "--gone");
    *word++ = tcs_string_z(heap, c->changed[i].path);
  }
  for (int32_t i = 0; i < form_count; i++) {
    *word++ = tcs_string_z(heap, "--gpu");
    *word++ = tcs_string_z(heap, c->forms[i]);
  }
  for (int32_t i = 0; i < c->changed_count; i++) {
    if (!c->changed[i].text)
      continue;
    if (c->changed[i].is_library)
      *word++ = tcs_string_z(heap, "--lib");
    *word++ = tcs_string_z(heap, c->changed[i].path);
  }
  *(TcsList **)into = all;
}

NATIVE(Machine_Host_ReadOrNull) {
  UNUSED;
  Compiler *c = COMPILER;
  *(TcsList **)into = NULL;
  // tcs reads the files in the order in which it got them
  for (int32_t i = 0; i < c->changed_count; i++) {
    int32_t at = (c->next + i) % c->changed_count;
    const SourceText *file = &c->changed[at];
    if (!file->text || strcmp(file->path, TEXT(0)) != 0)
      continue;
    c->next = at + 1;
    TcsList *bytes = tcs_list(heap, types->result->of, (int32_t)file->size);
    if (file->size)
      memcpy(bytes->items, file->text, file->size);
    *(TcsList **)into = bytes;
    return;
  }
}

NATIVE(Machine_Host_Write) {
  UNUSED;
  Compiler *c = COMPILER;
  const TcsList *bytes = *(TcsList **)arguments[1];
  c->size = (size_t)bytes->count;
  if (!c->bytes || c->size > c->space) {
    free(c->bytes);
    c->bytes = (uint8_t *)malloc(c->size + 1);
    c->space = c->bytes ? c->size + 1 : 0;
  }
  *(bool *)into = c->wrote = c->bytes != NULL;
  if (c->wrote && c->size)
    memcpy(c->bytes, bytes->items, c->size);
}

NATIVE(Machine_Host_Error) {
  UNUSED;
  add_error(COMPILER, "", 0, 0, TEXT(0));
}

NATIVE(Machine_Host_Mistake) {
  UNUSED;
  add_error(COMPILER, TEXT(0), NUMBER(1), NUMBER(2), TEXT(3));
}

NATIVE(Machine_Host_SetExitCode) {
  UNUSED;
  COMPILER->exit_code = NUMBER(0);
}

// ---- compiler.h

Compiler *compiler_new(const char *const *forms) {
  Compiler *c = (Compiler *)calloc(1, sizeof(Compiler));
  if (c)
    c->forms = forms;
  return c;
}

static int clear(void *heap) {
  tcs_clear((TcsHeap *)heap);
  return 0;
}

static void begin_clearing(Compiler *c) {
  c->clearing = SDL_CreateThread(clear, "lub tcs clear", c->heap);
  if (!c->clearing) // the web has no threads
    tcs_clear(c->heap);
}

static void end_clearing(Compiler *c) {
  SDL_WaitThread(c->clearing, NULL);
  c->clearing = NULL;
}

void compiler_free(Compiler *c) {
  if (!c)
    return;
  end_clearing(c);
  tcs_heap_free(c->heap);
  forget_answer(c);
  free(c->texts);
  free(c->errors);
  free(c->bytes);
  free(c);
}

bool compiler_is_new(const Compiler *c) { return !c->built; }

// A bug of tcs. What it holds now is not known, so it starts anew.
static void stopped(Compiler *c) {
  char text[1024] = "tcs: out of memory";
  const TcsStop *stop = c->heap ? tcs_stopped(c->heap) : NULL;
  if (stop)
    snprintf(text, sizeof text, "tcs itself stopped: %s, at %s:%d (%s)",
             stop->text, stop->caller_count ? stop->callers[0].at.path : "?",
             stop->caller_count ? (int)stop->callers[0].at.line : 0,
             stop->caller_count ? stop->callers[0].function : "?");
  forget_answer(c);
  add_error(c, "", 0, 0, text);
  tcs_heap_free(c->heap);
  c->heap = NULL;
  c->built = false;
}

static Build run(Compiler *c, const char *command, const SourceText *changed,
                 int32_t count) {
  end_clearing(c);
  forget_answer(c);
  c->command = command;
  c->changed = changed;
  c->changed_count = count;
  c->next = 0;
  c->exit_code = 0;
  bool is_first = !c->built;
  c->built = true;
  if (!c->heap && (c->heap = tcs_heap_new(&tcs_program, c)))
    tcs_clear_later(c->heap);
  if (!c->heap || (is_first && !tcs_start(c->heap)) || !tcs_main(c->heap))
    stopped(c);
  else
    begin_clearing(c);
  c->changed = NULL;
  c->changed_count = 0;
  bool is_good = c->built && c->exit_code == 0 && c->wrote;
  return (Build){is_good ? c->bytes : NULL, is_good ? c->size : 0, c->errors,
                 c->error_count};
}

Build compiler_build(Compiler *c, const SourceText *changed, int32_t count) {
  return run(c, "vm", changed, count);
}

Build compiler_format(Compiler *c, const SourceText *file) {
  return run(c, "format", file, 1);
}
