// Immediate-mode layer over Box3D.
// The game declares worlds, bodies, shapes and joints by key every frame.
// Tables by key hold the object of Box3D that stands for each of them.
#include "physics_box3d.h"

#include "api_internal.h"
#include "digest.h"

#include <SDL3/SDL.h>
#include <box3d/box3d.h>
#include <box3d/collision.h>
#include <box3d/constants.h>
#include <box3d/math_functions.h>
#include <math.h>
#include <stdlib.h>
#include <string.h>

// ---------------------------------------------------------------- tables

// The order in which the buckets are walked decides which ids Box3D gives out
// again, and with them the numbers of a simulation. Another size or another
// hash of the keys makes recordings differ.
#define BODY_BUCKETS 256u
#define SHAPE_BUCKETS 64u
#define JOINT_BUCKETS 128u

// What everything that is declared by key starts with.
// An entry stands for a living object of Box3D: when that is made anew the
// entry stays, and with it the ref that the game has; when it is destroyed for
// good, the entry goes and the ref is stale.
typedef struct Phys3dEntry {
  struct Phys3dEntry *next;
  char *key;
  int32_t handle;
  uint64_t seen; // generation of the world at the last declaration
  uint64_t made; // hash of the values that it was made from
} Phys3dEntry;

typedef struct Phys3dShape {
  Phys3dEntry entry;
  struct Phys3dBody *body;
  b3ShapeId id;
  LubPhys3dShapeKind kind;
  // The values that it has now. tag and material_name are owned.
  LubShapeOptions options;
  // A mesh with materials, or a compound: the material of the options does not
  // reach its surface.
  bool own_materials;
  // Box3D keeps only a pointer to these.
  b3MeshData *mesh;
  b3HeightFieldData *height_field;
  b3CompoundData *compound;
  // Box3D sorts the triangles of a mesh and the parts of a compound. For the
  // number of one there, this is its number in the list of the game.
  int32_t *places;
  // The App.declare_epoch in which the game gave the list that it is made of
  // under a version that it counts, 0 for one of Io and for a form without a
  // list (see app_forget_versions)
  int64_t counted_epoch;
} Phys3dShape;

typedef struct Phys3dBody {
  Phys3dEntry entry;
  struct Phys3dWorld *world;
  b3BodyId id;
  Phys3dEntry *shapes[SHAPE_BUCKETS];
  // Its event in the list of the world, if moved_in is the last Step.
  uint64_t moved_in;
  int32_t moved_at;
} Phys3dBody;

typedef struct Phys3dJoint {
  Phys3dEntry entry;
  LubPhys3dJointType type;
  b3JointId id;
  Phys3dBody *a, *b;
  uint64_t applied;     // hash of the values that it has now
  uint64_t strained_in; // the last Step that has an event of it
} Phys3dJoint;

// On the heap, or in the memory of a frame.
typedef struct Phys3dList {
  void *items;
  int32_t count, cap;
  App *frame;
} Phys3dList;

// A shape that is gone, for the End events that still name its id.
typedef struct Phys3dBuried {
  uint64_t id;
  LubShapeView3d view;
} Phys3dBuried;

typedef enum Phys3dCommandKind {
  COMMAND_FORCE,
  COMMAND_FORCE_AT,
  COMMAND_IMPULSE,
  COMMAND_IMPULSE_AT,
  COMMAND_TORQUE,
  COMMAND_ANGULAR_IMPULSE,
  COMMAND_VELOCITY,
  COMMAND_TELEPORT,
  COMMAND_TARGET,
} Phys3dCommandKind;

// What the game asked for between two Steps.
typedef struct Phys3dCommand {
  Phys3dCommandKind kind;
  int32_t body;    // handle
  b3BodyId target; // the body as it was made when the game asked
  bool wake;
  b3Vec3 vector; // force, impulse, torque, velocity or position
  b3Vec3 second; // point or angular velocity
  b3Quat rotation;
  float seconds;
} Phys3dCommand;

typedef struct Phys3dWorld {
  Phys3dEntry entry;
  Phys3dState *state;
  b3WorldId id;
  float fixed_dt;
  int32_t substeps, max_steps;
  double accumulator;
  uint64_t generation; // counts Begin
  bool begun, prune, begin_missed;
  Phys3dEntry *bodies[BODY_BUCKETS];
  Phys3dEntry *joints[JOINT_BUCKETS];
  Phys3dList commands; // Phys3dCommand
  Phys3dList buried;   // Phys3dBuried, since the last fixed step
  // What happened in the last Step. The strings are on the heap.
  uint64_t steps;         // counts Step
  Phys3dList contacts[3]; // LubContactEvent3d, by LubPhys3dEventKind
  Phys3dList sensors[2];  // LubSensorEvent3d, by LubPhys3dEventKind
  Phys3dList moves;       // LubBodyEvent3d
  Phys3dList strained;    // LubJointView3d
  LubStepInfo last;
} Phys3dWorld;

static void *need(void *memory) {
  if (!memory) {
    SDL_Log("phys3d: out of memory");
    abort();
  }
  return memory;
}

static void *list_insert(Phys3dList *list, int32_t at, size_t size) {
  if (list->count == list->cap) {
    int32_t cap = list->cap ? list->cap * 2 : 16;
    size_t bytes = (size_t)cap * size;
    if (list->frame) {
      void *items = lub_api_frame_memory(list->frame, bytes);
      if (list->count > 0)
        memcpy(items, list->items, (size_t)list->count * size);
      list->items = items;
    } else {
      list->items = need(SDL_realloc(list->items, bytes));
    }
    list->cap = cap;
  }
  char *item = (char *)list->items + (size_t)at * size;
  memmove(item + size, item, (size_t)(list->count - at) * size);
  list->count++;
  return memset(item, 0, size);
}

static void *list_push(Phys3dList *list, size_t size) {
  return list_insert(list, list->count, size);
}

static Phys3dEntry **entry_bucket(Phys3dEntry **table, uint32_t buckets,
                                  const char *key) {
  return &table[phys_hash_str32(key) & (buckets - 1)];
}

static void *entry_find(Phys3dEntry **table, uint32_t buckets,
                        const char *key) {
  Phys3dEntry *e = *entry_bucket(table, buckets, key);
  while (e && strcmp(e->key, key) != 0)
    e = e->next;
  return e;
}

static void *entry_add(Phys3dState *state, Phys3dEntry **table,
                       uint32_t buckets, const char *key, size_t size,
                       PhysHandleKind kind) {
  Phys3dEntry *e = need(SDL_calloc(1, size));
  Phys3dEntry **bucket = entry_bucket(table, buckets, key);
  e->key = need(phys_strdup(key));
  e->handle = phys_handle_alloc(&state->handles, e, kind);
  if (!e->handle)
    need(NULL);
  e->next = *bucket;
  *bucket = e;
  return e;
}

// Takes the entry at *at out of its bucket and frees it.
static void entry_free(Phys3dState *state, Phys3dEntry **at) {
  Phys3dEntry *e = *at;
  *at = e->next;
  phys_handle_release(&state->handles, e->handle);
  SDL_free(e->key);
  SDL_free(e);
}

// Where the entry hangs, for entry_free.
static Phys3dEntry **entry_link(Phys3dEntry **table, uint32_t buckets,
                                const Phys3dEntry *e) {
  Phys3dEntry **at = entry_bucket(table, buckets, e->key);
  while (*at != e)
    at = &(*at)->next;
  return at;
}

// ----------------------------------------------------------- conversions

static b3Vec3 b3_of(LubVec3 v) { return (b3Vec3){v.x, v.y, v.z}; }
static LubVec3 vec3_of(b3Vec3 v) { return (LubVec3){v.x, v.y, v.z}; }
// Any length will do for the game, 0 is no rotation.
static b3Quat quat_of(LubQuat q) {
  return b3NormalizeQuat((b3Quat){{q.x, q.y, q.z}, q.w});
}
static LubQuat lub_quat_of(b3Quat q) {
  return (LubQuat){q.v.x, q.v.y, q.v.z, q.s};
}
static b3BodyType body_type(LubPhys3dBodyType t) {
  return t == LUB_PHYS3D_BODY_TYPE_DYNAMIC     ? b3_dynamicBody
         : t == LUB_PHYS3D_BODY_TYPE_KINEMATIC ? b3_kinematicBody
                                               : b3_staticBody;
}
static b3SurfaceMaterial surface(LubSurfaceMaterial m) {
  b3SurfaceMaterial out = b3DefaultSurfaceMaterial();
  out.friction = m.friction;
  out.restitution = m.restitution;
  out.userMaterialId = (uint64_t)m.material_id;
  return out;
}

static uint64_t hash_vec3(uint64_t h, LubVec3 v) {
  return phys_hash_f32(phys_hash_f32(phys_hash_f32(h, v.x), v.y), v.z);
}
static uint64_t hash_quat(uint64_t h, LubQuat q) {
  b3Quat n = quat_of(q);
  return phys_hash_f32(hash_vec3(h, vec3_of(n.v)), n.s);
}

// ------------------------------------------------------- what is a mistake
// The library skips a bad value with a line in the log, so it is refused here.
// Each function gives the words for the error, or NULL.

static bool finite1(float v) { return b3IsValidFloat(v); }
static bool finite3(LubVec3 v) { return b3IsValidVec3(b3_of(v)); }
static bool finite4(LubQuat q) {
  return finite1(q.x) && finite1(q.y) && finite1(q.z) && finite1(q.w);
}
static bool zero_or_more(float v) { return finite1(v) && v >= 0.0f; }
static bool more_than_zero(float v) { return finite1(v) && v > 0.0f; }
static bool has_length(LubVec3 v) {
  return more_than_zero(b3LengthSquared(b3_of(v)) - 1e-12f);
}

static const char *world_mistake(const LubWorldOptions3d *o) {
  if (!finite3(o->gravity))
    return "Gravity must be finite";
  if (!zero_or_more(o->hit_event_threshold))
    return "HitEventThreshold must be at least 0";
  if (!more_than_zero(o->fixed_dt))
    return "FixedDt must be more than 0";
  if (o->substeps < 1 || o->max_steps < 1)
    return "Substeps and MaxSteps must be at least 1";
  return NULL;
}

static const char *body_mistake(const LubBodyOptions3d *o) {
  if (o->type != LUB_PHYS3D_BODY_TYPE_STATIC &&
      o->type != LUB_PHYS3D_BODY_TYPE_KINEMATIC &&
      o->type != LUB_PHYS3D_BODY_TYPE_DYNAMIC)
    return "Type is none of Phys3dBodyType";
  if (!finite3(o->position) || !finite4(o->rotation) || !finite3(o->velocity) ||
      !finite3(o->angular_velocity) || !finite1(o->gravity_scale))
    return "Position, Rotation, Velocity, AngularVelocity and GravityScale "
           "must be finite";
  if (!zero_or_more(o->sleep_threshold) || !zero_or_more(o->linear_damping) ||
      !zero_or_more(o->angular_damping))
    return "SleepThreshold, LinearDamping and AngularDamping must be at least "
           "0";
  return NULL;
}

static const char *surface_mistake(float friction, float restitution) {
  return zero_or_more(friction) && zero_or_more(restitution)
             ? NULL
             : "Friction and Restitution must be at least 0";
}

static const char *sphere_mistake(const LubSphereShape3d *s) {
  if (!more_than_zero(s->radius))
    return "the Radius of a sphere must be more than 0";
  return finite3(s->center) ? NULL : "the Center of a sphere must be finite";
}

static const char *box_mistake(const LubBoxShape3d *s) {
  if (!more_than_zero(s->half_size.x) || !more_than_zero(s->half_size.y) ||
      !more_than_zero(s->half_size.z))
    return "the HalfSize of a box must be more than 0";
  return finite3(s->center) && finite4(s->rotation)
             ? NULL
             : "the Center and Rotation of a box must be finite";
}

static const char *capsule_mistake(const LubCapsuleShape3d *s) {
  if (!more_than_zero(s->radius))
    return "the Radius of a capsule must be more than 0";
  if (!finite3(s->a) || !finite3(s->b))
    return "the ends of a capsule must be finite";
  return b3DistanceSquared(b3_of(s->a), b3_of(s->b)) > 1e-12f
             ? NULL
             : "the ends of a capsule must be apart";
}

static const char *solid_mistake(const LubSolidShape3d *s) {
  switch (s->which) {
  case LUB_SOLID_SHAPE3D_SPHERE_SHAPE3D:
    return sphere_mistake(&s->of.sphere_shape3d);
  case LUB_SOLID_SHAPE3D_BOX_SHAPE3D:
    return box_mistake(&s->of.box_shape3d);
  case LUB_SOLID_SHAPE3D_CAPSULE_SHAPE3D:
    return capsule_mistake(&s->of.capsule_shape3d);
  }
  return "the form is none of SolidShape3d";
}

// The lists of a form are checked when they are read, in make_*.
static const char *shape_mistake(const Phys3dBody *b, const LubShape3d *form,
                                 const LubShapeOptions *o) {
  if (!zero_or_more(o->density))
    return "Density must be at least 0";
  const char *wrong = surface_mistake(o->friction, o->restitution);
  if (wrong)
    return wrong;
  bool is_static = b3Body_GetType(b->id) == b3_staticBody;
  switch (form->which) {
  case LUB_SHAPE3D_SPHERE_SHAPE3D:
    return sphere_mistake(&form->of.sphere_shape3d);
  case LUB_SHAPE3D_BOX_SHAPE3D:
    return box_mistake(&form->of.box_shape3d);
  case LUB_SHAPE3D_CAPSULE_SHAPE3D:
    return capsule_mistake(&form->of.capsule_shape3d);
  case LUB_SHAPE3D_CYLINDER_SHAPE3D: {
    const LubCylinderShape3d *s = &form->of.cylinder_shape3d;
    if (!more_than_zero(s->height) || !more_than_zero(s->radius) ||
        !finite1(s->center_y))
      return "the Height and Radius of a cylinder must be more than 0";
    return s->sides >= 4 && s->sides <= 32
               ? NULL
               : "the Sides of a cylinder must be from 4 to 32";
  }
  case LUB_SHAPE3D_CONE_SHAPE3D: {
    const LubConeShape3d *s = &form->of.cone_shape3d;
    if (!more_than_zero(s->height) || !more_than_zero(s->bottom_radius) ||
        !zero_or_more(s->top_radius))
      return "the Height and BottomRadius of a cone must be more than 0, "
             "TopRadius at least 0";
    return s->sides >= 4 && s->sides <= 32
               ? NULL
               : "the Sides of a cone must be from 4 to 32";
  }
  case LUB_SHAPE3D_HULL_SHAPE3D: {
    int32_t most = form->of.hull_shape3d.max_vertices;
    return most >= 4 && most <= B3_MAX_HULL_VERTICES
               ? NULL
               : "the MaxVertices of a hull must be from 4 to 128";
  }
  case LUB_SHAPE3D_MESH_SHAPE3D: {
    const LubMeshShape3d *s = &form->of.mesh_shape3d;
    return finite3(s->scale) && finite1(s->weld_tolerance)
               ? NULL
               : "the Scale and WeldTolerance of a mesh must be finite";
  }
  case LUB_SHAPE3D_HEIGHT_FIELD_SHAPE3D: {
    const LubHeightFieldShape3d *s = &form->of.height_field_shape3d;
    if (!is_static)
      return "a height field needs a static body";
    if (s->x_count < 2 || s->z_count < 2)
      return "the XCount and ZCount of a height field must be at least 2";
    return more_than_zero(s->scale.x) && more_than_zero(s->scale.y) &&
                   more_than_zero(s->scale.z)
               ? NULL
               : "the Scale of a height field must be more than 0";
  }
  case LUB_SHAPE3D_COMPOUND_SHAPE3D:
    if (!is_static)
      return "a compound needs a static body";
    return o->sensor ? "a compound cannot be a sensor" : NULL;
  }
  return "the form is none of Shape3d";
}

static const char *spring_mistake(bool has, LubJointSpring s) {
  return !has || (zero_or_more(s.hertz) && zero_or_more(s.damping_ratio))
             ? NULL
             : "the Hertz and DampingRatio of a spring must be at least 0";
}

static const char *limit_mistake(bool has, LubJointLimit l) {
  return !has || (finite1(l.lower) && finite1(l.upper) && l.lower <= l.upper)
             ? NULL
             : "the Lower of a limit must not be more than the Upper";
}

// Box3D knows no turns, so an angle outside of these is never reached.
static const char *angle_limit_mistake(bool has, LubJointLimit l) {
  return !has || (l.lower >= -B3_PI && l.upper <= B3_PI)
             ? limit_mistake(has, l)
             : "the Limit of an angle must be from -pi to pi";
}

static const char *motor_mistake(bool has, LubJointMotor m) {
  return !has || (finite1(m.speed) && zero_or_more(m.max_strength))
             ? NULL
             : "the Speed of a motor must be finite, MaxStrength at least 0";
}

static const char *either(const char *a, const char *b) { return a ? a : b; }

static const char *drive_mistake(bool has_spring, LubJointSpring spring,
                                 bool has_limit, LubJointLimit limit,
                                 bool has_motor, LubJointMotor motor) {
  return either(
      spring_mistake(has_spring, spring),
      either(limit_mistake(has_limit, limit), motor_mistake(has_motor, motor)));
}

static const char *kind_mistake(const LubJointKind3d *kind) {
  static const char no_axis[] = "Axis must have a length";
  switch (kind->which) {
  case LUB_JOINT_KIND3D_DISTANCE_JOINT3D: {
    const LubDistanceJoint3d *k = &kind->of.distance_joint3d;
    if (!more_than_zero(k->length))
      return "Length must be more than 0";
    if (k->has_limit && !zero_or_more(k->limit.lower))
      return "the Lower of a distance must be at least 0";
    return drive_mistake(k->has_spring, k->spring, k->has_limit, k->limit,
                         k->has_motor, k->motor);
  }
  case LUB_JOINT_KIND3D_FILTER_JOINT3D:
    return NULL;
  case LUB_JOINT_KIND3D_MOTOR_JOINT3D: {
    const LubMotorJoint3d *k = &kind->of.motor_joint3d;
    if (!finite3(k->velocity) || !finite3(k->angular_velocity))
      return "Velocity and AngularVelocity must be finite";
    if (!zero_or_more(k->max_force) || !zero_or_more(k->max_torque) ||
        !zero_or_more(k->max_spring_force) ||
        !zero_or_more(k->max_spring_torque))
      return "MaxForce, MaxTorque, MaxSpringForce and MaxSpringTorque must be "
             "at least 0";
    return either(spring_mistake(true, k->linear_spring),
                  spring_mistake(true, k->angular_spring));
  }
  case LUB_JOINT_KIND3D_PARALLEL_JOINT3D: {
    const LubParallelJoint3d *k = &kind->of.parallel_joint3d;
    if (!has_length(k->axis))
      return no_axis;
    if (!zero_or_more(k->max_torque))
      return "MaxTorque must be at least 0";
    return spring_mistake(true, k->spring);
  }
  case LUB_JOINT_KIND3D_PRISMATIC_JOINT3D: {
    const LubPrismaticJoint3d *k = &kind->of.prismatic_joint3d;
    if (!has_length(k->axis))
      return no_axis;
    if (!finite1(k->target))
      return "Target must be finite";
    return drive_mistake(k->has_spring, k->spring, k->has_limit, k->limit,
                         k->has_motor, k->motor);
  }
  case LUB_JOINT_KIND3D_REVOLUTE_JOINT3D: {
    const LubRevoluteJoint3d *k = &kind->of.revolute_joint3d;
    if (!has_length(k->axis))
      return no_axis;
    if (!(fabsf(k->target_angle) <= B3_PI))
      return "TargetAngle must be from -pi to pi";
    return either(angle_limit_mistake(k->has_limit, k->limit),
                  drive_mistake(k->has_spring, k->spring, k->has_limit,
                                k->limit, k->has_motor, k->motor));
  }
  case LUB_JOINT_KIND3D_SPHERICAL_JOINT3D: {
    const LubSphericalJoint3d *k = &kind->of.spherical_joint3d;
    if (!has_length(k->axis))
      return no_axis;
    if (!finite4(k->target_rotation) || !finite3(k->motor_velocity))
      return "TargetRotation and MotorVelocity must be finite";
    if (!zero_or_more(k->motor_max_torque))
      return "MotorMaxTorque must be at least 0";
    if (k->has_cone_limit &&
        !(k->cone_limit >= 0.0f && k->cone_limit <= 0.5f * B3_PI))
      return "ConeLimit must be from 0 to pi / 2";
    return either(spring_mistake(k->has_spring, k->spring),
                  angle_limit_mistake(k->has_twist_limit, k->twist_limit));
  }
  case LUB_JOINT_KIND3D_WELD_JOINT3D: {
    const LubWeldJoint3d *k = &kind->of.weld_joint3d;
    return either(spring_mistake(k->has_linear_spring, k->linear_spring),
                  spring_mistake(k->has_angular_spring, k->angular_spring));
  }
  case LUB_JOINT_KIND3D_WHEEL_JOINT3D: {
    const LubWheelJoint3d *k = &kind->of.wheel_joint3d;
    if (!has_length(k->axis) || !has_length(k->spin_axis))
      return "Axis and SpinAxis must have a length";
    if (b3LengthSquared(b3Cross(b3Normalize(b3_of(k->axis)),
                                b3Normalize(b3_of(k->spin_axis)))) < 1e-6f)
      return "Axis and SpinAxis must not be parallel";
    if (k->has_steering &&
        (!finite1(k->steering.angle) || !zero_or_more(k->steering.max_torque)))
      return "the Angle of Steering must be finite, MaxTorque at least 0";
    return either(
        drive_mistake(k->has_spring, k->spring, k->has_limit, k->limit,
                      k->has_motor, k->motor),
        either(spring_mistake(k->has_steering, k->steering.spring),
               limit_mistake(k->has_steering_limit, k->steering_limit)));
  }
  case LUB_JOINT_KIND3D_MOTION_LOCK_JOINT3D:
    return finite4(kind->of.motion_lock_joint3d.rotation)
               ? NULL
               : "Rotation must be finite";
  }
  return "Kind is none of JointKind3d";
}

static const char *joint_mistake(const LubJointOptions3d *o) {
  if (!finite3(o->anchor_a) || !finite3(o->anchor_b) ||
      !finite4(o->rest_rotation))
    return "AnchorA, AnchorB and RestRotation must be finite";
  if (!zero_or_more(o->force_threshold) || !zero_or_more(o->torque_threshold))
    return "ForceThreshold and TorqueThreshold must be at least 0";
  return either(spring_mistake(true, o->constraint), kind_mistake(&o->kind));
}

// ----------------------------------------------------------------- views

// The strings are those of the entry, so the view is good only until the game
// declares the shape again.
static LubShapeView3d live_view(const Phys3dShape *s) {
  return (LubShapeView3d){
      .body = phys_str(s->body->entry.key),
      .shape = phys_str(s->entry.key),
      .tag = s->options.tag,
      .material_name = s->options.material_name,
      .material_id = s->options.material_id,
      .valid = true,
  };
}

static LubJointView3d live_joint(const Phys3dJoint *j) {
  return (LubJointView3d){
      .joint = phys_str(j->entry.key),
      .type = j->type,
      .a = phys_str(j->a->entry.key),
      .b = phys_str(j->b->entry.key),
  };
}

// Moves the strings to a place of their own, one behind the other: into the
// memory of the frame for the game, or without a frame onto the heap, where
// the first string is what is to be freed.
static void move_text(App *frame, LubStr *const strings[], int count) {
  size_t size = 0;
  for (int i = 0; i < count; ++i)
    size += (size_t)strings[i]->len;
  char *text =
      frame ? lub_api_frame_memory(frame, size) : need(SDL_malloc(size));
  for (int i = 0; i < count; ++i) {
    LubStr *s = strings[i];
    if (s->len > 0)
      memcpy(text, s->ptr, (size_t)s->len);
    s->ptr = text;
    text += s->len;
  }
}

// For the game: good until the end of the frame.
static LubShapeView3d give_view(App *app, LubShapeView3d v) {
  LubStr *strings[] = {&v.body, &v.shape, &v.tag, &v.material_name};
  move_text(app, strings, 4);
  return v;
}

static LubJointView3d give_joint(App *app, LubJointView3d v) {
  LubStr *strings[] = {&v.joint, &v.a, &v.b};
  move_text(app, strings, 3);
  return v;
}

// For the world: good until text_free of the first string.
static LubShapeView3d keep_view(LubShapeView3d v) { return give_view(NULL, v); }
static LubJointView3d keep_joint(LubJointView3d v) {
  return give_joint(NULL, v);
}

static void text_free(LubStr first) { SDL_free((char *)first.ptr); }

static Phys3dShape *shape_of(b3ShapeId id) { return b3Shape_GetUserData(id); }

// ---------------------------------------------------------------- destroy

// Box3D tells of the end of a contact in the step after the shape was
// destroyed, and then only by its id.
static void bury(Phys3dShape *s) {
  Phys3dBuried *b = list_push(&s->body->world->buried, sizeof(*b));
  b->id = b3StoreShapeId(s->id);
  b->view = keep_view(live_view(s));
  b->view.valid = false;
}

static void clear_buried(Phys3dWorld *w) {
  Phys3dBuried *buried = w->buried.items;
  for (int32_t i = 0; i < w->buried.count; ++i)
    text_free(buried[i].view.body);
  w->buried.count = 0;
}

static void clear_events(Phys3dWorld *w) {
  for (int k = 0; k < 3; ++k) {
    LubContactEvent3d *events = w->contacts[k].items;
    for (int32_t i = 0; i < w->contacts[k].count; ++i) {
      text_free(events[i].a.body);
      text_free(events[i].b.body);
    }
    w->contacts[k].count = 0;
  }
  for (int k = 0; k < 2; ++k) {
    LubSensorEvent3d *events = w->sensors[k].items;
    for (int32_t i = 0; i < w->sensors[k].count; ++i) {
      text_free(events[i].sensor.body);
      text_free(events[i].visitor.body);
    }
    w->sensors[k].count = 0;
  }
  LubBodyEvent3d *moves = w->moves.items;
  for (int32_t i = 0; i < w->moves.count; ++i)
    text_free(moves[i].body);
  w->moves.count = 0;
  LubJointView3d *strained = w->strained.items;
  for (int32_t i = 0; i < w->strained.count; ++i)
    text_free(strained[i].joint);
  w->strained.count = 0;
}

// The shape can be gone from Box3D already, with its body.
static void unmake_shape(Phys3dShape *s) {
  if (B3_IS_NON_NULL(s->id)) {
    bury(s);
    if (b3Shape_IsValid(s->id))
      b3DestroyShape(s->id, true);
    s->id = b3_nullShapeId;
  }
  if (s->mesh)
    b3DestroyMesh(s->mesh);
  if (s->height_field)
    b3DestroyHeightField(s->height_field);
  if (s->compound)
    b3DestroyCompound(s->compound);
  SDL_free(s->places);
  s->mesh = NULL;
  s->height_field = NULL;
  s->compound = NULL;
  s->places = NULL;
}

static void destroy_shape(Phys3dEntry **at) {
  Phys3dShape *s = (Phys3dShape *)*at;
  Phys3dState *state = s->body->world->state;
  unmake_shape(s);
  text_free(s->options.tag);
  text_free(s->options.material_name);
  entry_free(state, at);
}

static void free_shapes(Phys3dBody *b) {
  for (uint32_t i = 0; i < SHAPE_BUCKETS; ++i) {
    while (b->shapes[i])
      destroy_shape(&b->shapes[i]);
  }
}

static void destroy_joint(Phys3dState *state, Phys3dEntry **at) {
  b3DestroyJoint(((Phys3dJoint *)*at)->id, true);
  entry_free(state, at);
}

// Shapes and joints of a body go with it.
static void unmake_body(Phys3dBody *b) {
  Phys3dWorld *w = b->world;
  for (uint32_t i = 0; i < JOINT_BUCKETS; ++i) {
    for (Phys3dEntry **at = &w->joints[i]; *at;) {
      Phys3dJoint *j = (Phys3dJoint *)*at;
      if (j->a == b || j->b == b)
        destroy_joint(w->state, at);
      else
        at = &j->entry.next;
    }
  }
  b3DestroyBody(b->id);
  free_shapes(b);
}

// Leaves the entry of the world.
static void unmake_world(Phys3dWorld *w) {
  b3DestroyWorld(w->id);
  for (uint32_t i = 0; i < JOINT_BUCKETS; ++i) {
    while (w->joints[i])
      entry_free(w->state, &w->joints[i]);
  }
  for (uint32_t i = 0; i < BODY_BUCKETS; ++i) {
    while (w->bodies[i]) {
      free_shapes((Phys3dBody *)w->bodies[i]);
      entry_free(w->state, &w->bodies[i]);
    }
  }
  clear_events(w);
  clear_buried(w);
  w->commands.count = 0;
  w->accumulator = 0.0;
  w->begun = false;
  w->begin_missed = false;
  w->last = (LubStepInfo){0};
}

// Only the entry and its lists.
static void world_free(Phys3dEntry **at) {
  Phys3dWorld *w = (Phys3dWorld *)*at;
  for (int k = 0; k < 3; ++k)
    SDL_free(w->contacts[k].items);
  for (int k = 0; k < 2; ++k)
    SDL_free(w->sensors[k].items);
  SDL_free(w->moves.items);
  SDL_free(w->strained.items);
  SDL_free(w->commands.items);
  SDL_free(w->buried.items);
  entry_free(w->state, at);
}

void phys3d_state_init(Phys3dState *state) {
  memset(state, 0, sizeof(*state));
  phys_handles_init(&state->handles);
}

void phys3d_state_shutdown(Phys3dState *state) {
  for (uint32_t i = 0; i < PHYS3D_WORLD_BUCKETS; ++i) {
    while (state->worlds[i]) {
      unmake_world((Phys3dWorld *)state->worlds[i]);
      world_free(&state->worlds[i]);
    }
  }
  phys_handles_free(&state->handles);
  memset(state, 0, sizeof(*state));
}

static void forget_versions(Phys3dBody *b, int64_t after) {
  for (uint32_t i = 0; i < SHAPE_BUCKETS; ++i)
    for (Phys3dEntry *e = b->shapes[i]; e; e = e->next)
      if (((Phys3dShape *)e)->counted_epoch > after)
        e->made = 0;
}

void phys3d_state_forget_versions(Phys3dState *state, int64_t after) {
  for (uint32_t i = 0; i < PHYS3D_WORLD_BUCKETS; ++i)
    for (Phys3dEntry *w = state->worlds[i]; w; w = w->next)
      for (uint32_t k = 0; k < BODY_BUCKETS; ++k)
        for (Phys3dEntry *b = ((Phys3dWorld *)w)->bodies[k]; b; b = b->next)
          forget_versions((Phys3dBody *)b, after);
}

// ------------------------------------------------------------------ refs
// Each of these gives false or NULL after lub_api_fail.

static bool check_outside(App *app, const char *fn) {
  if (app->phys3.callback_depth == 0)
    return true;
  lub_api_fail(app, "%s: Phys3d cannot be called from a function of Step", fn);
  return false;
}

static void *check_ref(App *app, int32_t handle, PhysHandleKind kind,
                       const char *what, const char *fn) {
  if (!check_outside(app, fn))
    return NULL;
  void *entry = phys_handle_get(&app->phys3.handles, handle, kind);
  if (!entry)
    lub_api_fail(app, "%s: the %s is gone, or was never declared", fn, what);
  return entry;
}

static Phys3dWorld *check_world(App *app, LubWorldRef3d ref, const char *fn) {
  return check_ref(app, ref.id, PHYS_HANDLE_WORLD, "world", fn);
}

static Phys3dBody *check_body(App *app, LubBodyRef3d ref, const char *fn) {
  return check_ref(app, ref.id, PHYS_HANDLE_BODY, "body", fn);
}

static Phys3dShape *check_shape(App *app, LubShapeRef3d ref, const char *fn) {
  return check_ref(app, ref.id, PHYS_HANDLE_SHAPE, "shape", fn);
}

static Phys3dJoint *check_joint(App *app, LubJointRef3d ref, const char *fn) {
  return check_ref(app, ref.id, PHYS_HANDLE_JOINT, "joint", fn);
}

static bool has_begun(App *app, const Phys3dWorld *w, const char *fn) {
  if (w->begun)
    return true;
  lub_api_fail(app, "%s: call Phys3d.Begin(world) first", fn);
  return false;
}

static Phys3dWorld *check_begun(App *app, LubWorldRef3d ref, const char *fn) {
  Phys3dWorld *w = check_world(app, ref, fn);
  return w && has_begun(app, w, fn) ? w : NULL;
}

// What is put on a body goes with it. That is in the next Step for a body that
// was not declared since Begin, unless this Begin keeps those.
static bool check_stays(App *app, const Phys3dBody *b, const char *fn) {
  const Phys3dWorld *w = b->world;
  if (!has_begun(app, w, fn))
    return false;
  if (!w->prune || b->entry.seen == w->generation)
    return true;
  lub_api_fail(app, "%s: declare body '%s' first", fn, b->entry.key);
  return false;
}

static bool check_key(App *app, LubStr key, char out[PHYS_KEY_MAX],
                      const char *fn) {
  if (key.len <= 0) {
    lub_api_fail(app, "%s: the key is empty", fn);
    return false;
  }
  if (!lub_str_copy(key, out, PHYS_KEY_MAX)) {
    lub_api_fail(app, "%s: the key is longer than %d bytes", fn,
                 PHYS_KEY_MAX - 1);
    return false;
  }
  return true;
}

static bool check_finite1(App *app, const char *fn, const char *what,
                          float value) {
  if (finite1(value))
    return true;
  lub_api_fail(app, "%s: %s must be finite", fn, what);
  return false;
}

static bool check_finite3(App *app, const char *fn, const char *what,
                          LubVec3 value) {
  if (finite3(value))
    return true;
  lub_api_fail(app, "%s: %s must be finite", fn, what);
  return false;
}

static bool check_translation(App *app, const char *fn, LubVec3 translation) {
  if (has_length(translation))
    return true;
  lub_api_fail(app, "%s: translation must be finite and not 0", fn);
  return false;
}

static LubStatus fail_key(App *app, const char *fn, const char *key,
                          const char *wrong) {
  return lub_api_fail(app, "%s: '%s': %s", fn, key, wrong);
}

// ----------------------------------------------------------------- world

LubStatus lub_phys3d_world(LubContext *ctx, LubStr key,
                           const LubWorldOptions3d *options,
                           LubWorldRef3d *out) {
  App *app = lub_api_app(ctx);
  Phys3dState *state = &app->phys3;
  const char *fn = "phys3d.world";
  char name[PHYS_KEY_MAX];
  if (!check_outside(app, fn) || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const char *wrong = world_mistake(options);
  if (wrong)
    return fail_key(app, fn, name, wrong);

  Phys3dWorld *w = entry_find(state->worlds, PHYS3D_WORLD_BUCKETS, name);
  uint64_t made = (uint64_t)options->version;
  if (!w || w->entry.made != made) {
    if (w) {
      unmake_world(w);
    } else {
      w = entry_add(state, state->worlds, PHYS3D_WORLD_BUCKETS, name,
                    sizeof(*w), PHYS_HANDLE_WORLD);
      w->state = state;
    }
    b3WorldDef def = b3DefaultWorldDef();
    // With one worker, Box3D calls the functions of the game on the thread
    // that called Step.
    def.workerCount = 1;
    w->id = b3CreateWorld(&def);
    w->entry.made = made;
    if (B3_IS_NULL(w->id)) {
      world_free(entry_link(state->worlds, PHYS3D_WORLD_BUCKETS, &w->entry));
      return fail_key(app, fn, name, "there are too many worlds");
    }
  }
  b3World_SetGravity(w->id, b3_of(options->gravity));
  b3World_EnableSleeping(w->id, options->sleep);
  b3World_EnableContinuous(w->id, options->continuous);
  b3World_SetHitEventThreshold(w->id, options->hit_event_threshold);
  w->fixed_dt = options->fixed_dt;
  w->substeps = options->substeps;
  w->max_steps = options->max_steps;
  *out = (LubWorldRef3d){w->entry.handle};
  return LUB_OK;
}

LubStatus lub_phys3d_begin(LubContext *ctx, LubWorldRef3d world, bool prune) {
  Phys3dWorld *w = check_world(lub_api_app(ctx), world, "phys3d.begin");
  if (!w)
    return LUB_ERROR;
  w->generation++;
  w->prune = prune;
  w->begun = true;
  return LUB_OK;
}

// ------------------------------------------------------------------ body

static uint64_t hash_body(const LubBodyOptions3d *o) {
  uint64_t h = phys_hash_init();
  h = phys_hash_i64(h, o->version);
  h = hash_vec3(h, o->position);
  h = hash_quat(h, o->rotation);
  h = hash_vec3(h, o->velocity);
  h = hash_vec3(h, o->angular_velocity);
  return phys_hash_bool(h, o->awake);
}

// What is missing here, apply_body sets.
static void make_body(Phys3dBody *b, const LubBodyOptions3d *o) {
  b3BodyDef def = b3DefaultBodyDef();
  def.userData = b;
  def.type = body_type(o->type);
  def.position = b3ToPos(b3_of(o->position));
  def.rotation = quat_of(o->rotation);
  def.linearVelocity = b3_of(o->velocity);
  def.angularVelocity = b3_of(o->angular_velocity);
  def.fixedRotation = o->fixed_rotation;
  def.gravityScale = o->gravity_scale;
  def.isAwake = o->awake;
  def.isEnabled = o->enabled;
  def.enableSleep = o->sleep;
  b->id = b3CreateBody(b->world->id, &def);
}

// Box3D does nothing in these for a value that the body has already.
static void apply_body(Phys3dBody *b, const LubBodyOptions3d *o) {
  if (b3Body_GetType(b->id) != body_type(o->type)) {
    // Box3D cannot change the type of a body with a shape that only a static
    // one can have.
    for (uint32_t i = 0; i < SHAPE_BUCKETS; ++i) {
      for (Phys3dEntry **at = &b->shapes[i]; *at;) {
        Phys3dShape *s = (Phys3dShape *)*at;
        if (s->height_field || s->compound)
          destroy_shape(at);
        else
          at = &s->entry.next;
      }
    }
    b3Body_SetType(b->id, body_type(o->type));
  }
  b3Body_SetFixedRotation(b->id, o->fixed_rotation);
  b3Body_SetBullet(b->id, o->bullet);
  if (b3Body_GetGravityScale(b->id) != o->gravity_scale) {
    b3Body_SetGravityScale(b->id, o->gravity_scale);
    b3Body_SetAwake(b->id, true); // else it hangs in the air
  }
  b3Body_SetLinearDamping(b->id, o->linear_damping);
  b3Body_SetAngularDamping(b->id, o->angular_damping);
  b3Body_EnableSleep(b->id, o->sleep);
  b3Body_SetSleepThreshold(b->id, o->sleep_threshold);
  if (o->enabled)
    b3Body_Enable(b->id);
  else
    b3Body_Disable(b->id);
}

LubStatus lub_phys3d_body(LubContext *ctx, LubWorldRef3d world, LubStr key,
                          const LubBodyOptions3d *options, LubBodyRef3d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.body";
  char name[PHYS_KEY_MAX];
  Phys3dWorld *w = check_begun(app, world, fn);
  if (!w || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const char *wrong = body_mistake(options);
  if (wrong)
    return fail_key(app, fn, name, wrong);

  Phys3dBody *b = entry_find(w->bodies, BODY_BUCKETS, name);
  uint64_t made = hash_body(options);
  if (!b || b->entry.made != made) {
    if (b) {
      unmake_body(b);
    } else {
      b = entry_add(w->state, w->bodies, BODY_BUCKETS, name, sizeof(*b),
                    PHYS_HANDLE_BODY);
      b->world = w;
    }
    make_body(b, options);
    b->entry.made = made;
    if (B3_IS_NULL(b->id)) {
      entry_free(w->state, entry_link(w->bodies, BODY_BUCKETS, &b->entry));
      return fail_key(app, fn, name, "Box3D could not make it");
    }
  }
  apply_body(b, options);
  b->entry.seen = w->generation;
  *out = (LubBodyRef3d){b->entry.handle};
  return LUB_OK;
}

// ----------------------------------------------------------------- shape

static uint64_t hash_shape(const LubShape3d *form, const LubShapeOptions *o) {
  uint64_t h = phys_hash_i64(phys_hash_init(), o->version);
  h = phys_hash_bool(h, o->sensor);
  h = phys_hash_i64(h, o->filter.category);
  h = phys_hash_i64(h, o->filter.mask);
  h = phys_hash_i64(h, o->filter.group);
  h = phys_hash_i64(h, form->which);
  // Of a big list only the Version counts.
  switch (form->which) {
  case LUB_SHAPE3D_SPHERE_SHAPE3D: {
    const LubSphereShape3d *s = &form->of.sphere_shape3d;
    return hash_vec3(phys_hash_f32(h, s->radius), s->center);
  }
  case LUB_SHAPE3D_BOX_SHAPE3D: {
    const LubBoxShape3d *s = &form->of.box_shape3d;
    h = hash_vec3(hash_vec3(h, s->half_size), s->center);
    return hash_quat(h, s->rotation);
  }
  case LUB_SHAPE3D_CAPSULE_SHAPE3D: {
    const LubCapsuleShape3d *s = &form->of.capsule_shape3d;
    return phys_hash_f32(hash_vec3(hash_vec3(h, s->a), s->b), s->radius);
  }
  case LUB_SHAPE3D_CYLINDER_SHAPE3D: {
    const LubCylinderShape3d *s = &form->of.cylinder_shape3d;
    h = phys_hash_f32(phys_hash_f32(h, s->height), s->radius);
    return phys_hash_i64(phys_hash_f32(h, s->center_y), s->sides);
  }
  case LUB_SHAPE3D_CONE_SHAPE3D: {
    const LubConeShape3d *s = &form->of.cone_shape3d;
    h = phys_hash_f32(phys_hash_f32(h, s->height), s->bottom_radius);
    return phys_hash_i64(phys_hash_f32(h, s->top_radius), s->sides);
  }
  case LUB_SHAPE3D_HULL_SHAPE3D:
    return phys_hash_i64(h, form->of.hull_shape3d.max_vertices);
  case LUB_SHAPE3D_MESH_SHAPE3D: {
    const LubMeshShape3d *s = &form->of.mesh_shape3d;
    h = phys_hash_f32(hash_vec3(h, s->scale), s->weld_tolerance);
    h = phys_hash_bool(h, s->weld_vertices);
    h = phys_hash_bool(h, s->median_split);
    return phys_hash_bool(h, s->identify_edges);
  }
  case LUB_SHAPE3D_HEIGHT_FIELD_SHAPE3D: {
    const LubHeightFieldShape3d *s = &form->of.height_field_shape3d;
    h = phys_hash_i64(phys_hash_i64(h, s->x_count), s->z_count);
    return phys_hash_bool(hash_vec3(h, s->scale), s->clockwise_winding);
  }
  case LUB_SHAPE3D_COMPOUND_SHAPE3D:
    break;
  }
  return h;
}

// Whether the form has a list, of which hash_shape takes only the Version.
static bool has_list(const LubShape3d *form) {
  return form->which == LUB_SHAPE3D_HULL_SHAPE3D ||
         form->which == LUB_SHAPE3D_MESH_SHAPE3D ||
         form->which == LUB_SHAPE3D_HEIGHT_FIELD_SHAPE3D ||
         form->which == LUB_SHAPE3D_COMPOUND_SHAPE3D;
}

// The library copies the hull. NULL when it could not build one.
static b3ShapeId make_hull(b3BodyId body, const b3ShapeDef *def,
                           b3HullData *hull) {
  if (!hull)
    return b3_nullShapeId;
  b3ShapeId id = b3CreateHullShape(body, def, hull);
  b3DestroyHull(hull);
  return id;
}

static b3HullData *cone_hull(const LubConeShape3d *s) {
  if (s->top_radius > 0.0f)
    return b3CreateCone(s->height, s->bottom_radius, s->top_radius, s->sides);
  // The cone of the library has a top of some width. A true cone is the hull
  // of the ring and the tip.
  b3Vec3 points[33];
  for (int i = 0; i < s->sides; ++i) {
    float a = 2.0f * B3_PI * (float)i / (float)s->sides;
    points[i] = (b3Vec3){s->bottom_radius * b3Cos(a), 0.0f,
                         s->bottom_radius * b3Sin(a)};
  }
  points[s->sides] = (b3Vec3){0.0f, s->height, 0.0f};
  return b3CreateHull(points, s->sides + 1, s->sides + 1);
}

// For each triangle of the mesh its number in the list of the game.
// b3CreateMesh sorts the triangles and tells the order to nobody, but it takes
// their materials along. So the numbers go through it as materials, one byte
// at a time.
static int32_t *triangle_places(const b3MeshData *mesh, b3MeshDef def,
                                uint8_t *bytes) {
  int32_t *places =
      need(SDL_calloc((size_t)mesh->triangleCount, sizeof(*places)));
  def.identifyEdges = false; // slow, and leaves the order alone
  def.materialIndices = bytes;
  for (int shift = 0; shift < 32 && (def.triangleCount - 1) >> shift > 0;
       shift += 8) {
    for (int32_t i = 0; i < def.triangleCount; ++i)
      bytes[i] = (uint8_t)(i >> shift);
    b3MeshData *sorted = b3CreateMesh(&def, NULL, 0);
    const uint8_t *part = b3GetMeshMaterialIndices(sorted);
    for (int32_t i = 0; i < mesh->triangleCount; ++i)
      places[i] |= (int32_t)part[i] << shift;
    b3DestroyMesh(sorted);
  }
  return places;
}

static const char *make_mesh(Phys3dShape *s, b3ShapeDef def,
                             const LubMeshShape3d *m) {
  int32_t triangles = m->indices_count / 3;
  if (m->positions_count < 3 || triangles < 1 || m->indices_count % 3 != 0)
    return "a mesh needs 3 Positions and 3 Indices for each triangle";
  for (int32_t i = 0; i < m->positions_count; ++i) {
    if (!finite3(m->positions[i]))
      return "the Positions of a mesh must be finite";
  }
  for (int32_t i = 0; i < m->indices_count; ++i) {
    if (m->indices[i] < 0 || m->indices[i] >= m->positions_count)
      return "one of the Indices is outside of Positions";
  }
  if (m->materials_count > 255)
    return "a mesh can have 255 Materials";
  for (int32_t i = 0; i < m->materials_count; ++i) {
    const char *wrong =
        surface_mistake(m->materials[i].friction, m->materials[i].restitution);
    if (wrong)
      return wrong;
  }
  if (m->material_indices_count != 0 && m->material_indices_count != triangles)
    return "MaterialIndices must have one number for each triangle";
  for (int32_t i = 0; i < m->material_indices_count; ++i) {
    if (m->material_indices[i] < 0 ||
        m->material_indices[i] >= b3MaxInt(m->materials_count, 1))
      return "one of the MaterialIndices is outside of Materials";
  }

  uint8_t *bytes = need(SDL_calloc((size_t)triangles, 1));
  for (int32_t i = 0; i < m->material_indices_count; ++i)
    bytes[i] = (uint8_t)m->material_indices[i];
  _Static_assert(sizeof(LubVec3) == sizeof(b3Vec3), "vectors are 3 floats");
  b3MeshDef mesh_def = {
      .vertices = (b3Vec3 *)m->positions,
      .indices = (int32_t *)m->indices,
      .materialIndices = bytes,
      .weldTolerance = m->weld_tolerance,
      .vertexCount = m->positions_count,
      .triangleCount = triangles,
      .weldVertices = m->weld_vertices,
      .useMedianSplit = m->median_split,
      .identifyEdges = m->identify_edges,
  };
  s->mesh = b3CreateMesh(&mesh_def, NULL, 0);
  if (s->mesh)
    s->places = triangle_places(s->mesh, mesh_def, bytes);
  SDL_free(bytes);
  if (!s->mesh)
    return "the mesh has no triangle with an area";
  if (s->mesh->degenerateCount > 0)
    SDL_Log("phys3d.shape '%s/%s': %d triangles without an area are left out",
            s->body->entry.key, s->entry.key, (int)s->mesh->degenerateCount);

  b3SurfaceMaterial *materials = NULL;
  if (m->materials_count > 0) {
    materials =
        need(SDL_malloc(sizeof(*materials) * (size_t)m->materials_count));
    for (int32_t i = 0; i < m->materials_count; ++i)
      materials[i] = surface(m->materials[i]);
    def.materials = materials; // the library copies them
    def.materialCount = m->materials_count;
    s->own_materials = true;
  }
  s->id = b3CreateMeshShape(s->body->id, &def, s->mesh, b3_of(m->scale));
  SDL_free(materials);
  return NULL;
}

static const char *make_height_field(Phys3dShape *s, const b3ShapeDef *def,
                                     const LubHeightFieldShape3d *f) {
  if ((int64_t)f->heights_count != (int64_t)f->x_count * f->z_count)
    return "a height field needs XCount * ZCount Heights";
  float low = f->heights[0], high = f->heights[0];
  for (int32_t i = 0; i < f->heights_count; ++i) {
    if (!finite1(f->heights[i]))
      return "the Heights must be finite";
    low = b3MinFloat(low, f->heights[i]);
    high = b3MaxFloat(high, f->heights[i]);
  }
  // The heights are stored in steps of this range, so a flat field needs one.
  if (high - low < 1e-6f)
    high = low + 1.0f;
  b3HeightFieldDef field_def = {
      .heights = (float *)f->heights,
      .scale = b3_of(f->scale),
      .countX = f->x_count,
      .countZ = f->z_count,
      .globalMinimumHeight = low,
      .globalMaximumHeight = high,
      .clockwiseWinding = f->clockwise_winding,
  };
  s->height_field = b3CreateHeightField(&field_def);
  if (s->height_field)
    s->id = b3CreateHeightFieldShape(s->body->id, def, s->height_field);
  return NULL;
}

static const char *make_compound(Phys3dShape *s, b3ShapeDef def,
                                 const LubCompoundShape3d *c) {
  int32_t n = c->parts_count;
  if (n < 1 || n >= B3_MAX_CHILD_SHAPES)
    return "the number of Parts of a compound is 0 or too great";
  int32_t of_form[3] = {0};
  for (int32_t i = 0; i < n; ++i) {
    const LubCompoundPart3d *p = &c->parts[i];
    const char *wrong =
        either(solid_mistake(&p->form),
               surface_mistake(p->material.friction, p->material.restitution));
    if (wrong)
      return wrong;
    of_form[p->form.which]++;
  }
  // The children of the library are first the capsules, then the hulls, then
  // the spheres.
  int32_t capsules = 0;
  int32_t boxes = of_form[LUB_SOLID_SHAPE3D_CAPSULE_SHAPE3D];
  int32_t spheres = boxes + of_form[LUB_SOLID_SHAPE3D_BOX_SHAPE3D];
  size_t count = (size_t)n;
  b3CompoundCapsuleDef *capsule_defs =
      need(SDL_calloc(count, sizeof(*capsule_defs)));
  b3CompoundHullDef *box_defs = need(SDL_calloc(count, sizeof(*box_defs)));
  b3BoxHull *hulls = need(SDL_calloc(count, sizeof(*hulls)));
  b3CompoundSphereDef *sphere_defs =
      need(SDL_calloc(count, sizeof(*sphere_defs)));
  s->places = need(SDL_malloc(count * sizeof(*s->places)));
  b3CompoundDef compound_def = {
      .capsules = capsule_defs, .hulls = box_defs, .spheres = sphere_defs};
  for (int32_t i = 0; i < n; ++i) {
    const LubSolidShape3d *form = &c->parts[i].form;
    b3SurfaceMaterial material = surface(c->parts[i].material);
    if (form->which == LUB_SOLID_SHAPE3D_CAPSULE_SHAPE3D) {
      const LubCapsuleShape3d *p = &form->of.capsule_shape3d;
      capsule_defs[compound_def.capsuleCount++] = (b3CompoundCapsuleDef){
          .capsule = {b3_of(p->a), b3_of(p->b), p->radius},
          .material = material};
      s->places[capsules++] = i;
    } else if (form->which == LUB_SOLID_SHAPE3D_BOX_SHAPE3D) {
      const LubBoxShape3d *p = &form->of.box_shape3d;
      b3BoxHull *hull = &hulls[compound_def.hullCount];
      *hull = b3MakeBoxHull(p->half_size.x, p->half_size.y, p->half_size.z);
      box_defs[compound_def.hullCount++] = (b3CompoundHullDef){
          .hull = &hull->base,
          .transform = {b3_of(p->center), quat_of(p->rotation)},
          .material = material};
      s->places[boxes++] = i;
    } else {
      const LubSphereShape3d *p = &form->of.sphere_shape3d;
      sphere_defs[compound_def.sphereCount++] = (b3CompoundSphereDef){
          .sphere = {b3_of(p->center), p->radius}, .material = material};
      s->places[spheres++] = i;
    }
  }
  s->compound = b3CreateCompound(&compound_def);
  s->own_materials = true;
  if (s->compound)
    s->id = b3CreateBakedCompoundShape(s->body->id, &def, s->compound);
  SDL_free(capsule_defs);
  SDL_free(box_defs);
  SDL_free(hulls);
  SDL_free(sphere_defs);
  return NULL;
}

static void set_text(LubStr *text, LubStr value) {
  if (value.len == text->len &&
      (value.len == 0 || memcmp(value.ptr, text->ptr, (size_t)value.len) == 0))
    return;
  text_free(*text);
  *text = (LubStr){need(phys_strdup_n(value)), value.len};
}

static void keep_options(Phys3dShape *s, const LubShapeOptions *o) {
  LubStr tag = s->options.tag, material_name = s->options.material_name;
  set_text(&tag, o->tag);
  set_text(&material_name, o->material_name);
  s->options = *o;
  s->options.tag = tag;
  s->options.material_name = material_name;
}

// What is wrong, or NULL.
static const char *make_shape(Phys3dShape *s, const LubShape3d *form,
                              const LubShapeOptions *o) {
  b3ShapeDef def = b3DefaultShapeDef();
  def.userData = s;
  def.baseMaterial = surface(
      (LubSurfaceMaterial){o->friction, o->restitution, o->material_id});
  def.density = o->density;
  def.filter.categoryBits = (uint64_t)o->filter.category;
  def.filter.maskBits = (uint64_t)o->filter.mask;
  def.filter.groupIndex = o->filter.group;
  // The filter of Step is asked about every shape.
  def.enableCustomFiltering = true;
  def.isSensor = o->sensor;
  def.enableSensorEvents = o->sensor_events;
  def.enableContactEvents = o->contact_events;
  def.enableHitEvents = o->hit_events;
  def.enablePreSolveEvents = o->pre_solve;

  b3BodyId body = s->body->id;
  const char *wrong = NULL;
  s->kind = (LubPhys3dShapeKind)(form->which + 1);
  s->own_materials = false;
  switch (form->which) {
  case LUB_SHAPE3D_SPHERE_SHAPE3D: {
    const LubSphereShape3d *f = &form->of.sphere_shape3d;
    s->id = b3CreateSphereShape(body, &def,
                                &(b3Sphere){b3_of(f->center), f->radius});
    break;
  }
  case LUB_SHAPE3D_BOX_SHAPE3D: {
    const LubBoxShape3d *f = &form->of.box_shape3d;
    b3BoxHull hull = b3MakeTransformedBoxHull(
        f->half_size.x, f->half_size.y, f->half_size.z,
        (b3Transform){b3_of(f->center), quat_of(f->rotation)});
    s->id = b3CreateHullShape(body, &def, &hull.base);
    break;
  }
  case LUB_SHAPE3D_CAPSULE_SHAPE3D: {
    const LubCapsuleShape3d *f = &form->of.capsule_shape3d;
    s->id = b3CreateCapsuleShape(
        body, &def, &(b3Capsule){b3_of(f->a), b3_of(f->b), f->radius});
    break;
  }
  case LUB_SHAPE3D_CYLINDER_SHAPE3D: {
    const LubCylinderShape3d *f = &form->of.cylinder_shape3d;
    float bottom = f->center_y - 0.5f * f->height;
    s->id = make_hull(body, &def,
                      b3CreateCylinder(f->height, f->radius, bottom, f->sides));
    break;
  }
  case LUB_SHAPE3D_CONE_SHAPE3D:
    s->id = make_hull(body, &def, cone_hull(&form->of.cone_shape3d));
    break;
  case LUB_SHAPE3D_HULL_SHAPE3D: {
    const LubHullShape3d *f = &form->of.hull_shape3d;
    if (f->points_count < 4)
      return "a hull needs at least 4 Points";
    for (int32_t i = 0; i < f->points_count; ++i) {
      if (!finite3(f->points[i]))
        return "the Points of a hull must be finite";
    }
    s->id = make_hull(body, &def,
                      b3CreateHull((const b3Vec3 *)f->points, f->points_count,
                                   f->max_vertices));
    if (B3_IS_NULL(s->id))
      wrong = "the Points of a hull must not lie in one plane";
    break;
  }
  case LUB_SHAPE3D_MESH_SHAPE3D:
    wrong = make_mesh(s, def, &form->of.mesh_shape3d);
    break;
  case LUB_SHAPE3D_HEIGHT_FIELD_SHAPE3D:
    wrong = make_height_field(s, &def, &form->of.height_field_shape3d);
    break;
  case LUB_SHAPE3D_COMPOUND_SHAPE3D:
    wrong = make_compound(s, def, &form->of.compound_shape3d);
    break;
  }
  if (wrong || B3_IS_NULL(s->id))
    return wrong ? wrong : "Box3D could not make the shape";
  keep_options(s, o);
  return NULL;
}

static void apply_shape(Phys3dShape *s, const LubShapeOptions *o) {
  const LubShapeOptions *last = &s->options;
  if (o->density != last->density)
    b3Shape_SetDensity(s->id, o->density, true);
  if (!s->own_materials &&
      (o->friction != last->friction || o->restitution != last->restitution ||
       o->material_id != last->material_id))
    b3Shape_SetSurfaceMaterial(
        s->id, surface((LubSurfaceMaterial){o->friction, o->restitution,
                                            o->material_id}));
  if (o->contact_events != last->contact_events)
    b3Shape_EnableContactEvents(s->id, o->contact_events);
  if (o->hit_events != last->hit_events)
    b3Shape_EnableHitEvents(s->id, o->hit_events);
  if (o->sensor_events != last->sensor_events)
    b3Shape_EnableSensorEvents(s->id, o->sensor_events);
  if (o->pre_solve != last->pre_solve)
    b3Shape_EnablePreSolveEvents(s->id, o->pre_solve);
  keep_options(s, o);
}

LubStatus lub_phys3d_shape(LubContext *ctx, LubBodyRef3d body, LubStr key,
                           const LubShape3d *form,
                           const LubShapeOptions *options) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.shape";
  char name[PHYS_KEY_MAX];
  Phys3dBody *b = check_body(app, body, fn);
  if (!b || !check_stays(app, b, fn) || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const char *wrong = shape_mistake(b, form, options);
  if (wrong)
    return fail_key(app, fn, name, wrong);

  Phys3dShape *s = entry_find(b->shapes, SHAPE_BUCKETS, name);
  uint64_t made = hash_shape(form, options);
  if (!s || s->entry.made != made) {
    if (s) {
      unmake_shape(s);
    } else {
      s = entry_add(b->world->state, b->shapes, SHAPE_BUCKETS, name, sizeof(*s),
                    PHYS_HANDLE_SHAPE);
      s->body = b;
    }
    wrong = make_shape(s, form, options);
    if (wrong) {
      destroy_shape(entry_link(b->shapes, SHAPE_BUCKETS, &s->entry));
      return fail_key(app, fn, name, wrong);
    }
    s->entry.made = made;
    s->counted_epoch =
        has_list(form) && res_version_is_counted(options->version)
            ? (int64_t)app->declare_epoch
            : 0;
  } else {
    apply_shape(s, options);
  }
  s->entry.seen = b->world->generation;
  return LUB_OK;
}

// ----------------------------------------------------------------- joint

static uint64_t hash_spring(uint64_t h, bool has, LubJointSpring s) {
  h = phys_hash_bool(h, has);
  return has ? phys_hash_f32(phys_hash_f32(h, s.hertz), s.damping_ratio) : h;
}
static uint64_t hash_limit(uint64_t h, bool has, LubJointLimit l) {
  h = phys_hash_bool(h, has);
  return has ? phys_hash_f32(phys_hash_f32(h, l.lower), l.upper) : h;
}
static uint64_t hash_motor(uint64_t h, bool has, LubJointMotor m) {
  h = phys_hash_bool(h, has);
  return has ? phys_hash_f32(phys_hash_f32(h, m.speed), m.max_strength) : h;
}

// made: what the joint is made from. applied: what is set on the living one.
static void hash_joint(const LubJointOptions3d *o, uint64_t *made,
                       uint64_t *applied) {
  uint64_t m = phys_hash_i64(phys_hash_init(), o->version);
  m = phys_hash_i64(m, o->kind.which);
  m = phys_hash_i64(phys_hash_i64(m, o->body_a.id), o->body_b.id);
  m = hash_vec3(hash_vec3(m, o->anchor_a), o->anchor_b);
  m = phys_hash_bool(hash_quat(m, o->rest_rotation), o->collide_connected);
  uint64_t v = hash_spring(phys_hash_init(), true, o->constraint);
  v = phys_hash_f32(phys_hash_f32(v, o->force_threshold), o->torque_threshold);
  switch (o->kind.which) {
  case LUB_JOINT_KIND3D_DISTANCE_JOINT3D: {
    const LubDistanceJoint3d *k = &o->kind.of.distance_joint3d;
    v = hash_spring(phys_hash_f32(v, k->length), k->has_spring, k->spring);
    v = hash_limit(v, k->has_limit, k->limit);
    v = hash_motor(v, k->has_motor, k->motor);
    break;
  }
  case LUB_JOINT_KIND3D_FILTER_JOINT3D:
    break;
  case LUB_JOINT_KIND3D_MOTOR_JOINT3D: {
    const LubMotorJoint3d *k = &o->kind.of.motor_joint3d;
    v = hash_vec3(hash_vec3(v, k->velocity), k->angular_velocity);
    v = phys_hash_f32(phys_hash_f32(v, k->max_force), k->max_torque);
    v = hash_spring(v, true, k->linear_spring);
    v = hash_spring(v, true, k->angular_spring);
    v = phys_hash_f32(phys_hash_f32(v, k->max_spring_force),
                      k->max_spring_torque);
    break;
  }
  case LUB_JOINT_KIND3D_PARALLEL_JOINT3D: {
    const LubParallelJoint3d *k = &o->kind.of.parallel_joint3d;
    m = hash_vec3(m, k->axis);
    v = phys_hash_f32(hash_spring(v, true, k->spring), k->max_torque);
    break;
  }
  case LUB_JOINT_KIND3D_PRISMATIC_JOINT3D: {
    const LubPrismaticJoint3d *k = &o->kind.of.prismatic_joint3d;
    m = hash_vec3(m, k->axis);
    v = hash_spring(phys_hash_f32(v, k->target), k->has_spring, k->spring);
    v = hash_limit(v, k->has_limit, k->limit);
    v = hash_motor(v, k->has_motor, k->motor);
    break;
  }
  case LUB_JOINT_KIND3D_REVOLUTE_JOINT3D: {
    const LubRevoluteJoint3d *k = &o->kind.of.revolute_joint3d;
    m = hash_vec3(m, k->axis);
    v = hash_spring(phys_hash_f32(v, k->target_angle), k->has_spring,
                    k->spring);
    v = hash_limit(v, k->has_limit, k->limit);
    v = hash_motor(v, k->has_motor, k->motor);
    break;
  }
  case LUB_JOINT_KIND3D_SPHERICAL_JOINT3D: {
    const LubSphericalJoint3d *k = &o->kind.of.spherical_joint3d;
    m = hash_vec3(m, k->axis);
    v = hash_spring(v, k->has_spring, k->spring);
    v = hash_quat(v, k->target_rotation);
    v = phys_hash_bool(v, k->has_cone_limit);
    v = phys_hash_f32(v, k->has_cone_limit ? k->cone_limit : 0.0f);
    v = hash_limit(v, k->has_twist_limit, k->twist_limit);
    v = phys_hash_f32(hash_vec3(v, k->motor_velocity), k->motor_max_torque);
    break;
  }
  case LUB_JOINT_KIND3D_WELD_JOINT3D: {
    const LubWeldJoint3d *k = &o->kind.of.weld_joint3d;
    v = hash_spring(v, k->has_linear_spring, k->linear_spring);
    v = hash_spring(v, k->has_angular_spring, k->angular_spring);
    break;
  }
  case LUB_JOINT_KIND3D_WHEEL_JOINT3D: {
    const LubWheelJoint3d *k = &o->kind.of.wheel_joint3d;
    m = hash_vec3(hash_vec3(m, k->axis), k->spin_axis);
    v = hash_spring(v, k->has_spring, k->spring);
    v = hash_limit(v, k->has_limit, k->limit);
    v = hash_motor(v, k->has_motor, k->motor);
    v = hash_spring(v, k->has_steering, k->steering.spring);
    if (k->has_steering)
      v = phys_hash_f32(phys_hash_f32(v, k->steering.angle),
                        k->steering.max_torque);
    v = hash_limit(v, k->has_steering_limit, k->steering_limit);
    break;
  }
  case LUB_JOINT_KIND3D_MOTION_LOCK_JOINT3D: {
    const LubMotionLockJoint3d *k = &o->kind.of.motion_lock_joint3d;
    m = hash_quat(m, k->rotation);
    v = phys_hash_bool(phys_hash_bool(v, k->linear_x), k->linear_y);
    v = phys_hash_bool(phys_hash_bool(v, k->linear_z), k->angular_xy);
    break;
  }
  }
  *made = m;
  *applied = v;
}

static b3Quat turn_onto(b3Vec3 from, LubVec3 axis) {
  return b3ComputeQuatBetweenUnitVectors(from, b3Normalize(b3_of(axis)));
}

// The rotation of the frame at A. The library slides along the x of a frame
// and turns around its z.
static b3Quat frame_rotation(const LubJointKind3d *k) {
  switch (k->which) {
  case LUB_JOINT_KIND3D_PARALLEL_JOINT3D:
    return turn_onto(b3Vec3_axisZ, k->of.parallel_joint3d.axis);
  case LUB_JOINT_KIND3D_PRISMATIC_JOINT3D:
    return turn_onto(b3Vec3_axisX, k->of.prismatic_joint3d.axis);
  case LUB_JOINT_KIND3D_REVOLUTE_JOINT3D:
    return turn_onto(b3Vec3_axisZ, k->of.revolute_joint3d.axis);
  case LUB_JOINT_KIND3D_SPHERICAL_JOINT3D:
    return turn_onto(b3Vec3_axisZ, k->of.spherical_joint3d.axis);
  case LUB_JOINT_KIND3D_WHEEL_JOINT3D: {
    b3Vec3 x = b3Normalize(b3_of(k->of.wheel_joint3d.axis));
    b3Vec3 z = b3Normalize(b3_of(k->of.wheel_joint3d.spin_axis));
    z = b3Normalize(b3MulSub(z, b3Dot(z, x), x));
    b3Matrix3 m = {x, b3Cross(z, x), z};
    return b3MakeQuatFromMatrix(&m);
  }
  case LUB_JOINT_KIND3D_MOTION_LOCK_JOINT3D:
    return quat_of(k->of.motion_lock_joint3d.rotation);
  default:
    return b3Quat_identity;
  }
}

static void make_joint(Phys3dJoint *j, const LubJointOptions3d *o) {
  b3WorldId world = j->a->world->id;
  b3Quat turn = frame_rotation(&o->kind);
  b3Quat rest = quat_of(o->rest_rotation);
  j->type = (LubPhys3dJointType)(o->kind.which + 1);
#define PHYS3D_MAKE_JOINT(Kind)                                                \
  {                                                                            \
    b3##Kind##JointDef def = b3Default##Kind##JointDef();                      \
    def.base.userData = j;                                                     \
    def.base.bodyIdA = j->a->id;                                               \
    def.base.bodyIdB = j->b->id;                                               \
    def.base.localFrameA = (b3Transform){b3_of(o->anchor_a), turn};            \
    def.base.localFrameB =                                                     \
        (b3Transform){b3_of(o->anchor_b), b3InvMulQuat(rest, turn)};           \
    def.base.collideConnected = o->collide_connected;                          \
    j->id = b3Create##Kind##Joint(world, &def);                                \
  }                                                                            \
  break
  switch (o->kind.which) {
  case LUB_JOINT_KIND3D_DISTANCE_JOINT3D:
    PHYS3D_MAKE_JOINT(Distance);
  case LUB_JOINT_KIND3D_FILTER_JOINT3D:
    PHYS3D_MAKE_JOINT(Filter);
  case LUB_JOINT_KIND3D_MOTOR_JOINT3D:
    PHYS3D_MAKE_JOINT(Motor);
  case LUB_JOINT_KIND3D_PARALLEL_JOINT3D:
    PHYS3D_MAKE_JOINT(Parallel);
  case LUB_JOINT_KIND3D_PRISMATIC_JOINT3D:
    PHYS3D_MAKE_JOINT(Prismatic);
  case LUB_JOINT_KIND3D_REVOLUTE_JOINT3D:
    PHYS3D_MAKE_JOINT(Revolute);
  case LUB_JOINT_KIND3D_SPHERICAL_JOINT3D:
    PHYS3D_MAKE_JOINT(Spherical);
  case LUB_JOINT_KIND3D_WELD_JOINT3D:
    PHYS3D_MAKE_JOINT(Weld);
  case LUB_JOINT_KIND3D_WHEEL_JOINT3D:
    PHYS3D_MAKE_JOINT(Wheel);
  case LUB_JOINT_KIND3D_MOTION_LOCK_JOINT3D:
    PHYS3D_MAKE_JOINT(MotionLock);
  }
#undef PHYS3D_MAKE_JOINT
}

static void apply_joint(Phys3dJoint *j, const LubJointOptions3d *o) {
  b3JointId id = j->id;
  b3Joint_SetConstraintTuning(id, o->constraint.hertz,
                              o->constraint.damping_ratio);
  b3Joint_SetForceThreshold(id, o->force_threshold);
  b3Joint_SetTorqueThreshold(id, o->torque_threshold);
  switch (o->kind.which) {
  case LUB_JOINT_KIND3D_DISTANCE_JOINT3D: {
    const LubDistanceJoint3d *k = &o->kind.of.distance_joint3d;
    // Setting a length throws away what the joint has learned about its load.
    if (b3DistanceJoint_GetLength(id) != k->length)
      b3DistanceJoint_SetLength(id, k->length);
    if (k->has_limit && (b3DistanceJoint_GetMinLength(id) != k->limit.lower ||
                         b3DistanceJoint_GetMaxLength(id) != k->limit.upper))
      b3DistanceJoint_SetLengthRange(id, k->limit.lower, k->limit.upper);
    b3DistanceJoint_EnableLimit(id, k->has_limit);
    // Without its spring the joint of the library is a rod, whatever its limit
    // and motor say. A spring of 0 Hz leaves the bodies to those two.
    b3DistanceJoint_EnableSpring(id,
                                 k->has_spring || k->has_limit || k->has_motor);
    b3DistanceJoint_SetSpringHertz(id, k->has_spring ? k->spring.hertz : 0.0f);
    b3DistanceJoint_SetSpringDampingRatio(
        id, k->has_spring ? k->spring.damping_ratio : 0.0f);
    b3DistanceJoint_EnableMotor(id, k->has_motor);
    if (k->has_motor) {
      b3DistanceJoint_SetMotorSpeed(id, k->motor.speed);
      b3DistanceJoint_SetMaxMotorForce(id, k->motor.max_strength);
    }
    break;
  }
  case LUB_JOINT_KIND3D_FILTER_JOINT3D:
    break;
  case LUB_JOINT_KIND3D_MOTOR_JOINT3D: {
    const LubMotorJoint3d *k = &o->kind.of.motor_joint3d;
    b3MotorJoint_SetLinearVelocity(id, b3_of(k->velocity));
    b3MotorJoint_SetAngularVelocity(id, b3_of(k->angular_velocity));
    b3MotorJoint_SetMaxVelocityForce(id, k->max_force);
    b3MotorJoint_SetMaxVelocityTorque(id, k->max_torque);
    b3MotorJoint_SetLinearHertz(id, k->linear_spring.hertz);
    b3MotorJoint_SetLinearDampingRatio(id, k->linear_spring.damping_ratio);
    b3MotorJoint_SetAngularHertz(id, k->angular_spring.hertz);
    b3MotorJoint_SetAngularDampingRatio(id, k->angular_spring.damping_ratio);
    b3MotorJoint_SetMaxSpringForce(id, k->max_spring_force);
    b3MotorJoint_SetMaxSpringTorque(id, k->max_spring_torque);
    break;
  }
  case LUB_JOINT_KIND3D_PARALLEL_JOINT3D: {
    const LubParallelJoint3d *k = &o->kind.of.parallel_joint3d;
    b3ParallelJoint_SetSpringHertz(id, k->spring.hertz);
    b3ParallelJoint_SetSpringDampingRatio(id, k->spring.damping_ratio);
    b3ParallelJoint_SetMaxTorque(id, k->max_torque);
    break;
  }
  case LUB_JOINT_KIND3D_PRISMATIC_JOINT3D: {
    const LubPrismaticJoint3d *k = &o->kind.of.prismatic_joint3d;
    b3PrismaticJoint_SetTargetTranslation(id, k->target);
    b3PrismaticJoint_EnableSpring(id, k->has_spring);
    if (k->has_spring) {
      b3PrismaticJoint_SetSpringHertz(id, k->spring.hertz);
      b3PrismaticJoint_SetSpringDampingRatio(id, k->spring.damping_ratio);
    }
    b3PrismaticJoint_EnableLimit(id, k->has_limit);
    if (k->has_limit)
      b3PrismaticJoint_SetLimits(id, k->limit.lower, k->limit.upper);
    b3PrismaticJoint_EnableMotor(id, k->has_motor);
    if (k->has_motor) {
      b3PrismaticJoint_SetMotorSpeed(id, k->motor.speed);
      b3PrismaticJoint_SetMaxMotorForce(id, k->motor.max_strength);
    }
    break;
  }
  case LUB_JOINT_KIND3D_REVOLUTE_JOINT3D: {
    const LubRevoluteJoint3d *k = &o->kind.of.revolute_joint3d;
    b3RevoluteJoint_SetTargetAngle(id, k->target_angle);
    b3RevoluteJoint_EnableSpring(id, k->has_spring);
    if (k->has_spring) {
      b3RevoluteJoint_SetSpringHertz(id, k->spring.hertz);
      b3RevoluteJoint_SetSpringDampingRatio(id, k->spring.damping_ratio);
    }
    b3RevoluteJoint_EnableLimit(id, k->has_limit);
    if (k->has_limit)
      b3RevoluteJoint_SetLimits(id, k->limit.lower, k->limit.upper);
    b3RevoluteJoint_EnableMotor(id, k->has_motor);
    if (k->has_motor) {
      b3RevoluteJoint_SetMotorSpeed(id, k->motor.speed);
      b3RevoluteJoint_SetMaxMotorTorque(id, k->motor.max_strength);
    }
    break;
  }
  case LUB_JOINT_KIND3D_SPHERICAL_JOINT3D: {
    const LubSphericalJoint3d *k = &o->kind.of.spherical_joint3d;
    // Box3D counts in frame A, whose x and y no one chose. The game gives both
    // values as body A sees them.
    b3Quat frame = frame_rotation(&o->kind);
    b3SphericalJoint_SetTargetRotation(
        id, b3InvMulQuat(frame, b3MulQuat(quat_of(k->target_rotation), frame)));
    b3SphericalJoint_EnableSpring(id, k->has_spring);
    if (k->has_spring) {
      b3SphericalJoint_SetSpringHertz(id, k->spring.hertz);
      b3SphericalJoint_SetSpringDampingRatio(id, k->spring.damping_ratio);
    }
    b3SphericalJoint_EnableConeLimit(id, k->has_cone_limit);
    if (k->has_cone_limit)
      b3SphericalJoint_SetConeLimit(id, k->cone_limit);
    b3SphericalJoint_EnableTwistLimit(id, k->has_twist_limit);
    if (k->has_twist_limit)
      b3SphericalJoint_SetTwistLimits(id, k->twist_limit.lower,
                                      k->twist_limit.upper);
    b3SphericalJoint_EnableMotor(id, k->motor_max_torque > 0.0f);
    b3SphericalJoint_SetMotorVelocity(
        id, b3InvRotateVector(frame, b3_of(k->motor_velocity)));
    b3SphericalJoint_SetMaxMotorTorque(id, k->motor_max_torque);
    break;
  }
  case LUB_JOINT_KIND3D_WELD_JOINT3D: {
    // A weld is stiff at 0 Hz.
    const LubWeldJoint3d *k = &o->kind.of.weld_joint3d;
    LubJointSpring linear =
        k->has_linear_spring ? k->linear_spring : (LubJointSpring){0};
    LubJointSpring angular =
        k->has_angular_spring ? k->angular_spring : (LubJointSpring){0};
    b3WeldJoint_SetLinearHertz(id, linear.hertz);
    b3WeldJoint_SetLinearDampingRatio(id, linear.damping_ratio);
    b3WeldJoint_SetAngularHertz(id, angular.hertz);
    b3WeldJoint_SetAngularDampingRatio(id, angular.damping_ratio);
    break;
  }
  case LUB_JOINT_KIND3D_WHEEL_JOINT3D: {
    const LubWheelJoint3d *k = &o->kind.of.wheel_joint3d;
    b3WheelJoint_EnableSuspension(id, k->has_spring);
    if (k->has_spring) {
      b3WheelJoint_SetSuspensionHertz(id, k->spring.hertz);
      b3WheelJoint_SetSuspensionDampingRatio(id, k->spring.damping_ratio);
    }
    b3WheelJoint_EnableSuspensionLimit(id, k->has_limit);
    if (k->has_limit)
      b3WheelJoint_SetSuspensionLimits(id, k->limit.lower, k->limit.upper);
    b3WheelJoint_EnableSpinMotor(id, k->has_motor);
    if (k->has_motor) {
      b3WheelJoint_SetSpinMotorSpeed(id, k->motor.speed);
      b3WheelJoint_SetMaxSpinTorque(id, k->motor.max_strength);
    }
    b3WheelJoint_EnableSteering(id, k->has_steering);
    if (k->has_steering) {
      b3WheelJoint_SetTargetSteeringAngle(id, k->steering.angle);
      b3WheelJoint_SetSteeringHertz(id, k->steering.spring.hertz);
      b3WheelJoint_SetSteeringDampingRatio(id,
                                           k->steering.spring.damping_ratio);
      b3WheelJoint_SetMaxSteeringTorque(id, k->steering.max_torque);
    }
    b3WheelJoint_EnableSteeringLimit(id, k->has_steering_limit);
    if (k->has_steering_limit)
      b3WheelJoint_SetSteeringLimits(id, k->steering_limit.lower,
                                     k->steering_limit.upper);
    break;
  }
  case LUB_JOINT_KIND3D_MOTION_LOCK_JOINT3D: {
    const LubMotionLockJoint3d *k = &o->kind.of.motion_lock_joint3d;
    b3MotionLockJoint_EnableLinearLock(id, 0, k->linear_x);
    b3MotionLockJoint_EnableLinearLock(id, 1, k->linear_y);
    b3MotionLockJoint_EnableLinearLock(id, 2, k->linear_z);
    b3MotionLockJoint_EnableAngularLock(id, k->angular_xy);
    break;
  }
  }
}

static Phys3dBody *joint_body(App *app, const char *fn, const char *what,
                              Phys3dWorld *w, LubBodyRef3d ref) {
  Phys3dBody *b = check_ref(app, ref.id, PHYS_HANDLE_BODY, what, fn);
  if (!b)
    return NULL;
  if (b->world != w) {
    lub_api_fail(app, "%s: body '%s' is of another world", fn, b->entry.key);
    return NULL;
  }
  return check_stays(app, b, fn) ? b : NULL;
}

LubStatus lub_phys3d_joint(LubContext *ctx, LubWorldRef3d world, LubStr key,
                           const LubJointOptions3d *options) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.joint";
  char name[PHYS_KEY_MAX];
  Phys3dWorld *w = check_begun(app, world, fn);
  if (!w || !check_key(app, key, name, fn))
    return LUB_ERROR;
  Phys3dBody *a = joint_body(app, fn, "BodyA", w, options->body_a);
  Phys3dBody *b = a ? joint_body(app, fn, "BodyB", w, options->body_b) : NULL;
  if (!b)
    return LUB_ERROR;
  const char *wrong =
      a == b ? "BodyA and BodyB are the same body" : joint_mistake(options);
  if (wrong)
    return fail_key(app, fn, name, wrong);

  Phys3dJoint *j = entry_find(w->joints, JOINT_BUCKETS, name);
  uint64_t made, applied;
  hash_joint(options, &made, &applied);
  if (!j || j->entry.made != made) {
    if (j)
      b3DestroyJoint(j->id, true);
    else
      j = entry_add(w->state, w->joints, JOINT_BUCKETS, name, sizeof(*j),
                    PHYS_HANDLE_JOINT);
    j->a = a;
    j->b = b;
    make_joint(j, options);
    apply_joint(j, options);
    j->entry.made = made;
  } else if (j->applied != applied) {
    apply_joint(j, options);
    // A motor that starts moves bodies that have come to rest.
    b3Joint_WakeBodies(j->id);
  }
  j->applied = applied;
  j->entry.seen = w->generation;
  return LUB_OK;
}

// ------------------------------------------------------------------ step

// What Step got from the game, for the callbacks of Box3D.
typedef struct StepFunctions {
  App *app;
  bool (*filter)(void *user, const LubShapeView3d *, const LubShapeView3d *);
  void *filter_user;
  bool (*pre_solve)(void *user, const LubContact3d *);
  void *pre_solve_user;
  float (*friction)(void *user, LubMaterialValue, LubMaterialValue);
  void *friction_user;
  float (*restitution)(void *user, LubMaterialValue, LubMaterialValue);
  void *restitution_user;
} StepFunctions;

// Box3D gives no context to the functions that mix materials.
static const StepFunctions *g_mixing;

static LubShapeView3d give_shape(App *app, b3ShapeId id) {
  return give_view(app, live_view(shape_of(id)));
}

static bool on_filter(b3ShapeId a, b3ShapeId b, void *context) {
  const StepFunctions *f = context;
  LubShapeView3d view_a = give_shape(f->app, a);
  LubShapeView3d view_b = give_shape(f->app, b);
  f->app->phys3.callback_depth++;
  bool collide = f->filter(f->filter_user, &view_a, &view_b);
  f->app->phys3.callback_depth--;
  return collide;
}

// Box3D asks for some of the contacts with a shape of many parts, and not for
// others. The game is asked for none of them.
static bool in_one_piece(b3ShapeId id) {
  b3ShapeType type = b3Shape_GetType(id);
  return type != b3_meshShape && type != b3_heightShape &&
         type != b3_compoundShape;
}

static bool on_pre_solve(b3ShapeId a, b3ShapeId b, b3Pos point, b3Vec3 normal,
                         void *context) {
  const StepFunctions *f = context;
  if (!f->pre_solve || !in_one_piece(a) || !in_one_piece(b))
    return true;
  LubContact3d contact = {
      .a = give_shape(f->app, a),
      .b = give_shape(f->app, b),
      .normal = vec3_of(normal),
      .point_count = 1,
      .point = vec3_of(b3ToVec3(point)),
  };
  f->app->phys3.callback_depth++;
  bool solve = f->pre_solve(f->pre_solve_user, &contact);
  f->app->phys3.callback_depth--;
  return solve;
}

static float on_friction(float a, uint64_t material_a, float b,
                         uint64_t material_b) {
  const StepFunctions *f = g_mixing;
  f->app->phys3.callback_depth++;
  float mixed =
      f->friction(f->friction_user, (LubMaterialValue){a, (int32_t)material_a},
                  (LubMaterialValue){b, (int32_t)material_b});
  f->app->phys3.callback_depth--;
  return mixed;
}

static float on_restitution(float a, uint64_t material_a, float b,
                            uint64_t material_b) {
  const StepFunctions *f = g_mixing;
  f->app->phys3.callback_depth++;
  float mixed = f->restitution(f->restitution_user,
                               (LubMaterialValue){a, (int32_t)material_a},
                               (LubMaterialValue){b, (int32_t)material_b});
  f->app->phys3.callback_depth--;
  return mixed;
}

// Without a function, Box3D itself mixes as Phys3d.Step says.
// on_pre_solve is always there: for a fast body Box3D calls it without a look
// whether it is.
static void set_functions(b3WorldId world, StepFunctions *f) {
  b3World_SetCustomFilterCallback(world, f->filter ? on_filter : NULL, f);
  b3World_SetPreSolveCallback(world, on_pre_solve, f);
  b3World_SetFrictionCallback(world, f->friction ? on_friction : NULL);
  b3World_SetRestitutionCallback(world, f->restitution ? on_restitution : NULL);
}

static void prune_joints(Phys3dWorld *w) {
  for (uint32_t i = 0; i < JOINT_BUCKETS; ++i) {
    for (Phys3dEntry **at = &w->joints[i]; *at;) {
      if ((*at)->seen == w->generation)
        at = &(*at)->next;
      else
        destroy_joint(w->state, at);
    }
  }
}

static void prune_shapes(Phys3dBody *b) {
  for (uint32_t i = 0; i < SHAPE_BUCKETS; ++i) {
    for (Phys3dEntry **at = &b->shapes[i]; *at;) {
      if ((*at)->seen == b->world->generation)
        at = &(*at)->next;
      else
        destroy_shape(at);
    }
  }
}

static void prune_world(Phys3dWorld *w) {
  prune_joints(w);
  for (uint32_t i = 0; i < BODY_BUCKETS; ++i) {
    for (Phys3dEntry **at = &w->bodies[i]; *at;) {
      if ((*at)->seen == w->generation) {
        prune_shapes((Phys3dBody *)*at);
        at = &(*at)->next;
      } else {
        unmake_body((Phys3dBody *)*at);
        entry_free(w->state, at);
      }
    }
  }
}

static void run_command(Phys3dWorld *w, const Phys3dCommand *c, float held) {
  b3BodyId id = c->target;
  if (!b3Body_IsValid(id)) {
    Phys3dBody *b =
        phys_handle_get(&w->state->handles, c->body, PHYS_HANDLE_BODY);
    if (b)
      SDL_Log(
          "phys3d.step: body '%s' was made anew after a force or a velocity "
          "was given to it, which is dropped",
          b->entry.key);
    return;
  }
  switch (c->kind) {
  case COMMAND_FORCE:
    b3Body_ApplyForceToCenter(id, b3MulSV(held, c->vector), c->wake);
    return;
  case COMMAND_FORCE_AT:
    b3Body_ApplyForce(id, b3MulSV(held, c->vector), b3ToPos(c->second),
                      c->wake);
    return;
  case COMMAND_IMPULSE:
    b3Body_ApplyLinearImpulseToCenter(id, c->vector, c->wake);
    return;
  case COMMAND_IMPULSE_AT:
    b3Body_ApplyLinearImpulse(id, c->vector, b3ToPos(c->second), c->wake);
    return;
  case COMMAND_TORQUE:
    b3Body_ApplyTorque(id, b3MulSV(held, c->vector), c->wake);
    return;
  case COMMAND_ANGULAR_IMPULSE:
    b3Body_ApplyAngularImpulse(id, c->vector, c->wake);
    return;
  case COMMAND_VELOCITY:
    // Box3D wakes a body for a velocity whether it is asked to or not.
    if (!c->wake && !b3Body_IsAwake(id))
      return;
    b3Body_SetLinearVelocity(id, c->vector);
    b3Body_SetAngularVelocity(id, c->second);
    break;
  case COMMAND_TELEPORT:
    b3Body_SetTransform(id, b3ToPos(c->vector), c->rotation);
    break;
  case COMMAND_TARGET:
    b3Body_SetTargetTransform(
        id, (b3WorldTransform){b3ToPos(c->vector), c->rotation}, c->seconds,
        c->wake);
    return;
  }
  if (c->wake)
    b3Body_SetAwake(id, true);
}

// Box3D takes a force for one fixed step. The game gives it for the time of
// this Step, however many fixed steps that is, so the force grows or shrinks.
static void run_commands(Phys3dWorld *w, float dt) {
  float held =
      b3ClampFloat(dt, 0.0f, (float)w->max_steps * w->fixed_dt) / w->fixed_dt;
  const Phys3dCommand *commands = w->commands.items;
  for (int32_t i = 0; i < w->commands.count; ++i)
    run_command(w, &commands[i], held);
  w->commands.count = 0;
}

static int compare_buried(const void *a, const void *b) {
  uint64_t x = ((const Phys3dBuried *)a)->id, y = ((const Phys3dBuried *)b)->id;
  return (x > y) - (x < y);
}

// The shape of an event, which can be gone by now. The buried ones are sorted.
static LubShapeView3d event_view(const Phys3dWorld *w, b3ShapeId id) {
  if (b3Shape_IsValid(id))
    return keep_view(live_view(shape_of(id)));
  Phys3dBuried key = {.id = b3StoreShapeId(id)};
  const Phys3dBuried *found =
      SDL_bsearch(&key, w->buried.items, (size_t)w->buried.count, sizeof(key),
                  compare_buried);
  return keep_view(found ? found->view : (LubShapeView3d){0});
}

static LubContactEvent3d *push_contact(Phys3dWorld *w, LubPhys3dEventKind kind,
                                       b3ShapeId a, b3ShapeId b) {
  LubContactEvent3d *e =
      list_push(&w->contacts[kind], sizeof(LubContactEvent3d));
  e->a = event_view(w, a);
  e->b = event_view(w, b);
  return e;
}

// Box3D holds a point as the way to it from the center of mass of body A.
static LubVec3 contact_point(b3ShapeId a, const b3Manifold *m) {
  b3Pos center = b3Body_GetWorldCenter(b3Shape_GetBody(a));
  return vec3_of(b3ToVec3(b3OffsetPos(center, m->points[0].anchorA)));
}

static void read_contact_events(Phys3dWorld *w) {
  b3ContactEvents events = b3World_GetContactEvents(w->id);
  for (int i = 0; i < events.beginCount; ++i) {
    const b3ContactBeginTouchEvent *from = &events.beginEvents[i];
    LubContactEvent3d *e = push_contact(w, LUB_PHYS3D_EVENT_KIND_BEGIN,
                                        from->shapeIdA, from->shapeIdB);
    // The point is not in the event but in the contact, which can have ended
    // in the same step.
    if (!b3Contact_IsValid(from->contactId))
      continue;
    b3ContactData data = b3Contact_GetData(from->contactId);
    if (data.manifoldCount == 0)
      continue;
    e->normal = vec3_of(data.manifolds[0].normal);
    if (data.manifolds[0].pointCount > 0)
      e->point = contact_point(from->shapeIdA, &data.manifolds[0]);
  }
  for (int i = 0; i < events.endCount; ++i)
    push_contact(w, LUB_PHYS3D_EVENT_KIND_END, events.endEvents[i].shapeIdA,
                 events.endEvents[i].shapeIdB);
  for (int i = 0; i < events.hitCount; ++i) {
    const b3ContactHitEvent *from = &events.hitEvents[i];
    LubContactEvent3d *e = push_contact(w, LUB_PHYS3D_EVENT_KIND_HIT,
                                        from->shapeIdA, from->shapeIdB);
    e->point = vec3_of(b3ToVec3(from->point));
    e->normal = vec3_of(from->normal);
    e->approach_speed = from->approachSpeed;
  }
}

static void push_sensor(Phys3dWorld *w, LubPhys3dEventKind kind,
                        b3ShapeId sensor, b3ShapeId visitor) {
  LubSensorEvent3d *e = list_push(&w->sensors[kind], sizeof(LubSensorEvent3d));
  e->sensor = event_view(w, sensor);
  e->visitor = event_view(w, visitor);
}

static void read_sensor_events(Phys3dWorld *w) {
  b3SensorEvents events = b3World_GetSensorEvents(w->id);
  for (int i = 0; i < events.beginCount; ++i)
    push_sensor(w, LUB_PHYS3D_EVENT_KIND_BEGIN,
                events.beginEvents[i].sensorShapeId,
                events.beginEvents[i].visitorShapeId);
  for (int i = 0; i < events.endCount; ++i)
    push_sensor(w, LUB_PHYS3D_EVENT_KIND_END, events.endEvents[i].sensorShapeId,
                events.endEvents[i].visitorShapeId);
}

// A body has one event for the whole Step: where it is at the end, and whether
// it fell asleep in any of the fixed steps.
static void read_body_events(Phys3dWorld *w) {
  b3BodyEvents events = b3World_GetBodyEvents(w->id);
  for (int i = 0; i < events.moveCount; ++i) {
    const b3BodyMoveEvent *from = &events.moveEvents[i];
    Phys3dBody *b = from->userData;
    if (b->moved_in != w->steps) {
      b->moved_in = w->steps;
      b->moved_at = w->moves.count;
      LubBodyEvent3d *e = list_push(&w->moves, sizeof(LubBodyEvent3d));
      e->body = phys_str(need(phys_strdup(b->entry.key)));
    }
    LubBodyEvent3d *e = (LubBodyEvent3d *)w->moves.items + b->moved_at;
    e->position = vec3_of(b3ToVec3(from->transform.p));
    e->rotation = lub_quat_of(from->transform.q);
    e->fell_asleep = e->fell_asleep || from->fellAsleep;
  }
}

// Once for the whole Step, like the bodies.
static void read_joint_events(Phys3dWorld *w) {
  b3JointEvents events = b3World_GetJointEvents(w->id);
  for (int i = 0; i < events.count; ++i) {
    Phys3dJoint *j = b3Joint_GetUserData(events.jointEvents[i].jointId);
    if (j->strained_in == w->steps)
      continue;
    j->strained_in = w->steps;
    LubJointView3d *e = list_push(&w->strained, sizeof(LubJointView3d));
    *e = keep_joint(live_joint(j));
  }
}

// Box3D keeps the contact of bodies that hardly move as it worked it out,
// together with the material that it mixed for it then. In the first fixed step
// every contact is worked out, so that what the game changed since the last
// Step, or answers differently in its mixing functions, gets there. That misses
// the bodies that are asleep and wake up in it: their contacts have to be
// forgotten one by one, which any setter of a shape does.
static void forget_sleeping_contacts(Phys3dWorld *w) {
  for (uint32_t i = 0; i < BODY_BUCKETS; ++i) {
    for (Phys3dEntry *e = w->bodies[i]; e; e = e->next) {
      Phys3dBody *b = (Phys3dBody *)e;
      if (b3Body_GetType(b->id) == b3_staticBody || b3Body_IsAwake(b->id))
        continue;
      for (uint32_t k = 0; k < SHAPE_BUCKETS; ++k) {
        for (Phys3dEntry *at = b->shapes[k]; at; at = at->next) {
          const Phys3dShape *s = (Phys3dShape *)at;
          b3Shape_EnableHitEvents(s->id, s->options.hit_events);
        }
      }
    }
  }
}

static void fixed_step(Phys3dWorld *w, const StepFunctions *functions,
                       bool first) {
  b3World_SetContactRecycleDistance(w->id,
                                    first ? 0.0f : B3_CONTACT_RECYCLE_DISTANCE);
  // A function of the game can step another app.
  const StepFunctions *outer = g_mixing;
  g_mixing = functions;
  b3World_Step(w->id, w->fixed_dt, w->substeps);
  g_mixing = outer;
  // The events are only of the last step of Box3D, so they are read after each.
  if (w->buried.count > 1)
    SDL_qsort(w->buried.items, (size_t)w->buried.count, sizeof(Phys3dBuried),
              compare_buried);
  read_contact_events(w);
  read_sensor_events(w);
  read_body_events(w);
  read_joint_events(w);
  clear_buried(w);
}

static void step_world(Phys3dWorld *w, float dt, StepFunctions *functions) {
  if (!w->begun && !w->begin_missed) {
    SDL_Log("phys3d.step: no Phys3d.Begin since the last Step of world '%s'; "
            "what was declared before stays",
            w->entry.key);
    w->begin_missed = true;
  }
  if (w->prune)
    prune_world(w);
  run_commands(w, dt);
  clear_events(w);
  w->steps++;

  set_functions(w->id, functions);
  // The sum of many fixed_dt is a little less than the time that they stand
  // for.
  const double enough = (double)w->fixed_dt - 1e-9;
  if (dt > 0.0f)
    w->accumulator += (double)dt;
  if (w->accumulator >= 2.0 * enough)
    forget_sleeping_contacts(w);
  int32_t steps = 0;
  while (w->accumulator >= enough && steps < w->max_steps) {
    fixed_step(w, functions, steps == 0);
    // The step can come up to that much too early.
    w->accumulator = SDL_max(w->accumulator - (double)w->fixed_dt, 0.0);
    steps++;
  }
  bool dropped = w->accumulator >= enough;
  if (dropped)
    w->accumulator = 0.0;
  set_functions(w->id, &(StepFunctions){0});
  w->begun = false;

  w->last = (LubStepInfo){
      .steps = steps,
      .alpha = (float)(w->accumulator / (double)w->fixed_dt),
      .dropped = dropped,
      .contact_begins = w->contacts[LUB_PHYS3D_EVENT_KIND_BEGIN].count,
      .contact_ends = w->contacts[LUB_PHYS3D_EVENT_KIND_END].count,
      .contact_hits = w->contacts[LUB_PHYS3D_EVENT_KIND_HIT].count,
      .sensor_begins = w->sensors[LUB_PHYS3D_EVENT_KIND_BEGIN].count,
      .sensor_ends = w->sensors[LUB_PHYS3D_EVENT_KIND_END].count,
      .body_events = w->moves.count,
      .joint_events = w->strained.count,
  };
}

LubStatus lub_phys3d_step(
    LubContext *ctx, LubWorldRef3d world, float dt,
    bool (*filter)(void *user, const LubShapeView3d *, const LubShapeView3d *),
    void *filter_user, bool (*pre_solve)(void *user, const LubContact3d *),
    void *pre_solve_user,
    float (*friction)(void *user, LubMaterialValue, LubMaterialValue),
    void *friction_user,
    float (*restitution)(void *user, LubMaterialValue, LubMaterialValue),
    void *restitution_user) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.step";
  StepFunctions functions = {
      .app = app,
      .filter = filter,
      .filter_user = filter_user,
      .pre_solve = pre_solve,
      .pre_solve_user = pre_solve_user,
      .friction = friction,
      .friction_user = friction_user,
      .restitution = restitution,
      .restitution_user = restitution_user,
  };
  Phys3dWorld *w = check_world(app, world, fn);
  if (w && check_finite1(app, fn, "dt", dt))
    step_world(w, dt, &functions);
  else
    w = NULL;
  if (app->digest.enabled) {
    digest_tag(app, "phys3d_step");
    digest_i32(app, world.id);
    digest_i32(app, w ? w->last.steps : -1);
  }
  return w ? LUB_OK : LUB_ERROR;
}

// ------------------------------------------------------------------ find

LubStatus lub_phys3d_find_body(LubContext *ctx, LubWorldRef3d world, LubStr key,
                               LubBodyRef3d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.find_body";
  char name[PHYS_KEY_MAX];
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const Phys3dBody *b = entry_find(w->bodies, BODY_BUCKETS, name);
  if (!b)
    return LUB_NONE;
  *out = (LubBodyRef3d){b->entry.handle};
  return LUB_OK;
}

LubStatus lub_phys3d_find_shape(LubContext *ctx, LubBodyRef3d body, LubStr key,
                                LubShapeRef3d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.find_shape";
  char name[PHYS_KEY_MAX];
  Phys3dBody *b = check_body(app, body, fn);
  if (!b || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const Phys3dShape *s = entry_find(b->shapes, SHAPE_BUCKETS, name);
  if (!s)
    return LUB_NONE;
  *out = (LubShapeRef3d){s->entry.handle};
  return LUB_OK;
}

LubStatus lub_phys3d_find_joint(LubContext *ctx, LubWorldRef3d world,
                                LubStr key, LubJointRef3d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.find_joint";
  char name[PHYS_KEY_MAX];
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const Phys3dJoint *j = entry_find(w->joints, JOINT_BUCKETS, name);
  if (!j)
    return LUB_NONE;
  *out = (LubJointRef3d){j->entry.handle};
  return LUB_OK;
}

// ------------------------------------------------------------ read a body

LubStatus lub_phys3d_body_state(LubContext *ctx, LubBodyRef3d body,
                                LubBodyState3d *out) {
  Phys3dBody *b = check_body(lub_api_app(ctx), body, "phys3d.body_state");
  if (!b)
    return LUB_ERROR;
  *out = (LubBodyState3d){
      .position = vec3_of(b3ToVec3(b3Body_GetPosition(b->id))),
      .rotation = lub_quat_of(b3Body_GetRotation(b->id)),
      .velocity = vec3_of(b3Body_GetLinearVelocity(b->id)),
      .angular_velocity = vec3_of(b3Body_GetAngularVelocity(b->id)),
      .awake = b3Body_IsAwake(b->id),
  };
  return LUB_OK;
}

LubStatus lub_phys3d_mass(LubContext *ctx, LubBodyRef3d body,
                          LubMassData3d *out) {
  Phys3dBody *b = check_body(lub_api_app(ctx), body, "phys3d.mass");
  if (!b)
    return LUB_ERROR;
  b3MassData m = b3Body_GetMassData(b->id);
  *out = (LubMassData3d){
      .mass = m.mass,
      .inertia = {.xx = m.inertia.cx.x,
                  .yy = m.inertia.cy.y,
                  .zz = m.inertia.cz.z,
                  .xy = m.inertia.cy.x,
                  .xz = m.inertia.cz.x,
                  .yz = m.inertia.cz.y},
      .center = vec3_of(b3ToVec3(b3Body_GetWorldCenter(b->id))),
      .local_center = vec3_of(m.center),
  };
  return LUB_OK;
}

static Phys3dBody *check_body_point(App *app, LubBodyRef3d body, LubVec3 point,
                                    const char *fn) {
  Phys3dBody *b = check_body(app, body, fn);
  return b && check_finite3(app, fn, "point", point) ? b : NULL;
}

LubStatus lub_phys3d_world_point(LubContext *ctx, LubBodyRef3d body,
                                 LubVec3 point, LubVec3 *out) {
  Phys3dBody *b =
      check_body_point(lub_api_app(ctx), body, point, "phys3d.world_point");
  if (!b)
    return LUB_ERROR;
  *out = vec3_of(b3ToVec3(b3Body_GetWorldPoint(b->id, b3_of(point))));
  return LUB_OK;
}

LubStatus lub_phys3d_local_point(LubContext *ctx, LubBodyRef3d body,
                                 LubVec3 point, LubVec3 *out) {
  Phys3dBody *b =
      check_body_point(lub_api_app(ctx), body, point, "phys3d.local_point");
  if (!b)
    return LUB_ERROR;
  *out = vec3_of(b3Body_GetLocalPoint(b->id, b3ToPos(b3_of(point))));
  return LUB_OK;
}

LubStatus lub_phys3d_velocity_at(LubContext *ctx, LubBodyRef3d body,
                                 LubVec3 point, LubVec3 *out) {
  Phys3dBody *b =
      check_body_point(lub_api_app(ctx), body, point, "phys3d.velocity_at");
  if (!b)
    return LUB_ERROR;
  *out = vec3_of(b3Body_GetWorldPointVelocity(b->id, b3ToPos(b3_of(point))));
  return LUB_OK;
}

LubStatus lub_phys3d_body_shapes(LubContext *ctx, LubBodyRef3d body,
                                 const LubShapeView3d **out,
                                 int32_t *out_count) {
  App *app = lub_api_app(ctx);
  Phys3dBody *b = check_body(app, body, "phys3d.body_shapes");
  if (!b)
    return LUB_ERROR;
  size_t count = (size_t)b3Body_GetShapeCount(b->id);
  b3ShapeId *ids = lub_api_frame_memory(app, count * sizeof(*ids));
  int n = b3Body_GetShapes(b->id, ids, (int)count);
  LubShapeView3d *views = lub_api_frame_memory(app, count * sizeof(*views));
  for (int i = 0; i < n; ++i)
    views[i] = give_shape(app, ids[i]);
  *out = views;
  *out_count = n;
  return LUB_OK;
}

LubStatus lub_phys3d_body_joints(LubContext *ctx, LubBodyRef3d body,
                                 const LubJointView3d **out,
                                 int32_t *out_count) {
  App *app = lub_api_app(ctx);
  Phys3dBody *b = check_body(app, body, "phys3d.body_joints");
  if (!b)
    return LUB_ERROR;
  size_t count = (size_t)b3Body_GetJointCount(b->id);
  b3JointId *ids = lub_api_frame_memory(app, count * sizeof(*ids));
  int n = b3Body_GetJoints(b->id, ids, (int)count);
  LubJointView3d *views = lub_api_frame_memory(app, count * sizeof(*views));
  for (int i = 0; i < n; ++i)
    views[i] = give_joint(app, live_joint(b3Joint_GetUserData(ids[i])));
  *out = views;
  *out_count = n;
  return LUB_OK;
}

LubStatus lub_phys3d_body_contacts(LubContext *ctx, LubBodyRef3d body,
                                   const LubContact3d **out,
                                   int32_t *out_count) {
  App *app = lub_api_app(ctx);
  Phys3dBody *b = check_body(app, body, "phys3d.body_contacts");
  if (!b)
    return LUB_ERROR;
  size_t count = (size_t)b3Body_GetContactCapacity(b->id);
  b3ContactData *data = lub_api_frame_memory(app, count * sizeof(*data));
  int n = b3Body_GetContactData(b->id, data, (int)count);
  LubContact3d *contacts = lub_api_frame_memory(app, count * sizeof(*contacts));
  for (int i = 0; i < n; ++i) {
    LubContact3d c = {.a = give_shape(app, data[i].shapeIdA),
                      .b = give_shape(app, data[i].shapeIdB)};
    if (data[i].manifoldCount > 0) {
      const b3Manifold *m = &data[i].manifolds[0];
      c.normal = vec3_of(m->normal);
      c.point_count = m->pointCount;
      if (m->pointCount > 0) {
        c.point = contact_point(data[i].shapeIdA, m);
        c.separation = m->points[0].separation;
      }
    }
    contacts[i] = c;
  }
  *out = contacts;
  *out_count = n;
  return LUB_OK;
}

// --------------------------------------------------- read a joint, a shape

// How far a value is out of its limit.
static float beyond(float value, bool limited, float lower, float upper) {
  if (!limited)
    return 0.0f;
  if (value < lower)
    return lower - value;
  return value > upper ? value - upper : 0.0f;
}

// Box3D's own b3Joint_GetLinearSeparation and b3Joint_GetAngularSeparation take
// the axes of body A for those of most joints and leave the rest rotation out,
// so a slider along y would be off by as much as it has moved. The angle of a
// wheel they do not have at all.
static void joint_separation(const Phys3dJoint *j, LubJointInfo3d *out) {
  b3JointId id = j->id;
  b3Transform local_a = b3Joint_GetLocalFrameA(id);
  b3Transform local_b = b3Joint_GetLocalFrameB(id);
  b3WorldTransform a = b3Body_GetTransform(j->a->id);
  b3WorldTransform b = b3Body_GetTransform(j->b->id);
  b3Quat turn_a = b3MulQuat(a.q, local_a.q);
  // Frame B as frame A sees it.
  b3Vec3 off =
      b3InvRotateVector(turn_a, b3SubPos(b3TransformWorldPoint(b, local_b.p),
                                         b3TransformWorldPoint(a, local_a.p)));
  b3Quat turned = b3InvMulQuat(turn_a, b3MulQuat(b.q, local_b.q));
  if (turned.s < 0.0f)
    turned = b3NegateQuat(turned);      // the same rotation, the short way
  float tilt = b3GetSwingAngle(turned); // between the two z axes
  switch (j->type) {
  case LUB_PHYS3D_JOINT_TYPE_FILTER:
  case LUB_PHYS3D_JOINT_TYPE_MOTOR:
    break;
  case LUB_PHYS3D_JOINT_TYPE_DISTANCE:
  case LUB_PHYS3D_JOINT_TYPE_MOTION_LOCK:
    out->linear_separation = b3Joint_GetLinearSeparation(id);
    out->angular_separation = b3Joint_GetAngularSeparation(id);
    break;
  case LUB_PHYS3D_JOINT_TYPE_PARALLEL:
    out->angular_separation = tilt;
    break;
  case LUB_PHYS3D_JOINT_TYPE_PRISMATIC:
    out->linear_separation =
        b3Length((b3Vec3){beyond(off.x, b3PrismaticJoint_IsLimitEnabled(id),
                                 b3PrismaticJoint_GetLowerLimit(id),
                                 b3PrismaticJoint_GetUpperLimit(id)),
                          off.y, off.z});
    out->angular_separation = b3GetQuatAngle(turned);
    break;
  case LUB_PHYS3D_JOINT_TYPE_REVOLUTE:
    out->linear_separation = b3Length(off);
    out->angular_separation =
        hypotf(tilt, beyond(b3GetTwistAngle(turned),
                            b3RevoluteJoint_IsLimitEnabled(id),
                            b3RevoluteJoint_GetLowerLimit(id),
                            b3RevoluteJoint_GetUpperLimit(id)));
    break;
  case LUB_PHYS3D_JOINT_TYPE_SPHERICAL:
    out->linear_separation = b3Length(off);
    out->angular_separation =
        hypotf(beyond(tilt, b3SphericalJoint_IsConeLimitEnabled(id), 0.0f,
                      b3SphericalJoint_GetConeLimit(id)),
               beyond(b3GetTwistAngle(turned),
                      b3SphericalJoint_IsTwistLimitEnabled(id),
                      b3SphericalJoint_GetLowerTwistLimit(id),
                      b3SphericalJoint_GetUpperTwistLimit(id)));
    break;
  case LUB_PHYS3D_JOINT_TYPE_WELD:
    if (b3WeldJoint_GetLinearHertz(id) == 0.0f)
      out->linear_separation = b3Length(off);
    if (b3WeldJoint_GetAngularHertz(id) == 0.0f)
      out->angular_separation = b3GetQuatAngle(turned);
    break;
  case LUB_PHYS3D_JOINT_TYPE_WHEEL:
    out->linear_separation = b3Length(
        (b3Vec3){beyond(off.x, b3WheelJoint_IsSuspensionLimitEnabled(id),
                        b3WheelJoint_GetLowerSuspensionLimit(id),
                        b3WheelJoint_GetUpperSuspensionLimit(id)),
                 off.y, off.z});
    if (b3WheelJoint_IsSteeringEnabled(id)) {
      // Steering turns the axle around x, which keeps the two square.
      float x = b3RotateVector(turned, b3Vec3_axisZ).x;
      out->angular_separation =
          hypotf(asinf(b3ClampFloat(x, -1.0f, 1.0f)),
                 beyond(b3WheelJoint_GetSteeringAngle(id),
                        b3WheelJoint_IsSteeringLimitEnabled(id),
                        b3WheelJoint_GetLowerSteeringLimit(id),
                        b3WheelJoint_GetUpperSteeringLimit(id)));
    } else {
      out->angular_separation = tilt;
    }
    break;
  }
}

// How fast B turns around the axis, seen from A.
static float revolute_speed(const Phys3dJoint *j) {
  b3Quat turn =
      b3MulQuat(b3Body_GetRotation(j->a->id), b3Joint_GetLocalFrameA(j->id).q);
  return b3Dot(b3RotateVector(turn, b3Vec3_axisZ),
               b3Sub(b3Body_GetAngularVelocity(j->b->id),
                     b3Body_GetAngularVelocity(j->a->id)));
}

LubStatus lub_phys3d_joint_info(LubContext *ctx, LubJointRef3d joint,
                                LubJointInfo3d *out) {
  App *app = lub_api_app(ctx);
  Phys3dJoint *j = check_joint(app, joint, "phys3d.joint_info");
  if (!j)
    return LUB_ERROR;
  b3JointId id = j->id;
  LubJointInfo3d info = {
      .view = give_joint(app, live_joint(j)),
      .force = vec3_of(b3Joint_GetConstraintForce(id)),
      .torque = vec3_of(b3Joint_GetConstraintTorque(id)),
  };
  joint_separation(j, &info);
  switch (j->type) {
  case LUB_PHYS3D_JOINT_TYPE_DISTANCE:
    info.has_length = info.has_motor_force = true;
    info.length = b3DistanceJoint_GetCurrentLength(id);
    info.motor_force = b3DistanceJoint_GetMotorForce(id);
    break;
  case LUB_PHYS3D_JOINT_TYPE_PRISMATIC:
    info.has_translation = info.has_speed = info.has_motor_force = true;
    info.translation = b3PrismaticJoint_GetTranslation(id);
    info.speed = b3PrismaticJoint_GetSpeed(id);
    info.motor_force = b3PrismaticJoint_GetMotorForce(id);
    break;
  case LUB_PHYS3D_JOINT_TYPE_REVOLUTE:
    info.has_angle = info.has_speed = info.has_motor_torque = true;
    info.angle = b3RevoluteJoint_GetAngle(id);
    info.speed = revolute_speed(j);
    info.motor_torque = b3RevoluteJoint_GetMotorTorque(id);
    break;
  case LUB_PHYS3D_JOINT_TYPE_SPHERICAL:
    info.has_motor_torque_vector = true;
    info.motor_torque_vector = vec3_of(b3SphericalJoint_GetMotorTorque(id));
    break;
  case LUB_PHYS3D_JOINT_TYPE_WHEEL:
    info.has_speed = info.has_motor_torque = true;
    info.speed = b3WheelJoint_GetSpinSpeed(id);
    info.motor_torque = b3WheelJoint_GetSpinTorque(id);
    break;
  default:
    break;
  }
  *out = info;
  return LUB_OK;
}

LubStatus lub_phys3d_shape_info(LubContext *ctx, LubShapeRef3d shape,
                                LubShapeInfo3d *out) {
  App *app = lub_api_app(ctx);
  Phys3dShape *s = check_shape(app, shape, "phys3d.shape_info");
  if (!s)
    return LUB_ERROR;
  const LubShapeOptions *o = &s->options;
  b3AABB box = b3Shape_GetAABB(s->id);
  *out = (LubShapeInfo3d){
      .view = give_view(app, live_view(s)),
      .kind = s->kind,
      .density = o->density,
      .friction = o->friction,
      .restitution = o->restitution,
      .filter = o->filter,
      .sensor = o->sensor,
      .contact_events = o->contact_events,
      .hit_events = o->hit_events,
      .sensor_events = o->sensor_events,
      .pre_solve = o->pre_solve,
      .bounds = {vec3_of(box.lowerBound), vec3_of(box.upperBound)},
  };
  return LUB_OK;
}

LubStatus lub_phys3d_shape_closest_point(LubContext *ctx, LubShapeRef3d shape,
                                         LubVec3 point, LubVec3 *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.shape_closest_point";
  Phys3dShape *s = check_shape(app, shape, fn);
  if (!s || !check_finite3(app, fn, "point", point))
    return LUB_ERROR;
  if (s->mesh || s->height_field || s->compound)
    return lub_api_fail(app,
                        "%s: '%s' is a mesh, a height field or a compound, "
                        "which Box3D has no closest point for",
                        fn, s->entry.key);
  *out = vec3_of(b3Shape_GetClosestPoint(s->id, b3_of(point)));
  return LUB_OK;
}

static LubRayHit3d ray_hit(App *app, const Phys3dShape *s, b3Pos point,
                           b3Vec3 normal, float fraction, uint64_t material_id,
                           int triangle, int child) {
  LubRayHit3d hit = {
      .shape = give_view(app, live_view(s)),
      .point = vec3_of(b3ToVec3(point)),
      .normal = vec3_of(normal),
      .fraction = fraction,
      .material_id = (int32_t)material_id,
  };
  if (s->mesh)
    hit.triangle = s->places[triangle];
  if (s->height_field)
    hit.triangle = triangle;
  if (s->compound)
    hit.child = s->places[child];
  return hit;
}

LubStatus lub_phys3d_shape_raycast(LubContext *ctx, LubShapeRef3d shape,
                                   LubVec3 from, LubVec3 translation,
                                   LubRayHit3d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.shape_raycast";
  Phys3dShape *s = check_shape(app, shape, fn);
  if (!s || !check_finite3(app, fn, "from", from) ||
      !check_translation(app, fn, translation))
    return LUB_ERROR;
  b3WorldCastOutput r =
      b3Shape_RayCast(s->id, b3ToPos(b3_of(from)), b3_of(translation));
  if (!r.hit)
    return LUB_NONE;
  // Of a mesh or a compound with materials, that of the triangle or the part.
  b3SurfaceMaterial m =
      b3Shape_GetMeshSurfaceMaterial(s->id, b3MaxInt(r.materialIndex, 0));
  *out = ray_hit(app, s, r.point, r.normal, r.fraction, m.userMaterialId,
                 r.triangleIndex, r.childIndex);
  return LUB_OK;
}

// ---------------------------------------------------------- read a world

LubStatus lub_phys3d_world_info(LubContext *ctx, LubWorldRef3d world,
                                LubWorldInfo3d *out) {
  Phys3dWorld *w = check_world(lub_api_app(ctx), world, "phys3d.world_info");
  if (!w)
    return LUB_ERROR;
  *out = (LubWorldInfo3d){
      .gravity = vec3_of(b3World_GetGravity(w->id)),
      .fixed_dt = w->fixed_dt,
      .substeps = w->substeps,
      .max_steps = w->max_steps,
      .accumulator = (float)w->accumulator,
      .awake_bodies = b3World_GetAwakeBodyCount(w->id),
  };
  return LUB_OK;
}

LubStatus lub_phys3d_step_info(LubContext *ctx, LubWorldRef3d world,
                               LubStepInfo *out) {
  const Phys3dWorld *w =
      check_world(lub_api_app(ctx), world, "phys3d.step_info");
  if (!w)
    return LUB_ERROR;
  *out = w->last;
  return LUB_OK;
}

// The lists of the world hold until its next Step, which can come before the
// end of the frame, so the game gets copies.

LubStatus lub_phys3d_contacts(LubContext *ctx, LubWorldRef3d world,
                              LubPhys3dEventKind kind,
                              const LubContactEvent3d **out,
                              int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.contacts";
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w)
    return LUB_ERROR;
  if (kind != LUB_PHYS3D_EVENT_KIND_BEGIN &&
      kind != LUB_PHYS3D_EVENT_KIND_END && kind != LUB_PHYS3D_EVENT_KIND_HIT)
    return lub_api_fail(app, "%s: kind must be Begin, End or Hit", fn);
  const Phys3dList *list = &w->contacts[kind];
  LubContactEvent3d *events = lub_api_frame_copy(
      app, list->items, (size_t)list->count * sizeof(*events));
  for (int32_t i = 0; i < list->count; ++i) {
    events[i].a = give_view(app, events[i].a);
    events[i].b = give_view(app, events[i].b);
  }
  *out = events;
  *out_count = list->count;
  return LUB_OK;
}

LubStatus lub_phys3d_sensors(LubContext *ctx, LubWorldRef3d world,
                             LubPhys3dEventKind kind,
                             const LubSensorEvent3d **out, int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.sensors";
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w)
    return LUB_ERROR;
  if (kind != LUB_PHYS3D_EVENT_KIND_BEGIN && kind != LUB_PHYS3D_EVENT_KIND_END)
    return lub_api_fail(app, "%s: kind must be Begin or End", fn);
  const Phys3dList *list = &w->sensors[kind];
  LubSensorEvent3d *events = lub_api_frame_copy(
      app, list->items, (size_t)list->count * sizeof(*events));
  for (int32_t i = 0; i < list->count; ++i) {
    events[i].sensor = give_view(app, events[i].sensor);
    events[i].visitor = give_view(app, events[i].visitor);
  }
  *out = events;
  *out_count = list->count;
  return LUB_OK;
}

LubStatus lub_phys3d_body_events(LubContext *ctx, LubWorldRef3d world,
                                 const LubBodyEvent3d **out,
                                 int32_t *out_count) {
  App *app = lub_api_app(ctx);
  Phys3dWorld *w = check_world(app, world, "phys3d.body_events");
  if (!w)
    return LUB_ERROR;
  LubBodyEvent3d *events = lub_api_frame_copy(
      app, w->moves.items, (size_t)w->moves.count * sizeof(*events));
  for (int32_t i = 0; i < w->moves.count; ++i)
    move_text(app, (LubStr *[]){&events[i].body}, 1);
  *out = events;
  *out_count = w->moves.count;
  return LUB_OK;
}

LubStatus lub_phys3d_joint_events(LubContext *ctx, LubWorldRef3d world,
                                  const LubJointView3d **out,
                                  int32_t *out_count) {
  App *app = lub_api_app(ctx);
  Phys3dWorld *w = check_world(app, world, "phys3d.joint_events");
  if (!w)
    return LUB_ERROR;
  LubJointView3d *events = lub_api_frame_copy(
      app, w->strained.items, (size_t)w->strained.count * sizeof(*events));
  for (int32_t i = 0; i < w->strained.count; ++i)
    events[i] = give_joint(app, events[i]);
  *out = events;
  *out_count = w->strained.count;
  return LUB_OK;
}

// --------------------------------------------------------------- queries

static b3QueryFilter query_filter(LubCollisionFilter f) {
  b3QueryFilter filter = b3DefaultQueryFilter();
  filter.categoryBits = (uint64_t)f.category;
  filter.maskBits = (uint64_t)f.mask;
  return filter;
}

// What a query has found so far. The list is in the memory of the frame.
typedef struct Found {
  App *app;
  Phys3dList list;
} Found;

static bool on_overlap(b3ShapeId id, void *context) {
  Found *found = context;
  LubShapeView3d *view = list_push(&found->list, sizeof(*view));
  *view = give_shape(found->app, id);
  return true;
}

// Box3D finds them in the order of its tree. A hit goes in behind those that
// are nearer or as near.
static float on_hit(b3ShapeId id, b3Pos point, b3Vec3 normal, float fraction,
                    uint64_t material_id, int triangle, int child,
                    void *context) {
  Found *found = context;
  const LubRayHit3d *hits = found->list.items;
  int32_t at = found->list.count;
  while (at > 0 && hits[at - 1].fraction > fraction)
    at--;
  LubRayHit3d *hit = list_insert(&found->list, at, sizeof(*hit));
  *hit = ray_hit(found->app, shape_of(id), point, normal, fraction, material_id,
                 triangle, child);
  return 1.0f; // go on, as far as before
}

LubStatus lub_phys3d_raycast(LubContext *ctx, LubWorldRef3d world, LubVec3 from,
                             LubVec3 translation, LubCollisionFilter filter,
                             LubRayHit3d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.raycast";
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w || !check_finite3(app, fn, "from", from) ||
      !check_translation(app, fn, translation))
    return LUB_ERROR;
  b3RayResult r = b3World_CastRayClosest(
      w->id, b3ToPos(b3_of(from)), b3_of(translation), query_filter(filter));
  if (!r.hit)
    return LUB_NONE;
  *out = ray_hit(app, shape_of(r.shapeId), r.point, r.normal, r.fraction,
                 r.userMaterialId, r.triangleIndex, r.childIndex);
  return LUB_OK;
}

LubStatus lub_phys3d_raycast_all(LubContext *ctx, LubWorldRef3d world,
                                 LubVec3 from, LubVec3 translation,
                                 LubCollisionFilter filter,
                                 const LubRayHit3d **out, int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.raycast_all";
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w || !check_finite3(app, fn, "from", from) ||
      !check_translation(app, fn, translation))
    return LUB_ERROR;
  Found found = {.app = app, .list.frame = app};
  b3World_CastRay(w->id, b3ToPos(b3_of(from)), b3_of(translation),
                  query_filter(filter), on_hit, &found);
  *out = found.list.items;
  *out_count = found.list.count;
  return LUB_OK;
}

// A form as the queries of Box3D take it: points around an origin, which keeps
// them exact far from the origin of the world.
typedef struct Proxy {
  b3Pos origin;
  b3Vec3 points[8];
  int count;
  float radius;
} Proxy;

static bool form_proxy(App *app, const char *fn, const LubSolidShape3d *form,
                       Proxy *out) {
  const char *wrong = solid_mistake(form);
  if (wrong) {
    lub_api_fail(app, "%s: %s", fn, wrong);
    return false;
  }
  *out = (Proxy){0};
  switch (form->which) {
  case LUB_SOLID_SHAPE3D_SPHERE_SHAPE3D:
    out->origin = b3ToPos(b3_of(form->of.sphere_shape3d.center));
    out->count = 1;
    out->radius = form->of.sphere_shape3d.radius;
    break;
  case LUB_SOLID_SHAPE3D_BOX_SHAPE3D: {
    const LubBoxShape3d *box = &form->of.box_shape3d;
    b3Quat turn = quat_of(box->rotation);
    out->origin = b3ToPos(b3_of(box->center));
    for (int i = 0; i < 8; ++i) {
      b3Vec3 corner = {i & 4 ? box->half_size.x : -box->half_size.x,
                       i & 2 ? box->half_size.y : -box->half_size.y,
                       i & 1 ? box->half_size.z : -box->half_size.z};
      out->points[i] = b3RotateVector(turn, corner);
    }
    out->count = 8;
    break;
  }
  case LUB_SOLID_SHAPE3D_CAPSULE_SHAPE3D: {
    const LubCapsuleShape3d *capsule = &form->of.capsule_shape3d;
    b3Vec3 a = b3_of(capsule->a), b = b3_of(capsule->b);
    b3Vec3 middle = b3MulSV(0.5f, b3Add(a, b));
    out->origin = b3ToPos(middle);
    out->points[0] = b3Sub(a, middle);
    out->points[1] = b3Sub(b, middle);
    out->count = 2;
    out->radius = capsule->radius;
    break;
  }
  }
  return true;
}

// The hits of a moved form.
static bool cast_form(App *app, const char *fn, LubWorldRef3d world,
                      const LubSolidShape3d *form, LubVec3 translation,
                      LubCollisionFilter filter, Found *found) {
  Proxy proxy;
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w || !form_proxy(app, fn, form, &proxy) ||
      !check_translation(app, fn, translation))
    return false;
  *found = (Found){.app = app, .list.frame = app};
  b3World_CastShape(w->id, proxy.origin,
                    &(b3ShapeProxy){proxy.points, proxy.count, proxy.radius},
                    b3_of(translation), query_filter(filter), on_hit, found);
  return true;
}

LubStatus lub_phys3d_shape_cast(LubContext *ctx, LubWorldRef3d world,
                                const LubSolidShape3d *form,
                                LubVec3 translation, LubCollisionFilter filter,
                                LubRayHit3d *out) {
  Found found;
  if (!cast_form(lub_api_app(ctx), "phys3d.shape_cast", world, form,
                 translation, filter, &found))
    return LUB_ERROR;
  if (found.list.count == 0)
    return LUB_NONE;
  *out = *(const LubRayHit3d *)found.list.items;
  return LUB_OK;
}

LubStatus lub_phys3d_shape_cast_all(LubContext *ctx, LubWorldRef3d world,
                                    const LubSolidShape3d *form,
                                    LubVec3 translation,
                                    LubCollisionFilter filter,
                                    const LubRayHit3d **out,
                                    int32_t *out_count) {
  Found found;
  if (!cast_form(lub_api_app(ctx), "phys3d.shape_cast_all", world, form,
                 translation, filter, &found))
    return LUB_ERROR;
  *out = found.list.items;
  *out_count = found.list.count;
  return LUB_OK;
}

LubStatus lub_phys3d_overlap_bounds(LubContext *ctx, LubWorldRef3d world,
                                    LubBounds3d bounds,
                                    LubCollisionFilter filter,
                                    const LubShapeView3d **out,
                                    int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.overlap_bounds";
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w || !check_finite3(app, fn, "Min", bounds.min) ||
      !check_finite3(app, fn, "Max", bounds.max))
    return LUB_ERROR;
  if (bounds.min.x > bounds.max.x || bounds.min.y > bounds.max.y ||
      bounds.min.z > bounds.max.z)
    return lub_api_fail(app, "%s: Min must not be more than Max", fn);
  Found found = {.app = app, .list.frame = app};
  b3World_OverlapAABB(w->id, (b3AABB){b3_of(bounds.min), b3_of(bounds.max)},
                      query_filter(filter), on_overlap, &found);
  *out = found.list.items;
  *out_count = found.list.count;
  return LUB_OK;
}

LubStatus lub_phys3d_overlap_shape(LubContext *ctx, LubWorldRef3d world,
                                   const LubSolidShape3d *form,
                                   LubCollisionFilter filter,
                                   const LubShapeView3d **out,
                                   int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.overlap_shape";
  Proxy proxy;
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w || !form_proxy(app, fn, form, &proxy))
    return LUB_ERROR;
  Found found = {.app = app, .list.frame = app};
  b3World_OverlapShape(w->id, proxy.origin,
                       &(b3ShapeProxy){proxy.points, proxy.count, proxy.radius},
                       query_filter(filter), on_overlap, &found);
  *out = found.list.items;
  *out_count = found.list.count;
  return LUB_OK;
}

// The mover around its middle, which goes to origin.
static bool make_mover(App *app, const char *fn, const LubCapsuleShape3d *mover,
                       b3Capsule *out, b3Pos *origin) {
  const char *wrong = capsule_mistake(mover);
  // Box3D takes a skin of about a centimeter off the mover.
  if (!wrong && mover->radius <= 0.011f)
    wrong = "the Radius of a mover must be more than 0.011";
  if (wrong) {
    lub_api_fail(app, "%s: %s", fn, wrong);
    return false;
  }
  b3Vec3 a = b3_of(mover->a), b = b3_of(mover->b);
  b3Vec3 middle = b3MulSV(0.5f, b3Add(a, b));
  *out = (b3Capsule){b3Sub(a, middle), b3Sub(b, middle), mover->radius};
  *origin = b3ToPos(middle);
  return true;
}

LubStatus lub_phys3d_cast_mover(LubContext *ctx, LubWorldRef3d world,
                                LubCapsuleShape3d mover, LubVec3 translation,
                                LubCollisionFilter filter, float *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.cast_mover";
  b3Capsule capsule;
  b3Pos origin;
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w || !make_mover(app, fn, &mover, &capsule, &origin) ||
      !check_finite3(app, fn, "translation", translation))
    return LUB_ERROR;
  // Box3D has nothing to say about a mover that does not move.
  *out = has_length(translation)
             ? b3World_CastMover(w->id, origin, &capsule, b3_of(translation),
                                 query_filter(filter), NULL, NULL)
             : 1.0f;
  return LUB_OK;
}

typedef struct MoverPlanes {
  App *app;
  b3Pos origin;
  b3Capsule mover; // around origin
  Phys3dList list; // LubMoverPlane3d
} MoverPlanes;

// For a round shape, the point of Box3D is in the middle of it. The game gets
// one on the face.
static bool on_planes(b3ShapeId id, const b3PlaneResult *planes, int count,
                      void *context) {
  MoverPlanes *found = context;
  const b3Capsule *mover = &found->mover;
  for (int i = 0; i < count; ++i) {
    b3Vec3 normal = planes[i].plane.normal, inside = planes[i].point;
    float depth = planes[i].plane.offset;
    float deepest = b3MinFloat(b3Dot(normal, mover->center1),
                               b3Dot(normal, mover->center2)) -
                    mover->radius;
    float face = deepest + depth;
    b3Vec3 point = b3MulAdd(inside, face - b3Dot(normal, inside), normal);
    LubMoverPlane3d *plane = list_push(&found->list, sizeof(*plane));
    *plane = (LubMoverPlane3d){
        .shape = give_shape(found->app, id),
        .point = vec3_of(b3ToVec3(b3OffsetPos(found->origin, point))),
        .normal = vec3_of(normal),
        .depth = depth,
    };
  }
  return true;
}

LubStatus lub_phys3d_collide_mover(LubContext *ctx, LubWorldRef3d world,
                                   LubCapsuleShape3d mover,
                                   LubCollisionFilter filter,
                                   const LubMoverPlane3d **out,
                                   int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys3d.collide_mover";
  MoverPlanes found = {.app = app, .list.frame = app};
  Phys3dWorld *w = check_world(app, world, fn);
  if (!w || !make_mover(app, fn, &mover, &found.mover, &found.origin))
    return LUB_ERROR;
  b3World_CollideMover(w->id, found.origin, &found.mover, query_filter(filter),
                       on_planes, &found);
  *out = found.list.items;
  *out_count = found.list.count;
  return LUB_OK;
}

// ----------------------------------------------------------------- debug

LubStatus lub_phys3d_profile(LubContext *ctx, LubWorldRef3d world,
                             LubPhysicsProfile *out) {
  Phys3dWorld *w = check_world(lub_api_app(ctx), world, "phys3d.profile");
  if (!w)
    return LUB_ERROR;
  b3Profile p = b3World_GetProfile(w->id);
  // The library counts in milliseconds
  *out = (LubPhysicsProfile){
      .step = p.step / 1000,
      .pairs = p.pairs / 1000,
      .collide = p.collide / 1000,
      .solve = p.solve / 1000,
      .solver_setup = p.solverSetup / 1000,
      .constraints = p.constraints / 1000,
      .prepare_constraints = p.prepareConstraints / 1000,
      .integrate_velocities = p.integrateVelocities / 1000,
      .warm_start = p.warmStart / 1000,
      .solve_impulses = p.solveImpulses / 1000,
      .integrate_positions = p.integratePositions / 1000,
      .relax_impulses = p.relaxImpulses / 1000,
      .restitution = p.restitution / 1000,
      .store_impulses = p.storeImpulses / 1000,
      .split_islands = p.splitIslands / 1000,
      .transforms = p.transforms / 1000,
      .sensor_hits = p.sensorHits / 1000,
      .joint_events = p.jointEvents / 1000,
      .hit_events = p.hitEvents / 1000,
      .refit = p.refit / 1000,
      .bullets = p.bullets / 1000,
      .sleep_islands = p.sleepIslands / 1000,
      .sensors = p.sensors / 1000,
  };
  return LUB_OK;
}

LubStatus lub_phys3d_counters(LubContext *ctx, LubWorldRef3d world,
                              LubPhysicsCounters *out) {
  Phys3dWorld *w = check_world(lub_api_app(ctx), world, "phys3d.counters");
  if (!w)
    return LUB_ERROR;
  b3Counters c = b3World_GetCounters(w->id);
  *out = (LubPhysicsCounters){
      .bodies = c.bodyCount,
      .shapes = c.shapeCount,
      .contacts = c.contactCount,
      .joints = c.jointCount,
      .islands = c.islandCount,
      .stack_used = c.stackUsed,
      .static_tree_height = c.staticTreeHeight,
      .tree_height = c.treeHeight,
      .bytes = (int32_t)c.byteCount,
      .tasks = c.taskCount,
  };
  return LUB_OK;
}

// ---------------------------------------------------------- move a body
// Bodies move only in Step, so these wait for the next one.

static LubStatus push_command(LubContext *ctx, const char *fn,
                              LubBodyRef3d body, Phys3dCommandKind kind,
                              LubVec3 vector, LubVec3 second, LubQuat rotation,
                              float seconds, bool wake) {
  App *app = lub_api_app(ctx);
  Phys3dBody *b = check_body(app, body, fn);
  if (!b)
    return LUB_ERROR;
  if (!finite3(vector) || !finite3(second) || !finite4(rotation))
    return lub_api_fail(app, "%s: a number is not finite", fn);
  if (kind == COMMAND_TARGET && !more_than_zero(seconds))
    return lub_api_fail(app, "%s: seconds must be more than 0", fn);
  Phys3dCommand *c = list_push(&b->world->commands, sizeof(*c));
  *c = (Phys3dCommand){
      .kind = kind,
      .body = b->entry.handle,
      .target = b->id,
      .wake = wake,
      .vector = b3_of(vector),
      .second = b3_of(second),
      .rotation = quat_of(rotation),
      .seconds = seconds,
  };
  return LUB_OK;
}

static LubStatus push_vector(LubContext *ctx, const char *fn, LubBodyRef3d body,
                             Phys3dCommandKind kind, LubVec3 vector,
                             LubVec3 second, bool wake) {
  return push_command(ctx, fn, body, kind, vector, second, (LubQuat){0}, 0.0f,
                      wake);
}

LubStatus lub_phys3d_add_force(LubContext *ctx, LubBodyRef3d body,
                               LubVec3 force, bool wake) {
  return push_vector(ctx, "phys3d.add_force", body, COMMAND_FORCE, force,
                     (LubVec3){0}, wake);
}

LubStatus lub_phys3d_add_force_at(LubContext *ctx, LubBodyRef3d body,
                                  LubVec3 force, LubVec3 point, bool wake) {
  return push_vector(ctx, "phys3d.add_force_at", body, COMMAND_FORCE_AT, force,
                     point, wake);
}

LubStatus lub_phys3d_add_impulse(LubContext *ctx, LubBodyRef3d body,
                                 LubVec3 impulse, bool wake) {
  return push_vector(ctx, "phys3d.add_impulse", body, COMMAND_IMPULSE, impulse,
                     (LubVec3){0}, wake);
}

LubStatus lub_phys3d_add_impulse_at(LubContext *ctx, LubBodyRef3d body,
                                    LubVec3 impulse, LubVec3 point, bool wake) {
  return push_vector(ctx, "phys3d.add_impulse_at", body, COMMAND_IMPULSE_AT,
                     impulse, point, wake);
}

LubStatus lub_phys3d_add_torque(LubContext *ctx, LubBodyRef3d body,
                                LubVec3 torque, bool wake) {
  return push_vector(ctx, "phys3d.add_torque", body, COMMAND_TORQUE, torque,
                     (LubVec3){0}, wake);
}

LubStatus lub_phys3d_add_angular_impulse(LubContext *ctx, LubBodyRef3d body,
                                         LubVec3 impulse, bool wake) {
  return push_vector(ctx, "phys3d.add_angular_impulse", body,
                     COMMAND_ANGULAR_IMPULSE, impulse, (LubVec3){0}, wake);
}

LubStatus lub_phys3d_set_velocity(LubContext *ctx, LubBodyRef3d body,
                                  LubVec3 velocity, LubVec3 angular_velocity,
                                  bool wake) {
  return push_vector(ctx, "phys3d.set_velocity", body, COMMAND_VELOCITY,
                     velocity, angular_velocity, wake);
}

LubStatus lub_phys3d_teleport(LubContext *ctx, LubBodyRef3d body,
                              LubVec3 position, LubQuat rotation, bool wake) {
  return push_command(ctx, "phys3d.teleport", body, COMMAND_TELEPORT, position,
                      (LubVec3){0}, rotation, 0.0f, wake);
}

LubStatus lub_phys3d_set_target(LubContext *ctx, LubBodyRef3d body,
                                LubVec3 position, LubQuat rotation,
                                float seconds, bool wake) {
  return push_command(ctx, "phys3d.set_target", body, COMMAND_TARGET, position,
                      (LubVec3){0}, rotation, seconds, wake);
}
