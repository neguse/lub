#ifdef __EMSCRIPTEN__
#include "webxr.h"
#include <emscripten/emscripten.h>

// clang-format off
EM_JS(bool, lubwebxr_active, (void), { return !!Module.lubXR; })
EM_JS(bool, lubwebxr_focused, (void), {
  return !!(Module.lubXR && Module.lubXR.focused);
})
EM_JS(bool, lubwebxr_size, (int *width, int *height), {
  var state = Module.lubXR;
  if (!state || !state.width || !state.height) return false;
  HEAP32[width >> 2] = state.width;
  HEAP32[height >> 2] = state.height;
  return true;
})
EM_JS(void, lubwebxr_present, (bool rendered), {
  if (Module.lubXR) Module.lubXR.rendered = !!rendered;
})
EM_JS(bool, read_view, (int eye, float near_plane, float far_plane,
  int *size, float *position, float *orientation, float *matrix), {
  var state = Module.lubXR, view = state && state.views && state.views[eye];
  if (!view) return false;
  HEAP32[size >> 2] = state.width;
  HEAP32[(size >> 2) + 1] = state.height;
  var pose = view.transform.position, rotation = view.transform.orientation;
  HEAPF32.set([pose.x, pose.y, pose.z], position >> 2);
  HEAPF32.set([rotation.x, rotation.y, rotation.z, rotation.w], orientation >> 2);
  var p = view.projectionMatrix, v = view.transform.inverse.matrix;
  for (var row = 0; row < 4; row++) for (var column = 0; column < 4; column++) {
    var value = 0;
    for (var k = 0; k < 4; k++) {
      var coefficient = row == 2 ? (k == 2 ? far_plane / (near_plane - far_plane) :
        k == 3 ? near_plane * far_plane / (near_plane - far_plane) : 0) : p[k * 4 + row];
      value += coefficient * v[column * 4 + k];
    }
    HEAPF32[(matrix >> 2) + row * 4 + column] = value;
  }
  return true;
})
EM_JS(bool, read_input, (int hand, float *values, unsigned char *buttons), {
  var state = Module.lubXR, input = state && state.inputs && state.inputs[hand];
  if (!state || !state.focused || !input || !input.active) return false;
  HEAPF32.set([input.stickX, input.stickY, input.trigger, input.grip], values >> 2);
  HEAPU8.set([input.primary, input.secondary, input.menu, input.stickClick], buttons);
  return true;
})
EM_JS(bool, read_hand_pose, (int hand, bool grip, float *position, float *orientation), {
  var state = Module.lubXR, input = state && state.inputs && state.inputs[hand];
  if (!state || !state.focused || !input || !input.active) return false;
  var pose = grip ? input.gripPose : input.aimPose;
  if (!pose) return false;
  var at = pose.position, rotation = pose.orientation;
  HEAPF32.set([at.x, at.y, at.z], position >> 2);
  HEAPF32.set([rotation.x, rotation.y, rotation.z, rotation.w], orientation >> 2);
  return true;
})
// clang-format on

bool lubwebxr_view(int eye, float near_plane, float far_plane, LubXrView *out) {
  int size[2];
  if (!read_view(eye, near_plane, far_plane, size, &out->position.x,
                 &out->orientation.x, &out->view_projection.m00))
    return false;
  out->width = size[0];
  out->height = size[1];
  return true;
}

bool lubwebxr_input(int hand, LubXrInput *out) {
  if (!lubwebxr_active())
    return false;
  float values[4] = {0};
  unsigned char buttons[4] = {0};
  out->active = read_input(hand, values, buttons);
  out->stick = (LubVec2){values[0], values[1]};
  out->trigger = values[2];
  out->grip = values[3];
  out->primary = buttons[0];
  out->secondary = buttons[1];
  out->menu = buttons[2];
  out->stick_click = buttons[3];
  out->has_aim_pose = read_hand_pose(hand, false, &out->aim_pose.position.x,
                                     &out->aim_pose.orientation.x);
  out->has_grip_pose = read_hand_pose(hand, true, &out->grip_pose.position.x,
                                      &out->grip_pose.orientation.x);
  return true;
}

void lubwebxr_begin(void) { lubwebxr_present(false); }
#endif
