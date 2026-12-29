// A Vulkan layer that does to the window of lub what a phone does, for the
// tests of how the vulkan backend goes on (tests/lub-test/Tests/Surface.cs).
// The Vulkan loader loads it when VK_INSTANCE_LAYERS names it.
// The environment variable LUB_TEST_SURFACE is what happens, with spaces
// between:
//   lose_acquire <n>  the surface is lost when the picture n + 1 is asked for
//   lose_present <n>  the surface is lost when the picture n + 1 is shown
//   refuse <n>        the window has no surface to give the next n times after
//                     the first one
//   turned            the screen is held sideways: the system would like the
//                     pictures turned, and says so with each of them
// The file that LUB_TEST_SURFACE_LOG names gets what lub did with the surface,
// a line for each, and the pictures that follow each other in one line. A call
// that Vulkan does not allow then is a line that begins with WRONG.
#include <stdarg.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <vulkan/vk_layer.h>
#include <vulkan/vulkan.h>

static struct {
  FILE *log;
  int lose_acquire, lose_present; // -1: never
  int refuse;
  bool turned;
  bool lost; // the surface that lub has
  bool had_surface;
  int swapchains;
  int shown;     // in all
  int unwritten; // pictures that the log does not have yet
  VkInstance instance;
  PFN_vkGetInstanceProcAddr next_instance;
  PFN_vkGetDeviceProcAddr next_device;
  PFN_vkCreateHeadlessSurfaceEXT create_surface;
  PFN_vkDestroySurfaceKHR destroy_surface;
  PFN_vkGetPhysicalDeviceSurfaceCapabilitiesKHR capabilities;
  PFN_vkCreateSwapchainKHR create_swapchain;
  PFN_vkDestroySwapchainKHR destroy_swapchain;
  PFN_vkAcquireNextImageKHR acquire;
  PFN_vkQueuePresentKHR present;
} f;

static void write_shown(void) {
  if (f.unwritten)
    fprintf(f.log, "pictures\n");
  f.unwritten = 0;
}

static void note(const char *format, ...) {
  va_list args;
  write_shown();
  va_start(args, format);
  vfprintf(f.log, format, args);
  va_end(args);
  fputc('\n', f.log);
  fflush(f.log);
}

static void begin(void) {
  if (f.log)
    return;
  f.log = fopen(getenv("LUB_TEST_SURFACE_LOG"), "w");
  if (!f.log)
    abort();
  f.lose_acquire = f.lose_present = -1;
  const char *at = getenv("LUB_TEST_SURFACE");
  char word[32];
  int read;
  while (sscanf(at, "%31s%n", word, &read) == 1) {
    at += read;
    int *count = !strcmp(word, "lose_acquire")   ? &f.lose_acquire
                 : !strcmp(word, "lose_present") ? &f.lose_present
                 : !strcmp(word, "refuse")       ? &f.refuse
                                                 : NULL;
    if (count) {
      if (sscanf(at, "%d%n", count, &read) != 1)
        abort();
      at += read;
    } else if (!strcmp(word, "turned")) {
      f.turned = true;
    } else {
      abort();
    }
  }
}

static VKAPI_ATTR VkResult VKAPI_CALL
create_surface(VkInstance instance, const VkHeadlessSurfaceCreateInfoEXT *info,
               const VkAllocationCallbacks *allocator, VkSurfaceKHR *surface) {
  if (f.had_surface && f.refuse > 0) {
    f.refuse--;
    note("no surface");
    return VK_ERROR_NATIVE_WINDOW_IN_USE_KHR;
  }
  f.had_surface = true;
  f.lost = false;
  note("surface");
  return f.create_surface(instance, info, allocator, surface);
}

static VKAPI_ATTR void VKAPI_CALL
destroy_surface(VkInstance instance, VkSurfaceKHR surface,
                const VkAllocationCallbacks *allocator) {
  note(f.swapchains ? "WRONG destroy surface with a swapchain"
                    : "destroy surface");
  f.destroy_surface(instance, surface, allocator);
}

static VKAPI_ATTR VkResult VKAPI_CALL
capabilities(VkPhysicalDevice device, VkSurfaceKHR surface,
             VkSurfaceCapabilitiesKHR *caps) {
  if (f.lost)
    return VK_ERROR_SURFACE_LOST_KHR;
  VkResult result = f.capabilities(device, surface, caps);
  if (f.turned) {
    caps->supportedTransforms |= VK_SURFACE_TRANSFORM_ROTATE_90_BIT_KHR;
    caps->currentTransform = VK_SURFACE_TRANSFORM_ROTATE_90_BIT_KHR;
  }
  return result;
}

static VKAPI_ATTR VkResult VKAPI_CALL create_swapchain(
    VkDevice device, const VkSwapchainCreateInfoKHR *info,
    const VkAllocationCallbacks *allocator, VkSwapchainKHR *swapchain) {
  if (f.lost)
    return VK_ERROR_SURFACE_LOST_KHR;
  VkSwapchainCreateInfoKHR real = *info;
  bool turns = info->preTransform != VK_SURFACE_TRANSFORM_IDENTITY_BIT_KHR;
  real.preTransform = VK_SURFACE_TRANSFORM_IDENTITY_BIT_KHR;
  VkResult result = f.create_swapchain(device, &real, allocator, swapchain);
  f.swapchains += result == VK_SUCCESS;
  note(turns ? "swapchain of turned pictures" : "swapchain");
  return result;
}

static VKAPI_ATTR void VKAPI_CALL
destroy_swapchain(VkDevice device, VkSwapchainKHR swapchain,
                  const VkAllocationCallbacks *allocator) {
  note("destroy swapchain");
  f.destroy_swapchain(device, swapchain, allocator);
  f.swapchains--;
}

static VkResult lose(void) {
  f.lost = true;
  note("lost");
  return VK_ERROR_SURFACE_LOST_KHR;
}

static VKAPI_ATTR VkResult VKAPI_CALL acquire(VkDevice device,
                                              VkSwapchainKHR swapchain,
                                              uint64_t timeout,
                                              VkSemaphore semaphore,
                                              VkFence fence, uint32_t *index) {
  if (f.lost) {
    note("WRONG picture of a lost surface");
    return VK_ERROR_SURFACE_LOST_KHR;
  }
  if (f.shown == f.lose_acquire) {
    f.lose_acquire = -1;
    return lose();
  }
  VkResult result =
      f.acquire(device, swapchain, timeout, semaphore, fence, index);
  return result == VK_SUCCESS && f.turned ? VK_SUBOPTIMAL_KHR : result;
}

static VKAPI_ATTR VkResult VKAPI_CALL present(VkQueue queue,
                                              const VkPresentInfoKHR *info) {
  // The picture goes to the real surface in any case, which waits for the
  // semaphore as Vulkan says
  VkResult result = f.present(queue, info);
  if (f.shown == f.lose_present) {
    f.lose_present = -1;
    return lose();
  }
  f.shown++;
  f.unwritten++;
  return result == VK_SUCCESS && f.turned ? VK_SUBOPTIMAL_KHR : result;
}

// ---- What the loader asks a layer for

static VKAPI_ATTR VkResult VKAPI_CALL
create_instance(const VkInstanceCreateInfo *info,
                const VkAllocationCallbacks *allocator, VkInstance *instance) {
  begin();
  VkLayerInstanceCreateInfo *chain = (VkLayerInstanceCreateInfo *)info->pNext;
  while (chain->sType != VK_STRUCTURE_TYPE_LOADER_INSTANCE_CREATE_INFO ||
         chain->function != VK_LAYER_LINK_INFO)
    chain = (VkLayerInstanceCreateInfo *)chain->pNext;
  f.next_instance = chain->u.pLayerInfo->pfnNextGetInstanceProcAddr;
  chain->u.pLayerInfo = chain->u.pLayerInfo->pNext;
  PFN_vkCreateInstance create =
      (PFN_vkCreateInstance)f.next_instance(NULL, "vkCreateInstance");
  VkResult result = create(info, allocator, instance);
  if (result != VK_SUCCESS)
    return result;
  f.instance = *instance;
#define NEXT(field, name)                                                      \
  f.field = (PFN_##name)f.next_instance(*instance, #name)
  NEXT(create_surface, vkCreateHeadlessSurfaceEXT);
  NEXT(destroy_surface, vkDestroySurfaceKHR);
  NEXT(capabilities, vkGetPhysicalDeviceSurfaceCapabilitiesKHR);
#undef NEXT
  return result;
}

static VKAPI_ATTR void VKAPI_CALL
destroy_instance(VkInstance instance, const VkAllocationCallbacks *allocator) {
  write_shown();
  fclose(f.log);
  f.log = NULL;
  ((PFN_vkDestroyInstance)f.next_instance(instance, "vkDestroyInstance"))(
      instance, allocator);
}

static VKAPI_ATTR VkResult VKAPI_CALL
create_device(VkPhysicalDevice physical, const VkDeviceCreateInfo *info,
              const VkAllocationCallbacks *allocator, VkDevice *device) {
  VkLayerDeviceCreateInfo *chain = (VkLayerDeviceCreateInfo *)info->pNext;
  while (chain->sType != VK_STRUCTURE_TYPE_LOADER_DEVICE_CREATE_INFO ||
         chain->function != VK_LAYER_LINK_INFO)
    chain = (VkLayerDeviceCreateInfo *)chain->pNext;
  f.next_device = chain->u.pLayerInfo->pfnNextGetDeviceProcAddr;
  chain->u.pLayerInfo = chain->u.pLayerInfo->pNext;
  PFN_vkCreateDevice create =
      (PFN_vkCreateDevice)f.next_instance(f.instance, "vkCreateDevice");
  VkResult result = create(physical, info, allocator, device);
  if (result != VK_SUCCESS)
    return result;
#define NEXT(field, name) f.field = (PFN_##name)f.next_device(*device, #name)
  NEXT(create_swapchain, vkCreateSwapchainKHR);
  NEXT(destroy_swapchain, vkDestroySwapchainKHR);
  NEXT(acquire, vkAcquireNextImageKHR);
  NEXT(present, vkQueuePresentKHR);
#undef NEXT
  return result;
}

static VKAPI_ATTR PFN_vkVoidFunction VKAPI_CALL
device_function(VkDevice device, const char *name);
static VKAPI_ATTR PFN_vkVoidFunction VKAPI_CALL
instance_function(VkInstance instance, const char *name);

static PFN_vkVoidFunction own(const char *name) {
  const struct {
    const char *name;
    PFN_vkVoidFunction function;
  } all[] = {
      {"vkGetInstanceProcAddr", (PFN_vkVoidFunction)instance_function},
      {"vkGetDeviceProcAddr", (PFN_vkVoidFunction)device_function},
      {"vkCreateInstance", (PFN_vkVoidFunction)create_instance},
      {"vkDestroyInstance", (PFN_vkVoidFunction)destroy_instance},
      {"vkCreateDevice", (PFN_vkVoidFunction)create_device},
      {"vkCreateHeadlessSurfaceEXT", (PFN_vkVoidFunction)create_surface},
      {"vkDestroySurfaceKHR", (PFN_vkVoidFunction)destroy_surface},
      {"vkGetPhysicalDeviceSurfaceCapabilitiesKHR",
       (PFN_vkVoidFunction)capabilities},
      {"vkCreateSwapchainKHR", (PFN_vkVoidFunction)create_swapchain},
      {"vkDestroySwapchainKHR", (PFN_vkVoidFunction)destroy_swapchain},
      {"vkAcquireNextImageKHR", (PFN_vkVoidFunction)acquire},
      {"vkQueuePresentKHR", (PFN_vkVoidFunction)present},
  };
  for (size_t i = 0; i < sizeof(all) / sizeof(all[0]); i++)
    if (!strcmp(name, all[i].name))
      return all[i].function;
  return NULL;
}

static VKAPI_ATTR PFN_vkVoidFunction VKAPI_CALL
device_function(VkDevice device, const char *name) {
  PFN_vkVoidFunction function = own(name);
  return function ? function : f.next_device(device, name);
}

static VKAPI_ATTR PFN_vkVoidFunction VKAPI_CALL
instance_function(VkInstance instance, const char *name) {
  PFN_vkVoidFunction function = own(name);
  return function ? function : f.next_instance(instance, name);
}

VKAPI_ATTR VkResult VKAPI_CALL
vkNegotiateLoaderLayerInterfaceVersion(VkNegotiateLayerInterface *asked) {
  asked->loaderLayerInterfaceVersion = 2;
  asked->pfnGetInstanceProcAddr = instance_function;
  asked->pfnGetDeviceProcAddr = device_function;
  asked->pfnGetPhysicalDeviceProcAddr = NULL;
  return VK_SUCCESS;
}
