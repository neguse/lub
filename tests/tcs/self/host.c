// The C of src/tcs/Cli/Host.ref.cs, for tcs made into C, and with HOST_VM for
// tcs on the tcs VM: `program <module> <arguments ...>`.
#include "tcs_heap.h"

#include <stdio.h>
#include <stdlib.h>

#define NATIVE(name)                                                           \
  void name(TcsHeap *heap, void *into, void *const *arguments,                 \
            const TcsSignature *types);                                        \
  void name(TcsHeap *heap, void *into, void *const *arguments,                 \
            const TcsSignature *types)
#define UNUSED (void)heap, (void)into, (void)arguments, (void)types
#define TEXT(number) ((*(TcsString **)arguments[number])->bytes)

static int count, code;
static char **words;

NATIVE(Machine_Host_Arguments) {
  UNUSED;
  TcsList *all = tcs_list(heap, types->result, count - 1);
  for (int i = 1; i < count; i++)
    ((TcsString **)all->items)[i - 1] = tcs_string_z(heap, words[i]);
  *(TcsList **)into = all;
}

NATIVE(Machine_Host_ReadOrNull) {
  UNUSED;
  *(TcsList **)into = NULL;
  FILE *file = fopen(TEXT(0), "rb");
  if (!file)
    return;
  fseek(file, 0, SEEK_END);
  long size = ftell(file);
  rewind(file);
  if (size >= 0) {
    TcsList *bytes = tcs_list(heap, types->result->of, (int32_t)size);
    if (fread(bytes->items, 1, (size_t)size, file) == (size_t)size)
      *(TcsList **)into = bytes;
  }
  fclose(file);
}

NATIVE(Machine_Host_Write) {
  UNUSED;
  const TcsList *bytes = *(TcsList **)arguments[1];
  size_t size = (size_t)bytes->count;
  FILE *file = fopen(TEXT(0), "wb");
  bool is_whole = file && fwrite(bytes->items, 1, size, file) == size;
  *(bool *)into = file && fclose(file) == 0 && is_whole;
}

NATIVE(Machine_Host_Error) {
  UNUSED;
  fprintf(stderr, "%s\n", TEXT(0));
}

NATIVE(Machine_Host_Mistake) {
  UNUSED;
  fprintf(stderr, "%s(%d,%d): error: %s\n", TEXT(0),
          (int)*(int32_t *)arguments[1], (int)*(int32_t *)arguments[2],
          TEXT(3));
}

static void print_in_one_line(const char *text) {
  for (; *text; text++)
    putchar(*text == '\n' ? ' ' : *text);
}

NATIVE(Machine_Host_Place) {
  UNUSED;
  if (*(bool *)arguments[0])
    printf("only a name can stand there\n");
}

NATIVE(Machine_Host_Call) {
  UNUSED;
  const TcsList *parameters = *(TcsList **)arguments[1];
  int others = (int)*(int32_t *)arguments[4];
  printf("in %s(", TEXT(0));
  for (int32_t i = 0; i < parameters->count; i++)
    printf("%s%s", i > 0 ? ", " : "",
           ((TcsString **)parameters->items)[i]->bytes);
  printf("): %d: ", (int)*(int32_t *)arguments[2] + 1);
  print_in_one_line(TEXT(3));
  if (others > 0)
    printf(" +%d", others);
  putchar('\n');
}

NATIVE(Machine_Host_Name) {
  UNUSED;
  printf("%s(%d,%d): %s%s%s: %s %s: ", TEXT(7), (int)*(int32_t *)arguments[8],
         (int)*(int32_t *)arguments[9], *(bool *)arguments[6] ? "*" : "",
         TEXT(0), TEXT(2), TEXT(1), TEXT(4));
  print_in_one_line(TEXT(5));
  putchar('\n');
}

NATIVE(Machine_Host_SetExitCode) {
  UNUSED;
  code = *(int32_t *)arguments[0];
}

#ifdef HOST_VM
#include "tcs_state.h"
#include "tcs_vm.h"

static void ignore(void *context, const TcsNode *node) {
  (void)context, (void)node;
}

#define ROW(name) {#name, name}
static const TcsExternal externals[] = {
    ROW(Machine_Host_Arguments),  ROW(Machine_Host_ReadOrNull),
    ROW(Machine_Host_Write),      ROW(Machine_Host_Error),
    ROW(Machine_Host_Mistake),    ROW(Machine_Host_Place),
    ROW(Machine_Host_Call),       ROW(Machine_Host_Name),
    ROW(Machine_Host_SetExitCode)};

static TcsProgram *load(const char *path) {
  static uint8_t bytes[1 << 24];
  FILE *file = fopen(path, "rb");
  size_t size = file ? fread(bytes, 1, sizeof bytes, file) : 0;
  if (file)
    fclose(file);
  char *why = NULL;
  TcsProgram *program = tcs_vm_load(
      bytes, size, externals, sizeof externals / sizeof externals[0], &why);
  if (!program)
    fprintf(stderr, "%s: %s\n", path, why ? why : "out of memory");
  return program;
}
#endif

int main(int argc, char **argv) {
#ifdef HOST_VM
  TcsProgram *program = argc > 1 ? load(argv[1]) : NULL;
  if (!program)
    return 2;
  argc--;
  argv++;
#else
  const TcsProgram *program = &tcs_program;
#endif
  count = argc;
  words = argv;
  TcsHeap *heap = tcs_heap_new(program, NULL);
  if (!heap) {
    fprintf(stderr, "out of memory\n");
    return 2;
  }
  if (!tcs_start(heap) || !tcs_main(heap)) {
    const TcsStop *stop = tcs_stopped(heap);
    fprintf(stderr, "stopped: %s\n  at %s:%d %s\n", stop->text,
            stop->callers[0].at.path, (int)stop->callers[0].at.line,
            stop->callers[0].function);
    return 3;
  }
#ifdef HOST_VM
  // The inspector of lider asks for these in every frame. grow.sh counts what
  // it costs.
  tcs_look(heap, "", 0, INT32_MAX, ignore, NULL);
#endif
  tcs_heap_free(heap);
#ifdef HOST_VM
  tcs_vm_unload(program);
#endif
  return code;
}
