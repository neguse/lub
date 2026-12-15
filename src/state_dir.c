// The state directory of the run (src/state_dir.h).
#include "state_dir.h"
#include <SDL3/SDL.h>
#include <errno.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#elif !defined(__EMSCRIPTEN__)
#include <dirent.h>
#include <sys/stat.h>
#include <unistd.h>
#endif

static char g_dir[1024];
static bool g_open;
// g_dir is a fresh temporary directory, and state_dir_close removes it
static bool g_temporary;

static bool is_absolute(const char *p) {
  return p[0] == '/' || p[0] == '\\' || (p[0] && p[1] == ':');
}

#ifdef _WIN32
static bool to_wide(const char *in, wchar_t *out, int cap) {
  return MultiByteToWideChar(CP_UTF8, 0, in, -1, out, cap) > 0;
}

// Creates a directory of its own under the user's temporary directory
static bool make_temporary(char *out, size_t cap) {
  wchar_t base[MAX_PATH + 1];
  DWORD n = GetTempPathW(MAX_PATH + 1, base);
  if (n == 0 || n > MAX_PATH)
    return false;
  for (unsigned i = 0; i < 100; i++) {
    wchar_t path[MAX_PATH + 64];
    _snwprintf(path, sizeof path / sizeof *path, L"%slub-%lu-%lu", base,
               (unsigned long)GetCurrentProcessId(),
               (unsigned long)(GetTickCount() + i));
    path[sizeof path / sizeof *path - 1] = L'\0';
    if (CreateDirectoryW(path, NULL))
      return WideCharToMultiByte(CP_UTF8, 0, path, -1, out, (int)cap, NULL,
                                 NULL) > 0;
    if (GetLastError() != ERROR_ALREADY_EXISTS)
      return false;
  }
  return false;
}

// Removes dir and everything in it. A link (junction or symbolic link) is
// removed itself, and what it points to is left alone.
static void remove_tree(const wchar_t *dir) {
  wchar_t pattern[2048];
  _snwprintf(pattern, sizeof pattern / sizeof *pattern, L"%s\\*", dir);
  pattern[sizeof pattern / sizeof *pattern - 1] = L'\0';
  WIN32_FIND_DATAW found;
  HANDLE h = FindFirstFileW(pattern, &found);
  if (h != INVALID_HANDLE_VALUE) {
    do {
      if (!wcscmp(found.cFileName, L".") || !wcscmp(found.cFileName, L".."))
        continue;
      wchar_t path[2048];
      _snwprintf(path, sizeof path / sizeof *path, L"%s\\%s", dir,
                 found.cFileName);
      path[sizeof path / sizeof *path - 1] = L'\0';
      DWORD attrs = found.dwFileAttributes;
      if ((attrs & FILE_ATTRIBUTE_DIRECTORY) &&
          !(attrs & FILE_ATTRIBUTE_REPARSE_POINT))
        remove_tree(path);
      else if (attrs & FILE_ATTRIBUTE_DIRECTORY)
        RemoveDirectoryW(path);
      else {
        SetFileAttributesW(path, FILE_ATTRIBUTE_NORMAL);
        DeleteFileW(path);
      }
    } while (FindNextFileW(h, &found));
    FindClose(h);
  }
  RemoveDirectoryW(dir);
}
#elif !defined(__EMSCRIPTEN__)
// Creates a directory that only this user can read under $TMPDIR (or /tmp)
static bool make_temporary(char *out, size_t cap) {
  const char *tmp = getenv("TMPDIR");
  if (!tmp || !*tmp)
    tmp = "/tmp";
  size_t len = strlen(tmp);
  while (len > 1 && tmp[len - 1] == '/')
    len--;
  int n = snprintf(out, cap, "%.*s/lub-XXXXXX", (int)len, tmp);
  return n > 0 && (size_t)n < cap && mkdtemp(out) != NULL;
}

// Removes dir and everything in it. A symbolic link is removed itself, and
// what it points to is left alone.
static void remove_tree(const char *dir) {
  DIR *d = opendir(dir);
  for (struct dirent *e; d && (e = readdir(d)) != NULL;) {
    if (!strcmp(e->d_name, ".") || !strcmp(e->d_name, ".."))
      continue;
    char path[1024];
    int n = snprintf(path, sizeof path, "%s/%s", dir, e->d_name);
    if (n <= 0 || (size_t)n >= sizeof path)
      continue;
    struct stat st;
    if (lstat(path, &st) == 0 && S_ISDIR(st.st_mode))
      remove_tree(path);
    else
      unlink(path);
  }
  if (d)
    closedir(d);
  rmdir(dir);
}
#endif

bool state_dir_open(const char *dir) {
  g_open = g_temporary = false;
  if (!dir) {
#ifdef __EMSCRIPTEN__
    SDL_Log("lub: the web player has no temporary directory");
    return false;
#else
    if (!make_temporary(g_dir, sizeof g_dir)) {
      SDL_Log("lub: cannot create a temporary state directory: %s",
              strerror(errno));
      return false;
    }
    g_temporary = true;
#endif
  } else {
    // Absolute, so that it means the same to the programs lub starts and
    // after the player changes its working directory
    char *cwd = is_absolute(dir) ? NULL : SDL_GetCurrentDirectory();
    int n = SDL_snprintf(g_dir, sizeof g_dir, "%s%s", cwd ? cwd : "", dir);
    SDL_free(cwd);
    if (n <= 0 || (size_t)n >= sizeof g_dir) {
      SDL_Log("lub: --state-dir %s: the path is too long", dir);
      return false;
    }
    if (!SDL_CreateDirectory(g_dir)) {
      SDL_Log("lub: --state-dir %s: %s", dir, SDL_GetError());
      return false;
    }
  }
  size_t len = strlen(g_dir);
  while (len > 1 && (g_dir[len - 1] == '/' || g_dir[len - 1] == '\\'))
    g_dir[--len] = '\0';
  g_open = true;
  return true;
}

const char *state_dir(void) { return g_open ? g_dir : NULL; }

bool state_dir_sub(const char *sub, char *out, size_t cap) {
  int n = SDL_snprintf(out, cap, "%s/%s", g_dir, sub);
  if (!g_open || n <= 0 || (size_t)n >= cap) {
    SDL_Log("lub: the state directory has no room for %s", sub);
    return false;
  }
  if (!SDL_CreateDirectory(out)) {
    SDL_Log("lub: cannot create %s: %s", out, SDL_GetError());
    return false;
  }
  return true;
}

void state_dir_close(void) {
  bool temporary = g_open && g_temporary;
  g_open = g_temporary = false;
  if (!temporary)
    return;
#ifdef _WIN32
  wchar_t wide[1024];
  if (to_wide(g_dir, wide, (int)(sizeof wide / sizeof *wide)))
    remove_tree(wide);
#elif !defined(__EMSCRIPTEN__)
  remove_tree(g_dir);
#endif
}
