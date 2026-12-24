// basename / dirname for paths (small helpers missing from SDL's path API).
#pragma once
#include <stdbool.h>
#include <stddef.h>

// Whether path starts at a root of the machine: /..., C:/...
bool path_is_absolute(const char *path);

// Whether path has this ending, in small or in capital letters.
bool path_ends_with(const char *path, const char *end);

// Copy the basename without its extension to out and return it
// ("a/b/Game.csproj" → "Game").
const char *path_basename_noext(const char *path, char *out, size_t outsz);
// Copy the dirname to out ("a/b/x" → "a/b", "x" → ".", "/x" → "/",
// "C:/x" → "C:/").
void path_dirname(const char *path, char *out, size_t outsz);
// Write the path of name in the directory dir to out: "a" and "x" → "a/x", "/"
// and "x" → "/x", as "//x" is a server. "" is no directory: name as it is.
// False when it does not fit.
bool path_join(const char *dir, const char *name, char *out, size_t outsz);
// How to say the absolute path from the absolute directory dir: "a.cs",
// "../b/c.cs". The path itself where there is no way, as to another drive.
void path_relative(const char *dir, const char *path, char *out, size_t outsz);
