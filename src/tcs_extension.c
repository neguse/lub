// The tcs compiler as a native extension of the tcs VM player
// (include/lub/lub_vm_extension.h): the functions of lider/src/Tcs.ref.cs.
// The words of a request are given with Tcs.Arg, and Tcs.Call sends them as
// one request of src/tcs/Cli/Sessions.cs and returns its reply.
// The module and batch paths of an open request are paths of the game
// (src/files.h), and the compiler writes where they really are.
// lub registers it as a statically linked extension for lub edit (src/main.c),
// with lub_compiler linked.
#include "tcs_compiler.h"
#include "watchdog.h"
#include <SDL3/SDL.h>
#include <lub/lub_vm_extension.h>
#include <stdlib.h>
#ifndef __EMSCRIPTEN__
#include "tcs_worker.h"
#endif

static const LubVmExtensionApi *api;

// The words given since the last call. They are copies: a VM string can move
// or go before the call that uses it
static TcsWord *words;
static int nwords, words_cap;

static void forget_words(void) {
  for (int i = 0; i < nwords; i++)
    SDL_free((void *)words[i].data);
  nwords = 0;
}

static TvmStatus f_arg(TvmVm *vm, TvmSlot *args, TvmSlot *rets, void *user) {
  (void)rets;
  (void)user;
  size_t len = 0;
  const char *data = args[0].p ? api->string_data(args[0].p, &len) : "";
  char *copy = (char *)SDL_malloc(len + 1);
  if (nwords == words_cap) {
    int cap = words_cap ? words_cap * 2 : 64;
    TcsWord *grown =
        (TcsWord *)SDL_realloc(words, sizeof(TcsWord) * (size_t)cap);
    if (grown) {
      words = grown;
      words_cap = cap;
    }
  }
  if (!copy || nwords == words_cap) {
    SDL_free(copy);
    return api->host_fault(vm, "Tcs.Arg: out of memory");
  }
  SDL_memcpy(copy, data, len);
  copy[len] = '\0';
  words[nwords++] = (TcsWord){copy, len};
  return TVM_OK;
}

// Words 3 and 4 of an open request (open <name> <entry> <module> <batch> ...)
// become the paths of this machine where the game's paths are
static bool place_outputs(TvmVm *vm, const char **why) {
  if (nwords < 5 || SDL_strcmp(words[0].data, "open") != 0)
    return true;
  for (int i = 3; i <= 4; i++) {
    char real[1024];
    if (!api->real_path(vm, words[i].data, real, sizeof(real))) {
      *why = words[i].data;
      return false;
    }
    char *copy = SDL_strdup(real);
    if (!copy)
      return false;
    SDL_free((void *)words[i].data);
    words[i] = (TcsWord){copy, SDL_strlen(copy)};
  }
  return true;
}

static TvmStatus f_call(TvmVm *vm, TvmSlot *args, TvmSlot *rets, void *user) {
  (void)user;
  size_t len = 0;
  const char *why = NULL;
  if (!place_outputs(vm, &why)) {
    char message[1200];
    SDL_snprintf(message, sizeof(message),
                 "Tcs.Call: open: %s is not a path the game can write (one "
                 "relative to its project, or under a mount)",
                 why ? why : "a path");
    forget_words();
    return api->host_fault(vm, message);
  }
  // The game is not what runs meanwhile: a long compile is not a hook that
  // hangs (src/watchdog.h)
  watchdog_wait_begin();
#ifdef __EMSCRIPTEN__
  // The web has no threads: the main thread is the compiler's only caller
  char *reply = tcs_compiler_session(words, nwords, &len);
#else
  char *reply = tcs_session_call(words, nwords, &len);
#endif
  watchdog_wait_end();
  forget_words();
  *(void **)args[0].p = api->string_new(vm, reply ? reply : "", len);
  rets[0].i = reply != NULL;
  free(reply);
  return TVM_OK;
}

bool lub_vm_extension_tcs(const LubVmExtensionApi *a, TvmVm *vm) {
  if (a->version != LUB_VM_EXTENSION_VERSION)
    return false;
  api = a;
  return a->host(vm, "tcs.arg", "s", "", f_arg, NULL) &&
         a->host(vm, "tcs.call", "&s", "b", f_call, NULL);
}
