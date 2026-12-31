#pragma once
// A C# program as files: what its .csproj says, the sources that are there now,
// and those that an editor has and has not saved.
//
// lub does not evaluate a .csproj as MSBuild does. The program is every *.cs
// below the directory of the .csproj, and below those of the ProjectReferences
// that have Lub="Source", outside of bin, obj and directories that begin with
// a dot; the libraries are cs-lib (src/files.h) and the standard library, which
// lub carries. The name of the .csproj is that of the game's class.
#include "compiler.h"
#include <stdbool.h>
#include <stdint.h>

typedef struct Project Project;

// What a compiler has to know. It is good until the next question.
typedef struct ProjectChange {
  // The sources that say something else than when they were given last, and
  // those that are gone. The path of one is from the directory of the .csproj,
  // and cs-lib/... or tcs-system/... for one of the libraries, wherever those
  // are
  const SourceText *files;
  int32_t count;
  // What is wrong with the .csproj. The sources stay as they were then
  const BuildError *errors;
  int32_t error_count;
} ProjectChange;

// csproj is an absolute path. Nothing is read yet.
Project *project_new(const char *csproj);
void project_free(Project *project);

const char *project_path(const Project *project);
const char *project_name(const Project *project);

// Whether project_change may have something to say. It costs next to nothing
// while nobody writes files.
bool project_may_have_changed(Project *project);
// Looks at the files. With `all` it gives every source, for a compiler that
// has nothing yet.
ProjectChange project_change(Project *project, bool all);

// What an editor has for the file with this path from the directory of the
// .csproj. It stands in front of what the disk has, and does what it would do
// there: nothing for a file that is none of the program or one that lub
// carries. NULL: the disk counts again.
void project_edit(Project *project, const char *path, const char *text);

// The sources as they were given last. One without a text is gone.
const SourceText *project_sources(const Project *project, int32_t *count);
// Where the source with this number is on the disk. NULL for one that lub
// carries.
const char *project_file(const Project *project, int32_t number);
