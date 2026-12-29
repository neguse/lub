// C API of Xr.
#include "api_internal.h"
#include <math.h>
#if defined(LUB_HAS_OPENXR)
#include "xr.h"
#endif
#ifdef __EMSCRIPTEN__
#include "webxr.h"
#endif

#if defined(LUB_HAS_OPENXR)
static bool enabled(const App *app) {
  return !app->xr_hidden && app->proc->backend.kind == BACKEND_OPENXR;
}
#endif

LubStatus lub_xr_active(LubContext *ctx, bool *out) {
  const App *app = lub_api_app(ctx);
  *out = app->xr_given;
#if defined(__EMSCRIPTEN__)
  *out = *out || (!app->xr_hidden && lubwebxr_active());
#elif defined(LUB_HAS_OPENXR)
  *out = *out || (enabled(app) && lubxr_active());
#endif
  return LUB_OK;
}

LubStatus lub_xr_focused(LubContext *ctx, bool *out) {
  const App *app = lub_api_app(ctx);
  *out = app->xr_given;
#if defined(__EMSCRIPTEN__)
  *out = *out || (!app->xr_hidden && lubwebxr_focused());
#elif defined(LUB_HAS_OPENXR)
  *out = *out || (enabled(app) && lubxr_focused());
#endif
  return LUB_OK;
}

LubStatus lub_xr_view(LubContext *ctx, LubXrEye eye, float near_plane,
                      float far_plane, LubXrView *out) {
  App *app = lub_api_app(ctx);
  memset(out, 0, sizeof(*out));
  if (eye < 0 || eye > 1 || !isfinite(near_plane) || !isfinite(far_plane) ||
      near_plane <= 0 || far_plane <= near_plane)
    return lub_api_fail(app, "xr.view: invalid eye or clip distances");
  out->target = (LubTextureRef){LUB_XR_EYE_TEX(eye), 0};
  if (app->xr_given) {
    // Eyes provided by the opener (position at the origin, no rotation)
    out->view_projection = app->xr_vp[eye];
    out->width = app->xr_w[eye];
    out->height = app->xr_h[eye];
    out->orientation.w = 1;
    return LUB_OK;
  }
#if defined(__EMSCRIPTEN__)
  if (!app->xr_hidden && lubwebxr_view(eye, near_plane, far_plane, out))
    return LUB_OK;
#elif defined(LUB_HAS_OPENXR)
  if (enabled(app) &&
      lubxr_view(eye, near_plane, far_plane, &out->view_projection.m00)) {
    lubxr_size(&out->width, &out->height);
    lubxr_pose(eye, &out->position.x, &out->orientation.x);
    return LUB_OK;
  }
#endif
  return LUB_NONE;
}

LubStatus lub_xr_input(LubContext *ctx, LubXrHand hand, LubXrInput *out) {
  App *app = lub_api_app(ctx);
  memset(out, 0, sizeof(*out));
  if (hand < 0 || hand > 1)
    return lub_api_fail(app, "xr.input: invalid hand");
  if (app->xr_given)
    return LUB_NONE;
#if defined(__EMSCRIPTEN__)
  if (!app->xr_hidden && lubwebxr_input(hand, out))
    return LUB_OK;
#elif defined(LUB_HAS_OPENXR)
  if (enabled(app) && lubxr_active()) {
    float values[4] = {0};
    bool buttons[4] = {0};
    out->active = lubxr_input(hand, values, buttons);
    out->stick = (LubVec2){values[0], values[1]};
    out->trigger = values[2];
    out->grip = values[3];
    out->primary = buttons[0];
    out->secondary = buttons[1];
    out->menu = buttons[2];
    out->stick_click = buttons[3];
    out->has_aim_pose = out->has_grip_pose = lubxr_hand_pose(
        hand, &out->aim_pose.position.x, &out->aim_pose.orientation.x,
        &out->grip_pose.position.x, &out->grip_pose.orientation.x);
    return LUB_OK;
  }
#endif
  return LUB_NONE;
}
