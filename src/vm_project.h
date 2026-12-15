#pragma once
// How inputs are collected when running from a .csproj (src/vm_player.c) and
// when checking one (lub check).
// lub does not evaluate the csproj as MSBuild.
// It reads only the basename (entry class) and the ProjectReferences with the
// attribute Lub="Source".
// Inputs are all *.cs under the csproj directory and the referenced
// directories, plus the cs-lib implementation.
// *.ref.cs are not compiled; they are given to tcs as references (type-only
// declarations).
#include <SDL3/SDL.h>
#include <stdbool.h>

#define VM_PROJECT_MAX_DIRS 32

typedef struct VmProject {
  char entry[256]; // entry class (basename of the csproj)
  // <dir>/.lub/<Entry>.tcsb (written by tcs), or the place of the build in
  // the state directory (src/state_dir.h)
  char out_tcsb[640];
  char stub[960];   // cs-lib/lub_stub.cs ("" if none)
  char cs_lib[900]; // cs-lib ("" if none)
  char dirs[VM_PROJECT_MAX_DIRS]
           [512]; // Directories to search for sources (entry first)
  int ndirs;
  // Record the statements of the game source (an app opened with App.Use;
  // the opener observes it)
  bool trace;
  char *list_text; // The inputs of the last scan (newline-terminated lines)
  // The *.ref.cs of the first scan (newline-terminated lines). A later change
  // is logged once and takes effect at the next start
  char *refs_text;
  bool refs_stale;
  // Native extensions next to *.ref.cs (include/lub/lub_vm_extension.h).
  // Searched on the first scan
  char extensions[VM_PROJECT_MAX_DIRS][640];
  int nextensions;
} VmProject;

// Reads the csproj and follows the references.
// If a marked referenced csproj is missing, logs and returns false.
bool vm_project_open(VmProject *proj, const char *csproj);
// Rescans the directories into list_text, and returns whether the list
// changed.
bool vm_project_scan(VmProject *proj);
void vm_project_close(VmProject *proj);

// `lub check <csproj>`: passes the same inputs and references as a build to
// tcs check and waits until it finishes. Writes nothing to the project. true
// if there are no diagnostics.
bool vm_project_check(const char *csproj);

// List of .cs files in the csproj directory dir (paths relative to dir,
// '/'-separated, ascending). Following the implicit glob (**/*.cs) of SDK-style
// csproj, subdirectories are also walked. bin / obj and directories whose names
// start with '.' (including .lub) are not walked. Writes the count to *count.
// Free with tcs_free_sources.
char **tcs_glob_sources(const char *dir, int *count);
void tcs_free_sources(char **sources, int count);

// Resolves the cs-lib directory and writes it to out.
// The priority is the LUB_CS_LIB environment variable (no fallback if set),
// cs-lib in cwd, then cs-lib one level above the executable. false if not
// found.
bool tcs_resolve_cs_lib(char *out, size_t outsz);
