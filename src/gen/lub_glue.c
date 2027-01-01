// clang-format off
// Written by tools/lub-gen; scripts/gen-api.sh writes it again.
// The functions of the engine as a program calls them. The rules for the memory of a program are in src/tcs-runtime/tcs.h.
#include "../api_internal.h"
#include "../lub_glue.h"
#include "../tcs-runtime/tcs.h"
#include <assert.h>
#include <string.h>

static LubStr text(const TcsString *from) {
  return (LubStr){from->bytes, from->count};
}

static TcsString *string(TcsHeap *heap, LubStr from) {
  return tcs_string(heap, from.ptr, from.len);
}

static void *room(LubContext *ctx, int32_t count, size_t size) {
  return lub_api_frame_memory(lub_api_app(ctx), (size_t)count * size);
}

// Whether a value lies in memory as the same numbers in every way to run a
// game. .NET puts the parts of a tuple in an order of its own.
static bool is_numbers(const TcsType *type) {
  if (type->kind == TCS_BYTE || type->kind == TCS_INT || type->kind == TCS_LONG ||
      type->kind == TCS_FLOAT || type->kind == TCS_DOUBLE || type->kind == TCS_ENUM)
    return true;
  if (type->kind != TCS_VALUE || type->name[0] == '(')
    return false;
  for (int32_t i = 0; i < type->member_count; i++)
    if (!is_numbers(type->members[i].type))
      return false;
  return true;
}

static bool done(TcsHeap *heap, LubContext *ctx, LubStatus status) {
  if (status == LUB_ERROR)
    tcs_stop(heap, "%s", lub_last_error(ctx));
  return status == LUB_OK;
}

// A Func of the program while a function of the engine may call it.
typedef struct Callback {
  TcsHeap *heap;
  TcsFunc *func;
} Callback;
typedef struct { int32_t has; float value; } G_Maybe_float;
typedef struct { TcsString * backend; int32_t width; int32_t height; G_Maybe_float max_pixel_density; int32_t resource_sweep_after_frames; int32_t readback_depth; bool readback_fixed_latency; } G_ConfigOptions;
typedef struct { int32_t has; LubVec2 value; } G_Maybe_Vec2;
typedef struct { int32_t has; int32_t value; } G_Maybe_int;
typedef struct { bool keyboard; bool mouse; bool gamepad; G_Maybe_Vec2 mouse_at; TcsList * events; bool xr; TcsList * eyes; G_Maybe_int keep; G_Maybe_int replay; } G_StepInput;
typedef struct { int32_t which; union { LubKeyDownEvent key_down_event; LubKeyUpEvent key_up_event; LubMouseDownEvent mouse_down_event; LubMouseUpEvent mouse_up_event; LubMouseMoveEvent mouse_move_event; LubMouseWheelEvent mouse_wheel_event; LubWindowResizeEvent window_resize_event; } of; } G_InputEvent;
typedef struct { bool running; int32_t reloads; int32_t restarts; TcsList * build_errors; TcsList * reload_notes; G_Maybe_int exit_code; } G_AppStatus;
typedef struct { TcsString * path; int32_t line; int32_t column; TcsString * text; } G_BuildError;
typedef struct { TcsString * path; int32_t more; TcsString * declared; TcsString * text; } G_ReloadNote;
typedef struct { int32_t has; LubXrView value; } G_Maybe_XrView;
typedef struct { int32_t has; LubXrPose value; } G_Maybe_XrPose;
typedef struct { bool active; LubVec2 stick; float trigger; float grip; bool primary; bool secondary; bool menu; bool stick_click; G_Maybe_XrPose aim_pose; G_Maybe_XrPose grip_pose; } G_XrInput;
typedef struct { int32_t has; G_XrInput value; } G_Maybe_XrInput;
typedef struct { int32_t has; LubTextureRef value; } G_Maybe_TextureRef;
typedef struct { G_Maybe_TextureRef target; LubColor clear_color; TcsList * extra_targets; G_Maybe_TextureRef depth_target; float clear_depth; LubGfxLoadAction load; } G_PassOptions;
typedef struct { int32_t has; LubBufferRef value; } G_Maybe_BufferRef;
typedef struct { int32_t which; union { TcsList * byte_list; LubBytes bytes; } of; } G_ByteSource;
typedef struct { LubGfxFilter filter; LubGfxWrap wrap; bool target; bool storage; } G_TextureOptions;
typedef struct { int32_t which; union { float float_; LubVec2 vec2; LubVec3 vec3; LubVec4 vec4; LubColor color; LubMat4 mat4; TcsList * float_list; LubTextureRef texture_ref; LubBufferRef buffer_ref; LubFrameRange frame_range; } of; } G_BindingValue;
typedef struct { TcsString * name; G_BindingValue value; } G_Binding;
typedef struct { int32_t has; LubBlend value; } G_Maybe_Blend;
typedef struct { G_Maybe_Blend blend; LubGfxCull cull; LubGfxPrimitive primitive; bool depth; bool depth_write; } G_DrawOptions;
typedef struct { TcsString * key; TcsString * text; int32_t version; TcsList * words; TcsList * bindings; } G_GpuCode;
typedef struct { int32_t has; LubTextureRead value; } G_Maybe_TextureRead;
typedef struct { int32_t draw; TcsList * callers; } G_PickHit;
typedef struct { int32_t has; G_PickHit value; } G_Maybe_PickHit;
typedef struct { TcsString * site; TcsString * self; } G_PickCaller;
typedef struct { TcsString * text; int32_t version; LubIoStatus status; TcsString * error; } G_LoadedText;
typedef struct { int32_t has; LubBytes value; } G_Maybe_Bytes;
typedef struct { G_Maybe_Bytes data; int32_t version; LubIoStatus status; TcsString * error; } G_LoadedBytes;
typedef struct { TcsList * primitives; int32_t version; LubIoStatus status; TcsString * error; } G_LoadedGltf;
typedef struct { TcsList * positions; TcsList * normals; TcsList * indices; TcsList * uvs; TcsList * tangents; TcsList * colors; TcsList * metal_rough; TcsList * joints; TcsList * weights; TcsList * bones; LubVec3 bounds_min; LubVec3 bounds_max; float cell; } G_MeshData;
typedef struct { TcsString * name; LubColor base_color; float metallic; float roughness; float normal_scale; LubGltfAlphaMode alpha_mode; float alpha_cutoff; bool double_sided; TcsString * base_color_path; TcsString * metallic_roughness_path; TcsString * normal_path; } G_GltfMaterial;
typedef struct { int32_t has; G_GltfMaterial value; } G_Maybe_GltfMaterial;
typedef struct { G_MeshData * mesh; int32_t material_index; G_Maybe_GltfMaterial material; } G_GltfPrimitive;
typedef struct { TcsString * name; LubVec3 pivot; } G_SdfBone;
typedef struct { TcsString * name; LubIoKind kind; } G_IoEntry;
typedef struct { G_Maybe_Bytes pixels; int32_t width; int32_t height; LubGfxPixelFormat format; int32_t stride; int32_t version; LubIoStatus status; TcsString * error; } G_LoadedImage;
typedef struct { LubMeshSdfOp op; int32_t a; int32_t b; TcsList * params; TcsString * name; } G_SdfNode;
typedef struct { int32_t has; LubFontMetrics value; } G_Maybe_FontMetrics;
typedef struct { int32_t width; int32_t height; int32_t offset_x; int32_t offset_y; float advance; TcsList * coverage; } G_GlyphBitmap;
typedef struct { int32_t has; G_GlyphBitmap value; } G_Maybe_GlyphBitmap;
typedef struct { G_MeshData * mesh; float advance; } G_GlyphMesh;
typedef struct { int32_t has; G_GlyphMesh value; } G_Maybe_GlyphMesh;
typedef struct { TcsString * topic; TcsString * payload; } G_HostMessage;
typedef struct { int32_t has; G_HostMessage value; } G_Maybe_HostMessage;
typedef struct { int32_t which; union { TcsList * float_list; LubBytes bytes; } of; } G_SampleSource;
typedef struct { int32_t has; LubSoundRef value; } G_Maybe_SoundRef;
typedef struct { int32_t has; LubDecodedAudio value; } G_Maybe_DecodedAudio;
typedef struct { TcsString * site; TcsString * text; } G_TraceValue;
typedef struct { TcsString * path; TcsString * name; TcsString * text; TcsString * type; TcsString * id; int32_t count; bool cycle; } G_InspectNode;
typedef struct { TcsString * type; TcsString * path; TcsString * id; } G_InspectInstance;
typedef struct { TcsString * site; float seconds; int32_t bytes; int32_t allocs; } G_ProfileLine;
typedef struct { TcsString * site; TcsString * holder; int32_t count; int32_t bytes; } G_KeptObject;
typedef struct { TcsString * site; TcsString * target; G_Maybe_float seconds; int32_t draws; } G_GpuPass;
typedef struct { int32_t version; LubVec2 gravity; float fixed_dt; int32_t substeps; int32_t max_steps; bool sleep; bool continuous; float hit_event_threshold; } G_WorldOptions2d;
typedef struct { int32_t version; LubPhys2dBodyType type; LubVec2 position; float angle; LubVec2 velocity; float angular_velocity; bool awake; bool fixed_rotation; bool bullet; bool enabled; bool sleep; float sleep_threshold; float gravity_scale; float linear_damping; float angular_damping; } G_BodyOptions2d;
typedef struct { LubVec2 half_size; LubVec2 center; float angle; } G_BoxShape2d;
typedef struct { float radius; LubVec2 center; } G_CircleShape2d;
typedef struct { TcsList * points; float radius; } G_PolygonShape2d;
typedef struct { int32_t which; union { G_BoxShape2d * box_shape2d; G_CircleShape2d * circle_shape2d; LubCapsuleShape2d capsule_shape2d; LubSegmentShape2d segment_shape2d; G_PolygonShape2d polygon_shape2d; } of; } G_Shape2d;
typedef struct { int32_t version; float density; float friction; float restitution; TcsString * tag; TcsString * material_name; int32_t material_id; LubCollisionFilter filter; bool sensor; bool contact_events; bool hit_events; bool sensor_events; bool pre_solve; } G_ShapeOptions;
typedef struct { int32_t version; bool loop; float friction; float restitution; int32_t material_id; TcsList * materials; TcsString * tag; TcsString * material_name; LubCollisionFilter filter; bool sensor_events; } G_ChainOptions2d;
typedef struct { int32_t has; LubJointSpring value; } G_Maybe_JointSpring;
typedef struct { int32_t has; LubJointLimit value; } G_Maybe_JointLimit;
typedef struct { int32_t has; LubJointMotor value; } G_Maybe_JointMotor;
typedef struct { float length; G_Maybe_JointSpring spring; G_Maybe_JointLimit limit; G_Maybe_JointMotor motor; } G_DistanceJoint2d;
typedef struct { LubVec2 velocity; float angular_velocity; float max_force; float max_torque; LubJointSpring linear_spring; LubJointSpring angular_spring; float max_spring_force; float max_spring_torque; } G_MotorJoint2d;
typedef struct { LubVec2 axis; G_Maybe_JointSpring spring; float target; G_Maybe_JointLimit limit; G_Maybe_JointMotor motor; } G_PrismaticJoint2d;
typedef struct { G_Maybe_JointSpring spring; float target_angle; G_Maybe_JointLimit limit; G_Maybe_JointMotor motor; } G_RevoluteJoint2d;
typedef struct { G_Maybe_JointSpring linear_spring; G_Maybe_JointSpring angular_spring; } G_WeldJoint2d;
typedef struct { LubVec2 axis; G_Maybe_JointSpring spring; G_Maybe_JointLimit limit; G_Maybe_JointMotor motor; } G_WheelJoint2d;
typedef struct { int32_t which; union { G_DistanceJoint2d * distance_joint2d; LubFilterJoint2d filter_joint2d; G_MotorJoint2d * motor_joint2d; G_PrismaticJoint2d * prismatic_joint2d; G_RevoluteJoint2d * revolute_joint2d; G_WeldJoint2d * weld_joint2d; G_WheelJoint2d * wheel_joint2d; } of; } G_JointKind2d;
typedef struct { int32_t version; LubBodyRef2d body_a; LubBodyRef2d body_b; LubVec2 anchor_a; LubVec2 anchor_b; float rest_angle; bool collide_connected; G_JointKind2d kind; } G_JointOptions2d;
typedef struct { TcsString * body; TcsString * shape; TcsString * chain; TcsString * tag; TcsString * material_name; int32_t material_id; bool valid; } G_ShapeView2d;
typedef struct { G_ShapeView2d a; G_ShapeView2d b; LubVec2 normal; int32_t point_count; LubVec2 point; float separation; } G_Contact2d;
typedef struct { int32_t has; LubBodyRef2d value; } G_Maybe_BodyRef2d;
typedef struct { int32_t has; LubShapeRef2d value; } G_Maybe_ShapeRef2d;
typedef struct { int32_t has; LubChainRef2d value; } G_Maybe_ChainRef2d;
typedef struct { int32_t has; LubJointRef2d value; } G_Maybe_JointRef2d;
typedef struct { TcsString * joint; LubPhys2dJointType type; TcsString * a; TcsString * b; } G_JointView2d;
typedef struct { G_JointView2d view; LubVec2 force; float torque; float linear_separation; float angular_separation; G_Maybe_float angle; G_Maybe_float translation; G_Maybe_float speed; G_Maybe_float length; G_Maybe_float motor_force; G_Maybe_float motor_torque; } G_JointInfo2d;
typedef struct { G_ShapeView2d view; LubPhys2dShapeKind kind; float density; float friction; float restitution; LubCollisionFilter filter; bool sensor; bool contact_events; bool hit_events; bool sensor_events; bool pre_solve; LubBounds2d bounds; } G_ShapeInfo2d;
typedef struct { G_ShapeView2d shape; LubVec2 point; LubVec2 normal; float fraction; } G_RayHit2d;
typedef struct { int32_t has; G_RayHit2d value; } G_Maybe_RayHit2d;
typedef struct { G_ShapeView2d a; G_ShapeView2d b; LubVec2 point; LubVec2 normal; float approach_speed; } G_ContactEvent2d;
typedef struct { G_ShapeView2d sensor; G_ShapeView2d visitor; } G_SensorEvent2d;
typedef struct { TcsString * body; LubVec2 position; float angle; bool fell_asleep; } G_BodyEvent2d;
typedef struct { G_ShapeView2d shape; LubVec2 point; LubVec2 normal; float depth; } G_MoverPlane2d;
typedef struct { int32_t has; LubBounds2d value; } G_Maybe_Bounds2d;
typedef struct { bool shapes; bool joints; bool joint_extras; bool bounds; bool mass; bool contacts; bool graph_colors; bool contact_normals; bool contact_forces; bool friction_forces; bool islands; G_Maybe_Bounds2d area; } G_DebugOptions2d;
typedef struct { TcsList * segments; TcsList * circles; TcsList * capsules; TcsList * polygons; TcsList * points; } G_DebugShapes2d;
typedef struct { TcsList * points; bool solid; LubColor color; } G_DebugPolygon2d;
typedef struct { int32_t version; LubVec3 gravity; float fixed_dt; int32_t substeps; int32_t max_steps; bool sleep; bool continuous; float hit_event_threshold; } G_WorldOptions3d;
typedef struct { int32_t version; LubPhys3dBodyType type; LubVec3 position; LubQuat rotation; LubVec3 velocity; LubVec3 angular_velocity; bool awake; bool fixed_rotation; bool bullet; bool enabled; bool sleep; float sleep_threshold; float gravity_scale; float linear_damping; float angular_damping; } G_BodyOptions3d;
typedef struct { float radius; LubVec3 center; } G_SphereShape3d;
typedef struct { LubVec3 half_size; LubVec3 center; LubQuat rotation; } G_BoxShape3d;
typedef struct { float height; float radius; float center_y; int32_t sides; } G_CylinderShape3d;
typedef struct { float height; float bottom_radius; float top_radius; int32_t sides; } G_ConeShape3d;
typedef struct { TcsList * points; int32_t max_vertices; } G_HullShape3d;
typedef struct { TcsList * positions; TcsList * indices; LubVec3 scale; bool weld_vertices; float weld_tolerance; bool median_split; bool identify_edges; TcsList * materials; TcsList * material_indices; } G_MeshShape3d;
typedef struct { TcsList * heights; int32_t x_count; int32_t z_count; LubVec3 scale; bool clockwise_winding; } G_HeightFieldShape3d;
typedef struct { TcsList * parts; } G_CompoundShape3d;
typedef struct { int32_t which; union { G_SphereShape3d * sphere_shape3d; G_BoxShape3d * box_shape3d; LubCapsuleShape3d capsule_shape3d; G_CylinderShape3d * cylinder_shape3d; G_ConeShape3d * cone_shape3d; G_HullShape3d * hull_shape3d; G_MeshShape3d * mesh_shape3d; G_HeightFieldShape3d * height_field_shape3d; G_CompoundShape3d compound_shape3d; } of; } G_Shape3d;
typedef struct { int32_t which; union { G_SphereShape3d * sphere_shape3d; G_BoxShape3d * box_shape3d; LubCapsuleShape3d capsule_shape3d; } of; } G_SolidShape3d;
typedef struct { G_SolidShape3d form; LubSurfaceMaterial material; } G_CompoundPart3d;
typedef struct { float length; G_Maybe_JointSpring spring; G_Maybe_JointLimit limit; G_Maybe_JointMotor motor; } G_DistanceJoint3d;
typedef struct { LubVec3 velocity; LubVec3 angular_velocity; float max_force; float max_torque; LubJointSpring linear_spring; LubJointSpring angular_spring; float max_spring_force; float max_spring_torque; } G_MotorJoint3d;
typedef struct { LubVec3 axis; LubJointSpring spring; float max_torque; } G_ParallelJoint3d;
typedef struct { LubVec3 axis; G_Maybe_JointSpring spring; float target; G_Maybe_JointLimit limit; G_Maybe_JointMotor motor; } G_PrismaticJoint3d;
typedef struct { LubVec3 axis; G_Maybe_JointSpring spring; float target_angle; G_Maybe_JointLimit limit; G_Maybe_JointMotor motor; } G_RevoluteJoint3d;
typedef struct { LubVec3 axis; G_Maybe_JointSpring spring; LubQuat target_rotation; G_Maybe_float cone_limit; G_Maybe_JointLimit twist_limit; LubVec3 motor_velocity; float motor_max_torque; } G_SphericalJoint3d;
typedef struct { G_Maybe_JointSpring linear_spring; G_Maybe_JointSpring angular_spring; } G_WeldJoint3d;
typedef struct { int32_t has; LubWheelSteering value; } G_Maybe_WheelSteering;
typedef struct { LubVec3 axis; LubVec3 spin_axis; G_Maybe_JointSpring spring; G_Maybe_JointLimit limit; G_Maybe_JointMotor motor; G_Maybe_WheelSteering steering; G_Maybe_JointLimit steering_limit; } G_WheelJoint3d;
typedef struct { LubQuat rotation; bool linear_x; bool linear_y; bool linear_z; bool angular_xy; } G_MotionLockJoint3d;
typedef struct { int32_t which; union { G_DistanceJoint3d * distance_joint3d; LubFilterJoint3d filter_joint3d; G_MotorJoint3d * motor_joint3d; G_ParallelJoint3d * parallel_joint3d; G_PrismaticJoint3d * prismatic_joint3d; G_RevoluteJoint3d * revolute_joint3d; G_SphericalJoint3d * spherical_joint3d; G_WeldJoint3d * weld_joint3d; G_WheelJoint3d * wheel_joint3d; G_MotionLockJoint3d * motion_lock_joint3d; } of; } G_JointKind3d;
typedef struct { int32_t version; LubBodyRef3d body_a; LubBodyRef3d body_b; LubVec3 anchor_a; LubVec3 anchor_b; LubQuat rest_rotation; bool collide_connected; LubJointSpring constraint; float force_threshold; float torque_threshold; G_JointKind3d kind; } G_JointOptions3d;
typedef struct { TcsString * body; TcsString * shape; TcsString * tag; TcsString * material_name; int32_t material_id; bool valid; } G_ShapeView3d;
typedef struct { G_ShapeView3d a; G_ShapeView3d b; LubVec3 normal; int32_t point_count; LubVec3 point; float separation; } G_Contact3d;
typedef struct { int32_t has; LubBodyRef3d value; } G_Maybe_BodyRef3d;
typedef struct { int32_t has; LubShapeRef3d value; } G_Maybe_ShapeRef3d;
typedef struct { int32_t has; LubJointRef3d value; } G_Maybe_JointRef3d;
typedef struct { TcsString * joint; LubPhys3dJointType type; TcsString * a; TcsString * b; } G_JointView3d;
typedef struct { int32_t has; LubVec3 value; } G_Maybe_Vec3;
typedef struct { G_JointView3d view; LubVec3 force; LubVec3 torque; float linear_separation; float angular_separation; G_Maybe_float angle; G_Maybe_float translation; G_Maybe_float speed; G_Maybe_float length; G_Maybe_float motor_force; G_Maybe_float motor_torque; G_Maybe_Vec3 motor_torque_vector; } G_JointInfo3d;
typedef struct { G_ShapeView3d view; LubPhys3dShapeKind kind; float density; float friction; float restitution; LubCollisionFilter filter; bool sensor; bool contact_events; bool hit_events; bool sensor_events; bool pre_solve; LubBounds3d bounds; } G_ShapeInfo3d;
typedef struct { G_ShapeView3d shape; LubVec3 point; LubVec3 normal; float fraction; int32_t material_id; int32_t triangle; int32_t child; } G_RayHit3d;
typedef struct { int32_t has; G_RayHit3d value; } G_Maybe_RayHit3d;
typedef struct { G_ShapeView3d a; G_ShapeView3d b; LubVec3 point; LubVec3 normal; float approach_speed; } G_ContactEvent3d;
typedef struct { G_ShapeView3d sensor; G_ShapeView3d visitor; } G_SensorEvent3d;
typedef struct { TcsString * body; LubVec3 position; LubQuat rotation; bool fell_asleep; } G_BodyEvent3d;
typedef struct { G_ShapeView3d shape; LubVec3 point; LubVec3 normal; float depth; } G_MoverPlane3d;

static void in_ConfigOptions(LubContext *ctx, const G_ConfigOptions *from, LubConfigOptions *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->backend = text(from->backend);
  to->width = from->width;
  to->height = from->height;
  if (from->max_pixel_density.has) {
    to->has_max_pixel_density = true;
    to->max_pixel_density = from->max_pixel_density.value;
  }
  to->resource_sweep_after_frames = from->resource_sweep_after_frames;
  to->readback_depth = from->readback_depth;
  to->readback_fixed_latency = from->readback_fixed_latency;
}

static void in_InputEvent(LubContext *ctx, const G_InputEvent *from, LubInputEvent *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_INPUT_EVENT_KEY_DOWN_EVENT: {
      to->which = LUB_INPUT_EVENT_KEY_DOWN_EVENT;
      to->of.key_down_event = from->of.key_down_event;
      break;
    }
    case LUB_INPUT_EVENT_KEY_UP_EVENT: {
      to->which = LUB_INPUT_EVENT_KEY_UP_EVENT;
      to->of.key_up_event = from->of.key_up_event;
      break;
    }
    case LUB_INPUT_EVENT_MOUSE_DOWN_EVENT: {
      to->which = LUB_INPUT_EVENT_MOUSE_DOWN_EVENT;
      to->of.mouse_down_event = from->of.mouse_down_event;
      break;
    }
    case LUB_INPUT_EVENT_MOUSE_UP_EVENT: {
      to->which = LUB_INPUT_EVENT_MOUSE_UP_EVENT;
      to->of.mouse_up_event = from->of.mouse_up_event;
      break;
    }
    case LUB_INPUT_EVENT_MOUSE_MOVE_EVENT: {
      to->which = LUB_INPUT_EVENT_MOUSE_MOVE_EVENT;
      to->of.mouse_move_event = from->of.mouse_move_event;
      break;
    }
    case LUB_INPUT_EVENT_MOUSE_WHEEL_EVENT: {
      to->which = LUB_INPUT_EVENT_MOUSE_WHEEL_EVENT;
      to->of.mouse_wheel_event = from->of.mouse_wheel_event;
      break;
    }
    case LUB_INPUT_EVENT_WINDOW_RESIZE_EVENT: {
      to->which = LUB_INPUT_EVENT_WINDOW_RESIZE_EVENT;
      to->of.window_resize_event = from->of.window_resize_event;
      break;
    }
  }
}

static void in_StepInput(LubContext *ctx, const G_StepInput *from, LubStepInput *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->keyboard = from->keyboard;
  to->mouse = from->mouse;
  to->gamepad = from->gamepad;
  if (from->mouse_at.has) {
    to->has_mouse_at = true;
    to->mouse_at = from->mouse_at.value;
  }
  to->events_count = from->events->count;
  {
    LubInputEvent *all2 = room(ctx, from->events->count, sizeof(LubInputEvent));
    for (int32_t i2 = 0; i2 < from->events->count; i2++) {
      in_InputEvent(ctx, &((G_InputEvent const *)from->events->items)[i2], &all2[i2]);
    }
    to->events = all2;
  }
  to->xr = from->xr;
  to->eyes_count = from->eyes->count;
  to->eyes = from->eyes->items;
  if (from->keep.has) {
    to->has_keep = true;
    to->keep = from->keep.value;
  }
  if (from->replay.has) {
    to->has_replay = true;
    to->replay = from->replay.value;
  }
}

static void out_BuildError(TcsHeap *heap, const LubBuildError *from, G_BuildError *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->path = string(heap, from->path);
  to->line = from->line;
  to->column = from->column;
  to->text = string(heap, from->text);
}

static void out_ReloadNote(TcsHeap *heap, const LubReloadNote *from, G_ReloadNote *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->path = string(heap, from->path);
  to->more = from->more;
  to->declared = string(heap, from->declared);
  to->text = string(heap, from->text);
}

static void out_AppStatus(TcsHeap *heap, const TcsType *type, const LubAppStatus *from, G_AppStatus *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->running = from->running;
  to->reloads = from->reloads;
  to->restarts = from->restarts;
  to->build_errors = tcs_list(heap, type->members[3].type, from->build_errors_count);
  for (int32_t i3 = 0; i3 < from->build_errors_count; i3++) {
    out_BuildError(heap, &from->build_errors[i3], &((G_BuildError *)to->build_errors->items)[i3]);
  }
  to->reload_notes = tcs_list(heap, type->members[4].type, from->reload_notes_count);
  for (int32_t i4 = 0; i4 < from->reload_notes_count; i4++) {
    out_ReloadNote(heap, &from->reload_notes[i4], &((G_ReloadNote *)to->reload_notes->items)[i4]);
  }
  if (from->has_exit_code) {
    to->exit_code.has = 1;
    to->exit_code.value = from->exit_code;
  }
}

static void out_XrInput(TcsHeap *heap, const LubXrInput *from, G_XrInput *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->active = from->active;
  to->stick = from->stick;
  to->trigger = from->trigger;
  to->grip = from->grip;
  to->primary = from->primary;
  to->secondary = from->secondary;
  to->menu = from->menu;
  to->stick_click = from->stick_click;
  if (from->has_aim_pose) {
    to->aim_pose.has = 1;
    to->aim_pose.value = from->aim_pose;
  }
  if (from->has_grip_pose) {
    to->grip_pose.has = 1;
    to->grip_pose.value = from->grip_pose;
  }
}

static void in_PassOptions(LubContext *ctx, const G_PassOptions *from, LubPassOptions *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  if (from->target.has) {
    to->has_target = true;
    to->target = from->target.value;
  }
  to->clear_color = from->clear_color;
  to->extra_targets_count = from->extra_targets->count;
  to->extra_targets = from->extra_targets->items;
  if (from->depth_target.has) {
    to->has_depth_target = true;
    to->depth_target = from->depth_target.value;
  }
  to->clear_depth = from->clear_depth;
  to->load = from->load;
}

static void in_ByteSource(LubContext *ctx, const G_ByteSource *from, LubByteSource *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_BYTE_SOURCE_BYTE_LIST: {
      to->which = LUB_BYTE_SOURCE_BYTE_LIST;
      to->of.byte_list.count = from->of.byte_list->count;
      to->of.byte_list.items = from->of.byte_list->items;
      break;
    }
    case LUB_BYTE_SOURCE_BYTES: {
      to->which = LUB_BYTE_SOURCE_BYTES;
      to->of.bytes = from->of.bytes;
      break;
    }
  }
}

static void in_TextureOptions(LubContext *ctx, const G_TextureOptions *from, LubTextureOptions *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->filter = from->filter;
  to->wrap = from->wrap;
  to->target = from->target;
  to->storage = from->storage;
}

static void in_BindingValue(LubContext *ctx, const G_BindingValue *from, LubBindingValue *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_BINDING_VALUE_FLOAT: {
      to->which = LUB_BINDING_VALUE_FLOAT;
      to->of.float_ = from->of.float_;
      break;
    }
    case LUB_BINDING_VALUE_VEC2: {
      to->which = LUB_BINDING_VALUE_VEC2;
      to->of.vec2 = from->of.vec2;
      break;
    }
    case LUB_BINDING_VALUE_VEC3: {
      to->which = LUB_BINDING_VALUE_VEC3;
      to->of.vec3 = from->of.vec3;
      break;
    }
    case LUB_BINDING_VALUE_VEC4: {
      to->which = LUB_BINDING_VALUE_VEC4;
      to->of.vec4 = from->of.vec4;
      break;
    }
    case LUB_BINDING_VALUE_COLOR: {
      to->which = LUB_BINDING_VALUE_COLOR;
      to->of.color = from->of.color;
      break;
    }
    case LUB_BINDING_VALUE_MAT4: {
      to->which = LUB_BINDING_VALUE_MAT4;
      to->of.mat4 = from->of.mat4;
      break;
    }
    case LUB_BINDING_VALUE_FLOAT_LIST: {
      to->which = LUB_BINDING_VALUE_FLOAT_LIST;
      to->of.float_list.count = from->of.float_list->count;
      to->of.float_list.items = from->of.float_list->items;
      break;
    }
    case LUB_BINDING_VALUE_TEXTURE_REF: {
      to->which = LUB_BINDING_VALUE_TEXTURE_REF;
      to->of.texture_ref = from->of.texture_ref;
      break;
    }
    case LUB_BINDING_VALUE_BUFFER_REF: {
      to->which = LUB_BINDING_VALUE_BUFFER_REF;
      to->of.buffer_ref = from->of.buffer_ref;
      break;
    }
    case LUB_BINDING_VALUE_FRAME_RANGE: {
      to->which = LUB_BINDING_VALUE_FRAME_RANGE;
      to->of.frame_range = from->of.frame_range;
      break;
    }
  }
}

static void in_Binding(LubContext *ctx, const G_Binding *from, LubBinding *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->name = text(from->name);
  in_BindingValue(ctx, &from->value, &to->value);
}

static void in_DrawOptions(LubContext *ctx, const G_DrawOptions *from, LubDrawOptions *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  if (from->blend.has) {
    to->has_blend = true;
    to->blend = from->blend.value;
  }
  to->cull = from->cull;
  to->primitive = from->primitive;
  to->depth = from->depth;
  to->depth_write = from->depth_write;
}

static void in_GpuCode(LubContext *ctx, const G_GpuCode *from, LubGpuCode *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->key = text(from->key);
  to->text = text(from->text);
  to->version = from->version;
  to->words_count = from->words->count;
  to->words = from->words->items;
  to->bindings_count = from->bindings->count;
  {
    LubBinding *all6 = room(ctx, from->bindings->count, sizeof(LubBinding));
    for (int32_t i6 = 0; i6 < from->bindings->count; i6++) {
      in_Binding(ctx, &((G_Binding const *)from->bindings->items)[i6], &all6[i6]);
    }
    to->bindings = all6;
  }
}

static void out_PickCaller(TcsHeap *heap, const LubPickCaller *from, G_PickCaller *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->site = string(heap, from->site);
  to->self = string(heap, from->self);
}

static void out_PickHit(TcsHeap *heap, const TcsType *type, const LubPickHit *from, G_PickHit *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->draw = from->draw;
  to->callers = tcs_list(heap, type->members[1].type, from->callers_count);
  for (int32_t i9 = 0; i9 < from->callers_count; i9++) {
    out_PickCaller(heap, &from->callers[i9], &((G_PickCaller *)to->callers->items)[i9]);
  }
}

static void out_InputEvent(TcsHeap *heap, const LubInputEvent *from, G_InputEvent *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_INPUT_EVENT_KEY_DOWN_EVENT: {
      to->which = LUB_INPUT_EVENT_KEY_DOWN_EVENT;
      to->of.key_down_event = from->of.key_down_event;
      break;
    }
    case LUB_INPUT_EVENT_KEY_UP_EVENT: {
      to->which = LUB_INPUT_EVENT_KEY_UP_EVENT;
      to->of.key_up_event = from->of.key_up_event;
      break;
    }
    case LUB_INPUT_EVENT_MOUSE_DOWN_EVENT: {
      to->which = LUB_INPUT_EVENT_MOUSE_DOWN_EVENT;
      to->of.mouse_down_event = from->of.mouse_down_event;
      break;
    }
    case LUB_INPUT_EVENT_MOUSE_UP_EVENT: {
      to->which = LUB_INPUT_EVENT_MOUSE_UP_EVENT;
      to->of.mouse_up_event = from->of.mouse_up_event;
      break;
    }
    case LUB_INPUT_EVENT_MOUSE_MOVE_EVENT: {
      to->which = LUB_INPUT_EVENT_MOUSE_MOVE_EVENT;
      to->of.mouse_move_event = from->of.mouse_move_event;
      break;
    }
    case LUB_INPUT_EVENT_MOUSE_WHEEL_EVENT: {
      to->which = LUB_INPUT_EVENT_MOUSE_WHEEL_EVENT;
      to->of.mouse_wheel_event = from->of.mouse_wheel_event;
      break;
    }
    case LUB_INPUT_EVENT_WINDOW_RESIZE_EVENT: {
      to->which = LUB_INPUT_EVENT_WINDOW_RESIZE_EVENT;
      to->of.window_resize_event = from->of.window_resize_event;
      break;
    }
  }
}

static void out_LoadedText(TcsHeap *heap, const LubLoadedText *from, G_LoadedText *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  if (from->has_text) {
    to->text = string(heap, from->text);
  }
  to->version = from->version;
  to->status = from->status;
  if (from->has_error) {
    to->error = string(heap, from->error);
  }
}

static void out_LoadedBytes(TcsHeap *heap, const LubLoadedBytes *from, G_LoadedBytes *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  if (from->has_data) {
    to->data.has = 1;
    to->data.value = from->data;
  }
  to->version = from->version;
  to->status = from->status;
  if (from->has_error) {
    to->error = string(heap, from->error);
  }
}

static void out_SdfBone(TcsHeap *heap, const LubSdfBone *from, G_SdfBone *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->name = string(heap, from->name);
  to->pivot = from->pivot;
}

static void out_MeshData(TcsHeap *heap, const TcsType *type, const LubMeshData *from, G_MeshData *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->positions = tcs_list(heap, type->members[0].type, from->positions_count);
  if (from->positions_count > 0) memcpy(to->positions->items, from->positions, (size_t)from->positions_count * sizeof(*from->positions));
  to->normals = tcs_list(heap, type->members[1].type, from->normals_count);
  if (from->normals_count > 0) memcpy(to->normals->items, from->normals, (size_t)from->normals_count * sizeof(*from->normals));
  to->indices = tcs_list(heap, type->members[2].type, from->indices_count);
  if (from->indices_count > 0) memcpy(to->indices->items, from->indices, (size_t)from->indices_count * sizeof(*from->indices));
  to->uvs = tcs_list(heap, type->members[3].type, from->uvs_count);
  if (from->uvs_count > 0) memcpy(to->uvs->items, from->uvs, (size_t)from->uvs_count * sizeof(*from->uvs));
  to->tangents = tcs_list(heap, type->members[4].type, from->tangents_count);
  if (from->tangents_count > 0) memcpy(to->tangents->items, from->tangents, (size_t)from->tangents_count * sizeof(*from->tangents));
  to->colors = tcs_list(heap, type->members[5].type, from->colors_count);
  if (from->colors_count > 0) memcpy(to->colors->items, from->colors, (size_t)from->colors_count * sizeof(*from->colors));
  to->metal_rough = tcs_list(heap, type->members[6].type, from->metal_rough_count);
  if (from->metal_rough_count > 0) memcpy(to->metal_rough->items, from->metal_rough, (size_t)from->metal_rough_count * sizeof(*from->metal_rough));
  to->joints = tcs_list(heap, type->members[7].type, from->joints_count);
  if (from->joints_count > 0) memcpy(to->joints->items, from->joints, (size_t)from->joints_count * sizeof(*from->joints));
  to->weights = tcs_list(heap, type->members[8].type, from->weights_count);
  if (from->weights_count > 0) memcpy(to->weights->items, from->weights, (size_t)from->weights_count * sizeof(*from->weights));
  to->bones = tcs_list(heap, type->members[9].type, from->bones_count);
  for (int32_t i12 = 0; i12 < from->bones_count; i12++) {
    out_SdfBone(heap, &from->bones[i12], &((G_SdfBone *)to->bones->items)[i12]);
  }
  to->bounds_min = from->bounds_min;
  to->bounds_max = from->bounds_max;
  to->cell = from->cell;
}

static void out_GltfMaterial(TcsHeap *heap, const LubGltfMaterial *from, G_GltfMaterial *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  if (from->has_name) {
    to->name = string(heap, from->name);
  }
  to->base_color = from->base_color;
  to->metallic = from->metallic;
  to->roughness = from->roughness;
  to->normal_scale = from->normal_scale;
  to->alpha_mode = from->alpha_mode;
  to->alpha_cutoff = from->alpha_cutoff;
  to->double_sided = from->double_sided;
  if (from->has_base_color_path) {
    to->base_color_path = string(heap, from->base_color_path);
  }
  if (from->has_metallic_roughness_path) {
    to->metallic_roughness_path = string(heap, from->metallic_roughness_path);
  }
  if (from->has_normal_path) {
    to->normal_path = string(heap, from->normal_path);
  }
}

static void out_GltfPrimitive(TcsHeap *heap, const TcsType *type, const LubGltfPrimitive *from, G_GltfPrimitive *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->mesh = tcs_object(heap, type->members[0].type);
  out_MeshData(heap, type->members[0].type, &from->mesh, to->mesh);
  to->material_index = from->material_index;
  if (from->has_material) {
    to->material.has = 1;
    out_GltfMaterial(heap, &from->material, &to->material.value);
  }
}

static void out_LoadedGltf(TcsHeap *heap, const TcsType *type, const LubLoadedGltf *from, G_LoadedGltf *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->primitives = tcs_list(heap, type->members[0].type, from->primitives_count);
  for (int32_t i11 = 0; i11 < from->primitives_count; i11++) {
    out_GltfPrimitive(heap, type->members[0].type->of, &from->primitives[i11], &((G_GltfPrimitive *)to->primitives->items)[i11]);
  }
  to->version = from->version;
  to->status = from->status;
  if (from->has_error) {
    to->error = string(heap, from->error);
  }
}

static void out_IoEntry(TcsHeap *heap, const LubIoEntry *from, G_IoEntry *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->name = string(heap, from->name);
  to->kind = from->kind;
}

static void out_LoadedImage(TcsHeap *heap, const LubLoadedImage *from, G_LoadedImage *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  if (from->has_pixels) {
    to->pixels.has = 1;
    to->pixels.value = from->pixels;
  }
  to->width = from->width;
  to->height = from->height;
  to->format = from->format;
  to->stride = from->stride;
  to->version = from->version;
  to->status = from->status;
  if (from->has_error) {
    to->error = string(heap, from->error);
  }
}

static void in_SdfNode(LubContext *ctx, const G_SdfNode *from, LubSdfNode *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->op = from->op;
  to->a = from->a;
  to->b = from->b;
  to->params_count = from->params->count;
  to->params = from->params->items;
  to->name = text(from->name);
}

static void in_SdfBone(LubContext *ctx, const G_SdfBone *from, LubSdfBone *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->name = text(from->name);
  to->pivot = from->pivot;
}

static void in_MeshData(LubContext *ctx, const G_MeshData *from, LubMeshData *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->positions_count = from->positions->count;
  to->positions = from->positions->items;
  to->normals_count = from->normals->count;
  to->normals = from->normals->items;
  to->indices_count = from->indices->count;
  to->indices = from->indices->items;
  to->uvs_count = from->uvs->count;
  to->uvs = from->uvs->items;
  to->tangents_count = from->tangents->count;
  to->tangents = from->tangents->items;
  to->colors_count = from->colors->count;
  to->colors = from->colors->items;
  to->metal_rough_count = from->metal_rough->count;
  to->metal_rough = from->metal_rough->items;
  to->joints_count = from->joints->count;
  to->joints = from->joints->items;
  to->weights_count = from->weights->count;
  to->weights = from->weights->items;
  to->bones_count = from->bones->count;
  {
    LubSdfBone *all15 = room(ctx, from->bones->count, sizeof(LubSdfBone));
    for (int32_t i15 = 0; i15 < from->bones->count; i15++) {
      in_SdfBone(ctx, &((G_SdfBone const *)from->bones->items)[i15], &all15[i15]);
    }
    to->bones = all15;
  }
  to->bounds_min = from->bounds_min;
  to->bounds_max = from->bounds_max;
  to->cell = from->cell;
}

static void out_GlyphBitmap(TcsHeap *heap, const TcsType *type, const LubGlyphBitmap *from, G_GlyphBitmap *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->width = from->width;
  to->height = from->height;
  to->offset_x = from->offset_x;
  to->offset_y = from->offset_y;
  to->advance = from->advance;
  to->coverage = tcs_list(heap, type->members[5].type, from->coverage_count);
  if (from->coverage_count > 0) memcpy(to->coverage->items, from->coverage, (size_t)from->coverage_count * sizeof(*from->coverage));
}

static void out_GlyphMesh(TcsHeap *heap, const TcsType *type, const LubGlyphMesh *from, G_GlyphMesh *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->mesh = tcs_object(heap, type->members[0].type);
  out_MeshData(heap, type->members[0].type, &from->mesh, to->mesh);
  to->advance = from->advance;
}

static void out_HostMessage(TcsHeap *heap, const LubHostMessage *from, G_HostMessage *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->topic = string(heap, from->topic);
  to->payload = string(heap, from->payload);
}

static void in_SampleSource(LubContext *ctx, const G_SampleSource *from, LubSampleSource *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_SAMPLE_SOURCE_FLOAT_LIST: {
      to->which = LUB_SAMPLE_SOURCE_FLOAT_LIST;
      to->of.float_list.count = from->of.float_list->count;
      to->of.float_list.items = from->of.float_list->items;
      break;
    }
    case LUB_SAMPLE_SOURCE_BYTES: {
      to->which = LUB_SAMPLE_SOURCE_BYTES;
      to->of.bytes = from->of.bytes;
      break;
    }
  }
}

static void out_TraceValue(TcsHeap *heap, const LubTraceValue *from, G_TraceValue *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->site = string(heap, from->site);
  to->text = string(heap, from->text);
}

static void out_InspectNode(TcsHeap *heap, const LubInspectNode *from, G_InspectNode *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->path = string(heap, from->path);
  to->name = string(heap, from->name);
  to->text = string(heap, from->text);
  to->type = string(heap, from->type);
  to->id = string(heap, from->id);
  to->count = from->count;
  to->cycle = from->cycle;
}

static void out_InspectInstance(TcsHeap *heap, const LubInspectInstance *from, G_InspectInstance *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->type = string(heap, from->type);
  to->path = string(heap, from->path);
  to->id = string(heap, from->id);
}

static void out_ProfileLine(TcsHeap *heap, const LubProfileLine *from, G_ProfileLine *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->site = string(heap, from->site);
  to->seconds = from->seconds;
  to->bytes = from->bytes;
  to->allocs = from->allocs;
}

static void out_KeptObject(TcsHeap *heap, const LubKeptObject *from, G_KeptObject *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->site = string(heap, from->site);
  to->holder = string(heap, from->holder);
  to->count = from->count;
  to->bytes = from->bytes;
}

static void out_GpuPass(TcsHeap *heap, const LubGpuPass *from, G_GpuPass *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->site = string(heap, from->site);
  to->target = string(heap, from->target);
  if (from->has_seconds) {
    to->seconds.has = 1;
    to->seconds.value = from->seconds;
  }
  to->draws = from->draws;
}

static void in_WorldOptions2d(LubContext *ctx, const G_WorldOptions2d *from, LubWorldOptions2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->version = from->version;
  to->gravity = from->gravity;
  to->fixed_dt = from->fixed_dt;
  to->substeps = from->substeps;
  to->max_steps = from->max_steps;
  to->sleep = from->sleep;
  to->continuous = from->continuous;
  to->hit_event_threshold = from->hit_event_threshold;
}

static void in_BodyOptions2d(LubContext *ctx, const G_BodyOptions2d *from, LubBodyOptions2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->version = from->version;
  to->type = from->type;
  to->position = from->position;
  to->angle = from->angle;
  to->velocity = from->velocity;
  to->angular_velocity = from->angular_velocity;
  to->awake = from->awake;
  to->fixed_rotation = from->fixed_rotation;
  to->bullet = from->bullet;
  to->enabled = from->enabled;
  to->sleep = from->sleep;
  to->sleep_threshold = from->sleep_threshold;
  to->gravity_scale = from->gravity_scale;
  to->linear_damping = from->linear_damping;
  to->angular_damping = from->angular_damping;
}

static void in_BoxShape2d(LubContext *ctx, const G_BoxShape2d *from, LubBoxShape2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->half_size = from->half_size;
  to->center = from->center;
  to->angle = from->angle;
}

static void in_CircleShape2d(LubContext *ctx, const G_CircleShape2d *from, LubCircleShape2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->radius = from->radius;
  to->center = from->center;
}

static void in_PolygonShape2d(LubContext *ctx, const G_PolygonShape2d *from, LubPolygonShape2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->points_count = from->points->count;
  to->points = from->points->items;
  to->radius = from->radius;
}

static void in_Shape2d(LubContext *ctx, const G_Shape2d *from, LubShape2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_SHAPE2D_BOX_SHAPE2D: {
      to->which = LUB_SHAPE2D_BOX_SHAPE2D;
      in_BoxShape2d(ctx, from->of.box_shape2d, &to->of.box_shape2d);
      break;
    }
    case LUB_SHAPE2D_CIRCLE_SHAPE2D: {
      to->which = LUB_SHAPE2D_CIRCLE_SHAPE2D;
      in_CircleShape2d(ctx, from->of.circle_shape2d, &to->of.circle_shape2d);
      break;
    }
    case LUB_SHAPE2D_CAPSULE_SHAPE2D: {
      to->which = LUB_SHAPE2D_CAPSULE_SHAPE2D;
      to->of.capsule_shape2d = from->of.capsule_shape2d;
      break;
    }
    case LUB_SHAPE2D_SEGMENT_SHAPE2D: {
      to->which = LUB_SHAPE2D_SEGMENT_SHAPE2D;
      to->of.segment_shape2d = from->of.segment_shape2d;
      break;
    }
    case LUB_SHAPE2D_POLYGON_SHAPE2D: {
      to->which = LUB_SHAPE2D_POLYGON_SHAPE2D;
      in_PolygonShape2d(ctx, &from->of.polygon_shape2d, &to->of.polygon_shape2d);
      break;
    }
  }
}

static void in_ShapeOptions(LubContext *ctx, const G_ShapeOptions *from, LubShapeOptions *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->version = from->version;
  to->density = from->density;
  to->friction = from->friction;
  to->restitution = from->restitution;
  to->tag = text(from->tag);
  to->material_name = text(from->material_name);
  to->material_id = from->material_id;
  to->filter = from->filter;
  to->sensor = from->sensor;
  to->contact_events = from->contact_events;
  to->hit_events = from->hit_events;
  to->sensor_events = from->sensor_events;
  to->pre_solve = from->pre_solve;
}

static void in_ChainOptions2d(LubContext *ctx, const G_ChainOptions2d *from, LubChainOptions2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->version = from->version;
  to->loop = from->loop;
  to->friction = from->friction;
  to->restitution = from->restitution;
  to->material_id = from->material_id;
  to->materials_count = from->materials->count;
  to->materials = from->materials->items;
  to->tag = text(from->tag);
  to->material_name = text(from->material_name);
  to->filter = from->filter;
  to->sensor_events = from->sensor_events;
}

static void in_DistanceJoint2d(LubContext *ctx, const G_DistanceJoint2d *from, LubDistanceJoint2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->length = from->length;
  if (from->spring.has) {
    to->has_spring = true;
    to->spring = from->spring.value;
  }
  if (from->limit.has) {
    to->has_limit = true;
    to->limit = from->limit.value;
  }
  if (from->motor.has) {
    to->has_motor = true;
    to->motor = from->motor.value;
  }
}

static void in_MotorJoint2d(LubContext *ctx, const G_MotorJoint2d *from, LubMotorJoint2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->velocity = from->velocity;
  to->angular_velocity = from->angular_velocity;
  to->max_force = from->max_force;
  to->max_torque = from->max_torque;
  to->linear_spring = from->linear_spring;
  to->angular_spring = from->angular_spring;
  to->max_spring_force = from->max_spring_force;
  to->max_spring_torque = from->max_spring_torque;
}

static void in_PrismaticJoint2d(LubContext *ctx, const G_PrismaticJoint2d *from, LubPrismaticJoint2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->axis = from->axis;
  if (from->spring.has) {
    to->has_spring = true;
    to->spring = from->spring.value;
  }
  to->target = from->target;
  if (from->limit.has) {
    to->has_limit = true;
    to->limit = from->limit.value;
  }
  if (from->motor.has) {
    to->has_motor = true;
    to->motor = from->motor.value;
  }
}

static void in_RevoluteJoint2d(LubContext *ctx, const G_RevoluteJoint2d *from, LubRevoluteJoint2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  if (from->spring.has) {
    to->has_spring = true;
    to->spring = from->spring.value;
  }
  to->target_angle = from->target_angle;
  if (from->limit.has) {
    to->has_limit = true;
    to->limit = from->limit.value;
  }
  if (from->motor.has) {
    to->has_motor = true;
    to->motor = from->motor.value;
  }
}

static void in_WeldJoint2d(LubContext *ctx, const G_WeldJoint2d *from, LubWeldJoint2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  if (from->linear_spring.has) {
    to->has_linear_spring = true;
    to->linear_spring = from->linear_spring.value;
  }
  if (from->angular_spring.has) {
    to->has_angular_spring = true;
    to->angular_spring = from->angular_spring.value;
  }
}

static void in_WheelJoint2d(LubContext *ctx, const G_WheelJoint2d *from, LubWheelJoint2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->axis = from->axis;
  if (from->spring.has) {
    to->has_spring = true;
    to->spring = from->spring.value;
  }
  if (from->limit.has) {
    to->has_limit = true;
    to->limit = from->limit.value;
  }
  if (from->motor.has) {
    to->has_motor = true;
    to->motor = from->motor.value;
  }
}

static void in_JointKind2d(LubContext *ctx, const G_JointKind2d *from, LubJointKind2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_JOINT_KIND2D_DISTANCE_JOINT2D: {
      to->which = LUB_JOINT_KIND2D_DISTANCE_JOINT2D;
      in_DistanceJoint2d(ctx, from->of.distance_joint2d, &to->of.distance_joint2d);
      break;
    }
    case LUB_JOINT_KIND2D_FILTER_JOINT2D: {
      to->which = LUB_JOINT_KIND2D_FILTER_JOINT2D;
      to->of.filter_joint2d = from->of.filter_joint2d;
      break;
    }
    case LUB_JOINT_KIND2D_MOTOR_JOINT2D: {
      to->which = LUB_JOINT_KIND2D_MOTOR_JOINT2D;
      in_MotorJoint2d(ctx, from->of.motor_joint2d, &to->of.motor_joint2d);
      break;
    }
    case LUB_JOINT_KIND2D_PRISMATIC_JOINT2D: {
      to->which = LUB_JOINT_KIND2D_PRISMATIC_JOINT2D;
      in_PrismaticJoint2d(ctx, from->of.prismatic_joint2d, &to->of.prismatic_joint2d);
      break;
    }
    case LUB_JOINT_KIND2D_REVOLUTE_JOINT2D: {
      to->which = LUB_JOINT_KIND2D_REVOLUTE_JOINT2D;
      in_RevoluteJoint2d(ctx, from->of.revolute_joint2d, &to->of.revolute_joint2d);
      break;
    }
    case LUB_JOINT_KIND2D_WELD_JOINT2D: {
      to->which = LUB_JOINT_KIND2D_WELD_JOINT2D;
      in_WeldJoint2d(ctx, from->of.weld_joint2d, &to->of.weld_joint2d);
      break;
    }
    case LUB_JOINT_KIND2D_WHEEL_JOINT2D: {
      to->which = LUB_JOINT_KIND2D_WHEEL_JOINT2D;
      in_WheelJoint2d(ctx, from->of.wheel_joint2d, &to->of.wheel_joint2d);
      break;
    }
  }
}

static void in_JointOptions2d(LubContext *ctx, const G_JointOptions2d *from, LubJointOptions2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->version = from->version;
  to->body_a = from->body_a;
  to->body_b = from->body_b;
  to->anchor_a = from->anchor_a;
  to->anchor_b = from->anchor_b;
  to->rest_angle = from->rest_angle;
  to->collide_connected = from->collide_connected;
  in_JointKind2d(ctx, &from->kind, &to->kind);
}

static void out_ShapeView2d(TcsHeap *heap, const LubShapeView2d *from, G_ShapeView2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->body = string(heap, from->body);
  to->shape = string(heap, from->shape);
  to->chain = string(heap, from->chain);
  to->tag = string(heap, from->tag);
  to->material_name = string(heap, from->material_name);
  to->material_id = from->material_id;
  to->valid = from->valid;
}

static bool call_Phys2d_Step_filter(void *user, const LubShapeView2d *a0, const LubShapeView2d *a1) {
  const Callback *callback = user;
  TcsHeap *heap = callback->heap;
  G_ShapeView2d v0;
  out_ShapeView2d(heap, a0, &v0);
  G_ShapeView2d v1;
  out_ShapeView2d(heap, a1, &v1);
  void *arguments[] = {&v0, &v1};
  bool into;
  memset(&into, 0, sizeof(into));
  tcs_call_func(heap, callback->func, &into, arguments);
  return into;
}

static void out_Contact2d(TcsHeap *heap, const LubContact2d *from, G_Contact2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView2d(heap, &from->a, &to->a);
  out_ShapeView2d(heap, &from->b, &to->b);
  to->normal = from->normal;
  to->point_count = from->point_count;
  to->point = from->point;
  to->separation = from->separation;
}

static bool call_Phys2d_Step_preSolve(void *user, const LubContact2d *a0) {
  const Callback *callback = user;
  TcsHeap *heap = callback->heap;
  G_Contact2d v0;
  out_Contact2d(heap, a0, &v0);
  void *arguments[] = {&v0};
  bool into;
  memset(&into, 0, sizeof(into));
  tcs_call_func(heap, callback->func, &into, arguments);
  return into;
}

static float call_Phys2d_Step_friction(void *user, LubMaterialValue a0, LubMaterialValue a1) {
  const Callback *callback = user;
  TcsHeap *heap = callback->heap;
  void *arguments[] = {&a0, &a1};
  float into;
  memset(&into, 0, sizeof(into));
  tcs_call_func(heap, callback->func, &into, arguments);
  return into;
}

static float call_Phys2d_Step_restitution(void *user, LubMaterialValue a0, LubMaterialValue a1) {
  const Callback *callback = user;
  TcsHeap *heap = callback->heap;
  void *arguments[] = {&a0, &a1};
  float into;
  memset(&into, 0, sizeof(into));
  tcs_call_func(heap, callback->func, &into, arguments);
  return into;
}

static void out_JointView2d(TcsHeap *heap, const LubJointView2d *from, G_JointView2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->joint = string(heap, from->joint);
  to->type = from->type;
  to->a = string(heap, from->a);
  to->b = string(heap, from->b);
}

static void out_JointInfo2d(TcsHeap *heap, const LubJointInfo2d *from, G_JointInfo2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_JointView2d(heap, &from->view, &to->view);
  to->force = from->force;
  to->torque = from->torque;
  to->linear_separation = from->linear_separation;
  to->angular_separation = from->angular_separation;
  if (from->has_angle) {
    to->angle.has = 1;
    to->angle.value = from->angle;
  }
  if (from->has_translation) {
    to->translation.has = 1;
    to->translation.value = from->translation;
  }
  if (from->has_speed) {
    to->speed.has = 1;
    to->speed.value = from->speed;
  }
  if (from->has_length) {
    to->length.has = 1;
    to->length.value = from->length;
  }
  if (from->has_motor_force) {
    to->motor_force.has = 1;
    to->motor_force.value = from->motor_force;
  }
  if (from->has_motor_torque) {
    to->motor_torque.has = 1;
    to->motor_torque.value = from->motor_torque;
  }
}

static void out_ShapeInfo2d(TcsHeap *heap, const LubShapeInfo2d *from, G_ShapeInfo2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView2d(heap, &from->view, &to->view);
  to->kind = from->kind;
  to->density = from->density;
  to->friction = from->friction;
  to->restitution = from->restitution;
  to->filter = from->filter;
  to->sensor = from->sensor;
  to->contact_events = from->contact_events;
  to->hit_events = from->hit_events;
  to->sensor_events = from->sensor_events;
  to->pre_solve = from->pre_solve;
  to->bounds = from->bounds;
}

static void out_RayHit2d(TcsHeap *heap, const LubRayHit2d *from, G_RayHit2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView2d(heap, &from->shape, &to->shape);
  to->point = from->point;
  to->normal = from->normal;
  to->fraction = from->fraction;
}

static void out_ContactEvent2d(TcsHeap *heap, const LubContactEvent2d *from, G_ContactEvent2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView2d(heap, &from->a, &to->a);
  out_ShapeView2d(heap, &from->b, &to->b);
  to->point = from->point;
  to->normal = from->normal;
  to->approach_speed = from->approach_speed;
}

static void out_SensorEvent2d(TcsHeap *heap, const LubSensorEvent2d *from, G_SensorEvent2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView2d(heap, &from->sensor, &to->sensor);
  out_ShapeView2d(heap, &from->visitor, &to->visitor);
}

static void out_BodyEvent2d(TcsHeap *heap, const LubBodyEvent2d *from, G_BodyEvent2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->body = string(heap, from->body);
  to->position = from->position;
  to->angle = from->angle;
  to->fell_asleep = from->fell_asleep;
}

static void out_MoverPlane2d(TcsHeap *heap, const LubMoverPlane2d *from, G_MoverPlane2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView2d(heap, &from->shape, &to->shape);
  to->point = from->point;
  to->normal = from->normal;
  to->depth = from->depth;
}

static void in_DebugOptions2d(LubContext *ctx, const G_DebugOptions2d *from, LubDebugOptions2d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->shapes = from->shapes;
  to->joints = from->joints;
  to->joint_extras = from->joint_extras;
  to->bounds = from->bounds;
  to->mass = from->mass;
  to->contacts = from->contacts;
  to->graph_colors = from->graph_colors;
  to->contact_normals = from->contact_normals;
  to->contact_forces = from->contact_forces;
  to->friction_forces = from->friction_forces;
  to->islands = from->islands;
  if (from->area.has) {
    to->has_area = true;
    to->area = from->area.value;
  }
}

static void out_DebugPolygon2d(TcsHeap *heap, const TcsType *type, const LubDebugPolygon2d *from, G_DebugPolygon2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->points = tcs_list(heap, type->members[0].type, from->points_count);
  if (from->points_count > 0) memcpy(to->points->items, from->points, (size_t)from->points_count * sizeof(*from->points));
  to->solid = from->solid;
  to->color = from->color;
}

static void out_DebugShapes2d(TcsHeap *heap, const TcsType *type, const LubDebugShapes2d *from, G_DebugShapes2d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->segments = tcs_list(heap, type->members[0].type, from->segments_count);
  if (from->segments_count > 0) memcpy(to->segments->items, from->segments, (size_t)from->segments_count * sizeof(*from->segments));
  to->circles = tcs_list(heap, type->members[1].type, from->circles_count);
  if (from->circles_count > 0) memcpy(to->circles->items, from->circles, (size_t)from->circles_count * sizeof(*from->circles));
  to->capsules = tcs_list(heap, type->members[2].type, from->capsules_count);
  if (from->capsules_count > 0) memcpy(to->capsules->items, from->capsules, (size_t)from->capsules_count * sizeof(*from->capsules));
  to->polygons = tcs_list(heap, type->members[3].type, from->polygons_count);
  for (int32_t i35 = 0; i35 < from->polygons_count; i35++) {
    out_DebugPolygon2d(heap, type->members[3].type->of, &from->polygons[i35], &((G_DebugPolygon2d *)to->polygons->items)[i35]);
  }
  to->points = tcs_list(heap, type->members[4].type, from->points_count);
  if (from->points_count > 0) memcpy(to->points->items, from->points, (size_t)from->points_count * sizeof(*from->points));
}

static void in_WorldOptions3d(LubContext *ctx, const G_WorldOptions3d *from, LubWorldOptions3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->version = from->version;
  to->gravity = from->gravity;
  to->fixed_dt = from->fixed_dt;
  to->substeps = from->substeps;
  to->max_steps = from->max_steps;
  to->sleep = from->sleep;
  to->continuous = from->continuous;
  to->hit_event_threshold = from->hit_event_threshold;
}

static void in_BodyOptions3d(LubContext *ctx, const G_BodyOptions3d *from, LubBodyOptions3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->version = from->version;
  to->type = from->type;
  to->position = from->position;
  to->rotation = from->rotation;
  to->velocity = from->velocity;
  to->angular_velocity = from->angular_velocity;
  to->awake = from->awake;
  to->fixed_rotation = from->fixed_rotation;
  to->bullet = from->bullet;
  to->enabled = from->enabled;
  to->sleep = from->sleep;
  to->sleep_threshold = from->sleep_threshold;
  to->gravity_scale = from->gravity_scale;
  to->linear_damping = from->linear_damping;
  to->angular_damping = from->angular_damping;
}

static void in_SphereShape3d(LubContext *ctx, const G_SphereShape3d *from, LubSphereShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->radius = from->radius;
  to->center = from->center;
}

static void in_BoxShape3d(LubContext *ctx, const G_BoxShape3d *from, LubBoxShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->half_size = from->half_size;
  to->center = from->center;
  to->rotation = from->rotation;
}

static void in_CylinderShape3d(LubContext *ctx, const G_CylinderShape3d *from, LubCylinderShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->height = from->height;
  to->radius = from->radius;
  to->center_y = from->center_y;
  to->sides = from->sides;
}

static void in_ConeShape3d(LubContext *ctx, const G_ConeShape3d *from, LubConeShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->height = from->height;
  to->bottom_radius = from->bottom_radius;
  to->top_radius = from->top_radius;
  to->sides = from->sides;
}

static void in_HullShape3d(LubContext *ctx, const G_HullShape3d *from, LubHullShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->points_count = from->points->count;
  to->points = from->points->items;
  to->max_vertices = from->max_vertices;
}

static void in_MeshShape3d(LubContext *ctx, const G_MeshShape3d *from, LubMeshShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->positions_count = from->positions->count;
  to->positions = from->positions->items;
  to->indices_count = from->indices->count;
  to->indices = from->indices->items;
  to->scale = from->scale;
  to->weld_vertices = from->weld_vertices;
  to->weld_tolerance = from->weld_tolerance;
  to->median_split = from->median_split;
  to->identify_edges = from->identify_edges;
  to->materials_count = from->materials->count;
  to->materials = from->materials->items;
  to->material_indices_count = from->material_indices->count;
  to->material_indices = from->material_indices->items;
}

static void in_HeightFieldShape3d(LubContext *ctx, const G_HeightFieldShape3d *from, LubHeightFieldShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->heights_count = from->heights->count;
  to->heights = from->heights->items;
  to->x_count = from->x_count;
  to->z_count = from->z_count;
  to->scale = from->scale;
  to->clockwise_winding = from->clockwise_winding;
}

static void in_SolidShape3d(LubContext *ctx, const G_SolidShape3d *from, LubSolidShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_SOLID_SHAPE3D_SPHERE_SHAPE3D: {
      to->which = LUB_SOLID_SHAPE3D_SPHERE_SHAPE3D;
      in_SphereShape3d(ctx, from->of.sphere_shape3d, &to->of.sphere_shape3d);
      break;
    }
    case LUB_SOLID_SHAPE3D_BOX_SHAPE3D: {
      to->which = LUB_SOLID_SHAPE3D_BOX_SHAPE3D;
      in_BoxShape3d(ctx, from->of.box_shape3d, &to->of.box_shape3d);
      break;
    }
    case LUB_SOLID_SHAPE3D_CAPSULE_SHAPE3D: {
      to->which = LUB_SOLID_SHAPE3D_CAPSULE_SHAPE3D;
      to->of.capsule_shape3d = from->of.capsule_shape3d;
      break;
    }
  }
}

static void in_CompoundPart3d(LubContext *ctx, const G_CompoundPart3d *from, LubCompoundPart3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  in_SolidShape3d(ctx, &from->form, &to->form);
  to->material = from->material;
}

static void in_CompoundShape3d(LubContext *ctx, const G_CompoundShape3d *from, LubCompoundShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->parts_count = from->parts->count;
  {
    LubCompoundPart3d *all36 = room(ctx, from->parts->count, sizeof(LubCompoundPart3d));
    for (int32_t i36 = 0; i36 < from->parts->count; i36++) {
      in_CompoundPart3d(ctx, &((G_CompoundPart3d const *)from->parts->items)[i36], &all36[i36]);
    }
    to->parts = all36;
  }
}

static void in_Shape3d(LubContext *ctx, const G_Shape3d *from, LubShape3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_SHAPE3D_SPHERE_SHAPE3D: {
      to->which = LUB_SHAPE3D_SPHERE_SHAPE3D;
      in_SphereShape3d(ctx, from->of.sphere_shape3d, &to->of.sphere_shape3d);
      break;
    }
    case LUB_SHAPE3D_BOX_SHAPE3D: {
      to->which = LUB_SHAPE3D_BOX_SHAPE3D;
      in_BoxShape3d(ctx, from->of.box_shape3d, &to->of.box_shape3d);
      break;
    }
    case LUB_SHAPE3D_CAPSULE_SHAPE3D: {
      to->which = LUB_SHAPE3D_CAPSULE_SHAPE3D;
      to->of.capsule_shape3d = from->of.capsule_shape3d;
      break;
    }
    case LUB_SHAPE3D_CYLINDER_SHAPE3D: {
      to->which = LUB_SHAPE3D_CYLINDER_SHAPE3D;
      in_CylinderShape3d(ctx, from->of.cylinder_shape3d, &to->of.cylinder_shape3d);
      break;
    }
    case LUB_SHAPE3D_CONE_SHAPE3D: {
      to->which = LUB_SHAPE3D_CONE_SHAPE3D;
      in_ConeShape3d(ctx, from->of.cone_shape3d, &to->of.cone_shape3d);
      break;
    }
    case LUB_SHAPE3D_HULL_SHAPE3D: {
      to->which = LUB_SHAPE3D_HULL_SHAPE3D;
      in_HullShape3d(ctx, from->of.hull_shape3d, &to->of.hull_shape3d);
      break;
    }
    case LUB_SHAPE3D_MESH_SHAPE3D: {
      to->which = LUB_SHAPE3D_MESH_SHAPE3D;
      in_MeshShape3d(ctx, from->of.mesh_shape3d, &to->of.mesh_shape3d);
      break;
    }
    case LUB_SHAPE3D_HEIGHT_FIELD_SHAPE3D: {
      to->which = LUB_SHAPE3D_HEIGHT_FIELD_SHAPE3D;
      in_HeightFieldShape3d(ctx, from->of.height_field_shape3d, &to->of.height_field_shape3d);
      break;
    }
    case LUB_SHAPE3D_COMPOUND_SHAPE3D: {
      to->which = LUB_SHAPE3D_COMPOUND_SHAPE3D;
      in_CompoundShape3d(ctx, &from->of.compound_shape3d, &to->of.compound_shape3d);
      break;
    }
  }
}

static void in_DistanceJoint3d(LubContext *ctx, const G_DistanceJoint3d *from, LubDistanceJoint3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->length = from->length;
  if (from->spring.has) {
    to->has_spring = true;
    to->spring = from->spring.value;
  }
  if (from->limit.has) {
    to->has_limit = true;
    to->limit = from->limit.value;
  }
  if (from->motor.has) {
    to->has_motor = true;
    to->motor = from->motor.value;
  }
}

static void in_MotorJoint3d(LubContext *ctx, const G_MotorJoint3d *from, LubMotorJoint3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->velocity = from->velocity;
  to->angular_velocity = from->angular_velocity;
  to->max_force = from->max_force;
  to->max_torque = from->max_torque;
  to->linear_spring = from->linear_spring;
  to->angular_spring = from->angular_spring;
  to->max_spring_force = from->max_spring_force;
  to->max_spring_torque = from->max_spring_torque;
}

static void in_ParallelJoint3d(LubContext *ctx, const G_ParallelJoint3d *from, LubParallelJoint3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->axis = from->axis;
  to->spring = from->spring;
  to->max_torque = from->max_torque;
}

static void in_PrismaticJoint3d(LubContext *ctx, const G_PrismaticJoint3d *from, LubPrismaticJoint3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->axis = from->axis;
  if (from->spring.has) {
    to->has_spring = true;
    to->spring = from->spring.value;
  }
  to->target = from->target;
  if (from->limit.has) {
    to->has_limit = true;
    to->limit = from->limit.value;
  }
  if (from->motor.has) {
    to->has_motor = true;
    to->motor = from->motor.value;
  }
}

static void in_RevoluteJoint3d(LubContext *ctx, const G_RevoluteJoint3d *from, LubRevoluteJoint3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->axis = from->axis;
  if (from->spring.has) {
    to->has_spring = true;
    to->spring = from->spring.value;
  }
  to->target_angle = from->target_angle;
  if (from->limit.has) {
    to->has_limit = true;
    to->limit = from->limit.value;
  }
  if (from->motor.has) {
    to->has_motor = true;
    to->motor = from->motor.value;
  }
}

static void in_SphericalJoint3d(LubContext *ctx, const G_SphericalJoint3d *from, LubSphericalJoint3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->axis = from->axis;
  if (from->spring.has) {
    to->has_spring = true;
    to->spring = from->spring.value;
  }
  to->target_rotation = from->target_rotation;
  if (from->cone_limit.has) {
    to->has_cone_limit = true;
    to->cone_limit = from->cone_limit.value;
  }
  if (from->twist_limit.has) {
    to->has_twist_limit = true;
    to->twist_limit = from->twist_limit.value;
  }
  to->motor_velocity = from->motor_velocity;
  to->motor_max_torque = from->motor_max_torque;
}

static void in_WeldJoint3d(LubContext *ctx, const G_WeldJoint3d *from, LubWeldJoint3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  if (from->linear_spring.has) {
    to->has_linear_spring = true;
    to->linear_spring = from->linear_spring.value;
  }
  if (from->angular_spring.has) {
    to->has_angular_spring = true;
    to->angular_spring = from->angular_spring.value;
  }
}

static void in_WheelJoint3d(LubContext *ctx, const G_WheelJoint3d *from, LubWheelJoint3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->axis = from->axis;
  to->spin_axis = from->spin_axis;
  if (from->spring.has) {
    to->has_spring = true;
    to->spring = from->spring.value;
  }
  if (from->limit.has) {
    to->has_limit = true;
    to->limit = from->limit.value;
  }
  if (from->motor.has) {
    to->has_motor = true;
    to->motor = from->motor.value;
  }
  if (from->steering.has) {
    to->has_steering = true;
    to->steering = from->steering.value;
  }
  if (from->steering_limit.has) {
    to->has_steering_limit = true;
    to->steering_limit = from->steering_limit.value;
  }
}

static void in_MotionLockJoint3d(LubContext *ctx, const G_MotionLockJoint3d *from, LubMotionLockJoint3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->rotation = from->rotation;
  to->linear_x = from->linear_x;
  to->linear_y = from->linear_y;
  to->linear_z = from->linear_z;
  to->angular_xy = from->angular_xy;
}

static void in_JointKind3d(LubContext *ctx, const G_JointKind3d *from, LubJointKind3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  switch (from->which) {
    case LUB_JOINT_KIND3D_DISTANCE_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_DISTANCE_JOINT3D;
      in_DistanceJoint3d(ctx, from->of.distance_joint3d, &to->of.distance_joint3d);
      break;
    }
    case LUB_JOINT_KIND3D_FILTER_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_FILTER_JOINT3D;
      to->of.filter_joint3d = from->of.filter_joint3d;
      break;
    }
    case LUB_JOINT_KIND3D_MOTOR_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_MOTOR_JOINT3D;
      in_MotorJoint3d(ctx, from->of.motor_joint3d, &to->of.motor_joint3d);
      break;
    }
    case LUB_JOINT_KIND3D_PARALLEL_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_PARALLEL_JOINT3D;
      in_ParallelJoint3d(ctx, from->of.parallel_joint3d, &to->of.parallel_joint3d);
      break;
    }
    case LUB_JOINT_KIND3D_PRISMATIC_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_PRISMATIC_JOINT3D;
      in_PrismaticJoint3d(ctx, from->of.prismatic_joint3d, &to->of.prismatic_joint3d);
      break;
    }
    case LUB_JOINT_KIND3D_REVOLUTE_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_REVOLUTE_JOINT3D;
      in_RevoluteJoint3d(ctx, from->of.revolute_joint3d, &to->of.revolute_joint3d);
      break;
    }
    case LUB_JOINT_KIND3D_SPHERICAL_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_SPHERICAL_JOINT3D;
      in_SphericalJoint3d(ctx, from->of.spherical_joint3d, &to->of.spherical_joint3d);
      break;
    }
    case LUB_JOINT_KIND3D_WELD_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_WELD_JOINT3D;
      in_WeldJoint3d(ctx, from->of.weld_joint3d, &to->of.weld_joint3d);
      break;
    }
    case LUB_JOINT_KIND3D_WHEEL_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_WHEEL_JOINT3D;
      in_WheelJoint3d(ctx, from->of.wheel_joint3d, &to->of.wheel_joint3d);
      break;
    }
    case LUB_JOINT_KIND3D_MOTION_LOCK_JOINT3D: {
      to->which = LUB_JOINT_KIND3D_MOTION_LOCK_JOINT3D;
      in_MotionLockJoint3d(ctx, from->of.motion_lock_joint3d, &to->of.motion_lock_joint3d);
      break;
    }
  }
}

static void in_JointOptions3d(LubContext *ctx, const G_JointOptions3d *from, LubJointOptions3d *to) {
  (void)ctx;
  memset(to, 0, sizeof(*to));
  to->version = from->version;
  to->body_a = from->body_a;
  to->body_b = from->body_b;
  to->anchor_a = from->anchor_a;
  to->anchor_b = from->anchor_b;
  to->rest_rotation = from->rest_rotation;
  to->collide_connected = from->collide_connected;
  to->constraint = from->constraint;
  to->force_threshold = from->force_threshold;
  to->torque_threshold = from->torque_threshold;
  in_JointKind3d(ctx, &from->kind, &to->kind);
}

static void out_ShapeView3d(TcsHeap *heap, const LubShapeView3d *from, G_ShapeView3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->body = string(heap, from->body);
  to->shape = string(heap, from->shape);
  to->tag = string(heap, from->tag);
  to->material_name = string(heap, from->material_name);
  to->material_id = from->material_id;
  to->valid = from->valid;
}

static bool call_Phys3d_Step_filter(void *user, const LubShapeView3d *a0, const LubShapeView3d *a1) {
  const Callback *callback = user;
  TcsHeap *heap = callback->heap;
  G_ShapeView3d v0;
  out_ShapeView3d(heap, a0, &v0);
  G_ShapeView3d v1;
  out_ShapeView3d(heap, a1, &v1);
  void *arguments[] = {&v0, &v1};
  bool into;
  memset(&into, 0, sizeof(into));
  tcs_call_func(heap, callback->func, &into, arguments);
  return into;
}

static void out_Contact3d(TcsHeap *heap, const LubContact3d *from, G_Contact3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView3d(heap, &from->a, &to->a);
  out_ShapeView3d(heap, &from->b, &to->b);
  to->normal = from->normal;
  to->point_count = from->point_count;
  to->point = from->point;
  to->separation = from->separation;
}

static bool call_Phys3d_Step_preSolve(void *user, const LubContact3d *a0) {
  const Callback *callback = user;
  TcsHeap *heap = callback->heap;
  G_Contact3d v0;
  out_Contact3d(heap, a0, &v0);
  void *arguments[] = {&v0};
  bool into;
  memset(&into, 0, sizeof(into));
  tcs_call_func(heap, callback->func, &into, arguments);
  return into;
}

static float call_Phys3d_Step_friction(void *user, LubMaterialValue a0, LubMaterialValue a1) {
  const Callback *callback = user;
  TcsHeap *heap = callback->heap;
  void *arguments[] = {&a0, &a1};
  float into;
  memset(&into, 0, sizeof(into));
  tcs_call_func(heap, callback->func, &into, arguments);
  return into;
}

static float call_Phys3d_Step_restitution(void *user, LubMaterialValue a0, LubMaterialValue a1) {
  const Callback *callback = user;
  TcsHeap *heap = callback->heap;
  void *arguments[] = {&a0, &a1};
  float into;
  memset(&into, 0, sizeof(into));
  tcs_call_func(heap, callback->func, &into, arguments);
  return into;
}

static void out_JointView3d(TcsHeap *heap, const LubJointView3d *from, G_JointView3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->joint = string(heap, from->joint);
  to->type = from->type;
  to->a = string(heap, from->a);
  to->b = string(heap, from->b);
}

static void out_JointInfo3d(TcsHeap *heap, const LubJointInfo3d *from, G_JointInfo3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_JointView3d(heap, &from->view, &to->view);
  to->force = from->force;
  to->torque = from->torque;
  to->linear_separation = from->linear_separation;
  to->angular_separation = from->angular_separation;
  if (from->has_angle) {
    to->angle.has = 1;
    to->angle.value = from->angle;
  }
  if (from->has_translation) {
    to->translation.has = 1;
    to->translation.value = from->translation;
  }
  if (from->has_speed) {
    to->speed.has = 1;
    to->speed.value = from->speed;
  }
  if (from->has_length) {
    to->length.has = 1;
    to->length.value = from->length;
  }
  if (from->has_motor_force) {
    to->motor_force.has = 1;
    to->motor_force.value = from->motor_force;
  }
  if (from->has_motor_torque) {
    to->motor_torque.has = 1;
    to->motor_torque.value = from->motor_torque;
  }
  if (from->has_motor_torque_vector) {
    to->motor_torque_vector.has = 1;
    to->motor_torque_vector.value = from->motor_torque_vector;
  }
}

static void out_ShapeInfo3d(TcsHeap *heap, const LubShapeInfo3d *from, G_ShapeInfo3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView3d(heap, &from->view, &to->view);
  to->kind = from->kind;
  to->density = from->density;
  to->friction = from->friction;
  to->restitution = from->restitution;
  to->filter = from->filter;
  to->sensor = from->sensor;
  to->contact_events = from->contact_events;
  to->hit_events = from->hit_events;
  to->sensor_events = from->sensor_events;
  to->pre_solve = from->pre_solve;
  to->bounds = from->bounds;
}

static void out_RayHit3d(TcsHeap *heap, const LubRayHit3d *from, G_RayHit3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView3d(heap, &from->shape, &to->shape);
  to->point = from->point;
  to->normal = from->normal;
  to->fraction = from->fraction;
  to->material_id = from->material_id;
  to->triangle = from->triangle;
  to->child = from->child;
}

static void out_ContactEvent3d(TcsHeap *heap, const LubContactEvent3d *from, G_ContactEvent3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView3d(heap, &from->a, &to->a);
  out_ShapeView3d(heap, &from->b, &to->b);
  to->point = from->point;
  to->normal = from->normal;
  to->approach_speed = from->approach_speed;
}

static void out_SensorEvent3d(TcsHeap *heap, const LubSensorEvent3d *from, G_SensorEvent3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView3d(heap, &from->sensor, &to->sensor);
  out_ShapeView3d(heap, &from->visitor, &to->visitor);
}

static void out_BodyEvent3d(TcsHeap *heap, const LubBodyEvent3d *from, G_BodyEvent3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  to->body = string(heap, from->body);
  to->position = from->position;
  to->rotation = from->rotation;
  to->fell_asleep = from->fell_asleep;
}

static void out_MoverPlane3d(TcsHeap *heap, const LubMoverPlane3d *from, G_MoverPlane3d *to) {
  (void)heap;
  memset(to, 0, sizeof(*to));
  out_ShapeView3d(heap, &from->shape, &to->shape);
  to->point = from->point;
  to->normal = from->normal;
  to->depth = from->depth;
}


void Lub_App_Config(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_ConfigOptions *const *p_options = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_options));
  LubConfigOptions a_options;
  in_ConfigOptions(ctx, (*p_options), &a_options);
  done(heap, ctx, lub_app_config(ctx, &a_options));
}

void Lub_App_Quit(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  int32_t const *p_code = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_code));
  done(heap, ctx, lub_app_quit(ctx, *p_code));
}

void Lub_App_Quitting(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_app_quitting(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_App_Exporting(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_app_exporting(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_App_JustLoaded(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_app_just_loaded(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_App_TakeError(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubStr r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_app_take_error(ctx, &r_out));
  TcsString **to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    (*to) = string(heap, r_out);
  }
}

void Lub_App_Args(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  const LubStr *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_app_args(ctx, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i1 = 0; i1 < r_out_count; i1++) {
    ((TcsString **)(*to)->items)[i1] = string(heap, r_out[i1]);
  }
}

void Lub_App_Restart(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  done(heap, ctx, lub_app_restart(ctx, *p_app));
}

void Lub_App_Use(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  TcsString *const *p_module = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_module));
  TcsString *const *p_entry = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_entry));
  LubAppRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_app_use(ctx, text((*p_key)), text((*p_module)), text((*p_entry)), &r_out));
  LubAppRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_App_Edit(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  TcsString *const *p_path = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_path));
  TcsString *const *p_text = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_text));
  bool has_a_text = false;
  LubStr a_text;
  memset(&a_text, 0, sizeof(a_text));
  if ((*p_text)) {
    has_a_text = true;
    a_text = text((*p_text));
  }
  done(heap, ctx, lub_app_edit(ctx, *p_app, text((*p_path)), has_a_text ? &a_text : NULL));
}

void Lub_App_Step(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  LubTextureRef const *p_target = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_target));
  float const *p_dt = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_dt));
  G_StepInput *const *p_input = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_input));
  LubStepInput a_input;
  in_StepInput(ctx, (*p_input), &a_input);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_app_step(ctx, *p_app, *p_target, *p_dt, &a_input, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_App_Status(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  LubAppStatus r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_app_status(ctx, *p_app, &r_out));
  G_AppStatus *to = into;
  assert(types->result->size == sizeof(*to));
  out_AppStatus(heap, types->result, &r_out, &(*to));
}

void Lub_App_Save(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  int32_t const *p_slot = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_slot));
  LubStr r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_app_save(ctx, *p_app, *p_slot, &r_out));
  TcsString **to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    (*to) = string(heap, r_out);
  }
}

void Lub_App_Load(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  int32_t const *p_slot = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_slot));
  LubStr r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_app_load(ctx, *p_app, *p_slot, &r_out));
  TcsString **to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    (*to) = string(heap, r_out);
  }
}

void Lub_App_Drop(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  int32_t const *p_slot = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_slot));
  done(heap, ctx, lub_app_drop(ctx, *p_slot));
}

void Lub_App_SavedBytes(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  int32_t r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_app_saved_bytes(ctx, &r_out));
  int32_t *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Xr_Active(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_xr_active(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Xr_Focused(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_xr_focused(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Xr_View(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubXrEye const *p_eye = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_eye));
  float const *p_near = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_near));
  float const *p_far = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_far));
  LubXrView r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_xr_view(ctx, *p_eye, *p_near, *p_far, &r_out));
  G_Maybe_XrView *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Xr_Input(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubXrHand const *p_hand = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_hand));
  LubXrInput r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_xr_input(ctx, *p_hand, &r_out));
  G_Maybe_XrInput *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_XrInput(heap, &r_out, &to->value);
  }
}

void Lub_Gfx_BeginPass(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_PassOptions *const *p_options = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_options));
  LubPassOptions a_options;
  in_PassOptions(ctx, (*p_options), &a_options);
  done(heap, ctx, lub_gfx_begin_pass(ctx, &a_options));
}

void Lub_Gfx_EndPass(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  done(heap, ctx, lub_gfx_end_pass(ctx));
}

void Lub_Gfx_UseShader(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  TcsString *const *p_vertex = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_vertex));
  TcsString *const *p_fragment = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_fragment));
  LubShaderRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_shader(ctx, text((*p_key)), text((*p_vertex)), text((*p_fragment)), &r_out));
  LubShaderRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_UseShaderMade(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  TcsString *const *p_vertex = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_vertex));
  TcsString *const *p_fragment = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_fragment));
  int32_t const *p_version = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_version));
  LubShaderRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_shader_made(ctx, text((*p_key)), text((*p_vertex)), text((*p_fragment)), *p_version, &r_out));
  LubShaderRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_UseComputeShader(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  TcsString *const *p_source = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_source));
  LubShaderRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_compute_shader(ctx, text((*p_key)), text((*p_source)), &r_out));
  LubShaderRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_UseComputeShaderMade(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  TcsString *const *p_source = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_source));
  int32_t const *p_version = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_version));
  LubShaderRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_compute_shader_made(ctx, text((*p_key)), text((*p_source)), *p_version, &r_out));
  LubShaderRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_UseBuffer(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  TcsList *const *p_data = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_data));
  if (!is_numbers(types->parameters[1]->of)) tcs_stop(heap, "Gfx.UseBuffer: data must hold numbers, or record structs of numbers alone");
  int32_t const *p_version = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_version));
  LubBufferRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_buffer(ctx, text((*p_key)), (*p_data)->items, (*p_data)->count, (int32_t)types->parameters[1]->of->size, *p_version, &r_out));
  LubBufferRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_UseIndices(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  TcsList *const *p_indices = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_indices));
  const int32_t *a_indices;
  a_indices = (*p_indices)->items;
  int32_t const *p_version = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_version));
  LubBufferRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_indices(ctx, text((*p_key)), a_indices, (*p_indices)->count, *p_version, &r_out));
  LubBufferRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_UseBufferEmpty(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  int32_t const *p_bytes = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_bytes));
  LubBufferRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_buffer_empty(ctx, text((*p_key)), *p_bytes, &r_out));
  LubBufferRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_UseBufferMade(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  int32_t const *p_bytes = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_bytes));
  int32_t const *p_version = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_version));
  LubBufferRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_buffer_made(ctx, text((*p_key)), *p_bytes, *p_version, &r_out));
  LubBufferRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_KeepBuffer(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  int32_t const *p_version = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_version));
  LubBufferRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_gfx_keep_buffer(ctx, text((*p_key)), *p_version, &r_out));
  G_Maybe_BufferRef *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Gfx_FrameData(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsList *const *p_data = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_data));
  if (!is_numbers(types->parameters[0]->of)) tcs_stop(heap, "Gfx.FrameData: data must hold numbers, or record structs of numbers alone");
  LubFrameRange r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_frame_data(ctx, (*p_data)->items, (*p_data)->count, (int32_t)types->parameters[0]->of->size, &r_out));
  LubFrameRange *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_FrameIndices(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsList *const *p_indices = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_indices));
  const int32_t *a_indices;
  a_indices = (*p_indices)->items;
  LubFrameRange r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_frame_indices(ctx, a_indices, (*p_indices)->count, &r_out));
  LubFrameRange *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_UseTexture(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  int32_t const *p_width = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_width));
  int32_t const *p_height = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_height));
  LubGfxPixelFormat const *p_format = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_format));
  G_ByteSource const *p_pixels = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_pixels));
  LubByteSource a_pixels;
  in_ByteSource(ctx, &(*p_pixels), &a_pixels);
  int32_t const *p_version = arguments[5];
  assert(types->parameters[5]->size == sizeof(*p_version));
  G_TextureOptions *const *p_options = arguments[6];
  assert(types->parameters[6]->size == sizeof(*p_options));
  LubTextureOptions a_options;
  in_TextureOptions(ctx, (*p_options), &a_options);
  LubTextureRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_texture(ctx, text((*p_key)), *p_width, *p_height, *p_format, &a_pixels, *p_version, &a_options, &r_out));
  LubTextureRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_UseTextureEmpty(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  int32_t const *p_width = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_width));
  int32_t const *p_height = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_height));
  LubGfxPixelFormat const *p_format = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_format));
  G_TextureOptions *const *p_options = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_options));
  LubTextureOptions a_options;
  in_TextureOptions(ctx, (*p_options), &a_options);
  LubTextureRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_gfx_use_texture_empty(ctx, text((*p_key)), *p_width, *p_height, *p_format, &a_options, &r_out));
  LubTextureRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Gfx_KeepTexture(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  int32_t const *p_version = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_version));
  LubTextureRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_gfx_keep_texture(ctx, text((*p_key)), *p_version, &r_out));
  G_Maybe_TextureRef *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Gfx_Draw(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubShaderRef const *p_shader = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_shader));
  int32_t const *p_count = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_count));
  TcsList *const *p_bindings = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_bindings));
  const LubBinding *a_bindings;
  {
    LubBinding *all5 = room(ctx, (*p_bindings)->count, sizeof(LubBinding));
    for (int32_t i5 = 0; i5 < (*p_bindings)->count; i5++) {
      in_Binding(ctx, &((G_Binding const *)(*p_bindings)->items)[i5], &all5[i5]);
    }
    a_bindings = all5;
  }
  G_DrawOptions *const *p_options = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_options));
  LubDrawOptions a_options;
  in_DrawOptions(ctx, (*p_options), &a_options);
  int32_t const *p_instances = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_instances));
  done(heap, ctx, lub_gfx_draw(ctx, *p_shader, *p_count, a_bindings, (*p_bindings)->count, &a_options, *p_instances));
}

void Lub_Gfx_DrawMade(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_GpuCode const *p_corner = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_corner));
  LubGpuCode a_corner;
  in_GpuCode(ctx, &(*p_corner), &a_corner);
  G_GpuCode const *p_pixel = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_pixel));
  LubGpuCode a_pixel;
  in_GpuCode(ctx, &(*p_pixel), &a_pixel);
  int32_t const *p_count = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_count));
  TcsList *const *p_more = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_more));
  const LubBinding *a_more;
  {
    LubBinding *all7 = room(ctx, (*p_more)->count, sizeof(LubBinding));
    for (int32_t i7 = 0; i7 < (*p_more)->count; i7++) {
      in_Binding(ctx, &((G_Binding const *)(*p_more)->items)[i7], &all7[i7]);
    }
    a_more = all7;
  }
  G_DrawOptions *const *p_options = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_options));
  LubDrawOptions a_options;
  in_DrawOptions(ctx, (*p_options), &a_options);
  int32_t const *p_instances = arguments[5];
  assert(types->parameters[5]->size == sizeof(*p_instances));
  done(heap, ctx, lub_gfx_draw_made(ctx, &a_corner, &a_pixel, *p_count, a_more, (*p_more)->count, &a_options, *p_instances));
}

void Lub_Gfx_Dispatch(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubShaderRef const *p_shader = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_shader));
  int32_t const *p_x = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_x));
  int32_t const *p_y = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_y));
  int32_t const *p_z = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_z));
  TcsList *const *p_bindings = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_bindings));
  const LubBinding *a_bindings;
  {
    LubBinding *all8 = room(ctx, (*p_bindings)->count, sizeof(LubBinding));
    for (int32_t i8 = 0; i8 < (*p_bindings)->count; i8++) {
      in_Binding(ctx, &((G_Binding const *)(*p_bindings)->items)[i8], &all8[i8]);
    }
    a_bindings = all8;
  }
  done(heap, ctx, lub_gfx_dispatch(ctx, *p_shader, *p_x, *p_y, *p_z, a_bindings, (*p_bindings)->count));
}

void Lub_Gfx_Size(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  int32_t r_width;
  memset(&r_width, 0, sizeof(r_width));
  int32_t r_height;
  memset(&r_height, 0, sizeof(r_height));
  done(heap, ctx, lub_gfx_size(ctx, &r_width, &r_height));
  struct { int32_t width; int32_t height; } *to = into;
  to->width = r_width;
  to->height = r_height;
}

void Lub_Gfx_RequestRead(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  LubTextureRef const *p_texture = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_texture));
  int32_t const *p_id = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_id));
  done(heap, ctx, lub_gfx_request_read(ctx, text((*p_key)), *p_texture, *p_id));
}

void Lub_Gfx_TakeRead(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  LubTextureRead r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_gfx_take_read(ctx, text((*p_key)), &r_out));
  G_Maybe_TextureRead *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Gfx_Pick(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  LubTextureRef const *p_target = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_target));
  int32_t const *p_x = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_x));
  int32_t const *p_y = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_y));
  done(heap, ctx, lub_gfx_pick(ctx, *p_app, *p_target, *p_x, *p_y));
}

void Lub_Gfx_PickResult(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  LubPickHit r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_gfx_pick_result(ctx, *p_app, &r_out));
  G_Maybe_PickHit *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_PickHit(heap, types->result->of, &r_out, &to->value);
  }
}

void Lub_Input_KeyDown(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubKey const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_key_down(ctx, *p_key, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_KeyPressed(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubKey const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_key_pressed(ctx, *p_key, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_KeyReleased(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubKey const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_key_released(ctx, *p_key, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_MouseDown(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubMouseButton const *p_button = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_button));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_mouse_down(ctx, *p_button, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_MousePressed(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubMouseButton const *p_button = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_button));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_mouse_pressed(ctx, *p_button, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_MouseReleased(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubMouseButton const *p_button = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_button));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_mouse_released(ctx, *p_button, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_MousePos(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubVec2 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_mouse_pos(ctx, &r_out));
  LubVec2 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_MouseDelta(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubVec2 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_mouse_delta(ctx, &r_out));
  LubVec2 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_Events(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  const LubInputEvent *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_input_events(ctx, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i10 = 0; i10 < r_out_count; i10++) {
    out_InputEvent(heap, &r_out[i10], &((G_InputEvent *)(*to)->items)[i10]);
  }
}

void Lub_Input_Focused(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_focused(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_CaptureMouse(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool const *p_captured = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_captured));
  done(heap, ctx, lub_input_capture_mouse(ctx, *p_captured));
}

void Lub_Input_MouseCaptured(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_mouse_captured(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_GamepadConnected(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  int32_t const *p_slot = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_slot));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_gamepad_connected(ctx, *p_slot, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_GamepadAxis(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  int32_t const *p_slot = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_slot));
  LubInputPadAxis const *p_axis = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_axis));
  float r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_gamepad_axis(ctx, *p_slot, *p_axis, &r_out));
  float *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_GamepadDown(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  int32_t const *p_slot = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_slot));
  LubInputPadButton const *p_button = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_button));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_gamepad_down(ctx, *p_slot, *p_button, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_GamepadPressed(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  int32_t const *p_slot = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_slot));
  LubInputPadButton const *p_button = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_button));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_gamepad_pressed(ctx, *p_slot, *p_button, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Input_GamepadReleased(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  int32_t const *p_slot = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_slot));
  LubInputPadButton const *p_button = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_button));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_input_gamepad_released(ctx, *p_slot, *p_button, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Bytes_At(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBytes const *p_bytes = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_bytes));
  int32_t const *p_index = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_index));
  uint8_t r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_bytes_at(ctx, *p_bytes, *p_index, &r_out));
  uint8_t *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Bytes_ToList(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBytes const *p_bytes = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_bytes));
  const uint8_t *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_bytes_to_list(ctx, *p_bytes, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  if (r_out_count > 0) memcpy((*to)->items, r_out, (size_t)r_out_count * sizeof(*r_out));
}

void Lub_Io_LoadText(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  LubLoadedText r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_io_load_text(ctx, text((*p_path)), &r_out));
  G_LoadedText *to = into;
  assert(types->result->size == sizeof(*to));
  out_LoadedText(heap, &r_out, &(*to));
}

void Lub_Io_LoadBytes(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  LubLoadedBytes r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_io_load_bytes(ctx, text((*p_path)), &r_out));
  G_LoadedBytes *to = into;
  assert(types->result->size == sizeof(*to));
  out_LoadedBytes(heap, &r_out, &(*to));
}

void Lub_Io_LoadGltf(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  LubLoadedGltf r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_io_load_gltf(ctx, text((*p_path)), &r_out));
  G_LoadedGltf *to = into;
  assert(types->result->size == sizeof(*to));
  out_LoadedGltf(heap, types->result, &r_out, &(*to));
}

void Lub_Io_SaveText(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  TcsString *const *p_text = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_text));
  LubStr r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_io_save_text(ctx, text((*p_path)), text((*p_text)), &r_out));
  TcsString **to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    (*to) = string(heap, r_out);
  }
}

void Lub_Io_Stat(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  LubFileStat r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_io_stat(ctx, text((*p_path)), &r_out));
  LubFileStat *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Io_ListDirectory(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  const LubIoEntry *r_out = NULL;
  int32_t r_out_count = 0;
  bool has = done(heap, ctx, lub_io_list_directory(ctx, text((*p_path)), &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    (*to) = tcs_list(heap, types->result->of, r_out_count);
    for (int32_t i13 = 0; i13 < r_out_count; i13++) {
      out_IoEntry(heap, &r_out[i13], &((G_IoEntry *)(*to)->items)[i13]);
    }
  }
}

void Lub_Io_Remove(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  LubStr r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_io_remove(ctx, text((*p_path)), &r_out));
  TcsString **to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    (*to) = string(heap, r_out);
  }
}

void Lub_Io_RealPath(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  LubStr r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_io_real_path(ctx, text((*p_path)), &r_out));
  TcsString **to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    (*to) = string(heap, r_out);
  }
}

void Lub_Png_Load(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  LubLoadedImage r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_png_load(ctx, text((*p_path)), &r_out));
  G_LoadedImage *to = into;
  assert(types->result->size == sizeof(*to));
  out_LoadedImage(heap, &r_out, &(*to));
}

void Lub_Png_Save(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_path = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_path));
  G_ByteSource const *p_pixels = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_pixels));
  LubByteSource a_pixels;
  in_ByteSource(ctx, &(*p_pixels), &a_pixels);
  int32_t const *p_width = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_width));
  int32_t const *p_height = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_height));
  int32_t const *p_stride = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_stride));
  LubStr r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_png_save(ctx, text((*p_path)), &a_pixels, *p_width, *p_height, *p_stride, &r_out));
  TcsString **to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    (*to) = string(heap, r_out);
  }
}

void Lub_Mesh_SurfaceNets(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsList *const *p_grid = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_grid));
  const float *a_grid;
  a_grid = (*p_grid)->items;
  int32_t const *p_nx = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_nx));
  int32_t const *p_ny = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_ny));
  int32_t const *p_nz = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_nz));
  float const *p_cell = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_cell));
  LubVec3 const *p_origin = arguments[5];
  assert(types->parameters[5]->size == sizeof(*p_origin));
  LubMeshData r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_mesh_surface_nets(ctx, a_grid, (*p_grid)->count, *p_nx, *p_ny, *p_nz, *p_cell, *p_origin, &r_out));
  G_MeshData **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_object(heap, types->result);
  out_MeshData(heap, types->result, &r_out, (*to));
}

void Lub_Mesh_SdfMesh(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsList *const *p_nodes = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_nodes));
  const LubSdfNode *a_nodes;
  {
    LubSdfNode *all14 = room(ctx, (*p_nodes)->count, sizeof(LubSdfNode));
    for (int32_t i14 = 0; i14 < (*p_nodes)->count; i14++) {
      in_SdfNode(ctx, &((G_SdfNode const *)(*p_nodes)->items)[i14], &all14[i14]);
    }
    a_nodes = all14;
  }
  int32_t const *p_root = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_root));
  int32_t const *p_n = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_n));
  float const *p_skin_k = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_skin_k));
  LubMeshData r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_mesh_sdf_mesh(ctx, a_nodes, (*p_nodes)->count, *p_root, *p_n, *p_skin_k, &r_out));
  G_MeshData **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_object(heap, types->result);
  out_MeshData(heap, types->result, &r_out, (*to));
}

void Lub_Mesh_PartsMesh(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsList *const *p_parts = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_parts));
  const LubMeshPart *a_parts;
  a_parts = (*p_parts)->items;
  LubMeshData r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_mesh_parts_mesh(ctx, a_parts, (*p_parts)->count, &r_out));
  G_MeshData **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_object(heap, types->result);
  out_MeshData(heap, types->result, &r_out, (*to));
}

void Lub_Mesh_Interleave(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_MeshData *const *p_mesh = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_mesh));
  LubMeshData a_mesh;
  in_MeshData(ctx, (*p_mesh), &a_mesh);
  LubMeshLayout const *p_layout = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_layout));
  const float *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_mesh_interleave(ctx, &a_mesh, *p_layout, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  if (r_out_count > 0) memcpy((*to)->items, r_out, (size_t)r_out_count * sizeof(*r_out));
}

void Lub_Font_Metrics(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_ByteSource const *p_font = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_font));
  LubByteSource a_font;
  in_ByteSource(ctx, &(*p_font), &a_font);
  LubFontMetrics r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_font_metrics(ctx, &a_font, &r_out));
  G_Maybe_FontMetrics *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Font_Glyph(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_ByteSource const *p_font = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_font));
  LubByteSource a_font;
  in_ByteSource(ctx, &(*p_font), &a_font);
  int32_t const *p_codepoint = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_codepoint));
  float const *p_px = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_px));
  LubGlyphBitmap r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_font_glyph(ctx, &a_font, *p_codepoint, *p_px, &r_out));
  G_Maybe_GlyphBitmap *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_GlyphBitmap(heap, types->result->of, &r_out, &to->value);
  }
}

void Lub_Font_GlyphMesh(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_ByteSource const *p_font = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_font));
  LubByteSource a_font;
  in_ByteSource(ctx, &(*p_font), &a_font);
  int32_t const *p_codepoint = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_codepoint));
  float const *p_tolerance = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_tolerance));
  LubGlyphMesh r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_font_glyph_mesh(ctx, &a_font, *p_codepoint, *p_tolerance, &r_out));
  G_Maybe_GlyphMesh *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_GlyphMesh(heap, types->result->of, &r_out, &to->value);
  }
}

void Lub_Font_Kern(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_ByteSource const *p_font = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_font));
  LubByteSource a_font;
  in_ByteSource(ctx, &(*p_font), &a_font);
  int32_t const *p_left = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_left));
  int32_t const *p_right = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_right));
  float r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_font_kern(ctx, &a_font, *p_left, *p_right, &r_out));
  float *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Ui_Size(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  float r_width;
  memset(&r_width, 0, sizeof(r_width));
  float r_height;
  memset(&r_height, 0, sizeof(r_height));
  done(heap, ctx, lub_ui_size(ctx, &r_width, &r_height));
  struct { float width; float height; } *to = into;
  to->width = r_width;
  to->height = r_height;
}

void Lub_Ui_Render(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  done(heap, ctx, lub_ui_render(ctx));
}

void Lub_Ui_BeginWindow(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_title = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_title));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_ui_begin_window(ctx, text((*p_title)), &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Ui_EndWindow(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  done(heap, ctx, lub_ui_end_window(ctx));
}

void Lub_Ui_Text(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_text = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_text));
  done(heap, ctx, lub_ui_text(ctx, text((*p_text))));
}

void Lub_Ui_Button(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_label = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_label));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_ui_button(ctx, text((*p_label)), &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Ui_Checkbox(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_label = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_label));
  bool const *p_value = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_value));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_ui_checkbox(ctx, text((*p_label)), *p_value, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Ui_SliderFloat(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_label = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_label));
  float const *p_value = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_value));
  float const *p_min = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_min));
  float const *p_max = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_max));
  float r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_ui_slider_float(ctx, text((*p_label)), *p_value, *p_min, *p_max, &r_out));
  float *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Ui_SliderInt(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_label = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_label));
  int32_t const *p_value = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_value));
  int32_t const *p_min = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_min));
  int32_t const *p_max = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_max));
  int32_t r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_ui_slider_int(ctx, text((*p_label)), *p_value, *p_min, *p_max, &r_out));
  int32_t *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Ui_DragFloat(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_label = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_label));
  float const *p_value = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_value));
  float const *p_speed = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_speed));
  float const *p_min = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_min));
  float const *p_max = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_max));
  float r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_ui_drag_float(ctx, text((*p_label)), *p_value, *p_speed, *p_min, *p_max, &r_out));
  float *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Ui_ColorEdit(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_label = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_label));
  LubColor const *p_value = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_value));
  LubColor r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_ui_color_edit(ctx, text((*p_label)), *p_value, &r_out));
  LubColor *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Ui_Separator(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  done(heap, ctx, lub_ui_separator(ctx));
}

void Lub_Ui_SameLine(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  done(heap, ctx, lub_ui_same_line(ctx));
}

void Lub_Ui_TreeNode(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_label = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_label));
  bool const *p_default_open = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_default_open));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_ui_tree_node(ctx, text((*p_label)), *p_default_open, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Ui_TreePop(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  done(heap, ctx, lub_ui_tree_pop(ctx));
}

void Lub_Ui_SetNextWindow(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  float const *p_x = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_x));
  float const *p_y = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_y));
  float const *p_width = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_width));
  float const *p_height = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_height));
  done(heap, ctx, lub_ui_set_next_window(ctx, *p_x, *p_y, *p_width, *p_height));
}

void Lub_Ui_WantCaptureMouse(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_ui_want_capture_mouse(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Host_Available(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_host_available(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Host_Send(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_topic = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_topic));
  TcsString *const *p_payload = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_payload));
  done(heap, ctx, lub_host_send(ctx, text((*p_topic)), text((*p_payload))));
}

void Lub_Host_Poll(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubHostMessage r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_host_poll(ctx, &r_out));
  G_Maybe_HostMessage *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_HostMessage(heap, &r_out, &to->value);
  }
}

void Lub_Audio_UseSound(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  G_SampleSource const *p_samples = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_samples));
  LubSampleSource a_samples;
  in_SampleSource(ctx, &(*p_samples), &a_samples);
  int32_t const *p_channels = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_channels));
  int32_t const *p_rate = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_rate));
  int32_t const *p_version = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_version));
  LubSoundRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_audio_use_sound(ctx, text((*p_key)), &a_samples, *p_channels, *p_rate, *p_version, &r_out));
  LubSoundRef *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Audio_KeepSound(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  int32_t const *p_version = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_version));
  LubSoundRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_audio_keep_sound(ctx, text((*p_key)), *p_version, &r_out));
  G_Maybe_SoundRef *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Audio_Decode(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_ByteSource const *p_file = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_file));
  LubByteSource a_file;
  in_ByteSource(ctx, &(*p_file), &a_file);
  LubDecodedAudio r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_audio_decode(ctx, &a_file, &r_out));
  G_Maybe_DecodedAudio *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Audio_Play(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubSoundRef const *p_sound = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_sound));
  float const *p_volume = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_volume));
  float const *p_pitch = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_pitch));
  float const *p_pan = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_pan));
  done(heap, ctx, lub_audio_play(ctx, *p_sound, *p_volume, *p_pitch, *p_pan));
}

void Lub_Audio_Voice(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  LubSoundRef const *p_sound = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_sound));
  float const *p_volume = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_volume));
  float const *p_pitch = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_pitch));
  float const *p_pan = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_pan));
  bool const *p_loop = arguments[5];
  assert(types->parameters[5]->size == sizeof(*p_loop));
  done(heap, ctx, lub_audio_voice(ctx, text((*p_key)), *p_sound, *p_volume, *p_pitch, *p_pan, *p_loop));
}

void Lub_Audio_VoicePlaying(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_audio_voice_playing(ctx, text((*p_key)), &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Audio_MasterVolume(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  float const *p_volume = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_volume));
  done(heap, ctx, lub_audio_master_volume(ctx, *p_volume));
}

void Lub_Audio_Info(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAudioInfo r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_audio_info(ctx, &r_out));
  LubAudioInfo *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Sys_IsWeb(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_sys_is_web(ctx, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Sys_ActualFps(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  float r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_sys_actual_fps(ctx, &r_out));
  float *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Sys_Seconds(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  float r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_sys_seconds(ctx, &r_out));
  float *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Sys_TakeTrace(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  const LubStr *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_sys_take_trace(ctx, *p_app, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i16 = 0; i16 < r_out_count; i16++) {
    ((TcsString **)(*to)->items)[i16] = string(heap, r_out[i16]);
  }
}

void Lub_Sys_TakeTraceFor(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  const LubStr *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_sys_take_trace_for(ctx, *p_app, text((*p_key)), &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i17 = 0; i17 < r_out_count; i17++) {
    ((TcsString **)(*to)->items)[i17] = string(heap, r_out[i17]);
  }
}

void Lub_Sys_TakeValues(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  const LubTraceValue *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_sys_take_values(ctx, *p_app, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i18 = 0; i18 < r_out_count; i18++) {
    out_TraceValue(heap, &r_out[i18], &((G_TraceValue *)(*to)->items)[i18]);
  }
}

void Lub_Sys_Inspect(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  TcsString *const *p_path = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_path));
  int32_t const *p_offset = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_offset));
  int32_t const *p_count = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_count));
  const LubInspectNode *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_sys_inspect(ctx, *p_app, text((*p_path)), *p_offset, *p_count, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i19 = 0; i19 < r_out_count; i19++) {
    out_InspectNode(heap, &r_out[i19], &((G_InspectNode *)(*to)->items)[i19]);
  }
}

void Lub_Sys_InspectInstances(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  int32_t const *p_max_depth = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_max_depth));
  int32_t const *p_max_children = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_max_children));
  const LubInspectInstance *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_sys_inspect_instances(ctx, *p_app, *p_max_depth, *p_max_children, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i20 = 0; i20 < r_out_count; i20++) {
    out_InspectInstance(heap, &r_out[i20], &((G_InspectInstance *)(*to)->items)[i20]);
  }
}

void Lub_Sys_InspectPin(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  TcsString *const *p_path = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_path));
  done(heap, ctx, lub_sys_inspect_pin(ctx, *p_app, text((*p_key)), text((*p_path))));
}

void Lub_Sys_InspectPinned(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  TcsString *const *p_id = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_id));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_sys_inspect_pinned(ctx, *p_app, text((*p_key)), text((*p_id)), &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Sys_InspectSet(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  TcsString *const *p_path = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_path));
  TcsString *const *p_text = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_text));
  LubStr r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_sys_inspect_set(ctx, *p_app, text((*p_path)), text((*p_text)), &r_out));
  TcsString **to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    (*to) = string(heap, r_out);
  }
}

void Lub_Sys_ProfileLines(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  bool const *p_on = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_on));
  done(heap, ctx, lub_sys_profile_lines(ctx, *p_app, *p_on));
}

void Lub_Sys_TakeProfile(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  const LubProfileLine *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_sys_take_profile(ctx, *p_app, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i21 = 0; i21 < r_out_count; i21++) {
    out_ProfileLine(heap, &r_out[i21], &((G_ProfileLine *)(*to)->items)[i21]);
  }
}

void Lub_Sys_TakeGcPauses(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  const LubGcPause *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_sys_take_gc_pauses(ctx, *p_app, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  if (r_out_count > 0) memcpy((*to)->items, r_out, (size_t)r_out_count * sizeof(*r_out));
}

void Lub_Sys_TakeKept(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  const LubKeptObject *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_sys_take_kept(ctx, *p_app, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i22 = 0; i22 < r_out_count; i22++) {
    out_KeptObject(heap, &r_out[i22], &((G_KeptObject *)(*to)->items)[i22]);
  }
}

void Lub_Sys_TakeGpuPasses(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubAppRef const *p_app = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_app));
  const LubGpuPass *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_sys_take_gpu_passes(ctx, *p_app, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i23 = 0; i23 < r_out_count; i23++) {
    out_GpuPass(heap, &r_out[i23], &((G_GpuPass *)(*to)->items)[i23]);
  }
}

void Lub_Profiler_BeginScope(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_name = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_name));
  done(heap, ctx, lub_profiler_begin_scope(ctx, text((*p_name))));
}

void Lub_Profiler_EndScope(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_name = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_name));
  done(heap, ctx, lub_profiler_end_scope(ctx, text((*p_name))));
}

void Lub_Phys2d_World(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  G_WorldOptions2d *const *p_options = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_options));
  LubWorldOptions2d a_options;
  in_WorldOptions2d(ctx, (*p_options), &a_options);
  LubWorldRef2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_world(ctx, text((*p_key)), &a_options, &r_out));
  LubWorldRef2d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_Begin(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  bool const *p_prune = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_prune));
  done(heap, ctx, lub_phys2d_begin(ctx, *p_world, *p_prune));
}

void Lub_Phys2d_Body(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  G_BodyOptions2d *const *p_options = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_options));
  LubBodyOptions2d a_options;
  in_BodyOptions2d(ctx, (*p_options), &a_options);
  LubBodyRef2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_body(ctx, *p_world, text((*p_key)), &a_options, &r_out));
  LubBodyRef2d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_Shape(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  G_Shape2d const *p_form = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_form));
  LubShape2d a_form;
  in_Shape2d(ctx, &(*p_form), &a_form);
  G_ShapeOptions *const *p_options = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_options));
  LubShapeOptions a_options;
  in_ShapeOptions(ctx, (*p_options), &a_options);
  done(heap, ctx, lub_phys2d_shape(ctx, *p_body, text((*p_key)), &a_form, &a_options));
}

void Lub_Phys2d_Chain(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  TcsList *const *p_points = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_points));
  const LubVec2 *a_points;
  a_points = (*p_points)->items;
  G_ChainOptions2d *const *p_options = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_options));
  LubChainOptions2d a_options;
  in_ChainOptions2d(ctx, (*p_options), &a_options);
  done(heap, ctx, lub_phys2d_chain(ctx, *p_body, text((*p_key)), a_points, (*p_points)->count, &a_options));
}

void Lub_Phys2d_Joint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  G_JointOptions2d *const *p_options = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_options));
  LubJointOptions2d a_options;
  in_JointOptions2d(ctx, (*p_options), &a_options);
  done(heap, ctx, lub_phys2d_joint(ctx, *p_world, text((*p_key)), &a_options));
}

void Lub_Phys2d_Step(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  float const *p_dt = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_dt));
  TcsFunc *const *p_filter = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_filter));
  Callback a_filter = {heap, (*p_filter)};
  TcsFunc *const *p_pre_solve = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_pre_solve));
  Callback a_pre_solve = {heap, (*p_pre_solve)};
  TcsFunc *const *p_friction = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_friction));
  Callback a_friction = {heap, (*p_friction)};
  TcsFunc *const *p_restitution = arguments[5];
  assert(types->parameters[5]->size == sizeof(*p_restitution));
  Callback a_restitution = {heap, (*p_restitution)};
  done(heap, ctx, lub_phys2d_step(ctx, *p_world, *p_dt, a_filter.func ? call_Phys2d_Step_filter : NULL, &a_filter, a_pre_solve.func ? call_Phys2d_Step_preSolve : NULL, &a_pre_solve, a_friction.func ? call_Phys2d_Step_friction : NULL, &a_friction, a_restitution.func ? call_Phys2d_Step_restitution : NULL, &a_restitution));
}

void Lub_Phys2d_FindBody(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  LubBodyRef2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys2d_find_body(ctx, *p_world, text((*p_key)), &r_out));
  G_Maybe_BodyRef2d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Phys2d_FindShape(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  LubShapeRef2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys2d_find_shape(ctx, *p_body, text((*p_key)), &r_out));
  G_Maybe_ShapeRef2d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Phys2d_FindChain(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  LubChainRef2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys2d_find_chain(ctx, *p_body, text((*p_key)), &r_out));
  G_Maybe_ChainRef2d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Phys2d_FindJoint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  LubJointRef2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys2d_find_joint(ctx, *p_world, text((*p_key)), &r_out));
  G_Maybe_JointRef2d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Phys2d_BodyState(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubBodyState2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_body_state(ctx, *p_body, &r_out));
  LubBodyState2d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_Mass(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubMassData2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_mass(ctx, *p_body, &r_out));
  LubMassData2d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_WorldPoint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_point = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_point));
  LubVec2 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_world_point(ctx, *p_body, *p_point, &r_out));
  LubVec2 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_LocalPoint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_point = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_point));
  LubVec2 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_local_point(ctx, *p_body, *p_point, &r_out));
  LubVec2 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_VelocityAt(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_point = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_point));
  LubVec2 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_velocity_at(ctx, *p_body, *p_point, &r_out));
  LubVec2 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_BodyShapes(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  const LubShapeView2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_body_shapes(ctx, *p_body, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i24 = 0; i24 < r_out_count; i24++) {
    out_ShapeView2d(heap, &r_out[i24], &((G_ShapeView2d *)(*to)->items)[i24]);
  }
}

void Lub_Phys2d_BodyJoints(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  const LubJointView2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_body_joints(ctx, *p_body, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i25 = 0; i25 < r_out_count; i25++) {
    out_JointView2d(heap, &r_out[i25], &((G_JointView2d *)(*to)->items)[i25]);
  }
}

void Lub_Phys2d_BodyContacts(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  const LubContact2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_body_contacts(ctx, *p_body, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i26 = 0; i26 < r_out_count; i26++) {
    out_Contact2d(heap, &r_out[i26], &((G_Contact2d *)(*to)->items)[i26]);
  }
}

void Lub_Phys2d_ChainSegments(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubChainRef2d const *p_chain = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_chain));
  const LubShapeView2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_chain_segments(ctx, *p_chain, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i27 = 0; i27 < r_out_count; i27++) {
    out_ShapeView2d(heap, &r_out[i27], &((G_ShapeView2d *)(*to)->items)[i27]);
  }
}

void Lub_Phys2d_JointInfo(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubJointRef2d const *p_joint = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_joint));
  LubJointInfo2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_joint_info(ctx, *p_joint, &r_out));
  G_JointInfo2d *to = into;
  assert(types->result->size == sizeof(*to));
  out_JointInfo2d(heap, &r_out, &(*to));
}

void Lub_Phys2d_ShapeInfo(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubShapeRef2d const *p_shape = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_shape));
  LubShapeInfo2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_shape_info(ctx, *p_shape, &r_out));
  G_ShapeInfo2d *to = into;
  assert(types->result->size == sizeof(*to));
  out_ShapeInfo2d(heap, &r_out, &(*to));
}

void Lub_Phys2d_ShapeTestPoint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubShapeRef2d const *p_shape = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_shape));
  LubVec2 const *p_point = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_point));
  bool r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_shape_test_point(ctx, *p_shape, *p_point, &r_out));
  bool *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_ShapeClosestPoint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubShapeRef2d const *p_shape = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_shape));
  LubVec2 const *p_point = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_point));
  LubVec2 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_shape_closest_point(ctx, *p_shape, *p_point, &r_out));
  LubVec2 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_ShapeRaycast(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubShapeRef2d const *p_shape = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_shape));
  LubVec2 const *p_from = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_from));
  LubVec2 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubRayHit2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys2d_shape_raycast(ctx, *p_shape, *p_from, *p_translation, &r_out));
  G_Maybe_RayHit2d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_RayHit2d(heap, &r_out, &to->value);
  }
}

void Lub_Phys2d_WorldInfo(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubWorldInfo2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_world_info(ctx, *p_world, &r_out));
  LubWorldInfo2d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_StepInfo(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubStepInfo r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_step_info(ctx, *p_world, &r_out));
  LubStepInfo *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_Contacts(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubPhys2dEventKind const *p_kind = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_kind));
  const LubContactEvent2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_contacts(ctx, *p_world, *p_kind, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i28 = 0; i28 < r_out_count; i28++) {
    out_ContactEvent2d(heap, &r_out[i28], &((G_ContactEvent2d *)(*to)->items)[i28]);
  }
}

void Lub_Phys2d_Sensors(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubPhys2dEventKind const *p_kind = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_kind));
  const LubSensorEvent2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_sensors(ctx, *p_world, *p_kind, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i29 = 0; i29 < r_out_count; i29++) {
    out_SensorEvent2d(heap, &r_out[i29], &((G_SensorEvent2d *)(*to)->items)[i29]);
  }
}

void Lub_Phys2d_BodyEvents(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  const LubBodyEvent2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_body_events(ctx, *p_world, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i30 = 0; i30 < r_out_count; i30++) {
    out_BodyEvent2d(heap, &r_out[i30], &((G_BodyEvent2d *)(*to)->items)[i30]);
  }
}

void Lub_Phys2d_Raycast(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubVec2 const *p_from = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_from));
  LubVec2 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  LubRayHit2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys2d_raycast(ctx, *p_world, *p_from, *p_translation, *p_filter, &r_out));
  G_Maybe_RayHit2d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_RayHit2d(heap, &r_out, &to->value);
  }
}

void Lub_Phys2d_RaycastAll(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubVec2 const *p_from = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_from));
  LubVec2 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  const LubRayHit2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_raycast_all(ctx, *p_world, *p_from, *p_translation, *p_filter, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i31 = 0; i31 < r_out_count; i31++) {
    out_RayHit2d(heap, &r_out[i31], &((G_RayHit2d *)(*to)->items)[i31]);
  }
}

void Lub_Phys2d_ShapeCast(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  G_Shape2d const *p_form = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_form));
  LubShape2d a_form;
  in_Shape2d(ctx, &(*p_form), &a_form);
  LubVec2 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  LubRayHit2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys2d_shape_cast(ctx, *p_world, &a_form, *p_translation, *p_filter, &r_out));
  G_Maybe_RayHit2d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_RayHit2d(heap, &r_out, &to->value);
  }
}

void Lub_Phys2d_ShapeCastAll(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  G_Shape2d const *p_form = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_form));
  LubShape2d a_form;
  in_Shape2d(ctx, &(*p_form), &a_form);
  LubVec2 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  const LubRayHit2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_shape_cast_all(ctx, *p_world, &a_form, *p_translation, *p_filter, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i32 = 0; i32 < r_out_count; i32++) {
    out_RayHit2d(heap, &r_out[i32], &((G_RayHit2d *)(*to)->items)[i32]);
  }
}

void Lub_Phys2d_OverlapBounds(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubBounds2d const *p_bounds = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_bounds));
  LubCollisionFilter const *p_filter = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_filter));
  const LubShapeView2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_overlap_bounds(ctx, *p_world, *p_bounds, *p_filter, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i33 = 0; i33 < r_out_count; i33++) {
    out_ShapeView2d(heap, &r_out[i33], &((G_ShapeView2d *)(*to)->items)[i33]);
  }
}

void Lub_Phys2d_CastMover(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubCapsuleShape2d const *p_mover = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_mover));
  LubVec2 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  float r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_cast_mover(ctx, *p_world, *p_mover, *p_translation, *p_filter, &r_out));
  float *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_CollideMover(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubCapsuleShape2d const *p_mover = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_mover));
  LubCollisionFilter const *p_filter = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_filter));
  const LubMoverPlane2d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys2d_collide_mover(ctx, *p_world, *p_mover, *p_filter, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i34 = 0; i34 < r_out_count; i34++) {
    out_MoverPlane2d(heap, &r_out[i34], &((G_MoverPlane2d *)(*to)->items)[i34]);
  }
}

void Lub_Phys2d_Explode(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubVec2 const *p_position = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_position));
  float const *p_radius = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_radius));
  float const *p_falloff = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_falloff));
  float const *p_impulse_per_length = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_impulse_per_length));
  int64_t const *p_mask = arguments[5];
  assert(types->parameters[5]->size == sizeof(*p_mask));
  done(heap, ctx, lub_phys2d_explode(ctx, *p_world, *p_position, *p_radius, *p_falloff, *p_impulse_per_length, *p_mask));
}

void Lub_Phys2d_Debug(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  G_DebugOptions2d *const *p_options = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_options));
  LubDebugOptions2d a_options;
  in_DebugOptions2d(ctx, (*p_options), &a_options);
  LubDebugShapes2d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_debug(ctx, *p_world, &a_options, &r_out));
  G_DebugShapes2d *to = into;
  assert(types->result->size == sizeof(*to));
  out_DebugShapes2d(heap, types->result, &r_out, &(*to));
}

void Lub_Phys2d_Profile(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubPhysicsProfile r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_profile(ctx, *p_world, &r_out));
  LubPhysicsProfile *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_Counters(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef2d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubPhysicsCounters r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys2d_counters(ctx, *p_world, &r_out));
  LubPhysicsCounters *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys2d_AddForce(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_force = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_force));
  bool const *p_wake = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_add_force(ctx, *p_body, *p_force, *p_wake));
}

void Lub_Phys2d_AddForceAt(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_force = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_force));
  LubVec2 const *p_point = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_point));
  bool const *p_wake = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_add_force_at(ctx, *p_body, *p_force, *p_point, *p_wake));
}

void Lub_Phys2d_AddImpulse(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_impulse = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_impulse));
  bool const *p_wake = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_add_impulse(ctx, *p_body, *p_impulse, *p_wake));
}

void Lub_Phys2d_AddImpulseAt(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_impulse = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_impulse));
  LubVec2 const *p_point = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_point));
  bool const *p_wake = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_add_impulse_at(ctx, *p_body, *p_impulse, *p_point, *p_wake));
}

void Lub_Phys2d_AddTorque(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  float const *p_torque = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_torque));
  bool const *p_wake = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_add_torque(ctx, *p_body, *p_torque, *p_wake));
}

void Lub_Phys2d_AddAngularImpulse(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  float const *p_impulse = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_impulse));
  bool const *p_wake = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_add_angular_impulse(ctx, *p_body, *p_impulse, *p_wake));
}

void Lub_Phys2d_SetVelocity(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_velocity = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_velocity));
  float const *p_angular_velocity = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_angular_velocity));
  bool const *p_wake = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_set_velocity(ctx, *p_body, *p_velocity, *p_angular_velocity, *p_wake));
}

void Lub_Phys2d_Teleport(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_position = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_position));
  float const *p_angle = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_angle));
  bool const *p_wake = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_teleport(ctx, *p_body, *p_position, *p_angle, *p_wake));
}

void Lub_Phys2d_SetTarget(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec2 const *p_position = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_position));
  float const *p_angle = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_angle));
  float const *p_seconds = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_seconds));
  bool const *p_wake = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_set_target(ctx, *p_body, *p_position, *p_angle, *p_seconds, *p_wake));
}

void Lub_Phys2d_SetMass(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef2d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  float const *p_mass = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_mass));
  float const *p_inertia = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_inertia));
  LubVec2 const *p_center = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_center));
  bool const *p_wake = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys2d_set_mass(ctx, *p_body, *p_mass, *p_inertia, *p_center, *p_wake));
}

void Lub_Phys3d_World(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  G_WorldOptions3d *const *p_options = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_options));
  LubWorldOptions3d a_options;
  in_WorldOptions3d(ctx, (*p_options), &a_options);
  LubWorldRef3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_world(ctx, text((*p_key)), &a_options, &r_out));
  LubWorldRef3d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_Begin(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  bool const *p_prune = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_prune));
  done(heap, ctx, lub_phys3d_begin(ctx, *p_world, *p_prune));
}

void Lub_Phys3d_Body(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  G_BodyOptions3d *const *p_options = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_options));
  LubBodyOptions3d a_options;
  in_BodyOptions3d(ctx, (*p_options), &a_options);
  LubBodyRef3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_body(ctx, *p_world, text((*p_key)), &a_options, &r_out));
  LubBodyRef3d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_Shape(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  G_Shape3d const *p_form = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_form));
  LubShape3d a_form;
  in_Shape3d(ctx, &(*p_form), &a_form);
  G_ShapeOptions *const *p_options = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_options));
  LubShapeOptions a_options;
  in_ShapeOptions(ctx, (*p_options), &a_options);
  done(heap, ctx, lub_phys3d_shape(ctx, *p_body, text((*p_key)), &a_form, &a_options));
}

void Lub_Phys3d_Joint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  G_JointOptions3d *const *p_options = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_options));
  LubJointOptions3d a_options;
  in_JointOptions3d(ctx, (*p_options), &a_options);
  done(heap, ctx, lub_phys3d_joint(ctx, *p_world, text((*p_key)), &a_options));
}

void Lub_Phys3d_Step(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  float const *p_dt = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_dt));
  TcsFunc *const *p_filter = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_filter));
  Callback a_filter = {heap, (*p_filter)};
  TcsFunc *const *p_pre_solve = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_pre_solve));
  Callback a_pre_solve = {heap, (*p_pre_solve)};
  TcsFunc *const *p_friction = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_friction));
  Callback a_friction = {heap, (*p_friction)};
  TcsFunc *const *p_restitution = arguments[5];
  assert(types->parameters[5]->size == sizeof(*p_restitution));
  Callback a_restitution = {heap, (*p_restitution)};
  done(heap, ctx, lub_phys3d_step(ctx, *p_world, *p_dt, a_filter.func ? call_Phys3d_Step_filter : NULL, &a_filter, a_pre_solve.func ? call_Phys3d_Step_preSolve : NULL, &a_pre_solve, a_friction.func ? call_Phys3d_Step_friction : NULL, &a_friction, a_restitution.func ? call_Phys3d_Step_restitution : NULL, &a_restitution));
}

void Lub_Phys3d_FindBody(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  LubBodyRef3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys3d_find_body(ctx, *p_world, text((*p_key)), &r_out));
  G_Maybe_BodyRef3d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Phys3d_FindShape(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  LubShapeRef3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys3d_find_shape(ctx, *p_body, text((*p_key)), &r_out));
  G_Maybe_ShapeRef3d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Phys3d_FindJoint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  TcsString *const *p_key = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_key));
  LubJointRef3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys3d_find_joint(ctx, *p_world, text((*p_key)), &r_out));
  G_Maybe_JointRef3d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lub_Phys3d_BodyState(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubBodyState3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_body_state(ctx, *p_body, &r_out));
  LubBodyState3d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_Mass(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubMassData3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_mass(ctx, *p_body, &r_out));
  LubMassData3d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_WorldPoint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_point = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_point));
  LubVec3 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_world_point(ctx, *p_body, *p_point, &r_out));
  LubVec3 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_LocalPoint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_point = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_point));
  LubVec3 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_local_point(ctx, *p_body, *p_point, &r_out));
  LubVec3 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_VelocityAt(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_point = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_point));
  LubVec3 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_velocity_at(ctx, *p_body, *p_point, &r_out));
  LubVec3 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_BodyShapes(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  const LubShapeView3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_body_shapes(ctx, *p_body, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i37 = 0; i37 < r_out_count; i37++) {
    out_ShapeView3d(heap, &r_out[i37], &((G_ShapeView3d *)(*to)->items)[i37]);
  }
}

void Lub_Phys3d_BodyJoints(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  const LubJointView3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_body_joints(ctx, *p_body, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i38 = 0; i38 < r_out_count; i38++) {
    out_JointView3d(heap, &r_out[i38], &((G_JointView3d *)(*to)->items)[i38]);
  }
}

void Lub_Phys3d_BodyContacts(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  const LubContact3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_body_contacts(ctx, *p_body, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i39 = 0; i39 < r_out_count; i39++) {
    out_Contact3d(heap, &r_out[i39], &((G_Contact3d *)(*to)->items)[i39]);
  }
}

void Lub_Phys3d_JointInfo(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubJointRef3d const *p_joint = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_joint));
  LubJointInfo3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_joint_info(ctx, *p_joint, &r_out));
  G_JointInfo3d *to = into;
  assert(types->result->size == sizeof(*to));
  out_JointInfo3d(heap, &r_out, &(*to));
}

void Lub_Phys3d_ShapeInfo(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubShapeRef3d const *p_shape = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_shape));
  LubShapeInfo3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_shape_info(ctx, *p_shape, &r_out));
  G_ShapeInfo3d *to = into;
  assert(types->result->size == sizeof(*to));
  out_ShapeInfo3d(heap, &r_out, &(*to));
}

void Lub_Phys3d_ShapeClosestPoint(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubShapeRef3d const *p_shape = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_shape));
  LubVec3 const *p_point = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_point));
  LubVec3 r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_shape_closest_point(ctx, *p_shape, *p_point, &r_out));
  LubVec3 *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_ShapeRaycast(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubShapeRef3d const *p_shape = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_shape));
  LubVec3 const *p_from = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_from));
  LubVec3 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubRayHit3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys3d_shape_raycast(ctx, *p_shape, *p_from, *p_translation, &r_out));
  G_Maybe_RayHit3d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_RayHit3d(heap, &r_out, &to->value);
  }
}

void Lub_Phys3d_WorldInfo(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubWorldInfo3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_world_info(ctx, *p_world, &r_out));
  LubWorldInfo3d *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_StepInfo(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubStepInfo r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_step_info(ctx, *p_world, &r_out));
  LubStepInfo *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_Contacts(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubPhys3dEventKind const *p_kind = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_kind));
  const LubContactEvent3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_contacts(ctx, *p_world, *p_kind, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i40 = 0; i40 < r_out_count; i40++) {
    out_ContactEvent3d(heap, &r_out[i40], &((G_ContactEvent3d *)(*to)->items)[i40]);
  }
}

void Lub_Phys3d_Sensors(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubPhys3dEventKind const *p_kind = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_kind));
  const LubSensorEvent3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_sensors(ctx, *p_world, *p_kind, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i41 = 0; i41 < r_out_count; i41++) {
    out_SensorEvent3d(heap, &r_out[i41], &((G_SensorEvent3d *)(*to)->items)[i41]);
  }
}

void Lub_Phys3d_BodyEvents(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  const LubBodyEvent3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_body_events(ctx, *p_world, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i42 = 0; i42 < r_out_count; i42++) {
    out_BodyEvent3d(heap, &r_out[i42], &((G_BodyEvent3d *)(*to)->items)[i42]);
  }
}

void Lub_Phys3d_JointEvents(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  const LubJointView3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_joint_events(ctx, *p_world, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i43 = 0; i43 < r_out_count; i43++) {
    out_JointView3d(heap, &r_out[i43], &((G_JointView3d *)(*to)->items)[i43]);
  }
}

void Lub_Phys3d_Raycast(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubVec3 const *p_from = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_from));
  LubVec3 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  LubRayHit3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys3d_raycast(ctx, *p_world, *p_from, *p_translation, *p_filter, &r_out));
  G_Maybe_RayHit3d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_RayHit3d(heap, &r_out, &to->value);
  }
}

void Lub_Phys3d_RaycastAll(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubVec3 const *p_from = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_from));
  LubVec3 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  const LubRayHit3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_raycast_all(ctx, *p_world, *p_from, *p_translation, *p_filter, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i44 = 0; i44 < r_out_count; i44++) {
    out_RayHit3d(heap, &r_out[i44], &((G_RayHit3d *)(*to)->items)[i44]);
  }
}

void Lub_Phys3d_ShapeCast(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  G_SolidShape3d const *p_form = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_form));
  LubSolidShape3d a_form;
  in_SolidShape3d(ctx, &(*p_form), &a_form);
  LubVec3 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  LubRayHit3d r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lub_phys3d_shape_cast(ctx, *p_world, &a_form, *p_translation, *p_filter, &r_out));
  G_Maybe_RayHit3d *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    out_RayHit3d(heap, &r_out, &to->value);
  }
}

void Lub_Phys3d_ShapeCastAll(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  G_SolidShape3d const *p_form = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_form));
  LubSolidShape3d a_form;
  in_SolidShape3d(ctx, &(*p_form), &a_form);
  LubVec3 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  const LubRayHit3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_shape_cast_all(ctx, *p_world, &a_form, *p_translation, *p_filter, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i45 = 0; i45 < r_out_count; i45++) {
    out_RayHit3d(heap, &r_out[i45], &((G_RayHit3d *)(*to)->items)[i45]);
  }
}

void Lub_Phys3d_OverlapBounds(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubBounds3d const *p_bounds = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_bounds));
  LubCollisionFilter const *p_filter = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_filter));
  const LubShapeView3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_overlap_bounds(ctx, *p_world, *p_bounds, *p_filter, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i46 = 0; i46 < r_out_count; i46++) {
    out_ShapeView3d(heap, &r_out[i46], &((G_ShapeView3d *)(*to)->items)[i46]);
  }
}

void Lub_Phys3d_OverlapShape(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  G_SolidShape3d const *p_form = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_form));
  LubSolidShape3d a_form;
  in_SolidShape3d(ctx, &(*p_form), &a_form);
  LubCollisionFilter const *p_filter = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_filter));
  const LubShapeView3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_overlap_shape(ctx, *p_world, &a_form, *p_filter, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i47 = 0; i47 < r_out_count; i47++) {
    out_ShapeView3d(heap, &r_out[i47], &((G_ShapeView3d *)(*to)->items)[i47]);
  }
}

void Lub_Phys3d_CastMover(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubCapsuleShape3d const *p_mover = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_mover));
  LubVec3 const *p_translation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_translation));
  LubCollisionFilter const *p_filter = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_filter));
  float r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_cast_mover(ctx, *p_world, *p_mover, *p_translation, *p_filter, &r_out));
  float *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_CollideMover(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubCapsuleShape3d const *p_mover = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_mover));
  LubCollisionFilter const *p_filter = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_filter));
  const LubMoverPlane3d *r_out = NULL;
  int32_t r_out_count = 0;
  done(heap, ctx, lub_phys3d_collide_mover(ctx, *p_world, *p_mover, *p_filter, &r_out, &r_out_count));
  TcsList **to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = tcs_list(heap, types->result, r_out_count);
  for (int32_t i48 = 0; i48 < r_out_count; i48++) {
    out_MoverPlane3d(heap, &r_out[i48], &((G_MoverPlane3d *)(*to)->items)[i48]);
  }
}

void Lub_Phys3d_Profile(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubPhysicsProfile r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_profile(ctx, *p_world, &r_out));
  LubPhysicsProfile *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_Counters(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubWorldRef3d const *p_world = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_world));
  LubPhysicsCounters r_out;
  memset(&r_out, 0, sizeof(r_out));
  done(heap, ctx, lub_phys3d_counters(ctx, *p_world, &r_out));
  LubPhysicsCounters *to = into;
  assert(types->result->size == sizeof(*to));
  (*to) = r_out;
}

void Lub_Phys3d_AddForce(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_force = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_force));
  bool const *p_wake = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys3d_add_force(ctx, *p_body, *p_force, *p_wake));
}

void Lub_Phys3d_AddForceAt(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_force = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_force));
  LubVec3 const *p_point = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_point));
  bool const *p_wake = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys3d_add_force_at(ctx, *p_body, *p_force, *p_point, *p_wake));
}

void Lub_Phys3d_AddImpulse(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_impulse = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_impulse));
  bool const *p_wake = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys3d_add_impulse(ctx, *p_body, *p_impulse, *p_wake));
}

void Lub_Phys3d_AddImpulseAt(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_impulse = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_impulse));
  LubVec3 const *p_point = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_point));
  bool const *p_wake = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys3d_add_impulse_at(ctx, *p_body, *p_impulse, *p_point, *p_wake));
}

void Lub_Phys3d_AddTorque(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_torque = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_torque));
  bool const *p_wake = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys3d_add_torque(ctx, *p_body, *p_torque, *p_wake));
}

void Lub_Phys3d_AddAngularImpulse(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_impulse = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_impulse));
  bool const *p_wake = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys3d_add_angular_impulse(ctx, *p_body, *p_impulse, *p_wake));
}

void Lub_Phys3d_SetVelocity(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_velocity = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_velocity));
  LubVec3 const *p_angular_velocity = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_angular_velocity));
  bool const *p_wake = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys3d_set_velocity(ctx, *p_body, *p_velocity, *p_angular_velocity, *p_wake));
}

void Lub_Phys3d_Teleport(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_position = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_position));
  LubQuat const *p_rotation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_rotation));
  bool const *p_wake = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys3d_teleport(ctx, *p_body, *p_position, *p_rotation, *p_wake));
}

void Lub_Phys3d_SetTarget(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  LubBodyRef3d const *p_body = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_body));
  LubVec3 const *p_position = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_position));
  LubQuat const *p_rotation = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_rotation));
  float const *p_seconds = arguments[3];
  assert(types->parameters[3]->size == sizeof(*p_seconds));
  bool const *p_wake = arguments[4];
  assert(types->parameters[4]->size == sizeof(*p_wake));
  done(heap, ctx, lub_phys3d_set_target(ctx, *p_body, *p_position, *p_rotation, *p_seconds, *p_wake));
}

void Lubx_Vorbis_Decode(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  G_ByteSource const *p_file = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_file));
  LubByteSource a_file;
  in_ByteSource(ctx, &(*p_file), &a_file);
  LubDecodedAudio r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lubx_vorbis_decode(ctx, &a_file, &r_out));
  G_Maybe_DecodedAudio *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

void Lubx_Vorbis_UseSound(TcsHeap *heap, void *into, void *const *arguments, const TcsSignature *types) {
  (void)into;
  (void)arguments;
  (void)types;
  LubContext *ctx = tcs_host(heap);
  TcsString *const *p_key = arguments[0];
  assert(types->parameters[0]->size == sizeof(*p_key));
  G_ByteSource const *p_file = arguments[1];
  assert(types->parameters[1]->size == sizeof(*p_file));
  LubByteSource a_file;
  in_ByteSource(ctx, &(*p_file), &a_file);
  int32_t const *p_version = arguments[2];
  assert(types->parameters[2]->size == sizeof(*p_version));
  LubSoundRef r_out;
  memset(&r_out, 0, sizeof(r_out));
  bool has = done(heap, ctx, lubx_vorbis_use_sound(ctx, text((*p_key)), &a_file, *p_version, &r_out));
  G_Maybe_SoundRef *to = into;
  assert(types->result->size == sizeof(*to));
  memset(to, 0, sizeof(*to));
  if (has) {
    to->has = 1;
    to->value = r_out;
  }
}

const TcsExternal lub_externals[] = {
  {"Lub_App_Config", Lub_App_Config},
  {"Lub_App_Quit", Lub_App_Quit},
  {"Lub_App_Quitting", Lub_App_Quitting},
  {"Lub_App_Exporting", Lub_App_Exporting},
  {"Lub_App_JustLoaded", Lub_App_JustLoaded},
  {"Lub_App_TakeError", Lub_App_TakeError},
  {"Lub_App_Args", Lub_App_Args},
  {"Lub_App_Restart", Lub_App_Restart},
  {"Lub_App_Use", Lub_App_Use},
  {"Lub_App_Edit", Lub_App_Edit},
  {"Lub_App_Step", Lub_App_Step},
  {"Lub_App_Status", Lub_App_Status},
  {"Lub_App_Save", Lub_App_Save},
  {"Lub_App_Load", Lub_App_Load},
  {"Lub_App_Drop", Lub_App_Drop},
  {"Lub_App_SavedBytes", Lub_App_SavedBytes},
  {"Lub_Xr_Active", Lub_Xr_Active},
  {"Lub_Xr_Focused", Lub_Xr_Focused},
  {"Lub_Xr_View", Lub_Xr_View},
  {"Lub_Xr_Input", Lub_Xr_Input},
  {"Lub_Gfx_BeginPass", Lub_Gfx_BeginPass},
  {"Lub_Gfx_EndPass", Lub_Gfx_EndPass},
  {"Lub_Gfx_UseShader", Lub_Gfx_UseShader},
  {"Lub_Gfx_UseShaderMade", Lub_Gfx_UseShaderMade},
  {"Lub_Gfx_UseComputeShader", Lub_Gfx_UseComputeShader},
  {"Lub_Gfx_UseComputeShaderMade", Lub_Gfx_UseComputeShaderMade},
  {"Lub_Gfx_UseBuffer", Lub_Gfx_UseBuffer},
  {"Lub_Gfx_UseIndices", Lub_Gfx_UseIndices},
  {"Lub_Gfx_UseBufferEmpty", Lub_Gfx_UseBufferEmpty},
  {"Lub_Gfx_UseBufferMade", Lub_Gfx_UseBufferMade},
  {"Lub_Gfx_KeepBuffer", Lub_Gfx_KeepBuffer},
  {"Lub_Gfx_FrameData", Lub_Gfx_FrameData},
  {"Lub_Gfx_FrameIndices", Lub_Gfx_FrameIndices},
  {"Lub_Gfx_UseTexture", Lub_Gfx_UseTexture},
  {"Lub_Gfx_UseTextureEmpty", Lub_Gfx_UseTextureEmpty},
  {"Lub_Gfx_KeepTexture", Lub_Gfx_KeepTexture},
  {"Lub_Gfx_Draw", Lub_Gfx_Draw},
  {"Lub_Gfx_DrawMade", Lub_Gfx_DrawMade},
  {"Lub_Gfx_Dispatch", Lub_Gfx_Dispatch},
  {"Lub_Gfx_Size", Lub_Gfx_Size},
  {"Lub_Gfx_RequestRead", Lub_Gfx_RequestRead},
  {"Lub_Gfx_TakeRead", Lub_Gfx_TakeRead},
  {"Lub_Gfx_Pick", Lub_Gfx_Pick},
  {"Lub_Gfx_PickResult", Lub_Gfx_PickResult},
  {"Lub_Input_KeyDown", Lub_Input_KeyDown},
  {"Lub_Input_KeyPressed", Lub_Input_KeyPressed},
  {"Lub_Input_KeyReleased", Lub_Input_KeyReleased},
  {"Lub_Input_MouseDown", Lub_Input_MouseDown},
  {"Lub_Input_MousePressed", Lub_Input_MousePressed},
  {"Lub_Input_MouseReleased", Lub_Input_MouseReleased},
  {"Lub_Input_MousePos", Lub_Input_MousePos},
  {"Lub_Input_MouseDelta", Lub_Input_MouseDelta},
  {"Lub_Input_Events", Lub_Input_Events},
  {"Lub_Input_Focused", Lub_Input_Focused},
  {"Lub_Input_CaptureMouse", Lub_Input_CaptureMouse},
  {"Lub_Input_MouseCaptured", Lub_Input_MouseCaptured},
  {"Lub_Input_GamepadConnected", Lub_Input_GamepadConnected},
  {"Lub_Input_GamepadAxis", Lub_Input_GamepadAxis},
  {"Lub_Input_GamepadDown", Lub_Input_GamepadDown},
  {"Lub_Input_GamepadPressed", Lub_Input_GamepadPressed},
  {"Lub_Input_GamepadReleased", Lub_Input_GamepadReleased},
  {"Lub_Bytes_At", Lub_Bytes_At},
  {"Lub_Bytes_ToList", Lub_Bytes_ToList},
  {"Lub_Io_LoadText", Lub_Io_LoadText},
  {"Lub_Io_LoadBytes", Lub_Io_LoadBytes},
  {"Lub_Io_LoadGltf", Lub_Io_LoadGltf},
  {"Lub_Io_SaveText", Lub_Io_SaveText},
  {"Lub_Io_Stat", Lub_Io_Stat},
  {"Lub_Io_ListDirectory", Lub_Io_ListDirectory},
  {"Lub_Io_Remove", Lub_Io_Remove},
  {"Lub_Io_RealPath", Lub_Io_RealPath},
  {"Lub_Png_Load", Lub_Png_Load},
  {"Lub_Png_Save", Lub_Png_Save},
  {"Lub_Mesh_SurfaceNets", Lub_Mesh_SurfaceNets},
  {"Lub_Mesh_SdfMesh", Lub_Mesh_SdfMesh},
  {"Lub_Mesh_PartsMesh", Lub_Mesh_PartsMesh},
  {"Lub_Mesh_Interleave", Lub_Mesh_Interleave},
  {"Lub_Font_Metrics", Lub_Font_Metrics},
  {"Lub_Font_Glyph", Lub_Font_Glyph},
  {"Lub_Font_GlyphMesh", Lub_Font_GlyphMesh},
  {"Lub_Font_Kern", Lub_Font_Kern},
  {"Lub_Ui_Size", Lub_Ui_Size},
  {"Lub_Ui_Render", Lub_Ui_Render},
  {"Lub_Ui_BeginWindow", Lub_Ui_BeginWindow},
  {"Lub_Ui_EndWindow", Lub_Ui_EndWindow},
  {"Lub_Ui_Text", Lub_Ui_Text},
  {"Lub_Ui_Button", Lub_Ui_Button},
  {"Lub_Ui_Checkbox", Lub_Ui_Checkbox},
  {"Lub_Ui_SliderFloat", Lub_Ui_SliderFloat},
  {"Lub_Ui_SliderInt", Lub_Ui_SliderInt},
  {"Lub_Ui_DragFloat", Lub_Ui_DragFloat},
  {"Lub_Ui_ColorEdit", Lub_Ui_ColorEdit},
  {"Lub_Ui_Separator", Lub_Ui_Separator},
  {"Lub_Ui_SameLine", Lub_Ui_SameLine},
  {"Lub_Ui_TreeNode", Lub_Ui_TreeNode},
  {"Lub_Ui_TreePop", Lub_Ui_TreePop},
  {"Lub_Ui_SetNextWindow", Lub_Ui_SetNextWindow},
  {"Lub_Ui_WantCaptureMouse", Lub_Ui_WantCaptureMouse},
  {"Lub_Host_Available", Lub_Host_Available},
  {"Lub_Host_Send", Lub_Host_Send},
  {"Lub_Host_Poll", Lub_Host_Poll},
  {"Lub_Audio_UseSound", Lub_Audio_UseSound},
  {"Lub_Audio_KeepSound", Lub_Audio_KeepSound},
  {"Lub_Audio_Decode", Lub_Audio_Decode},
  {"Lub_Audio_Play", Lub_Audio_Play},
  {"Lub_Audio_Voice", Lub_Audio_Voice},
  {"Lub_Audio_VoicePlaying", Lub_Audio_VoicePlaying},
  {"Lub_Audio_MasterVolume", Lub_Audio_MasterVolume},
  {"Lub_Audio_Info", Lub_Audio_Info},
  {"Lub_Sys_IsWeb", Lub_Sys_IsWeb},
  {"Lub_Sys_ActualFps", Lub_Sys_ActualFps},
  {"Lub_Sys_Seconds", Lub_Sys_Seconds},
  {"Lub_Sys_TakeTrace", Lub_Sys_TakeTrace},
  {"Lub_Sys_TakeTraceFor", Lub_Sys_TakeTraceFor},
  {"Lub_Sys_TakeValues", Lub_Sys_TakeValues},
  {"Lub_Sys_Inspect", Lub_Sys_Inspect},
  {"Lub_Sys_InspectInstances", Lub_Sys_InspectInstances},
  {"Lub_Sys_InspectPin", Lub_Sys_InspectPin},
  {"Lub_Sys_InspectPinned", Lub_Sys_InspectPinned},
  {"Lub_Sys_InspectSet", Lub_Sys_InspectSet},
  {"Lub_Sys_ProfileLines", Lub_Sys_ProfileLines},
  {"Lub_Sys_TakeProfile", Lub_Sys_TakeProfile},
  {"Lub_Sys_TakeGcPauses", Lub_Sys_TakeGcPauses},
  {"Lub_Sys_TakeKept", Lub_Sys_TakeKept},
  {"Lub_Sys_TakeGpuPasses", Lub_Sys_TakeGpuPasses},
  {"Lub_Profiler_BeginScope", Lub_Profiler_BeginScope},
  {"Lub_Profiler_EndScope", Lub_Profiler_EndScope},
  {"Lub_Phys2d_World", Lub_Phys2d_World},
  {"Lub_Phys2d_Begin", Lub_Phys2d_Begin},
  {"Lub_Phys2d_Body", Lub_Phys2d_Body},
  {"Lub_Phys2d_Shape", Lub_Phys2d_Shape},
  {"Lub_Phys2d_Chain", Lub_Phys2d_Chain},
  {"Lub_Phys2d_Joint", Lub_Phys2d_Joint},
  {"Lub_Phys2d_Step", Lub_Phys2d_Step},
  {"Lub_Phys2d_FindBody", Lub_Phys2d_FindBody},
  {"Lub_Phys2d_FindShape", Lub_Phys2d_FindShape},
  {"Lub_Phys2d_FindChain", Lub_Phys2d_FindChain},
  {"Lub_Phys2d_FindJoint", Lub_Phys2d_FindJoint},
  {"Lub_Phys2d_BodyState", Lub_Phys2d_BodyState},
  {"Lub_Phys2d_Mass", Lub_Phys2d_Mass},
  {"Lub_Phys2d_WorldPoint", Lub_Phys2d_WorldPoint},
  {"Lub_Phys2d_LocalPoint", Lub_Phys2d_LocalPoint},
  {"Lub_Phys2d_VelocityAt", Lub_Phys2d_VelocityAt},
  {"Lub_Phys2d_BodyShapes", Lub_Phys2d_BodyShapes},
  {"Lub_Phys2d_BodyJoints", Lub_Phys2d_BodyJoints},
  {"Lub_Phys2d_BodyContacts", Lub_Phys2d_BodyContacts},
  {"Lub_Phys2d_ChainSegments", Lub_Phys2d_ChainSegments},
  {"Lub_Phys2d_JointInfo", Lub_Phys2d_JointInfo},
  {"Lub_Phys2d_ShapeInfo", Lub_Phys2d_ShapeInfo},
  {"Lub_Phys2d_ShapeTestPoint", Lub_Phys2d_ShapeTestPoint},
  {"Lub_Phys2d_ShapeClosestPoint", Lub_Phys2d_ShapeClosestPoint},
  {"Lub_Phys2d_ShapeRaycast", Lub_Phys2d_ShapeRaycast},
  {"Lub_Phys2d_WorldInfo", Lub_Phys2d_WorldInfo},
  {"Lub_Phys2d_StepInfo", Lub_Phys2d_StepInfo},
  {"Lub_Phys2d_Contacts", Lub_Phys2d_Contacts},
  {"Lub_Phys2d_Sensors", Lub_Phys2d_Sensors},
  {"Lub_Phys2d_BodyEvents", Lub_Phys2d_BodyEvents},
  {"Lub_Phys2d_Raycast", Lub_Phys2d_Raycast},
  {"Lub_Phys2d_RaycastAll", Lub_Phys2d_RaycastAll},
  {"Lub_Phys2d_ShapeCast", Lub_Phys2d_ShapeCast},
  {"Lub_Phys2d_ShapeCastAll", Lub_Phys2d_ShapeCastAll},
  {"Lub_Phys2d_OverlapBounds", Lub_Phys2d_OverlapBounds},
  {"Lub_Phys2d_CastMover", Lub_Phys2d_CastMover},
  {"Lub_Phys2d_CollideMover", Lub_Phys2d_CollideMover},
  {"Lub_Phys2d_Explode", Lub_Phys2d_Explode},
  {"Lub_Phys2d_Debug", Lub_Phys2d_Debug},
  {"Lub_Phys2d_Profile", Lub_Phys2d_Profile},
  {"Lub_Phys2d_Counters", Lub_Phys2d_Counters},
  {"Lub_Phys2d_AddForce", Lub_Phys2d_AddForce},
  {"Lub_Phys2d_AddForceAt", Lub_Phys2d_AddForceAt},
  {"Lub_Phys2d_AddImpulse", Lub_Phys2d_AddImpulse},
  {"Lub_Phys2d_AddImpulseAt", Lub_Phys2d_AddImpulseAt},
  {"Lub_Phys2d_AddTorque", Lub_Phys2d_AddTorque},
  {"Lub_Phys2d_AddAngularImpulse", Lub_Phys2d_AddAngularImpulse},
  {"Lub_Phys2d_SetVelocity", Lub_Phys2d_SetVelocity},
  {"Lub_Phys2d_Teleport", Lub_Phys2d_Teleport},
  {"Lub_Phys2d_SetTarget", Lub_Phys2d_SetTarget},
  {"Lub_Phys2d_SetMass", Lub_Phys2d_SetMass},
  {"Lub_Phys3d_World", Lub_Phys3d_World},
  {"Lub_Phys3d_Begin", Lub_Phys3d_Begin},
  {"Lub_Phys3d_Body", Lub_Phys3d_Body},
  {"Lub_Phys3d_Shape", Lub_Phys3d_Shape},
  {"Lub_Phys3d_Joint", Lub_Phys3d_Joint},
  {"Lub_Phys3d_Step", Lub_Phys3d_Step},
  {"Lub_Phys3d_FindBody", Lub_Phys3d_FindBody},
  {"Lub_Phys3d_FindShape", Lub_Phys3d_FindShape},
  {"Lub_Phys3d_FindJoint", Lub_Phys3d_FindJoint},
  {"Lub_Phys3d_BodyState", Lub_Phys3d_BodyState},
  {"Lub_Phys3d_Mass", Lub_Phys3d_Mass},
  {"Lub_Phys3d_WorldPoint", Lub_Phys3d_WorldPoint},
  {"Lub_Phys3d_LocalPoint", Lub_Phys3d_LocalPoint},
  {"Lub_Phys3d_VelocityAt", Lub_Phys3d_VelocityAt},
  {"Lub_Phys3d_BodyShapes", Lub_Phys3d_BodyShapes},
  {"Lub_Phys3d_BodyJoints", Lub_Phys3d_BodyJoints},
  {"Lub_Phys3d_BodyContacts", Lub_Phys3d_BodyContacts},
  {"Lub_Phys3d_JointInfo", Lub_Phys3d_JointInfo},
  {"Lub_Phys3d_ShapeInfo", Lub_Phys3d_ShapeInfo},
  {"Lub_Phys3d_ShapeClosestPoint", Lub_Phys3d_ShapeClosestPoint},
  {"Lub_Phys3d_ShapeRaycast", Lub_Phys3d_ShapeRaycast},
  {"Lub_Phys3d_WorldInfo", Lub_Phys3d_WorldInfo},
  {"Lub_Phys3d_StepInfo", Lub_Phys3d_StepInfo},
  {"Lub_Phys3d_Contacts", Lub_Phys3d_Contacts},
  {"Lub_Phys3d_Sensors", Lub_Phys3d_Sensors},
  {"Lub_Phys3d_BodyEvents", Lub_Phys3d_BodyEvents},
  {"Lub_Phys3d_JointEvents", Lub_Phys3d_JointEvents},
  {"Lub_Phys3d_Raycast", Lub_Phys3d_Raycast},
  {"Lub_Phys3d_RaycastAll", Lub_Phys3d_RaycastAll},
  {"Lub_Phys3d_ShapeCast", Lub_Phys3d_ShapeCast},
  {"Lub_Phys3d_ShapeCastAll", Lub_Phys3d_ShapeCastAll},
  {"Lub_Phys3d_OverlapBounds", Lub_Phys3d_OverlapBounds},
  {"Lub_Phys3d_OverlapShape", Lub_Phys3d_OverlapShape},
  {"Lub_Phys3d_CastMover", Lub_Phys3d_CastMover},
  {"Lub_Phys3d_CollideMover", Lub_Phys3d_CollideMover},
  {"Lub_Phys3d_Profile", Lub_Phys3d_Profile},
  {"Lub_Phys3d_Counters", Lub_Phys3d_Counters},
  {"Lub_Phys3d_AddForce", Lub_Phys3d_AddForce},
  {"Lub_Phys3d_AddForceAt", Lub_Phys3d_AddForceAt},
  {"Lub_Phys3d_AddImpulse", Lub_Phys3d_AddImpulse},
  {"Lub_Phys3d_AddImpulseAt", Lub_Phys3d_AddImpulseAt},
  {"Lub_Phys3d_AddTorque", Lub_Phys3d_AddTorque},
  {"Lub_Phys3d_AddAngularImpulse", Lub_Phys3d_AddAngularImpulse},
  {"Lub_Phys3d_SetVelocity", Lub_Phys3d_SetVelocity},
  {"Lub_Phys3d_Teleport", Lub_Phys3d_Teleport},
  {"Lub_Phys3d_SetTarget", Lub_Phys3d_SetTarget},
  {"Lubx_Vorbis_Decode", Lubx_Vorbis_Decode},
  {"Lubx_Vorbis_UseSound", Lubx_Vorbis_UseSound},
};
const int32_t lub_externals_count = (int32_t)(sizeof(lub_externals) / sizeof(lub_externals[0]));
