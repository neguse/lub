#pragma once
// A project that is built once, as its files are now: for `lub check` and
// `lub export`.
#include "compiler.h"
#include "project.h"

typedef struct BuiltOnce {
  Project *project;
  Compiler *compiler;
  // The module (.tcsb). NULL when there are errors
  const uint8_t *bytes;
  size_t size;
} BuiltOnce;

// csproj is a word of the command line. Errors go to the log, with the paths as
// they are seen from the directory that lub was started in.
BuiltOnce build_once(const char *csproj);
void built_once_free(BuiltOnce *built);
