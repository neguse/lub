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
  // What a build asks of tcs in front of the files: vm <out> [--gpu <form>]...
  const char **build_words;
  int32_t build_word_count;
  TcsHeap *heap;
  bool asked;           // tcs has got files
  SDL_Thread *clearing; // uses the heap until it has ended
  // The request that runs: the command of tcs, and what stands in front of the
  // files
  const char *const *words;
  int32_t word_count;
  const SourceText *changed;
  int32_t changed_count;
  int32_t next; // the file that tcs is most likely to read now
  int32_t exit_code;
  // The answer
  bool wrote; // `size` bytes, which may be none
  uint8_t *bytes;
  size_t size, space;
  BuildError *errors;
  int32_t error_count, error_space;
  NameText *names;
  int32_t name_count, name_space;
  bool only_names, is_in_call;
  CallText call;
  const char **parameters; // of the call
  int32_t parameter_space;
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
  c->text_count = c->error_count = c->name_count = 0;
  c->wrote = c->only_names = c->is_in_call = false;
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

// <the words of the request> [--gone <path>]... [[--lib] <file>]...
NATIVE(Machine_Host_Arguments) {
  UNUSED;
  Compiler *c = COMPILER;
  int32_t count = c->word_count;
  for (int32_t i = 0; i < c->changed_count; i++)
    count += !c->changed[i].text || c->changed[i].is_library ? 2 : 1;
  TcsList *all = tcs_list(heap, types->result, count);
  TcsString **word = (TcsString **)all->items;
  for (int32_t i = 0; i < c->word_count; i++)
    *word++ = tcs_string_z(heap, c->words[i]);
  for (int32_t i = 0; i < c->changed_count; i++) {
    if (c->changed[i].text)
      continue;
    *word++ = tcs_string_z(heap, "--gone");
    *word++ = tcs_string_z(heap, c->changed[i].path);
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

NATIVE(Machine_Host_Place) {
  UNUSED;
  COMPILER->only_names = *(bool *)arguments[0];
}

NATIVE(Machine_Host_Call) {
  UNUSED;
  Compiler *c = COMPILER;
  const TcsList *all = *(TcsList **)arguments[1];
  for (int32_t i = 0; i < all->count; i++) {
    c->parameters = (const char **)more(c->parameters, i, &c->parameter_space,
                                        sizeof(char *));
    c->parameters[i] = keep_text(c, ((TcsString **)all->items)[i]->bytes);
  }
  c->is_in_call = true;
  c->call =
      (CallText){keep_text(c, TEXT(0)), c->parameters, all->count, NUMBER(2),
                 keep_text(c, TEXT(3)), NUMBER(4)};
}

NATIVE(Machine_Host_Name) {
  UNUSED;
  Compiler *c = COMPILER;
  c->names = (NameText *)more(c->names, c->name_count, &c->name_space,
                              sizeof(NameText));
  c->names[c->name_count++] = (NameText){keep_text(c, TEXT(0)),
                                         keep_text(c, TEXT(1)),
                                         keep_text(c, TEXT(2)),
                                         keep_text(c, TEXT(3)),
                                         keep_text(c, TEXT(4)),
                                         keep_text(c, TEXT(5)),
                                         *(bool *)arguments[6],
                                         keep_text(c, TEXT(7)),
                                         NUMBER(8),
                                         NUMBER(9)};
}

NATIVE(Machine_Host_SetExitCode) {
  UNUSED;
  COMPILER->exit_code = NUMBER(0);
}

// ---- compiler.h

Compiler *compiler_new(const char *const *forms) {
  Compiler *c = (Compiler *)calloc(1, sizeof(Compiler));
  if (!c)
    return NULL;
  int32_t form_count = 0;
  while (forms && forms[form_count])
    form_count++;
  c->build_words =
      (const char **)malloc(sizeof(char *) * (size_t)(2 + form_count * 2));
  if (!c->build_words) {
    free(c);
    return NULL;
  }
  c->build_words[c->build_word_count++] = "vm";
  c->build_words[c->build_word_count++] = "memory";
  for (int32_t i = 0; i < form_count; i++) {
    c->build_words[c->build_word_count++] = "--gpu";
    c->build_words[c->build_word_count++] = forms[i];
  }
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
  free(c->names);
  free(c->parameters);
  free(c->bytes);
  free(c->build_words);
  free(c);
}

bool compiler_is_new(const Compiler *c) { return !c->asked; }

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
  c->asked = false;
}

// Runs tcs once. The answer is in the compiler then.
static void run(Compiler *c, const char *const *words, int32_t word_count,
                const SourceText *changed, int32_t count) {
  end_clearing(c);
  forget_answer(c);
  c->words = words;
  c->word_count = word_count;
  c->changed = changed;
  c->changed_count = count;
  c->next = 0;
  c->exit_code = 0;
  bool is_first = !c->asked;
  c->asked = true;
  if (!c->heap && (c->heap = tcs_heap_new(&tcs_program, c)))
    tcs_clear_later(c->heap);
  if (!c->heap || (is_first && !tcs_start(c->heap)) || !tcs_main(c->heap))
    stopped(c);
  else
    begin_clearing(c);
  c->words = NULL;
  c->word_count = 0;
  c->changed = NULL;
  c->changed_count = 0;
}

static Build written(const Compiler *c) {
  bool is_good = c->asked && c->exit_code == 0 && c->wrote;
  return (Build){is_good ? c->bytes : NULL, is_good ? c->size : 0, c->errors,
                 c->error_count};
}

Build compiler_build(Compiler *c, const SourceText *changed, int32_t count) {
  run(c, c->build_words, c->build_word_count, changed, count);
  return written(c);
}

Build compiler_format(Compiler *c, const SourceText *file) {
  static const char *const words[] = {"format"};
  run(c, words, 1, file, 1);
  return written(c);
}

NameTexts compiler_names(Compiler *c, const char *path, int32_t line,
                         int32_t column, const SourceText *changed,
                         int32_t count) {
  char line_text[16], column_text[16];
  snprintf(line_text, sizeof line_text, "%d", (int)line);
  snprintf(column_text, sizeof column_text, "%d", (int)column);
  const char *const words[] = {"names", path, line_text, column_text};
  run(c, words, 4, changed, count);
  return (NameTexts){c->names,      c->name_count,
                     c->only_names, c->is_in_call ? &c->call : NULL,
                     c->errors,     c->error_count};
}
