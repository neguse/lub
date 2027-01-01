// Throwaway. Says whether the devices here can make a pipeline out of parts
// (VK_EXT_graphics_pipeline_library).
#include <dlfcn.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#define VK_NO_PROTOTYPES
#include <vulkan/vulkan.h>
int main(void) {
  void *l = dlopen("libvulkan.so.1", RTLD_NOW);
  PFN_vkGetInstanceProcAddr get =
      (PFN_vkGetInstanceProcAddr)dlsym(l, "vkGetInstanceProcAddr");
  PFN_vkCreateInstance create =
      (PFN_vkCreateInstance)get(NULL, "vkCreateInstance");
  VkApplicationInfo a = {.sType = VK_STRUCTURE_TYPE_APPLICATION_INFO,
                         .apiVersion = VK_API_VERSION_1_3};
  VkInstanceCreateInfo ci = {.sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO,
                             .pApplicationInfo = &a};
  VkInstance i;
  if (create(&ci, NULL, &i))
    return 1;
  PFN_vkEnumeratePhysicalDevices en =
      (PFN_vkEnumeratePhysicalDevices)get(i, "vkEnumeratePhysicalDevices");
  uint32_t n = 8;
  VkPhysicalDevice d[8];
  en(i, &n, d);
  PFN_vkGetPhysicalDeviceProperties2 pr =
      (PFN_vkGetPhysicalDeviceProperties2)get(i,
                                              "vkGetPhysicalDeviceProperties2");
  PFN_vkEnumerateDeviceExtensionProperties ex =
      (PFN_vkEnumerateDeviceExtensionProperties)get(
          i, "vkEnumerateDeviceExtensionProperties");
  for (uint32_t k = 0; k < n; k++) {
    VkPhysicalDeviceGraphicsPipelineLibraryPropertiesEXT g = {
        .sType =
            VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GRAPHICS_PIPELINE_LIBRARY_PROPERTIES_EXT};
    VkPhysicalDeviceProperties2 p = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2, .pNext = &g};
    pr(d[k], &p);
    uint32_t m = 0;
    ex(d[k], NULL, &m, NULL);
    VkExtensionProperties *e = calloc(m, sizeof *e);
    ex(d[k], NULL, &m, e);
    int has = 0, so = 0;
    for (uint32_t q = 0; q < m; q++) {
      has |= !strcmp(e[q].extensionName, "VK_EXT_graphics_pipeline_library");
      so |= !strcmp(e[q].extensionName, "VK_EXT_shader_object");
    }
    printf(
        "%s: graphics_pipeline_library %d, fast linking %d, shader_object %d\n",
        p.properties.deviceName, has, g.graphicsPipelineLibraryFastLinking, so);
  }
}
