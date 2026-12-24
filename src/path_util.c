#include "path_util.h"
#include <SDL3/SDL.h>
#include <string.h>

bool path_is_absolute(const char *p) {
  return p[0] == '/' || p[0] == '\\' || (p[0] && p[1] == ':');
}

const char *path_basename_noext(const char *path, char *out, size_t outsz) {
  if (!path || !out || outsz == 0)
    return out;
  const char *slash = strrchr(path, '/');
  const char *bs = strrchr(path, '\\');
  const char *base = path;
  if (slash && slash >= base)
    base = slash + 1;
  if (bs && bs >= base)
    base = bs + 1;
  SDL_snprintf(out, outsz, "%s", base);
  char *dot = strrchr(out, '.');
  if (dot)
    *dot = '\0';
  return out;
}

void path_dirname(const char *path, char *out, size_t outsz) {
  if (!path || !out || outsz == 0)
    return;
  const char *slash = strrchr(path, '/');
  const char *bs = strrchr(path, '\\');
  const char *cut = slash;
  if (bs && (!cut || bs > cut))
    cut = bs;
  if (!cut) {
    SDL_snprintf(out, outsz, ".");
    return;
  }
  size_t n = (size_t)(cut - path);
  // A root is none without its last separator: "/", "//", "C:/"
  if (n == 0 || (n == 1 && cut[-1] == *cut) || (n == 2 && path[1] == ':'))
    n++;
  if (n >= outsz)
    n = outsz - 1;
  memcpy(out, path, n);
  out[n] = '\0';
}

bool path_join(const char *dir, const char *name, char *out, size_t outsz) {
  size_t size = strlen(dir);
  bool is_open = size > 0 && dir[size - 1] != '/';
  return SDL_snprintf(out, outsz, "%s%s%s", dir, is_open ? "/" : "", name) <
         (int)outsz;
}

void path_relative(const char *dir, const char *path, char *out, size_t outsz) {
  // What both begin with, up to the end of a name
  size_t same = 0;
  for (size_t i = 0;; i++) {
    bool dir_ends = !dir[i] || dir[i] == '/',
         path_ends = !path[i] || path[i] == '/';
    if (dir_ends && path_ends)
      same = i;
    if (!dir[i] || dir[i] != path[i])
      break;
  }
  SDL_strlcpy(out, "", outsz);
  if (same == 0 && dir[0] != '/') {
    SDL_strlcpy(out, path, outsz);
    return;
  }
  for (const char *c = dir + same; *c; c++)
    if (*c == '/' && c[1])
      SDL_strlcat(out, "../", outsz);
  SDL_strlcat(out, path[same] == '/' ? path + same + 1 : path + same, outsz);
}

bool path_ends_with(const char *path, const char *end) {
  size_t size = strlen(path), of = strlen(end);
  return size >= of && SDL_strcasecmp(path + size - of, end) == 0;
}
