// The graphics backend and the device it draws with.
// --backend (LubHostOpts.backend) and ConfigOpts.Backend both take it as
// "<backend>[:<device>]", and it is parsed once where it enters lub, so that a
// device that is missing or does not fit the backend stops lub at startup
// instead of drawing with another device.
#pragma once
#include "lub/lub_api.h"
#include <stdbool.h>
#include <stddef.h>

#ifdef __cplusplus
extern "C" {
#endif

typedef enum {
  BACKEND_D3D12,
  BACKEND_VULKAN,
  BACKEND_METAL,
  BACKEND_SDLGPU,
  BACKEND_OPENXR,
  BACKEND_WEBGPU,
} BackendKind;

typedef enum {
  // The machine's GPU, as the backend picks it.
  BACKEND_DEVICE_GPU,
  // The CPU rasterizer of D3D12.
  BACKEND_DEVICE_WARP,
  // One Vulkan ICD (driver), given by its manifest.
  BACKEND_DEVICE_VK_ICD,
} BackendDevice;

typedef struct BackendChoice {
  BackendKind kind;
  BackendDevice device;
  // BACKEND_DEVICE_VK_ICD: the ICD's manifest files as the list the Vulkan
  // loader reads from VK_DRIVER_FILES.
  // A name can match one manifest per CPU architecture, and the loader loads
  // the one that fits the process.
  char vk_driver_files[2048];
} BackendChoice;

const char *backend_kind_name(BackendKind kind);

// false with the reason in error (cap bytes) if the backend is unknown, or the
// device is unknown, does not fit the backend, or is not found.
bool backend_choice_parse(LubStr value, BackendChoice *out, char *error,
                          size_t cap);

bool backend_choice_equal(const BackendChoice *a, const BackendChoice *b);

// Makes the Vulkan loader of this process load the drivers the choice names:
// its ICD alone, or for any other device the ones the environment named when
// lub started.
// The loader reads its driver list each time a Vulkan instance is created, and
// SDL creates one when it makes a Vulkan window, so call this before either,
// each time the choice may have changed.
void backend_choice_set_vk_drivers(const BackendChoice *c);

#ifdef __cplusplus
}
#endif
