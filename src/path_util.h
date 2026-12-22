// basename / dirname for paths (small helpers missing from SDL's path API).
#pragma once
#include <stdbool.h>
#include <stddef.h>

// Whether path starts at a root of the machine: /..., C:/...
bool path_is_absolute(const char *path);

// Copy the basename without its extension to out and return it
// ("a/b/Game.csproj" → "Game").
const char *path_basename_noext(const char *path, char *out, size_t outsz);
// Copy the dirname to out ("a/b/x" → "a/b", "x" → ".").
void path_dirname(const char *path, char *out, size_t outsz);
