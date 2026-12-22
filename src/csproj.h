#pragma once
// Reading a .csproj: the items lub reads (ProjectReference, Compile, LubMount)
// and their attributes. MSBuild properties ($(...)) are not expanded, and
// elements inside a comment are not read.
#include "files.h"
#include <stdbool.h>
#include <stddef.h>

// Called with an element's tag: from right after its name up to before '>'.
// false stops the reading.
typedef bool (*CsprojItemFn)(void *user, const char *tag, size_t len);

// Calls fn for each <element ...> in text, in order. false when fn stopped it.
bool csproj_items(const char *text, const char *element, CsprojItemFn fn,
                  void *user);

// Decodes the value of attribute name from tag (as CsprojItemFn gets it) and
// writes it to out. XML whitespace, including newlines, may appear before and
// after '='.
bool csproj_attr(const char *tag, size_t len, const char *name, char *out,
                 size_t outsz);

// What csproj declares: the name of the app (the file's name, lowercased:
// Lider.csproj is lider) and its mounts, one for each
// <LubMount Include="<prefix>" Kind="AppData|WorkDir" />. csproj is a path in
// source, or with source NULL a file of this machine. false with err when it
// cannot be read, or an item has no Include, or a Kind lub does not know.
bool csproj_mounts(const FileSource *source, const char *csproj,
                   FileProject *out, FileError *err);
