// Startup preparation for the Android player.
//
// Game data (shader cache, sounds, images, etc.) is stored in the APK assets
// under the same relative paths as in dev. The runtime reads files with fopen
// and stat (hot reload also uses the mtime), so it cannot read assets as files.
// At startup, copy the assets to data/ in internal storage and make that the
// cwd.
//
// The files to copy are listed in lub-files.txt in the assets.
// Line 1 is a marker for the APK contents (a hash added by the build), and the
// following lines are relative file paths. After copying, the marker is written
// to lub-files.txt in data/, and if the marker is the same, the next startup
// does not copy. This is a different location from save/<name>/
// (SDL_GetPrefPath, directly under internal storage), so copying again does not
// erase saves.
#include "android.h"
#include "log.h"
#include <SDL3/SDL.h>
#include <errno.h>
#include <string.h>
#include <sys/stat.h>
#include <sys/system_properties.h>
#include <unistd.h>

#define MANIFEST "lub-files.txt"
#define ARGS_PROPERTY "debug.lub.args"
#define SPACES " \t\r\n"

static bool make_parents(char *path) {
  for (char *p = path + 1; *p; ++p) {
    if (*p != '/')
      continue;
    *p = '\0';
    bool ok = mkdir(path, 0755) == 0 || errno == EEXIST;
    *p = '/';
    if (!ok) {
      log_error("android: mkdir %s failed: %s", path, strerror(errno));
      return false;
    }
  }
  return true;
}

static bool write_file(char *path, const void *data, size_t size) {
  if (!make_parents(path))
    return false;
  if (!SDL_SaveFile(path, data, size)) {
    log_error("android: writing %s failed: %s", path, SDL_GetError());
    return false;
  }
  return true;
}

// Relative paths must point only inside the assets (.. and absolute paths are
// not copied).
static bool path_ok(const char *path) {
  if (!*path || *path == '/')
    return false;
  for (const char *s = path; *s;) {
    const char *end = strchr(s, '/');
    size_t len = end ? (size_t)(end - s) : strlen(s);
    if (len == 0 || (len == 1 && s[0] == '.') ||
        (len == 2 && s[0] == '.' && s[1] == '.'))
      return false;
    if (!end)
      break;
    s = end + 1;
  }
  return true;
}

static bool copy_assets(const char *dir, char *manifest, size_t size) {
  char *lines = SDL_strndup(manifest, size);
  if (!lines)
    return false;
  bool ok = true;
  int count = 0;
  char *save = NULL;
  // Line 1 is the marker, so skip it
  SDL_strtok_r(lines, "\r\n", &save);
  for (char *line = SDL_strtok_r(NULL, "\r\n", &save); line && ok;
       line = SDL_strtok_r(NULL, "\r\n", &save)) {
    if (!path_ok(line)) {
      log_error("android: bad path in %s: %s", MANIFEST, line);
      ok = false;
      break;
    }
    size_t len = 0;
    // A relative path is looked up directly under internal storage first, then
    // read from the assets (SDL_IOFromFile in SDL's Android code). Only save
    // files are directly under it, and none of them has the same name as game
    // data.
    void *bytes = SDL_LoadFile(line, &len);
    if (!bytes) {
      log_error("android: reading asset %s failed: %s", line, SDL_GetError());
      ok = false;
      break;
    }
    char *path = NULL;
    SDL_asprintf(&path, "%s/%s", dir, line);
    ok = path && write_file(path, bytes, len);
    SDL_free(path);
    SDL_free(bytes);
    ++count;
  }
  SDL_free(lines);
  if (ok) {
    char *path = NULL;
    SDL_asprintf(&path, "%s/%s", dir, MANIFEST);
    ok = path && write_file(path, manifest, size);
    SDL_free(path);
    SDL_Log("android: copied %d files to %s", count, dir);
  }
  return ok;
}

static bool same_stamp(const char *a, size_t a_len, const char *b,
                       size_t b_len) {
  const char *a_end = memchr(a, '\n', a_len);
  const char *b_end = memchr(b, '\n', b_len);
  size_t n = a_end ? (size_t)(a_end - a) : a_len;
  size_t m = b_end ? (size_t)(b_end - b) : b_len;
  return n > 0 && n == m && memcmp(a, b, n) == 0;
}

// A property that begins with debug. can be written through adb, and by no app.
// The extras of the intent that starts the app could come from any app on the
// device, and an option can name a file that lub writes.
char **android_args(int *argc, char **argv) {
  static char text[PROP_VALUE_MAX];
  if (__system_property_get(ARGS_PROPERTY, text) <= 0)
    return argv;
  // The property stays set until the device restarts, so whoever forgot it
  // reads here why the game runs differently
  SDL_Log("android: options from " ARGS_PROPERTY ": %s", text);
  // A word and the space behind it take at least two characters. NULL ends argv
  size_t most = (size_t)*argc + sizeof(text) / 2 + 1;
  char **all = (char **)SDL_malloc(most * sizeof(*all));
  if (!all)
    return argv;
  int count = *argc;
  memcpy(all, argv, (size_t)count * sizeof(*all));
  char *save = NULL;
  for (char *word = SDL_strtok_r(text, SPACES, &save); word;
       word = SDL_strtok_r(NULL, SPACES, &save))
    all[count++] = word;
  all[count] = NULL;
  *argc = count;
  return all;
}

bool android_prepare(void) {
#ifdef LUB_HAS_OPENXR
  // When the Activity stops, the OpenXR session goes to STOPPING, and the
  // runtime needs a frame loop to handle it. If SDL blocks in event handling
  // while paused, the session cannot end, so keep the loop running without
  // blocking. On a phone SDL blocks, and the game stands still in the
  // background.
  SDL_SetHint(SDL_HINT_ANDROID_BLOCK_ON_PAUSE, "0");
#endif
  const char *internal = SDL_GetAndroidInternalStoragePath();
  if (!internal) {
    log_error("android: no internal storage: %s", SDL_GetError());
    return false;
  }
  char *dir = NULL;
  SDL_asprintf(&dir, "%s/data", internal);
  if (!dir)
    return false;
  bool ok = true;
  size_t size = 0;
  char *manifest = (char *)SDL_LoadFile(MANIFEST, &size);
  if (manifest) {
    char *copied_path = NULL;
    SDL_asprintf(&copied_path, "%s/%s", dir, MANIFEST);
    size_t copied_size = 0;
    char *copied =
        copied_path ? (char *)SDL_LoadFile(copied_path, &copied_size) : NULL;
    if (!copied || !same_stamp(manifest, size, copied, copied_size))
      ok = copy_assets(dir, manifest, size);
    SDL_free(copied);
    SDL_free(copied_path);
    SDL_free(manifest);
  } else {
    // An APK with no files to copy (a game without data)
    char *marker = NULL;
    SDL_asprintf(&marker, "%s/.keep", dir);
    ok = marker && make_parents(marker);
    SDL_free(marker);
  }
  if (ok && chdir(dir) != 0) {
    log_error("android: chdir %s failed: %s", dir, strerror(errno));
    ok = false;
  }
  SDL_free(dir);
  return ok;
}
