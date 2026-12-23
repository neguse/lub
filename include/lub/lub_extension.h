#pragma once
// C or C++ for a game: the `partial` methods of X.ref.cs, a file of the game
// that only declares them. The C goes into a library beside it, X.so, X.dylib
// or X.dll (or with lib in front), which lub loads, or it is linked into the
// game that `tcs c` makes, or into lub. One source is good for all of it:
//
//   #include <lub/lub_extension.h>
//   LUB_NATIVE(Ext_Add) { // static partial class Ext { ... int Add(int, int)
//     *(int32_t *)into = *(int32_t *)arguments[0] + *(int32_t *)arguments[1];
//   }
//   LUB_EXTENSION(Ext, LUB_FUNCTION(Ext_Add))
//
// tcs.h says how values lie in memory and what such a function may do. A
// library can not link to the program that loads it on every OS, so
// LUB_EXTENSION puts the functions of tcs.h into the library, and they go to
// lub through a table that lub hands over. Define LUB_EXTENSION_LINKED for C
// that is linked in: there the functions are already. `Ext_externals` and
// `Ext_externals_count` are then the table for a player (lub_player.h), and a
// game of `tcs c` calls the functions by their names.
//
// In C++, tcs_stop leaves without running a destructor, and no exception may
// come out of the function.
#include "tcs.h"
#include <stdarg.h>
#include <stdio.h>

#ifdef __cplusplus
extern "C" {
#endif

// Where a path of the game is on this machine (relative to its project, or
// under a mount), as an absolute path. False for one that the game can not
// name and for one that is in no file, as cs-lib in lub.
bool lub_real_path(TcsHeap *heap, const char *path, char *out, size_t size);

#define LUB_EXTENSION_VERSION 3u
#define LUB_EXTENSION_SYMBOL "lub_extension"

typedef struct LubExtensionApi {
  uint32_t version;
  TcsString *(*string)(TcsHeap *heap, const char *bytes, int32_t count);
  TcsList *(*list)(TcsHeap *heap, const TcsType *type, int32_t count);
  void *(*object)(TcsHeap *heap, const TcsType *type);
  void (*stored)(TcsHeap *heap, void *object_or_list);
  bool (*call_func)(TcsHeap *heap, TcsFunc *func, void *into,
                    void *const *arguments);
  void (*stop)(TcsHeap *heap, const char *format, ...);
  bool (*real_path)(TcsHeap *heap, const char *path, char *out, size_t size);
} LubExtensionApi;

// What a library exports under LUB_EXTENSION_SYMBOL. NULL when it was made for
// another version.
typedef const TcsExternal *(*LubExtensionOpen)(const LubExtensionApi *api,
                                               int32_t *count);

// The macros are for a file of the game, which the `extern "C"` around this
// header does not reach. What they make is looked for by its name in C.
#ifdef __cplusplus
#define LUB_EXTERN_C extern "C"
#else
#define LUB_EXTERN_C extern
#endif

#define LUB_NATIVE(name)                                                       \
  LUB_EXTERN_C void name(TcsHeap *heap, void *into, void *const *arguments,    \
                         const TcsSignature *types);                           \
  void name(TcsHeap *heap, void *into, void *const *arguments,                 \
            const TcsSignature *types)
#define LUB_FUNCTION(name) {#name, name}

// Declares what LUB_EXTENSION(name, ...) makes when it is linked in.
#define LUB_EXTERNALS(name)                                                    \
  LUB_EXTERN_C const TcsExternal name##_externals[];                           \
  LUB_EXTERN_C const int32_t name##_externals_count

#if defined(LUB_EXTENSION_LINKED)
#define LUB_EXTENSION(name, ...)                                               \
  LUB_EXTERNALS(name);                                                         \
  const TcsExternal name##_externals[] = {__VA_ARGS__};                        \
  const int32_t name##_externals_count =                                       \
      (int32_t)(sizeof name##_externals / sizeof name##_externals[0]);

#else
#if defined(_WIN32)
#define LUB_EXTENSION_EXPORT __declspec(dllexport)
#define LUB_EXTENSION_OWN
#else
#define LUB_EXTENSION_EXPORT __attribute__((visibility("default")))
#define LUB_EXTENSION_OWN __attribute__((visibility("hidden")))
#endif

#define LUB_EXTENSION(name, ...)                                               \
  static const LubExtensionApi *lub_api_;                                      \
  LUB_EXTENSION_OWN TcsString *tcs_string(TcsHeap *heap, const char *bytes,    \
                                          int32_t count) {                     \
    return lub_api_->string(heap, bytes, count);                               \
  }                                                                            \
  LUB_EXTENSION_OWN TcsString *tcs_string_z(TcsHeap *heap, const char *text) { \
    int32_t count = 0;                                                         \
    while (text[count])                                                        \
      count++;                                                                 \
    return lub_api_->string(heap, text, count);                                \
  }                                                                            \
  LUB_EXTENSION_OWN TcsList *tcs_list(TcsHeap *heap, const TcsType *type,      \
                                      int32_t count) {                         \
    return lub_api_->list(heap, type, count);                                  \
  }                                                                            \
  LUB_EXTENSION_OWN void *tcs_object(TcsHeap *heap, const TcsType *type) {     \
    return lub_api_->object(heap, type);                                       \
  }                                                                            \
  LUB_EXTENSION_OWN void tcs_stored(TcsHeap *heap, void *object_or_list) {     \
    lub_api_->stored(heap, object_or_list);                                    \
  }                                                                            \
  LUB_EXTENSION_OWN bool tcs_call_func(TcsHeap *heap, TcsFunc *func,           \
                                       void *into, void *const *arguments) {   \
    return lub_api_->call_func(heap, func, into, arguments);                   \
  }                                                                            \
  LUB_EXTENSION_OWN void tcs_stop(TcsHeap *heap, const char *format, ...) {    \
    char text[1024];                                                           \
    va_list values;                                                            \
    va_start(values, format);                                                  \
    vsnprintf(text, sizeof text, format, values);                              \
    va_end(values);                                                            \
    lub_api_->stop(heap, "%s", text);                                          \
    for (;;) {                                                                 \
    }                                                                          \
  }                                                                            \
  LUB_EXTENSION_OWN bool lub_real_path(TcsHeap *heap, const char *path,        \
                                       char *out, size_t size) {               \
    return lub_api_->real_path(heap, path, out, size);                         \
  }                                                                            \
  LUB_EXTERN_C LUB_EXTENSION_EXPORT const TcsExternal *lub_extension(          \
      const LubExtensionApi *api, int32_t *count);                             \
  LUB_EXTENSION_EXPORT const TcsExternal *lub_extension(                       \
      const LubExtensionApi *api, int32_t *count) {                            \
    static const TcsExternal externals[] = {__VA_ARGS__};                      \
    if (api->version != LUB_EXTENSION_VERSION)                                 \
      return NULL;                                                             \
    lub_api_ = api;                                                            \
    *count = (int32_t)(sizeof externals / sizeof externals[0]);                \
    return externals;                                                          \
  }
#endif

#ifdef __cplusplus
}
#endif
