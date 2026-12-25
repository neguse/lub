#pragma once
#include <openxr/openxr.h>
#include <stdbool.h>
#include <vulkan/vulkan.h>

typedef struct XrEyeImage {
  VkImage image;
  VkImageView view;
  int width, height;
  int eye;
  bool first_pass;
} XrEyeImage;

bool lubxr_init(void);
bool lubxr_create_instance(const VkInstanceCreateInfo *info,
                           VkInstance *instance);
bool lubxr_physical_device(VkInstance instance, VkPhysicalDevice *physical);
bool lubxr_create_device(const VkDeviceCreateInfo *info,
                         VkPhysicalDevice physical, VkDevice *device);
bool lubxr_start(VkInstance instance, VkPhysicalDevice physical,
                 VkDevice device, uint32_t queue_family, bool capture);
void lubxr_shutdown(void);
// Whether the session runs. quit becomes true when it never will again
bool lubxr_poll(bool *quit);
// A frame without a running session does nothing. false when the runtime fails:
// the session does not run any more then, and the game has to end
bool lubxr_begin_frame(void);
bool lubxr_end_frame(void);
bool lubxr_eye_image(int eye, XrEyeImage *image);
void lubxr_mark_rendered(int eye);
bool lubxr_rendered(void);
void lubxr_size(int *width, int *height);
float lubxr_frame_dt(void);
bool lubxr_active(void);
bool lubxr_focused(void);
bool lubxr_view(int eye, float near_plane, float far_plane, float *matrix);
void lubxr_pose(int eye, float *position, float *orientation);
void lubxr_view_projection(const XrPosef *pose, const XrFovf *fov,
                           float near_plane, float far_plane, float *matrix);
bool lubxr_input(int hand, float *values, bool *buttons);
// Position and orientation (xyzw) in LOCAL space of the aim and grip of a hand
// (0 left, 1 right). false unless both are available
bool lubxr_hand_pose(int hand, float *aim_position, float *aim_orientation,
                     float *grip_position, float *grip_orientation);
