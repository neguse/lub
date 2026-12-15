// The tcs compiler in this process (src/tcs_compiler.h).
// Includes tcs.c, which is src/tcs (Compiler, CBackend, VmBackend, Api, Cli)
// converted to C, and implements what it asks of the outside: files with the
// functions shared with the tcs CLI (src/tcs/Native/files_tcs.c), reading
// through lub's file layer, the shipped
// library from the header the build generates (cmake/TcsShipped.cmake), and
// the output of the program.
// The generated C uses GNU C statement expressions, so this file is built with
// GCC or Clang (clang-cl on Windows; see CMakeLists.txt).
#include "tcs.c"

// The files tcs reads come through lub's file layer (src/files.h), like the
// inputs of a build, so that `lub check` reads cs-lib/... from the pack
// embedded in lub. The definition in files_tcs.c is kept under another name.
#define tcs_host_tcsfiles_read tcs_host_tcsfiles_read_from_disk
#include "files_tcs.c"
#undef tcs_host_tcsfiles_read
#include "files.h"
#include "tcs_compiler.h"
#include "tcs_shipped.h"
#include <setjmp.h>

// The text without a UTF-8 byte order mark, as tcs_files_read gives it. NULL
// (the module's null) if it cannot be read
TcsString *tcs_host_tcsfiles_read(TcsString *path) {
  char *name = tcs_files_cstring(path);
  size_t len = 0;
  char *text = files_read(NULL, name, &len, NULL);
  free(name);
  if (text == NULL)
    return NULL;
  size_t skip = len >= 3 && memcmp(text, "\xEF\xBB\xBF", 3) == 0 ? 3 : 0;
  TcsString *s = tcs_files_string(text + skip, len - skip);
  files_free(text);
  return s;
}

// What the Out of the program wrote while a Sessions request ran (its reply).
// Outside one, Out goes to stdout as in the tcs CLI.
static char *reply;
static size_t reply_len, reply_cap;
static bool capturing;

// Where a fault returns to: the request that is running
static jmp_buf fault_return;
static const char *fault_kind;

TcsString *tcs_host_tcsfiles_shipped(TcsString *name) {
  for (size_t i = 0; i < sizeof tcs_shipped / sizeof tcs_shipped[0]; i++) {
    const TcsShipped *t = &tcs_shipped[i];
    if (strlen(t->name) == name->length &&
        memcmp(t->name, name->data, name->length) == 0)
      return tcs_files_string((const char *)t->data, t->length);
  }
  return NULL;
}

static void reply_add(const char *data, size_t len) {
  if (reply_len + len + 1 > reply_cap) {
    size_t cap = reply_cap ? reply_cap : 4096;
    while (cap < reply_len + len + 1)
      cap *= 2;
    char *grown = realloc(reply, cap);
    if (grown == NULL) {
      fputs("tcs: out of memory\n", stderr);
      abort();
    }
    reply = grown;
    reply_cap = cap;
  }
  memcpy(reply + reply_len, data, len);
  reply_len += len;
  reply[reply_len] = 0;
}

void tcs_host_cliprocess_out(TcsString *text) {
  if (capturing)
    reply_add((const char *)text->data, text->length);
  else
    fwrite(text->data, 1, text->length, stdout);
}

void tcs_host_cliprocess_err(TcsString *text) {
  fwrite(text->data, 1, text->length, stderr);
}

void tcs_host_cliprocess_flush(void) { fflush(stdout); }

// The runtime prints the kind to stderr before calling this. Jumping back to
// the request leaves the C# stack of the fault behind; tcs_lib_unwind then
// resets it before the next entry
static void on_fault(const char *kind) {
  fault_kind = kind;
  longjmp(fault_return, 1);
}

static void start(void) {
  static bool started;
  if (started)
    return;
  started = true;
  tcs_lib_on_fault(on_fault);
  tcs_lib_init();
}

static TcsString *word_string(const TcsWord *w) {
  return tcs_files_string(w->data, w->len);
}

char *tcs_compiler_session(const TcsWord *words, int nwords, size_t *len) {
  start();
  reply_len = 0;
  reply_add("", 0);
  capturing = true;
  if (setjmp(fault_return) == 0) {
    for (int i = 0; i < nwords; i++)
      tcs_entry_Tcs_Sessions_Arg(word_string(&words[i]));
    tcs_entry_Tcs_Sessions_Call();
  } else {
    tcs_lib_unwind();
    reply_len = 0;
    char line[160];
    snprintf(line, sizeof line, "faulted\nrevision 0\nerror tcs faulted: %s\n",
             fault_kind);
    reply_add(line, strlen(line));
  }
  capturing = false;
  char *out = tcs_files_alloc(reply_len + 1);
  memcpy(out, reply, reply_len + 1);
  *len = reply_len;
  return out;
}

int tcs_compiler_check(const TcsWord *args, int nargs) {
  start();
  int code = 1;
  if (setjmp(fault_return) == 0) {
    static const TcsWord check = {"check", 5};
    tcs_entry_Tcs_Cli_Arg(word_string(&check));
    for (int i = 0; i < nargs; i++)
      tcs_entry_Tcs_Cli_Arg(word_string(&args[i]));
    do
      code = tcs_entry_Tcs_Cli_Step();
    while (code < 0);
  } else {
    // Cli keeps the state of the check that faulted. lub runs one check per
    // process, so nothing runs after it
    tcs_lib_unwind();
    code = 1;
  }
  fflush(stdout);
  return code;
}
