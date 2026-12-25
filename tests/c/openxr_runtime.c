// An OpenXR runtime without a headset, for the tests of how a game in XR ends
// (tests/lub-test/Tests/Xr.cs). The OpenXR loader loads it when the environment
// variable XR_RUNTIME_JSON names its manifest. Beside the manifest are
//   <manifest>.script   what happens, step by step, with spaces between:
//     <state>           the session gets this state: idle, ready, synchronized,
//                       visible, focused, stopping, loss_pending, exiting
//     instance_loss     the event that the runtime is about to go
//     frames <n>        nothing until n more frames have ended
//     polls <n>         nothing until n more polls have found no event
//     sigterm           the process gets SIGTERM
//     fail <function>   the function fails from now on
//   <manifest>.log      what was said to the game, and what it did with the
//                       session, in order. A call that OpenXR does not allow
//                       then gets the error of OpenXR, and a line that begins
//                       with WRONG
// The images are of the Vulkan device that the game gives, so the game draws as
// it does with a headset.
#include <openxr/openxr_loader_negotiation.h>
#include <signal.h>
#include <stdarg.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#define XR_USE_GRAPHICS_API_VULKAN
#include <vulkan/vulkan.h>

#include <openxr/openxr.h>
#include <openxr/openxr_platform.h>

#define WIDTH 64
#define HEIGHT 48
#define PERIOD (XrDuration)(1000000000 / 90)

typedef struct Swapchain {
  VkImage image;
  VkDeviceMemory memory;
  bool acquired;
} Swapchain;

static struct {
  FILE *script, *log;
  int waits_for_frames, waits_for_polls;
  char fails[64]; // the function that does
  XrSessionState state;
  bool running, waited, begun;
  XrTime time;
  PFN_vkGetInstanceProcAddr get;
  VkInstance vk_instance;
  VkPhysicalDevice physical;
  VkDevice device;
  uint64_t handles;
} f;

static void note(const char *format, ...) {
  va_list args;
  va_start(args, format);
  vfprintf(f.log, format, args);
  va_end(args);
  fputc('\n', f.log);
  fflush(f.log);
}

static XrResult wrong(XrResult result, const char *what) {
  note("WRONG %s", what);
  return result;
}

static bool fails(const char *name) {
  if (strcmp(f.fails, name))
    return false;
  note("%s fails", name);
  return true;
}

#define HANDLE(type) ((type)(uintptr_t)(++f.handles))

// ---- The script

static const struct {
  const char *name;
  XrSessionState state;
} states[] = {
    {"idle", XR_SESSION_STATE_IDLE},
    {"ready", XR_SESSION_STATE_READY},
    {"synchronized", XR_SESSION_STATE_SYNCHRONIZED},
    {"visible", XR_SESSION_STATE_VISIBLE},
    {"focused", XR_SESSION_STATE_FOCUSED},
    {"stopping", XR_SESSION_STATE_STOPPING},
    {"loss_pending", XR_SESSION_STATE_LOSS_PENDING},
    {"exiting", XR_SESSION_STATE_EXITING},
};

static bool open_files(void) {
  const char *manifest = getenv("XR_RUNTIME_JSON");
  char path[4096];
  if (!manifest)
    return false;
  snprintf(path, sizeof path, "%s.script", manifest);
  f.script = fopen(path, "r");
  snprintf(path, sizeof path, "%s.log", manifest);
  f.log = fopen(path, "w");
  return f.script && f.log;
}

// The next event of the script, if it has come to one.
static bool next_event(XrEventDataBuffer *out) {
  char step[64], of[64];
  while (f.waits_for_frames == 0 && f.waits_for_polls == 0 &&
         fscanf(f.script, "%63s", step) == 1) {
    bool takes_one = !strcmp(step, "frames") || !strcmp(step, "polls") ||
                     !strcmp(step, "fail");
    if (takes_one && fscanf(f.script, "%63s", of) != 1) {
      note("WRONG end of the script: %s", step);
    } else if (!strcmp(step, "frames")) {
      f.waits_for_frames = atoi(of);
    } else if (!strcmp(step, "polls")) {
      f.waits_for_polls = atoi(of);
    } else if (!strcmp(step, "fail")) {
      strcpy(f.fails, of);
    } else if (!strcmp(step, "sigterm")) {
      note("sigterm");
      raise(SIGTERM);
    } else if (!strcmp(step, "instance_loss")) {
      note("instance_loss");
      *(XrEventDataInstanceLossPending *)out = (XrEventDataInstanceLossPending){
          .type = XR_TYPE_EVENT_DATA_INSTANCE_LOSS_PENDING};
      return true;
    } else {
      for (size_t i = 0; i < sizeof states / sizeof *states; i++) {
        if (strcmp(step, states[i].name))
          continue;
        note("%s", step);
        f.state = states[i].state;
        *(XrEventDataSessionStateChanged *)out =
            (XrEventDataSessionStateChanged){
                .type = XR_TYPE_EVENT_DATA_SESSION_STATE_CHANGED,
                .session = (XrSession)(uintptr_t)1,
                .state = f.state,
                .time = f.time};
        return true;
      }
      note("WRONG step of the script: %s", step);
    }
  }
  return false;
}

static XrResult XRAPI_CALL PollEvent(XrInstance instance,
                                     XrEventDataBuffer *out) {
  (void)instance;
  if (next_event(out))
    return XR_SUCCESS;
  if (fails("xrPollEvent"))
    return XR_ERROR_INSTANCE_LOST;
  if (f.waits_for_polls > 0)
    f.waits_for_polls--;
  return XR_EVENT_UNAVAILABLE;
}

// ---- The session and its frames

static XrResult XRAPI_CALL CreateSession(XrInstance instance,
                                         const XrSessionCreateInfo *info,
                                         XrSession *out) {
  (void)instance;
  const XrGraphicsBindingVulkanKHR *binding = info->next;
  f.device = binding->device;
  *out = (XrSession)(uintptr_t)1;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL DestroySession(XrSession session) {
  (void)session;
  note("destroy session");
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL BeginSession(XrSession session,
                                        const XrSessionBeginInfo *info) {
  (void)session;
  (void)info;
  if (f.running)
    return wrong(XR_ERROR_SESSION_RUNNING, "xrBeginSession: it runs");
  if (f.state != XR_SESSION_STATE_READY)
    return wrong(XR_ERROR_SESSION_NOT_READY, "xrBeginSession: not ready");
  if (fails("xrBeginSession"))
    return XR_ERROR_RUNTIME_FAILURE;
  note("begin session");
  f.running = true;
  f.waited = f.begun = false;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL EndSession(XrSession session) {
  (void)session;
  if (!f.running)
    return wrong(XR_ERROR_SESSION_NOT_RUNNING, "xrEndSession: not running");
  if (f.state != XR_SESSION_STATE_STOPPING)
    return wrong(XR_ERROR_SESSION_NOT_STOPPING, "xrEndSession: not stopping");
  note("end session");
  f.running = false;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL WaitFrame(XrSession session,
                                     const XrFrameWaitInfo *info,
                                     XrFrameState *out) {
  (void)session;
  (void)info;
  if (!f.running)
    return wrong(XR_ERROR_SESSION_NOT_RUNNING, "xrWaitFrame: not running");
  // A runtime would not come back
  if (f.waited)
    return wrong(XR_ERROR_CALL_ORDER_INVALID, "xrWaitFrame: waited already");
  if (fails("xrWaitFrame"))
    return XR_ERROR_SESSION_LOST;
  f.waited = true;
  f.time += PERIOD;
  out->predictedDisplayTime = f.time;
  out->predictedDisplayPeriod = PERIOD;
  out->shouldRender = f.state == XR_SESSION_STATE_VISIBLE ||
                      f.state == XR_SESSION_STATE_FOCUSED;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL BeginFrame(XrSession session,
                                      const XrFrameBeginInfo *info) {
  (void)session;
  (void)info;
  if (!f.running)
    return wrong(XR_ERROR_SESSION_NOT_RUNNING, "xrBeginFrame: not running");
  if (!f.waited)
    return wrong(XR_ERROR_CALL_ORDER_INVALID, "xrBeginFrame: not waited");
  if (fails("xrBeginFrame"))
    return XR_ERROR_RUNTIME_FAILURE;
  f.waited = false;
  f.begun = true;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL EndFrame(XrSession session,
                                    const XrFrameEndInfo *info) {
  (void)session;
  if (!f.running)
    return wrong(XR_ERROR_SESSION_NOT_RUNNING, "xrEndFrame: not running");
  if (!f.begun)
    return wrong(XR_ERROR_CALL_ORDER_INVALID, "xrEndFrame: not begun");
  if (fails("xrEndFrame"))
    return XR_ERROR_RUNTIME_FAILURE;
  note("%s", info->layerCount > 0 ? "picture" : "no picture");
  f.begun = false;
  if (f.waits_for_frames > 0)
    f.waits_for_frames--;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL SyncActions(XrSession session,
                                       const XrActionsSyncInfo *info) {
  (void)session;
  (void)info;
  return f.state == XR_SESSION_STATE_FOCUSED ? XR_SUCCESS
                                             : XR_SESSION_NOT_FOCUSED;
}

static XrResult XRAPI_CALL LocateViews(XrSession session,
                                       const XrViewLocateInfo *info,
                                       XrViewState *state, uint32_t size,
                                       uint32_t *count, XrView *views) {
  (void)session;
  (void)info;
  (void)size;
  *count = 2;
  state->viewStateFlags =
      XR_VIEW_STATE_POSITION_VALID_BIT | XR_VIEW_STATE_ORIENTATION_VALID_BIT;
  for (int i = 0; i < 2; i++) {
    views[i].pose = (XrPosef){{0, 0, 0, 1}, {i == 0 ? -0.03f : 0.03f, 1.6f, 0}};
    views[i].fov = (XrFovf){-0.8f, 0.8f, 0.8f, -0.8f};
  }
  return XR_SUCCESS;
}

// ---- The images

static uint32_t memory_type(uint32_t bits) {
  PFN_vkGetPhysicalDeviceMemoryProperties properties =
      (PFN_vkGetPhysicalDeviceMemoryProperties)f.get(
          f.vk_instance, "vkGetPhysicalDeviceMemoryProperties");
  VkPhysicalDeviceMemoryProperties memory;
  properties(f.physical, &memory);
  for (uint32_t i = 0; i < memory.memoryTypeCount; i++) {
    if ((bits >> i & 1) && (memory.memoryTypes[i].propertyFlags &
                            VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT))
      return i;
  }
  return 0;
}

#define VK(name) PFN_##name name = (PFN_##name)f.get(f.vk_instance, #name)

static XrResult XRAPI_CALL CreateSwapchain(XrSession session,
                                           const XrSwapchainCreateInfo *info,
                                           XrSwapchain *out) {
  (void)session;
  VK(vkCreateImage);
  VK(vkGetImageMemoryRequirements);
  VK(vkAllocateMemory);
  VK(vkBindImageMemory);
  Swapchain *s = calloc(1, sizeof *s);
  if (!s)
    return XR_ERROR_OUT_OF_MEMORY;
  VkImageUsageFlags usage = VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT;
  if (info->usageFlags & XR_SWAPCHAIN_USAGE_TRANSFER_SRC_BIT)
    usage |= VK_IMAGE_USAGE_TRANSFER_SRC_BIT;
  VkImageCreateInfo image = {.sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
                             .flags = VK_IMAGE_CREATE_MUTABLE_FORMAT_BIT,
                             .imageType = VK_IMAGE_TYPE_2D,
                             .format = (VkFormat)info->format,
                             .extent = {info->width, info->height, 1},
                             .mipLevels = 1,
                             .arrayLayers = 1,
                             .samples = VK_SAMPLE_COUNT_1_BIT,
                             .usage = usage};
  if (vkCreateImage(f.device, &image, NULL, &s->image) != VK_SUCCESS)
    return XR_ERROR_RUNTIME_FAILURE;
  VkMemoryRequirements need;
  vkGetImageMemoryRequirements(f.device, s->image, &need);
  VkMemoryAllocateInfo memory = {
      .sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
      .allocationSize = need.size,
      .memoryTypeIndex = memory_type(need.memoryTypeBits)};
  if (vkAllocateMemory(f.device, &memory, NULL, &s->memory) != VK_SUCCESS ||
      vkBindImageMemory(f.device, s->image, s->memory, 0) != VK_SUCCESS)
    return XR_ERROR_RUNTIME_FAILURE;
  *out = (XrSwapchain)(uintptr_t)s;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL DestroySwapchain(XrSwapchain swapchain) {
  VK(vkDestroyImage);
  VK(vkFreeMemory);
  Swapchain *s = (Swapchain *)(uintptr_t)swapchain;
  vkDestroyImage(f.device, s->image, NULL);
  vkFreeMemory(f.device, s->memory, NULL);
  free(s);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL
EnumerateSwapchainImages(XrSwapchain swapchain, uint32_t size, uint32_t *count,
                         XrSwapchainImageBaseHeader *images) {
  *count = 1;
  if (size > 0)
    ((XrSwapchainImageVulkanKHR *)images)[0].image =
        ((Swapchain *)(uintptr_t)swapchain)->image;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL AcquireSwapchainImage(
    XrSwapchain swapchain, const XrSwapchainImageAcquireInfo *info,
    uint32_t *index) {
  (void)info;
  Swapchain *s = (Swapchain *)(uintptr_t)swapchain;
  if (s->acquired)
    return wrong(XR_ERROR_CALL_ORDER_INVALID,
                 "xrAcquireSwapchainImage: not released");
  s->acquired = true;
  *index = 0;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL WaitSwapchainImage(
    XrSwapchain swapchain, const XrSwapchainImageWaitInfo *info) {
  (void)swapchain;
  (void)info;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL ReleaseSwapchainImage(
    XrSwapchain swapchain, const XrSwapchainImageReleaseInfo *info) {
  (void)info;
  Swapchain *s = (Swapchain *)(uintptr_t)swapchain;
  if (!s->acquired)
    return wrong(XR_ERROR_CALL_ORDER_INVALID,
                 "xrReleaseSwapchainImage: not acquired");
  s->acquired = false;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL EnumerateSwapchainFormats(XrSession session,
                                                     uint32_t size,
                                                     uint32_t *count,
                                                     int64_t *formats) {
  (void)session;
  *count = 1;
  if (size > 0)
    formats[0] = VK_FORMAT_R8G8B8A8_SRGB;
  return XR_SUCCESS;
}

// ---- The instance and the device

static XrResult XRAPI_CALL EnumerateInstanceExtensionProperties(
    const char *layer, uint32_t size, uint32_t *count,
    XrExtensionProperties *properties) {
  (void)layer;
  *count = 1;
  if (size > 0) {
    strcpy(properties[0].extensionName, XR_KHR_VULKAN_ENABLE2_EXTENSION_NAME);
    properties[0].extensionVersion = XR_KHR_vulkan_enable2_SPEC_VERSION;
  }
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL CreateInstance(const XrInstanceCreateInfo *info,
                                          XrInstance *out) {
  (void)info;
  *out = HANDLE(XrInstance);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL DestroyInstance(XrInstance instance) {
  (void)instance;
  note("destroy instance");
  fclose(f.log);
  fclose(f.script);
  memset(&f, 0, sizeof f);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL GetInstanceProperties(XrInstance instance,
                                                 XrInstanceProperties *out) {
  (void)instance;
  out->runtimeVersion = XR_MAKE_VERSION(1, 0, 0);
  strcpy(out->runtimeName, "no headset");
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL ResultToString(XrInstance instance, XrResult value,
                                          char out[XR_MAX_RESULT_STRING_SIZE]) {
  (void)instance;
  snprintf(out, XR_MAX_RESULT_STRING_SIZE, "XrResult %d", (int)value);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL GetSystem(XrInstance instance,
                                     const XrSystemGetInfo *info,
                                     XrSystemId *out) {
  (void)instance;
  (void)info;
  *out = 1;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL
GetVulkanGraphicsRequirements2KHR(XrInstance instance, XrSystemId system,
                                  XrGraphicsRequirementsVulkanKHR *out) {
  (void)instance;
  (void)system;
  out->minApiVersionSupported = XR_MAKE_VERSION(1, 1, 0);
  out->maxApiVersionSupported = XR_MAKE_VERSION(1, 3, 0);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL CreateVulkanInstanceKHR(
    XrInstance instance, const XrVulkanInstanceCreateInfoKHR *info,
    VkInstance *out, VkResult *result) {
  (void)instance;
  f.get = info->pfnGetInstanceProcAddr;
  PFN_vkCreateInstance create =
      (PFN_vkCreateInstance)f.get(NULL, "vkCreateInstance");
  *result = create(info->vulkanCreateInfo, info->vulkanAllocator, out);
  f.vk_instance = *out;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL GetVulkanGraphicsDevice2KHR(
    XrInstance instance, const XrVulkanGraphicsDeviceGetInfoKHR *info,
    VkPhysicalDevice *out) {
  (void)instance;
  (void)info;
  VK(vkEnumeratePhysicalDevices);
  uint32_t count = 1;
  vkEnumeratePhysicalDevices(f.vk_instance, &count, &f.physical);
  *out = f.physical;
  return count == 1 ? XR_SUCCESS : XR_ERROR_RUNTIME_FAILURE;
}

static XrResult XRAPI_CALL CreateVulkanDeviceKHR(
    XrInstance instance, const XrVulkanDeviceCreateInfoKHR *info, VkDevice *out,
    VkResult *result) {
  (void)instance;
  VK(vkCreateDevice);
  *result = vkCreateDevice(info->vulkanPhysicalDevice, info->vulkanCreateInfo,
                           info->vulkanAllocator, out);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL EnumerateViewConfigurationViews(
    XrInstance instance, XrSystemId system, XrViewConfigurationType type,
    uint32_t size, uint32_t *count, XrViewConfigurationView *views) {
  (void)instance;
  (void)system;
  (void)type;
  *count = 2;
  for (uint32_t i = 0; i < size && i < 2; i++) {
    views[i].recommendedImageRectWidth = views[i].maxImageRectWidth = WIDTH;
    views[i].recommendedImageRectHeight = views[i].maxImageRectHeight = HEIGHT;
    views[i].recommendedSwapchainSampleCount = 1;
    views[i].maxSwapchainSampleCount = 1;
  }
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL EnumerateEnvironmentBlendModes(
    XrInstance instance, XrSystemId system, XrViewConfigurationType type,
    uint32_t size, uint32_t *count, XrEnvironmentBlendMode *modes) {
  (void)instance;
  (void)system;
  (void)type;
  *count = 1;
  if (size > 0)
    modes[0] = XR_ENVIRONMENT_BLEND_MODE_OPAQUE;
  return XR_SUCCESS;
}

// ---- The hands, which nobody moves

static XrResult XRAPI_CALL StringToPath(XrInstance instance, const char *text,
                                        XrPath *out) {
  (void)instance;
  (void)text;
  *out = ++f.handles;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL CreateActionSet(XrInstance instance,
                                           const XrActionSetCreateInfo *info,
                                           XrActionSet *out) {
  (void)instance;
  (void)info;
  *out = HANDLE(XrActionSet);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL CreateAction(XrActionSet set,
                                        const XrActionCreateInfo *info,
                                        XrAction *out) {
  (void)set;
  (void)info;
  *out = HANDLE(XrAction);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL CreateReferenceSpace(
    XrSession session, const XrReferenceSpaceCreateInfo *info, XrSpace *out) {
  (void)session;
  (void)info;
  *out = HANDLE(XrSpace);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL CreateActionSpace(
    XrSession session, const XrActionSpaceCreateInfo *info, XrSpace *out) {
  (void)session;
  (void)info;
  *out = HANDLE(XrSpace);
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL LocateSpace(XrSpace space, XrSpace base, XrTime time,
                                       XrSpaceLocation *out) {
  (void)space;
  (void)base;
  (void)time;
  out->locationFlags = 0;
  return XR_SUCCESS;
}

static XrResult XRAPI_CALL SuggestInteractionProfileBindings(
    XrInstance instance, const XrInteractionProfileSuggestedBinding *info) {
  (void)instance;
  (void)info;
  return XR_SUCCESS;
}
static XrResult XRAPI_CALL AttachSessionActionSets(
    XrSession session, const XrSessionActionSetsAttachInfo *info) {
  (void)session;
  (void)info;
  return XR_SUCCESS;
}
static XrResult XRAPI_CALL DestroySpace(XrSpace space) {
  (void)space;
  return XR_SUCCESS;
}
static XrResult XRAPI_CALL DestroyActionSet(XrActionSet set) {
  (void)set;
  return XR_SUCCESS;
}
static XrResult XRAPI_CALL
GetActionStateBoolean(XrSession session, const XrActionStateGetInfo *info,
                      XrActionStateBoolean *out) {
  (void)session;
  (void)info;
  out->isActive = XR_FALSE;
  return XR_SUCCESS;
}
static XrResult XRAPI_CALL GetActionStateFloat(XrSession session,
                                               const XrActionStateGetInfo *info,
                                               XrActionStateFloat *out) {
  (void)session;
  (void)info;
  out->isActive = XR_FALSE;
  return XR_SUCCESS;
}
static XrResult XRAPI_CALL
GetActionStateVector2f(XrSession session, const XrActionStateGetInfo *info,
                       XrActionStateVector2f *out) {
  (void)session;
  (void)info;
  out->isActive = XR_FALSE;
  return XR_SUCCESS;
}

// ---- What the loader asks for

static XrResult XRAPI_CALL GetInstanceProcAddr(XrInstance instance,
                                               const char *name,
                                               PFN_xrVoidFunction *out) {
  static const struct {
    const char *name;
    PFN_xrVoidFunction function;
  } functions[] = {
#define F(name) {"xr" #name, (PFN_xrVoidFunction)name}
      F(GetInstanceProcAddr),
      F(EnumerateInstanceExtensionProperties),
      F(CreateInstance),
      F(DestroyInstance),
      F(GetInstanceProperties),
      F(PollEvent),
      F(ResultToString),
      F(GetSystem),
      F(GetVulkanGraphicsRequirements2KHR),
      F(CreateVulkanInstanceKHR),
      F(GetVulkanGraphicsDevice2KHR),
      F(CreateVulkanDeviceKHR),
      F(EnumerateViewConfigurationViews),
      F(EnumerateEnvironmentBlendModes),
      F(CreateSession),
      F(DestroySession),
      F(BeginSession),
      F(EndSession),
      F(WaitFrame),
      F(BeginFrame),
      F(EndFrame),
      F(LocateViews),
      F(EnumerateSwapchainFormats),
      F(CreateSwapchain),
      F(DestroySwapchain),
      F(EnumerateSwapchainImages),
      F(AcquireSwapchainImage),
      F(WaitSwapchainImage),
      F(ReleaseSwapchainImage),
      F(CreateReferenceSpace),
      F(CreateActionSpace),
      F(LocateSpace),
      F(DestroySpace),
      F(StringToPath),
      F(CreateActionSet),
      F(DestroyActionSet),
      F(CreateAction),
      F(SuggestInteractionProfileBindings),
      F(AttachSessionActionSets),
      F(SyncActions),
      F(GetActionStateBoolean),
      F(GetActionStateFloat),
      F(GetActionStateVector2f),
#undef F
  };
  (void)instance;
  for (size_t i = 0; i < sizeof functions / sizeof *functions; i++) {
    if (!strcmp(name, functions[i].name)) {
      *out = functions[i].function;
      return XR_SUCCESS;
    }
  }
  *out = NULL;
  return XR_ERROR_FUNCTION_UNSUPPORTED;
}

XRAPI_ATTR XrResult XRAPI_CALL xrNegotiateLoaderRuntimeInterface(
    const XrNegotiateLoaderInfo *loader, XrNegotiateRuntimeRequest *request) {
  (void)loader;
  if (!f.log && !open_files())
    return XR_ERROR_INITIALIZATION_FAILED;
  request->runtimeInterfaceVersion = XR_CURRENT_LOADER_RUNTIME_VERSION;
  request->runtimeApiVersion = XR_CURRENT_API_VERSION;
  request->getInstanceProcAddr = GetInstanceProcAddr;
  return XR_SUCCESS;
}
