// clang-format off
// The C API of lub.
// Written by tools/lub-gen from the declarations of the engine; scripts/gen-api.sh writes it again.
// What each function and each value means stands there: cs-lib/Lub.ref.cs.
//
// How a declaration becomes C:
//   - Every function takes the context first and gives a LubStatus. A result goes to the pointers behind the arguments, one for each part of a tuple.
//     After LUB_ERROR lub_last_error says why. LUB_NONE is the null of a T?, and nothing was written.
//   - A record struct of numbers is a struct and goes by value. Every other record struct, class and union goes by pointer.
//   - T? is a pointer that can be NULL; in a struct, has_x says whether x counts.
//   - List<T> is a pointer and a count, and string is a LubStr.
//   - A union says in `which` the member of `of` that counts.
//   - Func is a function and a pointer that it gets back as its first argument. It is called only before the function returns.
//   - What the game hands over is read only during the call. What it gets is good until the end of the frame.
// One thread uses a context.
#pragma once
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

// Export of the shared library (lub_shared).
// LUB_BUILD_SHARED is defined only when building the dll on Windows.
#ifndef LUB_API
#if defined(_WIN32) && defined(LUB_BUILD_SHARED)
#define LUB_API __declspec(dllexport)
#else
#define LUB_API
#endif
#endif

typedef struct LubContext LubContext;

typedef enum LubStatus { LUB_OK = 0, LUB_ERROR = 1, LUB_NONE = 2 } LubStatus;

// UTF-8, without a NUL.
typedef struct LubStr {
  const char *ptr;
  int32_t len;
} LubStr;

// Why the last call gave LUB_ERROR. Good until the next call.
LUB_API const char *lub_last_error(LubContext *ctx);

typedef struct LubConfigOptions {
  LubStr backend;
  int32_t width;
  int32_t height;
  bool has_max_pixel_density; float max_pixel_density;
  int32_t resource_sweep_after_frames;
  int32_t readback_depth;
  bool readback_fixed_latency;
} LubConfigOptions;

typedef struct LubAppRef {
  int32_t id;
} LubAppRef;

typedef struct LubTextureRef {
  int32_t id;
  int32_t version;
} LubTextureRef;

typedef struct LubVec2 {
  float x;
  float y;
} LubVec2;

typedef enum LubKey {
  LUB_KEY_UNKNOWN = 0,
  LUB_KEY_A = 4,
  LUB_KEY_B = 5,
  LUB_KEY_C = 6,
  LUB_KEY_D = 7,
  LUB_KEY_E = 8,
  LUB_KEY_F = 9,
  LUB_KEY_G = 10,
  LUB_KEY_H = 11,
  LUB_KEY_I = 12,
  LUB_KEY_J = 13,
  LUB_KEY_K = 14,
  LUB_KEY_L = 15,
  LUB_KEY_M = 16,
  LUB_KEY_N = 17,
  LUB_KEY_O = 18,
  LUB_KEY_P = 19,
  LUB_KEY_Q = 20,
  LUB_KEY_R = 21,
  LUB_KEY_S = 22,
  LUB_KEY_T = 23,
  LUB_KEY_U = 24,
  LUB_KEY_V = 25,
  LUB_KEY_W = 26,
  LUB_KEY_X = 27,
  LUB_KEY_Y = 28,
  LUB_KEY_Z = 29,
  LUB_KEY_DIGIT1 = 30,
  LUB_KEY_DIGIT2 = 31,
  LUB_KEY_DIGIT3 = 32,
  LUB_KEY_DIGIT4 = 33,
  LUB_KEY_DIGIT5 = 34,
  LUB_KEY_DIGIT6 = 35,
  LUB_KEY_DIGIT7 = 36,
  LUB_KEY_DIGIT8 = 37,
  LUB_KEY_DIGIT9 = 38,
  LUB_KEY_DIGIT0 = 39,
  LUB_KEY_ENTER = 40,
  LUB_KEY_ESCAPE = 41,
  LUB_KEY_BACKSPACE = 42,
  LUB_KEY_TAB = 43,
  LUB_KEY_SPACE = 44,
  LUB_KEY_MINUS = 45,
  LUB_KEY_EQUALS = 46,
  LUB_KEY_LEFT_BRACKET = 47,
  LUB_KEY_RIGHT_BRACKET = 48,
  LUB_KEY_BACKSLASH = 49,
  LUB_KEY_SEMICOLON = 51,
  LUB_KEY_APOSTROPHE = 52,
  LUB_KEY_GRAVE = 53,
  LUB_KEY_COMMA = 54,
  LUB_KEY_PERIOD = 55,
  LUB_KEY_SLASH = 56,
  LUB_KEY_CAPS_LOCK = 57,
  LUB_KEY_F1 = 58,
  LUB_KEY_F2 = 59,
  LUB_KEY_F3 = 60,
  LUB_KEY_F4 = 61,
  LUB_KEY_F5 = 62,
  LUB_KEY_F6 = 63,
  LUB_KEY_F7 = 64,
  LUB_KEY_F8 = 65,
  LUB_KEY_F9 = 66,
  LUB_KEY_F10 = 67,
  LUB_KEY_F11 = 68,
  LUB_KEY_F12 = 69,
  LUB_KEY_PRINT_SCREEN = 70,
  LUB_KEY_SCROLL_LOCK = 71,
  LUB_KEY_PAUSE = 72,
  LUB_KEY_INSERT = 73,
  LUB_KEY_HOME = 74,
  LUB_KEY_PAGE_UP = 75,
  LUB_KEY_DELETE = 76,
  LUB_KEY_END = 77,
  LUB_KEY_PAGE_DOWN = 78,
  LUB_KEY_RIGHT = 79,
  LUB_KEY_LEFT = 80,
  LUB_KEY_DOWN = 81,
  LUB_KEY_UP = 82,
  LUB_KEY_NUM_LOCK = 83,
  LUB_KEY_KEYPAD_DIVIDE = 84,
  LUB_KEY_KEYPAD_MULTIPLY = 85,
  LUB_KEY_KEYPAD_MINUS = 86,
  LUB_KEY_KEYPAD_PLUS = 87,
  LUB_KEY_KEYPAD_ENTER = 88,
  LUB_KEY_KEYPAD1 = 89,
  LUB_KEY_KEYPAD2 = 90,
  LUB_KEY_KEYPAD3 = 91,
  LUB_KEY_KEYPAD4 = 92,
  LUB_KEY_KEYPAD5 = 93,
  LUB_KEY_KEYPAD6 = 94,
  LUB_KEY_KEYPAD7 = 95,
  LUB_KEY_KEYPAD8 = 96,
  LUB_KEY_KEYPAD9 = 97,
  LUB_KEY_KEYPAD0 = 98,
  LUB_KEY_KEYPAD_PERIOD = 99,
  LUB_KEY_ISO_BACKSLASH = 100,
  LUB_KEY_MENU = 101,
  LUB_KEY_JIS_RO = 135,
  LUB_KEY_JIS_KANA = 136,
  LUB_KEY_JIS_YEN = 137,
  LUB_KEY_JIS_HENKAN = 138,
  LUB_KEY_JIS_MUHENKAN = 139,
  LUB_KEY_LEFT_CTRL = 224,
  LUB_KEY_LEFT_SHIFT = 225,
  LUB_KEY_LEFT_ALT = 226,
  LUB_KEY_LEFT_SUPER = 227,
  LUB_KEY_RIGHT_CTRL = 228,
  LUB_KEY_RIGHT_SHIFT = 229,
  LUB_KEY_RIGHT_ALT = 230,
  LUB_KEY_RIGHT_SUPER = 231,
} LubKey;

typedef struct LubKeyDownEvent {
  LubKey key;
  int64_t mods;
  int32_t typed;
  int32_t plain;
} LubKeyDownEvent;

typedef struct LubKeyUpEvent {
  LubKey key;
  int64_t mods;
  int32_t typed;
  int32_t plain;
} LubKeyUpEvent;

typedef enum LubMouseButton {
  LUB_MOUSE_BUTTON_LEFT = 1,
  LUB_MOUSE_BUTTON_MIDDLE = 2,
  LUB_MOUSE_BUTTON_RIGHT = 3,
  LUB_MOUSE_BUTTON_X1 = 4,
  LUB_MOUSE_BUTTON_X2 = 5,
} LubMouseButton;

typedef struct LubMouseDownEvent {
  LubMouseButton button;
  LubVec2 position;
} LubMouseDownEvent;

typedef struct LubMouseUpEvent {
  LubMouseButton button;
  LubVec2 position;
} LubMouseUpEvent;

typedef struct LubMouseMoveEvent {
  LubVec2 position;
  LubVec2 delta;
} LubMouseMoveEvent;

typedef struct LubMouseWheelEvent {
  LubVec2 delta;
} LubMouseWheelEvent;

typedef struct LubWindowResizeEvent {
  int32_t width;
  int32_t height;
} LubWindowResizeEvent;

typedef struct LubInputEvent {
  enum {
    LUB_INPUT_EVENT_KEY_DOWN_EVENT = 0,
    LUB_INPUT_EVENT_KEY_UP_EVENT = 1,
    LUB_INPUT_EVENT_MOUSE_DOWN_EVENT = 2,
    LUB_INPUT_EVENT_MOUSE_UP_EVENT = 3,
    LUB_INPUT_EVENT_MOUSE_MOVE_EVENT = 4,
    LUB_INPUT_EVENT_MOUSE_WHEEL_EVENT = 5,
    LUB_INPUT_EVENT_WINDOW_RESIZE_EVENT = 6,
  } which;
  union {
    LubKeyDownEvent key_down_event;
    LubKeyUpEvent key_up_event;
    LubMouseDownEvent mouse_down_event;
    LubMouseUpEvent mouse_up_event;
    LubMouseMoveEvent mouse_move_event;
    LubMouseWheelEvent mouse_wheel_event;
    LubWindowResizeEvent window_resize_event;
  } of;
} LubInputEvent;

typedef struct LubMat4 {
  float m00;
  float m01;
  float m02;
  float m03;
  float m10;
  float m11;
  float m12;
  float m13;
  float m20;
  float m21;
  float m22;
  float m23;
  float m30;
  float m31;
  float m32;
  float m33;
} LubMat4;

typedef struct LubStepEye {
  LubTextureRef target;
  LubMat4 view_projection;
} LubStepEye;

typedef struct LubStepInput {
  bool keyboard;
  bool mouse;
  bool gamepad;
  bool has_mouse_at; LubVec2 mouse_at;
  const LubInputEvent *events; int32_t events_count;
  bool xr;
  const LubStepEye *eyes; int32_t eyes_count;
  bool has_keep; int32_t keep;
  bool has_replay; int32_t replay;
} LubStepInput;

typedef struct LubBuildError {
  LubStr path;
  int32_t line;
  int32_t column;
  LubStr text;
} LubBuildError;

typedef struct LubReloadNote {
  LubStr path;
  int32_t more;
  LubStr declared;
  LubStr text;
} LubReloadNote;

typedef struct LubAppStatus {
  bool running;
  int32_t reloads;
  int32_t restarts;
  const LubBuildError *build_errors; int32_t build_errors_count;
  const LubReloadNote *reload_notes; int32_t reload_notes_count;
  bool has_exit_code; int32_t exit_code;
} LubAppStatus;

typedef enum LubXrEye {
  LUB_XR_EYE_LEFT = 0,
  LUB_XR_EYE_RIGHT = 1,
} LubXrEye;

typedef struct LubVec3 {
  float x;
  float y;
  float z;
} LubVec3;

typedef struct LubQuat {
  float x;
  float y;
  float z;
  float w;
} LubQuat;

typedef struct LubXrView {
  LubTextureRef target;
  int32_t width;
  int32_t height;
  LubVec3 position;
  LubQuat orientation;
  LubMat4 view_projection;
} LubXrView;

typedef enum LubXrHand {
  LUB_XR_HAND_LEFT = 0,
  LUB_XR_HAND_RIGHT = 1,
} LubXrHand;

typedef struct LubXrPose {
  LubVec3 position;
  LubQuat orientation;
} LubXrPose;

typedef struct LubXrInput {
  bool active;
  LubVec2 stick;
  float trigger;
  float grip;
  bool primary;
  bool secondary;
  bool menu;
  bool stick_click;
  bool has_aim_pose; LubXrPose aim_pose;
  bool has_grip_pose; LubXrPose grip_pose;
} LubXrInput;

typedef struct LubColor {
  float r;
  float g;
  float b;
  float a;
} LubColor;

typedef struct LubColorTarget {
  LubTextureRef texture;
  LubColor clear_color;
} LubColorTarget;

typedef enum LubGfxLoadAction {
  LUB_GFX_LOAD_ACTION_CLEAR = 1,
  LUB_GFX_LOAD_ACTION_LOAD = 2,
} LubGfxLoadAction;

typedef struct LubPassOptions {
  bool has_target; LubTextureRef target;
  LubColor clear_color;
  const LubColorTarget *extra_targets; int32_t extra_targets_count;
  bool has_depth_target; LubTextureRef depth_target;
  float clear_depth;
  LubGfxLoadAction load;
} LubPassOptions;

typedef struct LubShaderRef {
  int32_t id;
} LubShaderRef;

typedef struct LubBufferRef {
  int32_t id;
  int32_t version;
} LubBufferRef;

typedef struct LubFrameRange {
  int32_t id;
} LubFrameRange;

typedef enum LubGfxPixelFormat {
  LUB_GFX_PIXEL_FORMAT_RGBA8 = 1,
  LUB_GFX_PIXEL_FORMAT_R8 = 2,
  LUB_GFX_PIXEL_FORMAT_RG8 = 3,
  LUB_GFX_PIXEL_FORMAT_R16F = 4,
  LUB_GFX_PIXEL_FORMAT_RG16F = 5,
  LUB_GFX_PIXEL_FORMAT_R32F = 6,
  LUB_GFX_PIXEL_FORMAT_RGBA16F = 7,
  LUB_GFX_PIXEL_FORMAT_RGBA32F = 8,
  LUB_GFX_PIXEL_FORMAT_DEPTH16 = 9,
  LUB_GFX_PIXEL_FORMAT_DEPTH24_STENCIL8 = 10,
  LUB_GFX_PIXEL_FORMAT_DEPTH32F = 11,
} LubGfxPixelFormat;

typedef struct LubBytes {
  int32_t id;
  int32_t count;
} LubBytes;

typedef struct LubByteSource {
  enum {
    LUB_BYTE_SOURCE_BYTE_LIST = 0,
    LUB_BYTE_SOURCE_BYTES = 1,
  } which;
  union {
    struct { const uint8_t *items; int32_t count; } byte_list;
    LubBytes bytes;
  } of;
} LubByteSource;

typedef enum LubGfxFilter {
  LUB_GFX_FILTER_LINEAR = 1,
  LUB_GFX_FILTER_NEAREST = 2,
} LubGfxFilter;

typedef enum LubGfxWrap {
  LUB_GFX_WRAP_REPEAT = 1,
  LUB_GFX_WRAP_CLAMP = 2,
} LubGfxWrap;

typedef struct LubTextureOptions {
  LubGfxFilter filter;
  LubGfxWrap wrap;
  bool target;
  bool storage;
} LubTextureOptions;

typedef struct LubVec4 {
  float x;
  float y;
  float z;
  float w;
} LubVec4;

typedef struct LubBindingValue {
  enum {
    LUB_BINDING_VALUE_FLOAT = 0,
    LUB_BINDING_VALUE_VEC2 = 1,
    LUB_BINDING_VALUE_VEC3 = 2,
    LUB_BINDING_VALUE_VEC4 = 3,
    LUB_BINDING_VALUE_COLOR = 4,
    LUB_BINDING_VALUE_MAT4 = 5,
    LUB_BINDING_VALUE_FLOAT_LIST = 6,
    LUB_BINDING_VALUE_TEXTURE_REF = 7,
    LUB_BINDING_VALUE_BUFFER_REF = 8,
    LUB_BINDING_VALUE_FRAME_RANGE = 9,
  } which;
  union {
    float float_;
    LubVec2 vec2;
    LubVec3 vec3;
    LubVec4 vec4;
    LubColor color;
    LubMat4 mat4;
    struct { const float *items; int32_t count; } float_list;
    LubTextureRef texture_ref;
    LubBufferRef buffer_ref;
    LubFrameRange frame_range;
  } of;
} LubBindingValue;

typedef struct LubBinding {
  LubStr name;
  LubBindingValue value;
} LubBinding;

typedef enum LubGfxBlendFactor {
  LUB_GFX_BLEND_FACTOR_ZERO = 1,
  LUB_GFX_BLEND_FACTOR_ONE = 2,
  LUB_GFX_BLEND_FACTOR_SRC = 3,
  LUB_GFX_BLEND_FACTOR_ONE_MINUS_SRC = 4,
  LUB_GFX_BLEND_FACTOR_SRC_ALPHA = 5,
  LUB_GFX_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA = 6,
  LUB_GFX_BLEND_FACTOR_DST = 7,
  LUB_GFX_BLEND_FACTOR_ONE_MINUS_DST = 8,
  LUB_GFX_BLEND_FACTOR_DST_ALPHA = 9,
  LUB_GFX_BLEND_FACTOR_ONE_MINUS_DST_ALPHA = 10,
} LubGfxBlendFactor;

typedef enum LubGfxBlendOp {
  LUB_GFX_BLEND_OP_ADD = 1,
  LUB_GFX_BLEND_OP_SUBTRACT = 2,
  LUB_GFX_BLEND_OP_REVERSE_SUBTRACT = 3,
  LUB_GFX_BLEND_OP_MIN = 4,
  LUB_GFX_BLEND_OP_MAX = 5,
} LubGfxBlendOp;

typedef struct LubBlend {
  LubGfxBlendFactor src;
  LubGfxBlendFactor dst;
  LubGfxBlendOp op;
  LubGfxBlendFactor src_alpha;
  LubGfxBlendFactor dst_alpha;
  LubGfxBlendOp op_alpha;
} LubBlend;

typedef enum LubGfxCull {
  LUB_GFX_CULL_NONE = 1,
  LUB_GFX_CULL_BACK = 2,
  LUB_GFX_CULL_FRONT = 3,
} LubGfxCull;

typedef enum LubGfxPrimitive {
  LUB_GFX_PRIMITIVE_TRIANGLES = 1,
  LUB_GFX_PRIMITIVE_TRIANGLE_STRIP = 2,
  LUB_GFX_PRIMITIVE_LINES = 3,
  LUB_GFX_PRIMITIVE_LINE_STRIP = 4,
  LUB_GFX_PRIMITIVE_POINTS = 5,
} LubGfxPrimitive;

typedef struct LubDrawOptions {
  bool has_blend; LubBlend blend;
  LubGfxCull cull;
  LubGfxPrimitive primitive;
  bool depth;
  bool depth_write;
} LubDrawOptions;

typedef struct LubGpuCode {
  LubStr key;
  LubStr text;
  int32_t version;
  const float *words; int32_t words_count;
  const LubBinding *bindings; int32_t bindings_count;
} LubGpuCode;

typedef struct LubTextureRead {
  int32_t id;
  int32_t width;
  int32_t height;
  LubGfxPixelFormat format;
  int32_t stride;
  LubBytes pixels;
} LubTextureRead;

typedef struct LubPickCaller {
  LubStr site;
  LubStr self;
} LubPickCaller;

typedef struct LubPickHit {
  int32_t draw;
  const LubPickCaller *callers; int32_t callers_count;
} LubPickHit;

typedef enum LubInputPadAxis {
  LUB_INPUT_PAD_AXIS_LEFT_X = 0,
  LUB_INPUT_PAD_AXIS_LEFT_Y = 1,
  LUB_INPUT_PAD_AXIS_RIGHT_X = 2,
  LUB_INPUT_PAD_AXIS_RIGHT_Y = 3,
  LUB_INPUT_PAD_AXIS_LEFT_TRIGGER = 4,
  LUB_INPUT_PAD_AXIS_RIGHT_TRIGGER = 5,
} LubInputPadAxis;

typedef enum LubInputPadButton {
  LUB_INPUT_PAD_BUTTON_SOUTH = 0,
  LUB_INPUT_PAD_BUTTON_EAST = 1,
  LUB_INPUT_PAD_BUTTON_WEST = 2,
  LUB_INPUT_PAD_BUTTON_NORTH = 3,
  LUB_INPUT_PAD_BUTTON_BACK = 4,
  LUB_INPUT_PAD_BUTTON_GUIDE = 5,
  LUB_INPUT_PAD_BUTTON_START = 6,
  LUB_INPUT_PAD_BUTTON_LEFT_STICK = 7,
  LUB_INPUT_PAD_BUTTON_RIGHT_STICK = 8,
  LUB_INPUT_PAD_BUTTON_LEFT_SHOULDER = 9,
  LUB_INPUT_PAD_BUTTON_RIGHT_SHOULDER = 10,
  LUB_INPUT_PAD_BUTTON_DPAD_UP = 11,
  LUB_INPUT_PAD_BUTTON_DPAD_DOWN = 12,
  LUB_INPUT_PAD_BUTTON_DPAD_LEFT = 13,
  LUB_INPUT_PAD_BUTTON_DPAD_RIGHT = 14,
} LubInputPadButton;

typedef enum LubIoStatus {
  LUB_IO_STATUS_PENDING = 0,
  LUB_IO_STATUS_READY = 1,
  LUB_IO_STATUS_ERROR = 2,
} LubIoStatus;

typedef struct LubLoadedText {
  bool has_text; LubStr text;
  int32_t version;
  LubIoStatus status;
  bool has_error; LubStr error;
} LubLoadedText;

typedef struct LubLoadedBytes {
  bool has_data; LubBytes data;
  int32_t version;
  LubIoStatus status;
  bool has_error; LubStr error;
} LubLoadedBytes;

typedef struct LubSdfBone {
  LubStr name;
  LubVec3 pivot;
} LubSdfBone;

typedef struct LubMeshData {
  const LubVec3 *positions; int32_t positions_count;
  const LubVec3 *normals; int32_t normals_count;
  const int32_t *indices; int32_t indices_count;
  const LubVec2 *uvs; int32_t uvs_count;
  const LubVec4 *tangents; int32_t tangents_count;
  const LubVec3 *colors; int32_t colors_count;
  const LubVec2 *metal_rough; int32_t metal_rough_count;
  const int32_t *joints; int32_t joints_count;
  const float *weights; int32_t weights_count;
  const LubSdfBone *bones; int32_t bones_count;
  LubVec3 bounds_min;
  LubVec3 bounds_max;
  float cell;
} LubMeshData;

typedef enum LubGltfAlphaMode {
  LUB_GLTF_ALPHA_MODE_OPAQUE = 0,
  LUB_GLTF_ALPHA_MODE_MASK = 1,
  LUB_GLTF_ALPHA_MODE_BLEND = 2,
} LubGltfAlphaMode;

typedef struct LubGltfMaterial {
  bool has_name; LubStr name;
  LubColor base_color;
  float metallic;
  float roughness;
  float normal_scale;
  LubGltfAlphaMode alpha_mode;
  float alpha_cutoff;
  bool double_sided;
  bool has_base_color_path; LubStr base_color_path;
  bool has_metallic_roughness_path; LubStr metallic_roughness_path;
  bool has_normal_path; LubStr normal_path;
} LubGltfMaterial;

typedef struct LubGltfPrimitive {
  LubMeshData mesh;
  int32_t material_index;
  bool has_material; LubGltfMaterial material;
} LubGltfPrimitive;

typedef struct LubLoadedGltf {
  const LubGltfPrimitive *primitives; int32_t primitives_count;
  int32_t version;
  LubIoStatus status;
  bool has_error; LubStr error;
} LubLoadedGltf;

typedef enum LubIoKind {
  LUB_IO_KIND_MISSING = 0,
  LUB_IO_KIND_FILE = 1,
  LUB_IO_KIND_DIRECTORY = 2,
} LubIoKind;

typedef struct LubFileStat {
  LubIoKind kind;
  int32_t size;
  int32_t version;
} LubFileStat;

typedef struct LubIoEntry {
  LubStr name;
  LubIoKind kind;
} LubIoEntry;

typedef struct LubLoadedImage {
  bool has_pixels; LubBytes pixels;
  int32_t width;
  int32_t height;
  LubGfxPixelFormat format;
  int32_t stride;
  int32_t version;
  LubIoStatus status;
  bool has_error; LubStr error;
} LubLoadedImage;

typedef enum LubMeshSdfOp {
  LUB_MESH_SDF_OP_SPHERE = 1,
  LUB_MESH_SDF_OP_BOX = 2,
  LUB_MESH_SDF_OP_CAPSULE = 3,
  LUB_MESH_SDF_OP_TORUS = 4,
  LUB_MESH_SDF_OP_MOVE = 5,
  LUB_MESH_SDF_OP_ROTATE = 6,
  LUB_MESH_SDF_OP_SCALE = 7,
  LUB_MESH_SDF_OP_MIRROR_X = 8,
  LUB_MESH_SDF_OP_PAINT = 9,
  LUB_MESH_SDF_OP_BONE = 10,
  LUB_MESH_SDF_OP_UNION = 11,
  LUB_MESH_SDF_OP_SMIN = 12,
  LUB_MESH_SDF_OP_SUBTRACT = 13,
  LUB_MESH_SDF_OP_SSUB = 14,
  LUB_MESH_SDF_OP_INTERSECT = 15,
  LUB_MESH_SDF_OP_ROUND_CONE = 16,
  LUB_MESH_SDF_OP_ROUND_BOX = 17,
  LUB_MESH_SDF_OP_BOX_FRAME = 18,
  LUB_MESH_SDF_OP_ELLIPSOID = 19,
  LUB_MESH_SDF_OP_CAPPED_CYLINDER = 20,
  LUB_MESH_SDF_OP_CAPPED_CONE = 21,
  LUB_MESH_SDF_OP_ROUNDED_CYLINDER = 22,
  LUB_MESH_SDF_OP_CAPPED_TORUS = 23,
  LUB_MESH_SDF_OP_LINK = 24,
  LUB_MESH_SDF_OP_HEX_PRISM = 25,
  LUB_MESH_SDF_OP_TRI_PRISM = 26,
  LUB_MESH_SDF_OP_OCTAHEDRON = 27,
  LUB_MESH_SDF_OP_PYRAMID = 28,
  LUB_MESH_SDF_OP_CUT_SPHERE = 29,
  LUB_MESH_SDF_OP_SOLID_ANGLE = 30,
  LUB_MESH_SDF_OP_RHOMBUS = 31,
  LUB_MESH_SDF_OP_VESICA = 32,
  LUB_MESH_SDF_OP_MIRROR_Y = 33,
  LUB_MESH_SDF_OP_MIRROR_Z = 34,
  LUB_MESH_SDF_OP_ELONGATE = 35,
  LUB_MESH_SDF_OP_TWIST = 36,
  LUB_MESH_SDF_OP_BEND = 37,
  LUB_MESH_SDF_OP_REPEAT = 38,
  LUB_MESH_SDF_OP_ROUND = 39,
  LUB_MESH_SDF_OP_ONION = 40,
  LUB_MESH_SDF_OP_SMAX = 41,
  LUB_MESH_SDF_OP_XOR = 42,
  LUB_MESH_SDF_OP_POLAR_REPEAT = 43,
  LUB_MESH_SDF_OP_REVOLVE = 44,
  LUB_MESH_SDF_OP_EXTRUDE = 45,
  LUB_MESH_SDF_OP_DISPLACE = 46,
  LUB_MESH_SDF_OP_UNION_CHAMFER = 47,
  LUB_MESH_SDF_OP_INTERSECT_CHAMFER = 48,
  LUB_MESH_SDF_OP_SUBTRACT_CHAMFER = 49,
  LUB_MESH_SDF_OP_UNION_STAIRS = 50,
  LUB_MESH_SDF_OP_GROOVE = 51,
  LUB_MESH_SDF_OP_TONGUE = 52,
  LUB_MESH_SDF_OP_PIPE = 53,
  LUB_MESH_SDF_OP_ENGRAVE = 54,
} LubMeshSdfOp;

typedef struct LubSdfNode {
  LubMeshSdfOp op;
  int32_t a;
  int32_t b;
  const float *params; int32_t params_count;
  LubStr name;
} LubSdfNode;

typedef enum LubMeshPartKind {
  LUB_MESH_PART_KIND_TRIANGLE = 1,
  LUB_MESH_PART_KIND_QUAD = 2,
  LUB_MESH_PART_KIND_BOX = 3,
  LUB_MESH_PART_KIND_SPHERE = 4,
  LUB_MESH_PART_KIND_CYLINDER = 5,
} LubMeshPartKind;

typedef struct LubMeshPart {
  LubMeshPartKind kind;
  LubVec3 a;
  LubVec3 b;
  LubVec3 c;
  LubVec3 d;
  LubVec3 normal;
  int32_t rings;
  int32_t segs;
  LubColor color;
  float metallic;
  float roughness;
} LubMeshPart;

typedef enum LubMeshLayout {
  LUB_MESH_LAYOUT_POSITION_NORMAL = 1,
  LUB_MESH_LAYOUT_POSITION_NORMAL_UV = 2,
  LUB_MESH_LAYOUT_POSITION_NORMAL_UV_TANGENT = 3,
  LUB_MESH_LAYOUT_POSITION_NORMAL_COLOR = 4,
  LUB_MESH_LAYOUT_POSITION_NORMAL_COLOR_SKIN = 5,
} LubMeshLayout;

typedef struct LubFontMetrics {
  float ascent;
  float descent;
  float line_gap;
} LubFontMetrics;

typedef struct LubGlyphBitmap {
  int32_t width;
  int32_t height;
  int32_t offset_x;
  int32_t offset_y;
  float advance;
  const uint8_t *coverage; int32_t coverage_count;
} LubGlyphBitmap;

typedef struct LubGlyphMesh {
  LubMeshData mesh;
  float advance;
} LubGlyphMesh;

typedef struct LubHostMessage {
  LubStr topic;
  LubStr payload;
} LubHostMessage;

typedef struct LubSampleSource {
  enum {
    LUB_SAMPLE_SOURCE_FLOAT_LIST = 0,
    LUB_SAMPLE_SOURCE_BYTES = 1,
  } which;
  union {
    struct { const float *items; int32_t count; } float_list;
    LubBytes bytes;
  } of;
} LubSampleSource;

typedef struct LubSoundRef {
  int32_t id;
} LubSoundRef;

typedef struct LubDecodedAudio {
  LubBytes samples;
  int32_t channels;
  int32_t rate;
} LubDecodedAudio;

typedef struct LubAudioInfo {
  bool device;
  int32_t rate;
  int32_t voices;
  int32_t sounds;
} LubAudioInfo;

typedef struct LubTraceValue {
  LubStr site;
  LubStr text;
} LubTraceValue;

typedef struct LubInspectNode {
  LubStr path;
  LubStr name;
  LubStr text;
  LubStr type;
  LubStr id;
  int32_t count;
  bool cycle;
} LubInspectNode;

typedef struct LubInspectInstance {
  LubStr type;
  LubStr path;
  LubStr id;
} LubInspectInstance;

typedef struct LubProfileLine {
  LubStr site;
  float seconds;
  int32_t bytes;
  int32_t allocs;
} LubProfileLine;

typedef struct LubGcPause {
  float seconds;
  int32_t live_bytes;
} LubGcPause;

typedef struct LubKeptObject {
  LubStr site;
  LubStr holder;
  int32_t count;
  int32_t bytes;
} LubKeptObject;

typedef struct LubGpuPass {
  LubStr site;
  LubStr target;
  bool has_seconds; float seconds;
  int32_t draws;
} LubGpuPass;

typedef struct LubWorldOptions2d {
  int32_t version;
  LubVec2 gravity;
  float fixed_dt;
  int32_t substeps;
  int32_t max_steps;
  bool sleep;
  bool continuous;
  float hit_event_threshold;
} LubWorldOptions2d;

typedef struct LubWorldRef2d {
  int32_t id;
} LubWorldRef2d;

typedef enum LubPhys2dBodyType {
  LUB_PHYS2D_BODY_TYPE_STATIC = 0,
  LUB_PHYS2D_BODY_TYPE_KINEMATIC = 1,
  LUB_PHYS2D_BODY_TYPE_DYNAMIC = 2,
} LubPhys2dBodyType;

typedef struct LubBodyOptions2d {
  int32_t version;
  LubPhys2dBodyType type;
  LubVec2 position;
  float angle;
  LubVec2 velocity;
  float angular_velocity;
  bool awake;
  bool fixed_rotation;
  bool bullet;
  bool enabled;
  bool sleep;
  float sleep_threshold;
  float gravity_scale;
  float linear_damping;
  float angular_damping;
} LubBodyOptions2d;

typedef struct LubBodyRef2d {
  int32_t id;
} LubBodyRef2d;

typedef struct LubBoxShape2d {
  LubVec2 half_size;
  LubVec2 center;
  float angle;
} LubBoxShape2d;

typedef struct LubCircleShape2d {
  float radius;
  LubVec2 center;
} LubCircleShape2d;

typedef struct LubCapsuleShape2d {
  LubVec2 a;
  LubVec2 b;
  float radius;
} LubCapsuleShape2d;

typedef struct LubSegmentShape2d {
  LubVec2 a;
  LubVec2 b;
} LubSegmentShape2d;

typedef struct LubPolygonShape2d {
  const LubVec2 *points; int32_t points_count;
  float radius;
} LubPolygonShape2d;

typedef struct LubShape2d {
  enum {
    LUB_SHAPE2D_BOX_SHAPE2D = 0,
    LUB_SHAPE2D_CIRCLE_SHAPE2D = 1,
    LUB_SHAPE2D_CAPSULE_SHAPE2D = 2,
    LUB_SHAPE2D_SEGMENT_SHAPE2D = 3,
    LUB_SHAPE2D_POLYGON_SHAPE2D = 4,
  } which;
  union {
    LubBoxShape2d box_shape2d;
    LubCircleShape2d circle_shape2d;
    LubCapsuleShape2d capsule_shape2d;
    LubSegmentShape2d segment_shape2d;
    LubPolygonShape2d polygon_shape2d;
  } of;
} LubShape2d;

typedef struct LubCollisionFilter {
  int64_t category;
  int64_t mask;
  int32_t group;
} LubCollisionFilter;

typedef struct LubShapeOptions {
  int32_t version;
  float density;
  float friction;
  float restitution;
  LubStr tag;
  LubStr material_name;
  int32_t material_id;
  LubCollisionFilter filter;
  bool sensor;
  bool contact_events;
  bool hit_events;
  bool sensor_events;
  bool pre_solve;
} LubShapeOptions;

typedef struct LubSurfaceMaterial {
  float friction;
  float restitution;
  int32_t material_id;
} LubSurfaceMaterial;

typedef struct LubChainOptions2d {
  int32_t version;
  bool loop;
  float friction;
  float restitution;
  int32_t material_id;
  const LubSurfaceMaterial *materials; int32_t materials_count;
  LubStr tag;
  LubStr material_name;
  LubCollisionFilter filter;
  bool sensor_events;
} LubChainOptions2d;

typedef struct LubJointSpring {
  float hertz;
  float damping_ratio;
} LubJointSpring;

typedef struct LubJointLimit {
  float lower;
  float upper;
} LubJointLimit;

typedef struct LubJointMotor {
  float speed;
  float max_strength;
} LubJointMotor;

typedef struct LubDistanceJoint2d {
  float length;
  bool has_spring; LubJointSpring spring;
  bool has_limit; LubJointLimit limit;
  bool has_motor; LubJointMotor motor;
} LubDistanceJoint2d;

typedef struct LubFilterJoint2d {
  uint8_t unused;
} LubFilterJoint2d;

typedef struct LubMotorJoint2d {
  LubVec2 velocity;
  float angular_velocity;
  float max_force;
  float max_torque;
  LubJointSpring linear_spring;
  LubJointSpring angular_spring;
  float max_spring_force;
  float max_spring_torque;
} LubMotorJoint2d;

typedef struct LubPrismaticJoint2d {
  LubVec2 axis;
  bool has_spring; LubJointSpring spring;
  float target;
  bool has_limit; LubJointLimit limit;
  bool has_motor; LubJointMotor motor;
} LubPrismaticJoint2d;

typedef struct LubRevoluteJoint2d {
  bool has_spring; LubJointSpring spring;
  float target_angle;
  bool has_limit; LubJointLimit limit;
  bool has_motor; LubJointMotor motor;
} LubRevoluteJoint2d;

typedef struct LubWeldJoint2d {
  bool has_linear_spring; LubJointSpring linear_spring;
  bool has_angular_spring; LubJointSpring angular_spring;
} LubWeldJoint2d;

typedef struct LubWheelJoint2d {
  LubVec2 axis;
  bool has_spring; LubJointSpring spring;
  bool has_limit; LubJointLimit limit;
  bool has_motor; LubJointMotor motor;
} LubWheelJoint2d;

typedef struct LubJointKind2d {
  enum {
    LUB_JOINT_KIND2D_DISTANCE_JOINT2D = 0,
    LUB_JOINT_KIND2D_FILTER_JOINT2D = 1,
    LUB_JOINT_KIND2D_MOTOR_JOINT2D = 2,
    LUB_JOINT_KIND2D_PRISMATIC_JOINT2D = 3,
    LUB_JOINT_KIND2D_REVOLUTE_JOINT2D = 4,
    LUB_JOINT_KIND2D_WELD_JOINT2D = 5,
    LUB_JOINT_KIND2D_WHEEL_JOINT2D = 6,
  } which;
  union {
    LubDistanceJoint2d distance_joint2d;
    LubFilterJoint2d filter_joint2d;
    LubMotorJoint2d motor_joint2d;
    LubPrismaticJoint2d prismatic_joint2d;
    LubRevoluteJoint2d revolute_joint2d;
    LubWeldJoint2d weld_joint2d;
    LubWheelJoint2d wheel_joint2d;
  } of;
} LubJointKind2d;

typedef struct LubJointOptions2d {
  int32_t version;
  LubBodyRef2d body_a;
  LubBodyRef2d body_b;
  LubVec2 anchor_a;
  LubVec2 anchor_b;
  float rest_angle;
  bool collide_connected;
  LubJointKind2d kind;
} LubJointOptions2d;

typedef struct LubShapeView2d {
  LubStr body;
  LubStr shape;
  LubStr chain;
  LubStr tag;
  LubStr material_name;
  int32_t material_id;
  bool valid;
} LubShapeView2d;

typedef struct LubContact2d {
  LubShapeView2d a;
  LubShapeView2d b;
  LubVec2 normal;
  int32_t point_count;
  LubVec2 point;
  float separation;
} LubContact2d;

typedef struct LubMaterialValue {
  float value;
  int32_t material_id;
} LubMaterialValue;

typedef struct LubShapeRef2d {
  int32_t id;
} LubShapeRef2d;

typedef struct LubChainRef2d {
  int32_t id;
} LubChainRef2d;

typedef struct LubJointRef2d {
  int32_t id;
} LubJointRef2d;

typedef struct LubBodyState2d {
  LubVec2 position;
  float angle;
  LubVec2 velocity;
  float angular_velocity;
  bool awake;
} LubBodyState2d;

typedef struct LubMassData2d {
  float mass;
  float inertia;
  LubVec2 center;
  LubVec2 local_center;
} LubMassData2d;

typedef enum LubPhys2dJointType {
  LUB_PHYS2D_JOINT_TYPE_DISTANCE = 1,
  LUB_PHYS2D_JOINT_TYPE_FILTER = 2,
  LUB_PHYS2D_JOINT_TYPE_MOTOR = 3,
  LUB_PHYS2D_JOINT_TYPE_PRISMATIC = 4,
  LUB_PHYS2D_JOINT_TYPE_REVOLUTE = 5,
  LUB_PHYS2D_JOINT_TYPE_WELD = 6,
  LUB_PHYS2D_JOINT_TYPE_WHEEL = 7,
} LubPhys2dJointType;

typedef struct LubJointView2d {
  LubStr joint;
  LubPhys2dJointType type;
  LubStr a;
  LubStr b;
} LubJointView2d;

typedef struct LubJointInfo2d {
  LubJointView2d view;
  LubVec2 force;
  float torque;
  float linear_separation;
  float angular_separation;
  bool has_angle; float angle;
  bool has_translation; float translation;
  bool has_speed; float speed;
  bool has_length; float length;
  bool has_motor_force; float motor_force;
  bool has_motor_torque; float motor_torque;
} LubJointInfo2d;

typedef enum LubPhys2dShapeKind {
  LUB_PHYS2D_SHAPE_KIND_BOX = 1,
  LUB_PHYS2D_SHAPE_KIND_CIRCLE = 2,
  LUB_PHYS2D_SHAPE_KIND_CAPSULE = 3,
  LUB_PHYS2D_SHAPE_KIND_SEGMENT = 4,
  LUB_PHYS2D_SHAPE_KIND_POLYGON = 5,
  LUB_PHYS2D_SHAPE_KIND_CHAIN_SEGMENT = 6,
} LubPhys2dShapeKind;

typedef struct LubBounds2d {
  LubVec2 min;
  LubVec2 max;
} LubBounds2d;

typedef struct LubShapeInfo2d {
  LubShapeView2d view;
  LubPhys2dShapeKind kind;
  float density;
  float friction;
  float restitution;
  LubCollisionFilter filter;
  bool sensor;
  bool contact_events;
  bool hit_events;
  bool sensor_events;
  bool pre_solve;
  LubBounds2d bounds;
} LubShapeInfo2d;

typedef struct LubRayHit2d {
  LubShapeView2d shape;
  LubVec2 point;
  LubVec2 normal;
  float fraction;
} LubRayHit2d;

typedef struct LubWorldInfo2d {
  LubVec2 gravity;
  float fixed_dt;
  int32_t substeps;
  int32_t max_steps;
  float accumulator;
  int32_t awake_bodies;
} LubWorldInfo2d;

typedef struct LubStepInfo {
  int32_t steps;
  float alpha;
  bool dropped;
  int32_t contact_begins;
  int32_t contact_ends;
  int32_t contact_hits;
  int32_t sensor_begins;
  int32_t sensor_ends;
  int32_t body_events;
  int32_t joint_events;
} LubStepInfo;

typedef enum LubPhys2dEventKind {
  LUB_PHYS2D_EVENT_KIND_BEGIN = 0,
  LUB_PHYS2D_EVENT_KIND_END = 1,
  LUB_PHYS2D_EVENT_KIND_HIT = 2,
} LubPhys2dEventKind;

typedef struct LubContactEvent2d {
  LubShapeView2d a;
  LubShapeView2d b;
  LubVec2 point;
  LubVec2 normal;
  float approach_speed;
} LubContactEvent2d;

typedef struct LubSensorEvent2d {
  LubShapeView2d sensor;
  LubShapeView2d visitor;
} LubSensorEvent2d;

typedef struct LubBodyEvent2d {
  LubStr body;
  LubVec2 position;
  float angle;
  bool fell_asleep;
} LubBodyEvent2d;

typedef struct LubMoverPlane2d {
  LubShapeView2d shape;
  LubVec2 point;
  LubVec2 normal;
  float depth;
} LubMoverPlane2d;

typedef struct LubDebugOptions2d {
  bool shapes;
  bool joints;
  bool joint_extras;
  bool bounds;
  bool mass;
  bool contacts;
  bool graph_colors;
  bool contact_normals;
  bool contact_forces;
  bool friction_forces;
  bool islands;
  bool has_area; LubBounds2d area;
} LubDebugOptions2d;

typedef struct LubDebugSegment2d {
  LubVec2 a;
  LubVec2 b;
  LubColor color;
} LubDebugSegment2d;

typedef struct LubDebugCircle2d {
  LubVec2 center;
  float radius;
  LubColor color;
} LubDebugCircle2d;

typedef struct LubDebugCapsule2d {
  LubVec2 a;
  LubVec2 b;
  float radius;
  LubColor color;
} LubDebugCapsule2d;

typedef struct LubDebugPolygon2d {
  const LubVec2 *points; int32_t points_count;
  bool solid;
  LubColor color;
} LubDebugPolygon2d;

typedef struct LubDebugPoint2d {
  LubVec2 position;
  float size;
  LubColor color;
} LubDebugPoint2d;

typedef struct LubDebugShapes2d {
  const LubDebugSegment2d *segments; int32_t segments_count;
  const LubDebugCircle2d *circles; int32_t circles_count;
  const LubDebugCapsule2d *capsules; int32_t capsules_count;
  const LubDebugPolygon2d *polygons; int32_t polygons_count;
  const LubDebugPoint2d *points; int32_t points_count;
} LubDebugShapes2d;

typedef struct LubPhysicsProfile {
  float step;
  float pairs;
  float collide;
  float solve;
  float solver_setup;
  float constraints;
  float prepare_constraints;
  float integrate_velocities;
  float warm_start;
  float solve_impulses;
  float integrate_positions;
  float relax_impulses;
  float restitution;
  float store_impulses;
  float split_islands;
  float transforms;
  float sensor_hits;
  float joint_events;
  float hit_events;
  float refit;
  float bullets;
  float sleep_islands;
  float sensors;
} LubPhysicsProfile;

typedef struct LubPhysicsCounters {
  int32_t bodies;
  int32_t shapes;
  int32_t contacts;
  int32_t joints;
  int32_t islands;
  int32_t stack_used;
  int32_t static_tree_height;
  int32_t tree_height;
  int32_t bytes;
  int32_t tasks;
} LubPhysicsCounters;

typedef struct LubWorldOptions3d {
  int32_t version;
  LubVec3 gravity;
  float fixed_dt;
  int32_t substeps;
  int32_t max_steps;
  bool sleep;
  bool continuous;
  float hit_event_threshold;
} LubWorldOptions3d;

typedef struct LubWorldRef3d {
  int32_t id;
} LubWorldRef3d;

typedef enum LubPhys3dBodyType {
  LUB_PHYS3D_BODY_TYPE_STATIC = 0,
  LUB_PHYS3D_BODY_TYPE_KINEMATIC = 1,
  LUB_PHYS3D_BODY_TYPE_DYNAMIC = 2,
} LubPhys3dBodyType;

typedef struct LubBodyOptions3d {
  int32_t version;
  LubPhys3dBodyType type;
  LubVec3 position;
  LubQuat rotation;
  LubVec3 velocity;
  LubVec3 angular_velocity;
  bool awake;
  bool fixed_rotation;
  bool bullet;
  bool enabled;
  bool sleep;
  float sleep_threshold;
  float gravity_scale;
  float linear_damping;
  float angular_damping;
} LubBodyOptions3d;

typedef struct LubBodyRef3d {
  int32_t id;
} LubBodyRef3d;

typedef struct LubSphereShape3d {
  float radius;
  LubVec3 center;
} LubSphereShape3d;

typedef struct LubBoxShape3d {
  LubVec3 half_size;
  LubVec3 center;
  LubQuat rotation;
} LubBoxShape3d;

typedef struct LubCapsuleShape3d {
  LubVec3 a;
  LubVec3 b;
  float radius;
} LubCapsuleShape3d;

typedef struct LubCylinderShape3d {
  float height;
  float radius;
  float center_y;
  int32_t sides;
} LubCylinderShape3d;

typedef struct LubConeShape3d {
  float height;
  float bottom_radius;
  float top_radius;
  int32_t sides;
} LubConeShape3d;

typedef struct LubHullShape3d {
  const LubVec3 *points; int32_t points_count;
  int32_t max_vertices;
} LubHullShape3d;

typedef struct LubMeshShape3d {
  const LubVec3 *positions; int32_t positions_count;
  const int32_t *indices; int32_t indices_count;
  LubVec3 scale;
  bool weld_vertices;
  float weld_tolerance;
  bool median_split;
  bool identify_edges;
  const LubSurfaceMaterial *materials; int32_t materials_count;
  const int32_t *material_indices; int32_t material_indices_count;
} LubMeshShape3d;

typedef struct LubHeightFieldShape3d {
  const float *heights; int32_t heights_count;
  int32_t x_count;
  int32_t z_count;
  LubVec3 scale;
  bool clockwise_winding;
} LubHeightFieldShape3d;

typedef struct LubSolidShape3d {
  enum {
    LUB_SOLID_SHAPE3D_SPHERE_SHAPE3D = 0,
    LUB_SOLID_SHAPE3D_BOX_SHAPE3D = 1,
    LUB_SOLID_SHAPE3D_CAPSULE_SHAPE3D = 2,
  } which;
  union {
    LubSphereShape3d sphere_shape3d;
    LubBoxShape3d box_shape3d;
    LubCapsuleShape3d capsule_shape3d;
  } of;
} LubSolidShape3d;

typedef struct LubCompoundPart3d {
  LubSolidShape3d form;
  LubSurfaceMaterial material;
} LubCompoundPart3d;

typedef struct LubCompoundShape3d {
  const LubCompoundPart3d *parts; int32_t parts_count;
} LubCompoundShape3d;

typedef struct LubShape3d {
  enum {
    LUB_SHAPE3D_SPHERE_SHAPE3D = 0,
    LUB_SHAPE3D_BOX_SHAPE3D = 1,
    LUB_SHAPE3D_CAPSULE_SHAPE3D = 2,
    LUB_SHAPE3D_CYLINDER_SHAPE3D = 3,
    LUB_SHAPE3D_CONE_SHAPE3D = 4,
    LUB_SHAPE3D_HULL_SHAPE3D = 5,
    LUB_SHAPE3D_MESH_SHAPE3D = 6,
    LUB_SHAPE3D_HEIGHT_FIELD_SHAPE3D = 7,
    LUB_SHAPE3D_COMPOUND_SHAPE3D = 8,
  } which;
  union {
    LubSphereShape3d sphere_shape3d;
    LubBoxShape3d box_shape3d;
    LubCapsuleShape3d capsule_shape3d;
    LubCylinderShape3d cylinder_shape3d;
    LubConeShape3d cone_shape3d;
    LubHullShape3d hull_shape3d;
    LubMeshShape3d mesh_shape3d;
    LubHeightFieldShape3d height_field_shape3d;
    LubCompoundShape3d compound_shape3d;
  } of;
} LubShape3d;

typedef struct LubDistanceJoint3d {
  float length;
  bool has_spring; LubJointSpring spring;
  bool has_limit; LubJointLimit limit;
  bool has_motor; LubJointMotor motor;
} LubDistanceJoint3d;

typedef struct LubFilterJoint3d {
  uint8_t unused;
} LubFilterJoint3d;

typedef struct LubMotorJoint3d {
  LubVec3 velocity;
  LubVec3 angular_velocity;
  float max_force;
  float max_torque;
  LubJointSpring linear_spring;
  LubJointSpring angular_spring;
  float max_spring_force;
  float max_spring_torque;
} LubMotorJoint3d;

typedef struct LubParallelJoint3d {
  LubVec3 axis;
  LubJointSpring spring;
  float max_torque;
} LubParallelJoint3d;

typedef struct LubPrismaticJoint3d {
  LubVec3 axis;
  bool has_spring; LubJointSpring spring;
  float target;
  bool has_limit; LubJointLimit limit;
  bool has_motor; LubJointMotor motor;
} LubPrismaticJoint3d;

typedef struct LubRevoluteJoint3d {
  LubVec3 axis;
  bool has_spring; LubJointSpring spring;
  float target_angle;
  bool has_limit; LubJointLimit limit;
  bool has_motor; LubJointMotor motor;
} LubRevoluteJoint3d;

typedef struct LubSphericalJoint3d {
  LubVec3 axis;
  bool has_spring; LubJointSpring spring;
  LubQuat target_rotation;
  bool has_cone_limit; float cone_limit;
  bool has_twist_limit; LubJointLimit twist_limit;
  LubVec3 motor_velocity;
  float motor_max_torque;
} LubSphericalJoint3d;

typedef struct LubWeldJoint3d {
  bool has_linear_spring; LubJointSpring linear_spring;
  bool has_angular_spring; LubJointSpring angular_spring;
} LubWeldJoint3d;

typedef struct LubWheelSteering {
  float angle;
  LubJointSpring spring;
  float max_torque;
} LubWheelSteering;

typedef struct LubWheelJoint3d {
  LubVec3 axis;
  LubVec3 spin_axis;
  bool has_spring; LubJointSpring spring;
  bool has_limit; LubJointLimit limit;
  bool has_motor; LubJointMotor motor;
  bool has_steering; LubWheelSteering steering;
  bool has_steering_limit; LubJointLimit steering_limit;
} LubWheelJoint3d;

typedef struct LubMotionLockJoint3d {
  LubQuat rotation;
  bool linear_x;
  bool linear_y;
  bool linear_z;
  bool angular_xy;
} LubMotionLockJoint3d;

typedef struct LubJointKind3d {
  enum {
    LUB_JOINT_KIND3D_DISTANCE_JOINT3D = 0,
    LUB_JOINT_KIND3D_FILTER_JOINT3D = 1,
    LUB_JOINT_KIND3D_MOTOR_JOINT3D = 2,
    LUB_JOINT_KIND3D_PARALLEL_JOINT3D = 3,
    LUB_JOINT_KIND3D_PRISMATIC_JOINT3D = 4,
    LUB_JOINT_KIND3D_REVOLUTE_JOINT3D = 5,
    LUB_JOINT_KIND3D_SPHERICAL_JOINT3D = 6,
    LUB_JOINT_KIND3D_WELD_JOINT3D = 7,
    LUB_JOINT_KIND3D_WHEEL_JOINT3D = 8,
    LUB_JOINT_KIND3D_MOTION_LOCK_JOINT3D = 9,
  } which;
  union {
    LubDistanceJoint3d distance_joint3d;
    LubFilterJoint3d filter_joint3d;
    LubMotorJoint3d motor_joint3d;
    LubParallelJoint3d parallel_joint3d;
    LubPrismaticJoint3d prismatic_joint3d;
    LubRevoluteJoint3d revolute_joint3d;
    LubSphericalJoint3d spherical_joint3d;
    LubWeldJoint3d weld_joint3d;
    LubWheelJoint3d wheel_joint3d;
    LubMotionLockJoint3d motion_lock_joint3d;
  } of;
} LubJointKind3d;

typedef struct LubJointOptions3d {
  int32_t version;
  LubBodyRef3d body_a;
  LubBodyRef3d body_b;
  LubVec3 anchor_a;
  LubVec3 anchor_b;
  LubQuat rest_rotation;
  bool collide_connected;
  LubJointSpring constraint;
  float force_threshold;
  float torque_threshold;
  LubJointKind3d kind;
} LubJointOptions3d;

typedef struct LubShapeView3d {
  LubStr body;
  LubStr shape;
  LubStr tag;
  LubStr material_name;
  int32_t material_id;
  bool valid;
} LubShapeView3d;

typedef struct LubContact3d {
  LubShapeView3d a;
  LubShapeView3d b;
  LubVec3 normal;
  int32_t point_count;
  LubVec3 point;
  float separation;
} LubContact3d;

typedef struct LubShapeRef3d {
  int32_t id;
} LubShapeRef3d;

typedef struct LubJointRef3d {
  int32_t id;
} LubJointRef3d;

typedef struct LubBodyState3d {
  LubVec3 position;
  LubQuat rotation;
  LubVec3 velocity;
  LubVec3 angular_velocity;
  bool awake;
} LubBodyState3d;

typedef struct LubInertia3d {
  float xx;
  float yy;
  float zz;
  float xy;
  float xz;
  float yz;
} LubInertia3d;

typedef struct LubMassData3d {
  float mass;
  LubInertia3d inertia;
  LubVec3 center;
  LubVec3 local_center;
} LubMassData3d;

typedef enum LubPhys3dJointType {
  LUB_PHYS3D_JOINT_TYPE_DISTANCE = 1,
  LUB_PHYS3D_JOINT_TYPE_FILTER = 2,
  LUB_PHYS3D_JOINT_TYPE_MOTOR = 3,
  LUB_PHYS3D_JOINT_TYPE_PARALLEL = 4,
  LUB_PHYS3D_JOINT_TYPE_PRISMATIC = 5,
  LUB_PHYS3D_JOINT_TYPE_REVOLUTE = 6,
  LUB_PHYS3D_JOINT_TYPE_SPHERICAL = 7,
  LUB_PHYS3D_JOINT_TYPE_WELD = 8,
  LUB_PHYS3D_JOINT_TYPE_WHEEL = 9,
  LUB_PHYS3D_JOINT_TYPE_MOTION_LOCK = 10,
} LubPhys3dJointType;

typedef struct LubJointView3d {
  LubStr joint;
  LubPhys3dJointType type;
  LubStr a;
  LubStr b;
} LubJointView3d;

typedef struct LubJointInfo3d {
  LubJointView3d view;
  LubVec3 force;
  LubVec3 torque;
  float linear_separation;
  float angular_separation;
  bool has_angle; float angle;
  bool has_translation; float translation;
  bool has_speed; float speed;
  bool has_length; float length;
  bool has_motor_force; float motor_force;
  bool has_motor_torque; float motor_torque;
  bool has_motor_torque_vector; LubVec3 motor_torque_vector;
} LubJointInfo3d;

typedef enum LubPhys3dShapeKind {
  LUB_PHYS3D_SHAPE_KIND_SPHERE = 1,
  LUB_PHYS3D_SHAPE_KIND_BOX = 2,
  LUB_PHYS3D_SHAPE_KIND_CAPSULE = 3,
  LUB_PHYS3D_SHAPE_KIND_CYLINDER = 4,
  LUB_PHYS3D_SHAPE_KIND_CONE = 5,
  LUB_PHYS3D_SHAPE_KIND_HULL = 6,
  LUB_PHYS3D_SHAPE_KIND_MESH = 7,
  LUB_PHYS3D_SHAPE_KIND_HEIGHT_FIELD = 8,
  LUB_PHYS3D_SHAPE_KIND_COMPOUND = 9,
} LubPhys3dShapeKind;

typedef struct LubBounds3d {
  LubVec3 min;
  LubVec3 max;
} LubBounds3d;

typedef struct LubShapeInfo3d {
  LubShapeView3d view;
  LubPhys3dShapeKind kind;
  float density;
  float friction;
  float restitution;
  LubCollisionFilter filter;
  bool sensor;
  bool contact_events;
  bool hit_events;
  bool sensor_events;
  bool pre_solve;
  LubBounds3d bounds;
} LubShapeInfo3d;

typedef struct LubRayHit3d {
  LubShapeView3d shape;
  LubVec3 point;
  LubVec3 normal;
  float fraction;
  int32_t material_id;
  int32_t triangle;
  int32_t child;
} LubRayHit3d;

typedef struct LubWorldInfo3d {
  LubVec3 gravity;
  float fixed_dt;
  int32_t substeps;
  int32_t max_steps;
  float accumulator;
  int32_t awake_bodies;
} LubWorldInfo3d;

typedef enum LubPhys3dEventKind {
  LUB_PHYS3D_EVENT_KIND_BEGIN = 0,
  LUB_PHYS3D_EVENT_KIND_END = 1,
  LUB_PHYS3D_EVENT_KIND_HIT = 2,
} LubPhys3dEventKind;

typedef struct LubContactEvent3d {
  LubShapeView3d a;
  LubShapeView3d b;
  LubVec3 point;
  LubVec3 normal;
  float approach_speed;
} LubContactEvent3d;

typedef struct LubSensorEvent3d {
  LubShapeView3d sensor;
  LubShapeView3d visitor;
} LubSensorEvent3d;

typedef struct LubBodyEvent3d {
  LubStr body;
  LubVec3 position;
  LubQuat rotation;
  bool fell_asleep;
} LubBodyEvent3d;

typedef struct LubMoverPlane3d {
  LubShapeView3d shape;
  LubVec3 point;
  LubVec3 normal;
  float depth;
} LubMoverPlane3d;

// ---- App

LUB_API LubStatus lub_app_config(LubContext *ctx, const LubConfigOptions *options);
LUB_API LubStatus lub_app_quit(LubContext *ctx, int32_t code);
LUB_API LubStatus lub_app_quitting(LubContext *ctx, bool *out);
LUB_API LubStatus lub_app_exporting(LubContext *ctx, bool *out);
LUB_API LubStatus lub_app_just_loaded(LubContext *ctx, bool *out);
LUB_API LubStatus lub_app_take_error(LubContext *ctx, LubStr *out);
LUB_API LubStatus lub_app_args(LubContext *ctx, const LubStr **out, int32_t *out_count);
LUB_API LubStatus lub_app_restart(LubContext *ctx, LubAppRef app);
LUB_API LubStatus lub_app_use(LubContext *ctx, LubStr key, LubStr module, LubStr entry, LubAppRef *out);
LUB_API LubStatus lub_app_edit(LubContext *ctx, LubAppRef app, LubStr path, const LubStr *text);
LUB_API LubStatus lub_app_step(LubContext *ctx, LubAppRef app, LubTextureRef target, float dt, const LubStepInput *input, bool *out);
LUB_API LubStatus lub_app_status(LubContext *ctx, LubAppRef app, LubAppStatus *out);
LUB_API LubStatus lub_app_save(LubContext *ctx, LubAppRef app, int32_t slot, LubStr *out);
LUB_API LubStatus lub_app_load(LubContext *ctx, LubAppRef app, int32_t slot, LubStr *out);
LUB_API LubStatus lub_app_drop(LubContext *ctx, int32_t slot);
LUB_API LubStatus lub_app_saved_bytes(LubContext *ctx, int32_t *out);

// ---- Xr

LUB_API LubStatus lub_xr_active(LubContext *ctx, bool *out);
LUB_API LubStatus lub_xr_focused(LubContext *ctx, bool *out);
LUB_API LubStatus lub_xr_view(LubContext *ctx, LubXrEye eye, float near, float far, LubXrView *out);
LUB_API LubStatus lub_xr_input(LubContext *ctx, LubXrHand hand, LubXrInput *out);

// ---- Gfx

LUB_API LubStatus lub_gfx_begin_pass(LubContext *ctx, const LubPassOptions *options);
LUB_API LubStatus lub_gfx_end_pass(LubContext *ctx);
LUB_API LubStatus lub_gfx_use_shader(LubContext *ctx, LubStr key, LubStr vertex, LubStr fragment, LubShaderRef *out);
LUB_API LubStatus lub_gfx_use_shader_made(LubContext *ctx, LubStr key, LubStr vertex, LubStr fragment, int32_t version, LubShaderRef *out);
LUB_API LubStatus lub_gfx_use_compute_shader(LubContext *ctx, LubStr key, LubStr source, LubShaderRef *out);
LUB_API LubStatus lub_gfx_use_compute_shader_made(LubContext *ctx, LubStr key, LubStr source, int32_t version, LubShaderRef *out);
LUB_API LubStatus lub_gfx_use_buffer(LubContext *ctx, LubStr key, const void *data, int32_t data_count, int32_t data_size, int32_t version, LubBufferRef *out);
LUB_API LubStatus lub_gfx_use_indices(LubContext *ctx, LubStr key, const int32_t *indices, int32_t indices_count, int32_t version, LubBufferRef *out);
LUB_API LubStatus lub_gfx_use_buffer_empty(LubContext *ctx, LubStr key, int32_t bytes, LubBufferRef *out);
LUB_API LubStatus lub_gfx_use_buffer_made(LubContext *ctx, LubStr key, int32_t bytes, int32_t version, LubBufferRef *out);
LUB_API LubStatus lub_gfx_keep_buffer(LubContext *ctx, LubStr key, int32_t version, LubBufferRef *out);
LUB_API LubStatus lub_gfx_frame_data(LubContext *ctx, const void *data, int32_t data_count, int32_t data_size, LubFrameRange *out);
LUB_API LubStatus lub_gfx_frame_indices(LubContext *ctx, const int32_t *indices, int32_t indices_count, LubFrameRange *out);
LUB_API LubStatus lub_gfx_use_texture(LubContext *ctx, LubStr key, int32_t width, int32_t height, LubGfxPixelFormat format, const LubByteSource *pixels, int32_t version, const LubTextureOptions *options, LubTextureRef *out);
LUB_API LubStatus lub_gfx_use_texture_empty(LubContext *ctx, LubStr key, int32_t width, int32_t height, LubGfxPixelFormat format, const LubTextureOptions *options, LubTextureRef *out);
LUB_API LubStatus lub_gfx_keep_texture(LubContext *ctx, LubStr key, int32_t version, LubTextureRef *out);
LUB_API LubStatus lub_gfx_draw(LubContext *ctx, LubShaderRef shader, int32_t count, const LubBinding *bindings, int32_t bindings_count, const LubDrawOptions *options, int32_t instances);
LUB_API LubStatus lub_gfx_draw_made(LubContext *ctx, const LubGpuCode *corner, const LubGpuCode *pixel, int32_t count, const LubBinding *more, int32_t more_count, const LubDrawOptions *options, int32_t instances);
LUB_API LubStatus lub_gfx_dispatch(LubContext *ctx, LubShaderRef shader, int32_t x, int32_t y, int32_t z, const LubBinding *bindings, int32_t bindings_count);
LUB_API LubStatus lub_gfx_size(LubContext *ctx, int32_t *out_width, int32_t *out_height);
LUB_API LubStatus lub_gfx_request_read(LubContext *ctx, LubStr key, LubTextureRef texture, int32_t id);
LUB_API LubStatus lub_gfx_take_read(LubContext *ctx, LubStr key, LubTextureRead *out);
LUB_API LubStatus lub_gfx_pick(LubContext *ctx, LubAppRef app, LubTextureRef target, int32_t x, int32_t y);
LUB_API LubStatus lub_gfx_pick_result(LubContext *ctx, LubAppRef app, LubPickHit *out);

// ---- Input

LUB_API LubStatus lub_input_key_down(LubContext *ctx, LubKey key, bool *out);
LUB_API LubStatus lub_input_key_pressed(LubContext *ctx, LubKey key, bool *out);
LUB_API LubStatus lub_input_key_released(LubContext *ctx, LubKey key, bool *out);
LUB_API LubStatus lub_input_mouse_down(LubContext *ctx, LubMouseButton button, bool *out);
LUB_API LubStatus lub_input_mouse_pressed(LubContext *ctx, LubMouseButton button, bool *out);
LUB_API LubStatus lub_input_mouse_released(LubContext *ctx, LubMouseButton button, bool *out);
LUB_API LubStatus lub_input_mouse_pos(LubContext *ctx, LubVec2 *out);
LUB_API LubStatus lub_input_mouse_delta(LubContext *ctx, LubVec2 *out);
LUB_API LubStatus lub_input_events(LubContext *ctx, const LubInputEvent **out, int32_t *out_count);
LUB_API LubStatus lub_input_focused(LubContext *ctx, bool *out);
LUB_API LubStatus lub_input_capture_mouse(LubContext *ctx, bool captured);
LUB_API LubStatus lub_input_mouse_captured(LubContext *ctx, bool *out);
LUB_API LubStatus lub_input_gamepad_connected(LubContext *ctx, int32_t slot, bool *out);
LUB_API LubStatus lub_input_gamepad_axis(LubContext *ctx, int32_t slot, LubInputPadAxis axis, float *out);
LUB_API LubStatus lub_input_gamepad_down(LubContext *ctx, int32_t slot, LubInputPadButton button, bool *out);
LUB_API LubStatus lub_input_gamepad_pressed(LubContext *ctx, int32_t slot, LubInputPadButton button, bool *out);
LUB_API LubStatus lub_input_gamepad_released(LubContext *ctx, int32_t slot, LubInputPadButton button, bool *out);

// ---- Bytes

LUB_API LubStatus lub_bytes_at(LubContext *ctx, LubBytes bytes, int32_t index, uint8_t *out);
LUB_API LubStatus lub_bytes_to_list(LubContext *ctx, LubBytes bytes, const uint8_t **out, int32_t *out_count);

// ---- Io

LUB_API LubStatus lub_io_load_text(LubContext *ctx, LubStr path, LubLoadedText *out);
LUB_API LubStatus lub_io_load_bytes(LubContext *ctx, LubStr path, LubLoadedBytes *out);
LUB_API LubStatus lub_io_load_gltf(LubContext *ctx, LubStr path, LubLoadedGltf *out);
LUB_API LubStatus lub_io_save_text(LubContext *ctx, LubStr path, LubStr text, LubStr *out);
LUB_API LubStatus lub_io_stat(LubContext *ctx, LubStr path, LubFileStat *out);
LUB_API LubStatus lub_io_list_directory(LubContext *ctx, LubStr path, const LubIoEntry **out, int32_t *out_count);
LUB_API LubStatus lub_io_remove(LubContext *ctx, LubStr path, LubStr *out);
LUB_API LubStatus lub_io_real_path(LubContext *ctx, LubStr path, LubStr *out);

// ---- Png

LUB_API LubStatus lub_png_load(LubContext *ctx, LubStr path, LubLoadedImage *out);
LUB_API LubStatus lub_png_save(LubContext *ctx, LubStr path, const LubByteSource *pixels, int32_t width, int32_t height, int32_t stride, LubStr *out);

// ---- Mesh

LUB_API LubStatus lub_mesh_surface_nets(LubContext *ctx, const float *grid, int32_t grid_count, int32_t nx, int32_t ny, int32_t nz, float cell, LubVec3 origin, LubMeshData *out);
LUB_API LubStatus lub_mesh_sdf_mesh(LubContext *ctx, const LubSdfNode *nodes, int32_t nodes_count, int32_t root, int32_t n, float skin_k, LubMeshData *out);
LUB_API LubStatus lub_mesh_parts_mesh(LubContext *ctx, const LubMeshPart *parts, int32_t parts_count, LubMeshData *out);
LUB_API LubStatus lub_mesh_interleave(LubContext *ctx, const LubMeshData *mesh, LubMeshLayout layout, const float **out, int32_t *out_count);

// ---- Font

LUB_API LubStatus lub_font_metrics(LubContext *ctx, const LubByteSource *font, LubFontMetrics *out);
LUB_API LubStatus lub_font_glyph(LubContext *ctx, const LubByteSource *font, int32_t codepoint, float px, LubGlyphBitmap *out);
LUB_API LubStatus lub_font_glyph_mesh(LubContext *ctx, const LubByteSource *font, int32_t codepoint, float tolerance, LubGlyphMesh *out);
LUB_API LubStatus lub_font_kern(LubContext *ctx, const LubByteSource *font, int32_t left, int32_t right, float *out);

// ---- Ui

LUB_API LubStatus lub_ui_size(LubContext *ctx, float *out_width, float *out_height);
LUB_API LubStatus lub_ui_render(LubContext *ctx);
LUB_API LubStatus lub_ui_begin_window(LubContext *ctx, LubStr title, bool *out);
LUB_API LubStatus lub_ui_end_window(LubContext *ctx);
LUB_API LubStatus lub_ui_text(LubContext *ctx, LubStr text);
LUB_API LubStatus lub_ui_button(LubContext *ctx, LubStr label, bool *out);
LUB_API LubStatus lub_ui_checkbox(LubContext *ctx, LubStr label, bool value, bool *out);
LUB_API LubStatus lub_ui_slider_float(LubContext *ctx, LubStr label, float value, float min, float max, float *out);
LUB_API LubStatus lub_ui_slider_int(LubContext *ctx, LubStr label, int32_t value, int32_t min, int32_t max, int32_t *out);
LUB_API LubStatus lub_ui_drag_float(LubContext *ctx, LubStr label, float value, float speed, float min, float max, float *out);
LUB_API LubStatus lub_ui_color_edit(LubContext *ctx, LubStr label, LubColor value, LubColor *out);
LUB_API LubStatus lub_ui_separator(LubContext *ctx);
LUB_API LubStatus lub_ui_same_line(LubContext *ctx);
LUB_API LubStatus lub_ui_tree_node(LubContext *ctx, LubStr label, bool default_open, bool *out);
LUB_API LubStatus lub_ui_tree_pop(LubContext *ctx);
LUB_API LubStatus lub_ui_set_next_window(LubContext *ctx, float x, float y, float width, float height);
LUB_API LubStatus lub_ui_want_capture_mouse(LubContext *ctx, bool *out);

// ---- Host

LUB_API LubStatus lub_host_available(LubContext *ctx, bool *out);
LUB_API LubStatus lub_host_send(LubContext *ctx, LubStr topic, LubStr payload);
LUB_API LubStatus lub_host_poll(LubContext *ctx, LubHostMessage *out);

// ---- Audio

LUB_API LubStatus lub_audio_use_sound(LubContext *ctx, LubStr key, const LubSampleSource *samples, int32_t channels, int32_t rate, int32_t version, LubSoundRef *out);
LUB_API LubStatus lub_audio_keep_sound(LubContext *ctx, LubStr key, int32_t version, LubSoundRef *out);
LUB_API LubStatus lub_audio_decode(LubContext *ctx, const LubByteSource *file, LubDecodedAudio *out);
LUB_API LubStatus lub_audio_play(LubContext *ctx, LubSoundRef sound, float volume, float pitch, float pan);
LUB_API LubStatus lub_audio_voice(LubContext *ctx, LubStr key, LubSoundRef sound, float volume, float pitch, float pan, bool loop);
LUB_API LubStatus lub_audio_voice_playing(LubContext *ctx, LubStr key, bool *out);
LUB_API LubStatus lub_audio_master_volume(LubContext *ctx, float volume);
LUB_API LubStatus lub_audio_info(LubContext *ctx, LubAudioInfo *out);

// ---- Sys

LUB_API LubStatus lub_sys_is_web(LubContext *ctx, bool *out);
LUB_API LubStatus lub_sys_actual_fps(LubContext *ctx, float *out);
LUB_API LubStatus lub_sys_seconds(LubContext *ctx, float *out);
LUB_API LubStatus lub_sys_take_trace(LubContext *ctx, LubAppRef app, const LubStr **out, int32_t *out_count);
LUB_API LubStatus lub_sys_take_trace_for(LubContext *ctx, LubAppRef app, LubStr key, const LubStr **out, int32_t *out_count);
LUB_API LubStatus lub_sys_take_values(LubContext *ctx, LubAppRef app, const LubTraceValue **out, int32_t *out_count);
LUB_API LubStatus lub_sys_inspect(LubContext *ctx, LubAppRef app, LubStr path, int32_t offset, int32_t count, const LubInspectNode **out, int32_t *out_count);
LUB_API LubStatus lub_sys_inspect_instances(LubContext *ctx, LubAppRef app, int32_t max_depth, int32_t max_children, const LubInspectInstance **out, int32_t *out_count);
LUB_API LubStatus lub_sys_inspect_pin(LubContext *ctx, LubAppRef app, LubStr key, LubStr path);
LUB_API LubStatus lub_sys_inspect_pinned(LubContext *ctx, LubAppRef app, LubStr key, LubStr id, bool *out);
LUB_API LubStatus lub_sys_inspect_set(LubContext *ctx, LubAppRef app, LubStr path, LubStr text, LubStr *out);
LUB_API LubStatus lub_sys_profile_lines(LubContext *ctx, LubAppRef app, bool on);
LUB_API LubStatus lub_sys_take_profile(LubContext *ctx, LubAppRef app, const LubProfileLine **out, int32_t *out_count);
LUB_API LubStatus lub_sys_take_gc_pauses(LubContext *ctx, LubAppRef app, const LubGcPause **out, int32_t *out_count);
LUB_API LubStatus lub_sys_take_kept(LubContext *ctx, LubAppRef app, const LubKeptObject **out, int32_t *out_count);
LUB_API LubStatus lub_sys_take_gpu_passes(LubContext *ctx, LubAppRef app, const LubGpuPass **out, int32_t *out_count);

// ---- Profiler

LUB_API LubStatus lub_profiler_begin_scope(LubContext *ctx, LubStr name);
LUB_API LubStatus lub_profiler_end_scope(LubContext *ctx, LubStr name);

// ---- Phys2d

LUB_API LubStatus lub_phys2d_world(LubContext *ctx, LubStr key, const LubWorldOptions2d *options, LubWorldRef2d *out);
LUB_API LubStatus lub_phys2d_begin(LubContext *ctx, LubWorldRef2d world, bool prune);
LUB_API LubStatus lub_phys2d_body(LubContext *ctx, LubWorldRef2d world, LubStr key, const LubBodyOptions2d *options, LubBodyRef2d *out);
LUB_API LubStatus lub_phys2d_shape(LubContext *ctx, LubBodyRef2d body, LubStr key, const LubShape2d *form, const LubShapeOptions *options);
LUB_API LubStatus lub_phys2d_chain(LubContext *ctx, LubBodyRef2d body, LubStr key, const LubVec2 *points, int32_t points_count, const LubChainOptions2d *options);
LUB_API LubStatus lub_phys2d_joint(LubContext *ctx, LubWorldRef2d world, LubStr key, const LubJointOptions2d *options);
LUB_API LubStatus lub_phys2d_step(LubContext *ctx, LubWorldRef2d world, float dt, bool (*filter)(void *user, const LubShapeView2d *, const LubShapeView2d *), void *filter_user, bool (*pre_solve)(void *user, const LubContact2d *), void *pre_solve_user, float (*friction)(void *user, LubMaterialValue, LubMaterialValue), void *friction_user, float (*restitution)(void *user, LubMaterialValue, LubMaterialValue), void *restitution_user);
LUB_API LubStatus lub_phys2d_find_body(LubContext *ctx, LubWorldRef2d world, LubStr key, LubBodyRef2d *out);
LUB_API LubStatus lub_phys2d_find_shape(LubContext *ctx, LubBodyRef2d body, LubStr key, LubShapeRef2d *out);
LUB_API LubStatus lub_phys2d_find_chain(LubContext *ctx, LubBodyRef2d body, LubStr key, LubChainRef2d *out);
LUB_API LubStatus lub_phys2d_find_joint(LubContext *ctx, LubWorldRef2d world, LubStr key, LubJointRef2d *out);
LUB_API LubStatus lub_phys2d_body_state(LubContext *ctx, LubBodyRef2d body, LubBodyState2d *out);
LUB_API LubStatus lub_phys2d_mass(LubContext *ctx, LubBodyRef2d body, LubMassData2d *out);
LUB_API LubStatus lub_phys2d_world_point(LubContext *ctx, LubBodyRef2d body, LubVec2 point, LubVec2 *out);
LUB_API LubStatus lub_phys2d_local_point(LubContext *ctx, LubBodyRef2d body, LubVec2 point, LubVec2 *out);
LUB_API LubStatus lub_phys2d_velocity_at(LubContext *ctx, LubBodyRef2d body, LubVec2 point, LubVec2 *out);
LUB_API LubStatus lub_phys2d_body_shapes(LubContext *ctx, LubBodyRef2d body, const LubShapeView2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_body_joints(LubContext *ctx, LubBodyRef2d body, const LubJointView2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_body_contacts(LubContext *ctx, LubBodyRef2d body, const LubContact2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_chain_segments(LubContext *ctx, LubChainRef2d chain, const LubShapeView2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_joint_info(LubContext *ctx, LubJointRef2d joint, LubJointInfo2d *out);
LUB_API LubStatus lub_phys2d_shape_info(LubContext *ctx, LubShapeRef2d shape, LubShapeInfo2d *out);
LUB_API LubStatus lub_phys2d_shape_test_point(LubContext *ctx, LubShapeRef2d shape, LubVec2 point, bool *out);
LUB_API LubStatus lub_phys2d_shape_closest_point(LubContext *ctx, LubShapeRef2d shape, LubVec2 point, LubVec2 *out);
LUB_API LubStatus lub_phys2d_shape_raycast(LubContext *ctx, LubShapeRef2d shape, LubVec2 from, LubVec2 translation, LubRayHit2d *out);
LUB_API LubStatus lub_phys2d_world_info(LubContext *ctx, LubWorldRef2d world, LubWorldInfo2d *out);
LUB_API LubStatus lub_phys2d_step_info(LubContext *ctx, LubWorldRef2d world, LubStepInfo *out);
LUB_API LubStatus lub_phys2d_contacts(LubContext *ctx, LubWorldRef2d world, LubPhys2dEventKind kind, const LubContactEvent2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_sensors(LubContext *ctx, LubWorldRef2d world, LubPhys2dEventKind kind, const LubSensorEvent2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_body_events(LubContext *ctx, LubWorldRef2d world, const LubBodyEvent2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_raycast(LubContext *ctx, LubWorldRef2d world, LubVec2 from, LubVec2 translation, LubCollisionFilter filter, LubRayHit2d *out);
LUB_API LubStatus lub_phys2d_raycast_all(LubContext *ctx, LubWorldRef2d world, LubVec2 from, LubVec2 translation, LubCollisionFilter filter, const LubRayHit2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_shape_cast(LubContext *ctx, LubWorldRef2d world, const LubShape2d *form, LubVec2 translation, LubCollisionFilter filter, LubRayHit2d *out);
LUB_API LubStatus lub_phys2d_shape_cast_all(LubContext *ctx, LubWorldRef2d world, const LubShape2d *form, LubVec2 translation, LubCollisionFilter filter, const LubRayHit2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_overlap_bounds(LubContext *ctx, LubWorldRef2d world, LubBounds2d bounds, LubCollisionFilter filter, const LubShapeView2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_cast_mover(LubContext *ctx, LubWorldRef2d world, LubCapsuleShape2d mover, LubVec2 translation, LubCollisionFilter filter, float *out);
LUB_API LubStatus lub_phys2d_collide_mover(LubContext *ctx, LubWorldRef2d world, LubCapsuleShape2d mover, LubCollisionFilter filter, const LubMoverPlane2d **out, int32_t *out_count);
LUB_API LubStatus lub_phys2d_explode(LubContext *ctx, LubWorldRef2d world, LubVec2 position, float radius, float falloff, float impulse_per_length, int64_t mask);
LUB_API LubStatus lub_phys2d_debug(LubContext *ctx, LubWorldRef2d world, const LubDebugOptions2d *options, LubDebugShapes2d *out);
LUB_API LubStatus lub_phys2d_profile(LubContext *ctx, LubWorldRef2d world, LubPhysicsProfile *out);
LUB_API LubStatus lub_phys2d_counters(LubContext *ctx, LubWorldRef2d world, LubPhysicsCounters *out);
LUB_API LubStatus lub_phys2d_add_force(LubContext *ctx, LubBodyRef2d body, LubVec2 force, bool wake);
LUB_API LubStatus lub_phys2d_add_force_at(LubContext *ctx, LubBodyRef2d body, LubVec2 force, LubVec2 point, bool wake);
LUB_API LubStatus lub_phys2d_add_impulse(LubContext *ctx, LubBodyRef2d body, LubVec2 impulse, bool wake);
LUB_API LubStatus lub_phys2d_add_impulse_at(LubContext *ctx, LubBodyRef2d body, LubVec2 impulse, LubVec2 point, bool wake);
LUB_API LubStatus lub_phys2d_add_torque(LubContext *ctx, LubBodyRef2d body, float torque, bool wake);
LUB_API LubStatus lub_phys2d_add_angular_impulse(LubContext *ctx, LubBodyRef2d body, float impulse, bool wake);
LUB_API LubStatus lub_phys2d_set_velocity(LubContext *ctx, LubBodyRef2d body, LubVec2 velocity, float angular_velocity, bool wake);
LUB_API LubStatus lub_phys2d_teleport(LubContext *ctx, LubBodyRef2d body, LubVec2 position, float angle, bool wake);
LUB_API LubStatus lub_phys2d_set_target(LubContext *ctx, LubBodyRef2d body, LubVec2 position, float angle, float seconds, bool wake);
LUB_API LubStatus lub_phys2d_set_mass(LubContext *ctx, LubBodyRef2d body, float mass, float inertia, LubVec2 center, bool wake);

// ---- Phys3d

LUB_API LubStatus lub_phys3d_world(LubContext *ctx, LubStr key, const LubWorldOptions3d *options, LubWorldRef3d *out);
LUB_API LubStatus lub_phys3d_begin(LubContext *ctx, LubWorldRef3d world, bool prune);
LUB_API LubStatus lub_phys3d_body(LubContext *ctx, LubWorldRef3d world, LubStr key, const LubBodyOptions3d *options, LubBodyRef3d *out);
LUB_API LubStatus lub_phys3d_shape(LubContext *ctx, LubBodyRef3d body, LubStr key, const LubShape3d *form, const LubShapeOptions *options);
LUB_API LubStatus lub_phys3d_joint(LubContext *ctx, LubWorldRef3d world, LubStr key, const LubJointOptions3d *options);
LUB_API LubStatus lub_phys3d_step(LubContext *ctx, LubWorldRef3d world, float dt, bool (*filter)(void *user, const LubShapeView3d *, const LubShapeView3d *), void *filter_user, bool (*pre_solve)(void *user, const LubContact3d *), void *pre_solve_user, float (*friction)(void *user, LubMaterialValue, LubMaterialValue), void *friction_user, float (*restitution)(void *user, LubMaterialValue, LubMaterialValue), void *restitution_user);
LUB_API LubStatus lub_phys3d_find_body(LubContext *ctx, LubWorldRef3d world, LubStr key, LubBodyRef3d *out);
LUB_API LubStatus lub_phys3d_find_shape(LubContext *ctx, LubBodyRef3d body, LubStr key, LubShapeRef3d *out);
LUB_API LubStatus lub_phys3d_find_joint(LubContext *ctx, LubWorldRef3d world, LubStr key, LubJointRef3d *out);
LUB_API LubStatus lub_phys3d_body_state(LubContext *ctx, LubBodyRef3d body, LubBodyState3d *out);
LUB_API LubStatus lub_phys3d_mass(LubContext *ctx, LubBodyRef3d body, LubMassData3d *out);
LUB_API LubStatus lub_phys3d_world_point(LubContext *ctx, LubBodyRef3d body, LubVec3 point, LubVec3 *out);
LUB_API LubStatus lub_phys3d_local_point(LubContext *ctx, LubBodyRef3d body, LubVec3 point, LubVec3 *out);
LUB_API LubStatus lub_phys3d_velocity_at(LubContext *ctx, LubBodyRef3d body, LubVec3 point, LubVec3 *out);
LUB_API LubStatus lub_phys3d_body_shapes(LubContext *ctx, LubBodyRef3d body, const LubShapeView3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_body_joints(LubContext *ctx, LubBodyRef3d body, const LubJointView3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_body_contacts(LubContext *ctx, LubBodyRef3d body, const LubContact3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_joint_info(LubContext *ctx, LubJointRef3d joint, LubJointInfo3d *out);
LUB_API LubStatus lub_phys3d_shape_info(LubContext *ctx, LubShapeRef3d shape, LubShapeInfo3d *out);
LUB_API LubStatus lub_phys3d_shape_closest_point(LubContext *ctx, LubShapeRef3d shape, LubVec3 point, LubVec3 *out);
LUB_API LubStatus lub_phys3d_shape_raycast(LubContext *ctx, LubShapeRef3d shape, LubVec3 from, LubVec3 translation, LubRayHit3d *out);
LUB_API LubStatus lub_phys3d_world_info(LubContext *ctx, LubWorldRef3d world, LubWorldInfo3d *out);
LUB_API LubStatus lub_phys3d_step_info(LubContext *ctx, LubWorldRef3d world, LubStepInfo *out);
LUB_API LubStatus lub_phys3d_contacts(LubContext *ctx, LubWorldRef3d world, LubPhys3dEventKind kind, const LubContactEvent3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_sensors(LubContext *ctx, LubWorldRef3d world, LubPhys3dEventKind kind, const LubSensorEvent3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_body_events(LubContext *ctx, LubWorldRef3d world, const LubBodyEvent3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_joint_events(LubContext *ctx, LubWorldRef3d world, const LubJointView3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_raycast(LubContext *ctx, LubWorldRef3d world, LubVec3 from, LubVec3 translation, LubCollisionFilter filter, LubRayHit3d *out);
LUB_API LubStatus lub_phys3d_raycast_all(LubContext *ctx, LubWorldRef3d world, LubVec3 from, LubVec3 translation, LubCollisionFilter filter, const LubRayHit3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_shape_cast(LubContext *ctx, LubWorldRef3d world, const LubSolidShape3d *form, LubVec3 translation, LubCollisionFilter filter, LubRayHit3d *out);
LUB_API LubStatus lub_phys3d_shape_cast_all(LubContext *ctx, LubWorldRef3d world, const LubSolidShape3d *form, LubVec3 translation, LubCollisionFilter filter, const LubRayHit3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_overlap_bounds(LubContext *ctx, LubWorldRef3d world, LubBounds3d bounds, LubCollisionFilter filter, const LubShapeView3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_overlap_shape(LubContext *ctx, LubWorldRef3d world, const LubSolidShape3d *form, LubCollisionFilter filter, const LubShapeView3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_cast_mover(LubContext *ctx, LubWorldRef3d world, LubCapsuleShape3d mover, LubVec3 translation, LubCollisionFilter filter, float *out);
LUB_API LubStatus lub_phys3d_collide_mover(LubContext *ctx, LubWorldRef3d world, LubCapsuleShape3d mover, LubCollisionFilter filter, const LubMoverPlane3d **out, int32_t *out_count);
LUB_API LubStatus lub_phys3d_profile(LubContext *ctx, LubWorldRef3d world, LubPhysicsProfile *out);
LUB_API LubStatus lub_phys3d_counters(LubContext *ctx, LubWorldRef3d world, LubPhysicsCounters *out);
LUB_API LubStatus lub_phys3d_add_force(LubContext *ctx, LubBodyRef3d body, LubVec3 force, bool wake);
LUB_API LubStatus lub_phys3d_add_force_at(LubContext *ctx, LubBodyRef3d body, LubVec3 force, LubVec3 point, bool wake);
LUB_API LubStatus lub_phys3d_add_impulse(LubContext *ctx, LubBodyRef3d body, LubVec3 impulse, bool wake);
LUB_API LubStatus lub_phys3d_add_impulse_at(LubContext *ctx, LubBodyRef3d body, LubVec3 impulse, LubVec3 point, bool wake);
LUB_API LubStatus lub_phys3d_add_torque(LubContext *ctx, LubBodyRef3d body, LubVec3 torque, bool wake);
LUB_API LubStatus lub_phys3d_add_angular_impulse(LubContext *ctx, LubBodyRef3d body, LubVec3 impulse, bool wake);
LUB_API LubStatus lub_phys3d_set_velocity(LubContext *ctx, LubBodyRef3d body, LubVec3 velocity, LubVec3 angular_velocity, bool wake);
LUB_API LubStatus lub_phys3d_teleport(LubContext *ctx, LubBodyRef3d body, LubVec3 position, LubQuat rotation, bool wake);
LUB_API LubStatus lub_phys3d_set_target(LubContext *ctx, LubBodyRef3d body, LubVec3 position, LubQuat rotation, float seconds, bool wake);

// ---- Vorbis

LUB_API LubStatus lubx_vorbis_decode(LubContext *ctx, const LubByteSource *file, LubDecodedAudio *out);
LUB_API LubStatus lubx_vorbis_use_sound(LubContext *ctx, LubStr key, const LubByteSource *file, int32_t version, LubSoundRef *out);

#ifdef __cplusplus
}
#endif
