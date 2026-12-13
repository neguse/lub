#include "backend_choice.h"
#include <SDL3/SDL.h>
#include <string.h>

#define DEVICE(d) (1u << (d))

// Each backend and the devices it can draw with.
static const struct {
  const char *name;
  unsigned devices;
} kBackends[] = {
    [BACKEND_D3D12] = {"d3d12", DEVICE(BACKEND_DEVICE_GPU) |
                                    DEVICE(BACKEND_DEVICE_WARP)},
    [BACKEND_VULKAN] = {"vulkan", DEVICE(BACKEND_DEVICE_GPU) |
                                      DEVICE(BACKEND_DEVICE_VK_ICD)},
    [BACKEND_METAL] = {"metal", DEVICE(BACKEND_DEVICE_GPU)},
    // Given an ICD, SDL_GPU draws through its Vulkan driver.
    [BACKEND_SDLGPU] = {"sdlgpu", DEVICE(BACKEND_DEVICE_GPU) |
                                      DEVICE(BACKEND_DEVICE_VK_ICD)},
    // The OpenXR runtime decides the GPU: the one the headset is on.
    [BACKEND_OPENXR] = {"openxr", DEVICE(BACKEND_DEVICE_GPU)},
    [BACKEND_WEBGPU] = {"webgpu", DEVICE(BACKEND_DEVICE_GPU)},
};

// The Vulkan ICDs that can be named, by the file names of their manifests.
// The file name stays the same across versions and distributions of an ICD
// (only an architecture suffix is added), and finding it needs no JSON parser,
// unlike the library the manifest points to.
static const struct {
  const char *name;
  const char *manifest;
} kIcds[] = {
    {"lavapipe", "lvp_icd*.json"},
    {"swiftshader", "vk_swiftshader_icd*.json"},
};

const char *backend_kind_name(BackendKind kind) { return kBackends[kind].name; }

// What a backend takes after the colon, for errors.
static const char *takes(BackendKind kind) {
  unsigned devices = kBackends[kind].devices;
  if (devices & DEVICE(BACKEND_DEVICE_WARP))
    return "warp";
  if (devices & DEVICE(BACKEND_DEVICE_VK_ICD))
    return "lavapipe, swiftshader or the path of a Vulkan ICD manifest "
           "(.json)";
  return "no device";
}

#ifndef _WIN32
// Appends item to a ':'-separated list (the form of the loader's variables).
// false if it does not fit.
static bool list_add(char *list, size_t cap, const char *item) {
  size_t n = strlen(list), m = strlen(item);
  if (n + (n ? 1 : 0) + m + 1 > cap)
    return false;
  if (n)
    list[n++] = ':';
  memcpy(list + n, item, m + 1);
  return true;
}

static const char *env_or(const char *name, const char *fallback) {
  const char *v = SDL_getenv_unsafe(name);
  return v && *v ? v : fallback;
}

// The directories the Vulkan loader of Linux and macOS reads ICD manifests
// from, in its order, as a ':'-separated list.
static void icd_dirs(char *out, size_t cap) {
  const char *home = env_or("HOME", NULL);
  char config_home[512] = "", data_home[512] = "", bases[4096];
  if (home) {
    SDL_snprintf(config_home, sizeof(config_home), "%s/.config", home);
    SDL_snprintf(data_home, sizeof(data_home), "%s/.local/share", home);
  }
  SDL_snprintf(bases, sizeof(bases), "%s:%s:/etc:%s:%s",
               env_or("XDG_CONFIG_HOME", config_home),
               env_or("XDG_CONFIG_DIRS", "/etc/xdg"),
               env_or("XDG_DATA_HOME", data_home),
               env_or("XDG_DATA_DIRS", "/usr/local/share:/usr/share"));
  out[0] = '\0';
  for (char *base = bases, *next; base; base = next) {
    next = strchr(base, ':');
    if (next)
      *next++ = '\0';
    if (!*base)
      continue;
    char dir[1024];
    SDL_snprintf(dir, sizeof(dir), "%s/vulkan/icd.d", base);
    list_add(out, cap, dir);
  }
}

static int compare_names(const void *a, const void *b) {
  return strcmp(*(char *const *)a, *(char *const *)b);
}
#endif

// Every manifest of the named ICD, in the order the loader reads them.
static bool find_icd(int icd, BackendChoice *out, char *error, size_t cap) {
#ifdef _WIN32
  SDL_snprintf(error, cap,
               "Vulkan ICD '%s' not found (the Windows loader finds ICDs in "
               "the registry; give the path of the manifest .json)",
               kIcds[icd].name);
  return false;
#else
  char dirs[4096], rest[4096];
  icd_dirs(dirs, sizeof(dirs));
  SDL_strlcpy(rest, dirs, sizeof(rest));
  for (char *dir = rest, *next; dir; dir = next) {
    next = strchr(dir, ':');
    if (next)
      *next++ = '\0';
    int count = 0;
    char **found = SDL_GlobDirectory(dir, kIcds[icd].manifest, 0, &count);
    if (!found)
      continue;
    SDL_qsort(found, (size_t)count, sizeof(*found), compare_names);
    for (int i = 0; i < count; ++i) {
      char path[1024];
      SDL_snprintf(path, sizeof(path), "%s/%s", dir, found[i]);
      if (!list_add(out->vk_driver_files, sizeof(out->vk_driver_files), path)) {
        SDL_free(found);
        SDL_snprintf(error, cap, "Vulkan ICD '%s' has too many manifests",
                     kIcds[icd].name);
        return false;
      }
    }
    SDL_free(found);
  }
  if (out->vk_driver_files[0])
    return true;
  SDL_snprintf(error, cap, "Vulkan ICD '%s' not found (no %s in %s)",
               kIcds[icd].name, kIcds[icd].manifest, dirs);
  return false;
#endif
}

static bool use_manifest(const char *path, BackendChoice *out, char *error,
                         size_t cap) {
  SDL_PathInfo info;
  if (!SDL_GetPathInfo(path, &info) || info.type != SDL_PATHTYPE_FILE) {
    SDL_snprintf(error, cap, "Vulkan ICD manifest '%s' not found", path);
    return false;
  }
  SDL_strlcpy(out->vk_driver_files, path, sizeof(out->vk_driver_files));
  return true;
}

bool backend_choice_parse(LubStr value, BackendChoice *out, char *error,
                          size_t cap) {
  memset(out, 0, sizeof(*out));
  const char *s = value.ptr ? value.ptr : "";
  size_t len = value.len > 0 ? (size_t)value.len : 0;
  const char *colon = (const char *)memchr(s, ':', len);
  size_t name_len = colon ? (size_t)(colon - s) : len;
  int kind = -1;
  for (int i = 0; i < (int)SDL_arraysize(kBackends); ++i) {
    if (strlen(kBackends[i].name) == name_len &&
        memcmp(kBackends[i].name, s, name_len) == 0)
      kind = i;
  }
  if (kind < 0) {
    SDL_snprintf(error, cap,
                 "unknown backend '%.*s' (expected d3d12, vulkan, metal, "
                 "sdlgpu, openxr or webgpu)",
                 (int)name_len, s);
    return false;
  }
  out->kind = (BackendKind)kind;
  if (!colon)
    return true;

  const char *name = kBackends[kind].name;
  char device[1024];
  size_t device_len = len - name_len - 1;
  if (device_len == 0 || device_len >= sizeof(device)) {
    SDL_snprintf(error, cap, "the device after '%s:' is %s", name,
                 device_len == 0 ? "empty" : "too long");
    return false;
  }
  memcpy(device, colon + 1, device_len);
  device[device_len] = '\0';

  int icd = -1;
  for (int i = 0; i < (int)SDL_arraysize(kIcds); ++i) {
    if (strcmp(device, kIcds[i].name) == 0)
      icd = i;
  }
  bool manifest =
      device_len > 5 && SDL_strcasecmp(device + device_len - 5, ".json") == 0;
  bool known = true;
  if (strcmp(device, "warp") == 0)
    out->device = BACKEND_DEVICE_WARP;
  else if (icd >= 0 || manifest)
    out->device = BACKEND_DEVICE_VK_ICD;
  else
    known = false;
  unsigned fits = kBackends[kind].devices;
  // A backend that takes no device has no unknown devices, only ones that do
  // not fit it
  if (!known && fits != DEVICE(BACKEND_DEVICE_GPU)) {
    SDL_snprintf(error, cap,
                 "unknown device '%s' for backend '%s' (%s takes %s)", device,
                 name, name, takes(out->kind));
    return false;
  }
  if (!known || (fits & DEVICE(out->device)) == 0) {
    SDL_snprintf(error, cap,
                 "device '%s' does not fit backend '%s' (%s takes %s)", device,
                 name, name, takes(out->kind));
    return false;
  }
  if (out->device != BACKEND_DEVICE_VK_ICD)
    return true;
  return icd >= 0 ? find_icd(icd, out, error, cap)
                  : use_manifest(device, out, error, cap);
}

bool backend_choice_equal(const BackendChoice *a, const BackendChoice *b) {
  return a->kind == b->kind && a->device == b->device &&
         strcmp(a->vk_driver_files, b->vk_driver_files) == 0;
}

void backend_choice_set_vk_drivers(const BackendChoice *c) {
  static const struct {
    const char *name;
    // With an ICD chosen: true = set to its manifests, false = unset.
    bool list;
  } kVars[] = {
      {"VK_DRIVER_FILES", true},
      // The name older loaders read
      {"VK_ICD_FILENAMES", true},
      // Adds drivers on top of the list
      {"VK_ADD_DRIVER_FILES", false},
  };
  static char *outer[SDL_arraysize(kVars)];
  static bool saved;
  if (!saved) {
    for (size_t i = 0; i < SDL_arraysize(kVars); ++i) {
      const char *v = SDL_getenv_unsafe(kVars[i].name);
      outer[i] = v ? SDL_strdup(v) : NULL;
    }
    saved = true;
  }
  bool icd = c->device == BACKEND_DEVICE_VK_ICD;
  for (size_t i = 0; i < SDL_arraysize(kVars); ++i) {
    const char *want = !icd            ? outer[i]
                       : kVars[i].list ? c->vk_driver_files
                                       : NULL;
    if (want)
      SDL_setenv_unsafe(kVars[i].name, want, 1);
    else
      SDL_unsetenv_unsafe(kVars[i].name);
  }
}
