/* Generated from lub_stub.cs by lub-gen vm (the tcs VM host functions). Do not
 * edit. */
#include "tcsvm.h"
#include <lub/lub_api.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#if defined(__GNUC__) || defined(__clang__)
#define VM_LUB_UNUSED __attribute__((unused))
#else
#define VM_LUB_UNUSED
#endif
typedef struct VmLubOptI32 {
  bool has;
  int32_t v;
} VmLubOptI32;
typedef struct VmLubOptF32 {
  bool has;
  float v;
} VmLubOptF32;
typedef struct VmLubOptBool {
  bool has;
  bool v;
} VmLubOptBool;
/* A VM type (loading and reload recreate it, so it is looked up again by
 * version) */
typedef struct VmLubType {
  const char *name;
  uint32_t version;
  const TvmTypeInfo *type;
} VmLubType;
/* Binding state for one VM. Host functions receive it as the tvm_host user */
typedef struct VmLub {
  LubContext *ctx;
  TvmVm *vm;
  /* The error of the current host function (NULL if none) and storage for its
   * text */
  const char *error;
  char error_text[1024];
  /* C memory that lives only during a host function */
  void **temps;
  size_t ntemps, ctemps;
  /* Fault of a query visitor */
  bool visitor_failed;
  char visitor_text[1024];
  VmLubType *types;
  /* Keys of keyed objects (host_value is the table index + 1. Keys are few, so
   * the table is kept) */
  char **keys;
  uint32_t nkeys;
  /* View storage (until the end of the frame) */
  LubView *views;
  uint32_t view_count, view_capacity;
  int32_t view_frame;
} VmLub;
static void vm_lub_fail(VmLub *s, const char *message) {
  if (!s->error)
    s->error = message;
}
static void vm_lub_fail_text(VmLub *s, const char *message) {
  if (s->error)
    return;
  snprintf(s->error_text, sizeof s->error_text, "%s", message);
  s->error = s->error_text;
}
/* A VM fault inside a callback (the trace is in tvm_error) */
static void vm_lub_fail_vm(VmLub *s) { vm_lub_fail_text(s, tvm_error(s->vm)); }
/* Fault of a query visitor. The query does not fault; it returns null (the
 * message goes to the log) */
static void vm_lub_visitor_fail(VmLub *s) {
  if (s->visitor_failed)
    return;
  snprintf(s->visitor_text, sizeof s->visitor_text, "%s", tvm_error(s->vm));
  s->visitor_failed = true;
}
/* Callback fields of records (such as the world Filter): the runtime keeps
   them, so the closure is held with tvm_hold. It is released when the runtime
   releases the callback (user_release). If the VM is not the one that created
   it, it is neither called nor released */
/* The user passed to a query visitor (only during the call) */
typedef struct VmLubVisit {
  VmLub *s;
  void *closure;
} VmLubVisit;
typedef struct VmLubHeld {
  VmLub *s;
  TvmVm *vm;
  int n;
  TvmHandle h[8];
  bool logged[8];
} VmLubHeld;
static VmLubHeld *vm_lub_held_new(VmLub *s) {
  VmLubHeld *held = calloc(1, sizeof(*held));
  if (!held)
    abort();
  held->s = s;
  held->vm = s->vm;
  return held;
}
static void VM_LUB_UNUSED vm_lub_held_release(void *user) {
  VmLubHeld *held = user;
  VmLub *s = held->s;
  if (held->vm == s->vm && s->vm)
    for (int i = 0; i < 8; i++)
      if (held->h[i])
        tvm_release(s->vm, held->h[i]);
  free(held);
}
static void *vm_lub_held_get(VmLubHeld *held, int i) {
  VmLub *s = held->s;
  return held->vm == s->vm && s->vm && held->h[i]
             ? tvm_handle_get(s->vm, held->h[i])
             : NULL;
}
/* A fault is logged only once per callback, and execution continues with the
 * default value */
static void vm_lub_held_fault(VmLubHeld *held, int i) {
  if (held->logged[i])
    return;
  held->logged[i] = true;
  fprintf(stderr, "lub: callback error: %s\n", tvm_error(held->s->vm));
}
static void vm_lub_check(VmLub *s, LubStatus status) {
  if (status == LUB_ERROR) {
    if (s->error)
      return;
    snprintf(s->error_text, sizeof s->error_text, "lub-api: %s",
             lub_last_error(s->ctx));
    s->error = s->error_text;
  }
}
/* C memory that lives only during a host function (such as lists of input
 * records) */
static void *vm_lub_alloc(VmLub *s, size_t size) {
  if (s->ntemps == s->ctemps) {
    size_t cap = s->ctemps ? s->ctemps * 2 : 16;
    void **grown = realloc(s->temps, cap * sizeof(void *));
    if (!grown)
      abort();
    s->temps = grown;
    s->ctemps = cap;
  }
  void *p = calloc(1, size ? size : 1);
  if (!p)
    abort();
  s->temps[s->ntemps++] = p;
  return p;
}
static void vm_lub_free_to(VmLub *s, size_t mark) {
  while (s->ntemps > mark)
    free(s->temps[--s->ntemps]);
}
#define VM_LUB_ENTER()                                                         \
  VmLub *s = user;                                                             \
  size_t vm_lub_mark = s->ntemps;                                              \
  const char *vm_lub_outer = s->error;                                         \
  s->error = NULL
#define VM_LUB_LEAVE(vm) return vm_lub_leave(s, vm, vm_lub_mark, vm_lub_outer)
static TvmStatus vm_lub_leave(VmLub *s, TvmVm *vm, size_t mark,
                              const char *outer) {
  vm_lub_free_to(s, mark);
  const char *error = s->error;
  s->error = outer;
  return error ? tvm_host_fault(vm, error) : TVM_OK;
}
static const TvmTypeInfo *vm_lub_type(VmLub *s, VmLubType *t) {
  uint32_t version = tvm_types_version(s->vm);
  if (t->version != version) {
    t->type = tvm_type(s->vm, t->name);
    t->version = version;
  }
  if (!t->type && !s->error) {
    snprintf(s->error_text, sizeof s->error_text,
             "lub: the module has no type %s", t->name);
    s->error = s->error_text;
  }
  return t->type;
}
/* If the type is missing (the error is already recorded), returns throwaway C
 * memory that absorbs the caller's writes */
static void *vm_lub_new(VmLub *s, VmLubType *t, size_t size) {
  const TvmTypeInfo *type = vm_lub_type(s, t);
  void *o = type ? tvm_object_new_of(s->vm, type) : NULL;
  return o ? o : vm_lub_alloc(s, size);
}
static void *vm_lub_list_new(VmLub *s, VmLubType *t) {
  const TvmTypeInfo *type = vm_lub_type(s, t);
  return type ? tvm_list_new_of(s->vm, type, 0) : NULL;
}
static void *vm_lub_array(VmLub *s, VmLubType *t, int32_t len) {
  const TvmTypeInfo *type = vm_lub_type(s, t);
  return type ? tvm_array_new_of(s->vm, type, len) : NULL;
}
static LubStr vm_lub_key_load(VmLub *s, uint64_t host_value) {
  if (host_value == 0 || host_value > s->nkeys) {
    vm_lub_fail(s, "null reference");
    return (LubStr){0};
  }
  const char *key = s->keys[host_value - 1];
  return (LubStr){key, (int32_t)strlen(key)};
}
static uint64_t vm_lub_key_store(VmLub *s, LubStr key) {
  for (uint32_t i = 0; i < s->nkeys; i++)
    if ((int32_t)strlen(s->keys[i]) == key.len &&
        memcmp(s->keys[i], key.ptr, (size_t)key.len) == 0)
      return i + 1;
  char **grown = realloc(s->keys, (s->nkeys + 1) * sizeof(char *));
  char *copy = malloc((size_t)key.len + 1);
  if (!grown || !copy)
    abort();
  memcpy(copy, key.ptr, (size_t)key.len);
  copy[key.len] = 0;
  s->keys = grown;
  s->keys[s->nkeys++] = copy;
  return s->nkeys;
}
static LubStr vm_lub_str(void *text) {
  size_t len = 0;
  const char *data = tvm_string_data(text, &len);
  return data ? (LubStr){data, (int32_t)len} : (LubStr){0};
}
static void *vm_lub_string(VmLub *s, LubStr text) {
  return text.ptr ? tvm_string_new(s->vm, text.ptr, (size_t)text.len) : NULL;
}
static void *vm_lub_list(VmLub *s, VmLubType *t, void *list, const void *data,
                         int32_t count, size_t size) {
  if (!list)
    list = vm_lub_list_new(s, t);
  if (!list)
    return NULL;
  if (!tvm_list_resize(s->vm, list, count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  if (count)
    memcpy(tvm_list_data(list), data, (size_t)count * size);
  return list;
}
static void *vm_lub_string_list(VmLub *s, VmLubType *t, void *list,
                                const LubStr *data, int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, t);
  if (!list)
    return NULL;
  if (!tvm_list_resize(s->vm, list, count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  void **items = (void **)tvm_list_data(list);
  for (int32_t i = 0; i < count; i++)
    items[i] = vm_lub_string(s, data[i]);
  return list;
}
typedef struct VmLub_Bindings VmLub_Bindings;
typedef struct VmLub_TextureRef VmLub_TextureRef;
typedef struct VmLub_ShaderRef VmLub_ShaderRef;
typedef struct VmLub_BufferRef VmLub_BufferRef;
typedef struct VmLub_FrameRange VmLub_FrameRange;
typedef struct VmLub_AppRef VmLub_AppRef;
typedef struct VmLub_Bytes VmLub_Bytes;
typedef struct VmLub_AppStatus VmLub_AppStatus;
typedef struct VmLub_ProjectInputs VmLub_ProjectInputs;
typedef struct VmLub_StepInput VmLub_StepInput;
typedef struct VmLub_PassOpts VmLub_PassOpts;
typedef struct VmLub_DrawOpts VmLub_DrawOpts;
typedef struct VmLub_DispatchOpts VmLub_DispatchOpts;
typedef struct VmLub_TextureOpts VmLub_TextureOpts;
typedef struct VmLub_Readback VmLub_Readback;
typedef struct VmLub_XrView VmLub_XrView;
typedef struct VmLub_XrInput VmLub_XrInput;
typedef struct VmLub_ConfigOpts VmLub_ConfigOpts;
typedef struct VmLub_MeshData VmLub_MeshData;
typedef struct VmLub_SdfBone VmLub_SdfBone;
typedef struct VmLub_SdfNodeDesc VmLub_SdfNodeDesc;
typedef struct VmLub_GltfMaterial VmLub_GltfMaterial;
typedef struct VmLub_GltfPrimitive VmLub_GltfPrimitive;
typedef struct VmLub_GltfMesh VmLub_GltfMesh;
typedef struct VmLub_GlyphBitmap VmLub_GlyphBitmap;
typedef struct VmLub_GlyphMesh VmLub_GlyphMesh;
typedef struct VmLub_FontMetrics VmLub_FontMetrics;
typedef struct VmLub_PlayOpts VmLub_PlayOpts;
typedef struct VmLub_VoiceOpts VmLub_VoiceOpts;
typedef struct VmLub_AudioInfo VmLub_AudioInfo;
typedef struct VmLub_WorldRef VmLub_WorldRef;
typedef struct VmLub_BodyRef VmLub_BodyRef;
typedef struct VmLub_ShapeRef VmLub_ShapeRef;
typedef struct VmLub_ChainRef VmLub_ChainRef;
typedef struct VmLub_JointRef VmLub_JointRef;
typedef struct VmLub_InitialState VmLub_InitialState;
typedef struct VmLub_ShapeView VmLub_ShapeView;
typedef struct VmLub_MaterialView VmLub_MaterialView;
typedef struct VmLub_ManifoldPoint VmLub_ManifoldPoint;
typedef struct VmLub_PreSolveContact VmLub_PreSolveContact;
typedef struct VmLub_WorldCallbacks VmLub_WorldCallbacks;
typedef struct VmLub_WorldOpts VmLub_WorldOpts;
typedef struct VmLub_BeginOpts VmLub_BeginOpts;
typedef struct VmLub_BodyDesc VmLub_BodyDesc;
typedef struct VmLub_FilterDesc VmLub_FilterDesc;
typedef struct VmLub_BoxDesc VmLub_BoxDesc;
typedef struct VmLub_CircleDesc VmLub_CircleDesc;
typedef struct VmLub_CapsuleDesc VmLub_CapsuleDesc;
typedef struct VmLub_SegmentDesc VmLub_SegmentDesc;
typedef struct VmLub_PolygonDesc VmLub_PolygonDesc;
typedef struct VmLub_ChainMaterial VmLub_ChainMaterial;
typedef struct VmLub_ChainDesc VmLub_ChainDesc;
typedef struct VmLub_JointSpringDesc VmLub_JointSpringDesc;
typedef struct VmLub_JointLimitDesc VmLub_JointLimitDesc;
typedef struct VmLub_JointMotorDesc VmLub_JointMotorDesc;
typedef struct VmLub_JointTargetDesc VmLub_JointTargetDesc;
typedef struct VmLub_JointDesc VmLub_JointDesc;
typedef struct VmLub_CommandOpts VmLub_CommandOpts;
typedef struct VmLub_VelocityDesc VmLub_VelocityDesc;
typedef struct VmLub_PoseDesc VmLub_PoseDesc;
typedef struct VmLub_MassDataDesc VmLub_MassDataDesc;
typedef struct VmLub_MaterialDesc VmLub_MaterialDesc;
typedef struct VmLub_ShapeEventsDesc VmLub_ShapeEventsDesc;
typedef struct VmLub_RaycastDesc VmLub_RaycastDesc;
typedef struct VmLub_AabbDesc VmLub_AabbDesc;
typedef struct VmLub_ShapeCastDesc VmLub_ShapeCastDesc;
typedef struct VmLub_MoverDesc VmLub_MoverDesc;
typedef struct VmLub_ExplosionDesc VmLub_ExplosionDesc;
typedef struct VmLub_DebugOpts VmLub_DebugOpts;
typedef struct VmLub_DebugData VmLub_DebugData;
typedef struct VmLub_Pose VmLub_Pose;
typedef struct VmLub_Velocity VmLub_Velocity;
typedef struct VmLub_MassData VmLub_MassData;
typedef struct VmLub_Aabb VmLub_Aabb;
typedef struct VmLub_FilterInfo VmLub_FilterInfo;
typedef struct VmLub_ShapeInfo VmLub_ShapeInfo;
typedef struct VmLub_WorldCallbackInfo VmLub_WorldCallbackInfo;
typedef struct VmLub_WorldInfo VmLub_WorldInfo;
typedef struct VmLub_StepInfo VmLub_StepInfo;
typedef struct VmLub_JointView VmLub_JointView;
typedef struct VmLub_JointInfo VmLub_JointInfo;
typedef struct VmLub_ContactData VmLub_ContactData;
typedef struct VmLub_ContactEvent VmLub_ContactEvent;
typedef struct VmLub_SensorEvent VmLub_SensorEvent;
typedef struct VmLub_BodyEvent VmLub_BodyEvent;
typedef struct VmLub_RayHit VmLub_RayHit;
typedef struct VmLub_ShapeRayHit VmLub_ShapeRayHit;
typedef struct VmLub_MoverCast VmLub_MoverCast;
typedef struct VmLub_MoverPlane VmLub_MoverPlane;
typedef struct VmLub_Profile VmLub_Profile;
typedef struct VmLub_Counters VmLub_Counters;
typedef struct VmLub_WorldRef3d VmLub_WorldRef3d;
typedef struct VmLub_BodyRef3d VmLub_BodyRef3d;
typedef struct VmLub_ShapeRef3d VmLub_ShapeRef3d;
typedef struct VmLub_JointRef3d VmLub_JointRef3d;
typedef struct VmLub_InitialState3d VmLub_InitialState3d;
typedef struct VmLub_ShapeView3d VmLub_ShapeView3d;
typedef struct VmLub_PreSolveContact3d VmLub_PreSolveContact3d;
typedef struct VmLub_WorldCallbacks3d VmLub_WorldCallbacks3d;
typedef struct VmLub_WorldOpts3d VmLub_WorldOpts3d;
typedef struct VmLub_BeginOpts3d VmLub_BeginOpts3d;
typedef struct VmLub_BodyDesc3d VmLub_BodyDesc3d;
typedef struct VmLub_FilterDesc3d VmLub_FilterDesc3d;
typedef struct VmLub_SphereDesc3d VmLub_SphereDesc3d;
typedef struct VmLub_BoxDesc3d VmLub_BoxDesc3d;
typedef struct VmLub_CapsuleDesc3d VmLub_CapsuleDesc3d;
typedef struct VmLub_CylinderDesc3d VmLub_CylinderDesc3d;
typedef struct VmLub_ConeDesc3d VmLub_ConeDesc3d;
typedef struct VmLub_HullDesc3d VmLub_HullDesc3d;
typedef struct VmLub_SurfaceMaterial3d VmLub_SurfaceMaterial3d;
typedef struct VmLub_MeshDesc3d VmLub_MeshDesc3d;
typedef struct VmLub_HeightFieldDesc3d VmLub_HeightFieldDesc3d;
typedef struct VmLub_CompoundSphere3d VmLub_CompoundSphere3d;
typedef struct VmLub_CompoundBox3d VmLub_CompoundBox3d;
typedef struct VmLub_CompoundCapsule3d VmLub_CompoundCapsule3d;
typedef struct VmLub_CompoundChild3d VmLub_CompoundChild3d;
typedef struct VmLub_CompoundDesc3d VmLub_CompoundDesc3d;
typedef struct VmLub_CommandOpts3d VmLub_CommandOpts3d;
typedef struct VmLub_VelocityDesc3d VmLub_VelocityDesc3d;
typedef struct VmLub_PoseDesc3d VmLub_PoseDesc3d;
typedef struct VmLub_TargetDesc3d VmLub_TargetDesc3d;
typedef struct VmLub_FrameDesc3d VmLub_FrameDesc3d;
typedef struct VmLub_JointSpringDesc3d VmLub_JointSpringDesc3d;
typedef struct VmLub_JointLimitDesc3d VmLub_JointLimitDesc3d;
typedef struct VmLub_JointMotorDesc3d VmLub_JointMotorDesc3d;
typedef struct VmLub_JointTargetDesc3d VmLub_JointTargetDesc3d;
typedef struct VmLub_JointDesc3d VmLub_JointDesc3d;
typedef struct VmLub_MaterialDesc3d VmLub_MaterialDesc3d;
typedef struct VmLub_ShapeEventsDesc3d VmLub_ShapeEventsDesc3d;
typedef struct VmLub_MoverDesc3d VmLub_MoverDesc3d;
typedef struct VmLub_RaycastDesc3d VmLub_RaycastDesc3d;
typedef struct VmLub_AabbDesc3d VmLub_AabbDesc3d;
typedef struct VmLub_SphereProxy3d VmLub_SphereProxy3d;
typedef struct VmLub_BoxProxy3d VmLub_BoxProxy3d;
typedef struct VmLub_CapsuleProxy3d VmLub_CapsuleProxy3d;
typedef struct VmLub_ShapeProxyDesc3d VmLub_ShapeProxyDesc3d;
typedef struct VmLub_Pose3d VmLub_Pose3d;
typedef struct VmLub_Velocity3d VmLub_Velocity3d;
typedef struct VmLub_Inertia3d VmLub_Inertia3d;
typedef struct VmLub_MassData3d VmLub_MassData3d;
typedef struct VmLub_Aabb3d VmLub_Aabb3d;
typedef struct VmLub_ShapeInfo3d VmLub_ShapeInfo3d;
typedef struct VmLub_WorldInfo3d VmLub_WorldInfo3d;
typedef struct VmLub_StepInfo3d VmLub_StepInfo3d;
typedef struct VmLub_Frame3d VmLub_Frame3d;
typedef struct VmLub_JointView3d VmLub_JointView3d;
typedef struct VmLub_JointInfo3d VmLub_JointInfo3d;
typedef struct VmLub_ContactData3d VmLub_ContactData3d;
typedef struct VmLub_ContactEvent3d VmLub_ContactEvent3d;
typedef struct VmLub_SensorEvent3d VmLub_SensorEvent3d;
typedef struct VmLub_BodyEvent3d VmLub_BodyEvent3d;
typedef struct VmLub_JointEvent3d VmLub_JointEvent3d;
typedef struct VmLub_RayHit3d VmLub_RayHit3d;
typedef struct VmLub_ShapeRayHit3d VmLub_ShapeRayHit3d;
typedef struct VmLub_MoverCast3d VmLub_MoverCast3d;
typedef struct VmLub_MoverPlane3d VmLub_MoverPlane3d;
typedef struct VmLub_Profile3d VmLub_Profile3d;
typedef struct VmLub_Counters3d VmLub_Counters3d;
typedef struct VmLub_PickHit VmLub_PickHit;
typedef struct VmLub_TraceValue VmLub_TraceValue;
typedef struct VmLub_InspectNode VmLub_InspectNode;
typedef struct VmLub_InspectInstance VmLub_InspectInstance;
typedef struct VmLub_ProfileLine VmLub_ProfileLine;
typedef struct VmLub_GcPause VmLub_GcPause;
typedef struct VmLub_KeptObject VmLub_KeptObject;
typedef struct VmLub_GpuPass VmLub_GpuPass;
typedef struct VmLub_EventData VmLub_EventData;
typedef struct VmLubOpt_Blend {
  bool has;
  LubBlend v;
} VmLubOpt_Blend;
typedef struct VmLubOpt_Vec2d {
  bool has;
  LubVec2d v;
} VmLubOpt_Vec2d;
typedef struct VmLubOpt_Vec3d {
  bool has;
  LubVec3d v;
} VmLubOpt_Vec3d;
typedef struct VmLubOpt_Quat3d {
  bool has;
  LubQuat3d v;
} VmLubOpt_Quat3d;
struct VmLub_Bindings {
  uint32_t type_id;
  uint64_t host_value;
  void *f_blob;
};
struct VmLub_TextureRef {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_version;
};
struct VmLub_ShaderRef {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_version;
};
struct VmLub_BufferRef {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_version;
};
struct VmLub_FrameRange {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_AppRef {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_Bytes {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_length;
};
struct VmLub_AppStatus {
  uint32_t type_id;
  uint64_t host_value;
  bool f_running;
  int32_t f_reloads;
  int32_t f_restarts;
  void *f_build_0error;
  void *f_reload_0notes;
};
struct VmLub_ProjectInputs {
  uint32_t type_id;
  uint64_t host_value;
  void *f_entry;
  void *f_dirs;
  void *f_sources;
  void *f_refs;
};
struct VmLub_StepInput {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_keyboard;
  VmLubOptBool f_mouse;
  VmLubOptBool f_gamepad;
  VmLubOptF32 f_mouse_0x;
  VmLubOptF32 f_mouse_0y;
  VmLubOptBool f_xr;
  void *f_xr_0targets;
  void *f_xr_0view_0projections;
  VmLubOptI32 f_keep;
  VmLubOptI32 f_replay;
};
struct VmLub_PassOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_TextureRef *f_target;
  void *f_targets;
  VmLub_TextureRef *f_depth_0target;
  void *f_clear_0color;
  void *f_clear_0colors;
  VmLubOptF32 f_clear_0depth;
  VmLubOptI32 f_load;
};
struct VmLub_DrawOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShaderRef *f_shader;
  VmLubOpt_Blend f_blend;
  VmLubOptI32 f_cull;
  VmLubOptI32 f_primitive;
  VmLubOptBool f_depth;
  VmLubOptBool f_depth_0write;
};
struct VmLub_DispatchOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShaderRef *f_shader;
};
struct VmLub_TextureOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_filter;
  VmLubOptI32 f_wrap;
  VmLubOptBool f_target;
  VmLubOptBool f_storage;
};
struct VmLub_Readback {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_XrView {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_TextureRef *f_target;
  int32_t f_width;
  int32_t f_height;
  void *f_position;
  void *f_orientation;
  void *f_view_0projection;
};
struct VmLub_XrInput {
  uint32_t type_id;
  uint64_t host_value;
  bool f_active;
  float f_stick_0x;
  float f_stick_0y;
  float f_trigger;
  float f_grip;
  bool f_primary;
  bool f_secondary;
  bool f_menu;
  bool f_stick_0click;
  bool f_pose_0valid;
  void *f_aim_0position;
  void *f_aim_0orientation;
  void *f_grip_0position;
  void *f_grip_0orientation;
};
struct VmLub_ConfigOpts {
  uint32_t type_id;
  uint64_t host_value;
  void *f_backend;
  VmLubOptI32 f_width;
  VmLubOptI32 f_height;
  VmLubOptI32 f_resource_0sweep_0after_0frames;
  VmLubOptI32 f_readback_0depth;
  VmLubOptBool f_readback_0fixed_0latency;
};
struct VmLub_MeshData {
  uint32_t type_id;
  uint64_t host_value;
  void *f_positions;
  void *f_normals;
  void *f_indices;
  int32_t f_vert_0count;
  int32_t f_index_0count;
  void *f_uvs;
  void *f_tangents;
  void *f_bounds_0min;
  void *f_bounds_0max;
  VmLubOptF32 f_cell;
  void *f_colors;
  void *f_metal_0rough;
  void *f_joints;
  void *f_weights;
  void *f_bones;
};
struct VmLub_SdfBone {
  uint32_t type_id;
  uint64_t host_value;
  void *f_name;
  float f_x;
  float f_y;
  float f_z;
};
struct VmLub_SdfNodeDesc {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_op;
  int32_t f_a;
  int32_t f_b;
  void *f_params;
  void *f_name;
};
struct VmLub_GltfMaterial {
  uint32_t type_id;
  uint64_t host_value;
  void *f_base_0color_0factor;
  float f_metallic_0factor;
  float f_roughness_0factor;
  int32_t f_alpha_0mode;
  float f_alpha_0cutoff;
  bool f_double_0sided;
  float f_normal_0scale;
  void *f_base_0color_0path;
  void *f_metallic_0roughness_0path;
  void *f_normal_0path;
  void *f_name;
};
struct VmLub_GltfPrimitive {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_MeshData *f_mesh;
  int32_t f_material_0index;
  VmLub_GltfMaterial *f_material;
};
struct VmLub_GltfMesh {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_MeshData *f_mesh;
  void *f_primitives;
  VmLub_GltfMaterial *f_material;
};
struct VmLub_GlyphBitmap {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_w;
  int32_t f_h;
  int32_t f_xoff;
  int32_t f_yoff;
  float f_advance;
  VmLub_Bytes *f_bytes;
};
struct VmLub_GlyphMesh {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_MeshData *f_mesh;
  float f_advance;
};
struct VmLub_FontMetrics {
  uint32_t type_id;
  uint64_t host_value;
  float f_ascent;
  float f_descent;
  float f_line_0gap;
};
struct VmLub_PlayOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_volume;
  VmLubOptF32 f_pitch;
  VmLubOptF32 f_pan;
};
struct VmLub_VoiceOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_volume;
  VmLubOptF32 f_pitch;
  VmLubOptF32 f_pan;
  VmLubOptBool f_loop;
};
struct VmLub_AudioInfo {
  uint32_t type_id;
  uint64_t host_value;
  bool f_device;
  int32_t f_rate;
  int32_t f_voices;
  int32_t f_snds;
};
struct VmLub_WorldRef {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_BodyRef {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_ShapeRef {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_ChainRef {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_JointRef {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_InitialState {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_angle;
  VmLubOptF32 f_vx;
  VmLubOptF32 f_vy;
  VmLubOptF32 f_w;
  VmLubOptBool f_awake;
};
struct VmLub_ShapeView {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  void *f_shape;
  void *f_tag;
  void *f_chain;
  VmLubOptBool f_segment;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptI32 f_kind;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
  bool f_valid;
};
struct VmLub_MaterialView {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  int32_t f_material_0id;
};
struct VmLub_ManifoldPoint {
  uint32_t type_id;
  uint64_t host_value;
  float f_x;
  float f_y;
  float f_anchor_0a_0x;
  float f_anchor_0a_0y;
  float f_anchor_0b_0x;
  float f_anchor_0b_0y;
  float f_separation;
  float f_normal_0impulse;
  float f_tangent_0impulse;
  float f_total_0normal_0impulse;
  float f_normal_0velocity;
  int32_t f_id;
  bool f_persisted;
};
struct VmLub_PreSolveContact {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShapeView *f_a;
  VmLub_ShapeView *f_b;
  float f_nx;
  float f_ny;
  float f_rolling_0impulse;
  int32_t f_point_0count;
  void *f_points;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_separation;
  VmLubOptF32 f_normal_0velocity;
};
struct VmLub_WorldCallbacks {
  uint32_t type_id;
  uint64_t host_value;
  void *f_filter;
  void *f_pre_0solve;
  void *f_friction;
  void *f_restitution;
};
struct VmLub_WorldOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOpt_Vec2d f_gravity;
  VmLubOptF32 f_fixed_0dt;
  VmLubOptI32 f_substeps;
  VmLubOptI32 f_max_0steps;
  VmLubOptBool f_sleep;
  VmLubOptBool f_continuous;
  VmLubOptF32 f_hit_0event_0threshold;
  VmLub_WorldCallbacks *f_callbacks;
};
struct VmLub_BeginOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_prune;
};
struct VmLub_BodyDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptI32 f_type;
  VmLubOptBool f_fixed_0rotation;
  VmLubOptBool f_bullet;
  VmLubOptBool f_enabled;
  VmLubOptBool f_awake;
  VmLubOptBool f_sleep;
  VmLubOptF32 f_sleep_0threshold;
  VmLubOptF32 f_gravity_0scale;
  VmLubOptF32 f_linear_0damping;
  VmLubOptF32 f_angular_0damping;
  VmLub_InitialState *f_initial;
};
struct VmLub_FilterDesc {
  uint32_t type_id;
  uint64_t host_value;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
};
struct VmLub_BoxDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc *f_filter;
  float f_hx;
  float f_hy;
  VmLubOptF32 f_cx;
  VmLubOptF32 f_cy;
  VmLubOptF32 f_angle;
};
struct VmLub_CircleDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc *f_filter;
  float f_r;
  VmLubOptF32 f_cx;
  VmLubOptF32 f_cy;
};
struct VmLub_CapsuleDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc *f_filter;
  float f_ax;
  float f_ay;
  float f_bx;
  float f_by;
  float f_r;
};
struct VmLub_SegmentDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc *f_filter;
  float f_ax;
  float f_ay;
  float f_bx;
  float f_by;
};
struct VmLub_PolygonDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc *f_filter;
  void *f_points;
  VmLubOptF32 f_radius;
  VmLubOptF32 f_cx;
  VmLubOptF32 f_cy;
  VmLubOptF32 f_angle;
};
struct VmLub_ChainMaterial {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  VmLubOptI32 f_material_0id;
};
struct VmLub_ChainDesc {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_version;
  void *f_points;
  void *f_materials;
  VmLubOptBool f_loop;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor_0events;
  VmLub_FilterDesc *f_filter;
};
struct VmLub_JointSpringDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_enabled;
  VmLubOptF32 f_hertz;
  VmLubOptF32 f_damping_0ratio;
  VmLubOptF32 f_linear_0hertz;
  VmLubOptF32 f_linear_0damping_0ratio;
  VmLubOptF32 f_angular_0hertz;
  VmLubOptF32 f_angular_0damping_0ratio;
  VmLubOptF32 f_max_0force;
  VmLubOptF32 f_max_0torque;
};
struct VmLub_JointLimitDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_enabled;
  VmLubOptF32 f_lower;
  VmLubOptF32 f_upper;
  VmLubOptF32 f_min_0length;
  VmLubOptF32 f_max_0length;
};
struct VmLub_JointMotorDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_enabled;
  VmLubOptF32 f_speed;
  VmLubOptF32 f_max_0force;
  VmLubOptF32 f_max_0torque;
  VmLubOpt_Vec2d f_linear_0velocity;
  VmLubOptF32 f_angular_0velocity;
};
struct VmLub_JointTargetDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_translation;
  VmLubOptF32 f_angle;
};
struct VmLub_JointDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptI32 f_type;
  VmLub_BodyRef *f_body_0a;
  VmLub_BodyRef *f_body_0b;
  VmLubOpt_Vec2d f_anchor_0a;
  VmLubOpt_Vec2d f_anchor_0b;
  VmLubOpt_Vec2d f_local_0anchor_0a;
  VmLubOpt_Vec2d f_local_0anchor_0b;
  VmLubOpt_Vec2d f_local_0axis_0a;
  VmLubOptF32 f_reference_0angle;
  VmLubOptBool f_collide_0connected;
  VmLubOptF32 f_length;
  VmLubOptF32 f_min_0length;
  VmLubOptF32 f_max_0length;
  VmLubOptF32 f_lower;
  VmLubOptF32 f_upper;
  VmLubOptF32 f_target_0angle;
  VmLubOptF32 f_target_0translation;
  VmLubOptF32 f_hertz;
  VmLubOptF32 f_damping_0ratio;
  VmLubOptF32 f_max_0force;
  VmLubOptF32 f_max_0torque;
  VmLubOptF32 f_motor_0speed;
  VmLub_JointSpringDesc *f_spring;
  VmLub_JointLimitDesc *f_limit;
  VmLub_JointMotorDesc *f_motor;
};
struct VmLub_CommandOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_wake;
  VmLubOpt_Vec2d f_point;
  VmLubOptF32 f_time_0step;
};
struct VmLub_VelocityDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_vx;
  VmLubOptF32 f_vy;
  VmLubOptF32 f_w;
};
struct VmLub_PoseDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_angle;
};
struct VmLub_MassDataDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_mass;
  VmLubOptF32 f_inertia;
  VmLubOpt_Vec2d f_local_0center;
};
struct VmLub_MaterialDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
};
struct VmLub_ShapeEventsDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_contact;
  VmLubOptBool f_pre_0solve;
  VmLubOptBool f_hit;
};
struct VmLub_RaycastDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_dx;
  VmLubOptF32 f_dy;
  VmLubOptF32 f_max_0fraction;
  VmLub_FilterDesc *f_filter;
};
struct VmLub_AabbDesc {
  uint32_t type_id;
  uint64_t host_value;
  float f_min_0x;
  float f_min_0y;
  float f_max_0x;
  float f_max_0y;
  VmLub_FilterDesc *f_filter;
};
struct VmLub_ShapeCastDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_kind;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_angle;
  VmLubOptF32 f_radius;
  VmLubOptF32 f_cx;
  VmLubOptF32 f_cy;
  VmLubOptF32 f_ax;
  VmLubOptF32 f_ay;
  VmLubOptF32 f_bx;
  VmLubOptF32 f_by;
  VmLubOptF32 f_hx;
  VmLubOptF32 f_hy;
  void *f_points;
  VmLubOptF32 f_dx;
  VmLubOptF32 f_dy;
  VmLubOptF32 f_max_0fraction;
  VmLub_FilterDesc *f_filter;
};
struct VmLub_MoverDesc {
  uint32_t type_id;
  uint64_t host_value;
  float f_ax;
  float f_ay;
  float f_bx;
  float f_by;
  float f_r;
  VmLubOptF32 f_dx;
  VmLubOptF32 f_dy;
  VmLubOptF32 f_max_0fraction;
  VmLub_FilterDesc *f_filter;
};
struct VmLub_ExplosionDesc {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_radius;
  VmLubOptF32 f_falloff;
  VmLubOptF32 f_impulse_0per_0length;
  VmLub_FilterDesc *f_filter;
};
struct VmLub_DebugOpts {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_shapes;
  VmLubOptBool f_joints;
  VmLubOptBool f_joint_0extras;
  VmLubOptBool f_bounds;
  VmLubOptBool f_mass;
  VmLubOptBool f_body_0names;
  VmLubOptBool f_contacts;
  VmLubOptBool f_graph_0colors;
  VmLubOptBool f_contact_0normals;
  VmLubOptBool f_contact_0forces;
  VmLubOptBool f_contact_0features;
  VmLubOptBool f_friction_0forces;
  VmLubOptBool f_islands;
  VmLub_AabbDesc *f_drawing_0bounds;
};
struct VmLub_DebugData {
  uint32_t type_id;
  uint64_t host_value;
  void *f_segments;
  void *f_circles;
  void *f_capsules;
  void *f_polygons;
  void *f_points;
};
struct VmLub_Pose {
  uint32_t type_id;
  uint64_t host_value;
  float f_x;
  float f_y;
  float f_angle;
  float f_vx;
  float f_vy;
  float f_w;
  bool f_awake;
  bool f_enabled;
  bool f_sleep;
  float f_sleep_0threshold;
};
struct VmLub_Velocity {
  uint32_t type_id;
  uint64_t host_value;
  float f_x;
  float f_y;
  float f_w;
};
struct VmLub_MassData {
  uint32_t type_id;
  uint64_t host_value;
  float f_mass;
  float f_inertia;
  LubVec2d f_center;
  LubVec2d f_local_0center;
};
struct VmLub_Aabb {
  uint32_t type_id;
  uint64_t host_value;
  float f_min_0x;
  float f_min_0y;
  float f_max_0x;
  float f_max_0y;
};
struct VmLub_FilterInfo {
  uint32_t type_id;
  uint64_t host_value;
  void *f_category_0bits;
  void *f_mask_0bits;
  int32_t f_group;
};
struct VmLub_ShapeInfo {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  void *f_shape;
  void *f_tag;
  void *f_chain;
  VmLubOptBool f_segment;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptI32 f_kind;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
  bool f_valid;
  float f_density;
  float f_friction;
  float f_restitution;
  bool f_sensor;
  bool f_sensor_0events;
  bool f_contact;
  bool f_pre_0solve;
  bool f_hit;
  VmLub_FilterInfo *f_filter;
  VmLub_Aabb *f_aabb;
};
struct VmLub_WorldCallbackInfo {
  uint32_t type_id;
  uint64_t host_value;
  bool f_filter;
  bool f_pre_0solve;
  bool f_friction;
  bool f_restitution;
};
struct VmLub_WorldInfo {
  uint32_t type_id;
  uint64_t host_value;
  void *f_key;
  bool f_valid;
  int32_t f_version;
  int32_t f_generation;
  bool f_begun;
  bool f_prune;
  float f_fixed_0dt;
  int32_t f_substeps;
  int32_t f_max_0steps;
  float f_accumulator;
  int32_t f_pending_0commands;
  VmLub_WorldCallbackInfo *f_callbacks;
  VmLubOpt_Vec2d f_gravity;
  VmLubOptBool f_sleep;
  VmLubOptBool f_continuous;
  VmLubOptBool f_warm_0starting;
  VmLubOptF32 f_restitution_0threshold;
  VmLubOptF32 f_hit_0event_0threshold;
  VmLubOptF32 f_maximum_0linear_0speed;
  VmLubOptI32 f_awake_0body_0count;
};
struct VmLub_StepInfo {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_steps;
  int32_t f_commands;
  float f_alpha;
  bool f_dropped;
  int32_t f_contact_0begins;
  int32_t f_contact_0ends;
  int32_t f_contact_0hits;
  int32_t f_sensor_0begins;
  int32_t f_sensor_0ends;
  int32_t f_body_0moves;
  int32_t f_body_0events;
};
struct VmLub_JointView {
  uint32_t type_id;
  uint64_t host_value;
  void *f_joint;
  int32_t f_type;
  void *f_a;
  void *f_b;
  bool f_valid;
};
struct VmLub_JointInfo {
  uint32_t type_id;
  uint64_t host_value;
  void *f_joint;
  int32_t f_type;
  void *f_a;
  void *f_b;
  bool f_valid;
  bool f_collide_0connected;
  LubVec2d f_force;
  float f_torque;
  float f_linear_0separation;
  float f_angular_0separation;
  VmLubOpt_Vec2d f_local_0anchor_0a;
  VmLubOpt_Vec2d f_local_0anchor_0b;
  VmLubOpt_Vec2d f_local_0axis_0a;
  VmLubOptF32 f_reference_0angle;
};
struct VmLub_ContactData {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShapeView *f_a;
  VmLub_ShapeView *f_b;
  float f_nx;
  float f_ny;
  int32_t f_point_0count;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_separation;
};
struct VmLub_ContactEvent {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShapeView *f_a;
  VmLub_ShapeView *f_b;
  float f_nx;
  float f_ny;
  int32_t f_point_0count;
  float f_x;
  float f_y;
  VmLubOptF32 f_approach_0speed;
};
struct VmLub_SensorEvent {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShapeView *f_sensor;
  VmLub_ShapeView *f_visitor;
};
struct VmLub_BodyEvent {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  bool f_valid;
  float f_x;
  float f_y;
  float f_angle;
  bool f_fell_0asleep;
};
struct VmLub_RayHit {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  void *f_shape;
  void *f_tag;
  void *f_chain;
  VmLubOptBool f_segment;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptI32 f_kind;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
  bool f_valid;
  float f_x;
  float f_y;
  float f_nx;
  float f_ny;
  float f_fraction;
  VmLubOptI32 f_node_0visits;
  VmLubOptI32 f_leaf_0visits;
};
struct VmLub_ShapeRayHit {
  uint32_t type_id;
  uint64_t host_value;
  float f_x;
  float f_y;
  float f_nx;
  float f_ny;
  float f_fraction;
  int32_t f_iterations;
};
struct VmLub_MoverCast {
  uint32_t type_id;
  uint64_t host_value;
  float f_fraction;
  float f_dx;
  float f_dy;
};
struct VmLub_MoverPlane {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  void *f_shape;
  void *f_tag;
  void *f_chain;
  VmLubOptBool f_segment;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptI32 f_kind;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
  bool f_valid;
  bool f_hit;
  float f_x;
  float f_y;
  float f_nx;
  float f_ny;
  float f_offset;
};
struct VmLub_Profile {
  uint32_t type_id;
  uint64_t host_value;
  float f_step;
  float f_pairs;
  float f_collide;
  float f_solve;
  float f_solver_0setup;
  float f_constraints;
  float f_prepare_0constraints;
  float f_integrate_0velocities;
  float f_warm_0start;
  float f_solve_0impulses;
  float f_integrate_0positions;
  float f_relax_0impulses;
  float f_restitution;
  float f_store_0impulses;
  float f_split_0islands;
  float f_transforms;
  float f_sensor_0hits;
  float f_joint_0events;
  float f_hit_0events;
  float f_refit;
  float f_bullets;
  float f_sleep_0islands;
  float f_sensors;
};
struct VmLub_Counters {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_body_0count;
  int32_t f_shape_0count;
  int32_t f_contact_0count;
  int32_t f_joint_0count;
  int32_t f_island_0count;
  int32_t f_stack_0used;
  int32_t f_static_0tree_0height;
  int32_t f_tree_0height;
  int32_t f_byte_0count;
  int32_t f_task_0count;
  void *f_color_0counts;
};
struct VmLub_WorldRef3d {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_BodyRef3d {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_ShapeRef3d {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_JointRef3d {
  uint32_t type_id;
  uint64_t host_value;
};
struct VmLub_InitialState3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_z;
  VmLubOpt_Quat3d f_quat;
  VmLubOpt_Vec3d f_euler;
  VmLubOptF32 f_vx;
  VmLubOptF32 f_vy;
  VmLubOptF32 f_vz;
  VmLubOptF32 f_wx;
  VmLubOptF32 f_wy;
  VmLubOptF32 f_wz;
  VmLubOptBool f_awake;
};
struct VmLub_ShapeView3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  void *f_shape;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptI32 f_kind;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
  bool f_valid;
};
struct VmLub_PreSolveContact3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShapeView3d *f_a;
  VmLub_ShapeView3d *f_b;
  float f_x;
  float f_y;
  float f_z;
  float f_nx;
  float f_ny;
  float f_nz;
};
struct VmLub_WorldCallbacks3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_filter;
  void *f_pre_0solve;
  void *f_friction;
  void *f_restitution;
};
struct VmLub_WorldOpts3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOpt_Vec3d f_gravity;
  VmLubOptF32 f_fixed_0dt;
  VmLubOptI32 f_substeps;
  VmLubOptI32 f_max_0steps;
  VmLubOptBool f_sleep;
  VmLubOptBool f_continuous;
  VmLubOptF32 f_hit_0event_0threshold;
  VmLub_WorldCallbacks3d *f_callbacks;
};
struct VmLub_BeginOpts3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_prune;
};
struct VmLub_BodyDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptI32 f_type;
  VmLubOptBool f_fixed_0rotation;
  VmLubOptBool f_bullet;
  VmLubOptBool f_enabled;
  VmLubOptBool f_awake;
  VmLubOptBool f_sleep;
  VmLubOptF32 f_sleep_0threshold;
  VmLubOptF32 f_gravity_0scale;
  VmLubOptF32 f_linear_0damping;
  VmLubOptF32 f_angular_0damping;
  VmLub_InitialState3d *f_initial;
};
struct VmLub_FilterDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
};
struct VmLub_SphereDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc3d *f_filter;
  float f_r;
  VmLubOpt_Vec3d f_offset;
};
struct VmLub_BoxDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc3d *f_filter;
  float f_hx;
  float f_hy;
  float f_hz;
  VmLubOpt_Vec3d f_offset;
  VmLubOpt_Quat3d f_quat;
};
struct VmLub_CapsuleDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc3d *f_filter;
  LubVec3d f_a;
  LubVec3d f_b;
  float f_r;
};
struct VmLub_CylinderDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc3d *f_filter;
  float f_height;
  float f_radius;
  VmLubOptI32 f_sides;
  VmLubOptF32 f_y_0offset;
};
struct VmLub_ConeDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc3d *f_filter;
  float f_height;
  float f_radius1;
  VmLubOptF32 f_radius2;
  VmLubOptI32 f_slices;
};
struct VmLub_HullDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc3d *f_filter;
  void *f_points;
  VmLubOptI32 f_max_0vertices;
};
struct VmLub_SurfaceMaterial3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  VmLubOptI32 f_material_0id;
};
struct VmLub_MeshDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc3d *f_filter;
  void *f_positions;
  void *f_indices;
  VmLubOpt_Vec3d f_scale;
  VmLubOptBool f_weld_0vertices;
  VmLubOptF32 f_weld_0tolerance;
  VmLubOptBool f_use_0median_0split;
  VmLubOptBool f_identify_0edges;
  void *f_materials;
  void *f_material_0indices;
};
struct VmLub_HeightFieldDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc3d *f_filter;
  void *f_heights;
  int32_t f_x_0count;
  int32_t f_z_0count;
  VmLubOptF32 f_cell_0width;
  VmLubOpt_Vec3d f_scale;
  VmLubOptF32 f_min_0height;
  VmLubOptF32 f_max_0height;
  VmLubOptBool f_clockwise_0winding;
};
struct VmLub_CompoundSphere3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_r;
  VmLubOpt_Vec3d f_center;
};
struct VmLub_CompoundBox3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_hx;
  float f_hy;
  float f_hz;
};
struct VmLub_CompoundCapsule3d {
  uint32_t type_id;
  uint64_t host_value;
  LubVec3d f_a;
  LubVec3d f_b;
  float f_r;
};
struct VmLub_CompoundChild3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_FrameDesc3d *f_pose;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  VmLubOptI32 f_material_0id;
  VmLub_CompoundSphere3d *f_sphere;
  VmLub_CompoundBox3d *f_box;
  VmLub_CompoundCapsule3d *f_capsule;
};
struct VmLub_CompoundDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptBool f_sensor;
  VmLubOptBool f_contact;
  VmLubOptBool f_hit;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_pre_0solve;
  VmLub_FilterDesc3d *f_filter;
  void *f_children;
};
struct VmLub_CommandOpts3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_wake;
  VmLubOpt_Vec3d f_point;
};
struct VmLub_VelocityDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_vx;
  VmLubOptF32 f_vy;
  VmLubOptF32 f_vz;
  VmLubOptF32 f_wx;
  VmLubOptF32 f_wy;
  VmLubOptF32 f_wz;
};
struct VmLub_PoseDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_z;
  VmLubOpt_Quat3d f_quat;
  VmLubOpt_Vec3d f_euler;
};
struct VmLub_TargetDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_z;
  VmLubOpt_Quat3d f_quat;
  VmLubOpt_Vec3d f_euler;
  VmLubOptF32 f_time_0step;
  VmLubOptBool f_wake;
};
struct VmLub_FrameDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_z;
  VmLubOpt_Quat3d f_quat;
  VmLubOpt_Vec3d f_euler;
};
struct VmLub_JointSpringDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_enabled;
  VmLubOptF32 f_hertz;
  VmLubOptF32 f_damping_0ratio;
  VmLubOptF32 f_linear_0hertz;
  VmLubOptF32 f_linear_0damping_0ratio;
  VmLubOptF32 f_angular_0hertz;
  VmLubOptF32 f_angular_0damping_0ratio;
  VmLubOptF32 f_max_0torque;
};
struct VmLub_JointLimitDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_enabled;
  VmLubOptF32 f_lower;
  VmLubOptF32 f_upper;
  VmLubOptF32 f_min_0length;
  VmLubOptF32 f_max_0length;
  VmLubOptF32 f_cone_0angle;
  VmLubOptF32 f_lower_0twist_0angle;
  VmLubOptF32 f_upper_0twist_0angle;
};
struct VmLub_JointMotorDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_enabled;
  VmLubOptF32 f_speed;
  VmLubOptF32 f_max_0force;
  VmLubOptF32 f_max_0torque;
  VmLubOpt_Vec3d f_velocity;
  VmLubOpt_Vec3d f_linear_0velocity;
  VmLubOpt_Vec3d f_angular_0velocity;
  VmLubOptF32 f_max_0velocity_0force;
  VmLubOptF32 f_max_0velocity_0torque;
};
struct VmLub_JointTargetDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_translation;
  VmLubOptF32 f_angle;
  VmLubOptF32 f_steering_0angle;
  VmLubOpt_Quat3d f_quat;
  VmLubOpt_Vec3d f_euler;
  VmLubOpt_Vec3d f_linear_0velocity;
  VmLubOpt_Vec3d f_angular_0velocity;
};
struct VmLub_JointDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptI32 f_version;
  VmLubOptI32 f_type;
  VmLub_BodyRef3d *f_body_0a;
  VmLub_BodyRef3d *f_body_0b;
  VmLubOpt_Vec3d f_anchor_0a;
  VmLubOpt_Vec3d f_anchor_0b;
  VmLubOpt_Vec3d f_axis;
  VmLub_FrameDesc3d *f_frame_0a;
  VmLub_FrameDesc3d *f_frame_0b;
  VmLubOptBool f_collide_0connected;
  VmLubOptF32 f_force_0threshold;
  VmLubOptF32 f_torque_0threshold;
  VmLubOptF32 f_constraint_0hertz;
  VmLubOptF32 f_constraint_0damping_0ratio;
  VmLubOptF32 f_length;
  VmLubOptF32 f_min_0length;
  VmLubOptF32 f_max_0length;
  VmLubOptF32 f_lower;
  VmLubOptF32 f_upper;
  VmLubOptF32 f_hertz;
  VmLubOptF32 f_damping_0ratio;
  VmLubOptF32 f_linear_0hertz;
  VmLubOptF32 f_angular_0hertz;
  VmLubOptF32 f_linear_0damping_0ratio;
  VmLubOptF32 f_angular_0damping_0ratio;
  VmLubOptF32 f_max_0force;
  VmLubOptF32 f_max_0torque;
  VmLubOptF32 f_max_0velocity_0force;
  VmLubOptF32 f_max_0velocity_0torque;
  VmLubOptF32 f_max_0spring_0force;
  VmLubOptF32 f_max_0spring_0torque;
  VmLubOptF32 f_motor_0speed;
  VmLubOptF32 f_target_0angle;
  VmLubOptF32 f_target_0translation;
  VmLubOpt_Quat3d f_target_0rotation;
  VmLubOpt_Vec3d f_linear_0velocity;
  VmLubOpt_Vec3d f_angular_0velocity;
  VmLubOpt_Vec3d f_motor_0velocity;
  VmLubOptBool f_enable_0spring;
  VmLubOptBool f_enable_0limit;
  VmLubOptBool f_enable_0motor;
  VmLubOptF32 f_cone_0angle;
  VmLubOptBool f_enable_0cone_0limit;
  VmLubOptBool f_enable_0twist_0limit;
  VmLubOptF32 f_lower_0twist_0angle;
  VmLubOptF32 f_upper_0twist_0angle;
  VmLubOptBool f_lock_0linear_0x;
  VmLubOptBool f_lock_0linear_0y;
  VmLubOptBool f_lock_0linear_0z;
  VmLubOptBool f_lock_0angular_0x_0y;
  VmLub_JointSpringDesc3d *f_spring;
  VmLub_JointLimitDesc3d *f_limit;
  VmLub_JointMotorDesc3d *f_motor;
};
struct VmLub_MaterialDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_density;
  VmLubOptF32 f_friction;
  VmLubOptF32 f_restitution;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
};
struct VmLub_ShapeEventsDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptBool f_sensor_0events;
  VmLubOptBool f_contact;
  VmLubOptBool f_pre_0solve;
  VmLubOptBool f_hit;
};
struct VmLub_MoverDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  LubVec3d f_a;
  LubVec3d f_b;
  float f_r;
  VmLubOptF32 f_dx;
  VmLubOptF32 f_dy;
  VmLubOptF32 f_dz;
  VmLubOptF32 f_max_0fraction;
  VmLub_FilterDesc3d *f_filter;
};
struct VmLub_RaycastDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_z;
  VmLubOptF32 f_dx;
  VmLubOptF32 f_dy;
  VmLubOptF32 f_dz;
  VmLubOptF32 f_max_0fraction;
  VmLub_FilterDesc3d *f_filter;
};
struct VmLub_AabbDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_min_0x;
  float f_min_0y;
  float f_min_0z;
  float f_max_0x;
  float f_max_0y;
  float f_max_0z;
  VmLub_FilterDesc3d *f_filter;
};
struct VmLub_SphereProxy3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_r;
  VmLubOpt_Vec3d f_center;
};
struct VmLub_BoxProxy3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_hx;
  float f_hy;
  float f_hz;
  VmLubOptF32 f_radius;
  VmLubOpt_Vec3d f_center;
  VmLubOpt_Quat3d f_quat;
};
struct VmLub_CapsuleProxy3d {
  uint32_t type_id;
  uint64_t host_value;
  LubVec3d f_a;
  LubVec3d f_b;
  float f_r;
};
struct VmLub_ShapeProxyDesc3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_SphereProxy3d *f_sphere;
  VmLub_BoxProxy3d *f_box;
  VmLub_CapsuleProxy3d *f_capsule;
  VmLubOptF32 f_dx;
  VmLubOptF32 f_dy;
  VmLubOptF32 f_dz;
  VmLubOptF32 f_max_0fraction;
  VmLub_FilterDesc3d *f_filter;
};
struct VmLub_Pose3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_x;
  float f_y;
  float f_z;
  float f_qx;
  float f_qy;
  float f_qz;
  float f_qw;
  float f_vx;
  float f_vy;
  float f_vz;
  float f_wx;
  float f_wy;
  float f_wz;
  bool f_awake;
  bool f_enabled;
  bool f_sleep;
  float f_sleep_0threshold;
};
struct VmLub_Velocity3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_x;
  float f_y;
  float f_z;
  float f_wx;
  float f_wy;
  float f_wz;
};
struct VmLub_Inertia3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_xx;
  float f_yy;
  float f_zz;
  float f_xy;
  float f_xz;
  float f_yz;
};
struct VmLub_MassData3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_mass;
  LubVec3d f_center;
  LubVec3d f_local_0center;
  VmLub_Inertia3d *f_inertia;
};
struct VmLub_Aabb3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_min_0x;
  float f_min_0y;
  float f_min_0z;
  float f_max_0x;
  float f_max_0y;
  float f_max_0z;
};
struct VmLub_ShapeInfo3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  void *f_shape;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptI32 f_kind;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
  bool f_valid;
  float f_density;
  float f_friction;
  float f_restitution;
  bool f_sensor;
  bool f_sensor_0events;
  bool f_contact;
  bool f_pre_0solve;
  bool f_hit;
  VmLub_FilterInfo *f_filter;
  VmLub_Aabb3d *f_aabb;
};
struct VmLub_WorldInfo3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_key;
  bool f_valid;
  int32_t f_version;
  int32_t f_generation;
  bool f_begun;
  bool f_prune;
  float f_fixed_0dt;
  int32_t f_substeps;
  int32_t f_max_0steps;
  float f_accumulator;
  int32_t f_pending_0commands;
  VmLubOpt_Vec3d f_gravity;
  VmLubOptBool f_sleep;
  VmLubOptBool f_continuous;
  VmLubOptBool f_warm_0starting;
  VmLubOptF32 f_restitution_0threshold;
  VmLubOptF32 f_hit_0event_0threshold;
  VmLubOptF32 f_maximum_0linear_0speed;
  VmLubOptI32 f_awake_0body_0count;
};
struct VmLub_StepInfo3d {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_steps;
  int32_t f_commands;
  float f_alpha;
  bool f_dropped;
  int32_t f_contact_0begins;
  int32_t f_contact_0ends;
  int32_t f_contact_0hits;
  int32_t f_sensor_0begins;
  int32_t f_sensor_0ends;
  int32_t f_body_0moves;
  int32_t f_body_0events;
  int32_t f_joint_0events;
};
struct VmLub_Frame3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_x;
  float f_y;
  float f_z;
  float f_qx;
  float f_qy;
  float f_qz;
  float f_qw;
};
struct VmLub_JointView3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_joint;
  int32_t f_type;
  void *f_a;
  void *f_b;
  bool f_valid;
};
struct VmLub_JointInfo3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_joint;
  int32_t f_type;
  void *f_a;
  void *f_b;
  bool f_valid;
  bool f_collide_0connected;
  LubVec3d f_force;
  LubVec3d f_torque;
  float f_linear_0separation;
  float f_angular_0separation;
  VmLub_Frame3d *f_local_0frame_0a;
  VmLub_Frame3d *f_local_0frame_0b;
};
struct VmLub_ContactData3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShapeView3d *f_a;
  VmLub_ShapeView3d *f_b;
  float f_nx;
  float f_ny;
  float f_nz;
  int32_t f_manifold_0count;
  int32_t f_point_0count;
  VmLubOptF32 f_x;
  VmLubOptF32 f_y;
  VmLubOptF32 f_z;
  VmLubOptF32 f_separation;
};
struct VmLub_ContactEvent3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShapeView3d *f_a;
  VmLub_ShapeView3d *f_b;
  float f_nx;
  float f_ny;
  float f_nz;
  int32_t f_point_0count;
  float f_x;
  float f_y;
  float f_z;
  VmLubOptF32 f_approach_0speed;
};
struct VmLub_SensorEvent3d {
  uint32_t type_id;
  uint64_t host_value;
  VmLub_ShapeView3d *f_sensor;
  VmLub_ShapeView3d *f_visitor;
};
struct VmLub_BodyEvent3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  bool f_valid;
  float f_x;
  float f_y;
  float f_z;
  float f_qx;
  float f_qy;
  float f_qz;
  float f_qw;
  bool f_fell_0asleep;
};
struct VmLub_JointEvent3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_joint;
  int32_t f_type;
  void *f_a;
  void *f_b;
  bool f_valid;
};
struct VmLub_RayHit3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  void *f_shape;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptI32 f_kind;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
  bool f_valid;
  float f_x;
  float f_y;
  float f_z;
  float f_nx;
  float f_ny;
  float f_nz;
  float f_fraction;
  int32_t f_hit_0material_0id;
  int32_t f_triangle_0index;
  int32_t f_child_0index;
  VmLubOptI32 f_node_0visits;
  VmLubOptI32 f_leaf_0visits;
};
struct VmLub_ShapeRayHit3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_x;
  float f_y;
  float f_z;
  float f_nx;
  float f_ny;
  float f_nz;
  float f_fraction;
  int32_t f_iterations;
  int32_t f_triangle_0index;
  int32_t f_child_0index;
};
struct VmLub_MoverCast3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_fraction;
  float f_dx;
  float f_dy;
  float f_dz;
};
struct VmLub_MoverPlane3d {
  uint32_t type_id;
  uint64_t host_value;
  void *f_body;
  void *f_shape;
  void *f_tag;
  void *f_material_0name;
  VmLubOptI32 f_material_0id;
  VmLubOptI32 f_kind;
  void *f_category_0bits;
  void *f_mask_0bits;
  VmLubOptI32 f_group;
  bool f_valid;
  float f_x;
  float f_y;
  float f_z;
  float f_nx;
  float f_ny;
  float f_nz;
  float f_offset;
  int32_t f_plane_0count;
};
struct VmLub_Profile3d {
  uint32_t type_id;
  uint64_t host_value;
  float f_step;
  float f_pairs;
  float f_collide;
  float f_solve;
  float f_solver_0setup;
  float f_constraints;
  float f_prepare_0constraints;
  float f_integrate_0velocities;
  float f_warm_0start;
  float f_solve_0impulses;
  float f_integrate_0positions;
  float f_relax_0impulses;
  float f_restitution;
  float f_store_0impulses;
  float f_split_0islands;
  float f_transforms;
  float f_sensor_0hits;
  float f_joint_0events;
  float f_hit_0events;
  float f_refit;
  float f_bullets;
  float f_sleep_0islands;
  float f_sensors;
};
struct VmLub_Counters3d {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_body_0count;
  int32_t f_shape_0count;
  int32_t f_contact_0count;
  int32_t f_joint_0count;
  int32_t f_island_0count;
  int32_t f_stack_0used;
  int32_t f_arena_0capacity;
  int32_t f_static_0tree_0height;
  int32_t f_tree_0height;
  int32_t f_sat_0call_0count;
  int32_t f_sat_0cache_0hit_0count;
  int32_t f_byte_0count;
  int32_t f_task_0count;
  int32_t f_awake_0contact_0count;
  int32_t f_recycled_0contact_0count;
  int32_t f_distance_0iterations;
  int32_t f_push_0back_0iterations;
  int32_t f_root_0iterations;
  void *f_color_0counts;
  void *f_manifold_0counts;
};
struct VmLub_PickHit {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_draw;
  void *f_site;
  void *f_self;
};
struct VmLub_TraceValue {
  uint32_t type_id;
  uint64_t host_value;
  void *f_site;
  void *f_text;
};
struct VmLub_InspectNode {
  uint32_t type_id;
  uint64_t host_value;
  void *f_path;
  void *f_name;
  void *f_text;
  void *f_type;
  void *f_id;
  int32_t f_count;
  bool f_cycle;
};
struct VmLub_InspectInstance {
  uint32_t type_id;
  uint64_t host_value;
  void *f_type;
  void *f_path;
  void *f_id;
};
struct VmLub_ProfileLine {
  uint32_t type_id;
  uint64_t host_value;
  void *f_site;
  float f_ms;
  int32_t f_bytes;
  int32_t f_allocs;
};
struct VmLub_GcPause {
  uint32_t type_id;
  uint64_t host_value;
  float f_ms;
  int32_t f_live_0kb;
};
struct VmLub_KeptObject {
  uint32_t type_id;
  uint64_t host_value;
  void *f_site;
  void *f_holder;
  int32_t f_count;
  int32_t f_bytes;
};
struct VmLub_GpuPass {
  uint32_t type_id;
  uint64_t host_value;
  void *f_site;
  void *f_target;
  float f_ms;
  int32_t f_draws;
};
struct VmLub_EventData {
  uint32_t type_id;
  uint64_t host_value;
  int32_t f_kind;
  int32_t f_key;
  int32_t f_mods;
  int32_t f_typed;
  int32_t f_plain;
  int32_t f_button;
  float f_x;
  float f_y;
  float f_dx;
  float f_dy;
};
_Static_assert(offsetof(VmLub_Bindings, host_value) == 8,
               "the VM puts host_value 8 bytes into the payload");
/* For the types the module has, checks that the offsets in the VM type table
 * match the C structs (after loading and reload) */
static const struct {
  const char *type, *field;
  size_t offset;
} vm_lub_layout[] = {
    {"Lub.Blend", "src", offsetof(LubBlend, src)},
    {"Lub.Blend", "dst", offsetof(LubBlend, dst)},
    {"Lub.Blend", "op", offsetof(LubBlend, op)},
    {"Lub.Blend", "src_alpha", offsetof(LubBlend, src_alpha)},
    {"Lub.Blend", "dst_alpha", offsetof(LubBlend, dst_alpha)},
    {"Lub.Blend", "op_alpha", offsetof(LubBlend, op_alpha)},
    {"Lub.Blend?", "HasValue", offsetof(VmLubOpt_Blend, has)},
    {"Lub.Blend?", "Value", offsetof(VmLubOpt_Blend, v)},
    {"Lub.Vec2d", "x", offsetof(LubVec2d, x)},
    {"Lub.Vec2d", "y", offsetof(LubVec2d, y)},
    {"Lub.Vec2d?", "HasValue", offsetof(VmLubOpt_Vec2d, has)},
    {"Lub.Vec2d?", "Value", offsetof(VmLubOpt_Vec2d, v)},
    {"Lub.Vec3d", "x", offsetof(LubVec3d, x)},
    {"Lub.Vec3d", "y", offsetof(LubVec3d, y)},
    {"Lub.Vec3d", "z", offsetof(LubVec3d, z)},
    {"Lub.Vec3d?", "HasValue", offsetof(VmLubOpt_Vec3d, has)},
    {"Lub.Vec3d?", "Value", offsetof(VmLubOpt_Vec3d, v)},
    {"Lub.Quat3d", "x", offsetof(LubQuat3d, x)},
    {"Lub.Quat3d", "y", offsetof(LubQuat3d, y)},
    {"Lub.Quat3d", "z", offsetof(LubQuat3d, z)},
    {"Lub.Quat3d", "w", offsetof(LubQuat3d, w)},
    {"Lub.Quat3d?", "HasValue", offsetof(VmLubOpt_Quat3d, has)},
    {"Lub.Quat3d?", "Value", offsetof(VmLubOpt_Quat3d, v)},
    {"Lub.Bindings", "blob", offsetof(VmLub_Bindings, f_blob)},
    {"Lub.TextureRef", "version", offsetof(VmLub_TextureRef, f_version)},
    {"Lub.ShaderRef", "version", offsetof(VmLub_ShaderRef, f_version)},
    {"Lub.BufferRef", "version", offsetof(VmLub_BufferRef, f_version)},
    {"Lub.Bytes", "length", offsetof(VmLub_Bytes, f_length)},
    {"Lub.AppStatus", "running", offsetof(VmLub_AppStatus, f_running)},
    {"Lub.AppStatus", "reloads", offsetof(VmLub_AppStatus, f_reloads)},
    {"Lub.AppStatus", "restarts", offsetof(VmLub_AppStatus, f_restarts)},
    {"Lub.AppStatus", "build_error", offsetof(VmLub_AppStatus, f_build_0error)},
    {"Lub.AppStatus", "reload_notes",
     offsetof(VmLub_AppStatus, f_reload_0notes)},
    {"Lub.ProjectInputs", "entry", offsetof(VmLub_ProjectInputs, f_entry)},
    {"Lub.ProjectInputs", "dirs", offsetof(VmLub_ProjectInputs, f_dirs)},
    {"Lub.ProjectInputs", "sources", offsetof(VmLub_ProjectInputs, f_sources)},
    {"Lub.ProjectInputs", "refs", offsetof(VmLub_ProjectInputs, f_refs)},
    {"Lub.StepInput", "keyboard", offsetof(VmLub_StepInput, f_keyboard)},
    {"Lub.StepInput", "mouse", offsetof(VmLub_StepInput, f_mouse)},
    {"Lub.StepInput", "gamepad", offsetof(VmLub_StepInput, f_gamepad)},
    {"Lub.StepInput", "mouse_x", offsetof(VmLub_StepInput, f_mouse_0x)},
    {"Lub.StepInput", "mouse_y", offsetof(VmLub_StepInput, f_mouse_0y)},
    {"Lub.StepInput", "xr", offsetof(VmLub_StepInput, f_xr)},
    {"Lub.StepInput", "xr_targets", offsetof(VmLub_StepInput, f_xr_0targets)},
    {"Lub.StepInput", "xr_view_projections",
     offsetof(VmLub_StepInput, f_xr_0view_0projections)},
    {"Lub.StepInput", "keep", offsetof(VmLub_StepInput, f_keep)},
    {"Lub.StepInput", "replay", offsetof(VmLub_StepInput, f_replay)},
    {"Lub.PassOpts", "target", offsetof(VmLub_PassOpts, f_target)},
    {"Lub.PassOpts", "targets", offsetof(VmLub_PassOpts, f_targets)},
    {"Lub.PassOpts", "depth_target", offsetof(VmLub_PassOpts, f_depth_0target)},
    {"Lub.PassOpts", "clear_color", offsetof(VmLub_PassOpts, f_clear_0color)},
    {"Lub.PassOpts", "clear_colors", offsetof(VmLub_PassOpts, f_clear_0colors)},
    {"Lub.PassOpts", "clear_depth", offsetof(VmLub_PassOpts, f_clear_0depth)},
    {"Lub.PassOpts", "load", offsetof(VmLub_PassOpts, f_load)},
    {"Lub.DrawOpts", "shader", offsetof(VmLub_DrawOpts, f_shader)},
    {"Lub.DrawOpts", "blend", offsetof(VmLub_DrawOpts, f_blend)},
    {"Lub.DrawOpts", "cull", offsetof(VmLub_DrawOpts, f_cull)},
    {"Lub.DrawOpts", "primitive", offsetof(VmLub_DrawOpts, f_primitive)},
    {"Lub.DrawOpts", "depth", offsetof(VmLub_DrawOpts, f_depth)},
    {"Lub.DrawOpts", "depth_write", offsetof(VmLub_DrawOpts, f_depth_0write)},
    {"Lub.DispatchOpts", "shader", offsetof(VmLub_DispatchOpts, f_shader)},
    {"Lub.TextureOpts", "filter", offsetof(VmLub_TextureOpts, f_filter)},
    {"Lub.TextureOpts", "wrap", offsetof(VmLub_TextureOpts, f_wrap)},
    {"Lub.TextureOpts", "target", offsetof(VmLub_TextureOpts, f_target)},
    {"Lub.TextureOpts", "storage", offsetof(VmLub_TextureOpts, f_storage)},
    {"Lub.XrView", "target", offsetof(VmLub_XrView, f_target)},
    {"Lub.XrView", "width", offsetof(VmLub_XrView, f_width)},
    {"Lub.XrView", "height", offsetof(VmLub_XrView, f_height)},
    {"Lub.XrView", "position", offsetof(VmLub_XrView, f_position)},
    {"Lub.XrView", "orientation", offsetof(VmLub_XrView, f_orientation)},
    {"Lub.XrView", "view_projection",
     offsetof(VmLub_XrView, f_view_0projection)},
    {"Lub.XrInput", "active", offsetof(VmLub_XrInput, f_active)},
    {"Lub.XrInput", "stick_x", offsetof(VmLub_XrInput, f_stick_0x)},
    {"Lub.XrInput", "stick_y", offsetof(VmLub_XrInput, f_stick_0y)},
    {"Lub.XrInput", "trigger", offsetof(VmLub_XrInput, f_trigger)},
    {"Lub.XrInput", "grip", offsetof(VmLub_XrInput, f_grip)},
    {"Lub.XrInput", "primary", offsetof(VmLub_XrInput, f_primary)},
    {"Lub.XrInput", "secondary", offsetof(VmLub_XrInput, f_secondary)},
    {"Lub.XrInput", "menu", offsetof(VmLub_XrInput, f_menu)},
    {"Lub.XrInput", "stick_click", offsetof(VmLub_XrInput, f_stick_0click)},
    {"Lub.XrInput", "pose_valid", offsetof(VmLub_XrInput, f_pose_0valid)},
    {"Lub.XrInput", "aim_position", offsetof(VmLub_XrInput, f_aim_0position)},
    {"Lub.XrInput", "aim_orientation",
     offsetof(VmLub_XrInput, f_aim_0orientation)},
    {"Lub.XrInput", "grip_position", offsetof(VmLub_XrInput, f_grip_0position)},
    {"Lub.XrInput", "grip_orientation",
     offsetof(VmLub_XrInput, f_grip_0orientation)},
    {"Lub.ConfigOpts", "backend", offsetof(VmLub_ConfigOpts, f_backend)},
    {"Lub.ConfigOpts", "width", offsetof(VmLub_ConfigOpts, f_width)},
    {"Lub.ConfigOpts", "height", offsetof(VmLub_ConfigOpts, f_height)},
    {"Lub.ConfigOpts", "resource_sweep_after_frames",
     offsetof(VmLub_ConfigOpts, f_resource_0sweep_0after_0frames)},
    {"Lub.ConfigOpts", "readback_depth",
     offsetof(VmLub_ConfigOpts, f_readback_0depth)},
    {"Lub.ConfigOpts", "readback_fixed_latency",
     offsetof(VmLub_ConfigOpts, f_readback_0fixed_0latency)},
    {"Lub.MeshData", "positions", offsetof(VmLub_MeshData, f_positions)},
    {"Lub.MeshData", "normals", offsetof(VmLub_MeshData, f_normals)},
    {"Lub.MeshData", "indices", offsetof(VmLub_MeshData, f_indices)},
    {"Lub.MeshData", "vert_count", offsetof(VmLub_MeshData, f_vert_0count)},
    {"Lub.MeshData", "index_count", offsetof(VmLub_MeshData, f_index_0count)},
    {"Lub.MeshData", "uvs", offsetof(VmLub_MeshData, f_uvs)},
    {"Lub.MeshData", "tangents", offsetof(VmLub_MeshData, f_tangents)},
    {"Lub.MeshData", "bounds_min", offsetof(VmLub_MeshData, f_bounds_0min)},
    {"Lub.MeshData", "bounds_max", offsetof(VmLub_MeshData, f_bounds_0max)},
    {"Lub.MeshData", "cell", offsetof(VmLub_MeshData, f_cell)},
    {"Lub.MeshData", "colors", offsetof(VmLub_MeshData, f_colors)},
    {"Lub.MeshData", "metal_rough", offsetof(VmLub_MeshData, f_metal_0rough)},
    {"Lub.MeshData", "joints", offsetof(VmLub_MeshData, f_joints)},
    {"Lub.MeshData", "weights", offsetof(VmLub_MeshData, f_weights)},
    {"Lub.MeshData", "bones", offsetof(VmLub_MeshData, f_bones)},
    {"Lub.SdfBone", "name", offsetof(VmLub_SdfBone, f_name)},
    {"Lub.SdfBone", "x", offsetof(VmLub_SdfBone, f_x)},
    {"Lub.SdfBone", "y", offsetof(VmLub_SdfBone, f_y)},
    {"Lub.SdfBone", "z", offsetof(VmLub_SdfBone, f_z)},
    {"Lub.SdfNodeDesc", "op", offsetof(VmLub_SdfNodeDesc, f_op)},
    {"Lub.SdfNodeDesc", "a", offsetof(VmLub_SdfNodeDesc, f_a)},
    {"Lub.SdfNodeDesc", "b", offsetof(VmLub_SdfNodeDesc, f_b)},
    {"Lub.SdfNodeDesc", "params", offsetof(VmLub_SdfNodeDesc, f_params)},
    {"Lub.SdfNodeDesc", "name", offsetof(VmLub_SdfNodeDesc, f_name)},
    {"Lub.GltfMaterial", "base_color_factor",
     offsetof(VmLub_GltfMaterial, f_base_0color_0factor)},
    {"Lub.GltfMaterial", "metallic_factor",
     offsetof(VmLub_GltfMaterial, f_metallic_0factor)},
    {"Lub.GltfMaterial", "roughness_factor",
     offsetof(VmLub_GltfMaterial, f_roughness_0factor)},
    {"Lub.GltfMaterial", "alpha_mode",
     offsetof(VmLub_GltfMaterial, f_alpha_0mode)},
    {"Lub.GltfMaterial", "alpha_cutoff",
     offsetof(VmLub_GltfMaterial, f_alpha_0cutoff)},
    {"Lub.GltfMaterial", "double_sided",
     offsetof(VmLub_GltfMaterial, f_double_0sided)},
    {"Lub.GltfMaterial", "normal_scale",
     offsetof(VmLub_GltfMaterial, f_normal_0scale)},
    {"Lub.GltfMaterial", "base_color_path",
     offsetof(VmLub_GltfMaterial, f_base_0color_0path)},
    {"Lub.GltfMaterial", "metallic_roughness_path",
     offsetof(VmLub_GltfMaterial, f_metallic_0roughness_0path)},
    {"Lub.GltfMaterial", "normal_path",
     offsetof(VmLub_GltfMaterial, f_normal_0path)},
    {"Lub.GltfMaterial", "name", offsetof(VmLub_GltfMaterial, f_name)},
    {"Lub.GltfPrimitive", "mesh", offsetof(VmLub_GltfPrimitive, f_mesh)},
    {"Lub.GltfPrimitive", "material_index",
     offsetof(VmLub_GltfPrimitive, f_material_0index)},
    {"Lub.GltfPrimitive", "material",
     offsetof(VmLub_GltfPrimitive, f_material)},
    {"Lub.GltfMesh", "mesh", offsetof(VmLub_GltfMesh, f_mesh)},
    {"Lub.GltfMesh", "primitives", offsetof(VmLub_GltfMesh, f_primitives)},
    {"Lub.GltfMesh", "material", offsetof(VmLub_GltfMesh, f_material)},
    {"Lub.GlyphBitmap", "w", offsetof(VmLub_GlyphBitmap, f_w)},
    {"Lub.GlyphBitmap", "h", offsetof(VmLub_GlyphBitmap, f_h)},
    {"Lub.GlyphBitmap", "xoff", offsetof(VmLub_GlyphBitmap, f_xoff)},
    {"Lub.GlyphBitmap", "yoff", offsetof(VmLub_GlyphBitmap, f_yoff)},
    {"Lub.GlyphBitmap", "advance", offsetof(VmLub_GlyphBitmap, f_advance)},
    {"Lub.GlyphBitmap", "bytes", offsetof(VmLub_GlyphBitmap, f_bytes)},
    {"Lub.GlyphMesh", "mesh", offsetof(VmLub_GlyphMesh, f_mesh)},
    {"Lub.GlyphMesh", "advance", offsetof(VmLub_GlyphMesh, f_advance)},
    {"Lub.FontMetrics", "ascent", offsetof(VmLub_FontMetrics, f_ascent)},
    {"Lub.FontMetrics", "descent", offsetof(VmLub_FontMetrics, f_descent)},
    {"Lub.FontMetrics", "line_gap", offsetof(VmLub_FontMetrics, f_line_0gap)},
    {"Lub.PlayOpts", "volume", offsetof(VmLub_PlayOpts, f_volume)},
    {"Lub.PlayOpts", "pitch", offsetof(VmLub_PlayOpts, f_pitch)},
    {"Lub.PlayOpts", "pan", offsetof(VmLub_PlayOpts, f_pan)},
    {"Lub.VoiceOpts", "volume", offsetof(VmLub_VoiceOpts, f_volume)},
    {"Lub.VoiceOpts", "pitch", offsetof(VmLub_VoiceOpts, f_pitch)},
    {"Lub.VoiceOpts", "pan", offsetof(VmLub_VoiceOpts, f_pan)},
    {"Lub.VoiceOpts", "loop", offsetof(VmLub_VoiceOpts, f_loop)},
    {"Lub.AudioInfo", "device", offsetof(VmLub_AudioInfo, f_device)},
    {"Lub.AudioInfo", "rate", offsetof(VmLub_AudioInfo, f_rate)},
    {"Lub.AudioInfo", "voices", offsetof(VmLub_AudioInfo, f_voices)},
    {"Lub.AudioInfo", "snds", offsetof(VmLub_AudioInfo, f_snds)},
    {"Lub.InitialState", "x", offsetof(VmLub_InitialState, f_x)},
    {"Lub.InitialState", "y", offsetof(VmLub_InitialState, f_y)},
    {"Lub.InitialState", "angle", offsetof(VmLub_InitialState, f_angle)},
    {"Lub.InitialState", "vx", offsetof(VmLub_InitialState, f_vx)},
    {"Lub.InitialState", "vy", offsetof(VmLub_InitialState, f_vy)},
    {"Lub.InitialState", "w", offsetof(VmLub_InitialState, f_w)},
    {"Lub.InitialState", "awake", offsetof(VmLub_InitialState, f_awake)},
    {"Lub.ShapeView", "body", offsetof(VmLub_ShapeView, f_body)},
    {"Lub.ShapeView", "shape", offsetof(VmLub_ShapeView, f_shape)},
    {"Lub.ShapeView", "tag", offsetof(VmLub_ShapeView, f_tag)},
    {"Lub.ShapeView", "chain", offsetof(VmLub_ShapeView, f_chain)},
    {"Lub.ShapeView", "segment", offsetof(VmLub_ShapeView, f_segment)},
    {"Lub.ShapeView", "material_name",
     offsetof(VmLub_ShapeView, f_material_0name)},
    {"Lub.ShapeView", "material_id", offsetof(VmLub_ShapeView, f_material_0id)},
    {"Lub.ShapeView", "kind", offsetof(VmLub_ShapeView, f_kind)},
    {"Lub.ShapeView", "category_bits",
     offsetof(VmLub_ShapeView, f_category_0bits)},
    {"Lub.ShapeView", "mask_bits", offsetof(VmLub_ShapeView, f_mask_0bits)},
    {"Lub.ShapeView", "group", offsetof(VmLub_ShapeView, f_group)},
    {"Lub.ShapeView", "valid", offsetof(VmLub_ShapeView, f_valid)},
    {"Lub.MaterialView", "friction", offsetof(VmLub_MaterialView, f_friction)},
    {"Lub.MaterialView", "restitution",
     offsetof(VmLub_MaterialView, f_restitution)},
    {"Lub.MaterialView", "material_id",
     offsetof(VmLub_MaterialView, f_material_0id)},
    {"Lub.ManifoldPoint", "x", offsetof(VmLub_ManifoldPoint, f_x)},
    {"Lub.ManifoldPoint", "y", offsetof(VmLub_ManifoldPoint, f_y)},
    {"Lub.ManifoldPoint", "anchor_a_x",
     offsetof(VmLub_ManifoldPoint, f_anchor_0a_0x)},
    {"Lub.ManifoldPoint", "anchor_a_y",
     offsetof(VmLub_ManifoldPoint, f_anchor_0a_0y)},
    {"Lub.ManifoldPoint", "anchor_b_x",
     offsetof(VmLub_ManifoldPoint, f_anchor_0b_0x)},
    {"Lub.ManifoldPoint", "anchor_b_y",
     offsetof(VmLub_ManifoldPoint, f_anchor_0b_0y)},
    {"Lub.ManifoldPoint", "separation",
     offsetof(VmLub_ManifoldPoint, f_separation)},
    {"Lub.ManifoldPoint", "normal_impulse",
     offsetof(VmLub_ManifoldPoint, f_normal_0impulse)},
    {"Lub.ManifoldPoint", "tangent_impulse",
     offsetof(VmLub_ManifoldPoint, f_tangent_0impulse)},
    {"Lub.ManifoldPoint", "total_normal_impulse",
     offsetof(VmLub_ManifoldPoint, f_total_0normal_0impulse)},
    {"Lub.ManifoldPoint", "normal_velocity",
     offsetof(VmLub_ManifoldPoint, f_normal_0velocity)},
    {"Lub.ManifoldPoint", "id", offsetof(VmLub_ManifoldPoint, f_id)},
    {"Lub.ManifoldPoint", "persisted",
     offsetof(VmLub_ManifoldPoint, f_persisted)},
    {"Lub.PreSolveContact", "a", offsetof(VmLub_PreSolveContact, f_a)},
    {"Lub.PreSolveContact", "b", offsetof(VmLub_PreSolveContact, f_b)},
    {"Lub.PreSolveContact", "nx", offsetof(VmLub_PreSolveContact, f_nx)},
    {"Lub.PreSolveContact", "ny", offsetof(VmLub_PreSolveContact, f_ny)},
    {"Lub.PreSolveContact", "rolling_impulse",
     offsetof(VmLub_PreSolveContact, f_rolling_0impulse)},
    {"Lub.PreSolveContact", "point_count",
     offsetof(VmLub_PreSolveContact, f_point_0count)},
    {"Lub.PreSolveContact", "points",
     offsetof(VmLub_PreSolveContact, f_points)},
    {"Lub.PreSolveContact", "x", offsetof(VmLub_PreSolveContact, f_x)},
    {"Lub.PreSolveContact", "y", offsetof(VmLub_PreSolveContact, f_y)},
    {"Lub.PreSolveContact", "separation",
     offsetof(VmLub_PreSolveContact, f_separation)},
    {"Lub.PreSolveContact", "normal_velocity",
     offsetof(VmLub_PreSolveContact, f_normal_0velocity)},
    {"Lub.WorldCallbacks", "filter", offsetof(VmLub_WorldCallbacks, f_filter)},
    {"Lub.WorldCallbacks", "pre_solve",
     offsetof(VmLub_WorldCallbacks, f_pre_0solve)},
    {"Lub.WorldCallbacks", "friction",
     offsetof(VmLub_WorldCallbacks, f_friction)},
    {"Lub.WorldCallbacks", "restitution",
     offsetof(VmLub_WorldCallbacks, f_restitution)},
    {"Lub.WorldOpts", "version", offsetof(VmLub_WorldOpts, f_version)},
    {"Lub.WorldOpts", "gravity", offsetof(VmLub_WorldOpts, f_gravity)},
    {"Lub.WorldOpts", "fixed_dt", offsetof(VmLub_WorldOpts, f_fixed_0dt)},
    {"Lub.WorldOpts", "substeps", offsetof(VmLub_WorldOpts, f_substeps)},
    {"Lub.WorldOpts", "max_steps", offsetof(VmLub_WorldOpts, f_max_0steps)},
    {"Lub.WorldOpts", "sleep", offsetof(VmLub_WorldOpts, f_sleep)},
    {"Lub.WorldOpts", "continuous", offsetof(VmLub_WorldOpts, f_continuous)},
    {"Lub.WorldOpts", "hit_event_threshold",
     offsetof(VmLub_WorldOpts, f_hit_0event_0threshold)},
    {"Lub.WorldOpts", "callbacks", offsetof(VmLub_WorldOpts, f_callbacks)},
    {"Lub.BeginOpts", "prune", offsetof(VmLub_BeginOpts, f_prune)},
    {"Lub.BodyDesc", "version", offsetof(VmLub_BodyDesc, f_version)},
    {"Lub.BodyDesc", "type", offsetof(VmLub_BodyDesc, f_type)},
    {"Lub.BodyDesc", "fixed_rotation",
     offsetof(VmLub_BodyDesc, f_fixed_0rotation)},
    {"Lub.BodyDesc", "bullet", offsetof(VmLub_BodyDesc, f_bullet)},
    {"Lub.BodyDesc", "enabled", offsetof(VmLub_BodyDesc, f_enabled)},
    {"Lub.BodyDesc", "awake", offsetof(VmLub_BodyDesc, f_awake)},
    {"Lub.BodyDesc", "sleep", offsetof(VmLub_BodyDesc, f_sleep)},
    {"Lub.BodyDesc", "sleep_threshold",
     offsetof(VmLub_BodyDesc, f_sleep_0threshold)},
    {"Lub.BodyDesc", "gravity_scale",
     offsetof(VmLub_BodyDesc, f_gravity_0scale)},
    {"Lub.BodyDesc", "linear_damping",
     offsetof(VmLub_BodyDesc, f_linear_0damping)},
    {"Lub.BodyDesc", "angular_damping",
     offsetof(VmLub_BodyDesc, f_angular_0damping)},
    {"Lub.BodyDesc", "initial", offsetof(VmLub_BodyDesc, f_initial)},
    {"Lub.FilterDesc", "category_bits",
     offsetof(VmLub_FilterDesc, f_category_0bits)},
    {"Lub.FilterDesc", "mask_bits", offsetof(VmLub_FilterDesc, f_mask_0bits)},
    {"Lub.FilterDesc", "group", offsetof(VmLub_FilterDesc, f_group)},
    {"Lub.BoxDesc", "version", offsetof(VmLub_BoxDesc, f_version)},
    {"Lub.BoxDesc", "density", offsetof(VmLub_BoxDesc, f_density)},
    {"Lub.BoxDesc", "friction", offsetof(VmLub_BoxDesc, f_friction)},
    {"Lub.BoxDesc", "restitution", offsetof(VmLub_BoxDesc, f_restitution)},
    {"Lub.BoxDesc", "tag", offsetof(VmLub_BoxDesc, f_tag)},
    {"Lub.BoxDesc", "material_name", offsetof(VmLub_BoxDesc, f_material_0name)},
    {"Lub.BoxDesc", "material_id", offsetof(VmLub_BoxDesc, f_material_0id)},
    {"Lub.BoxDesc", "sensor", offsetof(VmLub_BoxDesc, f_sensor)},
    {"Lub.BoxDesc", "contact", offsetof(VmLub_BoxDesc, f_contact)},
    {"Lub.BoxDesc", "hit", offsetof(VmLub_BoxDesc, f_hit)},
    {"Lub.BoxDesc", "sensor_events", offsetof(VmLub_BoxDesc, f_sensor_0events)},
    {"Lub.BoxDesc", "pre_solve", offsetof(VmLub_BoxDesc, f_pre_0solve)},
    {"Lub.BoxDesc", "filter", offsetof(VmLub_BoxDesc, f_filter)},
    {"Lub.BoxDesc", "hx", offsetof(VmLub_BoxDesc, f_hx)},
    {"Lub.BoxDesc", "hy", offsetof(VmLub_BoxDesc, f_hy)},
    {"Lub.BoxDesc", "cx", offsetof(VmLub_BoxDesc, f_cx)},
    {"Lub.BoxDesc", "cy", offsetof(VmLub_BoxDesc, f_cy)},
    {"Lub.BoxDesc", "angle", offsetof(VmLub_BoxDesc, f_angle)},
    {"Lub.CircleDesc", "version", offsetof(VmLub_CircleDesc, f_version)},
    {"Lub.CircleDesc", "density", offsetof(VmLub_CircleDesc, f_density)},
    {"Lub.CircleDesc", "friction", offsetof(VmLub_CircleDesc, f_friction)},
    {"Lub.CircleDesc", "restitution",
     offsetof(VmLub_CircleDesc, f_restitution)},
    {"Lub.CircleDesc", "tag", offsetof(VmLub_CircleDesc, f_tag)},
    {"Lub.CircleDesc", "material_name",
     offsetof(VmLub_CircleDesc, f_material_0name)},
    {"Lub.CircleDesc", "material_id",
     offsetof(VmLub_CircleDesc, f_material_0id)},
    {"Lub.CircleDesc", "sensor", offsetof(VmLub_CircleDesc, f_sensor)},
    {"Lub.CircleDesc", "contact", offsetof(VmLub_CircleDesc, f_contact)},
    {"Lub.CircleDesc", "hit", offsetof(VmLub_CircleDesc, f_hit)},
    {"Lub.CircleDesc", "sensor_events",
     offsetof(VmLub_CircleDesc, f_sensor_0events)},
    {"Lub.CircleDesc", "pre_solve", offsetof(VmLub_CircleDesc, f_pre_0solve)},
    {"Lub.CircleDesc", "filter", offsetof(VmLub_CircleDesc, f_filter)},
    {"Lub.CircleDesc", "r", offsetof(VmLub_CircleDesc, f_r)},
    {"Lub.CircleDesc", "cx", offsetof(VmLub_CircleDesc, f_cx)},
    {"Lub.CircleDesc", "cy", offsetof(VmLub_CircleDesc, f_cy)},
    {"Lub.CapsuleDesc", "version", offsetof(VmLub_CapsuleDesc, f_version)},
    {"Lub.CapsuleDesc", "density", offsetof(VmLub_CapsuleDesc, f_density)},
    {"Lub.CapsuleDesc", "friction", offsetof(VmLub_CapsuleDesc, f_friction)},
    {"Lub.CapsuleDesc", "restitution",
     offsetof(VmLub_CapsuleDesc, f_restitution)},
    {"Lub.CapsuleDesc", "tag", offsetof(VmLub_CapsuleDesc, f_tag)},
    {"Lub.CapsuleDesc", "material_name",
     offsetof(VmLub_CapsuleDesc, f_material_0name)},
    {"Lub.CapsuleDesc", "material_id",
     offsetof(VmLub_CapsuleDesc, f_material_0id)},
    {"Lub.CapsuleDesc", "sensor", offsetof(VmLub_CapsuleDesc, f_sensor)},
    {"Lub.CapsuleDesc", "contact", offsetof(VmLub_CapsuleDesc, f_contact)},
    {"Lub.CapsuleDesc", "hit", offsetof(VmLub_CapsuleDesc, f_hit)},
    {"Lub.CapsuleDesc", "sensor_events",
     offsetof(VmLub_CapsuleDesc, f_sensor_0events)},
    {"Lub.CapsuleDesc", "pre_solve", offsetof(VmLub_CapsuleDesc, f_pre_0solve)},
    {"Lub.CapsuleDesc", "filter", offsetof(VmLub_CapsuleDesc, f_filter)},
    {"Lub.CapsuleDesc", "ax", offsetof(VmLub_CapsuleDesc, f_ax)},
    {"Lub.CapsuleDesc", "ay", offsetof(VmLub_CapsuleDesc, f_ay)},
    {"Lub.CapsuleDesc", "bx", offsetof(VmLub_CapsuleDesc, f_bx)},
    {"Lub.CapsuleDesc", "by", offsetof(VmLub_CapsuleDesc, f_by)},
    {"Lub.CapsuleDesc", "r", offsetof(VmLub_CapsuleDesc, f_r)},
    {"Lub.SegmentDesc", "version", offsetof(VmLub_SegmentDesc, f_version)},
    {"Lub.SegmentDesc", "density", offsetof(VmLub_SegmentDesc, f_density)},
    {"Lub.SegmentDesc", "friction", offsetof(VmLub_SegmentDesc, f_friction)},
    {"Lub.SegmentDesc", "restitution",
     offsetof(VmLub_SegmentDesc, f_restitution)},
    {"Lub.SegmentDesc", "tag", offsetof(VmLub_SegmentDesc, f_tag)},
    {"Lub.SegmentDesc", "material_name",
     offsetof(VmLub_SegmentDesc, f_material_0name)},
    {"Lub.SegmentDesc", "material_id",
     offsetof(VmLub_SegmentDesc, f_material_0id)},
    {"Lub.SegmentDesc", "sensor", offsetof(VmLub_SegmentDesc, f_sensor)},
    {"Lub.SegmentDesc", "contact", offsetof(VmLub_SegmentDesc, f_contact)},
    {"Lub.SegmentDesc", "hit", offsetof(VmLub_SegmentDesc, f_hit)},
    {"Lub.SegmentDesc", "sensor_events",
     offsetof(VmLub_SegmentDesc, f_sensor_0events)},
    {"Lub.SegmentDesc", "pre_solve", offsetof(VmLub_SegmentDesc, f_pre_0solve)},
    {"Lub.SegmentDesc", "filter", offsetof(VmLub_SegmentDesc, f_filter)},
    {"Lub.SegmentDesc", "ax", offsetof(VmLub_SegmentDesc, f_ax)},
    {"Lub.SegmentDesc", "ay", offsetof(VmLub_SegmentDesc, f_ay)},
    {"Lub.SegmentDesc", "bx", offsetof(VmLub_SegmentDesc, f_bx)},
    {"Lub.SegmentDesc", "by", offsetof(VmLub_SegmentDesc, f_by)},
    {"Lub.PolygonDesc", "version", offsetof(VmLub_PolygonDesc, f_version)},
    {"Lub.PolygonDesc", "density", offsetof(VmLub_PolygonDesc, f_density)},
    {"Lub.PolygonDesc", "friction", offsetof(VmLub_PolygonDesc, f_friction)},
    {"Lub.PolygonDesc", "restitution",
     offsetof(VmLub_PolygonDesc, f_restitution)},
    {"Lub.PolygonDesc", "tag", offsetof(VmLub_PolygonDesc, f_tag)},
    {"Lub.PolygonDesc", "material_name",
     offsetof(VmLub_PolygonDesc, f_material_0name)},
    {"Lub.PolygonDesc", "material_id",
     offsetof(VmLub_PolygonDesc, f_material_0id)},
    {"Lub.PolygonDesc", "sensor", offsetof(VmLub_PolygonDesc, f_sensor)},
    {"Lub.PolygonDesc", "contact", offsetof(VmLub_PolygonDesc, f_contact)},
    {"Lub.PolygonDesc", "hit", offsetof(VmLub_PolygonDesc, f_hit)},
    {"Lub.PolygonDesc", "sensor_events",
     offsetof(VmLub_PolygonDesc, f_sensor_0events)},
    {"Lub.PolygonDesc", "pre_solve", offsetof(VmLub_PolygonDesc, f_pre_0solve)},
    {"Lub.PolygonDesc", "filter", offsetof(VmLub_PolygonDesc, f_filter)},
    {"Lub.PolygonDesc", "points", offsetof(VmLub_PolygonDesc, f_points)},
    {"Lub.PolygonDesc", "radius", offsetof(VmLub_PolygonDesc, f_radius)},
    {"Lub.PolygonDesc", "cx", offsetof(VmLub_PolygonDesc, f_cx)},
    {"Lub.PolygonDesc", "cy", offsetof(VmLub_PolygonDesc, f_cy)},
    {"Lub.PolygonDesc", "angle", offsetof(VmLub_PolygonDesc, f_angle)},
    {"Lub.ChainMaterial", "friction",
     offsetof(VmLub_ChainMaterial, f_friction)},
    {"Lub.ChainMaterial", "restitution",
     offsetof(VmLub_ChainMaterial, f_restitution)},
    {"Lub.ChainMaterial", "material_id",
     offsetof(VmLub_ChainMaterial, f_material_0id)},
    {"Lub.ChainDesc", "version", offsetof(VmLub_ChainDesc, f_version)},
    {"Lub.ChainDesc", "points", offsetof(VmLub_ChainDesc, f_points)},
    {"Lub.ChainDesc", "materials", offsetof(VmLub_ChainDesc, f_materials)},
    {"Lub.ChainDesc", "loop", offsetof(VmLub_ChainDesc, f_loop)},
    {"Lub.ChainDesc", "friction", offsetof(VmLub_ChainDesc, f_friction)},
    {"Lub.ChainDesc", "restitution", offsetof(VmLub_ChainDesc, f_restitution)},
    {"Lub.ChainDesc", "tag", offsetof(VmLub_ChainDesc, f_tag)},
    {"Lub.ChainDesc", "material_name",
     offsetof(VmLub_ChainDesc, f_material_0name)},
    {"Lub.ChainDesc", "material_id", offsetof(VmLub_ChainDesc, f_material_0id)},
    {"Lub.ChainDesc", "sensor_events",
     offsetof(VmLub_ChainDesc, f_sensor_0events)},
    {"Lub.ChainDesc", "filter", offsetof(VmLub_ChainDesc, f_filter)},
    {"Lub.JointSpringDesc", "enabled",
     offsetof(VmLub_JointSpringDesc, f_enabled)},
    {"Lub.JointSpringDesc", "hertz", offsetof(VmLub_JointSpringDesc, f_hertz)},
    {"Lub.JointSpringDesc", "damping_ratio",
     offsetof(VmLub_JointSpringDesc, f_damping_0ratio)},
    {"Lub.JointSpringDesc", "linear_hertz",
     offsetof(VmLub_JointSpringDesc, f_linear_0hertz)},
    {"Lub.JointSpringDesc", "linear_damping_ratio",
     offsetof(VmLub_JointSpringDesc, f_linear_0damping_0ratio)},
    {"Lub.JointSpringDesc", "angular_hertz",
     offsetof(VmLub_JointSpringDesc, f_angular_0hertz)},
    {"Lub.JointSpringDesc", "angular_damping_ratio",
     offsetof(VmLub_JointSpringDesc, f_angular_0damping_0ratio)},
    {"Lub.JointSpringDesc", "max_force",
     offsetof(VmLub_JointSpringDesc, f_max_0force)},
    {"Lub.JointSpringDesc", "max_torque",
     offsetof(VmLub_JointSpringDesc, f_max_0torque)},
    {"Lub.JointLimitDesc", "enabled",
     offsetof(VmLub_JointLimitDesc, f_enabled)},
    {"Lub.JointLimitDesc", "lower", offsetof(VmLub_JointLimitDesc, f_lower)},
    {"Lub.JointLimitDesc", "upper", offsetof(VmLub_JointLimitDesc, f_upper)},
    {"Lub.JointLimitDesc", "min_length",
     offsetof(VmLub_JointLimitDesc, f_min_0length)},
    {"Lub.JointLimitDesc", "max_length",
     offsetof(VmLub_JointLimitDesc, f_max_0length)},
    {"Lub.JointMotorDesc", "enabled",
     offsetof(VmLub_JointMotorDesc, f_enabled)},
    {"Lub.JointMotorDesc", "speed", offsetof(VmLub_JointMotorDesc, f_speed)},
    {"Lub.JointMotorDesc", "max_force",
     offsetof(VmLub_JointMotorDesc, f_max_0force)},
    {"Lub.JointMotorDesc", "max_torque",
     offsetof(VmLub_JointMotorDesc, f_max_0torque)},
    {"Lub.JointMotorDesc", "linear_velocity",
     offsetof(VmLub_JointMotorDesc, f_linear_0velocity)},
    {"Lub.JointMotorDesc", "angular_velocity",
     offsetof(VmLub_JointMotorDesc, f_angular_0velocity)},
    {"Lub.JointTargetDesc", "translation",
     offsetof(VmLub_JointTargetDesc, f_translation)},
    {"Lub.JointTargetDesc", "angle", offsetof(VmLub_JointTargetDesc, f_angle)},
    {"Lub.JointDesc", "version", offsetof(VmLub_JointDesc, f_version)},
    {"Lub.JointDesc", "type", offsetof(VmLub_JointDesc, f_type)},
    {"Lub.JointDesc", "body_a", offsetof(VmLub_JointDesc, f_body_0a)},
    {"Lub.JointDesc", "body_b", offsetof(VmLub_JointDesc, f_body_0b)},
    {"Lub.JointDesc", "anchor_a", offsetof(VmLub_JointDesc, f_anchor_0a)},
    {"Lub.JointDesc", "anchor_b", offsetof(VmLub_JointDesc, f_anchor_0b)},
    {"Lub.JointDesc", "local_anchor_a",
     offsetof(VmLub_JointDesc, f_local_0anchor_0a)},
    {"Lub.JointDesc", "local_anchor_b",
     offsetof(VmLub_JointDesc, f_local_0anchor_0b)},
    {"Lub.JointDesc", "local_axis_a",
     offsetof(VmLub_JointDesc, f_local_0axis_0a)},
    {"Lub.JointDesc", "reference_angle",
     offsetof(VmLub_JointDesc, f_reference_0angle)},
    {"Lub.JointDesc", "collide_connected",
     offsetof(VmLub_JointDesc, f_collide_0connected)},
    {"Lub.JointDesc", "length", offsetof(VmLub_JointDesc, f_length)},
    {"Lub.JointDesc", "min_length", offsetof(VmLub_JointDesc, f_min_0length)},
    {"Lub.JointDesc", "max_length", offsetof(VmLub_JointDesc, f_max_0length)},
    {"Lub.JointDesc", "lower", offsetof(VmLub_JointDesc, f_lower)},
    {"Lub.JointDesc", "upper", offsetof(VmLub_JointDesc, f_upper)},
    {"Lub.JointDesc", "target_angle",
     offsetof(VmLub_JointDesc, f_target_0angle)},
    {"Lub.JointDesc", "target_translation",
     offsetof(VmLub_JointDesc, f_target_0translation)},
    {"Lub.JointDesc", "hertz", offsetof(VmLub_JointDesc, f_hertz)},
    {"Lub.JointDesc", "damping_ratio",
     offsetof(VmLub_JointDesc, f_damping_0ratio)},
    {"Lub.JointDesc", "max_force", offsetof(VmLub_JointDesc, f_max_0force)},
    {"Lub.JointDesc", "max_torque", offsetof(VmLub_JointDesc, f_max_0torque)},
    {"Lub.JointDesc", "motor_speed", offsetof(VmLub_JointDesc, f_motor_0speed)},
    {"Lub.JointDesc", "spring", offsetof(VmLub_JointDesc, f_spring)},
    {"Lub.JointDesc", "limit", offsetof(VmLub_JointDesc, f_limit)},
    {"Lub.JointDesc", "motor", offsetof(VmLub_JointDesc, f_motor)},
    {"Lub.CommandOpts", "wake", offsetof(VmLub_CommandOpts, f_wake)},
    {"Lub.CommandOpts", "point", offsetof(VmLub_CommandOpts, f_point)},
    {"Lub.CommandOpts", "time_step", offsetof(VmLub_CommandOpts, f_time_0step)},
    {"Lub.VelocityDesc", "vx", offsetof(VmLub_VelocityDesc, f_vx)},
    {"Lub.VelocityDesc", "vy", offsetof(VmLub_VelocityDesc, f_vy)},
    {"Lub.VelocityDesc", "w", offsetof(VmLub_VelocityDesc, f_w)},
    {"Lub.PoseDesc", "x", offsetof(VmLub_PoseDesc, f_x)},
    {"Lub.PoseDesc", "y", offsetof(VmLub_PoseDesc, f_y)},
    {"Lub.PoseDesc", "angle", offsetof(VmLub_PoseDesc, f_angle)},
    {"Lub.MassDataDesc", "mass", offsetof(VmLub_MassDataDesc, f_mass)},
    {"Lub.MassDataDesc", "inertia", offsetof(VmLub_MassDataDesc, f_inertia)},
    {"Lub.MassDataDesc", "local_center",
     offsetof(VmLub_MassDataDesc, f_local_0center)},
    {"Lub.MaterialDesc", "density", offsetof(VmLub_MaterialDesc, f_density)},
    {"Lub.MaterialDesc", "friction", offsetof(VmLub_MaterialDesc, f_friction)},
    {"Lub.MaterialDesc", "restitution",
     offsetof(VmLub_MaterialDesc, f_restitution)},
    {"Lub.MaterialDesc", "material_name",
     offsetof(VmLub_MaterialDesc, f_material_0name)},
    {"Lub.MaterialDesc", "material_id",
     offsetof(VmLub_MaterialDesc, f_material_0id)},
    {"Lub.ShapeEventsDesc", "sensor_events",
     offsetof(VmLub_ShapeEventsDesc, f_sensor_0events)},
    {"Lub.ShapeEventsDesc", "contact",
     offsetof(VmLub_ShapeEventsDesc, f_contact)},
    {"Lub.ShapeEventsDesc", "pre_solve",
     offsetof(VmLub_ShapeEventsDesc, f_pre_0solve)},
    {"Lub.ShapeEventsDesc", "hit", offsetof(VmLub_ShapeEventsDesc, f_hit)},
    {"Lub.RaycastDesc", "x", offsetof(VmLub_RaycastDesc, f_x)},
    {"Lub.RaycastDesc", "y", offsetof(VmLub_RaycastDesc, f_y)},
    {"Lub.RaycastDesc", "dx", offsetof(VmLub_RaycastDesc, f_dx)},
    {"Lub.RaycastDesc", "dy", offsetof(VmLub_RaycastDesc, f_dy)},
    {"Lub.RaycastDesc", "max_fraction",
     offsetof(VmLub_RaycastDesc, f_max_0fraction)},
    {"Lub.RaycastDesc", "filter", offsetof(VmLub_RaycastDesc, f_filter)},
    {"Lub.AabbDesc", "min_x", offsetof(VmLub_AabbDesc, f_min_0x)},
    {"Lub.AabbDesc", "min_y", offsetof(VmLub_AabbDesc, f_min_0y)},
    {"Lub.AabbDesc", "max_x", offsetof(VmLub_AabbDesc, f_max_0x)},
    {"Lub.AabbDesc", "max_y", offsetof(VmLub_AabbDesc, f_max_0y)},
    {"Lub.AabbDesc", "filter", offsetof(VmLub_AabbDesc, f_filter)},
    {"Lub.ShapeCastDesc", "kind", offsetof(VmLub_ShapeCastDesc, f_kind)},
    {"Lub.ShapeCastDesc", "x", offsetof(VmLub_ShapeCastDesc, f_x)},
    {"Lub.ShapeCastDesc", "y", offsetof(VmLub_ShapeCastDesc, f_y)},
    {"Lub.ShapeCastDesc", "angle", offsetof(VmLub_ShapeCastDesc, f_angle)},
    {"Lub.ShapeCastDesc", "radius", offsetof(VmLub_ShapeCastDesc, f_radius)},
    {"Lub.ShapeCastDesc", "cx", offsetof(VmLub_ShapeCastDesc, f_cx)},
    {"Lub.ShapeCastDesc", "cy", offsetof(VmLub_ShapeCastDesc, f_cy)},
    {"Lub.ShapeCastDesc", "ax", offsetof(VmLub_ShapeCastDesc, f_ax)},
    {"Lub.ShapeCastDesc", "ay", offsetof(VmLub_ShapeCastDesc, f_ay)},
    {"Lub.ShapeCastDesc", "bx", offsetof(VmLub_ShapeCastDesc, f_bx)},
    {"Lub.ShapeCastDesc", "by", offsetof(VmLub_ShapeCastDesc, f_by)},
    {"Lub.ShapeCastDesc", "hx", offsetof(VmLub_ShapeCastDesc, f_hx)},
    {"Lub.ShapeCastDesc", "hy", offsetof(VmLub_ShapeCastDesc, f_hy)},
    {"Lub.ShapeCastDesc", "points", offsetof(VmLub_ShapeCastDesc, f_points)},
    {"Lub.ShapeCastDesc", "dx", offsetof(VmLub_ShapeCastDesc, f_dx)},
    {"Lub.ShapeCastDesc", "dy", offsetof(VmLub_ShapeCastDesc, f_dy)},
    {"Lub.ShapeCastDesc", "max_fraction",
     offsetof(VmLub_ShapeCastDesc, f_max_0fraction)},
    {"Lub.ShapeCastDesc", "filter", offsetof(VmLub_ShapeCastDesc, f_filter)},
    {"Lub.MoverDesc", "ax", offsetof(VmLub_MoverDesc, f_ax)},
    {"Lub.MoverDesc", "ay", offsetof(VmLub_MoverDesc, f_ay)},
    {"Lub.MoverDesc", "bx", offsetof(VmLub_MoverDesc, f_bx)},
    {"Lub.MoverDesc", "by", offsetof(VmLub_MoverDesc, f_by)},
    {"Lub.MoverDesc", "r", offsetof(VmLub_MoverDesc, f_r)},
    {"Lub.MoverDesc", "dx", offsetof(VmLub_MoverDesc, f_dx)},
    {"Lub.MoverDesc", "dy", offsetof(VmLub_MoverDesc, f_dy)},
    {"Lub.MoverDesc", "max_fraction",
     offsetof(VmLub_MoverDesc, f_max_0fraction)},
    {"Lub.MoverDesc", "filter", offsetof(VmLub_MoverDesc, f_filter)},
    {"Lub.ExplosionDesc", "x", offsetof(VmLub_ExplosionDesc, f_x)},
    {"Lub.ExplosionDesc", "y", offsetof(VmLub_ExplosionDesc, f_y)},
    {"Lub.ExplosionDesc", "radius", offsetof(VmLub_ExplosionDesc, f_radius)},
    {"Lub.ExplosionDesc", "falloff", offsetof(VmLub_ExplosionDesc, f_falloff)},
    {"Lub.ExplosionDesc", "impulse_per_length",
     offsetof(VmLub_ExplosionDesc, f_impulse_0per_0length)},
    {"Lub.ExplosionDesc", "filter", offsetof(VmLub_ExplosionDesc, f_filter)},
    {"Lub.DebugOpts", "shapes", offsetof(VmLub_DebugOpts, f_shapes)},
    {"Lub.DebugOpts", "joints", offsetof(VmLub_DebugOpts, f_joints)},
    {"Lub.DebugOpts", "joint_extras",
     offsetof(VmLub_DebugOpts, f_joint_0extras)},
    {"Lub.DebugOpts", "bounds", offsetof(VmLub_DebugOpts, f_bounds)},
    {"Lub.DebugOpts", "mass", offsetof(VmLub_DebugOpts, f_mass)},
    {"Lub.DebugOpts", "body_names", offsetof(VmLub_DebugOpts, f_body_0names)},
    {"Lub.DebugOpts", "contacts", offsetof(VmLub_DebugOpts, f_contacts)},
    {"Lub.DebugOpts", "graph_colors",
     offsetof(VmLub_DebugOpts, f_graph_0colors)},
    {"Lub.DebugOpts", "contact_normals",
     offsetof(VmLub_DebugOpts, f_contact_0normals)},
    {"Lub.DebugOpts", "contact_forces",
     offsetof(VmLub_DebugOpts, f_contact_0forces)},
    {"Lub.DebugOpts", "contact_features",
     offsetof(VmLub_DebugOpts, f_contact_0features)},
    {"Lub.DebugOpts", "friction_forces",
     offsetof(VmLub_DebugOpts, f_friction_0forces)},
    {"Lub.DebugOpts", "islands", offsetof(VmLub_DebugOpts, f_islands)},
    {"Lub.DebugOpts", "drawing_bounds",
     offsetof(VmLub_DebugOpts, f_drawing_0bounds)},
    {"Lub.DebugData", "segments", offsetof(VmLub_DebugData, f_segments)},
    {"Lub.DebugData", "circles", offsetof(VmLub_DebugData, f_circles)},
    {"Lub.DebugData", "capsules", offsetof(VmLub_DebugData, f_capsules)},
    {"Lub.DebugData", "polygons", offsetof(VmLub_DebugData, f_polygons)},
    {"Lub.DebugData", "points", offsetof(VmLub_DebugData, f_points)},
    {"Lub.Pose", "x", offsetof(VmLub_Pose, f_x)},
    {"Lub.Pose", "y", offsetof(VmLub_Pose, f_y)},
    {"Lub.Pose", "angle", offsetof(VmLub_Pose, f_angle)},
    {"Lub.Pose", "vx", offsetof(VmLub_Pose, f_vx)},
    {"Lub.Pose", "vy", offsetof(VmLub_Pose, f_vy)},
    {"Lub.Pose", "w", offsetof(VmLub_Pose, f_w)},
    {"Lub.Pose", "awake", offsetof(VmLub_Pose, f_awake)},
    {"Lub.Pose", "enabled", offsetof(VmLub_Pose, f_enabled)},
    {"Lub.Pose", "sleep", offsetof(VmLub_Pose, f_sleep)},
    {"Lub.Pose", "sleep_threshold", offsetof(VmLub_Pose, f_sleep_0threshold)},
    {"Lub.Velocity", "x", offsetof(VmLub_Velocity, f_x)},
    {"Lub.Velocity", "y", offsetof(VmLub_Velocity, f_y)},
    {"Lub.Velocity", "w", offsetof(VmLub_Velocity, f_w)},
    {"Lub.MassData", "mass", offsetof(VmLub_MassData, f_mass)},
    {"Lub.MassData", "inertia", offsetof(VmLub_MassData, f_inertia)},
    {"Lub.MassData", "center", offsetof(VmLub_MassData, f_center)},
    {"Lub.MassData", "local_center", offsetof(VmLub_MassData, f_local_0center)},
    {"Lub.Aabb", "min_x", offsetof(VmLub_Aabb, f_min_0x)},
    {"Lub.Aabb", "min_y", offsetof(VmLub_Aabb, f_min_0y)},
    {"Lub.Aabb", "max_x", offsetof(VmLub_Aabb, f_max_0x)},
    {"Lub.Aabb", "max_y", offsetof(VmLub_Aabb, f_max_0y)},
    {"Lub.FilterInfo", "category_bits",
     offsetof(VmLub_FilterInfo, f_category_0bits)},
    {"Lub.FilterInfo", "mask_bits", offsetof(VmLub_FilterInfo, f_mask_0bits)},
    {"Lub.FilterInfo", "group", offsetof(VmLub_FilterInfo, f_group)},
    {"Lub.ShapeInfo", "body", offsetof(VmLub_ShapeInfo, f_body)},
    {"Lub.ShapeInfo", "shape", offsetof(VmLub_ShapeInfo, f_shape)},
    {"Lub.ShapeInfo", "tag", offsetof(VmLub_ShapeInfo, f_tag)},
    {"Lub.ShapeInfo", "chain", offsetof(VmLub_ShapeInfo, f_chain)},
    {"Lub.ShapeInfo", "segment", offsetof(VmLub_ShapeInfo, f_segment)},
    {"Lub.ShapeInfo", "material_name",
     offsetof(VmLub_ShapeInfo, f_material_0name)},
    {"Lub.ShapeInfo", "material_id", offsetof(VmLub_ShapeInfo, f_material_0id)},
    {"Lub.ShapeInfo", "kind", offsetof(VmLub_ShapeInfo, f_kind)},
    {"Lub.ShapeInfo", "category_bits",
     offsetof(VmLub_ShapeInfo, f_category_0bits)},
    {"Lub.ShapeInfo", "mask_bits", offsetof(VmLub_ShapeInfo, f_mask_0bits)},
    {"Lub.ShapeInfo", "group", offsetof(VmLub_ShapeInfo, f_group)},
    {"Lub.ShapeInfo", "valid", offsetof(VmLub_ShapeInfo, f_valid)},
    {"Lub.ShapeInfo", "density", offsetof(VmLub_ShapeInfo, f_density)},
    {"Lub.ShapeInfo", "friction", offsetof(VmLub_ShapeInfo, f_friction)},
    {"Lub.ShapeInfo", "restitution", offsetof(VmLub_ShapeInfo, f_restitution)},
    {"Lub.ShapeInfo", "sensor", offsetof(VmLub_ShapeInfo, f_sensor)},
    {"Lub.ShapeInfo", "sensor_events",
     offsetof(VmLub_ShapeInfo, f_sensor_0events)},
    {"Lub.ShapeInfo", "contact", offsetof(VmLub_ShapeInfo, f_contact)},
    {"Lub.ShapeInfo", "pre_solve", offsetof(VmLub_ShapeInfo, f_pre_0solve)},
    {"Lub.ShapeInfo", "hit", offsetof(VmLub_ShapeInfo, f_hit)},
    {"Lub.ShapeInfo", "filter", offsetof(VmLub_ShapeInfo, f_filter)},
    {"Lub.ShapeInfo", "aabb", offsetof(VmLub_ShapeInfo, f_aabb)},
    {"Lub.WorldCallbackInfo", "filter",
     offsetof(VmLub_WorldCallbackInfo, f_filter)},
    {"Lub.WorldCallbackInfo", "pre_solve",
     offsetof(VmLub_WorldCallbackInfo, f_pre_0solve)},
    {"Lub.WorldCallbackInfo", "friction",
     offsetof(VmLub_WorldCallbackInfo, f_friction)},
    {"Lub.WorldCallbackInfo", "restitution",
     offsetof(VmLub_WorldCallbackInfo, f_restitution)},
    {"Lub.WorldInfo", "key", offsetof(VmLub_WorldInfo, f_key)},
    {"Lub.WorldInfo", "valid", offsetof(VmLub_WorldInfo, f_valid)},
    {"Lub.WorldInfo", "version", offsetof(VmLub_WorldInfo, f_version)},
    {"Lub.WorldInfo", "generation", offsetof(VmLub_WorldInfo, f_generation)},
    {"Lub.WorldInfo", "begun", offsetof(VmLub_WorldInfo, f_begun)},
    {"Lub.WorldInfo", "prune", offsetof(VmLub_WorldInfo, f_prune)},
    {"Lub.WorldInfo", "fixed_dt", offsetof(VmLub_WorldInfo, f_fixed_0dt)},
    {"Lub.WorldInfo", "substeps", offsetof(VmLub_WorldInfo, f_substeps)},
    {"Lub.WorldInfo", "max_steps", offsetof(VmLub_WorldInfo, f_max_0steps)},
    {"Lub.WorldInfo", "accumulator", offsetof(VmLub_WorldInfo, f_accumulator)},
    {"Lub.WorldInfo", "pending_commands",
     offsetof(VmLub_WorldInfo, f_pending_0commands)},
    {"Lub.WorldInfo", "callbacks", offsetof(VmLub_WorldInfo, f_callbacks)},
    {"Lub.WorldInfo", "gravity", offsetof(VmLub_WorldInfo, f_gravity)},
    {"Lub.WorldInfo", "sleep", offsetof(VmLub_WorldInfo, f_sleep)},
    {"Lub.WorldInfo", "continuous", offsetof(VmLub_WorldInfo, f_continuous)},
    {"Lub.WorldInfo", "warm_starting",
     offsetof(VmLub_WorldInfo, f_warm_0starting)},
    {"Lub.WorldInfo", "restitution_threshold",
     offsetof(VmLub_WorldInfo, f_restitution_0threshold)},
    {"Lub.WorldInfo", "hit_event_threshold",
     offsetof(VmLub_WorldInfo, f_hit_0event_0threshold)},
    {"Lub.WorldInfo", "maximum_linear_speed",
     offsetof(VmLub_WorldInfo, f_maximum_0linear_0speed)},
    {"Lub.WorldInfo", "awake_body_count",
     offsetof(VmLub_WorldInfo, f_awake_0body_0count)},
    {"Lub.StepInfo", "steps", offsetof(VmLub_StepInfo, f_steps)},
    {"Lub.StepInfo", "commands", offsetof(VmLub_StepInfo, f_commands)},
    {"Lub.StepInfo", "alpha", offsetof(VmLub_StepInfo, f_alpha)},
    {"Lub.StepInfo", "dropped", offsetof(VmLub_StepInfo, f_dropped)},
    {"Lub.StepInfo", "contact_begins",
     offsetof(VmLub_StepInfo, f_contact_0begins)},
    {"Lub.StepInfo", "contact_ends", offsetof(VmLub_StepInfo, f_contact_0ends)},
    {"Lub.StepInfo", "contact_hits", offsetof(VmLub_StepInfo, f_contact_0hits)},
    {"Lub.StepInfo", "sensor_begins",
     offsetof(VmLub_StepInfo, f_sensor_0begins)},
    {"Lub.StepInfo", "sensor_ends", offsetof(VmLub_StepInfo, f_sensor_0ends)},
    {"Lub.StepInfo", "body_moves", offsetof(VmLub_StepInfo, f_body_0moves)},
    {"Lub.StepInfo", "body_events", offsetof(VmLub_StepInfo, f_body_0events)},
    {"Lub.JointView", "joint", offsetof(VmLub_JointView, f_joint)},
    {"Lub.JointView", "type", offsetof(VmLub_JointView, f_type)},
    {"Lub.JointView", "a", offsetof(VmLub_JointView, f_a)},
    {"Lub.JointView", "b", offsetof(VmLub_JointView, f_b)},
    {"Lub.JointView", "valid", offsetof(VmLub_JointView, f_valid)},
    {"Lub.JointInfo", "joint", offsetof(VmLub_JointInfo, f_joint)},
    {"Lub.JointInfo", "type", offsetof(VmLub_JointInfo, f_type)},
    {"Lub.JointInfo", "a", offsetof(VmLub_JointInfo, f_a)},
    {"Lub.JointInfo", "b", offsetof(VmLub_JointInfo, f_b)},
    {"Lub.JointInfo", "valid", offsetof(VmLub_JointInfo, f_valid)},
    {"Lub.JointInfo", "collide_connected",
     offsetof(VmLub_JointInfo, f_collide_0connected)},
    {"Lub.JointInfo", "force", offsetof(VmLub_JointInfo, f_force)},
    {"Lub.JointInfo", "torque", offsetof(VmLub_JointInfo, f_torque)},
    {"Lub.JointInfo", "linear_separation",
     offsetof(VmLub_JointInfo, f_linear_0separation)},
    {"Lub.JointInfo", "angular_separation",
     offsetof(VmLub_JointInfo, f_angular_0separation)},
    {"Lub.JointInfo", "local_anchor_a",
     offsetof(VmLub_JointInfo, f_local_0anchor_0a)},
    {"Lub.JointInfo", "local_anchor_b",
     offsetof(VmLub_JointInfo, f_local_0anchor_0b)},
    {"Lub.JointInfo", "local_axis_a",
     offsetof(VmLub_JointInfo, f_local_0axis_0a)},
    {"Lub.JointInfo", "reference_angle",
     offsetof(VmLub_JointInfo, f_reference_0angle)},
    {"Lub.ContactData", "a", offsetof(VmLub_ContactData, f_a)},
    {"Lub.ContactData", "b", offsetof(VmLub_ContactData, f_b)},
    {"Lub.ContactData", "nx", offsetof(VmLub_ContactData, f_nx)},
    {"Lub.ContactData", "ny", offsetof(VmLub_ContactData, f_ny)},
    {"Lub.ContactData", "point_count",
     offsetof(VmLub_ContactData, f_point_0count)},
    {"Lub.ContactData", "x", offsetof(VmLub_ContactData, f_x)},
    {"Lub.ContactData", "y", offsetof(VmLub_ContactData, f_y)},
    {"Lub.ContactData", "separation",
     offsetof(VmLub_ContactData, f_separation)},
    {"Lub.ContactEvent", "a", offsetof(VmLub_ContactEvent, f_a)},
    {"Lub.ContactEvent", "b", offsetof(VmLub_ContactEvent, f_b)},
    {"Lub.ContactEvent", "nx", offsetof(VmLub_ContactEvent, f_nx)},
    {"Lub.ContactEvent", "ny", offsetof(VmLub_ContactEvent, f_ny)},
    {"Lub.ContactEvent", "point_count",
     offsetof(VmLub_ContactEvent, f_point_0count)},
    {"Lub.ContactEvent", "x", offsetof(VmLub_ContactEvent, f_x)},
    {"Lub.ContactEvent", "y", offsetof(VmLub_ContactEvent, f_y)},
    {"Lub.ContactEvent", "approach_speed",
     offsetof(VmLub_ContactEvent, f_approach_0speed)},
    {"Lub.SensorEvent", "sensor", offsetof(VmLub_SensorEvent, f_sensor)},
    {"Lub.SensorEvent", "visitor", offsetof(VmLub_SensorEvent, f_visitor)},
    {"Lub.BodyEvent", "body", offsetof(VmLub_BodyEvent, f_body)},
    {"Lub.BodyEvent", "valid", offsetof(VmLub_BodyEvent, f_valid)},
    {"Lub.BodyEvent", "x", offsetof(VmLub_BodyEvent, f_x)},
    {"Lub.BodyEvent", "y", offsetof(VmLub_BodyEvent, f_y)},
    {"Lub.BodyEvent", "angle", offsetof(VmLub_BodyEvent, f_angle)},
    {"Lub.BodyEvent", "fell_asleep", offsetof(VmLub_BodyEvent, f_fell_0asleep)},
    {"Lub.RayHit", "body", offsetof(VmLub_RayHit, f_body)},
    {"Lub.RayHit", "shape", offsetof(VmLub_RayHit, f_shape)},
    {"Lub.RayHit", "tag", offsetof(VmLub_RayHit, f_tag)},
    {"Lub.RayHit", "chain", offsetof(VmLub_RayHit, f_chain)},
    {"Lub.RayHit", "segment", offsetof(VmLub_RayHit, f_segment)},
    {"Lub.RayHit", "material_name", offsetof(VmLub_RayHit, f_material_0name)},
    {"Lub.RayHit", "material_id", offsetof(VmLub_RayHit, f_material_0id)},
    {"Lub.RayHit", "kind", offsetof(VmLub_RayHit, f_kind)},
    {"Lub.RayHit", "category_bits", offsetof(VmLub_RayHit, f_category_0bits)},
    {"Lub.RayHit", "mask_bits", offsetof(VmLub_RayHit, f_mask_0bits)},
    {"Lub.RayHit", "group", offsetof(VmLub_RayHit, f_group)},
    {"Lub.RayHit", "valid", offsetof(VmLub_RayHit, f_valid)},
    {"Lub.RayHit", "x", offsetof(VmLub_RayHit, f_x)},
    {"Lub.RayHit", "y", offsetof(VmLub_RayHit, f_y)},
    {"Lub.RayHit", "nx", offsetof(VmLub_RayHit, f_nx)},
    {"Lub.RayHit", "ny", offsetof(VmLub_RayHit, f_ny)},
    {"Lub.RayHit", "fraction", offsetof(VmLub_RayHit, f_fraction)},
    {"Lub.RayHit", "node_visits", offsetof(VmLub_RayHit, f_node_0visits)},
    {"Lub.RayHit", "leaf_visits", offsetof(VmLub_RayHit, f_leaf_0visits)},
    {"Lub.ShapeRayHit", "x", offsetof(VmLub_ShapeRayHit, f_x)},
    {"Lub.ShapeRayHit", "y", offsetof(VmLub_ShapeRayHit, f_y)},
    {"Lub.ShapeRayHit", "nx", offsetof(VmLub_ShapeRayHit, f_nx)},
    {"Lub.ShapeRayHit", "ny", offsetof(VmLub_ShapeRayHit, f_ny)},
    {"Lub.ShapeRayHit", "fraction", offsetof(VmLub_ShapeRayHit, f_fraction)},
    {"Lub.ShapeRayHit", "iterations",
     offsetof(VmLub_ShapeRayHit, f_iterations)},
    {"Lub.MoverCast", "fraction", offsetof(VmLub_MoverCast, f_fraction)},
    {"Lub.MoverCast", "dx", offsetof(VmLub_MoverCast, f_dx)},
    {"Lub.MoverCast", "dy", offsetof(VmLub_MoverCast, f_dy)},
    {"Lub.MoverPlane", "body", offsetof(VmLub_MoverPlane, f_body)},
    {"Lub.MoverPlane", "shape", offsetof(VmLub_MoverPlane, f_shape)},
    {"Lub.MoverPlane", "tag", offsetof(VmLub_MoverPlane, f_tag)},
    {"Lub.MoverPlane", "chain", offsetof(VmLub_MoverPlane, f_chain)},
    {"Lub.MoverPlane", "segment", offsetof(VmLub_MoverPlane, f_segment)},
    {"Lub.MoverPlane", "material_name",
     offsetof(VmLub_MoverPlane, f_material_0name)},
    {"Lub.MoverPlane", "material_id",
     offsetof(VmLub_MoverPlane, f_material_0id)},
    {"Lub.MoverPlane", "kind", offsetof(VmLub_MoverPlane, f_kind)},
    {"Lub.MoverPlane", "category_bits",
     offsetof(VmLub_MoverPlane, f_category_0bits)},
    {"Lub.MoverPlane", "mask_bits", offsetof(VmLub_MoverPlane, f_mask_0bits)},
    {"Lub.MoverPlane", "group", offsetof(VmLub_MoverPlane, f_group)},
    {"Lub.MoverPlane", "valid", offsetof(VmLub_MoverPlane, f_valid)},
    {"Lub.MoverPlane", "hit", offsetof(VmLub_MoverPlane, f_hit)},
    {"Lub.MoverPlane", "x", offsetof(VmLub_MoverPlane, f_x)},
    {"Lub.MoverPlane", "y", offsetof(VmLub_MoverPlane, f_y)},
    {"Lub.MoverPlane", "nx", offsetof(VmLub_MoverPlane, f_nx)},
    {"Lub.MoverPlane", "ny", offsetof(VmLub_MoverPlane, f_ny)},
    {"Lub.MoverPlane", "offset", offsetof(VmLub_MoverPlane, f_offset)},
    {"Lub.Profile", "step", offsetof(VmLub_Profile, f_step)},
    {"Lub.Profile", "pairs", offsetof(VmLub_Profile, f_pairs)},
    {"Lub.Profile", "collide", offsetof(VmLub_Profile, f_collide)},
    {"Lub.Profile", "solve", offsetof(VmLub_Profile, f_solve)},
    {"Lub.Profile", "solver_setup", offsetof(VmLub_Profile, f_solver_0setup)},
    {"Lub.Profile", "constraints", offsetof(VmLub_Profile, f_constraints)},
    {"Lub.Profile", "prepare_constraints",
     offsetof(VmLub_Profile, f_prepare_0constraints)},
    {"Lub.Profile", "integrate_velocities",
     offsetof(VmLub_Profile, f_integrate_0velocities)},
    {"Lub.Profile", "warm_start", offsetof(VmLub_Profile, f_warm_0start)},
    {"Lub.Profile", "solve_impulses",
     offsetof(VmLub_Profile, f_solve_0impulses)},
    {"Lub.Profile", "integrate_positions",
     offsetof(VmLub_Profile, f_integrate_0positions)},
    {"Lub.Profile", "relax_impulses",
     offsetof(VmLub_Profile, f_relax_0impulses)},
    {"Lub.Profile", "restitution", offsetof(VmLub_Profile, f_restitution)},
    {"Lub.Profile", "store_impulses",
     offsetof(VmLub_Profile, f_store_0impulses)},
    {"Lub.Profile", "split_islands", offsetof(VmLub_Profile, f_split_0islands)},
    {"Lub.Profile", "transforms", offsetof(VmLub_Profile, f_transforms)},
    {"Lub.Profile", "sensor_hits", offsetof(VmLub_Profile, f_sensor_0hits)},
    {"Lub.Profile", "joint_events", offsetof(VmLub_Profile, f_joint_0events)},
    {"Lub.Profile", "hit_events", offsetof(VmLub_Profile, f_hit_0events)},
    {"Lub.Profile", "refit", offsetof(VmLub_Profile, f_refit)},
    {"Lub.Profile", "bullets", offsetof(VmLub_Profile, f_bullets)},
    {"Lub.Profile", "sleep_islands", offsetof(VmLub_Profile, f_sleep_0islands)},
    {"Lub.Profile", "sensors", offsetof(VmLub_Profile, f_sensors)},
    {"Lub.Counters", "body_count", offsetof(VmLub_Counters, f_body_0count)},
    {"Lub.Counters", "shape_count", offsetof(VmLub_Counters, f_shape_0count)},
    {"Lub.Counters", "contact_count",
     offsetof(VmLub_Counters, f_contact_0count)},
    {"Lub.Counters", "joint_count", offsetof(VmLub_Counters, f_joint_0count)},
    {"Lub.Counters", "island_count", offsetof(VmLub_Counters, f_island_0count)},
    {"Lub.Counters", "stack_used", offsetof(VmLub_Counters, f_stack_0used)},
    {"Lub.Counters", "static_tree_height",
     offsetof(VmLub_Counters, f_static_0tree_0height)},
    {"Lub.Counters", "tree_height", offsetof(VmLub_Counters, f_tree_0height)},
    {"Lub.Counters", "byte_count", offsetof(VmLub_Counters, f_byte_0count)},
    {"Lub.Counters", "task_count", offsetof(VmLub_Counters, f_task_0count)},
    {"Lub.Counters", "color_counts", offsetof(VmLub_Counters, f_color_0counts)},
    {"Lub.InitialState3d", "x", offsetof(VmLub_InitialState3d, f_x)},
    {"Lub.InitialState3d", "y", offsetof(VmLub_InitialState3d, f_y)},
    {"Lub.InitialState3d", "z", offsetof(VmLub_InitialState3d, f_z)},
    {"Lub.InitialState3d", "quat", offsetof(VmLub_InitialState3d, f_quat)},
    {"Lub.InitialState3d", "euler", offsetof(VmLub_InitialState3d, f_euler)},
    {"Lub.InitialState3d", "vx", offsetof(VmLub_InitialState3d, f_vx)},
    {"Lub.InitialState3d", "vy", offsetof(VmLub_InitialState3d, f_vy)},
    {"Lub.InitialState3d", "vz", offsetof(VmLub_InitialState3d, f_vz)},
    {"Lub.InitialState3d", "wx", offsetof(VmLub_InitialState3d, f_wx)},
    {"Lub.InitialState3d", "wy", offsetof(VmLub_InitialState3d, f_wy)},
    {"Lub.InitialState3d", "wz", offsetof(VmLub_InitialState3d, f_wz)},
    {"Lub.InitialState3d", "awake", offsetof(VmLub_InitialState3d, f_awake)},
    {"Lub.ShapeView3d", "body", offsetof(VmLub_ShapeView3d, f_body)},
    {"Lub.ShapeView3d", "shape", offsetof(VmLub_ShapeView3d, f_shape)},
    {"Lub.ShapeView3d", "tag", offsetof(VmLub_ShapeView3d, f_tag)},
    {"Lub.ShapeView3d", "material_name",
     offsetof(VmLub_ShapeView3d, f_material_0name)},
    {"Lub.ShapeView3d", "material_id",
     offsetof(VmLub_ShapeView3d, f_material_0id)},
    {"Lub.ShapeView3d", "kind", offsetof(VmLub_ShapeView3d, f_kind)},
    {"Lub.ShapeView3d", "category_bits",
     offsetof(VmLub_ShapeView3d, f_category_0bits)},
    {"Lub.ShapeView3d", "mask_bits", offsetof(VmLub_ShapeView3d, f_mask_0bits)},
    {"Lub.ShapeView3d", "group", offsetof(VmLub_ShapeView3d, f_group)},
    {"Lub.ShapeView3d", "valid", offsetof(VmLub_ShapeView3d, f_valid)},
    {"Lub.PreSolveContact3d", "a", offsetof(VmLub_PreSolveContact3d, f_a)},
    {"Lub.PreSolveContact3d", "b", offsetof(VmLub_PreSolveContact3d, f_b)},
    {"Lub.PreSolveContact3d", "x", offsetof(VmLub_PreSolveContact3d, f_x)},
    {"Lub.PreSolveContact3d", "y", offsetof(VmLub_PreSolveContact3d, f_y)},
    {"Lub.PreSolveContact3d", "z", offsetof(VmLub_PreSolveContact3d, f_z)},
    {"Lub.PreSolveContact3d", "nx", offsetof(VmLub_PreSolveContact3d, f_nx)},
    {"Lub.PreSolveContact3d", "ny", offsetof(VmLub_PreSolveContact3d, f_ny)},
    {"Lub.PreSolveContact3d", "nz", offsetof(VmLub_PreSolveContact3d, f_nz)},
    {"Lub.WorldCallbacks3d", "filter",
     offsetof(VmLub_WorldCallbacks3d, f_filter)},
    {"Lub.WorldCallbacks3d", "pre_solve",
     offsetof(VmLub_WorldCallbacks3d, f_pre_0solve)},
    {"Lub.WorldCallbacks3d", "friction",
     offsetof(VmLub_WorldCallbacks3d, f_friction)},
    {"Lub.WorldCallbacks3d", "restitution",
     offsetof(VmLub_WorldCallbacks3d, f_restitution)},
    {"Lub.WorldOpts3d", "version", offsetof(VmLub_WorldOpts3d, f_version)},
    {"Lub.WorldOpts3d", "gravity", offsetof(VmLub_WorldOpts3d, f_gravity)},
    {"Lub.WorldOpts3d", "fixed_dt", offsetof(VmLub_WorldOpts3d, f_fixed_0dt)},
    {"Lub.WorldOpts3d", "substeps", offsetof(VmLub_WorldOpts3d, f_substeps)},
    {"Lub.WorldOpts3d", "max_steps", offsetof(VmLub_WorldOpts3d, f_max_0steps)},
    {"Lub.WorldOpts3d", "sleep", offsetof(VmLub_WorldOpts3d, f_sleep)},
    {"Lub.WorldOpts3d", "continuous",
     offsetof(VmLub_WorldOpts3d, f_continuous)},
    {"Lub.WorldOpts3d", "hit_event_threshold",
     offsetof(VmLub_WorldOpts3d, f_hit_0event_0threshold)},
    {"Lub.WorldOpts3d", "callbacks", offsetof(VmLub_WorldOpts3d, f_callbacks)},
    {"Lub.BeginOpts3d", "prune", offsetof(VmLub_BeginOpts3d, f_prune)},
    {"Lub.BodyDesc3d", "version", offsetof(VmLub_BodyDesc3d, f_version)},
    {"Lub.BodyDesc3d", "type", offsetof(VmLub_BodyDesc3d, f_type)},
    {"Lub.BodyDesc3d", "fixed_rotation",
     offsetof(VmLub_BodyDesc3d, f_fixed_0rotation)},
    {"Lub.BodyDesc3d", "bullet", offsetof(VmLub_BodyDesc3d, f_bullet)},
    {"Lub.BodyDesc3d", "enabled", offsetof(VmLub_BodyDesc3d, f_enabled)},
    {"Lub.BodyDesc3d", "awake", offsetof(VmLub_BodyDesc3d, f_awake)},
    {"Lub.BodyDesc3d", "sleep", offsetof(VmLub_BodyDesc3d, f_sleep)},
    {"Lub.BodyDesc3d", "sleep_threshold",
     offsetof(VmLub_BodyDesc3d, f_sleep_0threshold)},
    {"Lub.BodyDesc3d", "gravity_scale",
     offsetof(VmLub_BodyDesc3d, f_gravity_0scale)},
    {"Lub.BodyDesc3d", "linear_damping",
     offsetof(VmLub_BodyDesc3d, f_linear_0damping)},
    {"Lub.BodyDesc3d", "angular_damping",
     offsetof(VmLub_BodyDesc3d, f_angular_0damping)},
    {"Lub.BodyDesc3d", "initial", offsetof(VmLub_BodyDesc3d, f_initial)},
    {"Lub.FilterDesc3d", "category_bits",
     offsetof(VmLub_FilterDesc3d, f_category_0bits)},
    {"Lub.FilterDesc3d", "mask_bits",
     offsetof(VmLub_FilterDesc3d, f_mask_0bits)},
    {"Lub.FilterDesc3d", "group", offsetof(VmLub_FilterDesc3d, f_group)},
    {"Lub.SphereDesc3d", "version", offsetof(VmLub_SphereDesc3d, f_version)},
    {"Lub.SphereDesc3d", "density", offsetof(VmLub_SphereDesc3d, f_density)},
    {"Lub.SphereDesc3d", "friction", offsetof(VmLub_SphereDesc3d, f_friction)},
    {"Lub.SphereDesc3d", "restitution",
     offsetof(VmLub_SphereDesc3d, f_restitution)},
    {"Lub.SphereDesc3d", "tag", offsetof(VmLub_SphereDesc3d, f_tag)},
    {"Lub.SphereDesc3d", "material_name",
     offsetof(VmLub_SphereDesc3d, f_material_0name)},
    {"Lub.SphereDesc3d", "material_id",
     offsetof(VmLub_SphereDesc3d, f_material_0id)},
    {"Lub.SphereDesc3d", "sensor", offsetof(VmLub_SphereDesc3d, f_sensor)},
    {"Lub.SphereDesc3d", "contact", offsetof(VmLub_SphereDesc3d, f_contact)},
    {"Lub.SphereDesc3d", "hit", offsetof(VmLub_SphereDesc3d, f_hit)},
    {"Lub.SphereDesc3d", "sensor_events",
     offsetof(VmLub_SphereDesc3d, f_sensor_0events)},
    {"Lub.SphereDesc3d", "pre_solve",
     offsetof(VmLub_SphereDesc3d, f_pre_0solve)},
    {"Lub.SphereDesc3d", "filter", offsetof(VmLub_SphereDesc3d, f_filter)},
    {"Lub.SphereDesc3d", "r", offsetof(VmLub_SphereDesc3d, f_r)},
    {"Lub.SphereDesc3d", "offset", offsetof(VmLub_SphereDesc3d, f_offset)},
    {"Lub.BoxDesc3d", "version", offsetof(VmLub_BoxDesc3d, f_version)},
    {"Lub.BoxDesc3d", "density", offsetof(VmLub_BoxDesc3d, f_density)},
    {"Lub.BoxDesc3d", "friction", offsetof(VmLub_BoxDesc3d, f_friction)},
    {"Lub.BoxDesc3d", "restitution", offsetof(VmLub_BoxDesc3d, f_restitution)},
    {"Lub.BoxDesc3d", "tag", offsetof(VmLub_BoxDesc3d, f_tag)},
    {"Lub.BoxDesc3d", "material_name",
     offsetof(VmLub_BoxDesc3d, f_material_0name)},
    {"Lub.BoxDesc3d", "material_id", offsetof(VmLub_BoxDesc3d, f_material_0id)},
    {"Lub.BoxDesc3d", "sensor", offsetof(VmLub_BoxDesc3d, f_sensor)},
    {"Lub.BoxDesc3d", "contact", offsetof(VmLub_BoxDesc3d, f_contact)},
    {"Lub.BoxDesc3d", "hit", offsetof(VmLub_BoxDesc3d, f_hit)},
    {"Lub.BoxDesc3d", "sensor_events",
     offsetof(VmLub_BoxDesc3d, f_sensor_0events)},
    {"Lub.BoxDesc3d", "pre_solve", offsetof(VmLub_BoxDesc3d, f_pre_0solve)},
    {"Lub.BoxDesc3d", "filter", offsetof(VmLub_BoxDesc3d, f_filter)},
    {"Lub.BoxDesc3d", "hx", offsetof(VmLub_BoxDesc3d, f_hx)},
    {"Lub.BoxDesc3d", "hy", offsetof(VmLub_BoxDesc3d, f_hy)},
    {"Lub.BoxDesc3d", "hz", offsetof(VmLub_BoxDesc3d, f_hz)},
    {"Lub.BoxDesc3d", "offset", offsetof(VmLub_BoxDesc3d, f_offset)},
    {"Lub.BoxDesc3d", "quat", offsetof(VmLub_BoxDesc3d, f_quat)},
    {"Lub.CapsuleDesc3d", "version", offsetof(VmLub_CapsuleDesc3d, f_version)},
    {"Lub.CapsuleDesc3d", "density", offsetof(VmLub_CapsuleDesc3d, f_density)},
    {"Lub.CapsuleDesc3d", "friction",
     offsetof(VmLub_CapsuleDesc3d, f_friction)},
    {"Lub.CapsuleDesc3d", "restitution",
     offsetof(VmLub_CapsuleDesc3d, f_restitution)},
    {"Lub.CapsuleDesc3d", "tag", offsetof(VmLub_CapsuleDesc3d, f_tag)},
    {"Lub.CapsuleDesc3d", "material_name",
     offsetof(VmLub_CapsuleDesc3d, f_material_0name)},
    {"Lub.CapsuleDesc3d", "material_id",
     offsetof(VmLub_CapsuleDesc3d, f_material_0id)},
    {"Lub.CapsuleDesc3d", "sensor", offsetof(VmLub_CapsuleDesc3d, f_sensor)},
    {"Lub.CapsuleDesc3d", "contact", offsetof(VmLub_CapsuleDesc3d, f_contact)},
    {"Lub.CapsuleDesc3d", "hit", offsetof(VmLub_CapsuleDesc3d, f_hit)},
    {"Lub.CapsuleDesc3d", "sensor_events",
     offsetof(VmLub_CapsuleDesc3d, f_sensor_0events)},
    {"Lub.CapsuleDesc3d", "pre_solve",
     offsetof(VmLub_CapsuleDesc3d, f_pre_0solve)},
    {"Lub.CapsuleDesc3d", "filter", offsetof(VmLub_CapsuleDesc3d, f_filter)},
    {"Lub.CapsuleDesc3d", "a", offsetof(VmLub_CapsuleDesc3d, f_a)},
    {"Lub.CapsuleDesc3d", "b", offsetof(VmLub_CapsuleDesc3d, f_b)},
    {"Lub.CapsuleDesc3d", "r", offsetof(VmLub_CapsuleDesc3d, f_r)},
    {"Lub.CylinderDesc3d", "version",
     offsetof(VmLub_CylinderDesc3d, f_version)},
    {"Lub.CylinderDesc3d", "density",
     offsetof(VmLub_CylinderDesc3d, f_density)},
    {"Lub.CylinderDesc3d", "friction",
     offsetof(VmLub_CylinderDesc3d, f_friction)},
    {"Lub.CylinderDesc3d", "restitution",
     offsetof(VmLub_CylinderDesc3d, f_restitution)},
    {"Lub.CylinderDesc3d", "tag", offsetof(VmLub_CylinderDesc3d, f_tag)},
    {"Lub.CylinderDesc3d", "material_name",
     offsetof(VmLub_CylinderDesc3d, f_material_0name)},
    {"Lub.CylinderDesc3d", "material_id",
     offsetof(VmLub_CylinderDesc3d, f_material_0id)},
    {"Lub.CylinderDesc3d", "sensor", offsetof(VmLub_CylinderDesc3d, f_sensor)},
    {"Lub.CylinderDesc3d", "contact",
     offsetof(VmLub_CylinderDesc3d, f_contact)},
    {"Lub.CylinderDesc3d", "hit", offsetof(VmLub_CylinderDesc3d, f_hit)},
    {"Lub.CylinderDesc3d", "sensor_events",
     offsetof(VmLub_CylinderDesc3d, f_sensor_0events)},
    {"Lub.CylinderDesc3d", "pre_solve",
     offsetof(VmLub_CylinderDesc3d, f_pre_0solve)},
    {"Lub.CylinderDesc3d", "filter", offsetof(VmLub_CylinderDesc3d, f_filter)},
    {"Lub.CylinderDesc3d", "height", offsetof(VmLub_CylinderDesc3d, f_height)},
    {"Lub.CylinderDesc3d", "radius", offsetof(VmLub_CylinderDesc3d, f_radius)},
    {"Lub.CylinderDesc3d", "sides", offsetof(VmLub_CylinderDesc3d, f_sides)},
    {"Lub.CylinderDesc3d", "y_offset",
     offsetof(VmLub_CylinderDesc3d, f_y_0offset)},
    {"Lub.ConeDesc3d", "version", offsetof(VmLub_ConeDesc3d, f_version)},
    {"Lub.ConeDesc3d", "density", offsetof(VmLub_ConeDesc3d, f_density)},
    {"Lub.ConeDesc3d", "friction", offsetof(VmLub_ConeDesc3d, f_friction)},
    {"Lub.ConeDesc3d", "restitution",
     offsetof(VmLub_ConeDesc3d, f_restitution)},
    {"Lub.ConeDesc3d", "tag", offsetof(VmLub_ConeDesc3d, f_tag)},
    {"Lub.ConeDesc3d", "material_name",
     offsetof(VmLub_ConeDesc3d, f_material_0name)},
    {"Lub.ConeDesc3d", "material_id",
     offsetof(VmLub_ConeDesc3d, f_material_0id)},
    {"Lub.ConeDesc3d", "sensor", offsetof(VmLub_ConeDesc3d, f_sensor)},
    {"Lub.ConeDesc3d", "contact", offsetof(VmLub_ConeDesc3d, f_contact)},
    {"Lub.ConeDesc3d", "hit", offsetof(VmLub_ConeDesc3d, f_hit)},
    {"Lub.ConeDesc3d", "sensor_events",
     offsetof(VmLub_ConeDesc3d, f_sensor_0events)},
    {"Lub.ConeDesc3d", "pre_solve", offsetof(VmLub_ConeDesc3d, f_pre_0solve)},
    {"Lub.ConeDesc3d", "filter", offsetof(VmLub_ConeDesc3d, f_filter)},
    {"Lub.ConeDesc3d", "height", offsetof(VmLub_ConeDesc3d, f_height)},
    {"Lub.ConeDesc3d", "radius1", offsetof(VmLub_ConeDesc3d, f_radius1)},
    {"Lub.ConeDesc3d", "radius2", offsetof(VmLub_ConeDesc3d, f_radius2)},
    {"Lub.ConeDesc3d", "slices", offsetof(VmLub_ConeDesc3d, f_slices)},
    {"Lub.HullDesc3d", "version", offsetof(VmLub_HullDesc3d, f_version)},
    {"Lub.HullDesc3d", "density", offsetof(VmLub_HullDesc3d, f_density)},
    {"Lub.HullDesc3d", "friction", offsetof(VmLub_HullDesc3d, f_friction)},
    {"Lub.HullDesc3d", "restitution",
     offsetof(VmLub_HullDesc3d, f_restitution)},
    {"Lub.HullDesc3d", "tag", offsetof(VmLub_HullDesc3d, f_tag)},
    {"Lub.HullDesc3d", "material_name",
     offsetof(VmLub_HullDesc3d, f_material_0name)},
    {"Lub.HullDesc3d", "material_id",
     offsetof(VmLub_HullDesc3d, f_material_0id)},
    {"Lub.HullDesc3d", "sensor", offsetof(VmLub_HullDesc3d, f_sensor)},
    {"Lub.HullDesc3d", "contact", offsetof(VmLub_HullDesc3d, f_contact)},
    {"Lub.HullDesc3d", "hit", offsetof(VmLub_HullDesc3d, f_hit)},
    {"Lub.HullDesc3d", "sensor_events",
     offsetof(VmLub_HullDesc3d, f_sensor_0events)},
    {"Lub.HullDesc3d", "pre_solve", offsetof(VmLub_HullDesc3d, f_pre_0solve)},
    {"Lub.HullDesc3d", "filter", offsetof(VmLub_HullDesc3d, f_filter)},
    {"Lub.HullDesc3d", "points", offsetof(VmLub_HullDesc3d, f_points)},
    {"Lub.HullDesc3d", "max_vertices",
     offsetof(VmLub_HullDesc3d, f_max_0vertices)},
    {"Lub.SurfaceMaterial3d", "friction",
     offsetof(VmLub_SurfaceMaterial3d, f_friction)},
    {"Lub.SurfaceMaterial3d", "restitution",
     offsetof(VmLub_SurfaceMaterial3d, f_restitution)},
    {"Lub.SurfaceMaterial3d", "material_id",
     offsetof(VmLub_SurfaceMaterial3d, f_material_0id)},
    {"Lub.MeshDesc3d", "version", offsetof(VmLub_MeshDesc3d, f_version)},
    {"Lub.MeshDesc3d", "density", offsetof(VmLub_MeshDesc3d, f_density)},
    {"Lub.MeshDesc3d", "friction", offsetof(VmLub_MeshDesc3d, f_friction)},
    {"Lub.MeshDesc3d", "restitution",
     offsetof(VmLub_MeshDesc3d, f_restitution)},
    {"Lub.MeshDesc3d", "tag", offsetof(VmLub_MeshDesc3d, f_tag)},
    {"Lub.MeshDesc3d", "material_name",
     offsetof(VmLub_MeshDesc3d, f_material_0name)},
    {"Lub.MeshDesc3d", "material_id",
     offsetof(VmLub_MeshDesc3d, f_material_0id)},
    {"Lub.MeshDesc3d", "sensor", offsetof(VmLub_MeshDesc3d, f_sensor)},
    {"Lub.MeshDesc3d", "contact", offsetof(VmLub_MeshDesc3d, f_contact)},
    {"Lub.MeshDesc3d", "hit", offsetof(VmLub_MeshDesc3d, f_hit)},
    {"Lub.MeshDesc3d", "sensor_events",
     offsetof(VmLub_MeshDesc3d, f_sensor_0events)},
    {"Lub.MeshDesc3d", "pre_solve", offsetof(VmLub_MeshDesc3d, f_pre_0solve)},
    {"Lub.MeshDesc3d", "filter", offsetof(VmLub_MeshDesc3d, f_filter)},
    {"Lub.MeshDesc3d", "positions", offsetof(VmLub_MeshDesc3d, f_positions)},
    {"Lub.MeshDesc3d", "indices", offsetof(VmLub_MeshDesc3d, f_indices)},
    {"Lub.MeshDesc3d", "scale", offsetof(VmLub_MeshDesc3d, f_scale)},
    {"Lub.MeshDesc3d", "weld_vertices",
     offsetof(VmLub_MeshDesc3d, f_weld_0vertices)},
    {"Lub.MeshDesc3d", "weld_tolerance",
     offsetof(VmLub_MeshDesc3d, f_weld_0tolerance)},
    {"Lub.MeshDesc3d", "use_median_split",
     offsetof(VmLub_MeshDesc3d, f_use_0median_0split)},
    {"Lub.MeshDesc3d", "identify_edges",
     offsetof(VmLub_MeshDesc3d, f_identify_0edges)},
    {"Lub.MeshDesc3d", "materials", offsetof(VmLub_MeshDesc3d, f_materials)},
    {"Lub.MeshDesc3d", "material_indices",
     offsetof(VmLub_MeshDesc3d, f_material_0indices)},
    {"Lub.HeightFieldDesc3d", "version",
     offsetof(VmLub_HeightFieldDesc3d, f_version)},
    {"Lub.HeightFieldDesc3d", "density",
     offsetof(VmLub_HeightFieldDesc3d, f_density)},
    {"Lub.HeightFieldDesc3d", "friction",
     offsetof(VmLub_HeightFieldDesc3d, f_friction)},
    {"Lub.HeightFieldDesc3d", "restitution",
     offsetof(VmLub_HeightFieldDesc3d, f_restitution)},
    {"Lub.HeightFieldDesc3d", "tag", offsetof(VmLub_HeightFieldDesc3d, f_tag)},
    {"Lub.HeightFieldDesc3d", "material_name",
     offsetof(VmLub_HeightFieldDesc3d, f_material_0name)},
    {"Lub.HeightFieldDesc3d", "material_id",
     offsetof(VmLub_HeightFieldDesc3d, f_material_0id)},
    {"Lub.HeightFieldDesc3d", "sensor",
     offsetof(VmLub_HeightFieldDesc3d, f_sensor)},
    {"Lub.HeightFieldDesc3d", "contact",
     offsetof(VmLub_HeightFieldDesc3d, f_contact)},
    {"Lub.HeightFieldDesc3d", "hit", offsetof(VmLub_HeightFieldDesc3d, f_hit)},
    {"Lub.HeightFieldDesc3d", "sensor_events",
     offsetof(VmLub_HeightFieldDesc3d, f_sensor_0events)},
    {"Lub.HeightFieldDesc3d", "pre_solve",
     offsetof(VmLub_HeightFieldDesc3d, f_pre_0solve)},
    {"Lub.HeightFieldDesc3d", "filter",
     offsetof(VmLub_HeightFieldDesc3d, f_filter)},
    {"Lub.HeightFieldDesc3d", "heights",
     offsetof(VmLub_HeightFieldDesc3d, f_heights)},
    {"Lub.HeightFieldDesc3d", "x_count",
     offsetof(VmLub_HeightFieldDesc3d, f_x_0count)},
    {"Lub.HeightFieldDesc3d", "z_count",
     offsetof(VmLub_HeightFieldDesc3d, f_z_0count)},
    {"Lub.HeightFieldDesc3d", "cell_width",
     offsetof(VmLub_HeightFieldDesc3d, f_cell_0width)},
    {"Lub.HeightFieldDesc3d", "scale",
     offsetof(VmLub_HeightFieldDesc3d, f_scale)},
    {"Lub.HeightFieldDesc3d", "min_height",
     offsetof(VmLub_HeightFieldDesc3d, f_min_0height)},
    {"Lub.HeightFieldDesc3d", "max_height",
     offsetof(VmLub_HeightFieldDesc3d, f_max_0height)},
    {"Lub.HeightFieldDesc3d", "clockwise_winding",
     offsetof(VmLub_HeightFieldDesc3d, f_clockwise_0winding)},
    {"Lub.CompoundSphere3d", "r", offsetof(VmLub_CompoundSphere3d, f_r)},
    {"Lub.CompoundSphere3d", "center",
     offsetof(VmLub_CompoundSphere3d, f_center)},
    {"Lub.CompoundBox3d", "hx", offsetof(VmLub_CompoundBox3d, f_hx)},
    {"Lub.CompoundBox3d", "hy", offsetof(VmLub_CompoundBox3d, f_hy)},
    {"Lub.CompoundBox3d", "hz", offsetof(VmLub_CompoundBox3d, f_hz)},
    {"Lub.CompoundCapsule3d", "a", offsetof(VmLub_CompoundCapsule3d, f_a)},
    {"Lub.CompoundCapsule3d", "b", offsetof(VmLub_CompoundCapsule3d, f_b)},
    {"Lub.CompoundCapsule3d", "r", offsetof(VmLub_CompoundCapsule3d, f_r)},
    {"Lub.CompoundChild3d", "pose", offsetof(VmLub_CompoundChild3d, f_pose)},
    {"Lub.CompoundChild3d", "friction",
     offsetof(VmLub_CompoundChild3d, f_friction)},
    {"Lub.CompoundChild3d", "restitution",
     offsetof(VmLub_CompoundChild3d, f_restitution)},
    {"Lub.CompoundChild3d", "material_id",
     offsetof(VmLub_CompoundChild3d, f_material_0id)},
    {"Lub.CompoundChild3d", "sphere",
     offsetof(VmLub_CompoundChild3d, f_sphere)},
    {"Lub.CompoundChild3d", "box", offsetof(VmLub_CompoundChild3d, f_box)},
    {"Lub.CompoundChild3d", "capsule",
     offsetof(VmLub_CompoundChild3d, f_capsule)},
    {"Lub.CompoundDesc3d", "version",
     offsetof(VmLub_CompoundDesc3d, f_version)},
    {"Lub.CompoundDesc3d", "density",
     offsetof(VmLub_CompoundDesc3d, f_density)},
    {"Lub.CompoundDesc3d", "friction",
     offsetof(VmLub_CompoundDesc3d, f_friction)},
    {"Lub.CompoundDesc3d", "restitution",
     offsetof(VmLub_CompoundDesc3d, f_restitution)},
    {"Lub.CompoundDesc3d", "tag", offsetof(VmLub_CompoundDesc3d, f_tag)},
    {"Lub.CompoundDesc3d", "material_name",
     offsetof(VmLub_CompoundDesc3d, f_material_0name)},
    {"Lub.CompoundDesc3d", "material_id",
     offsetof(VmLub_CompoundDesc3d, f_material_0id)},
    {"Lub.CompoundDesc3d", "sensor", offsetof(VmLub_CompoundDesc3d, f_sensor)},
    {"Lub.CompoundDesc3d", "contact",
     offsetof(VmLub_CompoundDesc3d, f_contact)},
    {"Lub.CompoundDesc3d", "hit", offsetof(VmLub_CompoundDesc3d, f_hit)},
    {"Lub.CompoundDesc3d", "sensor_events",
     offsetof(VmLub_CompoundDesc3d, f_sensor_0events)},
    {"Lub.CompoundDesc3d", "pre_solve",
     offsetof(VmLub_CompoundDesc3d, f_pre_0solve)},
    {"Lub.CompoundDesc3d", "filter", offsetof(VmLub_CompoundDesc3d, f_filter)},
    {"Lub.CompoundDesc3d", "children",
     offsetof(VmLub_CompoundDesc3d, f_children)},
    {"Lub.CommandOpts3d", "wake", offsetof(VmLub_CommandOpts3d, f_wake)},
    {"Lub.CommandOpts3d", "point", offsetof(VmLub_CommandOpts3d, f_point)},
    {"Lub.VelocityDesc3d", "vx", offsetof(VmLub_VelocityDesc3d, f_vx)},
    {"Lub.VelocityDesc3d", "vy", offsetof(VmLub_VelocityDesc3d, f_vy)},
    {"Lub.VelocityDesc3d", "vz", offsetof(VmLub_VelocityDesc3d, f_vz)},
    {"Lub.VelocityDesc3d", "wx", offsetof(VmLub_VelocityDesc3d, f_wx)},
    {"Lub.VelocityDesc3d", "wy", offsetof(VmLub_VelocityDesc3d, f_wy)},
    {"Lub.VelocityDesc3d", "wz", offsetof(VmLub_VelocityDesc3d, f_wz)},
    {"Lub.PoseDesc3d", "x", offsetof(VmLub_PoseDesc3d, f_x)},
    {"Lub.PoseDesc3d", "y", offsetof(VmLub_PoseDesc3d, f_y)},
    {"Lub.PoseDesc3d", "z", offsetof(VmLub_PoseDesc3d, f_z)},
    {"Lub.PoseDesc3d", "quat", offsetof(VmLub_PoseDesc3d, f_quat)},
    {"Lub.PoseDesc3d", "euler", offsetof(VmLub_PoseDesc3d, f_euler)},
    {"Lub.TargetDesc3d", "x", offsetof(VmLub_TargetDesc3d, f_x)},
    {"Lub.TargetDesc3d", "y", offsetof(VmLub_TargetDesc3d, f_y)},
    {"Lub.TargetDesc3d", "z", offsetof(VmLub_TargetDesc3d, f_z)},
    {"Lub.TargetDesc3d", "quat", offsetof(VmLub_TargetDesc3d, f_quat)},
    {"Lub.TargetDesc3d", "euler", offsetof(VmLub_TargetDesc3d, f_euler)},
    {"Lub.TargetDesc3d", "time_step",
     offsetof(VmLub_TargetDesc3d, f_time_0step)},
    {"Lub.TargetDesc3d", "wake", offsetof(VmLub_TargetDesc3d, f_wake)},
    {"Lub.FrameDesc3d", "x", offsetof(VmLub_FrameDesc3d, f_x)},
    {"Lub.FrameDesc3d", "y", offsetof(VmLub_FrameDesc3d, f_y)},
    {"Lub.FrameDesc3d", "z", offsetof(VmLub_FrameDesc3d, f_z)},
    {"Lub.FrameDesc3d", "quat", offsetof(VmLub_FrameDesc3d, f_quat)},
    {"Lub.FrameDesc3d", "euler", offsetof(VmLub_FrameDesc3d, f_euler)},
    {"Lub.JointSpringDesc3d", "enabled",
     offsetof(VmLub_JointSpringDesc3d, f_enabled)},
    {"Lub.JointSpringDesc3d", "hertz",
     offsetof(VmLub_JointSpringDesc3d, f_hertz)},
    {"Lub.JointSpringDesc3d", "damping_ratio",
     offsetof(VmLub_JointSpringDesc3d, f_damping_0ratio)},
    {"Lub.JointSpringDesc3d", "linear_hertz",
     offsetof(VmLub_JointSpringDesc3d, f_linear_0hertz)},
    {"Lub.JointSpringDesc3d", "linear_damping_ratio",
     offsetof(VmLub_JointSpringDesc3d, f_linear_0damping_0ratio)},
    {"Lub.JointSpringDesc3d", "angular_hertz",
     offsetof(VmLub_JointSpringDesc3d, f_angular_0hertz)},
    {"Lub.JointSpringDesc3d", "angular_damping_ratio",
     offsetof(VmLub_JointSpringDesc3d, f_angular_0damping_0ratio)},
    {"Lub.JointSpringDesc3d", "max_torque",
     offsetof(VmLub_JointSpringDesc3d, f_max_0torque)},
    {"Lub.JointLimitDesc3d", "enabled",
     offsetof(VmLub_JointLimitDesc3d, f_enabled)},
    {"Lub.JointLimitDesc3d", "lower",
     offsetof(VmLub_JointLimitDesc3d, f_lower)},
    {"Lub.JointLimitDesc3d", "upper",
     offsetof(VmLub_JointLimitDesc3d, f_upper)},
    {"Lub.JointLimitDesc3d", "min_length",
     offsetof(VmLub_JointLimitDesc3d, f_min_0length)},
    {"Lub.JointLimitDesc3d", "max_length",
     offsetof(VmLub_JointLimitDesc3d, f_max_0length)},
    {"Lub.JointLimitDesc3d", "cone_angle",
     offsetof(VmLub_JointLimitDesc3d, f_cone_0angle)},
    {"Lub.JointLimitDesc3d", "lower_twist_angle",
     offsetof(VmLub_JointLimitDesc3d, f_lower_0twist_0angle)},
    {"Lub.JointLimitDesc3d", "upper_twist_angle",
     offsetof(VmLub_JointLimitDesc3d, f_upper_0twist_0angle)},
    {"Lub.JointMotorDesc3d", "enabled",
     offsetof(VmLub_JointMotorDesc3d, f_enabled)},
    {"Lub.JointMotorDesc3d", "speed",
     offsetof(VmLub_JointMotorDesc3d, f_speed)},
    {"Lub.JointMotorDesc3d", "max_force",
     offsetof(VmLub_JointMotorDesc3d, f_max_0force)},
    {"Lub.JointMotorDesc3d", "max_torque",
     offsetof(VmLub_JointMotorDesc3d, f_max_0torque)},
    {"Lub.JointMotorDesc3d", "velocity",
     offsetof(VmLub_JointMotorDesc3d, f_velocity)},
    {"Lub.JointMotorDesc3d", "linear_velocity",
     offsetof(VmLub_JointMotorDesc3d, f_linear_0velocity)},
    {"Lub.JointMotorDesc3d", "angular_velocity",
     offsetof(VmLub_JointMotorDesc3d, f_angular_0velocity)},
    {"Lub.JointMotorDesc3d", "max_velocity_force",
     offsetof(VmLub_JointMotorDesc3d, f_max_0velocity_0force)},
    {"Lub.JointMotorDesc3d", "max_velocity_torque",
     offsetof(VmLub_JointMotorDesc3d, f_max_0velocity_0torque)},
    {"Lub.JointTargetDesc3d", "translation",
     offsetof(VmLub_JointTargetDesc3d, f_translation)},
    {"Lub.JointTargetDesc3d", "angle",
     offsetof(VmLub_JointTargetDesc3d, f_angle)},
    {"Lub.JointTargetDesc3d", "steering_angle",
     offsetof(VmLub_JointTargetDesc3d, f_steering_0angle)},
    {"Lub.JointTargetDesc3d", "quat",
     offsetof(VmLub_JointTargetDesc3d, f_quat)},
    {"Lub.JointTargetDesc3d", "euler",
     offsetof(VmLub_JointTargetDesc3d, f_euler)},
    {"Lub.JointTargetDesc3d", "linear_velocity",
     offsetof(VmLub_JointTargetDesc3d, f_linear_0velocity)},
    {"Lub.JointTargetDesc3d", "angular_velocity",
     offsetof(VmLub_JointTargetDesc3d, f_angular_0velocity)},
    {"Lub.JointDesc3d", "version", offsetof(VmLub_JointDesc3d, f_version)},
    {"Lub.JointDesc3d", "type", offsetof(VmLub_JointDesc3d, f_type)},
    {"Lub.JointDesc3d", "body_a", offsetof(VmLub_JointDesc3d, f_body_0a)},
    {"Lub.JointDesc3d", "body_b", offsetof(VmLub_JointDesc3d, f_body_0b)},
    {"Lub.JointDesc3d", "anchor_a", offsetof(VmLub_JointDesc3d, f_anchor_0a)},
    {"Lub.JointDesc3d", "anchor_b", offsetof(VmLub_JointDesc3d, f_anchor_0b)},
    {"Lub.JointDesc3d", "axis", offsetof(VmLub_JointDesc3d, f_axis)},
    {"Lub.JointDesc3d", "frame_a", offsetof(VmLub_JointDesc3d, f_frame_0a)},
    {"Lub.JointDesc3d", "frame_b", offsetof(VmLub_JointDesc3d, f_frame_0b)},
    {"Lub.JointDesc3d", "collide_connected",
     offsetof(VmLub_JointDesc3d, f_collide_0connected)},
    {"Lub.JointDesc3d", "force_threshold",
     offsetof(VmLub_JointDesc3d, f_force_0threshold)},
    {"Lub.JointDesc3d", "torque_threshold",
     offsetof(VmLub_JointDesc3d, f_torque_0threshold)},
    {"Lub.JointDesc3d", "constraint_hertz",
     offsetof(VmLub_JointDesc3d, f_constraint_0hertz)},
    {"Lub.JointDesc3d", "constraint_damping_ratio",
     offsetof(VmLub_JointDesc3d, f_constraint_0damping_0ratio)},
    {"Lub.JointDesc3d", "length", offsetof(VmLub_JointDesc3d, f_length)},
    {"Lub.JointDesc3d", "min_length",
     offsetof(VmLub_JointDesc3d, f_min_0length)},
    {"Lub.JointDesc3d", "max_length",
     offsetof(VmLub_JointDesc3d, f_max_0length)},
    {"Lub.JointDesc3d", "lower", offsetof(VmLub_JointDesc3d, f_lower)},
    {"Lub.JointDesc3d", "upper", offsetof(VmLub_JointDesc3d, f_upper)},
    {"Lub.JointDesc3d", "hertz", offsetof(VmLub_JointDesc3d, f_hertz)},
    {"Lub.JointDesc3d", "damping_ratio",
     offsetof(VmLub_JointDesc3d, f_damping_0ratio)},
    {"Lub.JointDesc3d", "linear_hertz",
     offsetof(VmLub_JointDesc3d, f_linear_0hertz)},
    {"Lub.JointDesc3d", "angular_hertz",
     offsetof(VmLub_JointDesc3d, f_angular_0hertz)},
    {"Lub.JointDesc3d", "linear_damping_ratio",
     offsetof(VmLub_JointDesc3d, f_linear_0damping_0ratio)},
    {"Lub.JointDesc3d", "angular_damping_ratio",
     offsetof(VmLub_JointDesc3d, f_angular_0damping_0ratio)},
    {"Lub.JointDesc3d", "max_force", offsetof(VmLub_JointDesc3d, f_max_0force)},
    {"Lub.JointDesc3d", "max_torque",
     offsetof(VmLub_JointDesc3d, f_max_0torque)},
    {"Lub.JointDesc3d", "max_velocity_force",
     offsetof(VmLub_JointDesc3d, f_max_0velocity_0force)},
    {"Lub.JointDesc3d", "max_velocity_torque",
     offsetof(VmLub_JointDesc3d, f_max_0velocity_0torque)},
    {"Lub.JointDesc3d", "max_spring_force",
     offsetof(VmLub_JointDesc3d, f_max_0spring_0force)},
    {"Lub.JointDesc3d", "max_spring_torque",
     offsetof(VmLub_JointDesc3d, f_max_0spring_0torque)},
    {"Lub.JointDesc3d", "motor_speed",
     offsetof(VmLub_JointDesc3d, f_motor_0speed)},
    {"Lub.JointDesc3d", "target_angle",
     offsetof(VmLub_JointDesc3d, f_target_0angle)},
    {"Lub.JointDesc3d", "target_translation",
     offsetof(VmLub_JointDesc3d, f_target_0translation)},
    {"Lub.JointDesc3d", "target_rotation",
     offsetof(VmLub_JointDesc3d, f_target_0rotation)},
    {"Lub.JointDesc3d", "linear_velocity",
     offsetof(VmLub_JointDesc3d, f_linear_0velocity)},
    {"Lub.JointDesc3d", "angular_velocity",
     offsetof(VmLub_JointDesc3d, f_angular_0velocity)},
    {"Lub.JointDesc3d", "motor_velocity",
     offsetof(VmLub_JointDesc3d, f_motor_0velocity)},
    {"Lub.JointDesc3d", "enable_spring",
     offsetof(VmLub_JointDesc3d, f_enable_0spring)},
    {"Lub.JointDesc3d", "enable_limit",
     offsetof(VmLub_JointDesc3d, f_enable_0limit)},
    {"Lub.JointDesc3d", "enable_motor",
     offsetof(VmLub_JointDesc3d, f_enable_0motor)},
    {"Lub.JointDesc3d", "cone_angle",
     offsetof(VmLub_JointDesc3d, f_cone_0angle)},
    {"Lub.JointDesc3d", "enable_cone_limit",
     offsetof(VmLub_JointDesc3d, f_enable_0cone_0limit)},
    {"Lub.JointDesc3d", "enable_twist_limit",
     offsetof(VmLub_JointDesc3d, f_enable_0twist_0limit)},
    {"Lub.JointDesc3d", "lower_twist_angle",
     offsetof(VmLub_JointDesc3d, f_lower_0twist_0angle)},
    {"Lub.JointDesc3d", "upper_twist_angle",
     offsetof(VmLub_JointDesc3d, f_upper_0twist_0angle)},
    {"Lub.JointDesc3d", "lock_linear_x",
     offsetof(VmLub_JointDesc3d, f_lock_0linear_0x)},
    {"Lub.JointDesc3d", "lock_linear_y",
     offsetof(VmLub_JointDesc3d, f_lock_0linear_0y)},
    {"Lub.JointDesc3d", "lock_linear_z",
     offsetof(VmLub_JointDesc3d, f_lock_0linear_0z)},
    {"Lub.JointDesc3d", "lock_angular_x_y",
     offsetof(VmLub_JointDesc3d, f_lock_0angular_0x_0y)},
    {"Lub.JointDesc3d", "spring", offsetof(VmLub_JointDesc3d, f_spring)},
    {"Lub.JointDesc3d", "limit", offsetof(VmLub_JointDesc3d, f_limit)},
    {"Lub.JointDesc3d", "motor", offsetof(VmLub_JointDesc3d, f_motor)},
    {"Lub.MaterialDesc3d", "density",
     offsetof(VmLub_MaterialDesc3d, f_density)},
    {"Lub.MaterialDesc3d", "friction",
     offsetof(VmLub_MaterialDesc3d, f_friction)},
    {"Lub.MaterialDesc3d", "restitution",
     offsetof(VmLub_MaterialDesc3d, f_restitution)},
    {"Lub.MaterialDesc3d", "material_name",
     offsetof(VmLub_MaterialDesc3d, f_material_0name)},
    {"Lub.MaterialDesc3d", "material_id",
     offsetof(VmLub_MaterialDesc3d, f_material_0id)},
    {"Lub.ShapeEventsDesc3d", "sensor_events",
     offsetof(VmLub_ShapeEventsDesc3d, f_sensor_0events)},
    {"Lub.ShapeEventsDesc3d", "contact",
     offsetof(VmLub_ShapeEventsDesc3d, f_contact)},
    {"Lub.ShapeEventsDesc3d", "pre_solve",
     offsetof(VmLub_ShapeEventsDesc3d, f_pre_0solve)},
    {"Lub.ShapeEventsDesc3d", "hit", offsetof(VmLub_ShapeEventsDesc3d, f_hit)},
    {"Lub.MoverDesc3d", "a", offsetof(VmLub_MoverDesc3d, f_a)},
    {"Lub.MoverDesc3d", "b", offsetof(VmLub_MoverDesc3d, f_b)},
    {"Lub.MoverDesc3d", "r", offsetof(VmLub_MoverDesc3d, f_r)},
    {"Lub.MoverDesc3d", "dx", offsetof(VmLub_MoverDesc3d, f_dx)},
    {"Lub.MoverDesc3d", "dy", offsetof(VmLub_MoverDesc3d, f_dy)},
    {"Lub.MoverDesc3d", "dz", offsetof(VmLub_MoverDesc3d, f_dz)},
    {"Lub.MoverDesc3d", "max_fraction",
     offsetof(VmLub_MoverDesc3d, f_max_0fraction)},
    {"Lub.MoverDesc3d", "filter", offsetof(VmLub_MoverDesc3d, f_filter)},
    {"Lub.RaycastDesc3d", "x", offsetof(VmLub_RaycastDesc3d, f_x)},
    {"Lub.RaycastDesc3d", "y", offsetof(VmLub_RaycastDesc3d, f_y)},
    {"Lub.RaycastDesc3d", "z", offsetof(VmLub_RaycastDesc3d, f_z)},
    {"Lub.RaycastDesc3d", "dx", offsetof(VmLub_RaycastDesc3d, f_dx)},
    {"Lub.RaycastDesc3d", "dy", offsetof(VmLub_RaycastDesc3d, f_dy)},
    {"Lub.RaycastDesc3d", "dz", offsetof(VmLub_RaycastDesc3d, f_dz)},
    {"Lub.RaycastDesc3d", "max_fraction",
     offsetof(VmLub_RaycastDesc3d, f_max_0fraction)},
    {"Lub.RaycastDesc3d", "filter", offsetof(VmLub_RaycastDesc3d, f_filter)},
    {"Lub.AabbDesc3d", "min_x", offsetof(VmLub_AabbDesc3d, f_min_0x)},
    {"Lub.AabbDesc3d", "min_y", offsetof(VmLub_AabbDesc3d, f_min_0y)},
    {"Lub.AabbDesc3d", "min_z", offsetof(VmLub_AabbDesc3d, f_min_0z)},
    {"Lub.AabbDesc3d", "max_x", offsetof(VmLub_AabbDesc3d, f_max_0x)},
    {"Lub.AabbDesc3d", "max_y", offsetof(VmLub_AabbDesc3d, f_max_0y)},
    {"Lub.AabbDesc3d", "max_z", offsetof(VmLub_AabbDesc3d, f_max_0z)},
    {"Lub.AabbDesc3d", "filter", offsetof(VmLub_AabbDesc3d, f_filter)},
    {"Lub.SphereProxy3d", "r", offsetof(VmLub_SphereProxy3d, f_r)},
    {"Lub.SphereProxy3d", "center", offsetof(VmLub_SphereProxy3d, f_center)},
    {"Lub.BoxProxy3d", "hx", offsetof(VmLub_BoxProxy3d, f_hx)},
    {"Lub.BoxProxy3d", "hy", offsetof(VmLub_BoxProxy3d, f_hy)},
    {"Lub.BoxProxy3d", "hz", offsetof(VmLub_BoxProxy3d, f_hz)},
    {"Lub.BoxProxy3d", "radius", offsetof(VmLub_BoxProxy3d, f_radius)},
    {"Lub.BoxProxy3d", "center", offsetof(VmLub_BoxProxy3d, f_center)},
    {"Lub.BoxProxy3d", "quat", offsetof(VmLub_BoxProxy3d, f_quat)},
    {"Lub.CapsuleProxy3d", "a", offsetof(VmLub_CapsuleProxy3d, f_a)},
    {"Lub.CapsuleProxy3d", "b", offsetof(VmLub_CapsuleProxy3d, f_b)},
    {"Lub.CapsuleProxy3d", "r", offsetof(VmLub_CapsuleProxy3d, f_r)},
    {"Lub.ShapeProxyDesc3d", "sphere",
     offsetof(VmLub_ShapeProxyDesc3d, f_sphere)},
    {"Lub.ShapeProxyDesc3d", "box", offsetof(VmLub_ShapeProxyDesc3d, f_box)},
    {"Lub.ShapeProxyDesc3d", "capsule",
     offsetof(VmLub_ShapeProxyDesc3d, f_capsule)},
    {"Lub.ShapeProxyDesc3d", "dx", offsetof(VmLub_ShapeProxyDesc3d, f_dx)},
    {"Lub.ShapeProxyDesc3d", "dy", offsetof(VmLub_ShapeProxyDesc3d, f_dy)},
    {"Lub.ShapeProxyDesc3d", "dz", offsetof(VmLub_ShapeProxyDesc3d, f_dz)},
    {"Lub.ShapeProxyDesc3d", "max_fraction",
     offsetof(VmLub_ShapeProxyDesc3d, f_max_0fraction)},
    {"Lub.ShapeProxyDesc3d", "filter",
     offsetof(VmLub_ShapeProxyDesc3d, f_filter)},
    {"Lub.Pose3d", "x", offsetof(VmLub_Pose3d, f_x)},
    {"Lub.Pose3d", "y", offsetof(VmLub_Pose3d, f_y)},
    {"Lub.Pose3d", "z", offsetof(VmLub_Pose3d, f_z)},
    {"Lub.Pose3d", "qx", offsetof(VmLub_Pose3d, f_qx)},
    {"Lub.Pose3d", "qy", offsetof(VmLub_Pose3d, f_qy)},
    {"Lub.Pose3d", "qz", offsetof(VmLub_Pose3d, f_qz)},
    {"Lub.Pose3d", "qw", offsetof(VmLub_Pose3d, f_qw)},
    {"Lub.Pose3d", "vx", offsetof(VmLub_Pose3d, f_vx)},
    {"Lub.Pose3d", "vy", offsetof(VmLub_Pose3d, f_vy)},
    {"Lub.Pose3d", "vz", offsetof(VmLub_Pose3d, f_vz)},
    {"Lub.Pose3d", "wx", offsetof(VmLub_Pose3d, f_wx)},
    {"Lub.Pose3d", "wy", offsetof(VmLub_Pose3d, f_wy)},
    {"Lub.Pose3d", "wz", offsetof(VmLub_Pose3d, f_wz)},
    {"Lub.Pose3d", "awake", offsetof(VmLub_Pose3d, f_awake)},
    {"Lub.Pose3d", "enabled", offsetof(VmLub_Pose3d, f_enabled)},
    {"Lub.Pose3d", "sleep", offsetof(VmLub_Pose3d, f_sleep)},
    {"Lub.Pose3d", "sleep_threshold",
     offsetof(VmLub_Pose3d, f_sleep_0threshold)},
    {"Lub.Velocity3d", "x", offsetof(VmLub_Velocity3d, f_x)},
    {"Lub.Velocity3d", "y", offsetof(VmLub_Velocity3d, f_y)},
    {"Lub.Velocity3d", "z", offsetof(VmLub_Velocity3d, f_z)},
    {"Lub.Velocity3d", "wx", offsetof(VmLub_Velocity3d, f_wx)},
    {"Lub.Velocity3d", "wy", offsetof(VmLub_Velocity3d, f_wy)},
    {"Lub.Velocity3d", "wz", offsetof(VmLub_Velocity3d, f_wz)},
    {"Lub.Inertia3d", "xx", offsetof(VmLub_Inertia3d, f_xx)},
    {"Lub.Inertia3d", "yy", offsetof(VmLub_Inertia3d, f_yy)},
    {"Lub.Inertia3d", "zz", offsetof(VmLub_Inertia3d, f_zz)},
    {"Lub.Inertia3d", "xy", offsetof(VmLub_Inertia3d, f_xy)},
    {"Lub.Inertia3d", "xz", offsetof(VmLub_Inertia3d, f_xz)},
    {"Lub.Inertia3d", "yz", offsetof(VmLub_Inertia3d, f_yz)},
    {"Lub.MassData3d", "mass", offsetof(VmLub_MassData3d, f_mass)},
    {"Lub.MassData3d", "center", offsetof(VmLub_MassData3d, f_center)},
    {"Lub.MassData3d", "local_center",
     offsetof(VmLub_MassData3d, f_local_0center)},
    {"Lub.MassData3d", "inertia", offsetof(VmLub_MassData3d, f_inertia)},
    {"Lub.Aabb3d", "min_x", offsetof(VmLub_Aabb3d, f_min_0x)},
    {"Lub.Aabb3d", "min_y", offsetof(VmLub_Aabb3d, f_min_0y)},
    {"Lub.Aabb3d", "min_z", offsetof(VmLub_Aabb3d, f_min_0z)},
    {"Lub.Aabb3d", "max_x", offsetof(VmLub_Aabb3d, f_max_0x)},
    {"Lub.Aabb3d", "max_y", offsetof(VmLub_Aabb3d, f_max_0y)},
    {"Lub.Aabb3d", "max_z", offsetof(VmLub_Aabb3d, f_max_0z)},
    {"Lub.ShapeInfo3d", "body", offsetof(VmLub_ShapeInfo3d, f_body)},
    {"Lub.ShapeInfo3d", "shape", offsetof(VmLub_ShapeInfo3d, f_shape)},
    {"Lub.ShapeInfo3d", "tag", offsetof(VmLub_ShapeInfo3d, f_tag)},
    {"Lub.ShapeInfo3d", "material_name",
     offsetof(VmLub_ShapeInfo3d, f_material_0name)},
    {"Lub.ShapeInfo3d", "material_id",
     offsetof(VmLub_ShapeInfo3d, f_material_0id)},
    {"Lub.ShapeInfo3d", "kind", offsetof(VmLub_ShapeInfo3d, f_kind)},
    {"Lub.ShapeInfo3d", "category_bits",
     offsetof(VmLub_ShapeInfo3d, f_category_0bits)},
    {"Lub.ShapeInfo3d", "mask_bits", offsetof(VmLub_ShapeInfo3d, f_mask_0bits)},
    {"Lub.ShapeInfo3d", "group", offsetof(VmLub_ShapeInfo3d, f_group)},
    {"Lub.ShapeInfo3d", "valid", offsetof(VmLub_ShapeInfo3d, f_valid)},
    {"Lub.ShapeInfo3d", "density", offsetof(VmLub_ShapeInfo3d, f_density)},
    {"Lub.ShapeInfo3d", "friction", offsetof(VmLub_ShapeInfo3d, f_friction)},
    {"Lub.ShapeInfo3d", "restitution",
     offsetof(VmLub_ShapeInfo3d, f_restitution)},
    {"Lub.ShapeInfo3d", "sensor", offsetof(VmLub_ShapeInfo3d, f_sensor)},
    {"Lub.ShapeInfo3d", "sensor_events",
     offsetof(VmLub_ShapeInfo3d, f_sensor_0events)},
    {"Lub.ShapeInfo3d", "contact", offsetof(VmLub_ShapeInfo3d, f_contact)},
    {"Lub.ShapeInfo3d", "pre_solve", offsetof(VmLub_ShapeInfo3d, f_pre_0solve)},
    {"Lub.ShapeInfo3d", "hit", offsetof(VmLub_ShapeInfo3d, f_hit)},
    {"Lub.ShapeInfo3d", "filter", offsetof(VmLub_ShapeInfo3d, f_filter)},
    {"Lub.ShapeInfo3d", "aabb", offsetof(VmLub_ShapeInfo3d, f_aabb)},
    {"Lub.WorldInfo3d", "key", offsetof(VmLub_WorldInfo3d, f_key)},
    {"Lub.WorldInfo3d", "valid", offsetof(VmLub_WorldInfo3d, f_valid)},
    {"Lub.WorldInfo3d", "version", offsetof(VmLub_WorldInfo3d, f_version)},
    {"Lub.WorldInfo3d", "generation",
     offsetof(VmLub_WorldInfo3d, f_generation)},
    {"Lub.WorldInfo3d", "begun", offsetof(VmLub_WorldInfo3d, f_begun)},
    {"Lub.WorldInfo3d", "prune", offsetof(VmLub_WorldInfo3d, f_prune)},
    {"Lub.WorldInfo3d", "fixed_dt", offsetof(VmLub_WorldInfo3d, f_fixed_0dt)},
    {"Lub.WorldInfo3d", "substeps", offsetof(VmLub_WorldInfo3d, f_substeps)},
    {"Lub.WorldInfo3d", "max_steps", offsetof(VmLub_WorldInfo3d, f_max_0steps)},
    {"Lub.WorldInfo3d", "accumulator",
     offsetof(VmLub_WorldInfo3d, f_accumulator)},
    {"Lub.WorldInfo3d", "pending_commands",
     offsetof(VmLub_WorldInfo3d, f_pending_0commands)},
    {"Lub.WorldInfo3d", "gravity", offsetof(VmLub_WorldInfo3d, f_gravity)},
    {"Lub.WorldInfo3d", "sleep", offsetof(VmLub_WorldInfo3d, f_sleep)},
    {"Lub.WorldInfo3d", "continuous",
     offsetof(VmLub_WorldInfo3d, f_continuous)},
    {"Lub.WorldInfo3d", "warm_starting",
     offsetof(VmLub_WorldInfo3d, f_warm_0starting)},
    {"Lub.WorldInfo3d", "restitution_threshold",
     offsetof(VmLub_WorldInfo3d, f_restitution_0threshold)},
    {"Lub.WorldInfo3d", "hit_event_threshold",
     offsetof(VmLub_WorldInfo3d, f_hit_0event_0threshold)},
    {"Lub.WorldInfo3d", "maximum_linear_speed",
     offsetof(VmLub_WorldInfo3d, f_maximum_0linear_0speed)},
    {"Lub.WorldInfo3d", "awake_body_count",
     offsetof(VmLub_WorldInfo3d, f_awake_0body_0count)},
    {"Lub.StepInfo3d", "steps", offsetof(VmLub_StepInfo3d, f_steps)},
    {"Lub.StepInfo3d", "commands", offsetof(VmLub_StepInfo3d, f_commands)},
    {"Lub.StepInfo3d", "alpha", offsetof(VmLub_StepInfo3d, f_alpha)},
    {"Lub.StepInfo3d", "dropped", offsetof(VmLub_StepInfo3d, f_dropped)},
    {"Lub.StepInfo3d", "contact_begins",
     offsetof(VmLub_StepInfo3d, f_contact_0begins)},
    {"Lub.StepInfo3d", "contact_ends",
     offsetof(VmLub_StepInfo3d, f_contact_0ends)},
    {"Lub.StepInfo3d", "contact_hits",
     offsetof(VmLub_StepInfo3d, f_contact_0hits)},
    {"Lub.StepInfo3d", "sensor_begins",
     offsetof(VmLub_StepInfo3d, f_sensor_0begins)},
    {"Lub.StepInfo3d", "sensor_ends",
     offsetof(VmLub_StepInfo3d, f_sensor_0ends)},
    {"Lub.StepInfo3d", "body_moves", offsetof(VmLub_StepInfo3d, f_body_0moves)},
    {"Lub.StepInfo3d", "body_events",
     offsetof(VmLub_StepInfo3d, f_body_0events)},
    {"Lub.StepInfo3d", "joint_events",
     offsetof(VmLub_StepInfo3d, f_joint_0events)},
    {"Lub.Frame3d", "x", offsetof(VmLub_Frame3d, f_x)},
    {"Lub.Frame3d", "y", offsetof(VmLub_Frame3d, f_y)},
    {"Lub.Frame3d", "z", offsetof(VmLub_Frame3d, f_z)},
    {"Lub.Frame3d", "qx", offsetof(VmLub_Frame3d, f_qx)},
    {"Lub.Frame3d", "qy", offsetof(VmLub_Frame3d, f_qy)},
    {"Lub.Frame3d", "qz", offsetof(VmLub_Frame3d, f_qz)},
    {"Lub.Frame3d", "qw", offsetof(VmLub_Frame3d, f_qw)},
    {"Lub.JointView3d", "joint", offsetof(VmLub_JointView3d, f_joint)},
    {"Lub.JointView3d", "type", offsetof(VmLub_JointView3d, f_type)},
    {"Lub.JointView3d", "a", offsetof(VmLub_JointView3d, f_a)},
    {"Lub.JointView3d", "b", offsetof(VmLub_JointView3d, f_b)},
    {"Lub.JointView3d", "valid", offsetof(VmLub_JointView3d, f_valid)},
    {"Lub.JointInfo3d", "joint", offsetof(VmLub_JointInfo3d, f_joint)},
    {"Lub.JointInfo3d", "type", offsetof(VmLub_JointInfo3d, f_type)},
    {"Lub.JointInfo3d", "a", offsetof(VmLub_JointInfo3d, f_a)},
    {"Lub.JointInfo3d", "b", offsetof(VmLub_JointInfo3d, f_b)},
    {"Lub.JointInfo3d", "valid", offsetof(VmLub_JointInfo3d, f_valid)},
    {"Lub.JointInfo3d", "collide_connected",
     offsetof(VmLub_JointInfo3d, f_collide_0connected)},
    {"Lub.JointInfo3d", "force", offsetof(VmLub_JointInfo3d, f_force)},
    {"Lub.JointInfo3d", "torque", offsetof(VmLub_JointInfo3d, f_torque)},
    {"Lub.JointInfo3d", "linear_separation",
     offsetof(VmLub_JointInfo3d, f_linear_0separation)},
    {"Lub.JointInfo3d", "angular_separation",
     offsetof(VmLub_JointInfo3d, f_angular_0separation)},
    {"Lub.JointInfo3d", "local_frame_a",
     offsetof(VmLub_JointInfo3d, f_local_0frame_0a)},
    {"Lub.JointInfo3d", "local_frame_b",
     offsetof(VmLub_JointInfo3d, f_local_0frame_0b)},
    {"Lub.ContactData3d", "a", offsetof(VmLub_ContactData3d, f_a)},
    {"Lub.ContactData3d", "b", offsetof(VmLub_ContactData3d, f_b)},
    {"Lub.ContactData3d", "nx", offsetof(VmLub_ContactData3d, f_nx)},
    {"Lub.ContactData3d", "ny", offsetof(VmLub_ContactData3d, f_ny)},
    {"Lub.ContactData3d", "nz", offsetof(VmLub_ContactData3d, f_nz)},
    {"Lub.ContactData3d", "manifold_count",
     offsetof(VmLub_ContactData3d, f_manifold_0count)},
    {"Lub.ContactData3d", "point_count",
     offsetof(VmLub_ContactData3d, f_point_0count)},
    {"Lub.ContactData3d", "x", offsetof(VmLub_ContactData3d, f_x)},
    {"Lub.ContactData3d", "y", offsetof(VmLub_ContactData3d, f_y)},
    {"Lub.ContactData3d", "z", offsetof(VmLub_ContactData3d, f_z)},
    {"Lub.ContactData3d", "separation",
     offsetof(VmLub_ContactData3d, f_separation)},
    {"Lub.ContactEvent3d", "a", offsetof(VmLub_ContactEvent3d, f_a)},
    {"Lub.ContactEvent3d", "b", offsetof(VmLub_ContactEvent3d, f_b)},
    {"Lub.ContactEvent3d", "nx", offsetof(VmLub_ContactEvent3d, f_nx)},
    {"Lub.ContactEvent3d", "ny", offsetof(VmLub_ContactEvent3d, f_ny)},
    {"Lub.ContactEvent3d", "nz", offsetof(VmLub_ContactEvent3d, f_nz)},
    {"Lub.ContactEvent3d", "point_count",
     offsetof(VmLub_ContactEvent3d, f_point_0count)},
    {"Lub.ContactEvent3d", "x", offsetof(VmLub_ContactEvent3d, f_x)},
    {"Lub.ContactEvent3d", "y", offsetof(VmLub_ContactEvent3d, f_y)},
    {"Lub.ContactEvent3d", "z", offsetof(VmLub_ContactEvent3d, f_z)},
    {"Lub.ContactEvent3d", "approach_speed",
     offsetof(VmLub_ContactEvent3d, f_approach_0speed)},
    {"Lub.SensorEvent3d", "sensor", offsetof(VmLub_SensorEvent3d, f_sensor)},
    {"Lub.SensorEvent3d", "visitor", offsetof(VmLub_SensorEvent3d, f_visitor)},
    {"Lub.BodyEvent3d", "body", offsetof(VmLub_BodyEvent3d, f_body)},
    {"Lub.BodyEvent3d", "valid", offsetof(VmLub_BodyEvent3d, f_valid)},
    {"Lub.BodyEvent3d", "x", offsetof(VmLub_BodyEvent3d, f_x)},
    {"Lub.BodyEvent3d", "y", offsetof(VmLub_BodyEvent3d, f_y)},
    {"Lub.BodyEvent3d", "z", offsetof(VmLub_BodyEvent3d, f_z)},
    {"Lub.BodyEvent3d", "qx", offsetof(VmLub_BodyEvent3d, f_qx)},
    {"Lub.BodyEvent3d", "qy", offsetof(VmLub_BodyEvent3d, f_qy)},
    {"Lub.BodyEvent3d", "qz", offsetof(VmLub_BodyEvent3d, f_qz)},
    {"Lub.BodyEvent3d", "qw", offsetof(VmLub_BodyEvent3d, f_qw)},
    {"Lub.BodyEvent3d", "fell_asleep",
     offsetof(VmLub_BodyEvent3d, f_fell_0asleep)},
    {"Lub.JointEvent3d", "joint", offsetof(VmLub_JointEvent3d, f_joint)},
    {"Lub.JointEvent3d", "type", offsetof(VmLub_JointEvent3d, f_type)},
    {"Lub.JointEvent3d", "a", offsetof(VmLub_JointEvent3d, f_a)},
    {"Lub.JointEvent3d", "b", offsetof(VmLub_JointEvent3d, f_b)},
    {"Lub.JointEvent3d", "valid", offsetof(VmLub_JointEvent3d, f_valid)},
    {"Lub.RayHit3d", "body", offsetof(VmLub_RayHit3d, f_body)},
    {"Lub.RayHit3d", "shape", offsetof(VmLub_RayHit3d, f_shape)},
    {"Lub.RayHit3d", "tag", offsetof(VmLub_RayHit3d, f_tag)},
    {"Lub.RayHit3d", "material_name",
     offsetof(VmLub_RayHit3d, f_material_0name)},
    {"Lub.RayHit3d", "material_id", offsetof(VmLub_RayHit3d, f_material_0id)},
    {"Lub.RayHit3d", "kind", offsetof(VmLub_RayHit3d, f_kind)},
    {"Lub.RayHit3d", "category_bits",
     offsetof(VmLub_RayHit3d, f_category_0bits)},
    {"Lub.RayHit3d", "mask_bits", offsetof(VmLub_RayHit3d, f_mask_0bits)},
    {"Lub.RayHit3d", "group", offsetof(VmLub_RayHit3d, f_group)},
    {"Lub.RayHit3d", "valid", offsetof(VmLub_RayHit3d, f_valid)},
    {"Lub.RayHit3d", "x", offsetof(VmLub_RayHit3d, f_x)},
    {"Lub.RayHit3d", "y", offsetof(VmLub_RayHit3d, f_y)},
    {"Lub.RayHit3d", "z", offsetof(VmLub_RayHit3d, f_z)},
    {"Lub.RayHit3d", "nx", offsetof(VmLub_RayHit3d, f_nx)},
    {"Lub.RayHit3d", "ny", offsetof(VmLub_RayHit3d, f_ny)},
    {"Lub.RayHit3d", "nz", offsetof(VmLub_RayHit3d, f_nz)},
    {"Lub.RayHit3d", "fraction", offsetof(VmLub_RayHit3d, f_fraction)},
    {"Lub.RayHit3d", "hit_material_id",
     offsetof(VmLub_RayHit3d, f_hit_0material_0id)},
    {"Lub.RayHit3d", "triangle_index",
     offsetof(VmLub_RayHit3d, f_triangle_0index)},
    {"Lub.RayHit3d", "child_index", offsetof(VmLub_RayHit3d, f_child_0index)},
    {"Lub.RayHit3d", "node_visits", offsetof(VmLub_RayHit3d, f_node_0visits)},
    {"Lub.RayHit3d", "leaf_visits", offsetof(VmLub_RayHit3d, f_leaf_0visits)},
    {"Lub.ShapeRayHit3d", "x", offsetof(VmLub_ShapeRayHit3d, f_x)},
    {"Lub.ShapeRayHit3d", "y", offsetof(VmLub_ShapeRayHit3d, f_y)},
    {"Lub.ShapeRayHit3d", "z", offsetof(VmLub_ShapeRayHit3d, f_z)},
    {"Lub.ShapeRayHit3d", "nx", offsetof(VmLub_ShapeRayHit3d, f_nx)},
    {"Lub.ShapeRayHit3d", "ny", offsetof(VmLub_ShapeRayHit3d, f_ny)},
    {"Lub.ShapeRayHit3d", "nz", offsetof(VmLub_ShapeRayHit3d, f_nz)},
    {"Lub.ShapeRayHit3d", "fraction",
     offsetof(VmLub_ShapeRayHit3d, f_fraction)},
    {"Lub.ShapeRayHit3d", "iterations",
     offsetof(VmLub_ShapeRayHit3d, f_iterations)},
    {"Lub.ShapeRayHit3d", "triangle_index",
     offsetof(VmLub_ShapeRayHit3d, f_triangle_0index)},
    {"Lub.ShapeRayHit3d", "child_index",
     offsetof(VmLub_ShapeRayHit3d, f_child_0index)},
    {"Lub.MoverCast3d", "fraction", offsetof(VmLub_MoverCast3d, f_fraction)},
    {"Lub.MoverCast3d", "dx", offsetof(VmLub_MoverCast3d, f_dx)},
    {"Lub.MoverCast3d", "dy", offsetof(VmLub_MoverCast3d, f_dy)},
    {"Lub.MoverCast3d", "dz", offsetof(VmLub_MoverCast3d, f_dz)},
    {"Lub.MoverPlane3d", "body", offsetof(VmLub_MoverPlane3d, f_body)},
    {"Lub.MoverPlane3d", "shape", offsetof(VmLub_MoverPlane3d, f_shape)},
    {"Lub.MoverPlane3d", "tag", offsetof(VmLub_MoverPlane3d, f_tag)},
    {"Lub.MoverPlane3d", "material_name",
     offsetof(VmLub_MoverPlane3d, f_material_0name)},
    {"Lub.MoverPlane3d", "material_id",
     offsetof(VmLub_MoverPlane3d, f_material_0id)},
    {"Lub.MoverPlane3d", "kind", offsetof(VmLub_MoverPlane3d, f_kind)},
    {"Lub.MoverPlane3d", "category_bits",
     offsetof(VmLub_MoverPlane3d, f_category_0bits)},
    {"Lub.MoverPlane3d", "mask_bits",
     offsetof(VmLub_MoverPlane3d, f_mask_0bits)},
    {"Lub.MoverPlane3d", "group", offsetof(VmLub_MoverPlane3d, f_group)},
    {"Lub.MoverPlane3d", "valid", offsetof(VmLub_MoverPlane3d, f_valid)},
    {"Lub.MoverPlane3d", "x", offsetof(VmLub_MoverPlane3d, f_x)},
    {"Lub.MoverPlane3d", "y", offsetof(VmLub_MoverPlane3d, f_y)},
    {"Lub.MoverPlane3d", "z", offsetof(VmLub_MoverPlane3d, f_z)},
    {"Lub.MoverPlane3d", "nx", offsetof(VmLub_MoverPlane3d, f_nx)},
    {"Lub.MoverPlane3d", "ny", offsetof(VmLub_MoverPlane3d, f_ny)},
    {"Lub.MoverPlane3d", "nz", offsetof(VmLub_MoverPlane3d, f_nz)},
    {"Lub.MoverPlane3d", "offset", offsetof(VmLub_MoverPlane3d, f_offset)},
    {"Lub.MoverPlane3d", "plane_count",
     offsetof(VmLub_MoverPlane3d, f_plane_0count)},
    {"Lub.Profile3d", "step", offsetof(VmLub_Profile3d, f_step)},
    {"Lub.Profile3d", "pairs", offsetof(VmLub_Profile3d, f_pairs)},
    {"Lub.Profile3d", "collide", offsetof(VmLub_Profile3d, f_collide)},
    {"Lub.Profile3d", "solve", offsetof(VmLub_Profile3d, f_solve)},
    {"Lub.Profile3d", "solver_setup",
     offsetof(VmLub_Profile3d, f_solver_0setup)},
    {"Lub.Profile3d", "constraints", offsetof(VmLub_Profile3d, f_constraints)},
    {"Lub.Profile3d", "prepare_constraints",
     offsetof(VmLub_Profile3d, f_prepare_0constraints)},
    {"Lub.Profile3d", "integrate_velocities",
     offsetof(VmLub_Profile3d, f_integrate_0velocities)},
    {"Lub.Profile3d", "warm_start", offsetof(VmLub_Profile3d, f_warm_0start)},
    {"Lub.Profile3d", "solve_impulses",
     offsetof(VmLub_Profile3d, f_solve_0impulses)},
    {"Lub.Profile3d", "integrate_positions",
     offsetof(VmLub_Profile3d, f_integrate_0positions)},
    {"Lub.Profile3d", "relax_impulses",
     offsetof(VmLub_Profile3d, f_relax_0impulses)},
    {"Lub.Profile3d", "restitution", offsetof(VmLub_Profile3d, f_restitution)},
    {"Lub.Profile3d", "store_impulses",
     offsetof(VmLub_Profile3d, f_store_0impulses)},
    {"Lub.Profile3d", "split_islands",
     offsetof(VmLub_Profile3d, f_split_0islands)},
    {"Lub.Profile3d", "transforms", offsetof(VmLub_Profile3d, f_transforms)},
    {"Lub.Profile3d", "sensor_hits", offsetof(VmLub_Profile3d, f_sensor_0hits)},
    {"Lub.Profile3d", "joint_events",
     offsetof(VmLub_Profile3d, f_joint_0events)},
    {"Lub.Profile3d", "hit_events", offsetof(VmLub_Profile3d, f_hit_0events)},
    {"Lub.Profile3d", "refit", offsetof(VmLub_Profile3d, f_refit)},
    {"Lub.Profile3d", "bullets", offsetof(VmLub_Profile3d, f_bullets)},
    {"Lub.Profile3d", "sleep_islands",
     offsetof(VmLub_Profile3d, f_sleep_0islands)},
    {"Lub.Profile3d", "sensors", offsetof(VmLub_Profile3d, f_sensors)},
    {"Lub.Counters3d", "body_count", offsetof(VmLub_Counters3d, f_body_0count)},
    {"Lub.Counters3d", "shape_count",
     offsetof(VmLub_Counters3d, f_shape_0count)},
    {"Lub.Counters3d", "contact_count",
     offsetof(VmLub_Counters3d, f_contact_0count)},
    {"Lub.Counters3d", "joint_count",
     offsetof(VmLub_Counters3d, f_joint_0count)},
    {"Lub.Counters3d", "island_count",
     offsetof(VmLub_Counters3d, f_island_0count)},
    {"Lub.Counters3d", "stack_used", offsetof(VmLub_Counters3d, f_stack_0used)},
    {"Lub.Counters3d", "arena_capacity",
     offsetof(VmLub_Counters3d, f_arena_0capacity)},
    {"Lub.Counters3d", "static_tree_height",
     offsetof(VmLub_Counters3d, f_static_0tree_0height)},
    {"Lub.Counters3d", "tree_height",
     offsetof(VmLub_Counters3d, f_tree_0height)},
    {"Lub.Counters3d", "sat_call_count",
     offsetof(VmLub_Counters3d, f_sat_0call_0count)},
    {"Lub.Counters3d", "sat_cache_hit_count",
     offsetof(VmLub_Counters3d, f_sat_0cache_0hit_0count)},
    {"Lub.Counters3d", "byte_count", offsetof(VmLub_Counters3d, f_byte_0count)},
    {"Lub.Counters3d", "task_count", offsetof(VmLub_Counters3d, f_task_0count)},
    {"Lub.Counters3d", "awake_contact_count",
     offsetof(VmLub_Counters3d, f_awake_0contact_0count)},
    {"Lub.Counters3d", "recycled_contact_count",
     offsetof(VmLub_Counters3d, f_recycled_0contact_0count)},
    {"Lub.Counters3d", "distance_iterations",
     offsetof(VmLub_Counters3d, f_distance_0iterations)},
    {"Lub.Counters3d", "push_back_iterations",
     offsetof(VmLub_Counters3d, f_push_0back_0iterations)},
    {"Lub.Counters3d", "root_iterations",
     offsetof(VmLub_Counters3d, f_root_0iterations)},
    {"Lub.Counters3d", "color_counts",
     offsetof(VmLub_Counters3d, f_color_0counts)},
    {"Lub.Counters3d", "manifold_counts",
     offsetof(VmLub_Counters3d, f_manifold_0counts)},
    {"Lub.PickHit", "draw", offsetof(VmLub_PickHit, f_draw)},
    {"Lub.PickHit", "site", offsetof(VmLub_PickHit, f_site)},
    {"Lub.PickHit", "self", offsetof(VmLub_PickHit, f_self)},
    {"Lub.TraceValue", "site", offsetof(VmLub_TraceValue, f_site)},
    {"Lub.TraceValue", "text", offsetof(VmLub_TraceValue, f_text)},
    {"Lub.InspectNode", "path", offsetof(VmLub_InspectNode, f_path)},
    {"Lub.InspectNode", "name", offsetof(VmLub_InspectNode, f_name)},
    {"Lub.InspectNode", "text", offsetof(VmLub_InspectNode, f_text)},
    {"Lub.InspectNode", "type", offsetof(VmLub_InspectNode, f_type)},
    {"Lub.InspectNode", "id", offsetof(VmLub_InspectNode, f_id)},
    {"Lub.InspectNode", "count", offsetof(VmLub_InspectNode, f_count)},
    {"Lub.InspectNode", "cycle", offsetof(VmLub_InspectNode, f_cycle)},
    {"Lub.InspectInstance", "type", offsetof(VmLub_InspectInstance, f_type)},
    {"Lub.InspectInstance", "path", offsetof(VmLub_InspectInstance, f_path)},
    {"Lub.InspectInstance", "id", offsetof(VmLub_InspectInstance, f_id)},
    {"Lub.ProfileLine", "site", offsetof(VmLub_ProfileLine, f_site)},
    {"Lub.ProfileLine", "ms", offsetof(VmLub_ProfileLine, f_ms)},
    {"Lub.ProfileLine", "bytes", offsetof(VmLub_ProfileLine, f_bytes)},
    {"Lub.ProfileLine", "allocs", offsetof(VmLub_ProfileLine, f_allocs)},
    {"Lub.GcPause", "ms", offsetof(VmLub_GcPause, f_ms)},
    {"Lub.GcPause", "live_kb", offsetof(VmLub_GcPause, f_live_0kb)},
    {"Lub.KeptObject", "site", offsetof(VmLub_KeptObject, f_site)},
    {"Lub.KeptObject", "holder", offsetof(VmLub_KeptObject, f_holder)},
    {"Lub.KeptObject", "count", offsetof(VmLub_KeptObject, f_count)},
    {"Lub.KeptObject", "bytes", offsetof(VmLub_KeptObject, f_bytes)},
    {"Lub.GpuPass", "site", offsetof(VmLub_GpuPass, f_site)},
    {"Lub.GpuPass", "target", offsetof(VmLub_GpuPass, f_target)},
    {"Lub.GpuPass", "ms", offsetof(VmLub_GpuPass, f_ms)},
    {"Lub.GpuPass", "draws", offsetof(VmLub_GpuPass, f_draws)},
    {"Lub.EventData", "kind", offsetof(VmLub_EventData, f_kind)},
    {"Lub.EventData", "key", offsetof(VmLub_EventData, f_key)},
    {"Lub.EventData", "mods", offsetof(VmLub_EventData, f_mods)},
    {"Lub.EventData", "typed", offsetof(VmLub_EventData, f_typed)},
    {"Lub.EventData", "plain", offsetof(VmLub_EventData, f_plain)},
    {"Lub.EventData", "button", offsetof(VmLub_EventData, f_button)},
    {"Lub.EventData", "x", offsetof(VmLub_EventData, f_x)},
    {"Lub.EventData", "y", offsetof(VmLub_EventData, f_y)},
    {"Lub.EventData", "dx", offsetof(VmLub_EventData, f_dx)},
    {"Lub.EventData", "dy", offsetof(VmLub_EventData, f_dy)},
    {"int?", "HasValue", offsetof(VmLubOptI32, has)},
    {"int?", "Value", offsetof(VmLubOptI32, v)},
    {"float?", "HasValue", offsetof(VmLubOptF32, has)},
    {"float?", "Value", offsetof(VmLubOptF32, v)},
    {"bool?", "HasValue", offsetof(VmLubOptBool, has)},
    {"bool?", "Value", offsetof(VmLubOptBool, v)},
    {NULL, NULL, 0},
};
static int vm_lub_verify(TvmVm *vm, char *error, size_t size) {
  for (int i = 0; vm_lub_layout[i].type; i++) {
    const TvmTypeInfo *t = tvm_type(vm, vm_lub_layout[i].type);
    if (!t)
      continue;
    int32_t at = tvm_type_field_offset(t, vm_lub_layout[i].field);
    if (at != (int32_t)vm_lub_layout[i].offset) {
      snprintf(error, size, "%s.%s is at %d in the VM, %d in the host",
               vm_lub_layout[i].type, vm_lub_layout[i].field, (int)at,
               (int)vm_lub_layout[i].offset);
      return 0;
    }
  }
  return 1;
}
static const char *const vm_lub_type_names[119] = {
    "Lub.TextureRef",
    "Lub.ShaderRef",
    "Lub.BufferRef",
    "Lub.FrameRange",
    "Lub.AppRef",
    "Lub.Bytes",
    "Lub.WorldRef",
    "Lub.BodyRef",
    "Lub.ShapeRef",
    "Lub.ChainRef",
    "Lub.JointRef",
    "Lub.WorldRef3d",
    "Lub.BodyRef3d",
    "Lub.ShapeRef3d",
    "Lub.JointRef3d",
    "Lub.XrView",
    "float[]",
    "Lub.XrInput",
    "Lub.ProjectInputs",
    "Lub.AppStatus",
    "Lub.PickHit",
    "Lub.GltfMesh",
    "Lub.MeshData",
    "List<float>",
    "List<int>",
    "Lub.SdfBone",
    "Lub.GltfPrimitive",
    "Lub.GltfMaterial",
    "Lub.FontMetrics",
    "Lub.GlyphBitmap",
    "Lub.GlyphMesh",
    "Lub.AudioInfo",
    "Lub.TraceValue",
    "Lub.InspectNode",
    "Lub.InspectInstance",
    "Lub.ProfileLine",
    "Lub.GcPause",
    "Lub.KeptObject",
    "Lub.GpuPass",
    "Lub.ShapeView",
    "Lub.PreSolveContact",
    "Lub.ManifoldPoint",
    "Lub.MaterialView",
    "Lub.WorldInfo",
    "Lub.WorldCallbackInfo",
    "Lub.JointInfo",
    "Lub.StepInfo",
    "Lub.Pose",
    "Lub.Velocity",
    "Lub.MassData",
    "Lub.JointView",
    "Lub.ContactData",
    "Lub.ShapeRayHit",
    "Lub.Aabb",
    "Lub.ShapeInfo",
    "Lub.FilterInfo",
    "Lub.ContactEvent",
    "Lub.BodyEvent",
    "Lub.SensorEvent",
    "Lub.RayHit",
    "Lub.MoverCast",
    "Lub.MoverPlane",
    "Lub.DebugData",
    "Lub.Profile",
    "Lub.Counters",
    "Lub.ShapeView3d",
    "Lub.PreSolveContact3d",
    "Lub.WorldInfo3d",
    "Lub.JointInfo3d",
    "Lub.Frame3d",
    "Lub.JointView3d",
    "Lub.MoverCast3d",
    "Lub.MoverPlane3d",
    "Lub.StepInfo3d",
    "Lub.Pose3d",
    "Lub.Velocity3d",
    "Lub.MassData3d",
    "Lub.Inertia3d",
    "Lub.ContactEvent3d",
    "Lub.BodyEvent3d",
    "Lub.SensorEvent3d",
    "Lub.JointEvent3d",
    "Lub.RayHit3d",
    "Lub.ContactData3d",
    "Lub.ShapeRayHit3d",
    "Lub.Aabb3d",
    "Lub.ShapeInfo3d",
    "Lub.Profile3d",
    "Lub.Counters3d",
    "Lub.EventData",
    "List<Lub.SdfBone>",
    "List<Lub.GltfPrimitive>",
    "List<Lub.TraceValue>",
    "List<Lub.InspectNode>",
    "List<Lub.InspectInstance>",
    "List<Lub.ProfileLine>",
    "List<Lub.GcPause>",
    "List<Lub.KeptObject>",
    "List<Lub.GpuPass>",
    "List<Lub.ManifoldPoint>",
    "List<Lub.ShapeView>",
    "List<Lub.JointView>",
    "List<Lub.ContactData>",
    "List<Lub.ContactEvent>",
    "List<Lub.BodyEvent>",
    "List<Lub.SensorEvent>",
    "List<Lub.RayHit>",
    "List<Lub.MoverPlane>",
    "List<Lub.JointView3d>",
    "List<Lub.MoverPlane3d>",
    "List<Lub.ContactEvent3d>",
    "List<Lub.BodyEvent3d>",
    "List<Lub.SensorEvent3d>",
    "List<Lub.JointEvent3d>",
    "List<Lub.RayHit3d>",
    "List<Lub.ShapeView3d>",
    "List<Lub.ContactData3d>",
    "List<string>",
    "Lub.Readback",
};
static uint64_t vm_lub_view_store(VmLub *s, LubView value) {
  int32_t frame = lub_frame_index(s->ctx);
  if (frame != s->view_frame) {
    s->view_frame = frame;
    s->view_count = 0;
  }
  if (s->view_count == s->view_capacity) {
    s->view_capacity = s->view_capacity ? s->view_capacity * 2 : 16;
    s->views = realloc(s->views, s->view_capacity * sizeof(*s->views));
    if (!s->views)
      abort();
  }
  s->views[s->view_count] = value;
  return (uint64_t)(uint32_t)frame << 32 | s->view_count++;
}
static LubView vm_lub_view_load(VmLub *s, uint64_t host_value) {
  int32_t frame = lub_frame_index(s->ctx);
  uint32_t index = (uint32_t)host_value;
  if ((int32_t)(host_value >> 32) != frame || frame != s->view_frame ||
      index >= s->view_count || s->views[index].frame != frame) {
    vm_lub_fail(s, "stale view: a view is valid until the end of its frame "
                   "(copy what you keep)");
    return (LubView){0};
  }
  return s->views[index];
}
#include <inttypes.h>
static void vm_lub_bits_fault(VmLub *s, const char *what, LubStr text) {
  if (s->error)
    return;
  snprintf(s->error_text, sizeof s->error_text, "bit mask: %s '%.*s'", what,
           (int)text.len, text.ptr);
  s->error = s->error_text;
}
static bool vm_lub_bits(VmLub *s, void *string, uint64_t *out) {
  if (!string)
    return false;
  LubStr text = vm_lub_str(string);
  int32_t length = text.len, i = 0;
  if (length >= 2 && text.ptr[0] == '0' &&
      (text.ptr[1] == 'x' || text.ptr[1] == 'X'))
    i = 2;
  if (i == length) {
    vm_lub_bits_fault(s, "empty hex string", text);
    return false;
  }
  if (length - i > 16) {
    vm_lub_bits_fault(s, "more than 16 hex digits", text);
    return false;
  }
  uint64_t value = 0;
  for (; i < length; i++) {
    unsigned char c = (unsigned char)text.ptr[i];
    int digit = c >= '0' && c <= '9'   ? c - '0'
                : c >= 'a' && c <= 'f' ? c - 'a' + 10
                : c >= 'A' && c <= 'F' ? c - 'A' + 10
                                       : -1;
    if (digit < 0) {
      vm_lub_bits_fault(s, "invalid hex", text);
      return false;
    }
    value = value << 4 | (uint64_t)digit;
  }
  *out = value;
  return true;
}
static void *vm_lub_bits_string(VmLub *s, uint64_t value) {
  char text[17];
  snprintf(text, sizeof(text), "%016" PRIx64, value);
  return tvm_string_new(s->vm, text, 16);
}
static VmLub_TextureRef *vm_lub_handle_TextureRef(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_TextureRef *result = vm_lub_new(s, &s->types[0], sizeof(*result));
  result->host_value = (uint32_t)handle;
  if (handle) {
    LubStr key;
    int32_t version = 0;
    lub_gfx_resource_info(s->ctx, handle, &key, &version);
    result->f_version = version;
  }
  return result;
}
static VmLub_ShaderRef *vm_lub_handle_ShaderRef(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_ShaderRef *result = vm_lub_new(s, &s->types[1], sizeof(*result));
  result->host_value = (uint32_t)handle;
  if (handle) {
    LubStr key;
    int32_t version = 0;
    lub_gfx_resource_info(s->ctx, handle, &key, &version);
    result->f_version = version;
  }
  return result;
}
static VmLub_BufferRef *vm_lub_handle_BufferRef(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_BufferRef *result = vm_lub_new(s, &s->types[2], sizeof(*result));
  result->host_value = (uint32_t)handle;
  if (handle) {
    LubStr key;
    int32_t version = 0;
    lub_gfx_resource_info(s->ctx, handle, &key, &version);
    result->f_version = version;
  }
  return result;
}
static VmLub_FrameRange *vm_lub_handle_FrameRange(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_FrameRange *result = vm_lub_new(s, &s->types[3], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_AppRef *vm_lub_handle_AppRef(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_AppRef *result = vm_lub_new(s, &s->types[4], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_Bytes *vm_lub_view_Bytes(VmLub *s, LubView value) {
  if (!value.ptr)
    return NULL;
  VmLub_Bytes *result = vm_lub_new(s, &s->types[5], sizeof(*result));
  result->host_value = vm_lub_view_store(s, value);
  result->f_length = value.len;
  return result;
}
static VmLub_WorldRef *vm_lub_handle_WorldRef(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_WorldRef *result = vm_lub_new(s, &s->types[6], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_BodyRef *vm_lub_handle_BodyRef(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_BodyRef *result = vm_lub_new(s, &s->types[7], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_ShapeRef *vm_lub_handle_ShapeRef(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_ShapeRef *result = vm_lub_new(s, &s->types[8], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_ChainRef *vm_lub_handle_ChainRef(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_ChainRef *result = vm_lub_new(s, &s->types[9], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_JointRef *vm_lub_handle_JointRef(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_JointRef *result = vm_lub_new(s, &s->types[10], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_WorldRef3d *vm_lub_handle_WorldRef3d(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_WorldRef3d *result = vm_lub_new(s, &s->types[11], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_BodyRef3d *vm_lub_handle_BodyRef3d(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_BodyRef3d *result = vm_lub_new(s, &s->types[12], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_ShapeRef3d *vm_lub_handle_ShapeRef3d(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_ShapeRef3d *result = vm_lub_new(s, &s->types[13], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static VmLub_JointRef3d *vm_lub_handle_JointRef3d(VmLub *s, LubHandle handle) {
  if (!handle)
    return NULL;
  VmLub_JointRef3d *result = vm_lub_new(s, &s->types[14], sizeof(*result));
  result->host_value = (uint32_t)handle;
  return result;
}
static LubConfigOpts vm_lub_to_ConfigOpts(VmLub *s, VmLub_ConfigOpts *source);
static LubStepInput vm_lub_to_StepInput(VmLub *s, VmLub_StepInput *source);
static LubEventData vm_lub_to_EventData(VmLub *s, VmLub_EventData *source);
static LubPassOpts vm_lub_to_PassOpts(VmLub *s, VmLub_PassOpts *source);
static LubTextureOpts vm_lub_to_TextureOpts(VmLub *s,
                                            VmLub_TextureOpts *source);
static LubDrawOpts vm_lub_to_DrawOpts(VmLub *s, VmLub_DrawOpts *source);
static LubDispatchOpts vm_lub_to_DispatchOpts(VmLub *s,
                                              VmLub_DispatchOpts *source);
static LubMeshData vm_lub_to_MeshData(VmLub *s, VmLub_MeshData *source);
static LubSdfBone vm_lub_to_SdfBone(VmLub *s, VmLub_SdfBone *source);
static LubSdfNodeDesc vm_lub_to_SdfNodeDesc(VmLub *s,
                                            VmLub_SdfNodeDesc *source);
static LubPlayOpts vm_lub_to_PlayOpts(VmLub *s, VmLub_PlayOpts *source);
static LubVoiceOpts vm_lub_to_VoiceOpts(VmLub *s, VmLub_VoiceOpts *source);
static LubWorldOpts vm_lub_to_WorldOpts(VmLub *s, VmLub_WorldOpts *source);
static LubWorldCallbacks vm_lub_to_WorldCallbacks(VmLub *s,
                                                  VmLub_WorldCallbacks *source);
static LubBeginOpts vm_lub_to_BeginOpts(VmLub *s, VmLub_BeginOpts *source);
static LubBodyDesc vm_lub_to_BodyDesc(VmLub *s, VmLub_BodyDesc *source);
static LubInitialState vm_lub_to_InitialState(VmLub *s,
                                              VmLub_InitialState *source);
static LubBoxDesc vm_lub_to_BoxDesc(VmLub *s, VmLub_BoxDesc *source);
static LubFilterDesc vm_lub_to_FilterDesc(VmLub *s, VmLub_FilterDesc *source);
static LubCircleDesc vm_lub_to_CircleDesc(VmLub *s, VmLub_CircleDesc *source);
static LubCapsuleDesc vm_lub_to_CapsuleDesc(VmLub *s,
                                            VmLub_CapsuleDesc *source);
static LubSegmentDesc vm_lub_to_SegmentDesc(VmLub *s,
                                            VmLub_SegmentDesc *source);
static LubPolygonDesc vm_lub_to_PolygonDesc(VmLub *s,
                                            VmLub_PolygonDesc *source);
static LubChainDesc vm_lub_to_ChainDesc(VmLub *s, VmLub_ChainDesc *source);
static LubChainMaterial vm_lub_to_ChainMaterial(VmLub *s,
                                                VmLub_ChainMaterial *source);
static LubJointDesc vm_lub_to_JointDesc(VmLub *s, VmLub_JointDesc *source);
static LubJointSpringDesc
vm_lub_to_JointSpringDesc(VmLub *s, VmLub_JointSpringDesc *source);
static LubJointLimitDesc vm_lub_to_JointLimitDesc(VmLub *s,
                                                  VmLub_JointLimitDesc *source);
static LubJointMotorDesc vm_lub_to_JointMotorDesc(VmLub *s,
                                                  VmLub_JointMotorDesc *source);
static LubJointTargetDesc
vm_lub_to_JointTargetDesc(VmLub *s, VmLub_JointTargetDesc *source);
static LubRaycastDesc vm_lub_to_RaycastDesc(VmLub *s,
                                            VmLub_RaycastDesc *source);
static LubMaterialDesc vm_lub_to_MaterialDesc(VmLub *s,
                                              VmLub_MaterialDesc *source);
static LubShapeEventsDesc
vm_lub_to_ShapeEventsDesc(VmLub *s, VmLub_ShapeEventsDesc *source);
static LubAabbDesc vm_lub_to_AabbDesc(VmLub *s, VmLub_AabbDesc *source);
static LubShapeCastDesc vm_lub_to_ShapeCastDesc(VmLub *s,
                                                VmLub_ShapeCastDesc *source);
static LubMoverDesc vm_lub_to_MoverDesc(VmLub *s, VmLub_MoverDesc *source);
static LubExplosionDesc vm_lub_to_ExplosionDesc(VmLub *s,
                                                VmLub_ExplosionDesc *source);
static LubDebugOpts vm_lub_to_DebugOpts(VmLub *s, VmLub_DebugOpts *source);
static LubCommandOpts vm_lub_to_CommandOpts(VmLub *s,
                                            VmLub_CommandOpts *source);
static LubVelocityDesc vm_lub_to_VelocityDesc(VmLub *s,
                                              VmLub_VelocityDesc *source);
static LubPoseDesc vm_lub_to_PoseDesc(VmLub *s, VmLub_PoseDesc *source);
static LubMassDataDesc vm_lub_to_MassDataDesc(VmLub *s,
                                              VmLub_MassDataDesc *source);
static LubWorldOpts3d vm_lub_to_WorldOpts3d(VmLub *s,
                                            VmLub_WorldOpts3d *source);
static LubWorldCallbacks3d
vm_lub_to_WorldCallbacks3d(VmLub *s, VmLub_WorldCallbacks3d *source);
static LubBeginOpts3d vm_lub_to_BeginOpts3d(VmLub *s,
                                            VmLub_BeginOpts3d *source);
static LubBodyDesc3d vm_lub_to_BodyDesc3d(VmLub *s, VmLub_BodyDesc3d *source);
static LubInitialState3d vm_lub_to_InitialState3d(VmLub *s,
                                                  VmLub_InitialState3d *source);
static LubSphereDesc3d vm_lub_to_SphereDesc3d(VmLub *s,
                                              VmLub_SphereDesc3d *source);
static LubFilterDesc3d vm_lub_to_FilterDesc3d(VmLub *s,
                                              VmLub_FilterDesc3d *source);
static LubBoxDesc3d vm_lub_to_BoxDesc3d(VmLub *s, VmLub_BoxDesc3d *source);
static LubCapsuleDesc3d vm_lub_to_CapsuleDesc3d(VmLub *s,
                                                VmLub_CapsuleDesc3d *source);
static LubCylinderDesc3d vm_lub_to_CylinderDesc3d(VmLub *s,
                                                  VmLub_CylinderDesc3d *source);
static LubConeDesc3d vm_lub_to_ConeDesc3d(VmLub *s, VmLub_ConeDesc3d *source);
static LubHullDesc3d vm_lub_to_HullDesc3d(VmLub *s, VmLub_HullDesc3d *source);
static LubMeshDesc3d vm_lub_to_MeshDesc3d(VmLub *s, VmLub_MeshDesc3d *source);
static LubSurfaceMaterial3d
vm_lub_to_SurfaceMaterial3d(VmLub *s, VmLub_SurfaceMaterial3d *source);
static LubHeightFieldDesc3d
vm_lub_to_HeightFieldDesc3d(VmLub *s, VmLub_HeightFieldDesc3d *source);
static LubCompoundDesc3d vm_lub_to_CompoundDesc3d(VmLub *s,
                                                  VmLub_CompoundDesc3d *source);
static LubCompoundChild3d
vm_lub_to_CompoundChild3d(VmLub *s, VmLub_CompoundChild3d *source);
static LubFrameDesc3d vm_lub_to_FrameDesc3d(VmLub *s,
                                            VmLub_FrameDesc3d *source);
static LubCompoundSphere3d
vm_lub_to_CompoundSphere3d(VmLub *s, VmLub_CompoundSphere3d *source);
static LubCompoundBox3d vm_lub_to_CompoundBox3d(VmLub *s,
                                                VmLub_CompoundBox3d *source);
static LubCompoundCapsule3d
vm_lub_to_CompoundCapsule3d(VmLub *s, VmLub_CompoundCapsule3d *source);
static LubJointDesc3d vm_lub_to_JointDesc3d(VmLub *s,
                                            VmLub_JointDesc3d *source);
static LubJointSpringDesc3d
vm_lub_to_JointSpringDesc3d(VmLub *s, VmLub_JointSpringDesc3d *source);
static LubJointLimitDesc3d
vm_lub_to_JointLimitDesc3d(VmLub *s, VmLub_JointLimitDesc3d *source);
static LubJointMotorDesc3d
vm_lub_to_JointMotorDesc3d(VmLub *s, VmLub_JointMotorDesc3d *source);
static LubJointTargetDesc3d
vm_lub_to_JointTargetDesc3d(VmLub *s, VmLub_JointTargetDesc3d *source);
static LubMoverDesc3d vm_lub_to_MoverDesc3d(VmLub *s,
                                            VmLub_MoverDesc3d *source);
static LubCommandOpts3d vm_lub_to_CommandOpts3d(VmLub *s,
                                                VmLub_CommandOpts3d *source);
static LubVelocityDesc3d vm_lub_to_VelocityDesc3d(VmLub *s,
                                                  VmLub_VelocityDesc3d *source);
static LubPoseDesc3d vm_lub_to_PoseDesc3d(VmLub *s, VmLub_PoseDesc3d *source);
static LubTargetDesc3d vm_lub_to_TargetDesc3d(VmLub *s,
                                              VmLub_TargetDesc3d *source);
static LubRaycastDesc3d vm_lub_to_RaycastDesc3d(VmLub *s,
                                                VmLub_RaycastDesc3d *source);
static LubAabbDesc3d vm_lub_to_AabbDesc3d(VmLub *s, VmLub_AabbDesc3d *source);
static LubShapeProxyDesc3d
vm_lub_to_ShapeProxyDesc3d(VmLub *s, VmLub_ShapeProxyDesc3d *source);
static LubSphereProxy3d vm_lub_to_SphereProxy3d(VmLub *s,
                                                VmLub_SphereProxy3d *source);
static LubBoxProxy3d vm_lub_to_BoxProxy3d(VmLub *s, VmLub_BoxProxy3d *source);
static LubCapsuleProxy3d vm_lub_to_CapsuleProxy3d(VmLub *s,
                                                  VmLub_CapsuleProxy3d *source);
static LubMaterialDesc3d vm_lub_to_MaterialDesc3d(VmLub *s,
                                                  VmLub_MaterialDesc3d *source);
static LubShapeEventsDesc3d
vm_lub_to_ShapeEventsDesc3d(VmLub *s, VmLub_ShapeEventsDesc3d *source);
VM_LUB_UNUSED static VmLub_XrView *vm_lub_from_XrView(VmLub *s,
                                                      const LubXrView *source);
VM_LUB_UNUSED static VmLub_XrInput *
vm_lub_from_XrInput(VmLub *s, const LubXrInput *source);
VM_LUB_UNUSED static VmLub_ProjectInputs *
vm_lub_from_ProjectInputs(VmLub *s, const LubProjectInputs *source);
VM_LUB_UNUSED static VmLub_AppStatus *
vm_lub_from_AppStatus(VmLub *s, const LubAppStatus *source);
VM_LUB_UNUSED static VmLub_PickHit *
vm_lub_from_PickHit(VmLub *s, const LubPickHit *source);
VM_LUB_UNUSED static VmLub_GltfMesh *
vm_lub_from_GltfMesh(VmLub *s, const LubGltfMesh *source);
VM_LUB_UNUSED static VmLub_MeshData *
vm_lub_from_MeshData(VmLub *s, const LubMeshData *source);
VM_LUB_UNUSED static VmLub_SdfBone *
vm_lub_from_SdfBone(VmLub *s, const LubSdfBone *source);
VM_LUB_UNUSED static VmLub_GltfPrimitive *
vm_lub_from_GltfPrimitive(VmLub *s, const LubGltfPrimitive *source);
VM_LUB_UNUSED static VmLub_GltfMaterial *
vm_lub_from_GltfMaterial(VmLub *s, const LubGltfMaterial *source);
VM_LUB_UNUSED static VmLub_FontMetrics *
vm_lub_from_FontMetrics(VmLub *s, const LubFontMetrics *source);
VM_LUB_UNUSED static VmLub_GlyphBitmap *
vm_lub_from_GlyphBitmap(VmLub *s, const LubGlyphBitmap *source);
VM_LUB_UNUSED static VmLub_GlyphMesh *
vm_lub_from_GlyphMesh(VmLub *s, const LubGlyphMesh *source);
VM_LUB_UNUSED static VmLub_AudioInfo *
vm_lub_from_AudioInfo(VmLub *s, const LubAudioInfo *source);
VM_LUB_UNUSED static VmLub_TraceValue *
vm_lub_from_TraceValue(VmLub *s, const LubTraceValue *source);
VM_LUB_UNUSED static VmLub_InspectNode *
vm_lub_from_InspectNode(VmLub *s, const LubInspectNode *source);
VM_LUB_UNUSED static VmLub_InspectInstance *
vm_lub_from_InspectInstance(VmLub *s, const LubInspectInstance *source);
VM_LUB_UNUSED static VmLub_ProfileLine *
vm_lub_from_ProfileLine(VmLub *s, const LubProfileLine *source);
VM_LUB_UNUSED static VmLub_GcPause *
vm_lub_from_GcPause(VmLub *s, const LubGcPause *source);
VM_LUB_UNUSED static VmLub_KeptObject *
vm_lub_from_KeptObject(VmLub *s, const LubKeptObject *source);
VM_LUB_UNUSED static VmLub_GpuPass *
vm_lub_from_GpuPass(VmLub *s, const LubGpuPass *source);
VM_LUB_UNUSED static VmLub_ShapeView *
vm_lub_from_ShapeView(VmLub *s, const LubShapeView *source);
VM_LUB_UNUSED static VmLub_PreSolveContact *
vm_lub_from_PreSolveContact(VmLub *s, const LubPreSolveContact *source);
VM_LUB_UNUSED static VmLub_ManifoldPoint *
vm_lub_from_ManifoldPoint(VmLub *s, const LubManifoldPoint *source);
VM_LUB_UNUSED static VmLub_MaterialView *
vm_lub_from_MaterialView(VmLub *s, const LubMaterialView *source);
VM_LUB_UNUSED static VmLub_WorldInfo *
vm_lub_from_WorldInfo(VmLub *s, const LubWorldInfo *source);
VM_LUB_UNUSED static VmLub_WorldCallbackInfo *
vm_lub_from_WorldCallbackInfo(VmLub *s, const LubWorldCallbackInfo *source);
VM_LUB_UNUSED static VmLub_JointInfo *
vm_lub_from_JointInfo(VmLub *s, const LubJointInfo *source);
VM_LUB_UNUSED static VmLub_StepInfo *
vm_lub_from_StepInfo(VmLub *s, const LubStepInfo *source);
VM_LUB_UNUSED static VmLub_Pose *vm_lub_from_Pose(VmLub *s,
                                                  const LubPose *source);
VM_LUB_UNUSED static VmLub_Velocity *
vm_lub_from_Velocity(VmLub *s, const LubVelocity *source);
VM_LUB_UNUSED static VmLub_MassData *
vm_lub_from_MassData(VmLub *s, const LubMassData *source);
VM_LUB_UNUSED static VmLub_JointView *
vm_lub_from_JointView(VmLub *s, const LubJointView *source);
VM_LUB_UNUSED static VmLub_ContactData *
vm_lub_from_ContactData(VmLub *s, const LubContactData *source);
VM_LUB_UNUSED static VmLub_ShapeRayHit *
vm_lub_from_ShapeRayHit(VmLub *s, const LubShapeRayHit *source);
VM_LUB_UNUSED static VmLub_Aabb *vm_lub_from_Aabb(VmLub *s,
                                                  const LubAabb *source);
VM_LUB_UNUSED static VmLub_ShapeInfo *
vm_lub_from_ShapeInfo(VmLub *s, const LubShapeInfo *source);
VM_LUB_UNUSED static VmLub_FilterInfo *
vm_lub_from_FilterInfo(VmLub *s, const LubFilterInfo *source);
VM_LUB_UNUSED static VmLub_ContactEvent *
vm_lub_from_ContactEvent(VmLub *s, const LubContactEvent *source);
VM_LUB_UNUSED static VmLub_BodyEvent *
vm_lub_from_BodyEvent(VmLub *s, const LubBodyEvent *source);
VM_LUB_UNUSED static VmLub_SensorEvent *
vm_lub_from_SensorEvent(VmLub *s, const LubSensorEvent *source);
VM_LUB_UNUSED static VmLub_RayHit *vm_lub_from_RayHit(VmLub *s,
                                                      const LubRayHit *source);
VM_LUB_UNUSED static VmLub_MoverCast *
vm_lub_from_MoverCast(VmLub *s, const LubMoverCast *source);
VM_LUB_UNUSED static VmLub_MoverPlane *
vm_lub_from_MoverPlane(VmLub *s, const LubMoverPlane *source);
VM_LUB_UNUSED static VmLub_DebugData *
vm_lub_from_DebugData(VmLub *s, const LubDebugData *source);
VM_LUB_UNUSED static VmLub_Profile *
vm_lub_from_Profile(VmLub *s, const LubProfile *source);
VM_LUB_UNUSED static VmLub_Counters *
vm_lub_from_Counters(VmLub *s, const LubCounters *source);
VM_LUB_UNUSED static VmLub_ShapeView3d *
vm_lub_from_ShapeView3d(VmLub *s, const LubShapeView3d *source);
VM_LUB_UNUSED static VmLub_PreSolveContact3d *
vm_lub_from_PreSolveContact3d(VmLub *s, const LubPreSolveContact3d *source);
VM_LUB_UNUSED static VmLub_WorldInfo3d *
vm_lub_from_WorldInfo3d(VmLub *s, const LubWorldInfo3d *source);
VM_LUB_UNUSED static VmLub_JointInfo3d *
vm_lub_from_JointInfo3d(VmLub *s, const LubJointInfo3d *source);
VM_LUB_UNUSED static VmLub_Frame3d *
vm_lub_from_Frame3d(VmLub *s, const LubFrame3d *source);
VM_LUB_UNUSED static VmLub_JointView3d *
vm_lub_from_JointView3d(VmLub *s, const LubJointView3d *source);
VM_LUB_UNUSED static VmLub_MoverCast3d *
vm_lub_from_MoverCast3d(VmLub *s, const LubMoverCast3d *source);
VM_LUB_UNUSED static VmLub_MoverPlane3d *
vm_lub_from_MoverPlane3d(VmLub *s, const LubMoverPlane3d *source);
VM_LUB_UNUSED static VmLub_StepInfo3d *
vm_lub_from_StepInfo3d(VmLub *s, const LubStepInfo3d *source);
VM_LUB_UNUSED static VmLub_Pose3d *vm_lub_from_Pose3d(VmLub *s,
                                                      const LubPose3d *source);
VM_LUB_UNUSED static VmLub_Velocity3d *
vm_lub_from_Velocity3d(VmLub *s, const LubVelocity3d *source);
VM_LUB_UNUSED static VmLub_MassData3d *
vm_lub_from_MassData3d(VmLub *s, const LubMassData3d *source);
VM_LUB_UNUSED static VmLub_Inertia3d *
vm_lub_from_Inertia3d(VmLub *s, const LubInertia3d *source);
VM_LUB_UNUSED static VmLub_ContactEvent3d *
vm_lub_from_ContactEvent3d(VmLub *s, const LubContactEvent3d *source);
VM_LUB_UNUSED static VmLub_BodyEvent3d *
vm_lub_from_BodyEvent3d(VmLub *s, const LubBodyEvent3d *source);
VM_LUB_UNUSED static VmLub_SensorEvent3d *
vm_lub_from_SensorEvent3d(VmLub *s, const LubSensorEvent3d *source);
VM_LUB_UNUSED static VmLub_JointEvent3d *
vm_lub_from_JointEvent3d(VmLub *s, const LubJointEvent3d *source);
VM_LUB_UNUSED static VmLub_RayHit3d *
vm_lub_from_RayHit3d(VmLub *s, const LubRayHit3d *source);
VM_LUB_UNUSED static VmLub_ContactData3d *
vm_lub_from_ContactData3d(VmLub *s, const LubContactData3d *source);
VM_LUB_UNUSED static VmLub_ShapeRayHit3d *
vm_lub_from_ShapeRayHit3d(VmLub *s, const LubShapeRayHit3d *source);
VM_LUB_UNUSED static VmLub_Aabb3d *vm_lub_from_Aabb3d(VmLub *s,
                                                      const LubAabb3d *source);
VM_LUB_UNUSED static VmLub_ShapeInfo3d *
vm_lub_from_ShapeInfo3d(VmLub *s, const LubShapeInfo3d *source);
VM_LUB_UNUSED static VmLub_Profile3d *
vm_lub_from_Profile3d(VmLub *s, const LubProfile3d *source);
VM_LUB_UNUSED static VmLub_Counters3d *
vm_lub_from_Counters3d(VmLub *s, const LubCounters3d *source);
VM_LUB_UNUSED static VmLub_EventData *
vm_lub_from_EventData(VmLub *s, const LubEventData *source);
static LubSdfBone *vm_lub_to_SdfBone_list(VmLub *s, void *source,
                                          int32_t *count);
static LubSdfNodeDesc *vm_lub_to_SdfNodeDesc_list(VmLub *s, void *source,
                                                  int32_t *count);
static LubChainMaterial *vm_lub_to_ChainMaterial_list(VmLub *s, void *source,
                                                      int32_t *count);
static LubSurfaceMaterial3d *
vm_lub_to_SurfaceMaterial3d_list(VmLub *s, void *source, int32_t *count);
static LubCompoundChild3d *
vm_lub_to_CompoundChild3d_list(VmLub *s, void *source, int32_t *count);
static void *vm_lub_from_SdfBone_list(VmLub *s, void *list,
                                      const LubSdfBone *source, int32_t count);
static void *vm_lub_from_GltfPrimitive_list(VmLub *s, void *list,
                                            const LubGltfPrimitive *source,
                                            int32_t count);
static void *vm_lub_from_TraceValue_list(VmLub *s, void *list,
                                         const LubTraceValue *source,
                                         int32_t count);
static void *vm_lub_from_InspectNode_list(VmLub *s, void *list,
                                          const LubInspectNode *source,
                                          int32_t count);
static void *vm_lub_from_InspectInstance_list(VmLub *s, void *list,
                                              const LubInspectInstance *source,
                                              int32_t count);
static void *vm_lub_from_ProfileLine_list(VmLub *s, void *list,
                                          const LubProfileLine *source,
                                          int32_t count);
static void *vm_lub_from_GcPause_list(VmLub *s, void *list,
                                      const LubGcPause *source, int32_t count);
static void *vm_lub_from_KeptObject_list(VmLub *s, void *list,
                                         const LubKeptObject *source,
                                         int32_t count);
static void *vm_lub_from_GpuPass_list(VmLub *s, void *list,
                                      const LubGpuPass *source, int32_t count);
static void *vm_lub_from_ManifoldPoint_list(VmLub *s, void *list,
                                            const LubManifoldPoint *source,
                                            int32_t count);
static void *vm_lub_from_ShapeView_list(VmLub *s, void *list,
                                        const LubShapeView *source,
                                        int32_t count);
static void *vm_lub_from_JointView_list(VmLub *s, void *list,
                                        const LubJointView *source,
                                        int32_t count);
static void *vm_lub_from_ContactData_list(VmLub *s, void *list,
                                          const LubContactData *source,
                                          int32_t count);
static void *vm_lub_from_ContactEvent_list(VmLub *s, void *list,
                                           const LubContactEvent *source,
                                           int32_t count);
static void *vm_lub_from_BodyEvent_list(VmLub *s, void *list,
                                        const LubBodyEvent *source,
                                        int32_t count);
static void *vm_lub_from_SensorEvent_list(VmLub *s, void *list,
                                          const LubSensorEvent *source,
                                          int32_t count);
static void *vm_lub_from_RayHit_list(VmLub *s, void *list,
                                     const LubRayHit *source, int32_t count);
static void *vm_lub_from_MoverPlane_list(VmLub *s, void *list,
                                         const LubMoverPlane *source,
                                         int32_t count);
static void *vm_lub_from_JointView3d_list(VmLub *s, void *list,
                                          const LubJointView3d *source,
                                          int32_t count);
static void *vm_lub_from_MoverPlane3d_list(VmLub *s, void *list,
                                           const LubMoverPlane3d *source,
                                           int32_t count);
static void *vm_lub_from_ContactEvent3d_list(VmLub *s, void *list,
                                             const LubContactEvent3d *source,
                                             int32_t count);
static void *vm_lub_from_BodyEvent3d_list(VmLub *s, void *list,
                                          const LubBodyEvent3d *source,
                                          int32_t count);
static void *vm_lub_from_SensorEvent3d_list(VmLub *s, void *list,
                                            const LubSensorEvent3d *source,
                                            int32_t count);
static void *vm_lub_from_JointEvent3d_list(VmLub *s, void *list,
                                           const LubJointEvent3d *source,
                                           int32_t count);
static void *vm_lub_from_RayHit3d_list(VmLub *s, void *list,
                                       const LubRayHit3d *source,
                                       int32_t count);
static void *vm_lub_from_ShapeView3d_list(VmLub *s, void *list,
                                          const LubShapeView3d *source,
                                          int32_t count);
static void *vm_lub_from_ContactData3d_list(VmLub *s, void *list,
                                            const LubContactData3d *source,
                                            int32_t count);
static LubConfigOpts vm_lub_to_ConfigOpts(VmLub *s, VmLub_ConfigOpts *source) {
  (void)s;
  LubConfigOpts result = {0};
  if (!source)
    return result;
  result.backend = vm_lub_str(source->f_backend);
  if (source->f_width.has) {
    result.has_width = true;
    result.width = source->f_width.v;
  }
  if (source->f_height.has) {
    result.has_height = true;
    result.height = source->f_height.v;
  }
  if (source->f_resource_0sweep_0after_0frames.has) {
    result.has_resource_sweep_after_frames = true;
    result.resource_sweep_after_frames =
        source->f_resource_0sweep_0after_0frames.v;
  }
  if (source->f_readback_0depth.has) {
    result.has_readback_depth = true;
    result.readback_depth = source->f_readback_0depth.v;
  }
  if (source->f_readback_0fixed_0latency.has) {
    result.has_readback_fixed_latency = true;
    result.readback_fixed_latency = source->f_readback_0fixed_0latency.v;
  }
  return result;
}
static LubStepInput vm_lub_to_StepInput(VmLub *s, VmLub_StepInput *source) {
  (void)s;
  LubStepInput result = {0};
  if (!source)
    return result;
  if (source->f_keyboard.has) {
    result.has_keyboard = true;
    result.keyboard = source->f_keyboard.v;
  }
  if (source->f_mouse.has) {
    result.has_mouse = true;
    result.mouse = source->f_mouse.v;
  }
  if (source->f_gamepad.has) {
    result.has_gamepad = true;
    result.gamepad = source->f_gamepad.v;
  }
  if (source->f_mouse_0x.has) {
    result.has_mouse_x = true;
    result.mouse_x = source->f_mouse_0x.v;
  }
  if (source->f_mouse_0y.has) {
    result.has_mouse_y = true;
    result.mouse_y = source->f_mouse_0y.v;
  }
  if (source->f_xr.has) {
    result.has_xr = true;
    result.xr = source->f_xr.v;
  }
  if (source->f_xr_0targets) {
    result.xr_targets_count = tvm_list_count(source->f_xr_0targets);
    LubHandle *items =
        vm_lub_alloc(s, (size_t)result.xr_targets_count * sizeof(*items));
    for (int i = 0; i < result.xr_targets_count; i++) {
      VmLub_TextureRef *item =
          ((VmLub_TextureRef **)tvm_list_data(source->f_xr_0targets))[i];
      items[i] = item ? (int32_t)item->host_value : 0;
    }
    result.xr_targets = items;
  }
  if (source->f_xr_0view_0projections) {
    result.xr_view_projections_count =
        tvm_list_count(source->f_xr_0view_0projections);
    float (*items)[16] = vm_lub_alloc(
        s, (size_t)result.xr_view_projections_count * sizeof(*items));
    for (int i = 0; i < result.xr_view_projections_count; i++) {
      void *item = ((void **)tvm_list_data(source->f_xr_0view_0projections))[i];
      if (tvm_array_len(item) != 16)
        vm_lub_fail(
            s, "StepInput.XrViewProjections: each array must have 16 elements");
      else
        memcpy(items[i], tvm_array_data(item), sizeof(items[i]));
    }
    result.xr_view_projections = items;
  }
  if (source->f_keep.has) {
    result.has_keep = true;
    result.keep = source->f_keep.v;
  }
  if (source->f_replay.has) {
    result.has_replay = true;
    result.replay = source->f_replay.v;
  }
  return result;
}
static LubEventData vm_lub_to_EventData(VmLub *s, VmLub_EventData *source) {
  (void)s;
  LubEventData result = {0};
  if (!source)
    return result;
  result.kind = source->f_kind;
  result.key = source->f_key;
  result.mods = source->f_mods;
  result.typed = source->f_typed;
  result.plain = source->f_plain;
  result.button = source->f_button;
  result.x = source->f_x;
  result.y = source->f_y;
  result.dx = source->f_dx;
  result.dy = source->f_dy;
  return result;
}
static LubPassOpts vm_lub_to_PassOpts(VmLub *s, VmLub_PassOpts *source) {
  (void)s;
  LubPassOpts result = {0};
  if (!source)
    return result;
  result.target =
      (source->f_target ? (int32_t)source->f_target->host_value : 0);
  if (source->f_targets) {
    result.targets_count = tvm_list_count(source->f_targets);
    LubHandle *items =
        vm_lub_alloc(s, (size_t)result.targets_count * sizeof(*items));
    for (int i = 0; i < result.targets_count; i++) {
      VmLub_TextureRef *item =
          ((VmLub_TextureRef **)tvm_list_data(source->f_targets))[i];
      items[i] = item ? (int32_t)item->host_value : 0;
    }
    result.targets = items;
  }
  result.depth_target =
      (source->f_depth_0target ? (int32_t)source->f_depth_0target->host_value
                               : 0);
  if (source->f_clear_0color) {
    result.has_clear_color = true;
    if (tvm_array_len(source->f_clear_0color) != 4)
      vm_lub_fail(s, "PassOpts.ClearColor: the array must have 4 elements");
    else
      memcpy(result.clear_color, tvm_array_data(source->f_clear_0color),
             sizeof(result.clear_color));
  }
  if (source->f_clear_0colors) {
    result.clear_colors_count = tvm_list_count(source->f_clear_0colors);
    float (*items)[4] =
        vm_lub_alloc(s, (size_t)result.clear_colors_count * sizeof(*items));
    for (int i = 0; i < result.clear_colors_count; i++) {
      void *item = ((void **)tvm_list_data(source->f_clear_0colors))[i];
      if (tvm_array_len(item) != 4)
        vm_lub_fail(s, "PassOpts.ClearColors: each array must have 4 elements");
      else
        memcpy(items[i], tvm_array_data(item), sizeof(items[i]));
    }
    result.clear_colors = items;
  }
  if (source->f_clear_0depth.has) {
    result.has_clear_depth = true;
    result.clear_depth = source->f_clear_0depth.v;
  }
  if (source->f_load.has) {
    result.has_load = true;
    result.load = source->f_load.v;
  }
  return result;
}
static LubTextureOpts vm_lub_to_TextureOpts(VmLub *s,
                                            VmLub_TextureOpts *source) {
  (void)s;
  LubTextureOpts result = {0};
  if (!source)
    return result;
  if (source->f_filter.has) {
    result.has_filter = true;
    result.filter = source->f_filter.v;
  }
  if (source->f_wrap.has) {
    result.has_wrap = true;
    result.wrap = source->f_wrap.v;
  }
  if (source->f_target.has) {
    result.has_target = true;
    result.target = source->f_target.v;
  }
  if (source->f_storage.has) {
    result.has_storage = true;
    result.storage = source->f_storage.v;
  }
  return result;
}
static LubDrawOpts vm_lub_to_DrawOpts(VmLub *s, VmLub_DrawOpts *source) {
  (void)s;
  LubDrawOpts result = {0};
  if (!source)
    return result;
  result.shader =
      (source->f_shader ? (int32_t)source->f_shader->host_value : 0);
  if (source->f_blend.has) {
    result.has_blend = true;
    result.blend = source->f_blend.v;
  }
  if (source->f_cull.has) {
    result.has_cull = true;
    result.cull = source->f_cull.v;
  }
  if (source->f_primitive.has) {
    result.has_primitive = true;
    result.primitive = source->f_primitive.v;
  }
  if (source->f_depth.has) {
    result.has_depth = true;
    result.depth = source->f_depth.v;
  }
  if (source->f_depth_0write.has) {
    result.has_depth_write = true;
    result.depth_write = source->f_depth_0write.v;
  }
  return result;
}
static LubDispatchOpts vm_lub_to_DispatchOpts(VmLub *s,
                                              VmLub_DispatchOpts *source) {
  (void)s;
  LubDispatchOpts result = {0};
  if (!source)
    return result;
  result.shader =
      (source->f_shader ? (int32_t)source->f_shader->host_value : 0);
  return result;
}
static LubMeshData vm_lub_to_MeshData(VmLub *s, VmLub_MeshData *source) {
  (void)s;
  LubMeshData result = {0};
  if (!source)
    return result;
  if (source->f_positions) {
    result.positions_count = tvm_list_count(source->f_positions);
    result.positions = tvm_list_data(source->f_positions);
  }
  if (source->f_normals) {
    result.normals_count = tvm_list_count(source->f_normals);
    result.normals = tvm_list_data(source->f_normals);
  }
  if (source->f_indices) {
    result.indices_count = tvm_list_count(source->f_indices);
    result.indices = tvm_list_data(source->f_indices);
  }
  result.vert_count = source->f_vert_0count;
  result.index_count = source->f_index_0count;
  if (source->f_uvs) {
    result.uvs_count = tvm_list_count(source->f_uvs);
    result.uvs = tvm_list_data(source->f_uvs);
  }
  if (source->f_tangents) {
    result.tangents_count = tvm_list_count(source->f_tangents);
    result.tangents = tvm_list_data(source->f_tangents);
  }
  if (source->f_bounds_0min) {
    result.bounds_min_count = tvm_list_count(source->f_bounds_0min);
    result.bounds_min = tvm_list_data(source->f_bounds_0min);
  }
  if (source->f_bounds_0max) {
    result.bounds_max_count = tvm_list_count(source->f_bounds_0max);
    result.bounds_max = tvm_list_data(source->f_bounds_0max);
  }
  if (source->f_cell.has) {
    result.has_cell = true;
    result.cell = source->f_cell.v;
  }
  if (source->f_colors) {
    result.colors_count = tvm_list_count(source->f_colors);
    result.colors = tvm_list_data(source->f_colors);
  }
  if (source->f_metal_0rough) {
    result.metal_rough_count = tvm_list_count(source->f_metal_0rough);
    result.metal_rough = tvm_list_data(source->f_metal_0rough);
  }
  if (source->f_joints) {
    result.joints_count = tvm_list_count(source->f_joints);
    result.joints = tvm_list_data(source->f_joints);
  }
  if (source->f_weights) {
    result.weights_count = tvm_list_count(source->f_weights);
    result.weights = tvm_list_data(source->f_weights);
  }
  if (source->f_bones) {
    result.bones =
        vm_lub_to_SdfBone_list(s, source->f_bones, &result.bones_count);
  }
  return result;
}
static LubSdfBone vm_lub_to_SdfBone(VmLub *s, VmLub_SdfBone *source) {
  (void)s;
  LubSdfBone result = {0};
  if (!source)
    return result;
  result.name = vm_lub_str(source->f_name);
  result.x = source->f_x;
  result.y = source->f_y;
  result.z = source->f_z;
  return result;
}
static LubSdfNodeDesc vm_lub_to_SdfNodeDesc(VmLub *s,
                                            VmLub_SdfNodeDesc *source) {
  (void)s;
  LubSdfNodeDesc result = {0};
  if (!source)
    return result;
  result.op = source->f_op;
  result.a = source->f_a;
  result.b = source->f_b;
  if (source->f_params) {
    result.params_count = tvm_list_count(source->f_params);
    if (result.params_count > 8) {
      vm_lub_fail(s, "SdfNodeDesc.Params: at most 8 elements");
      result.params_count = 0;
    }
    memcpy(result.params, tvm_list_data(source->f_params),
           (size_t)result.params_count * sizeof(*result.params));
  }
  result.name = vm_lub_str(source->f_name);
  return result;
}
static LubPlayOpts vm_lub_to_PlayOpts(VmLub *s, VmLub_PlayOpts *source) {
  (void)s;
  LubPlayOpts result = {0};
  if (!source)
    return result;
  if (source->f_volume.has) {
    result.has_volume = true;
    result.volume = source->f_volume.v;
  }
  if (source->f_pitch.has) {
    result.has_pitch = true;
    result.pitch = source->f_pitch.v;
  }
  if (source->f_pan.has) {
    result.has_pan = true;
    result.pan = source->f_pan.v;
  }
  return result;
}
static LubVoiceOpts vm_lub_to_VoiceOpts(VmLub *s, VmLub_VoiceOpts *source) {
  (void)s;
  LubVoiceOpts result = {0};
  if (!source)
    return result;
  if (source->f_volume.has) {
    result.has_volume = true;
    result.volume = source->f_volume.v;
  }
  if (source->f_pitch.has) {
    result.has_pitch = true;
    result.pitch = source->f_pitch.v;
  }
  if (source->f_pan.has) {
    result.has_pan = true;
    result.pan = source->f_pan.v;
  }
  if (source->f_loop.has) {
    result.has_loop = true;
    result.loop = source->f_loop.v;
  }
  return result;
}
static LubWorldOpts vm_lub_to_WorldOpts(VmLub *s, VmLub_WorldOpts *source) {
  (void)s;
  LubWorldOpts result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_gravity.has) {
    result.has_gravity = true;
    result.gravity = source->f_gravity.v;
  }
  if (source->f_fixed_0dt.has) {
    result.has_fixed_dt = true;
    result.fixed_dt = source->f_fixed_0dt.v;
  }
  if (source->f_substeps.has) {
    result.has_substeps = true;
    result.substeps = source->f_substeps.v;
  }
  if (source->f_max_0steps.has) {
    result.has_max_steps = true;
    result.max_steps = source->f_max_0steps.v;
  }
  if (source->f_sleep.has) {
    result.has_sleep = true;
    result.sleep = source->f_sleep.v;
  }
  if (source->f_continuous.has) {
    result.has_continuous = true;
    result.continuous = source->f_continuous.v;
  }
  if (source->f_hit_0event_0threshold.has) {
    result.has_hit_event_threshold = true;
    result.hit_event_threshold = source->f_hit_0event_0threshold.v;
  }
  if (source->f_callbacks) {
    result.has_callbacks = true;
    result.callbacks = vm_lub_to_WorldCallbacks(s, source->f_callbacks);
  }
  return result;
}
static bool vm_lub_WorldCallbacks_filter(void *user, const LubShapeView *a,
                                         const LubShapeView *b) {
  TvmSlot args[2] = {{0}}, rets[1] = {{0}};
  VmLubHeld *held = user;
  VmLub *s = held->s;
  void *closure = vm_lub_held_get(held, 0);
  if (s->error || !closure)
    return true;
  args[0].p = vm_lub_from_ShapeView(s, a);
  args[1].p = vm_lub_from_ShapeView(s, b);
  if (tvm_invoke(s->vm, closure, args, 2, rets, 1) != TVM_OK) {
    vm_lub_held_fault(held, 0);
    return true;
  }
  return rets[0].i != 0;
}
static bool vm_lub_WorldCallbacks_pre_solve(void *user,
                                            const LubPreSolveContact *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubHeld *held = user;
  VmLub *s = held->s;
  void *closure = vm_lub_held_get(held, 1);
  if (s->error || !closure)
    return true;
  args[0].p = vm_lub_from_PreSolveContact(s, a);
  if (tvm_invoke(s->vm, closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_held_fault(held, 1);
    return true;
  }
  return rets[0].i != 0;
}
static float vm_lub_WorldCallbacks_friction(void *user,
                                            const LubMaterialView *a,
                                            const LubMaterialView *b) {
  TvmSlot args[2] = {{0}}, rets[1] = {{0}};
  VmLubHeld *held = user;
  VmLub *s = held->s;
  void *closure = vm_lub_held_get(held, 2);
  if (s->error || !closure)
    return 1.0f;
  args[0].p = vm_lub_from_MaterialView(s, a);
  args[1].p = vm_lub_from_MaterialView(s, b);
  if (tvm_invoke(s->vm, closure, args, 2, rets, 1) != TVM_OK) {
    vm_lub_held_fault(held, 2);
    return 1.0f;
  }
  return rets[0].f;
}
static float vm_lub_WorldCallbacks_restitution(void *user,
                                               const LubMaterialView *a,
                                               const LubMaterialView *b) {
  TvmSlot args[2] = {{0}}, rets[1] = {{0}};
  VmLubHeld *held = user;
  VmLub *s = held->s;
  void *closure = vm_lub_held_get(held, 3);
  if (s->error || !closure)
    return 1.0f;
  args[0].p = vm_lub_from_MaterialView(s, a);
  args[1].p = vm_lub_from_MaterialView(s, b);
  if (tvm_invoke(s->vm, closure, args, 2, rets, 1) != TVM_OK) {
    vm_lub_held_fault(held, 3);
    return 1.0f;
  }
  return rets[0].f;
}
static LubWorldCallbacks
vm_lub_to_WorldCallbacks(VmLub *s, VmLub_WorldCallbacks *source) {
  (void)s;
  LubWorldCallbacks result = {0};
  if (!source)
    return result;
  if (source->f_filter) {
    if (!result.user) {
      result.user = vm_lub_held_new(s);
      result.user_release = vm_lub_held_release;
    }
    ((VmLubHeld *)result.user)->h[0] = tvm_hold(s->vm, source->f_filter);
    result.filter = vm_lub_WorldCallbacks_filter;
  }
  if (source->f_pre_0solve) {
    if (!result.user) {
      result.user = vm_lub_held_new(s);
      result.user_release = vm_lub_held_release;
    }
    ((VmLubHeld *)result.user)->h[1] = tvm_hold(s->vm, source->f_pre_0solve);
    result.pre_solve = vm_lub_WorldCallbacks_pre_solve;
  }
  if (source->f_friction) {
    if (!result.user) {
      result.user = vm_lub_held_new(s);
      result.user_release = vm_lub_held_release;
    }
    ((VmLubHeld *)result.user)->h[2] = tvm_hold(s->vm, source->f_friction);
    result.friction = vm_lub_WorldCallbacks_friction;
  }
  if (source->f_restitution) {
    if (!result.user) {
      result.user = vm_lub_held_new(s);
      result.user_release = vm_lub_held_release;
    }
    ((VmLubHeld *)result.user)->h[3] = tvm_hold(s->vm, source->f_restitution);
    result.restitution = vm_lub_WorldCallbacks_restitution;
  }
  return result;
}
static LubBeginOpts vm_lub_to_BeginOpts(VmLub *s, VmLub_BeginOpts *source) {
  (void)s;
  LubBeginOpts result = {0};
  if (!source)
    return result;
  if (source->f_prune.has) {
    result.has_prune = true;
    result.prune = source->f_prune.v;
  }
  return result;
}
static LubBodyDesc vm_lub_to_BodyDesc(VmLub *s, VmLub_BodyDesc *source) {
  (void)s;
  LubBodyDesc result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_type.has) {
    result.has_type = true;
    result.type = source->f_type.v;
  }
  if (source->f_fixed_0rotation.has) {
    result.has_fixed_rotation = true;
    result.fixed_rotation = source->f_fixed_0rotation.v;
  }
  if (source->f_bullet.has) {
    result.has_bullet = true;
    result.bullet = source->f_bullet.v;
  }
  if (source->f_enabled.has) {
    result.has_enabled = true;
    result.enabled = source->f_enabled.v;
  }
  if (source->f_awake.has) {
    result.has_awake = true;
    result.awake = source->f_awake.v;
  }
  if (source->f_sleep.has) {
    result.has_sleep = true;
    result.sleep = source->f_sleep.v;
  }
  if (source->f_sleep_0threshold.has) {
    result.has_sleep_threshold = true;
    result.sleep_threshold = source->f_sleep_0threshold.v;
  }
  if (source->f_gravity_0scale.has) {
    result.has_gravity_scale = true;
    result.gravity_scale = source->f_gravity_0scale.v;
  }
  if (source->f_linear_0damping.has) {
    result.has_linear_damping = true;
    result.linear_damping = source->f_linear_0damping.v;
  }
  if (source->f_angular_0damping.has) {
    result.has_angular_damping = true;
    result.angular_damping = source->f_angular_0damping.v;
  }
  if (source->f_initial) {
    result.has_initial = true;
    result.initial = vm_lub_to_InitialState(s, source->f_initial);
  }
  return result;
}
static LubInitialState vm_lub_to_InitialState(VmLub *s,
                                              VmLub_InitialState *source) {
  (void)s;
  LubInitialState result = {0};
  if (!source)
    return result;
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_angle.has) {
    result.has_angle = true;
    result.angle = source->f_angle.v;
  }
  if (source->f_vx.has) {
    result.has_vx = true;
    result.vx = source->f_vx.v;
  }
  if (source->f_vy.has) {
    result.has_vy = true;
    result.vy = source->f_vy.v;
  }
  if (source->f_w.has) {
    result.has_w = true;
    result.w = source->f_w.v;
  }
  if (source->f_awake.has) {
    result.has_awake = true;
    result.awake = source->f_awake.v;
  }
  return result;
}
static LubBoxDesc vm_lub_to_BoxDesc(VmLub *s, VmLub_BoxDesc *source) {
  (void)s;
  LubBoxDesc result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  result.hx = source->f_hx;
  result.hy = source->f_hy;
  if (source->f_cx.has) {
    result.has_cx = true;
    result.cx = source->f_cx.v;
  }
  if (source->f_cy.has) {
    result.has_cy = true;
    result.cy = source->f_cy.v;
  }
  if (source->f_angle.has) {
    result.has_angle = true;
    result.angle = source->f_angle.v;
  }
  return result;
}
static LubFilterDesc vm_lub_to_FilterDesc(VmLub *s, VmLub_FilterDesc *source) {
  (void)s;
  LubFilterDesc result = {0};
  if (!source)
    return result;
  result.has_category_bits =
      vm_lub_bits(s, source->f_category_0bits, &result.category_bits);
  result.has_mask_bits =
      vm_lub_bits(s, source->f_mask_0bits, &result.mask_bits);
  if (source->f_group.has) {
    result.has_group = true;
    result.group = source->f_group.v;
  }
  return result;
}
static LubCircleDesc vm_lub_to_CircleDesc(VmLub *s, VmLub_CircleDesc *source) {
  (void)s;
  LubCircleDesc result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  result.r = source->f_r;
  if (source->f_cx.has) {
    result.has_cx = true;
    result.cx = source->f_cx.v;
  }
  if (source->f_cy.has) {
    result.has_cy = true;
    result.cy = source->f_cy.v;
  }
  return result;
}
static LubCapsuleDesc vm_lub_to_CapsuleDesc(VmLub *s,
                                            VmLub_CapsuleDesc *source) {
  (void)s;
  LubCapsuleDesc result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  result.ax = source->f_ax;
  result.ay = source->f_ay;
  result.bx = source->f_bx;
  result.by = source->f_by;
  result.r = source->f_r;
  return result;
}
static LubSegmentDesc vm_lub_to_SegmentDesc(VmLub *s,
                                            VmLub_SegmentDesc *source) {
  (void)s;
  LubSegmentDesc result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  result.ax = source->f_ax;
  result.ay = source->f_ay;
  result.bx = source->f_bx;
  result.by = source->f_by;
  return result;
}
static LubPolygonDesc vm_lub_to_PolygonDesc(VmLub *s,
                                            VmLub_PolygonDesc *source) {
  (void)s;
  LubPolygonDesc result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  if (source->f_points) {
    result.points_count = tvm_list_count(source->f_points);
    result.points = tvm_list_data(source->f_points);
  }
  if (source->f_radius.has) {
    result.has_radius = true;
    result.radius = source->f_radius.v;
  }
  if (source->f_cx.has) {
    result.has_cx = true;
    result.cx = source->f_cx.v;
  }
  if (source->f_cy.has) {
    result.has_cy = true;
    result.cy = source->f_cy.v;
  }
  if (source->f_angle.has) {
    result.has_angle = true;
    result.angle = source->f_angle.v;
  }
  return result;
}
static LubChainDesc vm_lub_to_ChainDesc(VmLub *s, VmLub_ChainDesc *source) {
  (void)s;
  LubChainDesc result = {0};
  if (!source)
    return result;
  result.version = source->f_version;
  if (source->f_points) {
    result.points_count = tvm_list_count(source->f_points);
    result.points = tvm_list_data(source->f_points);
  }
  if (source->f_materials) {
    result.materials = vm_lub_to_ChainMaterial_list(s, source->f_materials,
                                                    &result.materials_count);
  }
  if (source->f_loop.has) {
    result.has_loop = true;
    result.loop = source->f_loop.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  return result;
}
static LubChainMaterial vm_lub_to_ChainMaterial(VmLub *s,
                                                VmLub_ChainMaterial *source) {
  (void)s;
  LubChainMaterial result = {0};
  if (!source)
    return result;
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  return result;
}
static LubJointDesc vm_lub_to_JointDesc(VmLub *s, VmLub_JointDesc *source) {
  (void)s;
  LubJointDesc result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_type.has) {
    result.has_type = true;
    result.type = source->f_type.v;
  }
  result.body_a =
      (source->f_body_0a ? (int32_t)source->f_body_0a->host_value : 0);
  result.body_b =
      (source->f_body_0b ? (int32_t)source->f_body_0b->host_value : 0);
  if (source->f_anchor_0a.has) {
    result.has_anchor_a = true;
    result.anchor_a = source->f_anchor_0a.v;
  }
  if (source->f_anchor_0b.has) {
    result.has_anchor_b = true;
    result.anchor_b = source->f_anchor_0b.v;
  }
  if (source->f_local_0anchor_0a.has) {
    result.has_local_anchor_a = true;
    result.local_anchor_a = source->f_local_0anchor_0a.v;
  }
  if (source->f_local_0anchor_0b.has) {
    result.has_local_anchor_b = true;
    result.local_anchor_b = source->f_local_0anchor_0b.v;
  }
  if (source->f_local_0axis_0a.has) {
    result.has_local_axis_a = true;
    result.local_axis_a = source->f_local_0axis_0a.v;
  }
  if (source->f_reference_0angle.has) {
    result.has_reference_angle = true;
    result.reference_angle = source->f_reference_0angle.v;
  }
  if (source->f_collide_0connected.has) {
    result.has_collide_connected = true;
    result.collide_connected = source->f_collide_0connected.v;
  }
  if (source->f_length.has) {
    result.has_length = true;
    result.length = source->f_length.v;
  }
  if (source->f_min_0length.has) {
    result.has_min_length = true;
    result.min_length = source->f_min_0length.v;
  }
  if (source->f_max_0length.has) {
    result.has_max_length = true;
    result.max_length = source->f_max_0length.v;
  }
  if (source->f_lower.has) {
    result.has_lower = true;
    result.lower = source->f_lower.v;
  }
  if (source->f_upper.has) {
    result.has_upper = true;
    result.upper = source->f_upper.v;
  }
  if (source->f_target_0angle.has) {
    result.has_target_angle = true;
    result.target_angle = source->f_target_0angle.v;
  }
  if (source->f_target_0translation.has) {
    result.has_target_translation = true;
    result.target_translation = source->f_target_0translation.v;
  }
  if (source->f_hertz.has) {
    result.has_hertz = true;
    result.hertz = source->f_hertz.v;
  }
  if (source->f_damping_0ratio.has) {
    result.has_damping_ratio = true;
    result.damping_ratio = source->f_damping_0ratio.v;
  }
  if (source->f_max_0force.has) {
    result.has_max_force = true;
    result.max_force = source->f_max_0force.v;
  }
  if (source->f_max_0torque.has) {
    result.has_max_torque = true;
    result.max_torque = source->f_max_0torque.v;
  }
  if (source->f_motor_0speed.has) {
    result.has_motor_speed = true;
    result.motor_speed = source->f_motor_0speed.v;
  }
  if (source->f_spring) {
    result.has_spring = true;
    result.spring = vm_lub_to_JointSpringDesc(s, source->f_spring);
  }
  if (source->f_limit) {
    result.has_limit = true;
    result.limit = vm_lub_to_JointLimitDesc(s, source->f_limit);
  }
  if (source->f_motor) {
    result.has_motor = true;
    result.motor = vm_lub_to_JointMotorDesc(s, source->f_motor);
  }
  return result;
}
static LubJointSpringDesc
vm_lub_to_JointSpringDesc(VmLub *s, VmLub_JointSpringDesc *source) {
  (void)s;
  LubJointSpringDesc result = {0};
  if (!source)
    return result;
  if (source->f_enabled.has) {
    result.has_enabled = true;
    result.enabled = source->f_enabled.v;
  }
  if (source->f_hertz.has) {
    result.has_hertz = true;
    result.hertz = source->f_hertz.v;
  }
  if (source->f_damping_0ratio.has) {
    result.has_damping_ratio = true;
    result.damping_ratio = source->f_damping_0ratio.v;
  }
  if (source->f_linear_0hertz.has) {
    result.has_linear_hertz = true;
    result.linear_hertz = source->f_linear_0hertz.v;
  }
  if (source->f_linear_0damping_0ratio.has) {
    result.has_linear_damping_ratio = true;
    result.linear_damping_ratio = source->f_linear_0damping_0ratio.v;
  }
  if (source->f_angular_0hertz.has) {
    result.has_angular_hertz = true;
    result.angular_hertz = source->f_angular_0hertz.v;
  }
  if (source->f_angular_0damping_0ratio.has) {
    result.has_angular_damping_ratio = true;
    result.angular_damping_ratio = source->f_angular_0damping_0ratio.v;
  }
  if (source->f_max_0force.has) {
    result.has_max_force = true;
    result.max_force = source->f_max_0force.v;
  }
  if (source->f_max_0torque.has) {
    result.has_max_torque = true;
    result.max_torque = source->f_max_0torque.v;
  }
  return result;
}
static LubJointLimitDesc
vm_lub_to_JointLimitDesc(VmLub *s, VmLub_JointLimitDesc *source) {
  (void)s;
  LubJointLimitDesc result = {0};
  if (!source)
    return result;
  if (source->f_enabled.has) {
    result.has_enabled = true;
    result.enabled = source->f_enabled.v;
  }
  if (source->f_lower.has) {
    result.has_lower = true;
    result.lower = source->f_lower.v;
  }
  if (source->f_upper.has) {
    result.has_upper = true;
    result.upper = source->f_upper.v;
  }
  if (source->f_min_0length.has) {
    result.has_min_length = true;
    result.min_length = source->f_min_0length.v;
  }
  if (source->f_max_0length.has) {
    result.has_max_length = true;
    result.max_length = source->f_max_0length.v;
  }
  return result;
}
static LubJointMotorDesc
vm_lub_to_JointMotorDesc(VmLub *s, VmLub_JointMotorDesc *source) {
  (void)s;
  LubJointMotorDesc result = {0};
  if (!source)
    return result;
  if (source->f_enabled.has) {
    result.has_enabled = true;
    result.enabled = source->f_enabled.v;
  }
  if (source->f_speed.has) {
    result.has_speed = true;
    result.speed = source->f_speed.v;
  }
  if (source->f_max_0force.has) {
    result.has_max_force = true;
    result.max_force = source->f_max_0force.v;
  }
  if (source->f_max_0torque.has) {
    result.has_max_torque = true;
    result.max_torque = source->f_max_0torque.v;
  }
  if (source->f_linear_0velocity.has) {
    result.has_linear_velocity = true;
    result.linear_velocity = source->f_linear_0velocity.v;
  }
  if (source->f_angular_0velocity.has) {
    result.has_angular_velocity = true;
    result.angular_velocity = source->f_angular_0velocity.v;
  }
  return result;
}
static LubJointTargetDesc
vm_lub_to_JointTargetDesc(VmLub *s, VmLub_JointTargetDesc *source) {
  (void)s;
  LubJointTargetDesc result = {0};
  if (!source)
    return result;
  if (source->f_translation.has) {
    result.has_translation = true;
    result.translation = source->f_translation.v;
  }
  if (source->f_angle.has) {
    result.has_angle = true;
    result.angle = source->f_angle.v;
  }
  return result;
}
static LubRaycastDesc vm_lub_to_RaycastDesc(VmLub *s,
                                            VmLub_RaycastDesc *source) {
  (void)s;
  LubRaycastDesc result = {0};
  if (!source)
    return result;
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_dx.has) {
    result.has_dx = true;
    result.dx = source->f_dx.v;
  }
  if (source->f_dy.has) {
    result.has_dy = true;
    result.dy = source->f_dy.v;
  }
  if (source->f_max_0fraction.has) {
    result.has_max_fraction = true;
    result.max_fraction = source->f_max_0fraction.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  return result;
}
static LubMaterialDesc vm_lub_to_MaterialDesc(VmLub *s,
                                              VmLub_MaterialDesc *source) {
  (void)s;
  LubMaterialDesc result = {0};
  if (!source)
    return result;
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  return result;
}
static LubShapeEventsDesc
vm_lub_to_ShapeEventsDesc(VmLub *s, VmLub_ShapeEventsDesc *source) {
  (void)s;
  LubShapeEventsDesc result = {0};
  if (!source)
    return result;
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  return result;
}
static LubAabbDesc vm_lub_to_AabbDesc(VmLub *s, VmLub_AabbDesc *source) {
  (void)s;
  LubAabbDesc result = {0};
  if (!source)
    return result;
  result.min_x = source->f_min_0x;
  result.min_y = source->f_min_0y;
  result.max_x = source->f_max_0x;
  result.max_y = source->f_max_0y;
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  return result;
}
static LubShapeCastDesc vm_lub_to_ShapeCastDesc(VmLub *s,
                                                VmLub_ShapeCastDesc *source) {
  (void)s;
  LubShapeCastDesc result = {0};
  if (!source)
    return result;
  if (source->f_kind.has) {
    result.has_kind = true;
    result.kind = source->f_kind.v;
  }
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_angle.has) {
    result.has_angle = true;
    result.angle = source->f_angle.v;
  }
  if (source->f_radius.has) {
    result.has_radius = true;
    result.radius = source->f_radius.v;
  }
  if (source->f_cx.has) {
    result.has_cx = true;
    result.cx = source->f_cx.v;
  }
  if (source->f_cy.has) {
    result.has_cy = true;
    result.cy = source->f_cy.v;
  }
  if (source->f_ax.has) {
    result.has_ax = true;
    result.ax = source->f_ax.v;
  }
  if (source->f_ay.has) {
    result.has_ay = true;
    result.ay = source->f_ay.v;
  }
  if (source->f_bx.has) {
    result.has_bx = true;
    result.bx = source->f_bx.v;
  }
  if (source->f_by.has) {
    result.has_by = true;
    result.by = source->f_by.v;
  }
  if (source->f_hx.has) {
    result.has_hx = true;
    result.hx = source->f_hx.v;
  }
  if (source->f_hy.has) {
    result.has_hy = true;
    result.hy = source->f_hy.v;
  }
  if (source->f_points) {
    result.points_count = tvm_list_count(source->f_points);
    result.points = tvm_list_data(source->f_points);
  }
  if (source->f_dx.has) {
    result.has_dx = true;
    result.dx = source->f_dx.v;
  }
  if (source->f_dy.has) {
    result.has_dy = true;
    result.dy = source->f_dy.v;
  }
  if (source->f_max_0fraction.has) {
    result.has_max_fraction = true;
    result.max_fraction = source->f_max_0fraction.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  return result;
}
static LubMoverDesc vm_lub_to_MoverDesc(VmLub *s, VmLub_MoverDesc *source) {
  (void)s;
  LubMoverDesc result = {0};
  if (!source)
    return result;
  result.ax = source->f_ax;
  result.ay = source->f_ay;
  result.bx = source->f_bx;
  result.by = source->f_by;
  result.r = source->f_r;
  if (source->f_dx.has) {
    result.has_dx = true;
    result.dx = source->f_dx.v;
  }
  if (source->f_dy.has) {
    result.has_dy = true;
    result.dy = source->f_dy.v;
  }
  if (source->f_max_0fraction.has) {
    result.has_max_fraction = true;
    result.max_fraction = source->f_max_0fraction.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  return result;
}
static LubExplosionDesc vm_lub_to_ExplosionDesc(VmLub *s,
                                                VmLub_ExplosionDesc *source) {
  (void)s;
  LubExplosionDesc result = {0};
  if (!source)
    return result;
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_radius.has) {
    result.has_radius = true;
    result.radius = source->f_radius.v;
  }
  if (source->f_falloff.has) {
    result.has_falloff = true;
    result.falloff = source->f_falloff.v;
  }
  if (source->f_impulse_0per_0length.has) {
    result.has_impulse_per_length = true;
    result.impulse_per_length = source->f_impulse_0per_0length.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc(s, source->f_filter);
  }
  return result;
}
static LubDebugOpts vm_lub_to_DebugOpts(VmLub *s, VmLub_DebugOpts *source) {
  (void)s;
  LubDebugOpts result = {0};
  if (!source)
    return result;
  if (source->f_shapes.has) {
    result.has_shapes = true;
    result.shapes = source->f_shapes.v;
  }
  if (source->f_joints.has) {
    result.has_joints = true;
    result.joints = source->f_joints.v;
  }
  if (source->f_joint_0extras.has) {
    result.has_joint_extras = true;
    result.joint_extras = source->f_joint_0extras.v;
  }
  if (source->f_bounds.has) {
    result.has_bounds = true;
    result.bounds = source->f_bounds.v;
  }
  if (source->f_mass.has) {
    result.has_mass = true;
    result.mass = source->f_mass.v;
  }
  if (source->f_body_0names.has) {
    result.has_body_names = true;
    result.body_names = source->f_body_0names.v;
  }
  if (source->f_contacts.has) {
    result.has_contacts = true;
    result.contacts = source->f_contacts.v;
  }
  if (source->f_graph_0colors.has) {
    result.has_graph_colors = true;
    result.graph_colors = source->f_graph_0colors.v;
  }
  if (source->f_contact_0normals.has) {
    result.has_contact_normals = true;
    result.contact_normals = source->f_contact_0normals.v;
  }
  if (source->f_contact_0forces.has) {
    result.has_contact_forces = true;
    result.contact_forces = source->f_contact_0forces.v;
  }
  if (source->f_contact_0features.has) {
    result.has_contact_features = true;
    result.contact_features = source->f_contact_0features.v;
  }
  if (source->f_friction_0forces.has) {
    result.has_friction_forces = true;
    result.friction_forces = source->f_friction_0forces.v;
  }
  if (source->f_islands.has) {
    result.has_islands = true;
    result.islands = source->f_islands.v;
  }
  if (source->f_drawing_0bounds) {
    result.has_drawing_bounds = true;
    result.drawing_bounds = vm_lub_to_AabbDesc(s, source->f_drawing_0bounds);
  }
  return result;
}
static LubCommandOpts vm_lub_to_CommandOpts(VmLub *s,
                                            VmLub_CommandOpts *source) {
  (void)s;
  LubCommandOpts result = {0};
  if (!source)
    return result;
  if (source->f_wake.has) {
    result.has_wake = true;
    result.wake = source->f_wake.v;
  }
  if (source->f_point.has) {
    result.has_point = true;
    result.point = source->f_point.v;
  }
  if (source->f_time_0step.has) {
    result.has_time_step = true;
    result.time_step = source->f_time_0step.v;
  }
  return result;
}
static LubVelocityDesc vm_lub_to_VelocityDesc(VmLub *s,
                                              VmLub_VelocityDesc *source) {
  (void)s;
  LubVelocityDesc result = {0};
  if (!source)
    return result;
  if (source->f_vx.has) {
    result.has_vx = true;
    result.vx = source->f_vx.v;
  }
  if (source->f_vy.has) {
    result.has_vy = true;
    result.vy = source->f_vy.v;
  }
  if (source->f_w.has) {
    result.has_w = true;
    result.w = source->f_w.v;
  }
  return result;
}
static LubPoseDesc vm_lub_to_PoseDesc(VmLub *s, VmLub_PoseDesc *source) {
  (void)s;
  LubPoseDesc result = {0};
  if (!source)
    return result;
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_angle.has) {
    result.has_angle = true;
    result.angle = source->f_angle.v;
  }
  return result;
}
static LubMassDataDesc vm_lub_to_MassDataDesc(VmLub *s,
                                              VmLub_MassDataDesc *source) {
  (void)s;
  LubMassDataDesc result = {0};
  if (!source)
    return result;
  if (source->f_mass.has) {
    result.has_mass = true;
    result.mass = source->f_mass.v;
  }
  if (source->f_inertia.has) {
    result.has_inertia = true;
    result.inertia = source->f_inertia.v;
  }
  if (source->f_local_0center.has) {
    result.has_local_center = true;
    result.local_center = source->f_local_0center.v;
  }
  return result;
}
static LubWorldOpts3d vm_lub_to_WorldOpts3d(VmLub *s,
                                            VmLub_WorldOpts3d *source) {
  (void)s;
  LubWorldOpts3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_gravity.has) {
    result.has_gravity = true;
    result.gravity = source->f_gravity.v;
  }
  if (source->f_fixed_0dt.has) {
    result.has_fixed_dt = true;
    result.fixed_dt = source->f_fixed_0dt.v;
  }
  if (source->f_substeps.has) {
    result.has_substeps = true;
    result.substeps = source->f_substeps.v;
  }
  if (source->f_max_0steps.has) {
    result.has_max_steps = true;
    result.max_steps = source->f_max_0steps.v;
  }
  if (source->f_sleep.has) {
    result.has_sleep = true;
    result.sleep = source->f_sleep.v;
  }
  if (source->f_continuous.has) {
    result.has_continuous = true;
    result.continuous = source->f_continuous.v;
  }
  if (source->f_hit_0event_0threshold.has) {
    result.has_hit_event_threshold = true;
    result.hit_event_threshold = source->f_hit_0event_0threshold.v;
  }
  if (source->f_callbacks) {
    result.has_callbacks = true;
    result.callbacks = vm_lub_to_WorldCallbacks3d(s, source->f_callbacks);
  }
  return result;
}
static bool vm_lub_WorldCallbacks3d_filter(void *user, const LubShapeView3d *a,
                                           const LubShapeView3d *b) {
  TvmSlot args[2] = {{0}}, rets[1] = {{0}};
  VmLubHeld *held = user;
  VmLub *s = held->s;
  void *closure = vm_lub_held_get(held, 0);
  if (s->error || !closure)
    return true;
  args[0].p = vm_lub_from_ShapeView3d(s, a);
  args[1].p = vm_lub_from_ShapeView3d(s, b);
  if (tvm_invoke(s->vm, closure, args, 2, rets, 1) != TVM_OK) {
    vm_lub_held_fault(held, 0);
    return true;
  }
  return rets[0].i != 0;
}
static bool vm_lub_WorldCallbacks3d_pre_solve(void *user,
                                              const LubPreSolveContact3d *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubHeld *held = user;
  VmLub *s = held->s;
  void *closure = vm_lub_held_get(held, 1);
  if (s->error || !closure)
    return true;
  args[0].p = vm_lub_from_PreSolveContact3d(s, a);
  if (tvm_invoke(s->vm, closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_held_fault(held, 1);
    return true;
  }
  return rets[0].i != 0;
}
static float vm_lub_WorldCallbacks3d_friction(void *user,
                                              const LubMaterialView *a,
                                              const LubMaterialView *b) {
  TvmSlot args[2] = {{0}}, rets[1] = {{0}};
  VmLubHeld *held = user;
  VmLub *s = held->s;
  void *closure = vm_lub_held_get(held, 2);
  if (s->error || !closure)
    return 1.0f;
  args[0].p = vm_lub_from_MaterialView(s, a);
  args[1].p = vm_lub_from_MaterialView(s, b);
  if (tvm_invoke(s->vm, closure, args, 2, rets, 1) != TVM_OK) {
    vm_lub_held_fault(held, 2);
    return 1.0f;
  }
  return rets[0].f;
}
static float vm_lub_WorldCallbacks3d_restitution(void *user,
                                                 const LubMaterialView *a,
                                                 const LubMaterialView *b) {
  TvmSlot args[2] = {{0}}, rets[1] = {{0}};
  VmLubHeld *held = user;
  VmLub *s = held->s;
  void *closure = vm_lub_held_get(held, 3);
  if (s->error || !closure)
    return 1.0f;
  args[0].p = vm_lub_from_MaterialView(s, a);
  args[1].p = vm_lub_from_MaterialView(s, b);
  if (tvm_invoke(s->vm, closure, args, 2, rets, 1) != TVM_OK) {
    vm_lub_held_fault(held, 3);
    return 1.0f;
  }
  return rets[0].f;
}
static LubWorldCallbacks3d
vm_lub_to_WorldCallbacks3d(VmLub *s, VmLub_WorldCallbacks3d *source) {
  (void)s;
  LubWorldCallbacks3d result = {0};
  if (!source)
    return result;
  if (source->f_filter) {
    if (!result.user) {
      result.user = vm_lub_held_new(s);
      result.user_release = vm_lub_held_release;
    }
    ((VmLubHeld *)result.user)->h[0] = tvm_hold(s->vm, source->f_filter);
    result.filter = vm_lub_WorldCallbacks3d_filter;
  }
  if (source->f_pre_0solve) {
    if (!result.user) {
      result.user = vm_lub_held_new(s);
      result.user_release = vm_lub_held_release;
    }
    ((VmLubHeld *)result.user)->h[1] = tvm_hold(s->vm, source->f_pre_0solve);
    result.pre_solve = vm_lub_WorldCallbacks3d_pre_solve;
  }
  if (source->f_friction) {
    if (!result.user) {
      result.user = vm_lub_held_new(s);
      result.user_release = vm_lub_held_release;
    }
    ((VmLubHeld *)result.user)->h[2] = tvm_hold(s->vm, source->f_friction);
    result.friction = vm_lub_WorldCallbacks3d_friction;
  }
  if (source->f_restitution) {
    if (!result.user) {
      result.user = vm_lub_held_new(s);
      result.user_release = vm_lub_held_release;
    }
    ((VmLubHeld *)result.user)->h[3] = tvm_hold(s->vm, source->f_restitution);
    result.restitution = vm_lub_WorldCallbacks3d_restitution;
  }
  return result;
}
static LubBeginOpts3d vm_lub_to_BeginOpts3d(VmLub *s,
                                            VmLub_BeginOpts3d *source) {
  (void)s;
  LubBeginOpts3d result = {0};
  if (!source)
    return result;
  if (source->f_prune.has) {
    result.has_prune = true;
    result.prune = source->f_prune.v;
  }
  return result;
}
static LubBodyDesc3d vm_lub_to_BodyDesc3d(VmLub *s, VmLub_BodyDesc3d *source) {
  (void)s;
  LubBodyDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_type.has) {
    result.has_type = true;
    result.type = source->f_type.v;
  }
  if (source->f_fixed_0rotation.has) {
    result.has_fixed_rotation = true;
    result.fixed_rotation = source->f_fixed_0rotation.v;
  }
  if (source->f_bullet.has) {
    result.has_bullet = true;
    result.bullet = source->f_bullet.v;
  }
  if (source->f_enabled.has) {
    result.has_enabled = true;
    result.enabled = source->f_enabled.v;
  }
  if (source->f_awake.has) {
    result.has_awake = true;
    result.awake = source->f_awake.v;
  }
  if (source->f_sleep.has) {
    result.has_sleep = true;
    result.sleep = source->f_sleep.v;
  }
  if (source->f_sleep_0threshold.has) {
    result.has_sleep_threshold = true;
    result.sleep_threshold = source->f_sleep_0threshold.v;
  }
  if (source->f_gravity_0scale.has) {
    result.has_gravity_scale = true;
    result.gravity_scale = source->f_gravity_0scale.v;
  }
  if (source->f_linear_0damping.has) {
    result.has_linear_damping = true;
    result.linear_damping = source->f_linear_0damping.v;
  }
  if (source->f_angular_0damping.has) {
    result.has_angular_damping = true;
    result.angular_damping = source->f_angular_0damping.v;
  }
  if (source->f_initial) {
    result.has_initial = true;
    result.initial = vm_lub_to_InitialState3d(s, source->f_initial);
  }
  return result;
}
static LubInitialState3d
vm_lub_to_InitialState3d(VmLub *s, VmLub_InitialState3d *source) {
  (void)s;
  LubInitialState3d result = {0};
  if (!source)
    return result;
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_z.has) {
    result.has_z = true;
    result.z = source->f_z.v;
  }
  if (source->f_quat.has) {
    result.has_quat = true;
    result.quat = source->f_quat.v;
  }
  if (source->f_euler.has) {
    result.has_euler = true;
    result.euler = source->f_euler.v;
  }
  if (source->f_vx.has) {
    result.has_vx = true;
    result.vx = source->f_vx.v;
  }
  if (source->f_vy.has) {
    result.has_vy = true;
    result.vy = source->f_vy.v;
  }
  if (source->f_vz.has) {
    result.has_vz = true;
    result.vz = source->f_vz.v;
  }
  if (source->f_wx.has) {
    result.has_wx = true;
    result.wx = source->f_wx.v;
  }
  if (source->f_wy.has) {
    result.has_wy = true;
    result.wy = source->f_wy.v;
  }
  if (source->f_wz.has) {
    result.has_wz = true;
    result.wz = source->f_wz.v;
  }
  if (source->f_awake.has) {
    result.has_awake = true;
    result.awake = source->f_awake.v;
  }
  return result;
}
static LubSphereDesc3d vm_lub_to_SphereDesc3d(VmLub *s,
                                              VmLub_SphereDesc3d *source) {
  (void)s;
  LubSphereDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  result.r = source->f_r;
  if (source->f_offset.has) {
    result.has_offset = true;
    result.offset = source->f_offset.v;
  }
  return result;
}
static LubFilterDesc3d vm_lub_to_FilterDesc3d(VmLub *s,
                                              VmLub_FilterDesc3d *source) {
  (void)s;
  LubFilterDesc3d result = {0};
  if (!source)
    return result;
  result.has_category_bits =
      vm_lub_bits(s, source->f_category_0bits, &result.category_bits);
  result.has_mask_bits =
      vm_lub_bits(s, source->f_mask_0bits, &result.mask_bits);
  if (source->f_group.has) {
    result.has_group = true;
    result.group = source->f_group.v;
  }
  return result;
}
static LubBoxDesc3d vm_lub_to_BoxDesc3d(VmLub *s, VmLub_BoxDesc3d *source) {
  (void)s;
  LubBoxDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  result.hx = source->f_hx;
  result.hy = source->f_hy;
  result.hz = source->f_hz;
  if (source->f_offset.has) {
    result.has_offset = true;
    result.offset = source->f_offset.v;
  }
  if (source->f_quat.has) {
    result.has_quat = true;
    result.quat = source->f_quat.v;
  }
  return result;
}
static LubCapsuleDesc3d vm_lub_to_CapsuleDesc3d(VmLub *s,
                                                VmLub_CapsuleDesc3d *source) {
  (void)s;
  LubCapsuleDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  result.a = source->f_a;
  result.b = source->f_b;
  result.r = source->f_r;
  return result;
}
static LubCylinderDesc3d
vm_lub_to_CylinderDesc3d(VmLub *s, VmLub_CylinderDesc3d *source) {
  (void)s;
  LubCylinderDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  result.height = source->f_height;
  result.radius = source->f_radius;
  if (source->f_sides.has) {
    result.has_sides = true;
    result.sides = source->f_sides.v;
  }
  if (source->f_y_0offset.has) {
    result.has_y_offset = true;
    result.y_offset = source->f_y_0offset.v;
  }
  return result;
}
static LubConeDesc3d vm_lub_to_ConeDesc3d(VmLub *s, VmLub_ConeDesc3d *source) {
  (void)s;
  LubConeDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  result.height = source->f_height;
  result.radius1 = source->f_radius1;
  if (source->f_radius2.has) {
    result.has_radius2 = true;
    result.radius2 = source->f_radius2.v;
  }
  if (source->f_slices.has) {
    result.has_slices = true;
    result.slices = source->f_slices.v;
  }
  return result;
}
static LubHullDesc3d vm_lub_to_HullDesc3d(VmLub *s, VmLub_HullDesc3d *source) {
  (void)s;
  LubHullDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  if (source->f_points) {
    result.points_count = tvm_list_count(source->f_points);
    result.points = tvm_list_data(source->f_points);
  }
  if (source->f_max_0vertices.has) {
    result.has_max_vertices = true;
    result.max_vertices = source->f_max_0vertices.v;
  }
  return result;
}
static LubMeshDesc3d vm_lub_to_MeshDesc3d(VmLub *s, VmLub_MeshDesc3d *source) {
  (void)s;
  LubMeshDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  if (source->f_positions) {
    result.positions_count = tvm_list_count(source->f_positions);
    result.positions = tvm_list_data(source->f_positions);
  }
  if (source->f_indices) {
    result.indices_count = tvm_list_count(source->f_indices);
    result.indices = tvm_list_data(source->f_indices);
  }
  if (source->f_scale.has) {
    result.has_scale = true;
    result.scale = source->f_scale.v;
  }
  if (source->f_weld_0vertices.has) {
    result.has_weld_vertices = true;
    result.weld_vertices = source->f_weld_0vertices.v;
  }
  if (source->f_weld_0tolerance.has) {
    result.has_weld_tolerance = true;
    result.weld_tolerance = source->f_weld_0tolerance.v;
  }
  if (source->f_use_0median_0split.has) {
    result.has_use_median_split = true;
    result.use_median_split = source->f_use_0median_0split.v;
  }
  if (source->f_identify_0edges.has) {
    result.has_identify_edges = true;
    result.identify_edges = source->f_identify_0edges.v;
  }
  if (source->f_materials) {
    result.materials = vm_lub_to_SurfaceMaterial3d_list(
        s, source->f_materials, &result.materials_count);
  }
  if (source->f_material_0indices) {
    result.material_indices_count = tvm_list_count(source->f_material_0indices);
    result.material_indices = tvm_list_data(source->f_material_0indices);
  }
  return result;
}
static LubSurfaceMaterial3d
vm_lub_to_SurfaceMaterial3d(VmLub *s, VmLub_SurfaceMaterial3d *source) {
  (void)s;
  LubSurfaceMaterial3d result = {0};
  if (!source)
    return result;
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  return result;
}
static LubHeightFieldDesc3d
vm_lub_to_HeightFieldDesc3d(VmLub *s, VmLub_HeightFieldDesc3d *source) {
  (void)s;
  LubHeightFieldDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  if (source->f_heights) {
    result.heights_count = tvm_list_count(source->f_heights);
    result.heights = tvm_list_data(source->f_heights);
  }
  result.x_count = source->f_x_0count;
  result.z_count = source->f_z_0count;
  if (source->f_cell_0width.has) {
    result.has_cell_width = true;
    result.cell_width = source->f_cell_0width.v;
  }
  if (source->f_scale.has) {
    result.has_scale = true;
    result.scale = source->f_scale.v;
  }
  if (source->f_min_0height.has) {
    result.has_min_height = true;
    result.min_height = source->f_min_0height.v;
  }
  if (source->f_max_0height.has) {
    result.has_max_height = true;
    result.max_height = source->f_max_0height.v;
  }
  if (source->f_clockwise_0winding.has) {
    result.has_clockwise_winding = true;
    result.clockwise_winding = source->f_clockwise_0winding.v;
  }
  return result;
}
static LubCompoundDesc3d
vm_lub_to_CompoundDesc3d(VmLub *s, VmLub_CompoundDesc3d *source) {
  (void)s;
  LubCompoundDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.tag = vm_lub_str(source->f_tag);
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sensor.has) {
    result.has_sensor = true;
    result.sensor = source->f_sensor.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  if (source->f_children) {
    result.children = vm_lub_to_CompoundChild3d_list(s, source->f_children,
                                                     &result.children_count);
  }
  return result;
}
static LubCompoundChild3d
vm_lub_to_CompoundChild3d(VmLub *s, VmLub_CompoundChild3d *source) {
  (void)s;
  LubCompoundChild3d result = {0};
  if (!source)
    return result;
  if (source->f_pose) {
    result.has_pose = true;
    result.pose = vm_lub_to_FrameDesc3d(s, source->f_pose);
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  if (source->f_sphere) {
    result.has_sphere = true;
    result.sphere = vm_lub_to_CompoundSphere3d(s, source->f_sphere);
  }
  if (source->f_box) {
    result.has_box = true;
    result.box = vm_lub_to_CompoundBox3d(s, source->f_box);
  }
  if (source->f_capsule) {
    result.has_capsule = true;
    result.capsule = vm_lub_to_CompoundCapsule3d(s, source->f_capsule);
  }
  return result;
}
static LubFrameDesc3d vm_lub_to_FrameDesc3d(VmLub *s,
                                            VmLub_FrameDesc3d *source) {
  (void)s;
  LubFrameDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_z.has) {
    result.has_z = true;
    result.z = source->f_z.v;
  }
  if (source->f_quat.has) {
    result.has_quat = true;
    result.quat = source->f_quat.v;
  }
  if (source->f_euler.has) {
    result.has_euler = true;
    result.euler = source->f_euler.v;
  }
  return result;
}
static LubCompoundSphere3d
vm_lub_to_CompoundSphere3d(VmLub *s, VmLub_CompoundSphere3d *source) {
  (void)s;
  LubCompoundSphere3d result = {0};
  if (!source)
    return result;
  result.r = source->f_r;
  if (source->f_center.has) {
    result.has_center = true;
    result.center = source->f_center.v;
  }
  return result;
}
static LubCompoundBox3d vm_lub_to_CompoundBox3d(VmLub *s,
                                                VmLub_CompoundBox3d *source) {
  (void)s;
  LubCompoundBox3d result = {0};
  if (!source)
    return result;
  result.hx = source->f_hx;
  result.hy = source->f_hy;
  result.hz = source->f_hz;
  return result;
}
static LubCompoundCapsule3d
vm_lub_to_CompoundCapsule3d(VmLub *s, VmLub_CompoundCapsule3d *source) {
  (void)s;
  LubCompoundCapsule3d result = {0};
  if (!source)
    return result;
  result.a = source->f_a;
  result.b = source->f_b;
  result.r = source->f_r;
  return result;
}
static LubJointDesc3d vm_lub_to_JointDesc3d(VmLub *s,
                                            VmLub_JointDesc3d *source) {
  (void)s;
  LubJointDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_version.has) {
    result.has_version = true;
    result.version = source->f_version.v;
  }
  if (source->f_type.has) {
    result.has_type = true;
    result.type = source->f_type.v;
  }
  result.body_a =
      (source->f_body_0a ? (int32_t)source->f_body_0a->host_value : 0);
  result.body_b =
      (source->f_body_0b ? (int32_t)source->f_body_0b->host_value : 0);
  if (source->f_anchor_0a.has) {
    result.has_anchor_a = true;
    result.anchor_a = source->f_anchor_0a.v;
  }
  if (source->f_anchor_0b.has) {
    result.has_anchor_b = true;
    result.anchor_b = source->f_anchor_0b.v;
  }
  if (source->f_axis.has) {
    result.has_axis = true;
    result.axis = source->f_axis.v;
  }
  if (source->f_frame_0a) {
    result.has_frame_a = true;
    result.frame_a = vm_lub_to_FrameDesc3d(s, source->f_frame_0a);
  }
  if (source->f_frame_0b) {
    result.has_frame_b = true;
    result.frame_b = vm_lub_to_FrameDesc3d(s, source->f_frame_0b);
  }
  if (source->f_collide_0connected.has) {
    result.has_collide_connected = true;
    result.collide_connected = source->f_collide_0connected.v;
  }
  if (source->f_force_0threshold.has) {
    result.has_force_threshold = true;
    result.force_threshold = source->f_force_0threshold.v;
  }
  if (source->f_torque_0threshold.has) {
    result.has_torque_threshold = true;
    result.torque_threshold = source->f_torque_0threshold.v;
  }
  if (source->f_constraint_0hertz.has) {
    result.has_constraint_hertz = true;
    result.constraint_hertz = source->f_constraint_0hertz.v;
  }
  if (source->f_constraint_0damping_0ratio.has) {
    result.has_constraint_damping_ratio = true;
    result.constraint_damping_ratio = source->f_constraint_0damping_0ratio.v;
  }
  if (source->f_length.has) {
    result.has_length = true;
    result.length = source->f_length.v;
  }
  if (source->f_min_0length.has) {
    result.has_min_length = true;
    result.min_length = source->f_min_0length.v;
  }
  if (source->f_max_0length.has) {
    result.has_max_length = true;
    result.max_length = source->f_max_0length.v;
  }
  if (source->f_lower.has) {
    result.has_lower = true;
    result.lower = source->f_lower.v;
  }
  if (source->f_upper.has) {
    result.has_upper = true;
    result.upper = source->f_upper.v;
  }
  if (source->f_hertz.has) {
    result.has_hertz = true;
    result.hertz = source->f_hertz.v;
  }
  if (source->f_damping_0ratio.has) {
    result.has_damping_ratio = true;
    result.damping_ratio = source->f_damping_0ratio.v;
  }
  if (source->f_linear_0hertz.has) {
    result.has_linear_hertz = true;
    result.linear_hertz = source->f_linear_0hertz.v;
  }
  if (source->f_angular_0hertz.has) {
    result.has_angular_hertz = true;
    result.angular_hertz = source->f_angular_0hertz.v;
  }
  if (source->f_linear_0damping_0ratio.has) {
    result.has_linear_damping_ratio = true;
    result.linear_damping_ratio = source->f_linear_0damping_0ratio.v;
  }
  if (source->f_angular_0damping_0ratio.has) {
    result.has_angular_damping_ratio = true;
    result.angular_damping_ratio = source->f_angular_0damping_0ratio.v;
  }
  if (source->f_max_0force.has) {
    result.has_max_force = true;
    result.max_force = source->f_max_0force.v;
  }
  if (source->f_max_0torque.has) {
    result.has_max_torque = true;
    result.max_torque = source->f_max_0torque.v;
  }
  if (source->f_max_0velocity_0force.has) {
    result.has_max_velocity_force = true;
    result.max_velocity_force = source->f_max_0velocity_0force.v;
  }
  if (source->f_max_0velocity_0torque.has) {
    result.has_max_velocity_torque = true;
    result.max_velocity_torque = source->f_max_0velocity_0torque.v;
  }
  if (source->f_max_0spring_0force.has) {
    result.has_max_spring_force = true;
    result.max_spring_force = source->f_max_0spring_0force.v;
  }
  if (source->f_max_0spring_0torque.has) {
    result.has_max_spring_torque = true;
    result.max_spring_torque = source->f_max_0spring_0torque.v;
  }
  if (source->f_motor_0speed.has) {
    result.has_motor_speed = true;
    result.motor_speed = source->f_motor_0speed.v;
  }
  if (source->f_target_0angle.has) {
    result.has_target_angle = true;
    result.target_angle = source->f_target_0angle.v;
  }
  if (source->f_target_0translation.has) {
    result.has_target_translation = true;
    result.target_translation = source->f_target_0translation.v;
  }
  if (source->f_target_0rotation.has) {
    result.has_target_rotation = true;
    result.target_rotation = source->f_target_0rotation.v;
  }
  if (source->f_linear_0velocity.has) {
    result.has_linear_velocity = true;
    result.linear_velocity = source->f_linear_0velocity.v;
  }
  if (source->f_angular_0velocity.has) {
    result.has_angular_velocity = true;
    result.angular_velocity = source->f_angular_0velocity.v;
  }
  if (source->f_motor_0velocity.has) {
    result.has_motor_velocity = true;
    result.motor_velocity = source->f_motor_0velocity.v;
  }
  if (source->f_enable_0spring.has) {
    result.has_enable_spring = true;
    result.enable_spring = source->f_enable_0spring.v;
  }
  if (source->f_enable_0limit.has) {
    result.has_enable_limit = true;
    result.enable_limit = source->f_enable_0limit.v;
  }
  if (source->f_enable_0motor.has) {
    result.has_enable_motor = true;
    result.enable_motor = source->f_enable_0motor.v;
  }
  if (source->f_cone_0angle.has) {
    result.has_cone_angle = true;
    result.cone_angle = source->f_cone_0angle.v;
  }
  if (source->f_enable_0cone_0limit.has) {
    result.has_enable_cone_limit = true;
    result.enable_cone_limit = source->f_enable_0cone_0limit.v;
  }
  if (source->f_enable_0twist_0limit.has) {
    result.has_enable_twist_limit = true;
    result.enable_twist_limit = source->f_enable_0twist_0limit.v;
  }
  if (source->f_lower_0twist_0angle.has) {
    result.has_lower_twist_angle = true;
    result.lower_twist_angle = source->f_lower_0twist_0angle.v;
  }
  if (source->f_upper_0twist_0angle.has) {
    result.has_upper_twist_angle = true;
    result.upper_twist_angle = source->f_upper_0twist_0angle.v;
  }
  if (source->f_lock_0linear_0x.has) {
    result.has_lock_linear_x = true;
    result.lock_linear_x = source->f_lock_0linear_0x.v;
  }
  if (source->f_lock_0linear_0y.has) {
    result.has_lock_linear_y = true;
    result.lock_linear_y = source->f_lock_0linear_0y.v;
  }
  if (source->f_lock_0linear_0z.has) {
    result.has_lock_linear_z = true;
    result.lock_linear_z = source->f_lock_0linear_0z.v;
  }
  if (source->f_lock_0angular_0x_0y.has) {
    result.has_lock_angular_x_y = true;
    result.lock_angular_x_y = source->f_lock_0angular_0x_0y.v;
  }
  if (source->f_spring) {
    result.has_spring = true;
    result.spring = vm_lub_to_JointSpringDesc3d(s, source->f_spring);
  }
  if (source->f_limit) {
    result.has_limit = true;
    result.limit = vm_lub_to_JointLimitDesc3d(s, source->f_limit);
  }
  if (source->f_motor) {
    result.has_motor = true;
    result.motor = vm_lub_to_JointMotorDesc3d(s, source->f_motor);
  }
  return result;
}
static LubJointSpringDesc3d
vm_lub_to_JointSpringDesc3d(VmLub *s, VmLub_JointSpringDesc3d *source) {
  (void)s;
  LubJointSpringDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_enabled.has) {
    result.has_enabled = true;
    result.enabled = source->f_enabled.v;
  }
  if (source->f_hertz.has) {
    result.has_hertz = true;
    result.hertz = source->f_hertz.v;
  }
  if (source->f_damping_0ratio.has) {
    result.has_damping_ratio = true;
    result.damping_ratio = source->f_damping_0ratio.v;
  }
  if (source->f_linear_0hertz.has) {
    result.has_linear_hertz = true;
    result.linear_hertz = source->f_linear_0hertz.v;
  }
  if (source->f_linear_0damping_0ratio.has) {
    result.has_linear_damping_ratio = true;
    result.linear_damping_ratio = source->f_linear_0damping_0ratio.v;
  }
  if (source->f_angular_0hertz.has) {
    result.has_angular_hertz = true;
    result.angular_hertz = source->f_angular_0hertz.v;
  }
  if (source->f_angular_0damping_0ratio.has) {
    result.has_angular_damping_ratio = true;
    result.angular_damping_ratio = source->f_angular_0damping_0ratio.v;
  }
  if (source->f_max_0torque.has) {
    result.has_max_torque = true;
    result.max_torque = source->f_max_0torque.v;
  }
  return result;
}
static LubJointLimitDesc3d
vm_lub_to_JointLimitDesc3d(VmLub *s, VmLub_JointLimitDesc3d *source) {
  (void)s;
  LubJointLimitDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_enabled.has) {
    result.has_enabled = true;
    result.enabled = source->f_enabled.v;
  }
  if (source->f_lower.has) {
    result.has_lower = true;
    result.lower = source->f_lower.v;
  }
  if (source->f_upper.has) {
    result.has_upper = true;
    result.upper = source->f_upper.v;
  }
  if (source->f_min_0length.has) {
    result.has_min_length = true;
    result.min_length = source->f_min_0length.v;
  }
  if (source->f_max_0length.has) {
    result.has_max_length = true;
    result.max_length = source->f_max_0length.v;
  }
  if (source->f_cone_0angle.has) {
    result.has_cone_angle = true;
    result.cone_angle = source->f_cone_0angle.v;
  }
  if (source->f_lower_0twist_0angle.has) {
    result.has_lower_twist_angle = true;
    result.lower_twist_angle = source->f_lower_0twist_0angle.v;
  }
  if (source->f_upper_0twist_0angle.has) {
    result.has_upper_twist_angle = true;
    result.upper_twist_angle = source->f_upper_0twist_0angle.v;
  }
  return result;
}
static LubJointMotorDesc3d
vm_lub_to_JointMotorDesc3d(VmLub *s, VmLub_JointMotorDesc3d *source) {
  (void)s;
  LubJointMotorDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_enabled.has) {
    result.has_enabled = true;
    result.enabled = source->f_enabled.v;
  }
  if (source->f_speed.has) {
    result.has_speed = true;
    result.speed = source->f_speed.v;
  }
  if (source->f_max_0force.has) {
    result.has_max_force = true;
    result.max_force = source->f_max_0force.v;
  }
  if (source->f_max_0torque.has) {
    result.has_max_torque = true;
    result.max_torque = source->f_max_0torque.v;
  }
  if (source->f_velocity.has) {
    result.has_velocity = true;
    result.velocity = source->f_velocity.v;
  }
  if (source->f_linear_0velocity.has) {
    result.has_linear_velocity = true;
    result.linear_velocity = source->f_linear_0velocity.v;
  }
  if (source->f_angular_0velocity.has) {
    result.has_angular_velocity = true;
    result.angular_velocity = source->f_angular_0velocity.v;
  }
  if (source->f_max_0velocity_0force.has) {
    result.has_max_velocity_force = true;
    result.max_velocity_force = source->f_max_0velocity_0force.v;
  }
  if (source->f_max_0velocity_0torque.has) {
    result.has_max_velocity_torque = true;
    result.max_velocity_torque = source->f_max_0velocity_0torque.v;
  }
  return result;
}
static LubJointTargetDesc3d
vm_lub_to_JointTargetDesc3d(VmLub *s, VmLub_JointTargetDesc3d *source) {
  (void)s;
  LubJointTargetDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_translation.has) {
    result.has_translation = true;
    result.translation = source->f_translation.v;
  }
  if (source->f_angle.has) {
    result.has_angle = true;
    result.angle = source->f_angle.v;
  }
  if (source->f_steering_0angle.has) {
    result.has_steering_angle = true;
    result.steering_angle = source->f_steering_0angle.v;
  }
  if (source->f_quat.has) {
    result.has_quat = true;
    result.quat = source->f_quat.v;
  }
  if (source->f_euler.has) {
    result.has_euler = true;
    result.euler = source->f_euler.v;
  }
  if (source->f_linear_0velocity.has) {
    result.has_linear_velocity = true;
    result.linear_velocity = source->f_linear_0velocity.v;
  }
  if (source->f_angular_0velocity.has) {
    result.has_angular_velocity = true;
    result.angular_velocity = source->f_angular_0velocity.v;
  }
  return result;
}
static LubMoverDesc3d vm_lub_to_MoverDesc3d(VmLub *s,
                                            VmLub_MoverDesc3d *source) {
  (void)s;
  LubMoverDesc3d result = {0};
  if (!source)
    return result;
  result.a = source->f_a;
  result.b = source->f_b;
  result.r = source->f_r;
  if (source->f_dx.has) {
    result.has_dx = true;
    result.dx = source->f_dx.v;
  }
  if (source->f_dy.has) {
    result.has_dy = true;
    result.dy = source->f_dy.v;
  }
  if (source->f_dz.has) {
    result.has_dz = true;
    result.dz = source->f_dz.v;
  }
  if (source->f_max_0fraction.has) {
    result.has_max_fraction = true;
    result.max_fraction = source->f_max_0fraction.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  return result;
}
static LubCommandOpts3d vm_lub_to_CommandOpts3d(VmLub *s,
                                                VmLub_CommandOpts3d *source) {
  (void)s;
  LubCommandOpts3d result = {0};
  if (!source)
    return result;
  if (source->f_wake.has) {
    result.has_wake = true;
    result.wake = source->f_wake.v;
  }
  if (source->f_point.has) {
    result.has_point = true;
    result.point = source->f_point.v;
  }
  return result;
}
static LubVelocityDesc3d
vm_lub_to_VelocityDesc3d(VmLub *s, VmLub_VelocityDesc3d *source) {
  (void)s;
  LubVelocityDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_vx.has) {
    result.has_vx = true;
    result.vx = source->f_vx.v;
  }
  if (source->f_vy.has) {
    result.has_vy = true;
    result.vy = source->f_vy.v;
  }
  if (source->f_vz.has) {
    result.has_vz = true;
    result.vz = source->f_vz.v;
  }
  if (source->f_wx.has) {
    result.has_wx = true;
    result.wx = source->f_wx.v;
  }
  if (source->f_wy.has) {
    result.has_wy = true;
    result.wy = source->f_wy.v;
  }
  if (source->f_wz.has) {
    result.has_wz = true;
    result.wz = source->f_wz.v;
  }
  return result;
}
static LubPoseDesc3d vm_lub_to_PoseDesc3d(VmLub *s, VmLub_PoseDesc3d *source) {
  (void)s;
  LubPoseDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_z.has) {
    result.has_z = true;
    result.z = source->f_z.v;
  }
  if (source->f_quat.has) {
    result.has_quat = true;
    result.quat = source->f_quat.v;
  }
  if (source->f_euler.has) {
    result.has_euler = true;
    result.euler = source->f_euler.v;
  }
  return result;
}
static LubTargetDesc3d vm_lub_to_TargetDesc3d(VmLub *s,
                                              VmLub_TargetDesc3d *source) {
  (void)s;
  LubTargetDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_z.has) {
    result.has_z = true;
    result.z = source->f_z.v;
  }
  if (source->f_quat.has) {
    result.has_quat = true;
    result.quat = source->f_quat.v;
  }
  if (source->f_euler.has) {
    result.has_euler = true;
    result.euler = source->f_euler.v;
  }
  if (source->f_time_0step.has) {
    result.has_time_step = true;
    result.time_step = source->f_time_0step.v;
  }
  if (source->f_wake.has) {
    result.has_wake = true;
    result.wake = source->f_wake.v;
  }
  return result;
}
static LubRaycastDesc3d vm_lub_to_RaycastDesc3d(VmLub *s,
                                                VmLub_RaycastDesc3d *source) {
  (void)s;
  LubRaycastDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_x.has) {
    result.has_x = true;
    result.x = source->f_x.v;
  }
  if (source->f_y.has) {
    result.has_y = true;
    result.y = source->f_y.v;
  }
  if (source->f_z.has) {
    result.has_z = true;
    result.z = source->f_z.v;
  }
  if (source->f_dx.has) {
    result.has_dx = true;
    result.dx = source->f_dx.v;
  }
  if (source->f_dy.has) {
    result.has_dy = true;
    result.dy = source->f_dy.v;
  }
  if (source->f_dz.has) {
    result.has_dz = true;
    result.dz = source->f_dz.v;
  }
  if (source->f_max_0fraction.has) {
    result.has_max_fraction = true;
    result.max_fraction = source->f_max_0fraction.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  return result;
}
static LubAabbDesc3d vm_lub_to_AabbDesc3d(VmLub *s, VmLub_AabbDesc3d *source) {
  (void)s;
  LubAabbDesc3d result = {0};
  if (!source)
    return result;
  result.min_x = source->f_min_0x;
  result.min_y = source->f_min_0y;
  result.min_z = source->f_min_0z;
  result.max_x = source->f_max_0x;
  result.max_y = source->f_max_0y;
  result.max_z = source->f_max_0z;
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  return result;
}
static LubShapeProxyDesc3d
vm_lub_to_ShapeProxyDesc3d(VmLub *s, VmLub_ShapeProxyDesc3d *source) {
  (void)s;
  LubShapeProxyDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_sphere) {
    result.has_sphere = true;
    result.sphere = vm_lub_to_SphereProxy3d(s, source->f_sphere);
  }
  if (source->f_box) {
    result.has_box = true;
    result.box = vm_lub_to_BoxProxy3d(s, source->f_box);
  }
  if (source->f_capsule) {
    result.has_capsule = true;
    result.capsule = vm_lub_to_CapsuleProxy3d(s, source->f_capsule);
  }
  if (source->f_dx.has) {
    result.has_dx = true;
    result.dx = source->f_dx.v;
  }
  if (source->f_dy.has) {
    result.has_dy = true;
    result.dy = source->f_dy.v;
  }
  if (source->f_dz.has) {
    result.has_dz = true;
    result.dz = source->f_dz.v;
  }
  if (source->f_max_0fraction.has) {
    result.has_max_fraction = true;
    result.max_fraction = source->f_max_0fraction.v;
  }
  if (source->f_filter) {
    result.has_filter = true;
    result.filter = vm_lub_to_FilterDesc3d(s, source->f_filter);
  }
  return result;
}
static LubSphereProxy3d vm_lub_to_SphereProxy3d(VmLub *s,
                                                VmLub_SphereProxy3d *source) {
  (void)s;
  LubSphereProxy3d result = {0};
  if (!source)
    return result;
  result.r = source->f_r;
  if (source->f_center.has) {
    result.has_center = true;
    result.center = source->f_center.v;
  }
  return result;
}
static LubBoxProxy3d vm_lub_to_BoxProxy3d(VmLub *s, VmLub_BoxProxy3d *source) {
  (void)s;
  LubBoxProxy3d result = {0};
  if (!source)
    return result;
  result.hx = source->f_hx;
  result.hy = source->f_hy;
  result.hz = source->f_hz;
  if (source->f_radius.has) {
    result.has_radius = true;
    result.radius = source->f_radius.v;
  }
  if (source->f_center.has) {
    result.has_center = true;
    result.center = source->f_center.v;
  }
  if (source->f_quat.has) {
    result.has_quat = true;
    result.quat = source->f_quat.v;
  }
  return result;
}
static LubCapsuleProxy3d
vm_lub_to_CapsuleProxy3d(VmLub *s, VmLub_CapsuleProxy3d *source) {
  (void)s;
  LubCapsuleProxy3d result = {0};
  if (!source)
    return result;
  result.a = source->f_a;
  result.b = source->f_b;
  result.r = source->f_r;
  return result;
}
static LubMaterialDesc3d
vm_lub_to_MaterialDesc3d(VmLub *s, VmLub_MaterialDesc3d *source) {
  (void)s;
  LubMaterialDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_density.has) {
    result.has_density = true;
    result.density = source->f_density.v;
  }
  if (source->f_friction.has) {
    result.has_friction = true;
    result.friction = source->f_friction.v;
  }
  if (source->f_restitution.has) {
    result.has_restitution = true;
    result.restitution = source->f_restitution.v;
  }
  result.material_name = vm_lub_str(source->f_material_0name);
  if (source->f_material_0id.has) {
    result.has_material_id = true;
    result.material_id = source->f_material_0id.v;
  }
  return result;
}
static LubShapeEventsDesc3d
vm_lub_to_ShapeEventsDesc3d(VmLub *s, VmLub_ShapeEventsDesc3d *source) {
  (void)s;
  LubShapeEventsDesc3d result = {0};
  if (!source)
    return result;
  if (source->f_sensor_0events.has) {
    result.has_sensor_events = true;
    result.sensor_events = source->f_sensor_0events.v;
  }
  if (source->f_contact.has) {
    result.has_contact = true;
    result.contact = source->f_contact.v;
  }
  if (source->f_pre_0solve.has) {
    result.has_pre_solve = true;
    result.pre_solve = source->f_pre_0solve.v;
  }
  if (source->f_hit.has) {
    result.has_hit = true;
    result.hit = source->f_hit.v;
  }
  return result;
}
static VmLub_XrView *vm_lub_from_XrView(VmLub *s, const LubXrView *source) {
  VmLub_XrView *result = vm_lub_new(s, &s->types[15], sizeof(*result));
  result->f_target = vm_lub_handle_TextureRef(s, source->target);
  result->f_width = source->width;
  result->f_height = source->height;
  result->f_position = vm_lub_array(s, &s->types[16], 3);
  if (result->f_position)
    memcpy(tvm_array_data(result->f_position), source->position,
           sizeof(source->position));
  result->f_orientation = vm_lub_array(s, &s->types[16], 4);
  if (result->f_orientation)
    memcpy(tvm_array_data(result->f_orientation), source->orientation,
           sizeof(source->orientation));
  result->f_view_0projection = vm_lub_array(s, &s->types[16], 16);
  if (result->f_view_0projection)
    memcpy(tvm_array_data(result->f_view_0projection), source->view_projection,
           sizeof(source->view_projection));
  return result;
}
static VmLub_XrInput *vm_lub_from_XrInput(VmLub *s, const LubXrInput *source) {
  VmLub_XrInput *result = vm_lub_new(s, &s->types[17], sizeof(*result));
  result->f_active = source->active;
  result->f_stick_0x = source->stick_x;
  result->f_stick_0y = source->stick_y;
  result->f_trigger = source->trigger;
  result->f_grip = source->grip;
  result->f_primary = source->primary;
  result->f_secondary = source->secondary;
  result->f_menu = source->menu;
  result->f_stick_0click = source->stick_click;
  result->f_pose_0valid = source->pose_valid;
  result->f_aim_0position = vm_lub_array(s, &s->types[16], 3);
  if (result->f_aim_0position)
    memcpy(tvm_array_data(result->f_aim_0position), source->aim_position,
           sizeof(source->aim_position));
  result->f_aim_0orientation = vm_lub_array(s, &s->types[16], 4);
  if (result->f_aim_0orientation)
    memcpy(tvm_array_data(result->f_aim_0orientation), source->aim_orientation,
           sizeof(source->aim_orientation));
  result->f_grip_0position = vm_lub_array(s, &s->types[16], 3);
  if (result->f_grip_0position)
    memcpy(tvm_array_data(result->f_grip_0position), source->grip_position,
           sizeof(source->grip_position));
  result->f_grip_0orientation = vm_lub_array(s, &s->types[16], 4);
  if (result->f_grip_0orientation)
    memcpy(tvm_array_data(result->f_grip_0orientation),
           source->grip_orientation, sizeof(source->grip_orientation));
  return result;
}
static VmLub_ProjectInputs *
vm_lub_from_ProjectInputs(VmLub *s, const LubProjectInputs *source) {
  VmLub_ProjectInputs *result = vm_lub_new(s, &s->types[18], sizeof(*result));
  result->f_entry = vm_lub_string(s, source->entry);
  result->f_dirs = vm_lub_string(s, source->dirs);
  result->f_sources = vm_lub_string(s, source->sources);
  result->f_refs = vm_lub_string(s, source->refs);
  return result;
}
static VmLub_AppStatus *vm_lub_from_AppStatus(VmLub *s,
                                              const LubAppStatus *source) {
  VmLub_AppStatus *result = vm_lub_new(s, &s->types[19], sizeof(*result));
  result->f_running = source->running;
  result->f_reloads = source->reloads;
  result->f_restarts = source->restarts;
  result->f_build_0error = vm_lub_string(s, source->build_error);
  result->f_reload_0notes = vm_lub_string(s, source->reload_notes);
  return result;
}
static VmLub_PickHit *vm_lub_from_PickHit(VmLub *s, const LubPickHit *source) {
  VmLub_PickHit *result = vm_lub_new(s, &s->types[20], sizeof(*result));
  result->f_draw = source->draw;
  result->f_site = vm_lub_string(s, source->site);
  result->f_self = vm_lub_string(s, source->self);
  return result;
}
static VmLub_GltfMesh *vm_lub_from_GltfMesh(VmLub *s,
                                            const LubGltfMesh *source) {
  VmLub_GltfMesh *result = vm_lub_new(s, &s->types[21], sizeof(*result));
  result->f_mesh = vm_lub_from_MeshData(s, &source->mesh);
  result->f_primitives = vm_lub_from_GltfPrimitive_list(
      s, NULL, source->primitives, source->primitives_count);
  result->f_material = source->has_material
                           ? vm_lub_from_GltfMaterial(s, &source->material)
                           : NULL;
  return result;
}
static VmLub_MeshData *vm_lub_from_MeshData(VmLub *s,
                                            const LubMeshData *source) {
  VmLub_MeshData *result = vm_lub_new(s, &s->types[22], sizeof(*result));
  result->f_positions =
      vm_lub_list(s, &s->types[23], NULL, source->positions,
                  source->positions_count, sizeof(*source->positions));
  result->f_normals =
      vm_lub_list(s, &s->types[23], NULL, source->normals,
                  source->normals_count, sizeof(*source->normals));
  result->f_indices =
      vm_lub_list(s, &s->types[24], NULL, source->indices,
                  source->indices_count, sizeof(*source->indices));
  result->f_vert_0count = source->vert_count;
  result->f_index_0count = source->index_count;
  result->f_uvs =
      (source->uvs ? vm_lub_list(s, &s->types[23], NULL, source->uvs,
                                 source->uvs_count, sizeof(*source->uvs))
                   : NULL);
  result->f_tangents =
      (source->tangents
           ? vm_lub_list(s, &s->types[23], NULL, source->tangents,
                         source->tangents_count, sizeof(*source->tangents))
           : NULL);
  result->f_bounds_0min =
      (source->bounds_min
           ? vm_lub_list(s, &s->types[23], NULL, source->bounds_min,
                         source->bounds_min_count, sizeof(*source->bounds_min))
           : NULL);
  result->f_bounds_0max =
      (source->bounds_max
           ? vm_lub_list(s, &s->types[23], NULL, source->bounds_max,
                         source->bounds_max_count, sizeof(*source->bounds_max))
           : NULL);
  result->f_cell = (VmLubOptF32){source->has_cell, source->cell};
  result->f_colors =
      (source->colors
           ? vm_lub_list(s, &s->types[23], NULL, source->colors,
                         source->colors_count, sizeof(*source->colors))
           : NULL);
  result->f_metal_0rough =
      (source->metal_rough
           ? vm_lub_list(s, &s->types[23], NULL, source->metal_rough,
                         source->metal_rough_count,
                         sizeof(*source->metal_rough))
           : NULL);
  result->f_joints =
      (source->joints
           ? vm_lub_list(s, &s->types[24], NULL, source->joints,
                         source->joints_count, sizeof(*source->joints))
           : NULL);
  result->f_weights =
      (source->weights
           ? vm_lub_list(s, &s->types[23], NULL, source->weights,
                         source->weights_count, sizeof(*source->weights))
           : NULL);
  result->f_bones =
      (source->bones ? vm_lub_from_SdfBone_list(s, NULL, source->bones,
                                                source->bones_count)
                     : NULL);
  return result;
}
static VmLub_SdfBone *vm_lub_from_SdfBone(VmLub *s, const LubSdfBone *source) {
  VmLub_SdfBone *result = vm_lub_new(s, &s->types[25], sizeof(*result));
  result->f_name = vm_lub_string(s, source->name);
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  return result;
}
static VmLub_GltfPrimitive *
vm_lub_from_GltfPrimitive(VmLub *s, const LubGltfPrimitive *source) {
  VmLub_GltfPrimitive *result = vm_lub_new(s, &s->types[26], sizeof(*result));
  result->f_mesh = vm_lub_from_MeshData(s, &source->mesh);
  result->f_material_0index = source->material_index;
  result->f_material = source->has_material
                           ? vm_lub_from_GltfMaterial(s, &source->material)
                           : NULL;
  return result;
}
static VmLub_GltfMaterial *
vm_lub_from_GltfMaterial(VmLub *s, const LubGltfMaterial *source) {
  VmLub_GltfMaterial *result = vm_lub_new(s, &s->types[27], sizeof(*result));
  result->f_base_0color_0factor = vm_lub_list(
      s, &s->types[23], NULL, source->base_color_factor,
      source->base_color_factor_count, sizeof(*source->base_color_factor));
  result->f_metallic_0factor = source->metallic_factor;
  result->f_roughness_0factor = source->roughness_factor;
  result->f_alpha_0mode = source->alpha_mode;
  result->f_alpha_0cutoff = source->alpha_cutoff;
  result->f_double_0sided = source->double_sided;
  result->f_normal_0scale = source->normal_scale;
  result->f_base_0color_0path = vm_lub_string(s, source->base_color_path);
  result->f_metallic_0roughness_0path =
      vm_lub_string(s, source->metallic_roughness_path);
  result->f_normal_0path = vm_lub_string(s, source->normal_path);
  result->f_name = vm_lub_string(s, source->name);
  return result;
}
static VmLub_FontMetrics *
vm_lub_from_FontMetrics(VmLub *s, const LubFontMetrics *source) {
  VmLub_FontMetrics *result = vm_lub_new(s, &s->types[28], sizeof(*result));
  result->f_ascent = source->ascent;
  result->f_descent = source->descent;
  result->f_line_0gap = source->line_gap;
  return result;
}
static VmLub_GlyphBitmap *
vm_lub_from_GlyphBitmap(VmLub *s, const LubGlyphBitmap *source) {
  VmLub_GlyphBitmap *result = vm_lub_new(s, &s->types[29], sizeof(*result));
  result->f_w = source->w;
  result->f_h = source->h;
  result->f_xoff = source->xoff;
  result->f_yoff = source->yoff;
  result->f_advance = source->advance;
  result->f_bytes = vm_lub_view_Bytes(s, source->bytes);
  return result;
}
static VmLub_GlyphMesh *vm_lub_from_GlyphMesh(VmLub *s,
                                              const LubGlyphMesh *source) {
  VmLub_GlyphMesh *result = vm_lub_new(s, &s->types[30], sizeof(*result));
  result->f_mesh = vm_lub_from_MeshData(s, &source->mesh);
  result->f_advance = source->advance;
  return result;
}
static VmLub_AudioInfo *vm_lub_from_AudioInfo(VmLub *s,
                                              const LubAudioInfo *source) {
  VmLub_AudioInfo *result = vm_lub_new(s, &s->types[31], sizeof(*result));
  result->f_device = source->device;
  result->f_rate = source->rate;
  result->f_voices = source->voices;
  result->f_snds = source->snds;
  return result;
}
static VmLub_TraceValue *vm_lub_from_TraceValue(VmLub *s,
                                                const LubTraceValue *source) {
  VmLub_TraceValue *result = vm_lub_new(s, &s->types[32], sizeof(*result));
  result->f_site = vm_lub_string(s, source->site);
  result->f_text = vm_lub_string(s, source->text);
  return result;
}
static VmLub_InspectNode *
vm_lub_from_InspectNode(VmLub *s, const LubInspectNode *source) {
  VmLub_InspectNode *result = vm_lub_new(s, &s->types[33], sizeof(*result));
  result->f_path = vm_lub_string(s, source->path);
  result->f_name = vm_lub_string(s, source->name);
  result->f_text = vm_lub_string(s, source->text);
  result->f_type = vm_lub_string(s, source->type);
  result->f_id = vm_lub_string(s, source->id);
  result->f_count = source->count;
  result->f_cycle = source->cycle;
  return result;
}
static VmLub_InspectInstance *
vm_lub_from_InspectInstance(VmLub *s, const LubInspectInstance *source) {
  VmLub_InspectInstance *result = vm_lub_new(s, &s->types[34], sizeof(*result));
  result->f_type = vm_lub_string(s, source->type);
  result->f_path = vm_lub_string(s, source->path);
  result->f_id = vm_lub_string(s, source->id);
  return result;
}
static VmLub_ProfileLine *
vm_lub_from_ProfileLine(VmLub *s, const LubProfileLine *source) {
  VmLub_ProfileLine *result = vm_lub_new(s, &s->types[35], sizeof(*result));
  result->f_site = vm_lub_string(s, source->site);
  result->f_ms = source->ms;
  result->f_bytes = source->bytes;
  result->f_allocs = source->allocs;
  return result;
}
static VmLub_GcPause *vm_lub_from_GcPause(VmLub *s, const LubGcPause *source) {
  VmLub_GcPause *result = vm_lub_new(s, &s->types[36], sizeof(*result));
  result->f_ms = source->ms;
  result->f_live_0kb = source->live_kb;
  return result;
}
static VmLub_KeptObject *vm_lub_from_KeptObject(VmLub *s,
                                                const LubKeptObject *source) {
  VmLub_KeptObject *result = vm_lub_new(s, &s->types[37], sizeof(*result));
  result->f_site = vm_lub_string(s, source->site);
  result->f_holder = vm_lub_string(s, source->holder);
  result->f_count = source->count;
  result->f_bytes = source->bytes;
  return result;
}
static VmLub_GpuPass *vm_lub_from_GpuPass(VmLub *s, const LubGpuPass *source) {
  VmLub_GpuPass *result = vm_lub_new(s, &s->types[38], sizeof(*result));
  result->f_site = vm_lub_string(s, source->site);
  result->f_target = vm_lub_string(s, source->target);
  result->f_ms = source->ms;
  result->f_draws = source->draws;
  return result;
}
static VmLub_ShapeView *vm_lub_from_ShapeView(VmLub *s,
                                              const LubShapeView *source) {
  VmLub_ShapeView *result = vm_lub_new(s, &s->types[39], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_shape = vm_lub_string(s, source->shape);
  result->f_tag = vm_lub_string(s, source->tag);
  result->f_chain = vm_lub_string(s, source->chain);
  result->f_segment = (VmLubOptBool){source->has_segment, source->segment};
  result->f_material_0name = vm_lub_string(s, source->material_name);
  result->f_material_0id =
      (VmLubOptI32){source->has_material_id, source->material_id};
  result->f_kind = (VmLubOptI32){source->has_kind, source->kind};
  result->f_category_0bits = !source->has_category_bits
                                 ? NULL
                                 : vm_lub_bits_string(s, source->category_bits);
  result->f_mask_0bits =
      !source->has_mask_bits ? NULL : vm_lub_bits_string(s, source->mask_bits);
  result->f_group = (VmLubOptI32){source->has_group, source->group};
  result->f_valid = source->valid;
  return result;
}
static VmLub_PreSolveContact *
vm_lub_from_PreSolveContact(VmLub *s, const LubPreSolveContact *source) {
  VmLub_PreSolveContact *result = vm_lub_new(s, &s->types[40], sizeof(*result));
  result->f_a = vm_lub_from_ShapeView(s, &source->a);
  result->f_b = vm_lub_from_ShapeView(s, &source->b);
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_rolling_0impulse = source->rolling_impulse;
  result->f_point_0count = source->point_count;
  result->f_points = vm_lub_from_ManifoldPoint_list(s, NULL, source->points,
                                                    source->points_count);
  result->f_x = (VmLubOptF32){source->has_x, source->x};
  result->f_y = (VmLubOptF32){source->has_y, source->y};
  result->f_separation =
      (VmLubOptF32){source->has_separation, source->separation};
  result->f_normal_0velocity =
      (VmLubOptF32){source->has_normal_velocity, source->normal_velocity};
  return result;
}
static VmLub_ManifoldPoint *
vm_lub_from_ManifoldPoint(VmLub *s, const LubManifoldPoint *source) {
  VmLub_ManifoldPoint *result = vm_lub_new(s, &s->types[41], sizeof(*result));
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_anchor_0a_0x = source->anchor_a_x;
  result->f_anchor_0a_0y = source->anchor_a_y;
  result->f_anchor_0b_0x = source->anchor_b_x;
  result->f_anchor_0b_0y = source->anchor_b_y;
  result->f_separation = source->separation;
  result->f_normal_0impulse = source->normal_impulse;
  result->f_tangent_0impulse = source->tangent_impulse;
  result->f_total_0normal_0impulse = source->total_normal_impulse;
  result->f_normal_0velocity = source->normal_velocity;
  result->f_id = source->id;
  result->f_persisted = source->persisted;
  return result;
}
static VmLub_MaterialView *
vm_lub_from_MaterialView(VmLub *s, const LubMaterialView *source) {
  VmLub_MaterialView *result = vm_lub_new(s, &s->types[42], sizeof(*result));
  result->f_friction = (VmLubOptF32){source->has_friction, source->friction};
  result->f_restitution =
      (VmLubOptF32){source->has_restitution, source->restitution};
  result->f_material_0id = source->material_id;
  return result;
}
static VmLub_WorldInfo *vm_lub_from_WorldInfo(VmLub *s,
                                              const LubWorldInfo *source) {
  VmLub_WorldInfo *result = vm_lub_new(s, &s->types[43], sizeof(*result));
  result->f_key = vm_lub_string(s, source->key);
  result->f_valid = source->valid;
  result->f_version = source->version;
  result->f_generation = source->generation;
  result->f_begun = source->begun;
  result->f_prune = source->prune;
  result->f_fixed_0dt = source->fixed_dt;
  result->f_substeps = source->substeps;
  result->f_max_0steps = source->max_steps;
  result->f_accumulator = source->accumulator;
  result->f_pending_0commands = source->pending_commands;
  result->f_callbacks = vm_lub_from_WorldCallbackInfo(s, &source->callbacks);
  result->f_gravity = (VmLubOpt_Vec2d){source->has_gravity, source->gravity};
  result->f_sleep = (VmLubOptBool){source->has_sleep, source->sleep};
  result->f_continuous =
      (VmLubOptBool){source->has_continuous, source->continuous};
  result->f_warm_0starting =
      (VmLubOptBool){source->has_warm_starting, source->warm_starting};
  result->f_restitution_0threshold = (VmLubOptF32){
      source->has_restitution_threshold, source->restitution_threshold};
  result->f_hit_0event_0threshold = (VmLubOptF32){
      source->has_hit_event_threshold, source->hit_event_threshold};
  result->f_maximum_0linear_0speed = (VmLubOptF32){
      source->has_maximum_linear_speed, source->maximum_linear_speed};
  result->f_awake_0body_0count =
      (VmLubOptI32){source->has_awake_body_count, source->awake_body_count};
  return result;
}
static VmLub_WorldCallbackInfo *
vm_lub_from_WorldCallbackInfo(VmLub *s, const LubWorldCallbackInfo *source) {
  VmLub_WorldCallbackInfo *result =
      vm_lub_new(s, &s->types[44], sizeof(*result));
  result->f_filter = source->filter;
  result->f_pre_0solve = source->pre_solve;
  result->f_friction = source->friction;
  result->f_restitution = source->restitution;
  return result;
}
static VmLub_JointInfo *vm_lub_from_JointInfo(VmLub *s,
                                              const LubJointInfo *source) {
  VmLub_JointInfo *result = vm_lub_new(s, &s->types[45], sizeof(*result));
  result->f_joint = vm_lub_string(s, source->joint);
  result->f_type = source->type;
  result->f_a = vm_lub_string(s, source->a);
  result->f_b = vm_lub_string(s, source->b);
  result->f_valid = source->valid;
  result->f_collide_0connected = source->collide_connected;
  result->f_force = source->force;
  result->f_torque = source->torque;
  result->f_linear_0separation = source->linear_separation;
  result->f_angular_0separation = source->angular_separation;
  result->f_local_0anchor_0a =
      (VmLubOpt_Vec2d){source->has_local_anchor_a, source->local_anchor_a};
  result->f_local_0anchor_0b =
      (VmLubOpt_Vec2d){source->has_local_anchor_b, source->local_anchor_b};
  result->f_local_0axis_0a =
      (VmLubOpt_Vec2d){source->has_local_axis_a, source->local_axis_a};
  result->f_reference_0angle =
      (VmLubOptF32){source->has_reference_angle, source->reference_angle};
  return result;
}
static VmLub_StepInfo *vm_lub_from_StepInfo(VmLub *s,
                                            const LubStepInfo *source) {
  VmLub_StepInfo *result = vm_lub_new(s, &s->types[46], sizeof(*result));
  result->f_steps = source->steps;
  result->f_commands = source->commands;
  result->f_alpha = source->alpha;
  result->f_dropped = source->dropped;
  result->f_contact_0begins = source->contact_begins;
  result->f_contact_0ends = source->contact_ends;
  result->f_contact_0hits = source->contact_hits;
  result->f_sensor_0begins = source->sensor_begins;
  result->f_sensor_0ends = source->sensor_ends;
  result->f_body_0moves = source->body_moves;
  result->f_body_0events = source->body_events;
  return result;
}
static VmLub_Pose *vm_lub_from_Pose(VmLub *s, const LubPose *source) {
  VmLub_Pose *result = vm_lub_new(s, &s->types[47], sizeof(*result));
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_angle = source->angle;
  result->f_vx = source->vx;
  result->f_vy = source->vy;
  result->f_w = source->w;
  result->f_awake = source->awake;
  result->f_enabled = source->enabled;
  result->f_sleep = source->sleep;
  result->f_sleep_0threshold = source->sleep_threshold;
  return result;
}
static VmLub_Velocity *vm_lub_from_Velocity(VmLub *s,
                                            const LubVelocity *source) {
  VmLub_Velocity *result = vm_lub_new(s, &s->types[48], sizeof(*result));
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_w = source->w;
  return result;
}
static VmLub_MassData *vm_lub_from_MassData(VmLub *s,
                                            const LubMassData *source) {
  VmLub_MassData *result = vm_lub_new(s, &s->types[49], sizeof(*result));
  result->f_mass = source->mass;
  result->f_inertia = source->inertia;
  result->f_center = source->center;
  result->f_local_0center = source->local_center;
  return result;
}
static VmLub_JointView *vm_lub_from_JointView(VmLub *s,
                                              const LubJointView *source) {
  VmLub_JointView *result = vm_lub_new(s, &s->types[50], sizeof(*result));
  result->f_joint = vm_lub_string(s, source->joint);
  result->f_type = source->type;
  result->f_a = vm_lub_string(s, source->a);
  result->f_b = vm_lub_string(s, source->b);
  result->f_valid = source->valid;
  return result;
}
static VmLub_ContactData *
vm_lub_from_ContactData(VmLub *s, const LubContactData *source) {
  VmLub_ContactData *result = vm_lub_new(s, &s->types[51], sizeof(*result));
  result->f_a = vm_lub_from_ShapeView(s, &source->a);
  result->f_b = vm_lub_from_ShapeView(s, &source->b);
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_point_0count = source->point_count;
  result->f_x = (VmLubOptF32){source->has_x, source->x};
  result->f_y = (VmLubOptF32){source->has_y, source->y};
  result->f_separation =
      (VmLubOptF32){source->has_separation, source->separation};
  return result;
}
static VmLub_ShapeRayHit *
vm_lub_from_ShapeRayHit(VmLub *s, const LubShapeRayHit *source) {
  VmLub_ShapeRayHit *result = vm_lub_new(s, &s->types[52], sizeof(*result));
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_fraction = source->fraction;
  result->f_iterations = source->iterations;
  return result;
}
static VmLub_Aabb *vm_lub_from_Aabb(VmLub *s, const LubAabb *source) {
  VmLub_Aabb *result = vm_lub_new(s, &s->types[53], sizeof(*result));
  result->f_min_0x = source->min_x;
  result->f_min_0y = source->min_y;
  result->f_max_0x = source->max_x;
  result->f_max_0y = source->max_y;
  return result;
}
static VmLub_ShapeInfo *vm_lub_from_ShapeInfo(VmLub *s,
                                              const LubShapeInfo *source) {
  VmLub_ShapeInfo *result = vm_lub_new(s, &s->types[54], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_shape = vm_lub_string(s, source->shape);
  result->f_tag = vm_lub_string(s, source->tag);
  result->f_chain = vm_lub_string(s, source->chain);
  result->f_segment = (VmLubOptBool){source->has_segment, source->segment};
  result->f_material_0name = vm_lub_string(s, source->material_name);
  result->f_material_0id =
      (VmLubOptI32){source->has_material_id, source->material_id};
  result->f_kind = (VmLubOptI32){source->has_kind, source->kind};
  result->f_category_0bits = !source->has_category_bits
                                 ? NULL
                                 : vm_lub_bits_string(s, source->category_bits);
  result->f_mask_0bits =
      !source->has_mask_bits ? NULL : vm_lub_bits_string(s, source->mask_bits);
  result->f_group = (VmLubOptI32){source->has_group, source->group};
  result->f_valid = source->valid;
  result->f_density = source->density;
  result->f_friction = source->friction;
  result->f_restitution = source->restitution;
  result->f_sensor = source->sensor;
  result->f_sensor_0events = source->sensor_events;
  result->f_contact = source->contact;
  result->f_pre_0solve = source->pre_solve;
  result->f_hit = source->hit;
  result->f_filter = vm_lub_from_FilterInfo(s, &source->filter);
  result->f_aabb = vm_lub_from_Aabb(s, &source->aabb);
  return result;
}
static VmLub_FilterInfo *vm_lub_from_FilterInfo(VmLub *s,
                                                const LubFilterInfo *source) {
  VmLub_FilterInfo *result = vm_lub_new(s, &s->types[55], sizeof(*result));
  result->f_category_0bits = vm_lub_bits_string(s, source->category_bits);
  result->f_mask_0bits = vm_lub_bits_string(s, source->mask_bits);
  result->f_group = source->group;
  return result;
}
static VmLub_ContactEvent *
vm_lub_from_ContactEvent(VmLub *s, const LubContactEvent *source) {
  VmLub_ContactEvent *result = vm_lub_new(s, &s->types[56], sizeof(*result));
  result->f_a = vm_lub_from_ShapeView(s, &source->a);
  result->f_b = vm_lub_from_ShapeView(s, &source->b);
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_point_0count = source->point_count;
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_approach_0speed =
      (VmLubOptF32){source->has_approach_speed, source->approach_speed};
  return result;
}
static VmLub_BodyEvent *vm_lub_from_BodyEvent(VmLub *s,
                                              const LubBodyEvent *source) {
  VmLub_BodyEvent *result = vm_lub_new(s, &s->types[57], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_valid = source->valid;
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_angle = source->angle;
  result->f_fell_0asleep = source->fell_asleep;
  return result;
}
static VmLub_SensorEvent *
vm_lub_from_SensorEvent(VmLub *s, const LubSensorEvent *source) {
  VmLub_SensorEvent *result = vm_lub_new(s, &s->types[58], sizeof(*result));
  result->f_sensor = vm_lub_from_ShapeView(s, &source->sensor);
  result->f_visitor = vm_lub_from_ShapeView(s, &source->visitor);
  return result;
}
static VmLub_RayHit *vm_lub_from_RayHit(VmLub *s, const LubRayHit *source) {
  VmLub_RayHit *result = vm_lub_new(s, &s->types[59], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_shape = vm_lub_string(s, source->shape);
  result->f_tag = vm_lub_string(s, source->tag);
  result->f_chain = vm_lub_string(s, source->chain);
  result->f_segment = (VmLubOptBool){source->has_segment, source->segment};
  result->f_material_0name = vm_lub_string(s, source->material_name);
  result->f_material_0id =
      (VmLubOptI32){source->has_material_id, source->material_id};
  result->f_kind = (VmLubOptI32){source->has_kind, source->kind};
  result->f_category_0bits = !source->has_category_bits
                                 ? NULL
                                 : vm_lub_bits_string(s, source->category_bits);
  result->f_mask_0bits =
      !source->has_mask_bits ? NULL : vm_lub_bits_string(s, source->mask_bits);
  result->f_group = (VmLubOptI32){source->has_group, source->group};
  result->f_valid = source->valid;
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_fraction = source->fraction;
  result->f_node_0visits =
      (VmLubOptI32){source->has_node_visits, source->node_visits};
  result->f_leaf_0visits =
      (VmLubOptI32){source->has_leaf_visits, source->leaf_visits};
  return result;
}
static VmLub_MoverCast *vm_lub_from_MoverCast(VmLub *s,
                                              const LubMoverCast *source) {
  VmLub_MoverCast *result = vm_lub_new(s, &s->types[60], sizeof(*result));
  result->f_fraction = source->fraction;
  result->f_dx = source->dx;
  result->f_dy = source->dy;
  return result;
}
static VmLub_MoverPlane *vm_lub_from_MoverPlane(VmLub *s,
                                                const LubMoverPlane *source) {
  VmLub_MoverPlane *result = vm_lub_new(s, &s->types[61], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_shape = vm_lub_string(s, source->shape);
  result->f_tag = vm_lub_string(s, source->tag);
  result->f_chain = vm_lub_string(s, source->chain);
  result->f_segment = (VmLubOptBool){source->has_segment, source->segment};
  result->f_material_0name = vm_lub_string(s, source->material_name);
  result->f_material_0id =
      (VmLubOptI32){source->has_material_id, source->material_id};
  result->f_kind = (VmLubOptI32){source->has_kind, source->kind};
  result->f_category_0bits = !source->has_category_bits
                                 ? NULL
                                 : vm_lub_bits_string(s, source->category_bits);
  result->f_mask_0bits =
      !source->has_mask_bits ? NULL : vm_lub_bits_string(s, source->mask_bits);
  result->f_group = (VmLubOptI32){source->has_group, source->group};
  result->f_valid = source->valid;
  result->f_hit = source->hit;
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_offset = source->offset;
  return result;
}
static VmLub_DebugData *vm_lub_from_DebugData(VmLub *s,
                                              const LubDebugData *source) {
  VmLub_DebugData *result = vm_lub_new(s, &s->types[62], sizeof(*result));
  result->f_segments =
      vm_lub_list(s, &s->types[23], NULL, source->segments,
                  source->segments_count, sizeof(*source->segments));
  result->f_circles =
      vm_lub_list(s, &s->types[23], NULL, source->circles,
                  source->circles_count, sizeof(*source->circles));
  result->f_capsules =
      vm_lub_list(s, &s->types[23], NULL, source->capsules,
                  source->capsules_count, sizeof(*source->capsules));
  result->f_polygons =
      vm_lub_list(s, &s->types[23], NULL, source->polygons,
                  source->polygons_count, sizeof(*source->polygons));
  result->f_points = vm_lub_list(s, &s->types[23], NULL, source->points,
                                 source->points_count, sizeof(*source->points));
  return result;
}
static VmLub_Profile *vm_lub_from_Profile(VmLub *s, const LubProfile *source) {
  VmLub_Profile *result = vm_lub_new(s, &s->types[63], sizeof(*result));
  result->f_step = source->step;
  result->f_pairs = source->pairs;
  result->f_collide = source->collide;
  result->f_solve = source->solve;
  result->f_solver_0setup = source->solver_setup;
  result->f_constraints = source->constraints;
  result->f_prepare_0constraints = source->prepare_constraints;
  result->f_integrate_0velocities = source->integrate_velocities;
  result->f_warm_0start = source->warm_start;
  result->f_solve_0impulses = source->solve_impulses;
  result->f_integrate_0positions = source->integrate_positions;
  result->f_relax_0impulses = source->relax_impulses;
  result->f_restitution = source->restitution;
  result->f_store_0impulses = source->store_impulses;
  result->f_split_0islands = source->split_islands;
  result->f_transforms = source->transforms;
  result->f_sensor_0hits = source->sensor_hits;
  result->f_joint_0events = source->joint_events;
  result->f_hit_0events = source->hit_events;
  result->f_refit = source->refit;
  result->f_bullets = source->bullets;
  result->f_sleep_0islands = source->sleep_islands;
  result->f_sensors = source->sensors;
  return result;
}
static VmLub_Counters *vm_lub_from_Counters(VmLub *s,
                                            const LubCounters *source) {
  VmLub_Counters *result = vm_lub_new(s, &s->types[64], sizeof(*result));
  result->f_body_0count = source->body_count;
  result->f_shape_0count = source->shape_count;
  result->f_contact_0count = source->contact_count;
  result->f_joint_0count = source->joint_count;
  result->f_island_0count = source->island_count;
  result->f_stack_0used = source->stack_used;
  result->f_static_0tree_0height = source->static_tree_height;
  result->f_tree_0height = source->tree_height;
  result->f_byte_0count = source->byte_count;
  result->f_task_0count = source->task_count;
  result->f_color_0counts =
      vm_lub_list(s, &s->types[24], NULL, source->color_counts,
                  source->color_counts_count, sizeof(*source->color_counts));
  return result;
}
static VmLub_ShapeView3d *
vm_lub_from_ShapeView3d(VmLub *s, const LubShapeView3d *source) {
  VmLub_ShapeView3d *result = vm_lub_new(s, &s->types[65], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_shape = vm_lub_string(s, source->shape);
  result->f_tag = vm_lub_string(s, source->tag);
  result->f_material_0name = vm_lub_string(s, source->material_name);
  result->f_material_0id =
      (VmLubOptI32){source->has_material_id, source->material_id};
  result->f_kind = (VmLubOptI32){source->has_kind, source->kind};
  result->f_category_0bits = !source->has_category_bits
                                 ? NULL
                                 : vm_lub_bits_string(s, source->category_bits);
  result->f_mask_0bits =
      !source->has_mask_bits ? NULL : vm_lub_bits_string(s, source->mask_bits);
  result->f_group = (VmLubOptI32){source->has_group, source->group};
  result->f_valid = source->valid;
  return result;
}
static VmLub_PreSolveContact3d *
vm_lub_from_PreSolveContact3d(VmLub *s, const LubPreSolveContact3d *source) {
  VmLub_PreSolveContact3d *result =
      vm_lub_new(s, &s->types[66], sizeof(*result));
  result->f_a = vm_lub_from_ShapeView3d(s, &source->a);
  result->f_b = vm_lub_from_ShapeView3d(s, &source->b);
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_nz = source->nz;
  return result;
}
static VmLub_WorldInfo3d *
vm_lub_from_WorldInfo3d(VmLub *s, const LubWorldInfo3d *source) {
  VmLub_WorldInfo3d *result = vm_lub_new(s, &s->types[67], sizeof(*result));
  result->f_key = vm_lub_string(s, source->key);
  result->f_valid = source->valid;
  result->f_version = source->version;
  result->f_generation = source->generation;
  result->f_begun = source->begun;
  result->f_prune = source->prune;
  result->f_fixed_0dt = source->fixed_dt;
  result->f_substeps = source->substeps;
  result->f_max_0steps = source->max_steps;
  result->f_accumulator = source->accumulator;
  result->f_pending_0commands = source->pending_commands;
  result->f_gravity = (VmLubOpt_Vec3d){source->has_gravity, source->gravity};
  result->f_sleep = (VmLubOptBool){source->has_sleep, source->sleep};
  result->f_continuous =
      (VmLubOptBool){source->has_continuous, source->continuous};
  result->f_warm_0starting =
      (VmLubOptBool){source->has_warm_starting, source->warm_starting};
  result->f_restitution_0threshold = (VmLubOptF32){
      source->has_restitution_threshold, source->restitution_threshold};
  result->f_hit_0event_0threshold = (VmLubOptF32){
      source->has_hit_event_threshold, source->hit_event_threshold};
  result->f_maximum_0linear_0speed = (VmLubOptF32){
      source->has_maximum_linear_speed, source->maximum_linear_speed};
  result->f_awake_0body_0count =
      (VmLubOptI32){source->has_awake_body_count, source->awake_body_count};
  return result;
}
static VmLub_JointInfo3d *
vm_lub_from_JointInfo3d(VmLub *s, const LubJointInfo3d *source) {
  VmLub_JointInfo3d *result = vm_lub_new(s, &s->types[68], sizeof(*result));
  result->f_joint = vm_lub_string(s, source->joint);
  result->f_type = source->type;
  result->f_a = vm_lub_string(s, source->a);
  result->f_b = vm_lub_string(s, source->b);
  result->f_valid = source->valid;
  result->f_collide_0connected = source->collide_connected;
  result->f_force = source->force;
  result->f_torque = source->torque;
  result->f_linear_0separation = source->linear_separation;
  result->f_angular_0separation = source->angular_separation;
  result->f_local_0frame_0a = vm_lub_from_Frame3d(s, &source->local_frame_a);
  result->f_local_0frame_0b = vm_lub_from_Frame3d(s, &source->local_frame_b);
  return result;
}
static VmLub_Frame3d *vm_lub_from_Frame3d(VmLub *s, const LubFrame3d *source) {
  VmLub_Frame3d *result = vm_lub_new(s, &s->types[69], sizeof(*result));
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  result->f_qx = source->qx;
  result->f_qy = source->qy;
  result->f_qz = source->qz;
  result->f_qw = source->qw;
  return result;
}
static VmLub_JointView3d *
vm_lub_from_JointView3d(VmLub *s, const LubJointView3d *source) {
  VmLub_JointView3d *result = vm_lub_new(s, &s->types[70], sizeof(*result));
  result->f_joint = vm_lub_string(s, source->joint);
  result->f_type = source->type;
  result->f_a = vm_lub_string(s, source->a);
  result->f_b = vm_lub_string(s, source->b);
  result->f_valid = source->valid;
  return result;
}
static VmLub_MoverCast3d *
vm_lub_from_MoverCast3d(VmLub *s, const LubMoverCast3d *source) {
  VmLub_MoverCast3d *result = vm_lub_new(s, &s->types[71], sizeof(*result));
  result->f_fraction = source->fraction;
  result->f_dx = source->dx;
  result->f_dy = source->dy;
  result->f_dz = source->dz;
  return result;
}
static VmLub_MoverPlane3d *
vm_lub_from_MoverPlane3d(VmLub *s, const LubMoverPlane3d *source) {
  VmLub_MoverPlane3d *result = vm_lub_new(s, &s->types[72], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_shape = vm_lub_string(s, source->shape);
  result->f_tag = vm_lub_string(s, source->tag);
  result->f_material_0name = vm_lub_string(s, source->material_name);
  result->f_material_0id =
      (VmLubOptI32){source->has_material_id, source->material_id};
  result->f_kind = (VmLubOptI32){source->has_kind, source->kind};
  result->f_category_0bits = !source->has_category_bits
                                 ? NULL
                                 : vm_lub_bits_string(s, source->category_bits);
  result->f_mask_0bits =
      !source->has_mask_bits ? NULL : vm_lub_bits_string(s, source->mask_bits);
  result->f_group = (VmLubOptI32){source->has_group, source->group};
  result->f_valid = source->valid;
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_nz = source->nz;
  result->f_offset = source->offset;
  result->f_plane_0count = source->plane_count;
  return result;
}
static VmLub_StepInfo3d *vm_lub_from_StepInfo3d(VmLub *s,
                                                const LubStepInfo3d *source) {
  VmLub_StepInfo3d *result = vm_lub_new(s, &s->types[73], sizeof(*result));
  result->f_steps = source->steps;
  result->f_commands = source->commands;
  result->f_alpha = source->alpha;
  result->f_dropped = source->dropped;
  result->f_contact_0begins = source->contact_begins;
  result->f_contact_0ends = source->contact_ends;
  result->f_contact_0hits = source->contact_hits;
  result->f_sensor_0begins = source->sensor_begins;
  result->f_sensor_0ends = source->sensor_ends;
  result->f_body_0moves = source->body_moves;
  result->f_body_0events = source->body_events;
  result->f_joint_0events = source->joint_events;
  return result;
}
static VmLub_Pose3d *vm_lub_from_Pose3d(VmLub *s, const LubPose3d *source) {
  VmLub_Pose3d *result = vm_lub_new(s, &s->types[74], sizeof(*result));
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  result->f_qx = source->qx;
  result->f_qy = source->qy;
  result->f_qz = source->qz;
  result->f_qw = source->qw;
  result->f_vx = source->vx;
  result->f_vy = source->vy;
  result->f_vz = source->vz;
  result->f_wx = source->wx;
  result->f_wy = source->wy;
  result->f_wz = source->wz;
  result->f_awake = source->awake;
  result->f_enabled = source->enabled;
  result->f_sleep = source->sleep;
  result->f_sleep_0threshold = source->sleep_threshold;
  return result;
}
static VmLub_Velocity3d *vm_lub_from_Velocity3d(VmLub *s,
                                                const LubVelocity3d *source) {
  VmLub_Velocity3d *result = vm_lub_new(s, &s->types[75], sizeof(*result));
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  result->f_wx = source->wx;
  result->f_wy = source->wy;
  result->f_wz = source->wz;
  return result;
}
static VmLub_MassData3d *vm_lub_from_MassData3d(VmLub *s,
                                                const LubMassData3d *source) {
  VmLub_MassData3d *result = vm_lub_new(s, &s->types[76], sizeof(*result));
  result->f_mass = source->mass;
  result->f_center = source->center;
  result->f_local_0center = source->local_center;
  result->f_inertia = vm_lub_from_Inertia3d(s, &source->inertia);
  return result;
}
static VmLub_Inertia3d *vm_lub_from_Inertia3d(VmLub *s,
                                              const LubInertia3d *source) {
  VmLub_Inertia3d *result = vm_lub_new(s, &s->types[77], sizeof(*result));
  result->f_xx = source->xx;
  result->f_yy = source->yy;
  result->f_zz = source->zz;
  result->f_xy = source->xy;
  result->f_xz = source->xz;
  result->f_yz = source->yz;
  return result;
}
static VmLub_ContactEvent3d *
vm_lub_from_ContactEvent3d(VmLub *s, const LubContactEvent3d *source) {
  VmLub_ContactEvent3d *result = vm_lub_new(s, &s->types[78], sizeof(*result));
  result->f_a = vm_lub_from_ShapeView3d(s, &source->a);
  result->f_b = vm_lub_from_ShapeView3d(s, &source->b);
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_nz = source->nz;
  result->f_point_0count = source->point_count;
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  result->f_approach_0speed =
      (VmLubOptF32){source->has_approach_speed, source->approach_speed};
  return result;
}
static VmLub_BodyEvent3d *
vm_lub_from_BodyEvent3d(VmLub *s, const LubBodyEvent3d *source) {
  VmLub_BodyEvent3d *result = vm_lub_new(s, &s->types[79], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_valid = source->valid;
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  result->f_qx = source->qx;
  result->f_qy = source->qy;
  result->f_qz = source->qz;
  result->f_qw = source->qw;
  result->f_fell_0asleep = source->fell_asleep;
  return result;
}
static VmLub_SensorEvent3d *
vm_lub_from_SensorEvent3d(VmLub *s, const LubSensorEvent3d *source) {
  VmLub_SensorEvent3d *result = vm_lub_new(s, &s->types[80], sizeof(*result));
  result->f_sensor = vm_lub_from_ShapeView3d(s, &source->sensor);
  result->f_visitor = vm_lub_from_ShapeView3d(s, &source->visitor);
  return result;
}
static VmLub_JointEvent3d *
vm_lub_from_JointEvent3d(VmLub *s, const LubJointEvent3d *source) {
  VmLub_JointEvent3d *result = vm_lub_new(s, &s->types[81], sizeof(*result));
  result->f_joint = vm_lub_string(s, source->joint);
  result->f_type = source->type;
  result->f_a = vm_lub_string(s, source->a);
  result->f_b = vm_lub_string(s, source->b);
  result->f_valid = source->valid;
  return result;
}
static VmLub_RayHit3d *vm_lub_from_RayHit3d(VmLub *s,
                                            const LubRayHit3d *source) {
  VmLub_RayHit3d *result = vm_lub_new(s, &s->types[82], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_shape = vm_lub_string(s, source->shape);
  result->f_tag = vm_lub_string(s, source->tag);
  result->f_material_0name = vm_lub_string(s, source->material_name);
  result->f_material_0id =
      (VmLubOptI32){source->has_material_id, source->material_id};
  result->f_kind = (VmLubOptI32){source->has_kind, source->kind};
  result->f_category_0bits = !source->has_category_bits
                                 ? NULL
                                 : vm_lub_bits_string(s, source->category_bits);
  result->f_mask_0bits =
      !source->has_mask_bits ? NULL : vm_lub_bits_string(s, source->mask_bits);
  result->f_group = (VmLubOptI32){source->has_group, source->group};
  result->f_valid = source->valid;
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_nz = source->nz;
  result->f_fraction = source->fraction;
  result->f_hit_0material_0id = source->hit_material_id;
  result->f_triangle_0index = source->triangle_index;
  result->f_child_0index = source->child_index;
  result->f_node_0visits =
      (VmLubOptI32){source->has_node_visits, source->node_visits};
  result->f_leaf_0visits =
      (VmLubOptI32){source->has_leaf_visits, source->leaf_visits};
  return result;
}
static VmLub_ContactData3d *
vm_lub_from_ContactData3d(VmLub *s, const LubContactData3d *source) {
  VmLub_ContactData3d *result = vm_lub_new(s, &s->types[83], sizeof(*result));
  result->f_a = vm_lub_from_ShapeView3d(s, &source->a);
  result->f_b = vm_lub_from_ShapeView3d(s, &source->b);
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_nz = source->nz;
  result->f_manifold_0count = source->manifold_count;
  result->f_point_0count = source->point_count;
  result->f_x = (VmLubOptF32){source->has_x, source->x};
  result->f_y = (VmLubOptF32){source->has_y, source->y};
  result->f_z = (VmLubOptF32){source->has_z, source->z};
  result->f_separation =
      (VmLubOptF32){source->has_separation, source->separation};
  return result;
}
static VmLub_ShapeRayHit3d *
vm_lub_from_ShapeRayHit3d(VmLub *s, const LubShapeRayHit3d *source) {
  VmLub_ShapeRayHit3d *result = vm_lub_new(s, &s->types[84], sizeof(*result));
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_z = source->z;
  result->f_nx = source->nx;
  result->f_ny = source->ny;
  result->f_nz = source->nz;
  result->f_fraction = source->fraction;
  result->f_iterations = source->iterations;
  result->f_triangle_0index = source->triangle_index;
  result->f_child_0index = source->child_index;
  return result;
}
static VmLub_Aabb3d *vm_lub_from_Aabb3d(VmLub *s, const LubAabb3d *source) {
  VmLub_Aabb3d *result = vm_lub_new(s, &s->types[85], sizeof(*result));
  result->f_min_0x = source->min_x;
  result->f_min_0y = source->min_y;
  result->f_min_0z = source->min_z;
  result->f_max_0x = source->max_x;
  result->f_max_0y = source->max_y;
  result->f_max_0z = source->max_z;
  return result;
}
static VmLub_ShapeInfo3d *
vm_lub_from_ShapeInfo3d(VmLub *s, const LubShapeInfo3d *source) {
  VmLub_ShapeInfo3d *result = vm_lub_new(s, &s->types[86], sizeof(*result));
  result->f_body = vm_lub_string(s, source->body);
  result->f_shape = vm_lub_string(s, source->shape);
  result->f_tag = vm_lub_string(s, source->tag);
  result->f_material_0name = vm_lub_string(s, source->material_name);
  result->f_material_0id =
      (VmLubOptI32){source->has_material_id, source->material_id};
  result->f_kind = (VmLubOptI32){source->has_kind, source->kind};
  result->f_category_0bits = !source->has_category_bits
                                 ? NULL
                                 : vm_lub_bits_string(s, source->category_bits);
  result->f_mask_0bits =
      !source->has_mask_bits ? NULL : vm_lub_bits_string(s, source->mask_bits);
  result->f_group = (VmLubOptI32){source->has_group, source->group};
  result->f_valid = source->valid;
  result->f_density = source->density;
  result->f_friction = source->friction;
  result->f_restitution = source->restitution;
  result->f_sensor = source->sensor;
  result->f_sensor_0events = source->sensor_events;
  result->f_contact = source->contact;
  result->f_pre_0solve = source->pre_solve;
  result->f_hit = source->hit;
  result->f_filter = vm_lub_from_FilterInfo(s, &source->filter);
  result->f_aabb = vm_lub_from_Aabb3d(s, &source->aabb);
  return result;
}
static VmLub_Profile3d *vm_lub_from_Profile3d(VmLub *s,
                                              const LubProfile3d *source) {
  VmLub_Profile3d *result = vm_lub_new(s, &s->types[87], sizeof(*result));
  result->f_step = source->step;
  result->f_pairs = source->pairs;
  result->f_collide = source->collide;
  result->f_solve = source->solve;
  result->f_solver_0setup = source->solver_setup;
  result->f_constraints = source->constraints;
  result->f_prepare_0constraints = source->prepare_constraints;
  result->f_integrate_0velocities = source->integrate_velocities;
  result->f_warm_0start = source->warm_start;
  result->f_solve_0impulses = source->solve_impulses;
  result->f_integrate_0positions = source->integrate_positions;
  result->f_relax_0impulses = source->relax_impulses;
  result->f_restitution = source->restitution;
  result->f_store_0impulses = source->store_impulses;
  result->f_split_0islands = source->split_islands;
  result->f_transforms = source->transforms;
  result->f_sensor_0hits = source->sensor_hits;
  result->f_joint_0events = source->joint_events;
  result->f_hit_0events = source->hit_events;
  result->f_refit = source->refit;
  result->f_bullets = source->bullets;
  result->f_sleep_0islands = source->sleep_islands;
  result->f_sensors = source->sensors;
  return result;
}
static VmLub_Counters3d *vm_lub_from_Counters3d(VmLub *s,
                                                const LubCounters3d *source) {
  VmLub_Counters3d *result = vm_lub_new(s, &s->types[88], sizeof(*result));
  result->f_body_0count = source->body_count;
  result->f_shape_0count = source->shape_count;
  result->f_contact_0count = source->contact_count;
  result->f_joint_0count = source->joint_count;
  result->f_island_0count = source->island_count;
  result->f_stack_0used = source->stack_used;
  result->f_arena_0capacity = source->arena_capacity;
  result->f_static_0tree_0height = source->static_tree_height;
  result->f_tree_0height = source->tree_height;
  result->f_sat_0call_0count = source->sat_call_count;
  result->f_sat_0cache_0hit_0count = source->sat_cache_hit_count;
  result->f_byte_0count = source->byte_count;
  result->f_task_0count = source->task_count;
  result->f_awake_0contact_0count = source->awake_contact_count;
  result->f_recycled_0contact_0count = source->recycled_contact_count;
  result->f_distance_0iterations = source->distance_iterations;
  result->f_push_0back_0iterations = source->push_back_iterations;
  result->f_root_0iterations = source->root_iterations;
  result->f_color_0counts =
      vm_lub_list(s, &s->types[24], NULL, source->color_counts,
                  source->color_counts_count, sizeof(*source->color_counts));
  result->f_manifold_0counts = vm_lub_list(
      s, &s->types[24], NULL, source->manifold_counts,
      source->manifold_counts_count, sizeof(*source->manifold_counts));
  return result;
}
static VmLub_EventData *vm_lub_from_EventData(VmLub *s,
                                              const LubEventData *source) {
  VmLub_EventData *result = vm_lub_new(s, &s->types[89], sizeof(*result));
  result->f_kind = source->kind;
  result->f_key = source->key;
  result->f_mods = source->mods;
  result->f_typed = source->typed;
  result->f_plain = source->plain;
  result->f_button = source->button;
  result->f_x = source->x;
  result->f_y = source->y;
  result->f_dx = source->dx;
  result->f_dy = source->dy;
  return result;
}
static LubSdfBone *vm_lub_to_SdfBone_list(VmLub *s, void *source,
                                          int32_t *count) {
  *count = tvm_list_count(source);
  LubSdfBone *items = vm_lub_alloc(s, (size_t)*count * sizeof(*items));
  for (int i = 0; i < *count; i++)
    items[i] =
        vm_lub_to_SdfBone(s, ((VmLub_SdfBone **)tvm_list_data(source))[i]);
  return items;
}
static LubSdfNodeDesc *vm_lub_to_SdfNodeDesc_list(VmLub *s, void *source,
                                                  int32_t *count) {
  *count = tvm_list_count(source);
  LubSdfNodeDesc *items = vm_lub_alloc(s, (size_t)*count * sizeof(*items));
  for (int i = 0; i < *count; i++)
    items[i] = vm_lub_to_SdfNodeDesc(
        s, ((VmLub_SdfNodeDesc **)tvm_list_data(source))[i]);
  return items;
}
static LubChainMaterial *vm_lub_to_ChainMaterial_list(VmLub *s, void *source,
                                                      int32_t *count) {
  *count = tvm_list_count(source);
  LubChainMaterial *items = vm_lub_alloc(s, (size_t)*count * sizeof(*items));
  for (int i = 0; i < *count; i++)
    items[i] = vm_lub_to_ChainMaterial(
        s, ((VmLub_ChainMaterial **)tvm_list_data(source))[i]);
  return items;
}
static LubSurfaceMaterial3d *
vm_lub_to_SurfaceMaterial3d_list(VmLub *s, void *source, int32_t *count) {
  *count = tvm_list_count(source);
  LubSurfaceMaterial3d *items =
      vm_lub_alloc(s, (size_t)*count * sizeof(*items));
  for (int i = 0; i < *count; i++)
    items[i] = vm_lub_to_SurfaceMaterial3d(
        s, ((VmLub_SurfaceMaterial3d **)tvm_list_data(source))[i]);
  return items;
}
static LubCompoundChild3d *
vm_lub_to_CompoundChild3d_list(VmLub *s, void *source, int32_t *count) {
  *count = tvm_list_count(source);
  LubCompoundChild3d *items = vm_lub_alloc(s, (size_t)*count * sizeof(*items));
  for (int i = 0; i < *count; i++)
    items[i] = vm_lub_to_CompoundChild3d(
        s, ((VmLub_CompoundChild3d **)tvm_list_data(source))[i]);
  return items;
}
static void *vm_lub_from_SdfBone_list(VmLub *s, void *list,
                                      const LubSdfBone *source, int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[90]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_SdfBone(s, &source[i]);
  return list;
}
static void *vm_lub_from_GltfPrimitive_list(VmLub *s, void *list,
                                            const LubGltfPrimitive *source,
                                            int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[91]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_GltfPrimitive(s, &source[i]);
  return list;
}
static void *vm_lub_from_TraceValue_list(VmLub *s, void *list,
                                         const LubTraceValue *source,
                                         int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[92]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_TraceValue(s, &source[i]);
  return list;
}
static void *vm_lub_from_InspectNode_list(VmLub *s, void *list,
                                          const LubInspectNode *source,
                                          int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[93]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_InspectNode(s, &source[i]);
  return list;
}
static void *vm_lub_from_InspectInstance_list(VmLub *s, void *list,
                                              const LubInspectInstance *source,
                                              int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[94]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_InspectInstance(s, &source[i]);
  return list;
}
static void *vm_lub_from_ProfileLine_list(VmLub *s, void *list,
                                          const LubProfileLine *source,
                                          int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[95]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_ProfileLine(s, &source[i]);
  return list;
}
static void *vm_lub_from_GcPause_list(VmLub *s, void *list,
                                      const LubGcPause *source, int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[96]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_GcPause(s, &source[i]);
  return list;
}
static void *vm_lub_from_KeptObject_list(VmLub *s, void *list,
                                         const LubKeptObject *source,
                                         int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[97]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_KeptObject(s, &source[i]);
  return list;
}
static void *vm_lub_from_GpuPass_list(VmLub *s, void *list,
                                      const LubGpuPass *source, int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[98]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_GpuPass(s, &source[i]);
  return list;
}
static void *vm_lub_from_ManifoldPoint_list(VmLub *s, void *list,
                                            const LubManifoldPoint *source,
                                            int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[99]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_ManifoldPoint(s, &source[i]);
  return list;
}
static void *vm_lub_from_ShapeView_list(VmLub *s, void *list,
                                        const LubShapeView *source,
                                        int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[100]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_ShapeView(s, &source[i]);
  return list;
}
static void *vm_lub_from_JointView_list(VmLub *s, void *list,
                                        const LubJointView *source,
                                        int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[101]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_JointView(s, &source[i]);
  return list;
}
static void *vm_lub_from_ContactData_list(VmLub *s, void *list,
                                          const LubContactData *source,
                                          int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[102]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_ContactData(s, &source[i]);
  return list;
}
static void *vm_lub_from_ContactEvent_list(VmLub *s, void *list,
                                           const LubContactEvent *source,
                                           int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[103]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_ContactEvent(s, &source[i]);
  return list;
}
static void *vm_lub_from_BodyEvent_list(VmLub *s, void *list,
                                        const LubBodyEvent *source,
                                        int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[104]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_BodyEvent(s, &source[i]);
  return list;
}
static void *vm_lub_from_SensorEvent_list(VmLub *s, void *list,
                                          const LubSensorEvent *source,
                                          int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[105]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_SensorEvent(s, &source[i]);
  return list;
}
static void *vm_lub_from_RayHit_list(VmLub *s, void *list,
                                     const LubRayHit *source, int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[106]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_RayHit(s, &source[i]);
  return list;
}
static void *vm_lub_from_MoverPlane_list(VmLub *s, void *list,
                                         const LubMoverPlane *source,
                                         int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[107]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_MoverPlane(s, &source[i]);
  return list;
}
static void *vm_lub_from_JointView3d_list(VmLub *s, void *list,
                                          const LubJointView3d *source,
                                          int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[108]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_JointView3d(s, &source[i]);
  return list;
}
static void *vm_lub_from_MoverPlane3d_list(VmLub *s, void *list,
                                           const LubMoverPlane3d *source,
                                           int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[109]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_MoverPlane3d(s, &source[i]);
  return list;
}
static void *vm_lub_from_ContactEvent3d_list(VmLub *s, void *list,
                                             const LubContactEvent3d *source,
                                             int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[110]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_ContactEvent3d(s, &source[i]);
  return list;
}
static void *vm_lub_from_BodyEvent3d_list(VmLub *s, void *list,
                                          const LubBodyEvent3d *source,
                                          int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[111]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_BodyEvent3d(s, &source[i]);
  return list;
}
static void *vm_lub_from_SensorEvent3d_list(VmLub *s, void *list,
                                            const LubSensorEvent3d *source,
                                            int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[112]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_SensorEvent3d(s, &source[i]);
  return list;
}
static void *vm_lub_from_JointEvent3d_list(VmLub *s, void *list,
                                           const LubJointEvent3d *source,
                                           int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[113]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_JointEvent3d(s, &source[i]);
  return list;
}
static void *vm_lub_from_RayHit3d_list(VmLub *s, void *list,
                                       const LubRayHit3d *source,
                                       int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[114]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_RayHit3d(s, &source[i]);
  return list;
}
static void *vm_lub_from_ShapeView3d_list(VmLub *s, void *list,
                                          const LubShapeView3d *source,
                                          int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[115]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_ShapeView3d(s, &source[i]);
  return list;
}
static void *vm_lub_from_ContactData3d_list(VmLub *s, void *list,
                                            const LubContactData3d *source,
                                            int32_t count) {
  if (!list)
    list = vm_lub_list_new(s, &s->types[116]);
  if (!list)
    return NULL;
  int32_t base = tvm_list_count(list);
  if (!tvm_list_resize(s->vm, list, base + count)) {
    vm_lub_fail(s, "allocation-overflow");
    return list;
  }
  for (int i = 0; i < count; i++)
    ((void **)tvm_list_data(list))[base + i] =
        vm_lub_from_ContactData3d(s, &source[i]);
  return list;
}
static TvmStatus vm_host_lub_bytes_get(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  VM_LUB_ENTER();
  VmLub_Bytes *self = a[0].p;
  int32_t p_index = a[1].i;
  if (!self) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubView view = vm_lub_view_load(s, self->host_value);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (p_index < 0 || p_index >= view.len) {
    vm_lub_fail(s, "view index out of range");
    VM_LUB_LEAVE(vm);
  }
  r[0].i = view.ptr[p_index];
  VM_LUB_LEAVE(vm);
}
static LubBindings *vm_lub_bindings_alloc(VmLub *s, VmLub_Bindings *owner,
                                          int32_t scale) {
  void *block = tvm_blob_new(s->vm, lub_bindings_size(scale));
  if (!block) {
    vm_lub_fail(s, "allocation-overflow");
    return NULL;
  }
  owner->f_blob = block;
  lub_bindings_init((LubBindings *)block, scale);
  return (LubBindings *)block;
}
static LubBindings *vm_lub_bindings_block(VmLub *s, VmLub_Bindings *owner) {
  return owner->f_blob ? (LubBindings *)owner->f_blob
                       : vm_lub_bindings_alloc(s, owner, 1);
}
static LubBindings *vm_lub_bindings_grow(VmLub *s, VmLub_Bindings *owner) {
  LubBindings *old = (LubBindings *)owner->f_blob;
  LubBindings *grown =
      vm_lub_bindings_alloc(s, owner, lub_bindings_scale(old) * 2);
  if (!grown)
    return old;
  lub_bindings_grow_into(grown, old);
  return grown;
}
static TvmStatus vm_host_lub_gfx_main_tex(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  VM_LUB_ENTER();
  r[0].p = vm_lub_handle_TextureRef(s, lub_gfx_main_tex(s->ctx));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_xr_active(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_xr_active(s->ctx);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_xr_focused(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_xr_focused(s->ctx);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_xr_view(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                     void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_eye = a[0].i;
  float p_near = a[1].f;
  float p_far = a[2].f;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubXrView result = {0};
  LubStatus status = lub_xr_view(s->ctx, p_eye, p_near, p_far, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_XrView(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_xr_input(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_hand = a[0].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubXrInput result = {0};
  LubStatus status = lub_xr_input(s->ctx, p_hand, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_XrInput(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_config(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ConfigOpts *p_opts = a[0].p;
  LubConfigOpts n_opts = vm_lub_to_ConfigOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_app_config(s->ctx, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_quit(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_code = a[0].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_app_quit(s->ctx, p_code);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_args(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubStr *result = {0};
  int32_t result_count = 0;
  lub_app_args(s->ctx, &result, &result_count);
  r[0].p = vm_lub_string_list(s, &s->types[117], NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_restart(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_app_restart(s->ctx, (p_app ? (int32_t)p_app->host_value : 0));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_use(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                     void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  void *p_module = a[1].p;
  void *p_entry = a[2].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_app_use(s->ctx, vm_lub_str(p_key), vm_lub_str(p_module),
                  vm_lub_str(p_entry), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_AppRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_inputs(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_csproj = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubProjectInputs result = {0};
  bool has = false;
  LubStatus status =
      lub_app_inputs(s->ctx, vm_lub_str(p_csproj), &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND || !has)
               ? NULL
               : vm_lub_from_ProjectInputs(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_step(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  VmLub_TextureRef *p_target = a[1].p;
  float p_dt = a[2].f;
  VmLub_StepInput *p_input = a[3].p;
  if (!p_app) {
    vm_lub_fail(s, "lub.app.step: app is null");
    VM_LUB_LEAVE(vm);
  }
  if (!p_target) {
    vm_lub_fail(s, "lub.app.step: target is null");
    VM_LUB_LEAVE(vm);
  }
  LubStepInput n_input = vm_lub_to_StepInput(s, p_input);
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  LubStatus status =
      lub_app_step(s->ctx, (p_app ? (int32_t)p_app->host_value : 0),
                   (p_target ? (int32_t)p_target->host_value : 0), p_dt,
                   p_input ? &n_input : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_status(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  if (!p_app) {
    vm_lub_fail(s, "lub.app.status: app is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubAppStatus result = {0};
  LubStatus status =
      lub_app_status(s->ctx, (p_app ? (int32_t)p_app->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_AppStatus(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_send_event(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  VmLub_EventData *p_e = a[1].p;
  if (!p_app) {
    vm_lub_fail(s, "lub.app.send_event: app is null");
    VM_LUB_LEAVE(vm);
  }
  LubEventData n_e = vm_lub_to_EventData(s, p_e);
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  LubStatus status =
      lub_app_send_event(s->ctx, (p_app ? (int32_t)p_app->host_value : 0),
                         p_e ? &n_e : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_save(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  int32_t p_slot = a[1].i;
  if (!p_app) {
    vm_lub_fail(s, "lub.app.save: app is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStr n_error = {0};
  bool result = {0};
  LubStatus status =
      lub_app_save(s->ctx, (p_app ? (int32_t)p_app->host_value : 0), p_slot,
                   &n_error, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].i = result;
  *(void **)a[2].p = vm_lub_string(s, n_error);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_load(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  int32_t p_slot = a[1].i;
  if (!p_app) {
    vm_lub_fail(s, "lub.app.load: app is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStr n_error = {0};
  bool result = {0};
  LubStatus status =
      lub_app_load(s->ctx, (p_app ? (int32_t)p_app->host_value : 0), p_slot,
                   &n_error, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].i = result;
  *(void **)a[2].p = vm_lub_string(s, n_error);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_app_drop(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_slot = a[0].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_app_drop(s->ctx, p_slot);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_begin_pass(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_PassOpts *p_opts = a[0].p;
  LubPassOpts n_opts = vm_lub_to_PassOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_begin_pass(s->ctx, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_end_pass(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_end_pass(s->ctx);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_use_shader(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  void *p_vs = a[1].p;
  void *p_fs = a[2].p;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[3].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_gfx_use_shader(
      s->ctx, vm_lub_str(p_key), vm_lub_str(p_vs), vm_lub_str(p_fs),
      p_version.has ? &p_version.v : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShaderRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_use_shader_compute(TvmVm *vm, TvmSlot *a,
                                                    TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  void *p_src = a[1].p;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[2].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_gfx_use_shader_compute(s->ctx, vm_lub_str(p_key), vm_lub_str(p_src),
                                 p_version.has ? &p_version.v : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShaderRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_use_buffer(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  int32_t p_type = a[1].i;
  void *p_data = a[2].p;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[3].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_gfx_use_buffer(
      s->ctx, vm_lub_str(p_key), p_type, p_data ? tvm_list_data(p_data) : NULL,
      p_data ? tvm_list_count(p_data) : 0, p_version.has ? &p_version.v : NULL,
      &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_BufferRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_use_buffer_array(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  int32_t p_type = a[1].i;
  void *p_data = a[2].p;
  int32_t p_count = a[3].i;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[4].p;
  if (p_data && (uint32_t)p_count > (uint32_t)tvm_array_len(p_data)) {
    vm_lub_fail(
        s, "lub.gfx.use_buffer_array: count is out of range for the array");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_gfx_use_buffer_array(
      s->ctx, vm_lub_str(p_key), p_type,
      p_data ? (const float *)tvm_array_data(p_data) : NULL, p_count,
      p_version.has ? &p_version.v : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_BufferRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_use_buffer_ints(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  int32_t p_type = a[1].i;
  void *p_data = a[2].p;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[3].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_gfx_use_buffer_ints(
      s->ctx, vm_lub_str(p_key), p_type, p_data ? tvm_list_data(p_data) : NULL,
      p_data ? tvm_list_count(p_data) : 0, p_version.has ? &p_version.v : NULL,
      &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_BufferRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_use_buffer_empty(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  int32_t p_type = a[1].i;
  int32_t p_count = a[2].i;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[3].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_gfx_use_buffer_empty(s->ctx, vm_lub_str(p_key), p_type, p_count,
                               p_version.has ? &p_version.v : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_BufferRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_use_texture(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  int32_t p_w = a[1].i;
  int32_t p_h = a[2].i;
  int32_t p_fmt = a[3].i;
  void *p_px = a[4].p;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[5].p;
  VmLub_TextureOpts *p_opts = a[6].p;
  LubTextureOpts n_opts = vm_lub_to_TextureOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_gfx_use_texture(
      s->ctx, vm_lub_str(p_key), p_w, p_h, p_fmt,
      p_px ? tvm_list_data(p_px) : NULL, p_px ? tvm_list_count(p_px) : 0,
      p_version.has ? &p_version.v : NULL, p_opts ? &n_opts : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_TextureRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_use_texture_bytes(TvmVm *vm, TvmSlot *a,
                                                   TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  int32_t p_w = a[1].i;
  int32_t p_h = a[2].i;
  int32_t p_fmt = a[3].i;
  VmLub_Bytes *p_px = a[4].p;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[5].p;
  VmLub_TextureOpts *p_opts = a[6].p;
  LubView n_px = {0};
  if (p_px)
    n_px = vm_lub_view_load(s, p_px->host_value);
  LubTextureOpts n_opts = vm_lub_to_TextureOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_gfx_use_texture_bytes(
      s->ctx, vm_lub_str(p_key), p_w, p_h, p_fmt, n_px.ptr, n_px.len,
      p_version.has ? &p_version.v : NULL, p_opts ? &n_opts : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_TextureRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_frame_buffer(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_type = a[0].i;
  void *p_data = a[1].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_gfx_frame_buffer(
      s->ctx, p_type, p_data ? tvm_list_data(p_data) : NULL,
      p_data ? tvm_list_count(p_data) : 0, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_FrameRange(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_frame_buffer_array(TvmVm *vm, TvmSlot *a,
                                                    TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_type = a[0].i;
  void *p_data = a[1].p;
  int32_t p_count = a[2].i;
  if (p_data && (uint32_t)p_count > (uint32_t)tvm_array_len(p_data)) {
    vm_lub_fail(
        s, "lub.gfx.frame_buffer_array: count is out of range for the array");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_gfx_frame_buffer_array(
      s->ctx, p_type, p_data ? (const float *)tvm_array_data(p_data) : NULL,
      p_count, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_FrameRange(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_frame_buffer_ints(TvmVm *vm, TvmSlot *a,
                                                   TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_type = a[0].i;
  void *p_data = a[1].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_gfx_frame_buffer_ints(
      s->ctx, p_type, p_data ? tvm_list_data(p_data) : NULL,
      p_data ? tvm_list_count(p_data) : 0, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_FrameRange(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_lookup_texture(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_gfx_lookup_texture(s->ctx, vm_lub_str(p_key));
  r[0].p = vm_lub_handle_TextureRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_lookup_shader(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_gfx_lookup_shader(s->ctx, vm_lub_str(p_key));
  r[0].p = vm_lub_handle_ShaderRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_lookup_buffer(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_gfx_lookup_buffer(s->ctx, vm_lub_str(p_key));
  r[0].p = vm_lub_handle_BufferRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_resource_info(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_handle = a[0].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStr n_key = {0};
  bool result = {0};
  result = lub_gfx_resource_info(s->ctx, p_handle, &n_key, (int32_t *)a[2].p);
  r[0].i = result;
  *(void **)a[1].p = vm_lub_string(s, n_key);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_pick(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_TextureRef *p_target = a[0].p;
  int32_t p_x = a[1].i;
  int32_t p_y = a[2].i;
  VmLub_AppRef *p_app = a[3].p;
  if (!p_target) {
    vm_lub_fail(s, "lub.gfx.pick: target is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_gfx_pick(s->ctx, (p_target ? (int32_t)p_target->host_value : 0), p_x, p_y,
               (p_app ? (int32_t)p_app->host_value : 0));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_pick_result(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubPickHit result = {0};
  LubStatus status = lub_gfx_pick_result(
      s->ctx, (p_app ? (int32_t)p_app->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_PickHit(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_readback(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  VM_LUB_ENTER();
  if (!a[0].p) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  VmLub_Readback *result = vm_lub_new(s, &s->types[118], sizeof(*result));
  result->host_value = vm_lub_key_store(s, vm_lub_str(a[0].p));
  r[0].p = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_read_texture(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Readback *p_rb = a[0].p;
  VmLub_TextureRef *p_tex = a[1].p;
  VmLubOptI32 p_id = *(const VmLubOptI32 *)a[2].p;
  if (!p_tex) {
    vm_lub_fail(s, "lub.gfx.read_texture: tex is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubView n_bytes = {0};
  LubStr n_error = {0};
  LubStatus status = lub_gfx_read_texture(
      s->ctx, vm_lub_key_load(s, p_rb ? p_rb->host_value : 0),
      (p_tex ? (int32_t)p_tex->host_value : 0), p_id.has ? &p_id.v : NULL,
      (int32_t *)a[3].p, &n_bytes, (int32_t *)a[5].p, (int32_t *)a[6].p,
      (int32_t *)a[7].p, (int32_t *)a[8].p, (int32_t *)a[9].p,
      (int32_t *)a[10].p, &n_error);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[4].p = vm_lub_view_Bytes(s, n_bytes);
  *(void **)a[11].p = vm_lub_string(s, n_error);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_draw(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_count = a[0].i;
  VmLub_Bindings *p_bindings = a[1].p;
  VmLub_DrawOpts *p_opts = a[2].p;
  int32_t p_instances = a[3].i;
  if (!p_bindings) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_bindings = vm_lub_bindings_block(s, p_bindings);
  LubDrawOpts n_opts = vm_lub_to_DrawOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_draw(s->ctx, p_count, n_bindings,
                                  p_opts ? &n_opts : NULL, p_instances);
  while (status == LUB_BINDINGS_FULL) {
    n_bindings = vm_lub_bindings_grow(s, p_bindings);
    status = lub_gfx_draw(s->ctx, p_count, n_bindings, p_opts ? &n_opts : NULL,
                          p_instances);
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_bindings_set_texture(TvmVm *vm, TvmSlot *a,
                                                      TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bindings *p_b = a[0].p;
  void *p_name = a[1].p;
  VmLub_TextureRef *p_texture = a[2].p;
  if (!p_b) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_b = vm_lub_bindings_block(s, p_b);
  if (!p_texture) {
    vm_lub_fail(s, "lub.gfx.bindings_set_texture: texture is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_bindings_set_texture(
      s->ctx, n_b, vm_lub_str(p_name),
      (p_texture ? (int32_t)p_texture->host_value : 0));
  while (status == LUB_BINDINGS_FULL) {
    n_b = vm_lub_bindings_grow(s, p_b);
    status = lub_gfx_bindings_set_texture(
        s->ctx, n_b, vm_lub_str(p_name),
        (p_texture ? (int32_t)p_texture->host_value : 0));
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_bindings_set_buffer(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bindings *p_b = a[0].p;
  void *p_name = a[1].p;
  VmLub_BufferRef *p_buffer = a[2].p;
  if (!p_b) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_b = vm_lub_bindings_block(s, p_b);
  if (!p_buffer) {
    vm_lub_fail(s, "lub.gfx.bindings_set_buffer: buffer is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_bindings_set_buffer(
      s->ctx, n_b, vm_lub_str(p_name),
      (p_buffer ? (int32_t)p_buffer->host_value : 0));
  while (status == LUB_BINDINGS_FULL) {
    n_b = vm_lub_bindings_grow(s, p_b);
    status = lub_gfx_bindings_set_buffer(
        s->ctx, n_b, vm_lub_str(p_name),
        (p_buffer ? (int32_t)p_buffer->host_value : 0));
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_bindings_set_frame_range(TvmVm *vm, TvmSlot *a,
                                                          TvmSlot *r,
                                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bindings *p_b = a[0].p;
  void *p_name = a[1].p;
  VmLub_FrameRange *p_range = a[2].p;
  if (!p_b) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_b = vm_lub_bindings_block(s, p_b);
  if (!p_range) {
    vm_lub_fail(s, "lub.gfx.bindings_set_frame_range: range is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_bindings_set_frame_range(
      s->ctx, n_b, vm_lub_str(p_name),
      (p_range ? (int32_t)p_range->host_value : 0));
  while (status == LUB_BINDINGS_FULL) {
    n_b = vm_lub_bindings_grow(s, p_b);
    status = lub_gfx_bindings_set_frame_range(
        s->ctx, n_b, vm_lub_str(p_name),
        (p_range ? (int32_t)p_range->host_value : 0));
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_bindings_set_floats(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bindings *p_b = a[0].p;
  void *p_name = a[1].p;
  void *p_values = a[2].p;
  if (!p_b) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_b = vm_lub_bindings_block(s, p_b);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_gfx_bindings_set_floats(s->ctx, n_b, vm_lub_str(p_name),
                                  p_values ? tvm_list_data(p_values) : NULL,
                                  p_values ? tvm_list_count(p_values) : 0);
  while (status == LUB_BINDINGS_FULL) {
    n_b = vm_lub_bindings_grow(s, p_b);
    status =
        lub_gfx_bindings_set_floats(s->ctx, n_b, vm_lub_str(p_name),
                                    p_values ? tvm_list_data(p_values) : NULL,
                                    p_values ? tvm_list_count(p_values) : 0);
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_bindings_set4(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bindings *p_b = a[0].p;
  void *p_name = a[1].p;
  int32_t p_count = a[2].i;
  float p_x = a[3].f;
  float p_y = a[4].f;
  float p_z = a[5].f;
  float p_w = a[6].f;
  if (!p_b) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_b = vm_lub_bindings_block(s, p_b);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_bindings_set4(s->ctx, n_b, vm_lub_str(p_name),
                                           p_count, p_x, p_y, p_z, p_w);
  while (status == LUB_BINDINGS_FULL) {
    n_b = vm_lub_bindings_grow(s, p_b);
    status = lub_gfx_bindings_set4(s->ctx, n_b, vm_lub_str(p_name), p_count,
                                   p_x, p_y, p_z, p_w);
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_bindings_set16(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bindings *p_b = a[0].p;
  void *p_name = a[1].p;
  float p_m00 = a[2].f;
  float p_m01 = a[3].f;
  float p_m02 = a[4].f;
  float p_m03 = a[5].f;
  float p_m10 = a[6].f;
  float p_m11 = a[7].f;
  float p_m12 = a[8].f;
  float p_m13 = a[9].f;
  float p_m20 = a[10].f;
  float p_m21 = a[11].f;
  float p_m22 = a[12].f;
  float p_m23 = a[13].f;
  float p_m30 = a[14].f;
  float p_m31 = a[15].f;
  float p_m32 = a[16].f;
  float p_m33 = a[17].f;
  if (!p_b) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_b = vm_lub_bindings_block(s, p_b);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_bindings_set16(
      s->ctx, n_b, vm_lub_str(p_name), p_m00, p_m01, p_m02, p_m03, p_m10, p_m11,
      p_m12, p_m13, p_m20, p_m21, p_m22, p_m23, p_m30, p_m31, p_m32, p_m33);
  while (status == LUB_BINDINGS_FULL) {
    n_b = vm_lub_bindings_grow(s, p_b);
    status =
        lub_gfx_bindings_set16(s->ctx, n_b, vm_lub_str(p_name), p_m00, p_m01,
                               p_m02, p_m03, p_m10, p_m11, p_m12, p_m13, p_m20,
                               p_m21, p_m22, p_m23, p_m30, p_m31, p_m32, p_m33);
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_bindings_set_float_array(TvmVm *vm, TvmSlot *a,
                                                          TvmSlot *r,
                                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bindings *p_b = a[0].p;
  void *p_name = a[1].p;
  void *p_values = a[2].p;
  if (!p_b) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_b = vm_lub_bindings_block(s, p_b);
  if (!p_values) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_bindings_set_float_array(
      s->ctx, n_b, vm_lub_str(p_name), (const float *)tvm_array_data(p_values),
      tvm_array_len(p_values));
  while (status == LUB_BINDINGS_FULL) {
    n_b = vm_lub_bindings_grow(s, p_b);
    status = lub_gfx_bindings_set_float_array(
        s->ctx, n_b, vm_lub_str(p_name),
        (const float *)tvm_array_data(p_values), tvm_array_len(p_values));
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_bindings_clear(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bindings *p_b = a[0].p;
  if (!p_b) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_b = vm_lub_bindings_block(s, p_b);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_bindings_clear(s->ctx, n_b);
  while (status == LUB_BINDINGS_FULL) {
    n_b = vm_lub_bindings_grow(s, p_b);
    status = lub_gfx_bindings_clear(s->ctx, n_b);
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_dispatch(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_x = a[0].i;
  int32_t p_y = a[1].i;
  int32_t p_z = a[2].i;
  VmLub_Bindings *p_bindings = a[3].p;
  VmLub_DispatchOpts *p_opts = a[4].p;
  if (!p_bindings) {
    vm_lub_fail(s, "null reference");
    VM_LUB_LEAVE(vm);
  }
  LubBindings *n_bindings = vm_lub_bindings_block(s, p_bindings);
  LubDispatchOpts n_opts = vm_lub_to_DispatchOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_gfx_dispatch(s->ctx, p_x, p_y, p_z, n_bindings,
                                      p_opts ? &n_opts : NULL);
  while (status == LUB_BINDINGS_FULL) {
    n_bindings = vm_lub_bindings_grow(s, p_bindings);
    status = lub_gfx_dispatch(s->ctx, p_x, p_y, p_z, n_bindings,
                              p_opts ? &n_opts : NULL);
  }
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_gfx_size(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_gfx_size(s->ctx, (int32_t *)a[0].p, (int32_t *)a[1].p);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_key_down(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_key_down(s->ctx, vm_lub_str(p_key));
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_key_pressed(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_key_pressed(s->ctx, vm_lub_str(p_key));
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_key_released(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_key_released(s->ctx, vm_lub_str(p_key));
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_mouse_down(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLubOptI32 p_button = *(const VmLubOptI32 *)a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_mouse_down(s->ctx, p_button.has ? &p_button.v : NULL);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_mouse_pressed(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLubOptI32 p_button = *(const VmLubOptI32 *)a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_mouse_pressed(s->ctx, p_button.has ? &p_button.v : NULL);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_mouse_released(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLubOptI32 p_button = *(const VmLubOptI32 *)a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_mouse_released(s->ctx, p_button.has ? &p_button.v : NULL);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_mouse_pos(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_input_mouse_pos(s->ctx, (float *)a[0].p, (float *)a[1].p);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_mouse_delta(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_input_mouse_delta(s->ctx, (float *)a[0].p, (float *)a[1].p);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_focused(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_focused(s->ctx);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_capture_mouse(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  bool p_captured = a[0].i != 0;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_capture_mouse(s->ctx, p_captured);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_gamepad_connected(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_player = a[0].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_gamepad_connected(s->ctx, p_player);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_gamepad_axis(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_player = a[0].i;
  int32_t p_axis = a[1].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  float result = {0};
  result = lub_input_gamepad_axis(s->ctx, p_player, p_axis);
  r[0].f = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_gamepad_down(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_player = a[0].i;
  int32_t p_button = a[1].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_gamepad_down(s->ctx, p_player, p_button);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_gamepad_pressed(TvmVm *vm, TvmSlot *a,
                                                   TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_player = a[0].i;
  int32_t p_button = a[1].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_gamepad_pressed(s->ctx, p_player, p_button);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_input_gamepad_released(TvmVm *vm, TvmSlot *a,
                                                    TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_player = a[0].i;
  int32_t p_button = a[1].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_input_gamepad_released(s->ctx, p_player, p_button);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_load_text(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStr n_text = {0};
  LubStr n_error = {0};
  LubStatus status =
      lub_io_load_text(s->ctx, vm_lub_str(p_path), &n_text, (int32_t *)a[2].p,
                       (int32_t *)a[3].p, &n_error);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[1].p = vm_lub_string(s, n_text);
  *(void **)a[4].p = vm_lub_string(s, n_error);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_save_text(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  void *p_text = a[1].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_io_save_text(s->ctx, vm_lub_str(p_path), vm_lub_str(p_text));
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_load_bytes(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubView n_bytes = {0};
  LubStr n_error = {0};
  LubStatus status =
      lub_io_load_bytes(s->ctx, vm_lub_str(p_path), &n_bytes, (int32_t *)a[2].p,
                        (int32_t *)a[3].p, &n_error);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[1].p = vm_lub_view_Bytes(s, n_bytes);
  *(void **)a[4].p = vm_lub_string(s, n_error);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_stat(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                     void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_io_stat(s->ctx, vm_lub_str(p_path), (int32_t *)a[1].p,
                                 (int32_t *)a[2].p, (int32_t *)a[3].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_list(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                     void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStr n_names = {0};
  LubStatus status = lub_io_list(s->ctx, vm_lub_str(p_path), &n_names);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[1].p = vm_lub_string(s, n_names);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_remove(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStr n_error = {0};
  bool result = {0};
  LubStatus status =
      lub_io_remove(s->ctx, vm_lub_str(p_path), &n_error, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].i = result;
  *(void **)a[1].p = vm_lub_string(s, n_error);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_real_path(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStr n_real = {0};
  LubStatus status = lub_io_real_path(s->ctx, vm_lub_str(p_path), &n_real);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[1].p = vm_lub_string(s, n_real);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_load_gltf(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubGltfMesh n_mesh = {0};
  bool n_mesh_has = false;
  LubStr n_error = {0};
  LubStatus status =
      lub_io_load_gltf(s->ctx, vm_lub_str(p_path), &n_mesh, &n_mesh_has,
                       (int32_t *)a[2].p, (int32_t *)a[3].p, &n_error);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[1].p = n_mesh_has ? vm_lub_from_GltfMesh(s, &n_mesh) : NULL;
  *(void **)a[4].p = vm_lub_string(s, n_error);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_interleave_pn(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_MeshData *p_mesh = a[0].p;
  LubMeshData n_mesh = vm_lub_to_MeshData(s, p_mesh);
  if (s->error)
    VM_LUB_LEAVE(vm);
  const float *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_io_interleave_pn(s->ctx, p_mesh ? &n_mesh : NULL,
                                          &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_list(s, &s->types[23], NULL, result, result_count,
                             sizeof(*result));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_interleave_pncm(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_MeshData *p_mesh = a[0].p;
  LubMeshData n_mesh = vm_lub_to_MeshData(s, p_mesh);
  if (s->error)
    VM_LUB_LEAVE(vm);
  const float *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_io_interleave_pncm(s->ctx, p_mesh ? &n_mesh : NULL,
                                            &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_list(s, &s->types[23], NULL, result, result_count,
                             sizeof(*result));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_interleave_pncmw(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_MeshData *p_mesh = a[0].p;
  LubMeshData n_mesh = vm_lub_to_MeshData(s, p_mesh);
  if (s->error)
    VM_LUB_LEAVE(vm);
  const float *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_io_interleave_pncmw(s->ctx, p_mesh ? &n_mesh : NULL,
                                             &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_list(s, &s->types[23], NULL, result, result_count,
                             sizeof(*result));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_interleave_pnu(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_MeshData *p_mesh = a[0].p;
  LubMeshData n_mesh = vm_lub_to_MeshData(s, p_mesh);
  if (s->error)
    VM_LUB_LEAVE(vm);
  const float *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_io_interleave_pnu(s->ctx, p_mesh ? &n_mesh : NULL,
                                           &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_list(s, &s->types[23], NULL, result, result_count,
                             sizeof(*result));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_io_interleave_pnut(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_MeshData *p_mesh = a[0].p;
  LubMeshData n_mesh = vm_lub_to_MeshData(s, p_mesh);
  if (s->error)
    VM_LUB_LEAVE(vm);
  const float *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_io_interleave_pnut(s->ctx, p_mesh ? &n_mesh : NULL,
                                            &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_list(s, &s->types[23], NULL, result, result_count,
                             sizeof(*result));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_mesh_surface_nets(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_grid = a[0].p;
  int32_t p_nx = a[1].i;
  int32_t p_ny = a[2].i;
  int32_t p_nz = a[3].i;
  VmLubOptF32 p_cell = *(const VmLubOptF32 *)a[4].p;
  VmLubOptF32 p_ox = *(const VmLubOptF32 *)a[5].p;
  VmLubOptF32 p_oy = *(const VmLubOptF32 *)a[6].p;
  VmLubOptF32 p_oz = *(const VmLubOptF32 *)a[7].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubMeshData result = {0};
  LubStatus status = lub_mesh_surface_nets(
      s->ctx, p_grid ? tvm_list_data(p_grid) : NULL,
      p_grid ? tvm_list_count(p_grid) : 0, p_nx, p_ny, p_nz,
      p_cell.has ? &p_cell.v : NULL, p_ox.has ? &p_ox.v : NULL,
      p_oy.has ? &p_oy.v : NULL, p_oz.has ? &p_oz.v : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_MeshData(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_mesh_sdf_mesh(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_nodes = a[0].p;
  int32_t p_root = a[1].i;
  int32_t p_n = a[2].i;
  VmLubOptF32 p_skin_k = *(const VmLubOptF32 *)a[3].p;
  int32_t n_nodes_count = 0;
  LubSdfNodeDesc *n_nodes =
      p_nodes ? vm_lub_to_SdfNodeDesc_list(s, p_nodes, &n_nodes_count) : NULL;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubMeshData result = {0};
  LubStatus status =
      lub_mesh_sdf_mesh(s->ctx, n_nodes, n_nodes_count, p_root, p_n,
                        p_skin_k.has ? &p_skin_k.v : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_MeshData(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_font_metrics(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bytes *p_ttf = a[0].p;
  LubView n_ttf = {0};
  if (p_ttf)
    n_ttf = vm_lub_view_load(s, p_ttf->host_value);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubFontMetrics result = {0};
  LubStatus status = lub_font_metrics(s->ctx, n_ttf.ptr, n_ttf.len, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_FontMetrics(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_font_glyph(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bytes *p_ttf = a[0].p;
  int32_t p_codepoint = a[1].i;
  float p_px = a[2].f;
  LubView n_ttf = {0};
  if (p_ttf)
    n_ttf = vm_lub_view_load(s, p_ttf->host_value);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubGlyphBitmap result = {0};
  bool has = false;
  LubStatus status = lub_font_glyph(s->ctx, n_ttf.ptr, n_ttf.len, p_codepoint,
                                    p_px, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND || !has)
               ? NULL
               : vm_lub_from_GlyphBitmap(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_font_glyph_mesh(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bytes *p_ttf = a[0].p;
  int32_t p_codepoint = a[1].i;
  VmLubOptF32 p_tolerance = *(const VmLubOptF32 *)a[2].p;
  LubView n_ttf = {0};
  if (p_ttf)
    n_ttf = vm_lub_view_load(s, p_ttf->host_value);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubGlyphMesh result = {0};
  bool has = false;
  LubStatus status = lub_font_glyph_mesh(
      s->ctx, n_ttf.ptr, n_ttf.len, p_codepoint,
      p_tolerance.has ? &p_tolerance.v : NULL, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND || !has)
               ? NULL
               : vm_lub_from_GlyphMesh(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_font_kern(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bytes *p_ttf = a[0].p;
  int32_t p_cp1 = a[1].i;
  int32_t p_cp2 = a[2].i;
  LubView n_ttf = {0};
  if (p_ttf)
    n_ttf = vm_lub_view_load(s, p_ttf->host_value);
  if (s->error)
    VM_LUB_LEAVE(vm);
  float result = {0};
  LubStatus status =
      lub_font_kern(s->ctx, n_ttf.ptr, n_ttf.len, p_cp1, p_cp2, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].f = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_render(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_ui_render(s->ctx);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_begin_window(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_title = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_ui_begin_window(s->ctx, vm_lub_str(p_title));
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_end_window(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_ui_end_window(s->ctx);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_text(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                     void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_s = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_ui_text(s->ctx, vm_lub_str(p_s));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_button(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_label = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_ui_button(s->ctx, vm_lub_str(p_label));
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_checkbox(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_label = a[0].p;
  bool p_v = a[1].i != 0;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_ui_checkbox(s->ctx, vm_lub_str(p_label), p_v);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_slider_float(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_label = a[0].p;
  float p_v = a[1].f;
  float p_min = a[2].f;
  float p_max = a[3].f;
  if (s->error)
    VM_LUB_LEAVE(vm);
  float result = {0};
  result = lub_ui_slider_float(s->ctx, vm_lub_str(p_label), p_v, p_min, p_max);
  r[0].f = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_slider_int(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_label = a[0].p;
  int32_t p_v = a[1].i;
  int32_t p_min = a[2].i;
  int32_t p_max = a[3].i;
  if (s->error)
    VM_LUB_LEAVE(vm);
  int32_t result = {0};
  result = lub_ui_slider_int(s->ctx, vm_lub_str(p_label), p_v, p_min, p_max);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_drag_float(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_label = a[0].p;
  float p_v = a[1].f;
  VmLubOptF32 p_speed = *(const VmLubOptF32 *)a[2].p;
  VmLubOptF32 p_min = *(const VmLubOptF32 *)a[3].p;
  VmLubOptF32 p_max = *(const VmLubOptF32 *)a[4].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  float result = {0};
  result = lub_ui_drag_float(
      s->ctx, vm_lub_str(p_label), p_v, p_speed.has ? &p_speed.v : NULL,
      p_min.has ? &p_min.v : NULL, p_max.has ? &p_max.v : NULL);
  r[0].f = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_color_edit3(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_label = a[0].p;
  float p_r = a[1].f;
  float p_g = a[2].f;
  float p_b = a[3].f;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_ui_color_edit3(s->ctx, vm_lub_str(p_label), p_r, p_g, p_b,
                     (float *)a[4].p, (float *)a[5].p, (float *)a[6].p);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_separator(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_ui_separator(s->ctx);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_same_line(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_ui_same_line(s->ctx);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_tree_node(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_label = a[0].p;
  VmLubOptBool p_default_open = *(const VmLubOptBool *)a[1].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_ui_tree_node(s->ctx, vm_lub_str(p_label),
                            p_default_open.has ? &p_default_open.v : NULL);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_tree_pop(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_ui_tree_pop(s->ctx);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_set_next_window(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  float p_x = a[0].f;
  float p_y = a[1].f;
  float p_w = a[2].f;
  float p_h = a[3].f;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_ui_set_next_window(s->ctx, p_x, p_y, p_w, p_h);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_ui_want_capture_mouse(TvmVm *vm, TvmSlot *a,
                                                   TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_ui_want_capture_mouse(s->ctx);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_host_available(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_host_available(s->ctx);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_host_send(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_topic = a[0].p;
  void *p_payload = a[1].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_host_send(s->ctx, vm_lub_str(p_topic), vm_lub_str(p_payload));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_host_poll(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStr n_topic = {0};
  LubStr n_payload = {0};
  LubStatus status = lub_host_poll(s->ctx, &n_topic, &n_payload);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[0].p = vm_lub_string(s, n_topic);
  *(void **)a[1].p = vm_lub_string(s, n_payload);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_audio_snd(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  void *p_data = a[1].p;
  int32_t p_channels = a[2].i;
  int32_t p_rate = a[3].i;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[4].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptI32 *result = r[0].p;
  LubStatus status = lub_audio_snd(
      s->ctx, vm_lub_str(p_key), p_data ? tvm_list_data(p_data) : NULL,
      p_data ? tvm_list_count(p_data) : 0, p_channels, p_rate,
      p_version.has ? &p_version.v : NULL, &result->v, &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_audio_snd_bytes(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  VmLub_Bytes *p_data = a[1].p;
  int32_t p_channels = a[2].i;
  int32_t p_rate = a[3].i;
  VmLubOptI32 p_version = *(const VmLubOptI32 *)a[4].p;
  LubView n_data = {0};
  if (p_data)
    n_data = vm_lub_view_load(s, p_data->host_value);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptI32 *result = r[0].p;
  LubStatus status = lub_audio_snd_bytes(
      s->ctx, vm_lub_str(p_key), n_data.ptr, n_data.len, p_channels, p_rate,
      p_version.has ? &p_version.v : NULL, &result->v, &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_audio_decode(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bytes *p_data = a[0].p;
  LubView n_data = {0};
  if (p_data)
    n_data = vm_lub_view_load(s, p_data->host_value);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubView n_bytes = {0};
  LubStatus status = lub_audio_decode(s->ctx, n_data.ptr, n_data.len, &n_bytes,
                                      (int32_t *)a[2].p, (int32_t *)a[3].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[1].p = vm_lub_view_Bytes(s, n_bytes);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_audio_play(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_snd = a[0].i;
  VmLub_PlayOpts *p_opts = a[1].p;
  LubPlayOpts n_opts = vm_lub_to_PlayOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_audio_play(s->ctx, p_snd, p_opts ? &n_opts : NULL);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_audio_voice(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  int32_t p_snd = a[1].i;
  VmLub_VoiceOpts *p_opts = a[2].p;
  LubVoiceOpts n_opts = vm_lub_to_VoiceOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_audio_voice(s->ctx, vm_lub_str(p_key), p_snd,
                           p_opts ? &n_opts : NULL);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_audio_master_volume(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  float p_volume = a[0].f;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_audio_master_volume(s->ctx, p_volume);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_audio_info(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubAudioInfo result = {0};
  lub_audio_info(s->ctx, &result);
  r[0].p = vm_lub_from_AudioInfo(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_is_web(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_sys_is_web(s->ctx);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_fnv1a64(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_s = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  int32_t result = {0};
  result = lub_sys_fnv1a64(s->ctx, vm_lub_str(p_s));
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_actual_fps(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  float result = {0};
  result = lub_sys_actual_fps(s->ctx);
  r[0].f = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_seconds(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  float result = {0};
  result = lub_sys_seconds(s->ctx);
  r[0].f = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_take_trace(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubStr *result = {0};
  int32_t result_count = 0;
  lub_sys_take_trace(s->ctx, (p_app ? (int32_t)p_app->host_value : 0), &result,
                     &result_count);
  r[0].p = vm_lub_string_list(s, &s->types[117], NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_take_trace_for(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  VmLub_AppRef *p_app = a[1].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubStr *result = {0};
  int32_t result_count = 0;
  lub_sys_take_trace_for(s->ctx, vm_lub_str(p_key),
                         (p_app ? (int32_t)p_app->host_value : 0), &result,
                         &result_count);
  r[0].p = vm_lub_string_list(s, &s->types[117], NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_take_values(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubTraceValue *result = {0};
  int32_t result_count = 0;
  lub_sys_take_values(s->ctx, (p_app ? (int32_t)p_app->host_value : 0), &result,
                      &result_count);
  r[0].p = vm_lub_from_TraceValue_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_inspect(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  int32_t p_offset = a[1].i;
  int32_t p_count = a[2].i;
  VmLub_AppRef *p_app = a[3].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubInspectNode *result = {0};
  int32_t result_count = 0;
  lub_sys_inspect(s->ctx, vm_lub_str(p_path), p_offset, p_count,
                  (p_app ? (int32_t)p_app->host_value : 0), &result,
                  &result_count);
  r[0].p = vm_lub_from_InspectNode_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_inspect_instances(TvmVm *vm, TvmSlot *a,
                                                   TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  int32_t p_max_depth = a[0].i;
  int32_t p_max_children = a[1].i;
  VmLub_AppRef *p_app = a[2].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubInspectInstance *result = {0};
  int32_t result_count = 0;
  lub_sys_inspect_instances(s->ctx, p_max_depth, p_max_children,
                            (p_app ? (int32_t)p_app->host_value : 0), &result,
                            &result_count);
  r[0].p = vm_lub_from_InspectInstance_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_inspect_pin(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  void *p_path = a[1].p;
  VmLub_AppRef *p_app = a[2].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_sys_inspect_pin(s->ctx, vm_lub_str(p_key), vm_lub_str(p_path),
                      (p_app ? (int32_t)p_app->host_value : 0));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_inspect_set(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  void *p_text = a[1].p;
  VmLub_AppRef *p_app = a[3].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStr n_error = {0};
  bool result = {0};
  result =
      lub_sys_inspect_set(s->ctx, vm_lub_str(p_path), vm_lub_str(p_text),
                          (p_app ? (int32_t)p_app->host_value : 0), &n_error);
  r[0].i = result;
  *(void **)a[2].p = vm_lub_string(s, n_error);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_inspect_pinned(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  void *p_id = a[1].p;
  VmLub_AppRef *p_app = a[2].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_sys_inspect_pinned(s->ctx, vm_lub_str(p_key), vm_lub_str(p_id),
                                  (p_app ? (int32_t)p_app->host_value : 0));
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_profile_lines(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  bool p_on = a[0].i != 0;
  VmLub_AppRef *p_app = a[1].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_sys_profile_lines(s->ctx, p_on, (p_app ? (int32_t)p_app->host_value : 0));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_take_profile(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubProfileLine *result = {0};
  int32_t result_count = 0;
  lub_sys_take_profile(s->ctx, (p_app ? (int32_t)p_app->host_value : 0),
                       &result, &result_count);
  r[0].p = vm_lub_from_ProfileLine_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_take_gc_pauses(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubGcPause *result = {0};
  int32_t result_count = 0;
  lub_sys_take_gc_pauses(s->ctx, (p_app ? (int32_t)p_app->host_value : 0),
                         &result, &result_count);
  r[0].p = vm_lub_from_GcPause_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_take_kept(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubKeptObject *result = {0};
  int32_t result_count = 0;
  lub_sys_take_kept(s->ctx, (p_app ? (int32_t)p_app->host_value : 0), &result,
                    &result_count);
  r[0].p = vm_lub_from_KeptObject_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_sys_take_gpu_passes(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_AppRef *p_app = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubGpuPass *result = {0};
  int32_t result_count = 0;
  lub_sys_take_gpu_passes(s->ctx, (p_app ? (int32_t)p_app->host_value : 0),
                          &result, &result_count);
  r[0].p = vm_lub_from_GpuPass_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_profiler_enabled(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  result = lub_profiler_enabled(s->ctx);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_profiler_begin_scope(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_name = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_profiler_begin_scope(s->ctx, vm_lub_str(p_name));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_profiler_end_scope(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_name = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_profiler_end_scope(s->ctx, vm_lub_str(p_name));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_profiler_reset(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_profiler_reset(s->ctx);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_profiler_report(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_label = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  lub_profiler_report(s->ctx, vm_lub_str(p_label));
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_find_world(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_phys2d_find_world(s->ctx, vm_lub_str(p_key));
  r[0].p = vm_lub_handle_WorldRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_find_body(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  void *p_key = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.find_body: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_phys2d_find_body(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), vm_lub_str(p_key));
  r[0].p = vm_lub_handle_BodyRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_find_shape(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  void *p_key = a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.find_shape: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_phys2d_find_shape(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), vm_lub_str(p_key));
  r[0].p = vm_lub_handle_ShapeRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_find_chain(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  void *p_key = a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.find_chain: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_phys2d_find_chain(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), vm_lub_str(p_key));
  r[0].p = vm_lub_handle_ChainRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_find_joint(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  void *p_key = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.find_joint: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_phys2d_find_joint(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), vm_lub_str(p_key));
  r[0].p = vm_lub_handle_JointRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_world(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  VmLub_WorldOpts *p_opts = a[1].p;
  LubWorldOpts n_opts = vm_lub_to_WorldOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_phys2d_world(s->ctx, vm_lub_str(p_key),
                                      p_opts ? &n_opts : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_WorldRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_begin(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_BeginOpts *p_opts = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.begin: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubBeginOpts n_opts = vm_lub_to_BeginOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys2d_begin(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                       p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_world_info(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.world_info: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubWorldInfo result = {0};
  LubStatus status = lub_phys2d_world_info(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_WorldInfo(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_body(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  void *p_key = a[1].p;
  VmLub_BodyDesc *p_desc = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.body: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubBodyDesc n_desc = vm_lub_to_BodyDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys2d_body(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                      vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_BodyRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_box(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_BoxDesc *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.box: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubBoxDesc n_desc = vm_lub_to_BoxDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys2d_box(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                     vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_circle(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_CircleDesc *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.circle: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCircleDesc n_desc = vm_lub_to_CircleDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys2d_circle(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                        vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_capsule(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_CapsuleDesc *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.capsule: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCapsuleDesc n_desc = vm_lub_to_CapsuleDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys2d_capsule(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                         vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_segment(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_SegmentDesc *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.segment: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubSegmentDesc n_desc = vm_lub_to_SegmentDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys2d_segment(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                         vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_polygon(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_PolygonDesc *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.polygon: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubPolygonDesc n_desc = vm_lub_to_PolygonDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys2d_polygon(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                         vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_chain(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_ChainDesc *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.chain: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubChainDesc n_desc = vm_lub_to_ChainDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys2d_chain(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                       vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ChainRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_chain_segments(TvmVm *vm, TvmSlot *a,
                                                   TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ChainRef *p_chain = a[0].p;
  if (!p_chain) {
    vm_lub_fail(s, "lub.phys2d.chain_segments: chain is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubShapeView *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_phys2d_chain_segments(
      s->ctx, (p_chain ? (int32_t)p_chain->host_value : 0), &result,
      &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ShapeView_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  void *p_key = a[1].p;
  VmLub_JointDesc *p_desc = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.joint: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointDesc n_desc = vm_lub_to_JointDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys2d_joint(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                       vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_JointRef(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_info(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_info: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubJointInfo result = {0};
  LubStatus status = lub_phys2d_joint_info(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_JointInfo(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_force(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_force: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_joint_force(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), (LubVec2d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec2d *)r[0].p = (LubVec2d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_torque(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_torque: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  float result = {0};
  LubStatus status = lub_phys2d_joint_torque(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].f = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_angle(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_angle: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys2d_joint_angle(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_translation(TvmVm *vm, TvmSlot *a,
                                                      TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_translation: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys2d_joint_translation(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_speed(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_speed: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys2d_joint_speed(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_length(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_length: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys2d_joint_length(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_motor_force(TvmVm *vm, TvmSlot *a,
                                                      TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_motor_force: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys2d_joint_motor_force(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_motor_torque(TvmVm *vm, TvmSlot *a,
                                                       TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_motor_torque: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys2d_joint_motor_torque(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_set_motor(TvmVm *vm, TvmSlot *a,
                                                    TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  VmLub_JointMotorDesc *p_desc = a[1].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_set_motor: joint is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointMotorDesc n_desc = vm_lub_to_JointMotorDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_joint_set_motor(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_set_limit(TvmVm *vm, TvmSlot *a,
                                                    TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  VmLub_JointLimitDesc *p_desc = a[1].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_set_limit: joint is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointLimitDesc n_desc = vm_lub_to_JointLimitDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_joint_set_limit(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_set_spring(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  VmLub_JointSpringDesc *p_desc = a[1].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_set_spring: joint is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointSpringDesc n_desc = vm_lub_to_JointSpringDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_joint_set_spring(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_joint_set_target(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef *p_joint = a[0].p;
  VmLub_JointTargetDesc *p_desc = a[1].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys2d.joint_set_target: joint is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointTargetDesc n_desc = vm_lub_to_JointTargetDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_joint_set_target(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_step(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  float p_dt = a[1].f;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.step: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStepInfo result = {0};
  LubStatus status = lub_phys2d_step(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), p_dt, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_StepInfo(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_pose(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.pose: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubPose result = {0};
  LubStatus status = lub_phys2d_pose(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Pose(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_pose_by_key(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  void *p_key = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.pose_by_key: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubPose result = {0};
  LubStatus status = lub_phys2d_pose_by_key(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), vm_lub_str(p_key),
      &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Pose(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_velocity(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.velocity: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubVelocity result = {0};
  LubStatus status = lub_phys2d_velocity(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Velocity(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_mass(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.mass: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubMassData result = {0};
  LubStatus status = lub_phys2d_mass(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_MassData(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_center(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.center: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_center(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), (LubVec2d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec2d *)r[0].p = (LubVec2d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_world_point(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  LubVec2d p_local_point = *(const LubVec2d *)a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.world_point: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys2d_world_point(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             p_local_point, (LubVec2d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec2d *)r[0].p = (LubVec2d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_local_point(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  LubVec2d p_world_point = *(const LubVec2d *)a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.local_point: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys2d_local_point(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             p_world_point, (LubVec2d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec2d *)r[0].p = (LubVec2d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_velocity_at(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  LubVec2d p_world_point = *(const LubVec2d *)a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.velocity_at: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys2d_velocity_at(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             p_world_point, (LubVec2d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec2d *)r[0].p = (LubVec2d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_body_shapes(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.body_shapes: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubShapeView *result = {0};
  int32_t result_count = 0;
  LubStatus status =
      lub_phys2d_body_shapes(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ShapeView_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_body_joints(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.body_joints: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubJointView *result = {0};
  int32_t result_count = 0;
  LubStatus status =
      lub_phys2d_body_joints(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_JointView_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_body_contacts(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.body_contacts: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubContactData *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_phys2d_body_contacts(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), &result,
      &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ContactData_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_shape_test_point(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef *p_shape = a[0].p;
  LubVec2d p_point = *(const LubVec2d *)a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys2d.shape_test_point: shape is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  bool result = {0};
  LubStatus status = lub_phys2d_shape_test_point(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0), p_point, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].i = result;
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_shape_raycast(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef *p_shape = a[0].p;
  VmLub_RaycastDesc *p_query = a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys2d.shape_raycast: shape is null");
    VM_LUB_LEAVE(vm);
  }
  LubRaycastDesc n_query = vm_lub_to_RaycastDesc(s, p_query);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubShapeRayHit result = {0};
  bool has = false;
  LubStatus status = lub_phys2d_shape_raycast(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0),
      p_query ? &n_query : NULL, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND || !has)
               ? NULL
               : vm_lub_from_ShapeRayHit(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_shape_closest_point(TvmVm *vm, TvmSlot *a,
                                                        TvmSlot *r,
                                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef *p_shape = a[0].p;
  LubVec2d p_point = *(const LubVec2d *)a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys2d.shape_closest_point: shape is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_shape_closest_point(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0), p_point,
      (LubVec2d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec2d *)r[0].p = (LubVec2d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_shape_aabb(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef *p_shape = a[0].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys2d.shape_aabb: shape is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubAabb result = {0};
  LubStatus status = lub_phys2d_shape_aabb(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Aabb(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_shape_info(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef *p_shape = a[0].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys2d.shape_info: shape is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubShapeInfo result = {0};
  LubStatus status = lub_phys2d_shape_info(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_ShapeInfo(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_shape_set_material(TvmVm *vm, TvmSlot *a,
                                                       TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef *p_shape = a[0].p;
  VmLub_MaterialDesc *p_desc = a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys2d.shape_set_material: shape is null");
    VM_LUB_LEAVE(vm);
  }
  LubMaterialDesc n_desc = vm_lub_to_MaterialDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_shape_set_material(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_shape_set_filter(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef *p_shape = a[0].p;
  VmLub_FilterDesc *p_filter = a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys2d.shape_set_filter: shape is null");
    VM_LUB_LEAVE(vm);
  }
  LubFilterDesc n_filter = vm_lub_to_FilterDesc(s, p_filter);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_shape_set_filter(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0),
      p_filter ? &n_filter : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_shape_set_events(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef *p_shape = a[0].p;
  VmLub_ShapeEventsDesc *p_desc = a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys2d.shape_set_events: shape is null");
    VM_LUB_LEAVE(vm);
  }
  LubShapeEventsDesc n_desc = vm_lub_to_ShapeEventsDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_shape_set_events(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_contacts(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLubOptI32 p_kind = *(const VmLubOptI32 *)a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.contacts: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubContactEvent *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_phys2d_contacts(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_kind.has ? &p_kind.v : NULL, &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ContactEvent_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_body_events(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.body_events: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubBodyEvent *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_phys2d_body_events(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), &result,
      &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_BodyEvent_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_sensors(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLubOptI32 p_kind = *(const VmLubOptI32 *)a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.sensors: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubSensorEvent *result = {0};
  int32_t result_count = 0;
  LubStatus status =
      lub_phys2d_sensors(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                         p_kind.has ? &p_kind.v : NULL, &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_SensorEvent_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_raycast(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_RaycastDesc *p_query = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.raycast: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubRaycastDesc n_query = vm_lub_to_RaycastDesc(s, p_query);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubRayHit result = {0};
  bool has = false;
  LubStatus status =
      lub_phys2d_raycast(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                         p_query ? &n_query : NULL, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND || !has) ? NULL : vm_lub_from_RayHit(s, &result);
  VM_LUB_LEAVE(vm);
}
static float vm_lub_lub_phys2d_raycast_all_visitor(void *user,
                                                   const LubRayHit *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubVisit *visit = user;
  VmLub *s = visit->s;
  if (s->error || s->visitor_failed)
    return 1.0f;
  args[0].p = vm_lub_from_RayHit(s, a);
  if (tvm_invoke(s->vm, visit->closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_visitor_fail(s);
    return 1.0f;
  }
  return rets[0].f;
}
static TvmStatus vm_host_lub_phys2d_raycast_all(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_RaycastDesc *p_query = a[1].p;
  void *p_visitor = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.raycast_all: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubRaycastDesc n_query = vm_lub_to_RaycastDesc(s, p_query);
  VmLubVisit v_visitor = {s, p_visitor};
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubRayHit *result = {0};
  int32_t result_count = 0;
  bool vm_lub_visitor_outer = s->visitor_failed;
  s->visitor_failed = false;
  LubStatus status = lub_phys2d_raycast_all(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL,
      p_visitor ? vm_lub_lub_phys2d_raycast_all_visitor : NULL, &v_visitor,
      &result, &result_count);
  if (s->visitor_failed) {
    fprintf(stderr, "lub: lub.phys2d.raycast_all visitor: %s\n",
            s->visitor_text);
    s->visitor_failed = vm_lub_visitor_outer;
    r[0].u = 0;
    VM_LUB_LEAVE(vm);
  }
  s->visitor_failed = vm_lub_visitor_outer;
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_RayHit_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static bool vm_lub_lub_phys2d_overlap_aabb_visitor(void *user,
                                                   const LubShapeView *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubVisit *visit = user;
  VmLub *s = visit->s;
  if (s->error || s->visitor_failed)
    return true;
  args[0].p = vm_lub_from_ShapeView(s, a);
  if (tvm_invoke(s->vm, visit->closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_visitor_fail(s);
    return true;
  }
  return rets[0].i != 0;
}
static TvmStatus vm_host_lub_phys2d_overlap_aabb(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_AabbDesc *p_query = a[1].p;
  void *p_visitor = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.overlap_aabb: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubAabbDesc n_query = vm_lub_to_AabbDesc(s, p_query);
  VmLubVisit v_visitor = {s, p_visitor};
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubShapeView *result = {0};
  int32_t result_count = 0;
  bool vm_lub_visitor_outer = s->visitor_failed;
  s->visitor_failed = false;
  LubStatus status = lub_phys2d_overlap_aabb(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL,
      p_visitor ? vm_lub_lub_phys2d_overlap_aabb_visitor : NULL, &v_visitor,
      &result, &result_count);
  if (s->visitor_failed) {
    fprintf(stderr, "lub: lub.phys2d.overlap_aabb visitor: %s\n",
            s->visitor_text);
    s->visitor_failed = vm_lub_visitor_outer;
    r[0].u = 0;
    VM_LUB_LEAVE(vm);
  }
  s->visitor_failed = vm_lub_visitor_outer;
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ShapeView_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_shape_cast(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_ShapeCastDesc *p_query = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.shape_cast: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubShapeCastDesc n_query = vm_lub_to_ShapeCastDesc(s, p_query);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubRayHit result = {0};
  bool has = false;
  LubStatus status = lub_phys2d_shape_cast(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND || !has) ? NULL : vm_lub_from_RayHit(s, &result);
  VM_LUB_LEAVE(vm);
}
static float vm_lub_lub_phys2d_shape_cast_all_visitor(void *user,
                                                      const LubRayHit *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubVisit *visit = user;
  VmLub *s = visit->s;
  if (s->error || s->visitor_failed)
    return 1.0f;
  args[0].p = vm_lub_from_RayHit(s, a);
  if (tvm_invoke(s->vm, visit->closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_visitor_fail(s);
    return 1.0f;
  }
  return rets[0].f;
}
static TvmStatus vm_host_lub_phys2d_shape_cast_all(TvmVm *vm, TvmSlot *a,
                                                   TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_ShapeCastDesc *p_query = a[1].p;
  void *p_visitor = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.shape_cast_all: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubShapeCastDesc n_query = vm_lub_to_ShapeCastDesc(s, p_query);
  VmLubVisit v_visitor = {s, p_visitor};
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubRayHit *result = {0};
  int32_t result_count = 0;
  bool vm_lub_visitor_outer = s->visitor_failed;
  s->visitor_failed = false;
  LubStatus status = lub_phys2d_shape_cast_all(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL,
      p_visitor ? vm_lub_lub_phys2d_shape_cast_all_visitor : NULL, &v_visitor,
      &result, &result_count);
  if (s->visitor_failed) {
    fprintf(stderr, "lub: lub.phys2d.shape_cast_all visitor: %s\n",
            s->visitor_text);
    s->visitor_failed = vm_lub_visitor_outer;
    r[0].u = 0;
    VM_LUB_LEAVE(vm);
  }
  s->visitor_failed = vm_lub_visitor_outer;
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_RayHit_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_cast_mover(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_MoverDesc *p_query = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.cast_mover: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubMoverDesc n_query = vm_lub_to_MoverDesc(s, p_query);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubMoverCast result = {0};
  bool has = false;
  LubStatus status = lub_phys2d_cast_mover(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND || !has)
               ? NULL
               : vm_lub_from_MoverCast(s, &result);
  VM_LUB_LEAVE(vm);
}
static bool vm_lub_lub_phys2d_collide_mover_visitor(void *user,
                                                    const LubMoverPlane *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubVisit *visit = user;
  VmLub *s = visit->s;
  if (s->error || s->visitor_failed)
    return true;
  args[0].p = vm_lub_from_MoverPlane(s, a);
  if (tvm_invoke(s->vm, visit->closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_visitor_fail(s);
    return true;
  }
  return rets[0].i != 0;
}
static TvmStatus vm_host_lub_phys2d_collide_mover(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_MoverDesc *p_query = a[1].p;
  void *p_visitor = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.collide_mover: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubMoverDesc n_query = vm_lub_to_MoverDesc(s, p_query);
  VmLubVisit v_visitor = {s, p_visitor};
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubMoverPlane *result = {0};
  int32_t result_count = 0;
  bool vm_lub_visitor_outer = s->visitor_failed;
  s->visitor_failed = false;
  LubStatus status = lub_phys2d_collide_mover(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL,
      p_visitor ? vm_lub_lub_phys2d_collide_mover_visitor : NULL, &v_visitor,
      &result, &result_count);
  if (s->visitor_failed) {
    fprintf(stderr, "lub: lub.phys2d.collide_mover visitor: %s\n",
            s->visitor_text);
    s->visitor_failed = vm_lub_visitor_outer;
    r[0].u = 0;
    VM_LUB_LEAVE(vm);
  }
  s->visitor_failed = vm_lub_visitor_outer;
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_MoverPlane_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_explode(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_ExplosionDesc *p_desc = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.explode: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubExplosionDesc n_desc = vm_lub_to_ExplosionDesc(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys2d_explode(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                         p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_debug(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  VmLub_DebugOpts *p_opts = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.debug: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubDebugOpts n_opts = vm_lub_to_DebugOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubDebugData result = {0};
  LubStatus status =
      lub_phys2d_debug(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                       p_opts ? &n_opts : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_DebugData(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_profile(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.profile: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubProfile result = {0};
  LubStatus status = lub_phys2d_profile(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Profile(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_counters(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef *p_world = a[0].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys2d.counters: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubCounters result = {0};
  LubStatus status = lub_phys2d_counters(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Counters(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_add_force(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  LubVec2d p_force = *(const LubVec2d *)a[1].p;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.add_force: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys2d_add_force(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                           p_force, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_add_force_center(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  LubVec2d p_force = *(const LubVec2d *)a[1].p;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.add_force_center: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_add_force_center(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), p_force,
      p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_add_impulse(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  LubVec2d p_impulse = *(const LubVec2d *)a[1].p;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.add_impulse: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys2d_add_impulse(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             p_impulse, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_add_impulse_center(TvmVm *vm, TvmSlot *a,
                                                       TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  LubVec2d p_impulse = *(const LubVec2d *)a[1].p;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.add_impulse_center: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_add_impulse_center(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), p_impulse,
      p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_add_torque(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  float p_torque = a[1].f;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.add_torque: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys2d_add_torque(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                            p_torque, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_add_angular_impulse(TvmVm *vm, TvmSlot *a,
                                                        TvmSlot *r,
                                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  float p_impulse = a[1].f;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.add_angular_impulse: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_add_angular_impulse(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), p_impulse,
      p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_set_velocity(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  VmLub_VelocityDesc *p_velocity = a[1].p;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.set_velocity: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubVelocityDesc n_velocity = vm_lub_to_VelocityDesc(s, p_velocity);
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_set_velocity(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
      p_velocity ? &n_velocity : NULL, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_teleport(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  VmLub_PoseDesc *p_pose = a[1].p;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.teleport: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubPoseDesc n_pose = vm_lub_to_PoseDesc(s, p_pose);
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys2d_teleport(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                          p_pose ? &n_pose : NULL, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_set_target(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  VmLub_PoseDesc *p_target = a[1].p;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.set_target: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubPoseDesc n_target = vm_lub_to_PoseDesc(s, p_target);
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_set_target(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
      p_target ? &n_target : NULL, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys2d_set_mass_data(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef *p_body = a[0].p;
  VmLub_MassDataDesc *p_mass_data = a[1].p;
  VmLub_CommandOpts *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys2d.set_mass_data: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubMassDataDesc n_mass_data = vm_lub_to_MassDataDesc(s, p_mass_data);
  LubCommandOpts n_opts = vm_lub_to_CommandOpts(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys2d_set_mass_data(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
      p_mass_data ? &n_mass_data : NULL, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_find_world(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_phys3d_find_world(s->ctx, vm_lub_str(p_key));
  r[0].p = vm_lub_handle_WorldRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_find_body(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  void *p_key = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.find_body: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_phys3d_find_body(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), vm_lub_str(p_key));
  r[0].p = vm_lub_handle_BodyRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_find_shape(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.find_shape: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_phys3d_find_shape(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), vm_lub_str(p_key));
  r[0].p = vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_find_joint(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  void *p_key = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.find_joint: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  result = lub_phys3d_find_joint(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), vm_lub_str(p_key));
  r[0].p = vm_lub_handle_JointRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_world(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_key = a[0].p;
  VmLub_WorldOpts3d *p_opts = a[1].p;
  LubWorldOpts3d n_opts = vm_lub_to_WorldOpts3d(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_phys3d_world(s->ctx, vm_lub_str(p_key),
                                      p_opts ? &n_opts : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_WorldRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_begin(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLub_BeginOpts3d *p_opts = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.begin: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubBeginOpts3d n_opts = vm_lub_to_BeginOpts3d(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys3d_begin(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                       p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_world_info(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.world_info: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubWorldInfo3d result = {0};
  LubStatus status = lub_phys3d_world_info(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_WorldInfo3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_body(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  void *p_key = a[1].p;
  VmLub_BodyDesc3d *p_desc = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.body: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubBodyDesc3d n_desc = vm_lub_to_BodyDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_body(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                      vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_BodyRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_sphere(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_SphereDesc3d *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.sphere: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubSphereDesc3d n_desc = vm_lub_to_SphereDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_sphere(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                        vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_box(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_BoxDesc3d *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.box: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubBoxDesc3d n_desc = vm_lub_to_BoxDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_box(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                     vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_capsule(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_CapsuleDesc3d *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.capsule: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCapsuleDesc3d n_desc = vm_lub_to_CapsuleDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_capsule(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                         vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_cylinder(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_CylinderDesc3d *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.cylinder: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCylinderDesc3d n_desc = vm_lub_to_CylinderDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_cylinder(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                          vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_cone(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_ConeDesc3d *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.cone: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubConeDesc3d n_desc = vm_lub_to_ConeDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_cone(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                      vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_hull(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_HullDesc3d *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.hull: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubHullDesc3d n_desc = vm_lub_to_HullDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_hull(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                      vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_mesh(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_MeshDesc3d *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.mesh: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubMeshDesc3d n_desc = vm_lub_to_MeshDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_mesh(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                      vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_height_field(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_HeightFieldDesc3d *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.height_field: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubHeightFieldDesc3d n_desc = vm_lub_to_HeightFieldDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status = lub_phys3d_height_field(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), vm_lub_str(p_key),
      p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_compound(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  void *p_key = a[1].p;
  VmLub_CompoundDesc3d *p_desc = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.compound: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCompoundDesc3d n_desc = vm_lub_to_CompoundDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_compound(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                          vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_ShapeRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                          void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  void *p_key = a[1].p;
  VmLub_JointDesc3d *p_desc = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.joint: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointDesc3d n_desc = vm_lub_to_JointDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubHandle result = {0};
  LubStatus status =
      lub_phys3d_joint(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                       vm_lub_str(p_key), p_desc ? &n_desc : NULL, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_handle_JointRef3d(s, result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_info(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_info: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubJointInfo3d result = {0};
  LubStatus status = lub_phys3d_joint_info(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_JointInfo3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_force(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_force: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_joint_force(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), (LubVec3d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec3d *)r[0].p = (LubVec3d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_torque(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_torque: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_joint_torque(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), (LubVec3d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec3d *)r[0].p = (LubVec3d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_angle(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_angle: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys3d_joint_angle(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_translation(TvmVm *vm, TvmSlot *a,
                                                      TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_translation: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys3d_joint_translation(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_speed(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_speed: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys3d_joint_speed(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_length(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_length: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys3d_joint_length(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_motor_force(TvmVm *vm, TvmSlot *a,
                                                      TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_motor_force: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys3d_joint_motor_force(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_motor_torque(TvmVm *vm, TvmSlot *a,
                                                       TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_motor_torque: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOptF32 *result = r[0].p;
  LubStatus status = lub_phys3d_joint_motor_torque(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_motor_torque_vector(TvmVm *vm,
                                                              TvmSlot *a,
                                                              TvmSlot *r,
                                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_motor_torque_vector: joint is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  VmLubOpt_Vec3d *result = r[0].p;
  LubStatus status = lub_phys3d_joint_motor_torque_vector(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0), &result->v,
      &result->has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *result = (VmLubOpt_Vec3d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_set_motor(TvmVm *vm, TvmSlot *a,
                                                    TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  VmLub_JointMotorDesc3d *p_desc = a[1].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_set_motor: joint is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointMotorDesc3d n_desc = vm_lub_to_JointMotorDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_joint_set_motor(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_set_limit(TvmVm *vm, TvmSlot *a,
                                                    TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  VmLub_JointLimitDesc3d *p_desc = a[1].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_set_limit: joint is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointLimitDesc3d n_desc = vm_lub_to_JointLimitDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_joint_set_limit(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_set_spring(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  VmLub_JointSpringDesc3d *p_desc = a[1].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_set_spring: joint is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointSpringDesc3d n_desc = vm_lub_to_JointSpringDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_joint_set_spring(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_set_target(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_JointRef3d *p_joint = a[0].p;
  VmLub_JointTargetDesc3d *p_desc = a[1].p;
  if (!p_joint) {
    vm_lub_fail(s, "lub.phys3d.joint_set_target: joint is null");
    VM_LUB_LEAVE(vm);
  }
  LubJointTargetDesc3d n_desc = vm_lub_to_JointTargetDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_joint_set_target(
      s->ctx, (p_joint ? (int32_t)p_joint->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_body_joints(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.body_joints: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubJointView3d *result = {0};
  int32_t result_count = 0;
  LubStatus status =
      lub_phys3d_body_joints(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_JointView3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_cast_mover(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLub_MoverDesc3d *p_query = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.cast_mover: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubMoverDesc3d n_query = vm_lub_to_MoverDesc3d(s, p_query);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubMoverCast3d result = {0};
  bool has = false;
  LubStatus status = lub_phys3d_cast_mover(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND || !has)
               ? NULL
               : vm_lub_from_MoverCast3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static bool vm_lub_lub_phys3d_collide_mover_visitor(void *user,
                                                    const LubMoverPlane3d *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubVisit *visit = user;
  VmLub *s = visit->s;
  if (s->error || s->visitor_failed)
    return true;
  args[0].p = vm_lub_from_MoverPlane3d(s, a);
  if (tvm_invoke(s->vm, visit->closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_visitor_fail(s);
    return true;
  }
  return rets[0].i != 0;
}
static TvmStatus vm_host_lub_phys3d_collide_mover(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLub_MoverDesc3d *p_query = a[1].p;
  void *p_visitor = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.collide_mover: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubMoverDesc3d n_query = vm_lub_to_MoverDesc3d(s, p_query);
  VmLubVisit v_visitor = {s, p_visitor};
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubMoverPlane3d *result = {0};
  int32_t result_count = 0;
  bool vm_lub_visitor_outer = s->visitor_failed;
  s->visitor_failed = false;
  LubStatus status = lub_phys3d_collide_mover(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL,
      p_visitor ? vm_lub_lub_phys3d_collide_mover_visitor : NULL, &v_visitor,
      &result, &result_count);
  if (s->visitor_failed) {
    fprintf(stderr, "lub: lub.phys3d.collide_mover visitor: %s\n",
            s->visitor_text);
    s->visitor_failed = vm_lub_visitor_outer;
    r[0].u = 0;
    VM_LUB_LEAVE(vm);
  }
  s->visitor_failed = vm_lub_visitor_outer;
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_MoverPlane3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_step(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  float p_dt = a[1].f;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.step: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStepInfo3d result = {0};
  LubStatus status = lub_phys3d_step(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), p_dt, &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_StepInfo3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_pose(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.pose: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubPose3d result = {0};
  LubStatus status = lub_phys3d_pose(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Pose3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_pose_by_key(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  void *p_key = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.pose_by_key: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubPose3d result = {0};
  LubStatus status = lub_phys3d_pose_by_key(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), vm_lub_str(p_key),
      &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Pose3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_velocity(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.velocity: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubVelocity3d result = {0};
  LubStatus status = lub_phys3d_velocity(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Velocity3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_mass(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                         void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.mass: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubMassData3d result = {0};
  LubStatus status = lub_phys3d_mass(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_MassData3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_center(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                           void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.center: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_center(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), (LubVec3d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec3d *)r[0].p = (LubVec3d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_world_point(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  LubVec3d p_local_point = *(const LubVec3d *)a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.world_point: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys3d_world_point(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             p_local_point, (LubVec3d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec3d *)r[0].p = (LubVec3d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_local_point(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  LubVec3d p_world_point = *(const LubVec3d *)a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.local_point: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys3d_local_point(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             p_world_point, (LubVec3d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec3d *)r[0].p = (LubVec3d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_velocity_at(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  LubVec3d p_world_point = *(const LubVec3d *)a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.velocity_at: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys3d_velocity_at(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             p_world_point, (LubVec3d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec3d *)r[0].p = (LubVec3d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_add_force(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                              void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  LubVec3d p_force = *(const LubVec3d *)a[1].p;
  VmLub_CommandOpts3d *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.add_force: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts3d n_opts = vm_lub_to_CommandOpts3d(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys3d_add_force(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                           p_force, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_add_force_center(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  LubVec3d p_force = *(const LubVec3d *)a[1].p;
  VmLub_CommandOpts3d *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.add_force_center: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts3d n_opts = vm_lub_to_CommandOpts3d(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_add_force_center(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), p_force,
      p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_add_impulse(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  LubVec3d p_impulse = *(const LubVec3d *)a[1].p;
  VmLub_CommandOpts3d *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.add_impulse: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts3d n_opts = vm_lub_to_CommandOpts3d(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys3d_add_impulse(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             p_impulse, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_add_impulse_center(TvmVm *vm, TvmSlot *a,
                                                       TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  LubVec3d p_impulse = *(const LubVec3d *)a[1].p;
  VmLub_CommandOpts3d *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.add_impulse_center: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts3d n_opts = vm_lub_to_CommandOpts3d(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_add_impulse_center(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), p_impulse,
      p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_add_torque(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  LubVec3d p_torque = *(const LubVec3d *)a[1].p;
  VmLub_CommandOpts3d *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.add_torque: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts3d n_opts = vm_lub_to_CommandOpts3d(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys3d_add_torque(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                            p_torque, p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_add_angular_impulse(TvmVm *vm, TvmSlot *a,
                                                        TvmSlot *r,
                                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  LubVec3d p_impulse = *(const LubVec3d *)a[1].p;
  VmLub_CommandOpts3d *p_opts = a[2].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.add_angular_impulse: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubCommandOpts3d n_opts = vm_lub_to_CommandOpts3d(s, p_opts);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_add_angular_impulse(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), p_impulse,
      p_opts ? &n_opts : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_set_velocity(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  VmLub_VelocityDesc3d *p_desc = a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.set_velocity: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubVelocityDesc3d n_desc = vm_lub_to_VelocityDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_set_velocity(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_teleport(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  VmLub_PoseDesc3d *p_desc = a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.teleport: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubPoseDesc3d n_desc = vm_lub_to_PoseDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys3d_teleport(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                          p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_set_target(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  VmLub_TargetDesc3d *p_desc = a[1].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.set_target: body is null");
    VM_LUB_LEAVE(vm);
  }
  LubTargetDesc3d n_desc = vm_lub_to_TargetDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_phys3d_set_target(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                            p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_contacts(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLubOptI32 p_kind = *(const VmLubOptI32 *)a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.contacts: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubContactEvent3d *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_phys3d_contacts(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_kind.has ? &p_kind.v : NULL, &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ContactEvent3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_body_events(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.body_events: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubBodyEvent3d *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_phys3d_body_events(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), &result,
      &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_BodyEvent3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_sensors(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLubOptI32 p_kind = *(const VmLubOptI32 *)a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.sensors: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubSensorEvent3d *result = {0};
  int32_t result_count = 0;
  LubStatus status =
      lub_phys3d_sensors(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                         p_kind.has ? &p_kind.v : NULL, &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_SensorEvent3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_joint_events(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.joint_events: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubJointEvent3d *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_phys3d_joint_events(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), &result,
      &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_JointEvent3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_raycast(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLub_RaycastDesc3d *p_query = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.raycast: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubRaycastDesc3d n_query = vm_lub_to_RaycastDesc3d(s, p_query);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubRayHit3d result = {0};
  bool has = false;
  LubStatus status =
      lub_phys3d_raycast(s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
                         p_query ? &n_query : NULL, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND || !has) ? NULL
                                             : vm_lub_from_RayHit3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static float vm_lub_lub_phys3d_raycast_all_visitor(void *user,
                                                   const LubRayHit3d *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubVisit *visit = user;
  VmLub *s = visit->s;
  if (s->error || s->visitor_failed)
    return 1.0f;
  args[0].p = vm_lub_from_RayHit3d(s, a);
  if (tvm_invoke(s->vm, visit->closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_visitor_fail(s);
    return 1.0f;
  }
  return rets[0].f;
}
static TvmStatus vm_host_lub_phys3d_raycast_all(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLub_RaycastDesc3d *p_query = a[1].p;
  void *p_visitor = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.raycast_all: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubRaycastDesc3d n_query = vm_lub_to_RaycastDesc3d(s, p_query);
  VmLubVisit v_visitor = {s, p_visitor};
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubRayHit3d *result = {0};
  int32_t result_count = 0;
  bool vm_lub_visitor_outer = s->visitor_failed;
  s->visitor_failed = false;
  LubStatus status = lub_phys3d_raycast_all(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL,
      p_visitor ? vm_lub_lub_phys3d_raycast_all_visitor : NULL, &v_visitor,
      &result, &result_count);
  if (s->visitor_failed) {
    fprintf(stderr, "lub: lub.phys3d.raycast_all visitor: %s\n",
            s->visitor_text);
    s->visitor_failed = vm_lub_visitor_outer;
    r[0].u = 0;
    VM_LUB_LEAVE(vm);
  }
  s->visitor_failed = vm_lub_visitor_outer;
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_RayHit3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static bool vm_lub_lub_phys3d_overlap_aabb_visitor(void *user,
                                                   const LubShapeView3d *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubVisit *visit = user;
  VmLub *s = visit->s;
  if (s->error || s->visitor_failed)
    return true;
  args[0].p = vm_lub_from_ShapeView3d(s, a);
  if (tvm_invoke(s->vm, visit->closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_visitor_fail(s);
    return true;
  }
  return rets[0].i != 0;
}
static TvmStatus vm_host_lub_phys3d_overlap_aabb(TvmVm *vm, TvmSlot *a,
                                                 TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLub_AabbDesc3d *p_query = a[1].p;
  void *p_visitor = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.overlap_aabb: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubAabbDesc3d n_query = vm_lub_to_AabbDesc3d(s, p_query);
  VmLubVisit v_visitor = {s, p_visitor};
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubShapeView3d *result = {0};
  int32_t result_count = 0;
  bool vm_lub_visitor_outer = s->visitor_failed;
  s->visitor_failed = false;
  LubStatus status = lub_phys3d_overlap_aabb(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL,
      p_visitor ? vm_lub_lub_phys3d_overlap_aabb_visitor : NULL, &v_visitor,
      &result, &result_count);
  if (s->visitor_failed) {
    fprintf(stderr, "lub: lub.phys3d.overlap_aabb visitor: %s\n",
            s->visitor_text);
    s->visitor_failed = vm_lub_visitor_outer;
    r[0].u = 0;
    VM_LUB_LEAVE(vm);
  }
  s->visitor_failed = vm_lub_visitor_outer;
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ShapeView3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static bool vm_lub_lub_phys3d_overlap_shape_visitor(void *user,
                                                    const LubShapeView3d *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubVisit *visit = user;
  VmLub *s = visit->s;
  if (s->error || s->visitor_failed)
    return true;
  args[0].p = vm_lub_from_ShapeView3d(s, a);
  if (tvm_invoke(s->vm, visit->closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_visitor_fail(s);
    return true;
  }
  return rets[0].i != 0;
}
static TvmStatus vm_host_lub_phys3d_overlap_shape(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLub_ShapeProxyDesc3d *p_query = a[1].p;
  void *p_visitor = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.overlap_shape: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubShapeProxyDesc3d n_query = vm_lub_to_ShapeProxyDesc3d(s, p_query);
  VmLubVisit v_visitor = {s, p_visitor};
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubShapeView3d *result = {0};
  int32_t result_count = 0;
  bool vm_lub_visitor_outer = s->visitor_failed;
  s->visitor_failed = false;
  LubStatus status = lub_phys3d_overlap_shape(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL,
      p_visitor ? vm_lub_lub_phys3d_overlap_shape_visitor : NULL, &v_visitor,
      &result, &result_count);
  if (s->visitor_failed) {
    fprintf(stderr, "lub: lub.phys3d.overlap_shape visitor: %s\n",
            s->visitor_text);
    s->visitor_failed = vm_lub_visitor_outer;
    r[0].u = 0;
    VM_LUB_LEAVE(vm);
  }
  s->visitor_failed = vm_lub_visitor_outer;
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ShapeView3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_shape_cast(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLub_ShapeProxyDesc3d *p_query = a[1].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.shape_cast: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubShapeProxyDesc3d n_query = vm_lub_to_ShapeProxyDesc3d(s, p_query);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubRayHit3d result = {0};
  bool has = false;
  LubStatus status = lub_phys3d_shape_cast(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND || !has) ? NULL
                                             : vm_lub_from_RayHit3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static float vm_lub_lub_phys3d_shape_cast_all_visitor(void *user,
                                                      const LubRayHit3d *a) {
  TvmSlot args[1] = {{0}}, rets[1] = {{0}};
  VmLubVisit *visit = user;
  VmLub *s = visit->s;
  if (s->error || s->visitor_failed)
    return 1.0f;
  args[0].p = vm_lub_from_RayHit3d(s, a);
  if (tvm_invoke(s->vm, visit->closure, args, 1, rets, 1) != TVM_OK) {
    vm_lub_visitor_fail(s);
    return 1.0f;
  }
  return rets[0].f;
}
static TvmStatus vm_host_lub_phys3d_shape_cast_all(TvmVm *vm, TvmSlot *a,
                                                   TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  VmLub_ShapeProxyDesc3d *p_query = a[1].p;
  void *p_visitor = a[2].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.shape_cast_all: world is null");
    VM_LUB_LEAVE(vm);
  }
  LubShapeProxyDesc3d n_query = vm_lub_to_ShapeProxyDesc3d(s, p_query);
  VmLubVisit v_visitor = {s, p_visitor};
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubRayHit3d *result = {0};
  int32_t result_count = 0;
  bool vm_lub_visitor_outer = s->visitor_failed;
  s->visitor_failed = false;
  LubStatus status = lub_phys3d_shape_cast_all(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0),
      p_query ? &n_query : NULL,
      p_visitor ? vm_lub_lub_phys3d_shape_cast_all_visitor : NULL, &v_visitor,
      &result, &result_count);
  if (s->visitor_failed) {
    fprintf(stderr, "lub: lub.phys3d.shape_cast_all visitor: %s\n",
            s->visitor_text);
    s->visitor_failed = vm_lub_visitor_outer;
    r[0].u = 0;
    VM_LUB_LEAVE(vm);
  }
  s->visitor_failed = vm_lub_visitor_outer;
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_RayHit3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_body_shapes(TvmVm *vm, TvmSlot *a,
                                                TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.body_shapes: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubShapeView3d *result = {0};
  int32_t result_count = 0;
  LubStatus status =
      lub_phys3d_body_shapes(s->ctx, (p_body ? (int32_t)p_body->host_value : 0),
                             &result, &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ShapeView3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_body_contacts(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_BodyRef3d *p_body = a[0].p;
  if (!p_body) {
    vm_lub_fail(s, "lub.phys3d.body_contacts: body is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  const LubContactData3d *result = {0};
  int32_t result_count = 0;
  LubStatus status = lub_phys3d_body_contacts(
      s->ctx, (p_body ? (int32_t)p_body->host_value : 0), &result,
      &result_count);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND)
               ? NULL
               : vm_lub_from_ContactData3d_list(s, NULL, result, result_count);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_shape_raycast(TvmVm *vm, TvmSlot *a,
                                                  TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef3d *p_shape = a[0].p;
  VmLub_RaycastDesc3d *p_query = a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys3d.shape_raycast: shape is null");
    VM_LUB_LEAVE(vm);
  }
  LubRaycastDesc3d n_query = vm_lub_to_RaycastDesc3d(s, p_query);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubShapeRayHit3d result = {0};
  bool has = false;
  LubStatus status = lub_phys3d_shape_raycast(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0),
      p_query ? &n_query : NULL, &result, &has);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND || !has)
               ? NULL
               : vm_lub_from_ShapeRayHit3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_shape_closest_point(TvmVm *vm, TvmSlot *a,
                                                        TvmSlot *r,
                                                        void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef3d *p_shape = a[0].p;
  LubVec3d p_point = *(const LubVec3d *)a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys3d.shape_closest_point: shape is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_shape_closest_point(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0), p_point,
      (LubVec3d *)r[0].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  if (status == LUB_NOT_FOUND)
    *(LubVec3d *)r[0].p = (LubVec3d){0};
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_shape_aabb(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef3d *p_shape = a[0].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys3d.shape_aabb: shape is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubAabb3d result = {0};
  LubStatus status = lub_phys3d_shape_aabb(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Aabb3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_shape_info(TvmVm *vm, TvmSlot *a,
                                               TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef3d *p_shape = a[0].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys3d.shape_info: shape is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubShapeInfo3d result = {0};
  LubStatus status = lub_phys3d_shape_info(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_ShapeInfo3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_shape_set_material(TvmVm *vm, TvmSlot *a,
                                                       TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef3d *p_shape = a[0].p;
  VmLub_MaterialDesc3d *p_desc = a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys3d.shape_set_material: shape is null");
    VM_LUB_LEAVE(vm);
  }
  LubMaterialDesc3d n_desc = vm_lub_to_MaterialDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_shape_set_material(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_shape_set_filter(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef3d *p_shape = a[0].p;
  VmLub_FilterDesc3d *p_filter = a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys3d.shape_set_filter: shape is null");
    VM_LUB_LEAVE(vm);
  }
  LubFilterDesc3d n_filter = vm_lub_to_FilterDesc3d(s, p_filter);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_shape_set_filter(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0),
      p_filter ? &n_filter : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_shape_set_events(TvmVm *vm, TvmSlot *a,
                                                     TvmSlot *r, void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_ShapeRef3d *p_shape = a[0].p;
  VmLub_ShapeEventsDesc3d *p_desc = a[1].p;
  if (!p_shape) {
    vm_lub_fail(s, "lub.phys3d.shape_set_events: shape is null");
    VM_LUB_LEAVE(vm);
  }
  LubShapeEventsDesc3d n_desc = vm_lub_to_ShapeEventsDesc3d(s, p_desc);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status = lub_phys3d_shape_set_events(
      s->ctx, (p_shape ? (int32_t)p_shape->host_value : 0),
      p_desc ? &n_desc : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_profile(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.profile: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubProfile3d result = {0};
  LubStatus status = lub_phys3d_profile(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p = (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Profile3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_phys3d_counters(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                             void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_WorldRef3d *p_world = a[0].p;
  if (!p_world) {
    vm_lub_fail(s, "lub.phys3d.counters: world is null");
    VM_LUB_LEAVE(vm);
  }
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubCounters3d result = {0};
  LubStatus status = lub_phys3d_counters(
      s->ctx, (p_world ? (int32_t)p_world->host_value : 0), &result);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  r[0].p =
      (status == LUB_NOT_FOUND) ? NULL : vm_lub_from_Counters3d(s, &result);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_png_load(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                      void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubView n_bytes = {0};
  LubStr n_error = {0};
  LubStatus status =
      lub_png_load(s->ctx, vm_lub_str(p_path), &n_bytes, (int32_t *)a[2].p,
                   (int32_t *)a[3].p, (int32_t *)a[4].p, (int32_t *)a[5].p,
                   (int32_t *)a[6].p, (int32_t *)a[7].p, &n_error);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[1].p = vm_lub_view_Bytes(s, n_bytes);
  *(void **)a[8].p = vm_lub_string(s, n_error);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lub_png_write(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                       void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  void *p_path = a[0].p;
  VmLub_Bytes *p_bytes = a[1].p;
  int32_t p_width = a[2].i;
  int32_t p_height = a[3].i;
  VmLubOptI32 p_stride = *(const VmLubOptI32 *)a[4].p;
  LubView n_bytes = {0};
  if (p_bytes)
    n_bytes = vm_lub_view_load(s, p_bytes->host_value);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubStatus status =
      lub_png_write(s->ctx, vm_lub_str(p_path), n_bytes.ptr, n_bytes.len,
                    p_width, p_height, p_stride.has ? &p_stride.v : NULL);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  VM_LUB_LEAVE(vm);
}
static TvmStatus vm_host_lubx_vorbis_decode(TvmVm *vm, TvmSlot *a, TvmSlot *r,
                                            void *user) {
  (void)a;
  (void)r;
  VM_LUB_ENTER();
  VmLub_Bytes *p_data = a[0].p;
  LubView n_data = {0};
  if (p_data)
    n_data = vm_lub_view_load(s, p_data->host_value);
  if (s->error)
    VM_LUB_LEAVE(vm);
  LubView n_pcm = {0};
  LubStatus status = lubx_vorbis_decode(s->ctx, n_data.ptr, n_data.len, &n_pcm,
                                        (int32_t *)a[2].p, (int32_t *)a[3].p);
  vm_lub_check(s, status);
  if (s->error)
    VM_LUB_LEAVE(vm);
  *(void **)a[1].p = vm_lub_view_Bytes(s, n_pcm);
  VM_LUB_LEAVE(vm);
}
/* Sets up the state (once, on a zero-filled VmLub). Returns 0 on failure */
static int vm_lub_init(VmLub *s, LubContext *ctx) {
  size_t n = sizeof(vm_lub_type_names) / sizeof(vm_lub_type_names[0]);
  s->ctx = ctx;
  s->types = calloc(n, sizeof(VmLubType));
  if (!s->types)
    return 0;
  for (size_t i = 0; i < n; i++)
    s->types[i].name = vm_lub_type_names[i];
  return 1;
}
/* Turns EventData into a VM object (OnEvent in src/vm_player.c) */
static void *vm_lub_event(VmLub *s, const LubEventData *e) {
  return vm_lub_from_EventData(s, e);
}
static const struct {
  const char *name, *params, *rets;
  TvmHostFn fn;
} vm_lub_hosts[] = {
    {"lub.bytes.get", "oi", "i", vm_host_lub_bytes_get},
    {"lub.gfx.main_tex", "", "o", vm_host_lub_gfx_main_tex},
    {"lub.xr.active", "", "b", vm_host_lub_xr_active},
    {"lub.xr.focused", "", "b", vm_host_lub_xr_focused},
    {"lub.xr.view", "iff", "o", vm_host_lub_xr_view},
    {"lub.xr.input", "i", "o", vm_host_lub_xr_input},
    {"lub.app.config", "o", "", vm_host_lub_app_config},
    {"lub.app.quit", "i", "", vm_host_lub_app_quit},
    {"lub.app.args", "", "o", vm_host_lub_app_args},
    {"lub.app.restart", "o", "", vm_host_lub_app_restart},
    {"lub.app.use", "sss", "o", vm_host_lub_app_use},
    {"lub.app.inputs", "s", "o", vm_host_lub_app_inputs},
    {"lub.app.step", "oofo", "b", vm_host_lub_app_step},
    {"lub.app.status", "o", "o", vm_host_lub_app_status},
    {"lub.app.send_event", "oo", "b", vm_host_lub_app_send_event},
    {"lub.app.save", "oi&s", "b", vm_host_lub_app_save},
    {"lub.app.load", "oi&s", "b", vm_host_lub_app_load},
    {"lub.app.drop", "i", "", vm_host_lub_app_drop},
    {"lub.gfx.begin_pass", "o", "", vm_host_lub_gfx_begin_pass},
    {"lub.gfx.end_pass", "", "", vm_host_lub_gfx_end_pass},
    {"lub.gfx.use_shader", "sssS{int?}", "o", vm_host_lub_gfx_use_shader},
    {"lub.gfx.use_shader_compute", "ssS{int?}", "o",
     vm_host_lub_gfx_use_shader_compute},
    {"lub.gfx.use_buffer", "sioS{int?}", "o", vm_host_lub_gfx_use_buffer},
    {"lub.gfx.use_buffer_array", "sioiS{int?}", "o",
     vm_host_lub_gfx_use_buffer_array},
    {"lub.gfx.use_buffer_ints", "sioS{int?}", "o",
     vm_host_lub_gfx_use_buffer_ints},
    {"lub.gfx.use_buffer_empty", "siiS{int?}", "o",
     vm_host_lub_gfx_use_buffer_empty},
    {"lub.gfx.use_texture", "siiioS{int?}o", "o", vm_host_lub_gfx_use_texture},
    {"lub.gfx.use_texture_bytes", "siiioS{int?}o", "o",
     vm_host_lub_gfx_use_texture_bytes},
    {"lub.gfx.frame_buffer", "io", "o", vm_host_lub_gfx_frame_buffer},
    {"lub.gfx.frame_buffer_array", "ioi", "o",
     vm_host_lub_gfx_frame_buffer_array},
    {"lub.gfx.frame_buffer_ints", "io", "o", vm_host_lub_gfx_frame_buffer_ints},
    {"lub.gfx.lookup_texture", "s", "o", vm_host_lub_gfx_lookup_texture},
    {"lub.gfx.lookup_shader", "s", "o", vm_host_lub_gfx_lookup_shader},
    {"lub.gfx.lookup_buffer", "s", "o", vm_host_lub_gfx_lookup_buffer},
    {"lub.gfx.resource_info", "i&s&i", "b", vm_host_lub_gfx_resource_info},
    {"lub.gfx.pick", "oiio", "", vm_host_lub_gfx_pick},
    {"lub.gfx.pick_result", "o", "o", vm_host_lub_gfx_pick_result},
    {"lub.gfx.readback", "s", "o", vm_host_lub_gfx_readback},
    {"lub.gfx.read_texture", "ooS{int?}&i&o&i&i&i&i&i&i&s", "",
     vm_host_lub_gfx_read_texture},
    {"lub.gfx.draw", "iooi", "", vm_host_lub_gfx_draw},
    {"lub.gfx.bindings_set_texture", "oso", "",
     vm_host_lub_gfx_bindings_set_texture},
    {"lub.gfx.bindings_set_buffer", "oso", "",
     vm_host_lub_gfx_bindings_set_buffer},
    {"lub.gfx.bindings_set_frame_range", "oso", "",
     vm_host_lub_gfx_bindings_set_frame_range},
    {"lub.gfx.bindings_set_floats", "oso", "",
     vm_host_lub_gfx_bindings_set_floats},
    {"lub.gfx.bindings_set4", "osiffff", "", vm_host_lub_gfx_bindings_set4},
    {"lub.gfx.bindings_set16", "osffffffffffffffff", "",
     vm_host_lub_gfx_bindings_set16},
    {"lub.gfx.bindings_set_float_array", "oso", "",
     vm_host_lub_gfx_bindings_set_float_array},
    {"lub.gfx.bindings_clear", "o", "", vm_host_lub_gfx_bindings_clear},
    {"lub.gfx.dispatch", "iiioo", "", vm_host_lub_gfx_dispatch},
    {"lub.gfx.size", "&i&i", "", vm_host_lub_gfx_size},
    {"lub.input.key_down", "s", "b", vm_host_lub_input_key_down},
    {"lub.input.key_pressed", "s", "b", vm_host_lub_input_key_pressed},
    {"lub.input.key_released", "s", "b", vm_host_lub_input_key_released},
    {"lub.input.mouse_down", "S{int?}", "b", vm_host_lub_input_mouse_down},
    {"lub.input.mouse_pressed", "S{int?}", "b",
     vm_host_lub_input_mouse_pressed},
    {"lub.input.mouse_released", "S{int?}", "b",
     vm_host_lub_input_mouse_released},
    {"lub.input.mouse_pos", "&f&f", "", vm_host_lub_input_mouse_pos},
    {"lub.input.mouse_delta", "&f&f", "", vm_host_lub_input_mouse_delta},
    {"lub.input.focused", "", "b", vm_host_lub_input_focused},
    {"lub.input.capture_mouse", "b", "b", vm_host_lub_input_capture_mouse},
    {"lub.input.gamepad_connected", "i", "b",
     vm_host_lub_input_gamepad_connected},
    {"lub.input.gamepad_axis", "ii", "f", vm_host_lub_input_gamepad_axis},
    {"lub.input.gamepad_down", "ii", "b", vm_host_lub_input_gamepad_down},
    {"lub.input.gamepad_pressed", "ii", "b", vm_host_lub_input_gamepad_pressed},
    {"lub.input.gamepad_released", "ii", "b",
     vm_host_lub_input_gamepad_released},
    {"lub.io.load_text", "s&s&i&i&s", "", vm_host_lub_io_load_text},
    {"lub.io.save_text", "ss", "", vm_host_lub_io_save_text},
    {"lub.io.load_bytes", "s&o&i&i&s", "", vm_host_lub_io_load_bytes},
    {"lub.io.stat", "s&i&i&i", "", vm_host_lub_io_stat},
    {"lub.io.list", "s&s", "", vm_host_lub_io_list},
    {"lub.io.remove", "s&s", "b", vm_host_lub_io_remove},
    {"lub.io.real_path", "s&s", "", vm_host_lub_io_real_path},
    {"lub.io.load_gltf", "s&o&i&i&s", "", vm_host_lub_io_load_gltf},
    {"lub.io.interleave_pn", "o", "o", vm_host_lub_io_interleave_pn},
    {"lub.io.interleave_pncm", "o", "o", vm_host_lub_io_interleave_pncm},
    {"lub.io.interleave_pncmw", "o", "o", vm_host_lub_io_interleave_pncmw},
    {"lub.io.interleave_pnu", "o", "o", vm_host_lub_io_interleave_pnu},
    {"lub.io.interleave_pnut", "o", "o", vm_host_lub_io_interleave_pnut},
    {"lub.mesh.surface_nets", "oiiiS{float?}S{float?}S{float?}S{float?}", "o",
     vm_host_lub_mesh_surface_nets},
    {"lub.mesh.sdf_mesh", "oiiS{float?}", "o", vm_host_lub_mesh_sdf_mesh},
    {"lub.font.metrics", "o", "o", vm_host_lub_font_metrics},
    {"lub.font.glyph", "oif", "o", vm_host_lub_font_glyph},
    {"lub.font.glyph_mesh", "oiS{float?}", "o", vm_host_lub_font_glyph_mesh},
    {"lub.font.kern", "oii", "f", vm_host_lub_font_kern},
    {"lub.ui.render", "", "", vm_host_lub_ui_render},
    {"lub.ui.begin_window", "s", "b", vm_host_lub_ui_begin_window},
    {"lub.ui.end_window", "", "", vm_host_lub_ui_end_window},
    {"lub.ui.text", "s", "", vm_host_lub_ui_text},
    {"lub.ui.button", "s", "b", vm_host_lub_ui_button},
    {"lub.ui.checkbox", "sb", "b", vm_host_lub_ui_checkbox},
    {"lub.ui.slider_float", "sfff", "f", vm_host_lub_ui_slider_float},
    {"lub.ui.slider_int", "siii", "i", vm_host_lub_ui_slider_int},
    {"lub.ui.drag_float", "sfS{float?}S{float?}S{float?}", "f",
     vm_host_lub_ui_drag_float},
    {"lub.ui.color_edit3", "sfff&f&f&f", "", vm_host_lub_ui_color_edit3},
    {"lub.ui.separator", "", "", vm_host_lub_ui_separator},
    {"lub.ui.same_line", "", "", vm_host_lub_ui_same_line},
    {"lub.ui.tree_node", "sS{bool?}", "b", vm_host_lub_ui_tree_node},
    {"lub.ui.tree_pop", "", "", vm_host_lub_ui_tree_pop},
    {"lub.ui.set_next_window", "ffff", "", vm_host_lub_ui_set_next_window},
    {"lub.ui.want_capture_mouse", "", "b", vm_host_lub_ui_want_capture_mouse},
    {"lub.host.available", "", "b", vm_host_lub_host_available},
    {"lub.host.send", "ss", "", vm_host_lub_host_send},
    {"lub.host.poll", "&s&s", "", vm_host_lub_host_poll},
    {"lub.audio.snd", "soiiS{int?}", "S{int?}", vm_host_lub_audio_snd},
    {"lub.audio.snd_bytes", "soiiS{int?}", "S{int?}",
     vm_host_lub_audio_snd_bytes},
    {"lub.audio.decode", "o&o&i&i", "", vm_host_lub_audio_decode},
    {"lub.audio.play", "io", "b", vm_host_lub_audio_play},
    {"lub.audio.voice", "sio", "b", vm_host_lub_audio_voice},
    {"lub.audio.master_volume", "f", "", vm_host_lub_audio_master_volume},
    {"lub.audio.info", "", "o", vm_host_lub_audio_info},
    {"lub.sys.is_web", "", "b", vm_host_lub_sys_is_web},
    {"lub.sys.fnv1a64", "s", "i", vm_host_lub_sys_fnv1a64},
    {"lub.sys.actual_fps", "", "f", vm_host_lub_sys_actual_fps},
    {"lub.sys.seconds", "", "f", vm_host_lub_sys_seconds},
    {"lub.sys.take_trace", "o", "o", vm_host_lub_sys_take_trace},
    {"lub.sys.take_trace_for", "so", "o", vm_host_lub_sys_take_trace_for},
    {"lub.sys.take_values", "o", "o", vm_host_lub_sys_take_values},
    {"lub.sys.inspect", "siio", "o", vm_host_lub_sys_inspect},
    {"lub.sys.inspect_instances", "iio", "o",
     vm_host_lub_sys_inspect_instances},
    {"lub.sys.inspect_pin", "sso", "", vm_host_lub_sys_inspect_pin},
    {"lub.sys.inspect_set", "ss&so", "b", vm_host_lub_sys_inspect_set},
    {"lub.sys.inspect_pinned", "sso", "b", vm_host_lub_sys_inspect_pinned},
    {"lub.sys.profile_lines", "bo", "", vm_host_lub_sys_profile_lines},
    {"lub.sys.take_profile", "o", "o", vm_host_lub_sys_take_profile},
    {"lub.sys.take_gc_pauses", "o", "o", vm_host_lub_sys_take_gc_pauses},
    {"lub.sys.take_kept", "o", "o", vm_host_lub_sys_take_kept},
    {"lub.sys.take_gpu_passes", "o", "o", vm_host_lub_sys_take_gpu_passes},
    {"lub.profiler.enabled", "", "b", vm_host_lub_profiler_enabled},
    {"lub.profiler.begin_scope", "s", "", vm_host_lub_profiler_begin_scope},
    {"lub.profiler.end_scope", "s", "", vm_host_lub_profiler_end_scope},
    {"lub.profiler.reset", "", "", vm_host_lub_profiler_reset},
    {"lub.profiler.report", "s", "", vm_host_lub_profiler_report},
    {"lub.phys2d.find_world", "s", "o", vm_host_lub_phys2d_find_world},
    {"lub.phys2d.find_body", "os", "o", vm_host_lub_phys2d_find_body},
    {"lub.phys2d.find_shape", "os", "o", vm_host_lub_phys2d_find_shape},
    {"lub.phys2d.find_chain", "os", "o", vm_host_lub_phys2d_find_chain},
    {"lub.phys2d.find_joint", "os", "o", vm_host_lub_phys2d_find_joint},
    {"lub.phys2d.world", "so", "o", vm_host_lub_phys2d_world},
    {"lub.phys2d.begin", "oo", "", vm_host_lub_phys2d_begin},
    {"lub.phys2d.world_info", "o", "o", vm_host_lub_phys2d_world_info},
    {"lub.phys2d.body", "oso", "o", vm_host_lub_phys2d_body},
    {"lub.phys2d.box", "oso", "o", vm_host_lub_phys2d_box},
    {"lub.phys2d.circle", "oso", "o", vm_host_lub_phys2d_circle},
    {"lub.phys2d.capsule", "oso", "o", vm_host_lub_phys2d_capsule},
    {"lub.phys2d.segment", "oso", "o", vm_host_lub_phys2d_segment},
    {"lub.phys2d.polygon", "oso", "o", vm_host_lub_phys2d_polygon},
    {"lub.phys2d.chain", "oso", "o", vm_host_lub_phys2d_chain},
    {"lub.phys2d.chain_segments", "o", "o", vm_host_lub_phys2d_chain_segments},
    {"lub.phys2d.joint", "oso", "o", vm_host_lub_phys2d_joint},
    {"lub.phys2d.joint_info", "o", "o", vm_host_lub_phys2d_joint_info},
    {"lub.phys2d.joint_force", "o", "S{Lub.Vec2d}",
     vm_host_lub_phys2d_joint_force},
    {"lub.phys2d.joint_torque", "o", "f", vm_host_lub_phys2d_joint_torque},
    {"lub.phys2d.joint_angle", "o", "S{float?}",
     vm_host_lub_phys2d_joint_angle},
    {"lub.phys2d.joint_translation", "o", "S{float?}",
     vm_host_lub_phys2d_joint_translation},
    {"lub.phys2d.joint_speed", "o", "S{float?}",
     vm_host_lub_phys2d_joint_speed},
    {"lub.phys2d.joint_length", "o", "S{float?}",
     vm_host_lub_phys2d_joint_length},
    {"lub.phys2d.joint_motor_force", "o", "S{float?}",
     vm_host_lub_phys2d_joint_motor_force},
    {"lub.phys2d.joint_motor_torque", "o", "S{float?}",
     vm_host_lub_phys2d_joint_motor_torque},
    {"lub.phys2d.joint_set_motor", "oo", "",
     vm_host_lub_phys2d_joint_set_motor},
    {"lub.phys2d.joint_set_limit", "oo", "",
     vm_host_lub_phys2d_joint_set_limit},
    {"lub.phys2d.joint_set_spring", "oo", "",
     vm_host_lub_phys2d_joint_set_spring},
    {"lub.phys2d.joint_set_target", "oo", "",
     vm_host_lub_phys2d_joint_set_target},
    {"lub.phys2d.step", "of", "o", vm_host_lub_phys2d_step},
    {"lub.phys2d.pose", "o", "o", vm_host_lub_phys2d_pose},
    {"lub.phys2d.pose_by_key", "os", "o", vm_host_lub_phys2d_pose_by_key},
    {"lub.phys2d.velocity", "o", "o", vm_host_lub_phys2d_velocity},
    {"lub.phys2d.mass", "o", "o", vm_host_lub_phys2d_mass},
    {"lub.phys2d.center", "o", "S{Lub.Vec2d}", vm_host_lub_phys2d_center},
    {"lub.phys2d.world_point", "oS{Lub.Vec2d}", "S{Lub.Vec2d}",
     vm_host_lub_phys2d_world_point},
    {"lub.phys2d.local_point", "oS{Lub.Vec2d}", "S{Lub.Vec2d}",
     vm_host_lub_phys2d_local_point},
    {"lub.phys2d.velocity_at", "oS{Lub.Vec2d}", "S{Lub.Vec2d}",
     vm_host_lub_phys2d_velocity_at},
    {"lub.phys2d.body_shapes", "o", "o", vm_host_lub_phys2d_body_shapes},
    {"lub.phys2d.body_joints", "o", "o", vm_host_lub_phys2d_body_joints},
    {"lub.phys2d.body_contacts", "o", "o", vm_host_lub_phys2d_body_contacts},
    {"lub.phys2d.shape_test_point", "oS{Lub.Vec2d}", "b",
     vm_host_lub_phys2d_shape_test_point},
    {"lub.phys2d.shape_raycast", "oo", "o", vm_host_lub_phys2d_shape_raycast},
    {"lub.phys2d.shape_closest_point", "oS{Lub.Vec2d}", "S{Lub.Vec2d}",
     vm_host_lub_phys2d_shape_closest_point},
    {"lub.phys2d.shape_aabb", "o", "o", vm_host_lub_phys2d_shape_aabb},
    {"lub.phys2d.shape_info", "o", "o", vm_host_lub_phys2d_shape_info},
    {"lub.phys2d.shape_set_material", "oo", "",
     vm_host_lub_phys2d_shape_set_material},
    {"lub.phys2d.shape_set_filter", "oo", "",
     vm_host_lub_phys2d_shape_set_filter},
    {"lub.phys2d.shape_set_events", "oo", "",
     vm_host_lub_phys2d_shape_set_events},
    {"lub.phys2d.contacts", "oS{int?}", "o", vm_host_lub_phys2d_contacts},
    {"lub.phys2d.body_events", "o", "o", vm_host_lub_phys2d_body_events},
    {"lub.phys2d.sensors", "oS{int?}", "o", vm_host_lub_phys2d_sensors},
    {"lub.phys2d.raycast", "oo", "o", vm_host_lub_phys2d_raycast},
    {"lub.phys2d.raycast_all", "ooo", "o", vm_host_lub_phys2d_raycast_all},
    {"lub.phys2d.overlap_aabb", "ooo", "o", vm_host_lub_phys2d_overlap_aabb},
    {"lub.phys2d.shape_cast", "oo", "o", vm_host_lub_phys2d_shape_cast},
    {"lub.phys2d.shape_cast_all", "ooo", "o",
     vm_host_lub_phys2d_shape_cast_all},
    {"lub.phys2d.cast_mover", "oo", "o", vm_host_lub_phys2d_cast_mover},
    {"lub.phys2d.collide_mover", "ooo", "o", vm_host_lub_phys2d_collide_mover},
    {"lub.phys2d.explode", "oo", "", vm_host_lub_phys2d_explode},
    {"lub.phys2d.debug", "oo", "o", vm_host_lub_phys2d_debug},
    {"lub.phys2d.profile", "o", "o", vm_host_lub_phys2d_profile},
    {"lub.phys2d.counters", "o", "o", vm_host_lub_phys2d_counters},
    {"lub.phys2d.add_force", "oS{Lub.Vec2d}o", "",
     vm_host_lub_phys2d_add_force},
    {"lub.phys2d.add_force_center", "oS{Lub.Vec2d}o", "",
     vm_host_lub_phys2d_add_force_center},
    {"lub.phys2d.add_impulse", "oS{Lub.Vec2d}o", "",
     vm_host_lub_phys2d_add_impulse},
    {"lub.phys2d.add_impulse_center", "oS{Lub.Vec2d}o", "",
     vm_host_lub_phys2d_add_impulse_center},
    {"lub.phys2d.add_torque", "ofo", "", vm_host_lub_phys2d_add_torque},
    {"lub.phys2d.add_angular_impulse", "ofo", "",
     vm_host_lub_phys2d_add_angular_impulse},
    {"lub.phys2d.set_velocity", "ooo", "", vm_host_lub_phys2d_set_velocity},
    {"lub.phys2d.teleport", "ooo", "", vm_host_lub_phys2d_teleport},
    {"lub.phys2d.set_target", "ooo", "", vm_host_lub_phys2d_set_target},
    {"lub.phys2d.set_mass_data", "ooo", "", vm_host_lub_phys2d_set_mass_data},
    {"lub.phys3d.find_world", "s", "o", vm_host_lub_phys3d_find_world},
    {"lub.phys3d.find_body", "os", "o", vm_host_lub_phys3d_find_body},
    {"lub.phys3d.find_shape", "os", "o", vm_host_lub_phys3d_find_shape},
    {"lub.phys3d.find_joint", "os", "o", vm_host_lub_phys3d_find_joint},
    {"lub.phys3d.world", "so", "o", vm_host_lub_phys3d_world},
    {"lub.phys3d.begin", "oo", "", vm_host_lub_phys3d_begin},
    {"lub.phys3d.world_info", "o", "o", vm_host_lub_phys3d_world_info},
    {"lub.phys3d.body", "oso", "o", vm_host_lub_phys3d_body},
    {"lub.phys3d.sphere", "oso", "o", vm_host_lub_phys3d_sphere},
    {"lub.phys3d.box", "oso", "o", vm_host_lub_phys3d_box},
    {"lub.phys3d.capsule", "oso", "o", vm_host_lub_phys3d_capsule},
    {"lub.phys3d.cylinder", "oso", "o", vm_host_lub_phys3d_cylinder},
    {"lub.phys3d.cone", "oso", "o", vm_host_lub_phys3d_cone},
    {"lub.phys3d.hull", "oso", "o", vm_host_lub_phys3d_hull},
    {"lub.phys3d.mesh", "oso", "o", vm_host_lub_phys3d_mesh},
    {"lub.phys3d.height_field", "oso", "o", vm_host_lub_phys3d_height_field},
    {"lub.phys3d.compound", "oso", "o", vm_host_lub_phys3d_compound},
    {"lub.phys3d.joint", "oso", "o", vm_host_lub_phys3d_joint},
    {"lub.phys3d.joint_info", "o", "o", vm_host_lub_phys3d_joint_info},
    {"lub.phys3d.joint_force", "o", "S{Lub.Vec3d}",
     vm_host_lub_phys3d_joint_force},
    {"lub.phys3d.joint_torque", "o", "S{Lub.Vec3d}",
     vm_host_lub_phys3d_joint_torque},
    {"lub.phys3d.joint_angle", "o", "S{float?}",
     vm_host_lub_phys3d_joint_angle},
    {"lub.phys3d.joint_translation", "o", "S{float?}",
     vm_host_lub_phys3d_joint_translation},
    {"lub.phys3d.joint_speed", "o", "S{float?}",
     vm_host_lub_phys3d_joint_speed},
    {"lub.phys3d.joint_length", "o", "S{float?}",
     vm_host_lub_phys3d_joint_length},
    {"lub.phys3d.joint_motor_force", "o", "S{float?}",
     vm_host_lub_phys3d_joint_motor_force},
    {"lub.phys3d.joint_motor_torque", "o", "S{float?}",
     vm_host_lub_phys3d_joint_motor_torque},
    {"lub.phys3d.joint_motor_torque_vector", "o", "S{Lub.Vec3d?}",
     vm_host_lub_phys3d_joint_motor_torque_vector},
    {"lub.phys3d.joint_set_motor", "oo", "",
     vm_host_lub_phys3d_joint_set_motor},
    {"lub.phys3d.joint_set_limit", "oo", "",
     vm_host_lub_phys3d_joint_set_limit},
    {"lub.phys3d.joint_set_spring", "oo", "",
     vm_host_lub_phys3d_joint_set_spring},
    {"lub.phys3d.joint_set_target", "oo", "",
     vm_host_lub_phys3d_joint_set_target},
    {"lub.phys3d.body_joints", "o", "o", vm_host_lub_phys3d_body_joints},
    {"lub.phys3d.cast_mover", "oo", "o", vm_host_lub_phys3d_cast_mover},
    {"lub.phys3d.collide_mover", "ooo", "o", vm_host_lub_phys3d_collide_mover},
    {"lub.phys3d.step", "of", "o", vm_host_lub_phys3d_step},
    {"lub.phys3d.pose", "o", "o", vm_host_lub_phys3d_pose},
    {"lub.phys3d.pose_by_key", "os", "o", vm_host_lub_phys3d_pose_by_key},
    {"lub.phys3d.velocity", "o", "o", vm_host_lub_phys3d_velocity},
    {"lub.phys3d.mass", "o", "o", vm_host_lub_phys3d_mass},
    {"lub.phys3d.center", "o", "S{Lub.Vec3d}", vm_host_lub_phys3d_center},
    {"lub.phys3d.world_point", "oS{Lub.Vec3d}", "S{Lub.Vec3d}",
     vm_host_lub_phys3d_world_point},
    {"lub.phys3d.local_point", "oS{Lub.Vec3d}", "S{Lub.Vec3d}",
     vm_host_lub_phys3d_local_point},
    {"lub.phys3d.velocity_at", "oS{Lub.Vec3d}", "S{Lub.Vec3d}",
     vm_host_lub_phys3d_velocity_at},
    {"lub.phys3d.add_force", "oS{Lub.Vec3d}o", "",
     vm_host_lub_phys3d_add_force},
    {"lub.phys3d.add_force_center", "oS{Lub.Vec3d}o", "",
     vm_host_lub_phys3d_add_force_center},
    {"lub.phys3d.add_impulse", "oS{Lub.Vec3d}o", "",
     vm_host_lub_phys3d_add_impulse},
    {"lub.phys3d.add_impulse_center", "oS{Lub.Vec3d}o", "",
     vm_host_lub_phys3d_add_impulse_center},
    {"lub.phys3d.add_torque", "oS{Lub.Vec3d}o", "",
     vm_host_lub_phys3d_add_torque},
    {"lub.phys3d.add_angular_impulse", "oS{Lub.Vec3d}o", "",
     vm_host_lub_phys3d_add_angular_impulse},
    {"lub.phys3d.set_velocity", "oo", "", vm_host_lub_phys3d_set_velocity},
    {"lub.phys3d.teleport", "oo", "", vm_host_lub_phys3d_teleport},
    {"lub.phys3d.set_target", "oo", "", vm_host_lub_phys3d_set_target},
    {"lub.phys3d.contacts", "oS{int?}", "o", vm_host_lub_phys3d_contacts},
    {"lub.phys3d.body_events", "o", "o", vm_host_lub_phys3d_body_events},
    {"lub.phys3d.sensors", "oS{int?}", "o", vm_host_lub_phys3d_sensors},
    {"lub.phys3d.joint_events", "o", "o", vm_host_lub_phys3d_joint_events},
    {"lub.phys3d.raycast", "oo", "o", vm_host_lub_phys3d_raycast},
    {"lub.phys3d.raycast_all", "ooo", "o", vm_host_lub_phys3d_raycast_all},
    {"lub.phys3d.overlap_aabb", "ooo", "o", vm_host_lub_phys3d_overlap_aabb},
    {"lub.phys3d.overlap_shape", "ooo", "o", vm_host_lub_phys3d_overlap_shape},
    {"lub.phys3d.shape_cast", "oo", "o", vm_host_lub_phys3d_shape_cast},
    {"lub.phys3d.shape_cast_all", "ooo", "o",
     vm_host_lub_phys3d_shape_cast_all},
    {"lub.phys3d.body_shapes", "o", "o", vm_host_lub_phys3d_body_shapes},
    {"lub.phys3d.body_contacts", "o", "o", vm_host_lub_phys3d_body_contacts},
    {"lub.phys3d.shape_raycast", "oo", "o", vm_host_lub_phys3d_shape_raycast},
    {"lub.phys3d.shape_closest_point", "oS{Lub.Vec3d}", "S{Lub.Vec3d}",
     vm_host_lub_phys3d_shape_closest_point},
    {"lub.phys3d.shape_aabb", "o", "o", vm_host_lub_phys3d_shape_aabb},
    {"lub.phys3d.shape_info", "o", "o", vm_host_lub_phys3d_shape_info},
    {"lub.phys3d.shape_set_material", "oo", "",
     vm_host_lub_phys3d_shape_set_material},
    {"lub.phys3d.shape_set_filter", "oo", "",
     vm_host_lub_phys3d_shape_set_filter},
    {"lub.phys3d.shape_set_events", "oo", "",
     vm_host_lub_phys3d_shape_set_events},
    {"lub.phys3d.profile", "o", "o", vm_host_lub_phys3d_profile},
    {"lub.phys3d.counters", "o", "o", vm_host_lub_phys3d_counters},
    {"lub.png.load", "s&o&i&i&i&i&i&i&s", "", vm_host_lub_png_load},
    {"lub.png.write", "soiiS{int?}", "", vm_host_lub_png_write},
    {"lubx.vorbis.decode", "o&o&i&i", "", vm_host_lubx_vorbis_decode},
    {NULL, NULL, NULL, NULL},
};
/* Registers all host functions (before tvm_load). The caller sets s->vm.
 * Returns 0 on failure */
static int vm_lub_register(VmLub *s, TvmVm *vm) {
  for (int i = 0; vm_lub_hosts[i].name; i++)
    if (!tvm_host(vm, vm_lub_hosts[i].name, vm_lub_hosts[i].params,
                  vm_lub_hosts[i].rets, vm_lub_hosts[i].fn, s))
      return 0;
  return 1;
}
