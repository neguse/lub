#pragma once
// The C functions that a program under the VM can call: those of the engine, of
// the extensions that are linked in, and of the libraries that lie beside the
// *.ref.cs of a project (include/lub/lub_extension.h).
#include "tcs-runtime/tcs.h"
#include <stdbool.h>

typedef struct Externals {
  TcsExternal *items;
  int32_t count;
  const struct Library **libraries; // those beside a X.ref.cs
  int32_t library_count;
} Externals;

// For every program from now on: the functions of an extension that is linked
// in.
void extension_link(const TcsExternal *items, int32_t count);
// The same for a library, which stays loaded until lub ends. false after a line
// that says why.
bool extension_link_library(const char *path);
// The same for the library beside a X.ref.cs, when there is one.
void extension_link_beside(const char *reference);

// The engine and what is linked in. {0} is an empty table before it.
void externals_begin(Externals *externals);
// The library beside a X.ref.cs, when there is one. One that was built again
// since it was loaded is loaded anew.
void externals_add_beside(Externals *externals, const char *reference);
// Whether there is another library beside a X.ref.cs than the one that was
// added.
bool externals_is_old(const Externals *externals, const char *reference);
void externals_free(Externals *externals);
