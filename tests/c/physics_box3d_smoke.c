// C smoke test for phys3d: builds a minimal App and drives the C API
// (include/lub/lub_api.h) directly. The numbers that it expects follow from the
// mechanics of the scenes.
#include "api_internal.h"
#include "physics_box3d.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

#define PI 3.14159265f
#define DT (1.0f / 60.0f)

static App g_app, g_other;
static LubContext *ctx;
static int g_failures;
static const char *g_test;

static void report(int line, const char *what) {
  fprintf(stderr, "FAIL %s, line %d: %s\n", g_test, line, what);
  g_failures++;
}

static void check_near(int line, const char *what, float got, float want,
                       float by) {
  if (fabsf(got - want) <= by)
    return;
  char text[256];
  snprintf(text, sizeof(text), "%s is %g, not %g (by %g)", what, (double)got,
           (double)want, (double)by);
  report(line, text);
}

static void check_ok(int line, const char *what, LubStatus status) {
  if (status == LUB_OK)
    return;
  char text[1024];
  snprintf(text, sizeof(text), "%s gives %d: %s", what, (int)status,
           lub_last_error(ctx));
  report(line, text);
}

// The call is refused, and the message has the word.
static void check_fails(int line, const char *what, LubStatus status,
                        const char *word) {
  if (status == LUB_ERROR && strstr(lub_last_error(ctx), word))
    return;
  char text[1024];
  snprintf(text, sizeof(text), "%s gives %d without '%s': %s", what,
           (int)status, word, lub_last_error(ctx));
  report(line, text);
}

#define CHECK(cond) ((cond) ? (void)0 : report(__LINE__, #cond))
#define NEAR(got, want, by) check_near(__LINE__, #got, got, want, by)
#define NEAR3(got, wx, wy, wz, by)                                             \
  (NEAR((got).x, wx, by), NEAR((got).y, wy, by), NEAR((got).z, wz, by))
#define OK(call) check_ok(__LINE__, #call, call)
#define FAILS(call, word) check_fails(__LINE__, #call, call, word)

static LubStr S(const char *s) { return lub_str_c(s); }
static LubVec3 v3(float x, float y, float z) { return (LubVec3){x, y, z}; }

static LubQuat turn(LubVec3 axis, float angle) {
  float s = sinf(0.5f * angle);
  return (LubQuat){axis.x * s, axis.y * s, axis.z * s, cosf(0.5f * angle)};
}

static LubVec3 rotate(LubQuat q, LubVec3 v) {
  LubVec3 t = {2 * (q.y * v.z - q.z * v.y), 2 * (q.z * v.x - q.x * v.z),
               2 * (q.x * v.y - q.y * v.x)};
  return v3(v.x + q.w * t.x + q.y * t.z - q.z * t.y,
            v.y + q.w * t.y + q.z * t.x - q.x * t.z,
            v.z + q.w * t.z + q.x * t.y - q.y * t.x);
}

// ---------------------------------------------- the defaults of Lub.ref.cs

static const LubQuat no_turn = {0, 0, 0, 1};
static const LubCollisionFilter everything = {1, -1, 0};

static LubWorldOptions3d world_options(LubVec3 gravity) {
  return (LubWorldOptions3d){.gravity = gravity,
                             .fixed_dt = DT,
                             .substeps = 4,
                             .max_steps = 4,
                             .sleep = true,
                             .continuous = true,
                             .hit_event_threshold = 1};
}

static LubBodyOptions3d body_options(LubPhys3dBodyType type, LubVec3 position) {
  return (LubBodyOptions3d){.type = type,
                            .position = position,
                            .rotation = no_turn,
                            .awake = true,
                            .enabled = true,
                            .sleep = true,
                            .sleep_threshold = 0.05f,
                            .gravity_scale = 1};
}

#define STATIC LUB_PHYS3D_BODY_TYPE_STATIC
#define KINEMATIC LUB_PHYS3D_BODY_TYPE_KINEMATIC
#define DYNAMIC LUB_PHYS3D_BODY_TYPE_DYNAMIC

static LubShapeOptions shape_options(void) {
  return (LubShapeOptions){
      .density = 1, .friction = 0.6f, .filter = everything};
}

static LubShape3d box(float hx, float hy, float hz) {
  return (LubShape3d){
      .which = LUB_SHAPE3D_BOX_SHAPE3D,
      .of.box_shape3d = {.half_size = {hx, hy, hz}, .rotation = no_turn}};
}

static LubShape3d sphere(float radius) {
  return (LubShape3d){.which = LUB_SHAPE3D_SPHERE_SHAPE3D,
                      .of.sphere_shape3d = {.radius = radius}};
}

static LubSolidShape3d solid_sphere(LubVec3 center, float radius) {
  return (LubSolidShape3d){.which = LUB_SOLID_SHAPE3D_SPHERE_SHAPE3D,
                           .of.sphere_shape3d = {radius, center}};
}

static LubSolidShape3d solid_box(LubVec3 center, LubVec3 half_size) {
  return (LubSolidShape3d){.which = LUB_SOLID_SHAPE3D_BOX_SHAPE3D,
                           .of.box_shape3d = {half_size, center, no_turn}};
}

// ------------------------------------------------------------ declarations

static LubWorldRef3d world(const char *key, LubWorldOptions3d o) {
  LubWorldRef3d w = {0};
  OK(lub_phys3d_world(ctx, S(key), &o, &w));
  return w;
}

// The declarations and Step give nothing back. The checks want the ref of what
// was declared, and the numbers of the step.
static LubStatus shape_and_find(LubContext *c, LubBodyRef3d body, LubStr key,
                                const LubShape3d *form,
                                const LubShapeOptions *options,
                                LubShapeRef3d *out) {
  LubStatus status = lub_phys3d_shape(c, body, key, form, options);
  return status == LUB_OK ? lub_phys3d_find_shape(c, body, key, out) : status;
}

static LubStatus joint_and_find(LubContext *c, LubWorldRef3d world, LubStr key,
                                const LubJointOptions3d *options,
                                LubJointRef3d *out) {
  LubStatus status = lub_phys3d_joint(c, world, key, options);
  return status == LUB_OK ? lub_phys3d_find_joint(c, world, key, out) : status;
}

static LubStatus step_and_info(
    LubContext *c, LubWorldRef3d world, float dt,
    bool (*filter)(void *, const LubShapeView3d *, const LubShapeView3d *),
    void *filter_user, bool (*pre_solve)(void *, const LubContact3d *),
    void *pre_solve_user,
    float (*friction)(void *, LubMaterialValue, LubMaterialValue),
    void *friction_user,
    float (*restitution)(void *, LubMaterialValue, LubMaterialValue),
    void *restitution_user, LubStepInfo *out) {
  LubStatus status = lub_phys3d_step(
      c, world, dt, filter, filter_user, pre_solve, pre_solve_user, friction,
      friction_user, restitution, restitution_user);
  return status == LUB_OK ? lub_phys3d_step_info(c, world, out) : status;
}

// A world with this gravity, new each time.
static LubWorldRef3d new_world(LubVec3 gravity) {
  static int version;
  LubWorldOptions3d o = world_options(gravity);
  o.version = ++version;
  return world("world", o);
}

static void begin(LubWorldRef3d w) { OK(lub_phys3d_begin(ctx, w, true)); }

static LubBodyRef3d body(LubWorldRef3d w, const char *key, LubBodyOptions3d o) {
  LubBodyRef3d b = {0};
  OK(lub_phys3d_body(ctx, w, S(key), &o, &b));
  return b;
}

static LubShapeRef3d shape(LubBodyRef3d b, const char *key, LubShape3d form,
                           LubShapeOptions o) {
  LubShapeRef3d s = {0};
  OK(shape_and_find(ctx, b, S(key), &form, &o, &s));
  return s;
}

static LubStepInfo step_dt(LubWorldRef3d w, float dt) {
  LubStepInfo info = {0};
  OK(step_and_info(ctx, w, dt, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL,
                   &info));
  return info;
}

static LubStepInfo step(LubWorldRef3d w) { return step_dt(w, DT); }

static LubBodyState3d state(LubBodyRef3d b) {
  LubBodyState3d s = {0};
  OK(lub_phys3d_body_state(ctx, b, &s));
  return s;
}

static LubMassData3d mass(LubBodyRef3d b) {
  LubMassData3d m = {0};
  OK(lub_phys3d_mass(ctx, b, &m));
  return m;
}

// A box of 1 x 1 x 1 m and 1 kg.
static LubBodyRef3d cube(LubWorldRef3d w, const char *key, LubBodyOptions3d o) {
  LubBodyRef3d b = body(w, key, o);
  shape(b, "box", box(0.5f, 0.5f, 0.5f), shape_options());
  return b;
}

// Its top is at y = 0.
static LubBodyRef3d floor_with(LubWorldRef3d w, LubShapeOptions o) {
  LubBodyRef3d b = body(w, "floor", body_options(STATIC, v3(0, -1, 0)));
  shape(b, "box", box(20, 1, 20), o);
  return b;
}

// ------------------------------------------------------------------- tests

static void test_fall_and_rest(void) {
  LubWorldRef3d w = new_world(v3(0, -10, 0));
  LubBodyState3d s = {0};
  for (int i = 0; i < 300; ++i) {
    begin(w);
    floor_with(w, shape_options());
    LubBodyRef3d b = cube(w, "cube", body_options(DYNAMIC, v3(0, 6, 0)));
    step(w);
    s = state(b);
    if (i == 59) {
      // 240 sub-steps of h = 1 / 240: v = -g n h, y = 6 - g h h n (n + 1) / 2.
      NEAR(s.velocity.y, -10, 1e-3f);
      NEAR(s.position.y, 6 - 5 * 241 / 240.0f, 1e-3f);
      CHECK(s.awake);
    }
  }
  NEAR3(s.position, 0, 0.5f, 0, 0.01f);
  NEAR3(s.velocity, 0, 0, 0, 0);
  CHECK(!s.awake);
}

static void test_remake(void) {
  LubWorldRef3d w = new_world(v3(0, -10, 0));
  LubBodyOptions3d o = body_options(DYNAMIC, v3(0, 10, 0));
  int32_t id = 0;
  float y = 0;
  for (int i = 0; i < 10; ++i) {
    begin(w);
    LubBodyRef3d b = cube(w, "cube", o);
    step(w);
    CHECK(id == 0 || id == b.id);
    id = b.id;
    y = state(b).position.y;
  }
  // Not made anew: it has fallen for 40 sub-steps.
  NEAR(y, 10 - 10 * 40 * 41 / 2.0f / 57600, 1e-4f);

  const float one_step = 10 * 4 * 5 / 2.0f / 57600;
  o.version = 1;
  begin(w);
  LubBodyRef3d b = cube(w, "cube", o);
  step(w);
  CHECK(b.id == id);
  NEAR(state(b).position.y, 10 - one_step, 1e-4f);

  o.position.x = 3;
  begin(w);
  b = cube(w, "cube", o);
  step(w);
  CHECK(b.id == id);
  NEAR3(state(b).position, 3, 10 - one_step, 0, 1e-4f);

  o.velocity = v3(0, 0, 6);
  o.rotation = turn(v3(0, 1, 0), PI / 2);
  begin(w);
  b = cube(w, "cube", o);
  NEAR3(state(b).velocity, 0, 0, 6, 0);
  NEAR3(rotate(state(b).rotation, v3(1, 0, 0)), 0, 0, -1, 1e-3f);
  step(w);

  // A rotation of another length is the same rotation.
  LubVec3 before = state(b).position;
  o.rotation = (LubQuat){0, o.rotation.y * 3, 0, o.rotation.w * 3};
  LubBodyOptions3d asleep = o;
  begin(w);
  b = cube(w, "cube", o);
  NEAR3(state(b).position, before.x, before.y, before.z, 0);

  asleep.awake = false;
  b = cube(w, "cube", asleep);
  step(w);
  CHECK(!state(b).awake);
  NEAR3(state(b).position, 3, 10, 0, 0);

  // The world: its Version takes all with it.
  LubWorldOptions3d wo = world_options(v3(0, 0, 0));
  LubWorldRef3d other = world("other", wo);
  begin(other);
  LubBodyRef3d old = cube(other, "cube", o);
  wo.version = 1;
  CHECK(world("other", wo).id == other.id);
  LubBodyState3d s;
  FAILS(lub_phys3d_body_state(ctx, old, &s), "body is gone");
}

static void test_apply_world_and_body(void) {
  LubWorldOptions3d wo = world_options(v3(0, -10, 0));
  wo.version = 1000;
  LubWorldRef3d w = world("apply", wo);
  LubBodyOptions3d o = body_options(DYNAMIC, v3(0, 100, 0));
  LubBodyRef3d b = {0};
#define FRAMES(n)                                                              \
  for (int i = 0; i < (n); ++i) {                                              \
    world("apply", wo);                                                        \
    begin(w);                                                                  \
    b = cube(w, "cube", o);                                                    \
    step(w);                                                                   \
  }
  FRAMES(6);
  NEAR(state(b).velocity.y, -1, 1e-4f);
  o.gravity_scale = 0;
  FRAMES(6);
  NEAR(state(b).velocity.y, -1, 1e-4f);
  o.gravity_scale = 2;
  FRAMES(6);
  NEAR(state(b).velocity.y, -3, 1e-4f);
  o.gravity_scale = 1;
  wo.gravity = v3(10, 0, 0);
  FRAMES(6);
  NEAR3(state(b).velocity, 1, -3, 0, 1e-4f);
  wo.gravity = v3(0, 0, 0);
  // v' = v / (1 + h c), 60 times.
  o.linear_damping = 4;
  FRAMES(15);
  NEAR(state(b).velocity.y, -3 * powf(1 + 4 / 240.0f, -60), 1e-3f);
  o.linear_damping = 0;
  o.enabled = false;
  LubVec3 at = state(b).position;
  FRAMES(6);
  NEAR3(state(b).position, at.x, at.y, at.z, 0);
  o.enabled = true;
  o.type = STATIC;
  FRAMES(6);
  NEAR3(state(b).position, at.x, at.y, at.z, 0);
  CHECK(mass(b).mass == 0);
  o.type = DYNAMIC;
  wo.gravity = v3(0, -10, 0);
  FRAMES(6);
  NEAR(mass(b).mass, 1, 1e-5f);
  NEAR(state(b).velocity.y, -1, 1e-4f);

  o.fixed_rotation = true;
  FRAMES(1);
  OK(lub_phys3d_add_torque(ctx, b, v3(1, 2, 3), true));
  FRAMES(1);
  NEAR3(state(b).angular_velocity, 0, 0, 0, 0);
  o.fixed_rotation = false;
  FRAMES(1);
  // A cube has the inertia m a a / 6 around every axis, so w = 6 t dt.
  OK(lub_phys3d_add_torque(ctx, b, v3(1, 2, 3), true));
  FRAMES(1);
  NEAR3(state(b).angular_velocity, 0.1f, 0.2f, 0.3f, 1e-3f);

  LubWorldInfo3d info;
  OK(lub_phys3d_world_info(ctx, w, &info));
  NEAR3(info.gravity, 0, -10, 0, 0);
  CHECK(info.substeps == 4 && info.max_steps == 4 && info.fixed_dt == DT);
  CHECK(info.awake_bodies == 1);
#undef FRAMES

  // A body that is asleep feels its new gravity.
  w = new_world(v3(0, -10, 0));
  o = body_options(DYNAMIC, v3(0, 0.5f, 0));
  for (int i = 0; i < 150; ++i) {
    if (i == 120) {
      CHECK(!state(b).awake);
      o.gravity_scale = -1;
    }
    begin(w);
    floor_with(w, shape_options());
    b = cube(w, "cube", o);
    step(w);
  }
  NEAR(state(b).velocity.y, 5, 1e-3f);
  // One that is made asleep stays so, whatever its gravity.
  o.version = 1;
  o.awake = false;
  begin(w);
  b = cube(w, "cube", o);
  step(w);
  CHECK(!state(b).awake);
}

static void test_apply_shape(void) {
  LubWorldRef3d w = new_world(v3(0, -10, 0));
  LubShapeOptions so = shape_options();
  LubBodyOptions3d o = body_options(DYNAMIC, v3(0, 0.5f, 0));
  o.velocity = v3(6, 0, 0);
  LubShapeRef3d s = {0};
  LubBodyRef3d b = {0};
#define FRAMES(n)                                                              \
  for (int i = 0; i < (n); ++i) {                                              \
    begin(w);                                                                  \
    floor_with(w, shape_options());                                            \
    b = body(w, "cube", o);                                                    \
    s = shape(b, "box", box(0.5f, 0.5f, 0.5f), so);                            \
    step(w);                                                                   \
  }
  so.friction = 0; // sqrt(0 * 0.6) is no friction
  FRAMES(30);
  int32_t id = s.id;
  NEAR(state(b).velocity.x, 6, 1e-3f);
  so.friction = 0.6f;
  FRAMES(30);
  NEAR(state(b).velocity.x, 6 - 0.6f * 10 * 0.5f, 0.1f);
  LubVec3 at = state(b).position;
  so.density = 3;
  so.tag = S("heavy");
  so.material_name = S("iron");
  so.material_id = 7;
  so.contact_events = so.hit_events = so.sensor_events = so.pre_solve = true;
  FRAMES(1);
  CHECK(s.id == id);
  NEAR(state(b).position.x, at.x + state(b).velocity.x * DT, 1e-2f);
  NEAR(mass(b).mass, 3, 1e-5f);

  LubShapeInfo3d info = {0};
  OK(lub_phys3d_shape_info(ctx, s, &info));
  CHECK(lub_str_eq(info.view.body, "cube"));
  CHECK(lub_str_eq(info.view.shape, "box"));
  CHECK(lub_str_eq(info.view.tag, "heavy"));
  CHECK(lub_str_eq(info.view.material_name, "iron"));
  CHECK(info.view.material_id == 7 && info.view.valid);
  CHECK(info.kind == LUB_PHYS3D_SHAPE_KIND_BOX && info.density == 3);
  CHECK(info.contact_events && info.hit_events && info.sensor_events);
  CHECK(info.pre_solve && !info.sensor);
  CHECK(info.filter.category == 1 && info.filter.mask == -1);
  NEAR(info.bounds.min.y, 0, 0.1f);
  NEAR(info.bounds.max.y, 1, 0.1f);

  // Another form keeps the ref, and the body goes on.
  at = state(b).position;
  begin(w);
  floor_with(w, shape_options());
  b = body(w, "cube", o);
  s = shape(b, "box", sphere(0.5f), so);
  CHECK(s.id == id);
  NEAR3(state(b).position, at.x, at.y, at.z, 0);
  NEAR(mass(b).mass, 3 * PI / 6, 1e-3f);
  OK(lub_phys3d_shape_info(ctx, s, &info));
  CHECK(info.kind == LUB_PHYS3D_SHAPE_KIND_SPHERE);

  // The filter makes the shape anew: without the floor in Mask, it falls.
  so.filter.mask = 2;
  FRAMES(30);
  CHECK(state(b).position.y < -0.5f);
#undef FRAMES
}

static LubMassData3d mass_of(LubWorldRef3d w, LubShape3d form,
                             LubPhys3dShapeKind kind) {
  begin(w);
  LubBodyRef3d b = body(w, "form", body_options(DYNAMIC, v3(1, 2, 3)));
  LubShapeRef3d s = shape(b, "form", form, shape_options());
  LubShapeInfo3d info = {0};
  OK(lub_phys3d_shape_info(ctx, s, &info));
  CHECK(info.kind == kind);
  step(w);
  return mass(b);
}

static void test_forms(void) {
  LubWorldRef3d w = new_world(v3(0, 0, 0));
  LubMassData3d m;

  LubShape3d ball = sphere(0.5f);
  ball.of.sphere_shape3d.center = v3(0, 2, 0);
  m = mass_of(w, ball, LUB_PHYS3D_SHAPE_KIND_SPHERE);
  NEAR(m.mass, PI / 6, 1e-4f);
  NEAR3(m.local_center, 0, 2, 0, 1e-5f);
  NEAR3(m.center, 1, 4, 3, 1e-5f);

  // 2 x 1 x 1, turned around y: long in z.
  LubShape3d turned = box(1, 0.5f, 0.5f);
  turned.of.box_shape3d.rotation = turn(v3(0, 1, 0), PI / 2);
  m = mass_of(w, turned, LUB_PHYS3D_SHAPE_KIND_BOX);
  NEAR(m.mass, 2, 1e-4f);
  NEAR(m.inertia.xx, 2 * (4 + 1) / 12.0f, 1e-3f);
  NEAR(m.inertia.yy, 2 * (4 + 1) / 12.0f, 1e-3f);
  NEAR(m.inertia.zz, 2 * (1 + 1) / 12.0f, 1e-3f);
  NEAR(m.inertia.xy, 0, 1e-3f);
  NEAR(m.inertia.xz, 0, 1e-3f);
  NEAR(m.inertia.yz, 0, 1e-3f);

  LubShape3d capsule = {.which = LUB_SHAPE3D_CAPSULE_SHAPE3D,
                        .of.capsule_shape3d = {{0, -1, 0}, {0, 1, 0}, 0.5f}};
  m = mass_of(w, capsule, LUB_PHYS3D_SHAPE_KIND_CAPSULE);
  NEAR(m.mass, PI * 0.25f * 2 + PI / 6, 1e-3f);

  // The base is a polygon of 8 sides.
  const float area = 8 * 0.5f * 0.25f * sinf(2 * PI / 8);
  LubShape3d cylinder = {.which = LUB_SHAPE3D_CYLINDER_SHAPE3D,
                         .of.cylinder_shape3d = {2, 0.5f, 3, 8}};
  m = mass_of(w, cylinder, LUB_PHYS3D_SHAPE_KIND_CYLINDER);
  NEAR(m.mass, 2 * area, 2e-3f);
  NEAR3(m.local_center, 0, 3, 0, 1e-3f);

  LubShape3d cone = {.which = LUB_SHAPE3D_CONE_SHAPE3D,
                     .of.cone_shape3d = {2, 0.5f, 0, 8}};
  m = mass_of(w, cone, LUB_PHYS3D_SHAPE_KIND_CONE);
  NEAR(m.mass, 2 * area / 3, 2e-3f);
  NEAR3(m.local_center, 0, 0.5f, 0, 2e-3f);
  cone.of.cone_shape3d.top_radius = 0.25f;
  m = mass_of(w, cone, LUB_PHYS3D_SHAPE_KIND_CONE);
  NEAR(m.mass, 2 * area * (1 + 0.5f + 0.25f) / 3, 2e-3f);

  static const LubVec3 corners[] = {
      {0, 0, 0}, {1, 0, 0}, {0, 1, 0}, {0, 0, 1}, {0.1f, 0.1f, 0.1f}};
  LubShape3d hull = {.which = LUB_SHAPE3D_HULL_SHAPE3D,
                     .of.hull_shape3d = {corners, 5, 128}};
  m = mass_of(w, hull, LUB_PHYS3D_SHAPE_KIND_HULL);
  NEAR(m.mass, 1 / 6.0f, 1e-4f);
  NEAR3(m.local_center, 0.25f, 0.25f, 0.25f, 1e-3f);

  // The list is read only for another Version.
  hull.of.hull_shape3d.points = NULL;
  m = mass_of(w, hull, LUB_PHYS3D_SHAPE_KIND_HULL);
  NEAR(m.mass, 1 / 6.0f, 1e-4f);
}

static LubRayHit3d hit_down(LubWorldRef3d w, float x, float z) {
  LubRayHit3d hit = {0};
  OK(lub_phys3d_raycast(ctx, w, v3(x, 10, z), v3(0, -20, 0), everything, &hit));
  return hit;
}

static void test_lists(void) {
  LubWorldRef3d w = new_world(v3(0, -10, 0));
  // Strips of 2 triangles along x, each a meter wide, so many that the numbers
  // of the triangles do not fit in a byte.
  enum { STRIPS = 200 };
#define STRIP_AT(i) ((i) * 7 % STRIPS)
  static LubVec3 positions[2 * (STRIPS + 1)];
  static int32_t indices[6 * STRIPS], materials_of[2 * STRIPS];
  for (int i = 0; i <= STRIPS; ++i) {
    positions[2 * i] = v3((float)i, 0, 0);
    positions[2 * i + 1] = v3((float)i, 0, 1);
  }
  // The list is not in the order of the places, which the library sorts by.
  for (int i = 0; i < STRIPS; ++i) {
    int32_t x = 2 * STRIP_AT(i);
    const int32_t strip[] = {x, x + 1, x + 2, x + 2, x + 1, x + 3};
    memcpy(&indices[6 * i], strip, sizeof(strip));
    materials_of[2 * i] = i % 2;
    materials_of[2 * i + 1] = i % 2;
  }
  static const LubSurfaceMaterial materials[] = {{0.6f, 0, 10}, {0.6f, 0, 11}};
  LubShape3d mesh = {.which = LUB_SHAPE3D_MESH_SHAPE3D,
                     .of.mesh_shape3d = {.positions = positions,
                                         .positions_count = 2 * (STRIPS + 1),
                                         .indices = indices,
                                         .indices_count = 6 * STRIPS,
                                         .scale = {1, 1, 1},
                                         .identify_edges = true,
                                         .materials = materials,
                                         .materials_count = 2,
                                         .material_indices = materials_of,
                                         .material_indices_count = 2 * STRIPS}};

  // 3 x 2 heights: a slope along x that begins at x = 1.
  static const float heights[] = {0, 0, 1, 0, 0, 1};
  LubShape3d field = {.which = LUB_SHAPE3D_HEIGHT_FIELD_SHAPE3D,
                      .of.height_field_shape3d = {.heights = heights,
                                                  .heights_count = 6,
                                                  .x_count = 3,
                                                  .z_count = 2,
                                                  .scale = {1, 2, 1}}};
  static LubCompoundPart3d parts[3];
  parts[0] = (LubCompoundPart3d){solid_sphere(v3(0, 0, 0), 0.5f), {0, 0, 20}};
  parts[1] = (LubCompoundPart3d){solid_box(v3(2, 0, 0), v3(0.5f, 1, 0.5f)),
                                 {0, 0, 21}};
  parts[2].form.which = LUB_SOLID_SHAPE3D_CAPSULE_SHAPE3D;
  parts[2].form.of.capsule_shape3d =
      (LubCapsuleShape3d){{4, 0, 0}, {4, 2, 0}, 0.5f};
  parts[2].material = (LubSurfaceMaterial){0, 0, 22};
  LubShape3d compound = {.which = LUB_SHAPE3D_COMPOUND_SHAPE3D,
                         .of.compound_shape3d = {parts, 3}};

  LubShapeRef3d mesh_ref = {0};
  LubBodyRef3d ball = {0};
  for (int frame = 0; frame < 120; ++frame) {
    LubShapeOptions so = shape_options();
    begin(w);
    mesh_ref = shape(body(w, "mesh", body_options(STATIC, v3(0, 0, 0))), "mesh",
                     mesh, so);
    shape(body(w, "field", body_options(STATIC, v3(0, 0, 10))), "field", field,
          so);
    shape(body(w, "compound", body_options(STATIC, v3(0, 0, 20))), "compound",
          compound, so);
    ball = body(w, "ball", body_options(DYNAMIC, v3(150.5f, 2, 0.5f)));
    shape(ball, "ball", sphere(0.5f), so);
    step(w);
    // Nothing changes, so the lists are not read again.
    mesh.of.mesh_shape3d.positions = NULL;
    mesh.of.mesh_shape3d.indices = NULL;
    mesh.of.mesh_shape3d.materials = NULL;
    mesh.of.mesh_shape3d.material_indices = NULL;
    field.of.height_field_shape3d.heights = NULL;
    compound.of.compound_shape3d.parts = NULL;
  }
  NEAR3(state(ball).position, 150.5f, 0.5f, 0.5f, 0.02f);

  // The numbers are those of the lists of the game.
  for (int i = 0; i < STRIPS; ++i) {
    float x = (float)STRIP_AT(i);
    if (STRIP_AT(i) == 150) // under the ball
      continue;
    LubRayHit3d hit = hit_down(w, x + 0.2f, 0.2f);
    if (hit.triangle != 2 * i || hit.material_id != 10 + i % 2) {
      CHECK(hit.triangle == 2 * i && hit.material_id == 10 + i % 2);
      break;
    }
    hit = hit_down(w, x + 0.8f, 0.9f);
    CHECK(hit.triangle == 2 * i + 1);
  }
  LubRayHit3d hit = {0};
  float x3 = (float)STRIP_AT(3);
  OK(lub_phys3d_shape_raycast(ctx, mesh_ref, v3(x3 + 0.2f, 1, 0.2f),
                              v3(0, -2, 0), &hit));
  CHECK(hit.triangle == 6 && hit.material_id == 11);
  NEAR(hit.fraction, 0.5f, 1e-5f);
#undef STRIP_AT

  hit = hit_down(w, 1.5f, 10.5f);
  CHECK(lub_str_eq(hit.shape.body, "field"));
  NEAR(hit.point.y, 1, 1e-3f); // half way up a slope of 2
  CHECK(hit.triangle / 2 == 1);
  CHECK(hit_down(w, 0.5f, 10.5f).triangle / 2 == 0);

  static const float tops[] = {0.5f, 1, 2.5f};
  for (int i = 0; i < 3; ++i) {
    hit = hit_down(w, 2 * (float)i, 20);
    CHECK(lub_str_eq(hit.shape.body, "compound"));
    CHECK(hit.child == i && hit.material_id == 20 + i && hit.triangle == 0);
    NEAR(hit.point.y, tops[i], 1e-3f);
  }

  // What only a static body can have.
  begin(w);
  LubBodyRef3d b = body(w, "ball", body_options(DYNAMIC, v3(0, 0, 0)));
  LubShapeRef3d s;
  LubShapeOptions so = shape_options();
  FAILS(shape_and_find(ctx, b, S("c"), &compound, &so, &s), "static");
  FAILS(shape_and_find(ctx, b, S("f"), &field, &so, &s), "static");
  b = body(w, "compound", body_options(DYNAMIC, v3(0, 0, 20)));
  FAILS(shape_and_find(ctx, b, S("compound"), &compound, &so, &s), "static");
  shape(b, "ball", sphere(1), so);
  step(w);
  NEAR(state(b).velocity.y, -10 * DT, 1e-4f);
}

// ------------------------------------------------------------------ joints

// Body A stands still at the origin, B is a cube of 1 kg.
typedef struct Rig {
  LubWorldRef3d world;
  LubBodyOptions3d a, b;
  LubJointOptions3d joint;
  LubBodyRef3d body_b;
  LubJointRef3d ref;
  LubBodyState3d state; // of B
  LubJointInfo3d info;
  int32_t events;
} Rig;

static Rig rig(LubVec3 gravity, LubVec3 at, LubJointKind3d kind) {
  Rig r = {
      .world = new_world(gravity),
      .a = body_options(STATIC, v3(0, 0, 0)),
      .b = body_options(DYNAMIC, at),
      .joint = {.anchor_a = at,
                .rest_rotation = no_turn,
                .constraint = {60, 2},
                .force_threshold = 3.4e38f,
                .torque_threshold = 3.4e38f,
                .kind = kind},
  };
  return r;
}

static void run(Rig *r, int frames) {
  for (int i = 0; i < frames; ++i) {
    begin(r->world);
    r->joint.body_a = body(r->world, "a", r->a);
    r->body_b = r->joint.body_b = cube(r->world, "b", r->b);
    OK(joint_and_find(ctx, r->world, S("j"), &r->joint, &r->ref));
    r->events = step(r->world).joint_events;
  }
  r->state = state(r->body_b);
  OK(lub_phys3d_joint_info(ctx, r->ref, &r->info));
  CHECK(lub_str_eq(r->info.view.joint, "j"));
  CHECK(lub_str_eq(r->info.view.a, "a") && lub_str_eq(r->info.view.b, "b"));
  CHECK((int)r->info.view.type == (int)r->joint.kind.which + 1);
}

// How far a mass sinks in a spring of 1 Hz, with g = 10: g / (2 pi f)^2.
#define SAG (10 / (4 * PI * PI))

static void test_distance_joint(void) {
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_DISTANCE_JOINT3D,
                         .of.distance_joint3d.length = 2};
  LubDistanceJoint3d *k;
  Rig r = rig(v3(0, -10, 0), v3(0, -2, 0), kind);
  r.joint.anchor_a = v3(0, 0, 0);
  run(&r, 60);
  NEAR3(r.state.position, 0, -2, 0, 0.01f);
  CHECK(r.info.has_length && r.info.has_motor_force && !r.info.has_angle);
  NEAR(r.info.length, 2, 0.01f);
  NEAR3(r.info.force, 0, 10, 0, 0.1f); // it carries 1 kg

  k = &r.joint.kind.of.distance_joint3d;
  k->has_spring = true;
  k->spring = (LubJointSpring){1, 1};
  run(&r, 600);
  NEAR(r.info.length, 2 + SAG, 0.01f);
  k->spring.hertz = 2;
  run(&r, 600);
  NEAR(r.info.length, 2 + SAG / 4, 0.01f);
  k->length = 3;
  run(&r, 600);
  NEAR(r.info.length, 3 + SAG / 4, 0.01f);
  k->has_spring = false; // a rod again
  run(&r, 300);
  NEAR(r.info.length, 3, 0.01f);

  // A limit alone: a rope.
  k->has_limit = true;
  k->limit = (LubJointLimit){1, 4};
  run(&r, 10);
  CHECK(r.info.length > 3.05f && r.info.length < 3.5f);
  run(&r, 300);
  NEAR(r.info.length, 4, 0.01f);
  NEAR(r.info.linear_separation, 0, 0.01f);
  k->limit.upper = 5;
  run(&r, 300);
  NEAR(r.info.length, 5, 0.01f);

  // A motor alone, that pulls it up.
  k->has_limit = false;
  k->has_motor = true;
  k->motor = (LubJointMotor){-1, 100};
  run(&r, 1);
  float before = r.info.length;
  run(&r, 60);
  NEAR(r.info.length, before - 1, 0.02f);
  NEAR(fabsf(r.info.motor_force), 10, 0.1f);
}

static void test_filter_joint(void) {
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_FILTER_JOINT3D};
  Rig r = rig(v3(0, -10, 0), v3(0, 2, 0), kind);
  // A gets a shape in the way of B.
  for (int i = 0; i < 120; ++i) {
    begin(r.world);
    r.joint.body_a = cube(r.world, "a", r.a);
    r.joint.body_b = cube(r.world, "b", r.b);
    LubBodyRef3d free_one =
        cube(r.world, "c", body_options(DYNAMIC, v3(0, 5, 0)));
    (void)free_one;
    OK(joint_and_find(ctx, r.world, S("j"), &r.joint, &r.ref));
    step(r.world);
    if (i == 119) {
      CHECK(state(r.joint.body_b).position.y < -5);
      NEAR(state(free_one).position.y, 1, 0.02f);
    }
  }
  LubJointInfo3d info;
  OK(lub_phys3d_joint_info(ctx, r.ref, &info));
  CHECK(!info.has_angle && !info.has_translation && !info.has_speed &&
        !info.has_length && !info.has_motor_force && !info.has_motor_torque &&
        !info.has_motor_torque_vector);
}

static void test_motor_joint(void) {
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_MOTOR_JOINT3D};
  LubMotorJoint3d *k;
  Rig r = rig(v3(0, 0, 0), v3(1, 0, 0), kind);
  k = &r.joint.kind.of.motor_joint3d;
  k->velocity = v3(0, 2, 0);
  k->angular_velocity = v3(0, 0, 1);
  run(&r, 30);
  NEAR3(r.state.velocity, 0, 0, 0, 0); // its limits are 0
  k->max_force = 1000;
  k->max_torque = 1000;
  run(&r, 1); // the change wakes the body
  run(&r, 60);
  NEAR3(r.state.velocity, 0, 2, 0, 1e-2f);
  NEAR3(r.state.angular_velocity, 0, 0, 1, 1e-2f);
  // The springs bring it back.
  k->velocity = k->angular_velocity = v3(0, 0, 0);
  k->max_force = k->max_torque = 0;
  k->linear_spring = k->angular_spring = (LubJointSpring){2, 1};
  k->max_spring_force = k->max_spring_torque = 1000;
  run(&r, 300);
  NEAR3(r.state.position, 1, 0, 0, 0.01f);
  NEAR3(rotate(r.state.rotation, v3(1, 0, 0)), 1, 0, 0, 0.01f);
}

static void test_parallel_joint(void) {
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_PARALLEL_JOINT3D,
                         .of.parallel_joint3d = {{0, 1, 0}, {2, 1}, 3.4e38f}};
  Rig r = rig(v3(0, 0, 0), v3(0, 3, 0), kind);
  r.b.rotation = turn(v3(0, 0, 1), 0.5f);
  r.b.angular_velocity = v3(0, 1, 0);
  run(&r, 1);
  NEAR(r.info.angular_separation, 0.5f, 0.05f);
  run(&r, 300);
  NEAR3(rotate(r.state.rotation, v3(0, 1, 0)), 0, 1, 0, 1e-3f);
  NEAR(r.info.angular_separation, 0, 0.02f);
  CHECK(r.state.angular_velocity.y > 0.5f);
}

static void test_prismatic_joint(void) {
  // A slider along y, which is no axis of the library.
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_PRISMATIC_JOINT3D,
                         .of.prismatic_joint3d.axis = {0, 2, 0}};
  LubPrismaticJoint3d *k;
  Rig r = rig(v3(3, -10, 3), v3(0, 5, 0), kind);
  k = &r.joint.kind.of.prismatic_joint3d;
  run(&r, 30);
  NEAR(r.state.velocity.y, -5, 0.05f);
  NEAR(r.state.position.x, 0, 0.01f);
  NEAR(r.state.position.z, 0, 0.01f);
  CHECK(r.info.has_translation && r.info.has_speed && r.info.has_motor_force);
  CHECK(!r.info.has_motor_torque);
  NEAR(r.info.translation, r.state.position.y - 5, 1e-3f);
  NEAR(r.info.speed, -5, 0.05f);
  NEAR(r.info.linear_separation, 0, 0.01f);
  NEAR(r.info.angular_separation, 0, 0.01f);

  k->has_limit = true;
  k->limit = (LubJointLimit){-3, 1};
  run(&r, 120);
  NEAR(r.info.translation, -3, 0.01f);
  CHECK(!r.state.awake);
  k->has_motor = true; // wakes the body
  k->motor = (LubJointMotor){2, 100};
  run(&r, 30);
  NEAR(r.info.speed, 2, 0.01f);
  NEAR(r.info.translation, -2, 0.05f);
  NEAR(r.info.motor_force, 10, 0.1f);
  run(&r, 150);
  NEAR(r.info.translation, 1, 0.01f);
  k->has_motor = k->has_limit = false;
  k->has_spring = true;
  k->spring = (LubJointSpring){1, 1};
  k->target = 2;
  run(&r, 600);
  NEAR(r.info.translation, 2 - SAG, 0.01f);
}

static void test_revolute_joint(void) {
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_REVOLUTE_JOINT3D,
                         .of.revolute_joint3d.axis = {0, 1, 0}};
  LubRevoluteJoint3d *k;
  Rig r = rig(v3(0, 0, 0), v3(0, 0, 0), kind);
  // Of a body that lies like this from the start, the angle is 0.
  r.b.rotation = r.joint.rest_rotation = turn(v3(0, 0, 1), PI / 2);
  k = &r.joint.kind.of.revolute_joint3d;
  k->has_motor = true;
  k->motor = (LubJointMotor){2, 1000};
  run(&r, 1);
  NEAR(r.info.angle, 2 * DT, 5e-3f);
  run(&r, 29);
  CHECK(r.info.has_angle && r.info.has_speed && r.info.has_motor_torque);
  CHECK(!r.info.has_motor_force);
  NEAR(r.info.angle, 1, 0.01f);
  NEAR(r.info.speed, 2, 0.01f);
  NEAR3(r.state.angular_velocity, 0, 2, 0, 0.01f);
  // It turns from z to x.
  NEAR3(rotate(r.state.rotation, v3(0, 0, 1)), sinf(1), 0, cosf(1), 0.01f);
  NEAR(r.info.linear_separation, 0, 0.01f);
  NEAR(r.info.angular_separation, 0, 0.01f);

  k->has_limit = true;
  k->limit = (LubJointLimit){-1, 1.5f};
  k->motor.max_strength = 1;
  run(&r, 120);
  NEAR(r.info.angle, 1.5f, 0.02f);
  k->has_motor = false;
  k->has_spring = true;
  k->spring = (LubJointSpring){2, 1};
  k->target_angle = -0.5f;
  run(&r, 300);
  NEAR(r.info.angle, -0.5f, 0.01f);
  k->target_angle = -2; // the limit is in the way
  run(&r, 300);
  NEAR(r.info.angle, -1, 0.02f);
  k->has_limit = false;
  run(&r, 300);
  NEAR(r.info.angle, -2, 0.01f);
}

static void test_spherical_joint(void) {
  LubJointKind3d kind = {
      .which = LUB_JOINT_KIND3D_SPHERICAL_JOINT3D,
      .of.spherical_joint3d = {.axis = {0, 1, 0}, .target_rotation = no_turn}};
  LubSphericalJoint3d *k;
  Rig r = rig(v3(0, 0, 0), v3(0, 0, 0), kind);
  k = &r.joint.kind.of.spherical_joint3d;
  k->motor_velocity = v3(0, 1, 0);
  run(&r, 30);
  NEAR3(r.state.angular_velocity, 0, 0, 0, 0); // there is no motor yet
  k->motor_max_torque = 100;
  run(&r, 60);
  CHECK(r.info.has_motor_torque_vector && !r.info.has_angle);
  NEAR3(r.state.angular_velocity, 0, 1, 0, 0.01f);
  k->has_twist_limit = true;
  k->twist_limit = (LubJointLimit){-0.5f, 0.5f};
  run(&r, 240);
  NEAR3(rotate(r.state.rotation, v3(1, 0, 0)), cosf(0.5f), 0, -sinf(0.5f),
        0.02f);
  NEAR(r.info.angular_separation, 0, 0.02f);
  k->motor_max_torque = 0;
  k->has_spring = true;
  k->spring = (LubJointSpring){2, 1};
  k->target_rotation = turn(v3(0, 0, 1), 1);
  run(&r, 300);
  NEAR3(rotate(r.state.rotation, v3(0, 1, 0)), -sinf(1), cosf(1), 0, 0.02f);
  k->has_cone_limit = true;
  k->cone_limit = 0.4f;
  run(&r, 300);
  NEAR(rotate(r.state.rotation, v3(0, 1, 0)).y, cosf(0.4f), 0.02f);

  // A pendulum: it keeps its distance.
  r = rig(v3(0, -10, 0), v3(2, 0, 0), kind);
  r.joint.anchor_a = v3(0, 0, 0);
  r.joint.anchor_b = v3(-2, 0, 0);
  run(&r, 45);
  LubVec3 p = r.state.position;
  NEAR(sqrtf(p.x * p.x + p.y * p.y + p.z * p.z), 2, 0.01f);
  CHECK(p.y < -1);
}

static void test_weld_joint(void) {
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_WELD_JOINT3D};
  LubWeldJoint3d *k;
  Rig r = rig(v3(0, -10, 0), v3(2, 0, 0), kind);
  r.joint.anchor_b = v3(-1, 0, 0);
  r.joint.anchor_a = v3(1, 0, 0);
  run(&r, 120);
  NEAR3(r.state.position, 2, 0, 0, 0.01f);
  NEAR3(r.info.force, 0, 10, 0, 0.1f);
  NEAR3(r.info.torque, 0, 0, 10, 0.1f); // on an arm of 1 m
  NEAR(r.info.linear_separation, 0, 0.01f);
  NEAR(r.info.angular_separation, 0, 0.01f);
  CHECK(r.events == 0);
  r.joint.force_threshold = 9;
  run(&r, 1);
  CHECK(r.events == 1);
  const LubJointView3d *joints;
  int32_t count;
  OK(lub_phys3d_joint_events(ctx, r.world, &joints, &count));
  CHECK(count == 1 && lub_str_eq(joints[0].joint, "j"));
  CHECK(joints[0].type == LUB_PHYS3D_JOINT_TYPE_WELD);
  CHECK(lub_str_eq(joints[0].a, "a") && lub_str_eq(joints[0].b, "b"));
  r.joint.force_threshold = 11;
  run(&r, 1);
  CHECK(r.events == 0);
  r.joint.torque_threshold = 9;
  run(&r, 1);
  CHECK(r.events == 1);

  k = &r.joint.kind.of.weld_joint3d;
  r.joint.anchor_a = v3(2, 0, 0);
  r.joint.anchor_b = v3(0, 0, 0);
  k->has_linear_spring = true;
  k->linear_spring = (LubJointSpring){2, 1};
  run(&r, 300);
  NEAR(r.state.position.y, -SAG / 4, 0.02f);
  r.joint.anchor_a = v3(1, 0, 0);
  r.joint.anchor_b = v3(-1, 0, 0);
  k->has_linear_spring = false;
  k->has_angular_spring = true;
  k->angular_spring = (LubJointSpring){1, 1};
  run(&r, 300);
  CHECK(rotate(r.state.rotation, v3(1, 0, 0)).y < -0.1f);
}

static void test_wheel_joint(void) {
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_WHEEL_JOINT3D,
                         .of.wheel_joint3d = {.axis = {0, 1, 0},
                                              .spin_axis = {0, 0, 1},
                                              .has_spring = true,
                                              .spring = {1, 1}}};
  LubWheelJoint3d *k;
  Rig r = rig(v3(0, -10, 0), v3(0, 3, 0), kind);
  k = &r.joint.kind.of.wheel_joint3d;
  run(&r, 600);
  NEAR3(r.state.position, 0, 3 - SAG, 0, 0.01f);
  CHECK(r.info.has_speed && r.info.has_motor_torque && !r.info.has_translation);
  k->has_limit = true;
  k->limit = (LubJointLimit){-0.1f, 0.1f};
  k->has_motor = true;
  k->motor = (LubJointMotor){3, 100};
  run(&r, 300);
  NEAR3(r.state.position, 0, 2.9f, 0, 0.01f);
  NEAR(r.info.speed, 3, 0.01f);
  NEAR3(r.state.angular_velocity, 0, 0, 3, 0.02f);
  NEAR(r.info.linear_separation, 0, 0.01f);
  NEAR(r.info.angular_separation, 0, 0.01f);
  // Steering turns the axle around y.
  k->has_steering = true;
  k->steering = (LubWheelSteering){0.5f, {5, 1}, 1000};
  run(&r, 300);
  LubVec3 axle = rotate(r.state.rotation, v3(0, 0, 1));
  NEAR3(axle, sinf(0.5f), 0, cosf(0.5f), 0.03f);
  NEAR(r.info.angular_separation, 0, 0.03f);
  k->has_steering_limit = true;
  k->steering_limit = (LubJointLimit){-0.2f, 0.2f};
  run(&r, 300);
  axle = rotate(r.state.rotation, v3(0, 0, 1));
  NEAR(axle.x, sinf(0.2f), 0.03f);
  k->has_steering = k->has_steering_limit = false;
  run(&r, 300);
  axle = rotate(r.state.rotation, v3(0, 0, 1));
  NEAR(axle.x, 0, 0.03f);
}

static void test_motion_lock_joint(void) {
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_MOTION_LOCK_JOINT3D,
                         .of.motion_lock_joint3d.rotation = no_turn};
  LubMotionLockJoint3d *k;
  Rig r = rig(v3(2, -10, 3), v3(0, 2, 0), kind);
  k = &r.joint.kind.of.motion_lock_joint3d;
  k->linear_y = true;
  run(&r, 60);
  NEAR3(r.state.velocity, 2, 0, 3, 0.05f);
  NEAR(r.state.position.y, 2, 0.01f);
  k->linear_y = false;
  run(&r, 60);
  NEAR3(r.state.velocity, 4, -10, 6, 0.1f);

  // The same with the lock along the x of a frame that is turned to y.
  k->rotation = turn(v3(0, 0, 1), PI / 2);
  k->linear_x = true;
  r.b.version = 1;
  run(&r, 60);
  NEAR3(r.state.velocity, 2, 0, 3, 0.05f);

  // The z axis keeps its direction, the turn around it is free.
  *k = (LubMotionLockJoint3d){.rotation = turn(v3(1, 0, 0), -PI / 2),
                              .angular_xy = true};
  r.b.angular_velocity = v3(1, 2, 1);
  run(&r, 60);
  NEAR3(rotate(r.state.rotation, v3(0, 1, 0)), 0, 1, 0, 0.02f);
  CHECK(r.state.angular_velocity.y > 1);

  // All three hold a point.
  *k = (LubMotionLockJoint3d){.rotation = no_turn,
                              .linear_x = true,
                              .linear_y = true,
                              .linear_z = true};
  run(&r, 60);
  NEAR3(r.state.position, 0, 2, 0, 0.02f);
  NEAR(r.info.linear_separation, 0, 0.02f);
}

static void test_joint_remake(void) {
  LubJointKind3d kind = {.which = LUB_JOINT_KIND3D_WELD_JOINT3D};
  Rig r = rig(v3(0, 0, 0), v3(2, 0, 0), kind);
  run(&r, 1);
  int32_t id = r.ref.id;
  r.joint.anchor_a = v3(2, 1, 0);
  run(&r, 120);
  CHECK(r.ref.id == id);
  NEAR3(r.state.position, 2, 1, 0, 0.01f);
  r.joint.rest_rotation = turn(v3(0, 0, 1), PI / 2);
  run(&r, 120);
  NEAR3(rotate(r.state.rotation, v3(1, 0, 0)), 0, 1, 0, 0.01f);
  r.joint.kind = (LubJointKind3d){.which = LUB_JOINT_KIND3D_FILTER_JOINT3D};
  run(&r, 1);
  CHECK(r.ref.id == id);

  // It goes with its body.
  r.b.version = 1;
  begin(r.world);
  body(r.world, "a", r.a);
  LubBodyRef3d b = cube(r.world, "b", r.b);
  LubJointInfo3d info;
  FAILS(lub_phys3d_joint_info(ctx, r.ref, &info), "joint is gone");
  LubJointRef3d found;
  CHECK(lub_phys3d_find_joint(ctx, r.world, S("j"), &found) == LUB_NONE);
  const LubJointView3d *joints;
  int32_t count = -1;
  OK(lub_phys3d_body_joints(ctx, b, &joints, &count));
  CHECK(count == 0);
  OK(joint_and_find(ctx, r.world, S("j"), &r.joint, &r.ref));
  OK(lub_phys3d_find_joint(ctx, r.world, S("j"), &found));
  CHECK(found.id == r.ref.id);
  OK(lub_phys3d_body_joints(ctx, b, &joints, &count));
  CHECK(count == 1 && lub_str_eq(joints[0].a, "a"));
}

// ----------------------------------------------------------- refs and prune

static void test_refs_and_prune(void) {
  LubWorldRef3d w = new_world(v3(0, 0, 0));
  begin(w);
  LubBodyRef3d a = cube(w, "a", body_options(DYNAMIC, v3(0, 0, 0)));
  LubBodyRef3d b = cube(w, "b", body_options(DYNAMIC, v3(5, 0, 0)));
  LubShapeRef3d second = shape(a, "second", sphere(1), shape_options());
  LubJointOptions3d jo = {.body_a = a,
                          .body_b = b,
                          .rest_rotation = no_turn,
                          .constraint = {60, 2},
                          .kind.which = LUB_JOINT_KIND3D_FILTER_JOINT3D};
  LubJointRef3d j;
  OK(joint_and_find(ctx, w, S("j"), &jo, &j));
  LubBodyRef3d found_body = {0};
  LubShapeRef3d found_shape = {0};
  LubJointRef3d found_joint = {0};
  OK(lub_phys3d_find_body(ctx, w, S("b"), &found_body));
  OK(lub_phys3d_find_shape(ctx, a, S("second"), &found_shape));
  OK(lub_phys3d_find_joint(ctx, w, S("j"), &found_joint));
  CHECK(found_body.id == b.id && found_shape.id == second.id &&
        found_joint.id == j.id);
  CHECK(lub_phys3d_find_body(ctx, w, S("c"), &found_body) == LUB_NONE);
  CHECK(lub_phys3d_find_shape(ctx, a, S("c"), &found_shape) == LUB_NONE);
  CHECK(lub_phys3d_find_joint(ctx, w, S("c"), &found_joint) == LUB_NONE);
  CHECK(found_body.id == b.id); // nothing was written
  step(w);

  LubPhysicsCounters n = {0};
  OK(lub_phys3d_counters(ctx, w, &n));
  CHECK(n.bodies == 2 && n.shapes == 3 && n.joints == 1);

  // prune = false keeps what is not declared. It takes what is new as if it
  // was.
  OK(lub_phys3d_begin(ctx, w, false));
  shape(b, "new", sphere(1), shape_options());
  LubJointRef3d another;
  OK(joint_and_find(ctx, w, S("new"), &jo, &another));
  step(w);
  OK(lub_phys3d_counters(ctx, w, &n));
  CHECK(n.bodies == 2 && n.shapes == 4 && n.joints == 2);
  // So does a Step without Begin.
  step(w);
  OK(lub_phys3d_counters(ctx, w, &n));
  CHECK(n.bodies == 2 && n.shapes == 4 && n.joints == 2);

  // What is not declared stays until Step.
  begin(w);
  cube(w, "a", body_options(DYNAMIC, v3(0, 0, 0)));
  state(b);
  step(w);
  OK(lub_phys3d_counters(ctx, w, &n));
  CHECK(n.bodies == 1 && n.shapes == 1 && n.joints == 0);

  LubBodyState3d s;
  LubShapeInfo3d si;
  LubJointInfo3d ji;
  LubBodyOptions3d bo = body_options(DYNAMIC, v3(0, 0, 0));
  LubShapeOptions so = shape_options();
  LubShape3d form = sphere(1);
  LubVec3 v;
  LubMassData3d m;
  FAILS(lub_phys3d_body_state(ctx, b, &s), "phys3d.body_state: the body");
  FAILS(lub_phys3d_mass(ctx, b, &m), "phys3d.mass: the body");
  FAILS(lub_phys3d_world_point(ctx, b, v3(0, 0, 0), &v), "the body is gone");
  FAILS(shape_and_find(ctx, b, S("x"), &form, &so, &second), "the body");
  FAILS(lub_phys3d_add_force(ctx, b, v3(1, 0, 0), true), "the body is gone");
  FAILS(lub_phys3d_shape_info(ctx, found_shape, &si), "the shape is gone");
  FAILS(lub_phys3d_joint_info(ctx, j, &ji), "the joint is gone");
  FAILS(lub_phys3d_find_shape(ctx, b, S("x"), &found_shape), "the body");
  begin(w);
  jo.body_a = cube(w, "a", bo);
  FAILS(joint_and_find(ctx, w, S("j"), &jo, &j), "BodyB is gone");
  // 0 and the ref of another thing are not refs.
  FAILS(lub_phys3d_body_state(ctx, (LubBodyRef3d){0}, &s), "the body");
  FAILS(lub_phys3d_body_state(ctx, (LubBodyRef3d){w.id}, &s), "the body");
  FAILS(lub_phys3d_begin(ctx, (LubWorldRef3d){a.id}, true), "the world");
}

static void test_two_worlds(void) {
  LubWorldRef3d w1 = new_world(v3(0, -10, 0));
  LubWorldRef3d w2 = world("second", world_options(v3(0, 5, 0)));
  LubBodyRef3d b1 = {0}, b2 = {0};
  for (int i = 0; i < 60; ++i) {
    begin(w1);
    begin(w2);
    b1 = cube(w1, "cube", body_options(DYNAMIC, v3(0, 0, 0)));
    b2 = cube(w2, "cube", body_options(DYNAMIC, v3(0, 0, 0)));
    step(w1);
    if (i % 2)
      step_dt(w2, 2 * DT);
  }
  CHECK(b1.id != b2.id);
  NEAR(state(b1).velocity.y, -10, 1e-3f);
  NEAR(state(b2).velocity.y, 5, 1e-3f);
  LubJointOptions3d jo = {.body_a = b1,
                          .body_b = b2,
                          .rest_rotation = no_turn,
                          .kind.which = LUB_JOINT_KIND3D_FILTER_JOINT3D};
  LubJointRef3d j;
  begin(w1);
  cube(w1, "cube", body_options(DYNAMIC, v3(0, 0, 0)));
  FAILS(joint_and_find(ctx, w1, S("j"), &jo, &j), "another world");
}

// -------------------------------------------------------------------- step

static void test_time(void) {
  LubWorldOptions3d o = world_options(v3(0, 0, 0));
  o.fixed_dt = 0.25f;
  o.max_steps = 3;
  LubWorldRef3d w = world("time", o);
  LubStepInfo info = step_dt(w, 0.125f);
  CHECK(info.steps == 0 && info.alpha == 0.5f && !info.dropped);
  info = step_dt(w, 0.25f);
  CHECK(info.steps == 1 && info.alpha == 0.5f && !info.dropped);
  LubWorldInfo3d wi = {0};
  OK(lub_phys3d_world_info(ctx, w, &wi));
  CHECK(wi.accumulator == 0.125f);
  info = step_dt(w, 0.625f);
  CHECK(info.steps == 3 && info.alpha == 0 && !info.dropped);
  info = step_dt(w, 1.125f);
  CHECK(info.steps == 3 && info.alpha == 0 && info.dropped);
  info = step_dt(w, -1);
  CHECK(info.steps == 0 && info.alpha == 0);
  // Ten parts of 1/60 are one step, though their sum is a little less.
  LubWorldRef3d parts = world("parts", world_options(v3(0, 0, 0)));
  for (int i = 1; i <= 10; ++i) {
    info = step_dt(parts, DT / 10);
    CHECK(info.steps == (i == 10));
  }
  CHECK(info.alpha == 0);
  OK(lub_phys3d_world_info(ctx, parts, &wi));
  CHECK(wi.accumulator == 0);
  // A world that is made anew has done no Step yet.
  o.version = 1;
  w = world("time", o);
  step_dt(w, 1);
  OK(lub_phys3d_step_info(ctx, w, &info));
  CHECK(info.steps == 3 && info.dropped);
  o.version = 2;
  w = world("time", o);
  OK(lub_phys3d_step_info(ctx, w, &info));
  CHECK(info.steps == 0 && !info.dropped);
  LubStatus status = step_and_info(ctx, w, NAN, NULL, NULL, NULL, NULL, NULL,
                                   NULL, NULL, NULL, &info);
  FAILS(status, "dt must be finite");
}

static void test_commands(void) {
  LubWorldRef3d w = new_world(v3(0, 0, 0));
  LubBodyOptions3d o = body_options(DYNAMIC, v3(0, 0, 0));
  LubBodyRef3d b = {0};
  // Each runs on a body that is new.
#define AFTER(call)                                                            \
  (o.version++, begin(w), b = cube(w, "b", o), OK(call), step(w))
  AFTER(lub_phys3d_add_force(ctx, b, v3(6, 0, 0), true));
  NEAR3(state(b).velocity, 0.1f, 0, 0, 1e-5f);
  AFTER(lub_phys3d_add_force_at(ctx, b, v3(6, 0, 0), v3(0, 0, 1), true));
  NEAR3(state(b).velocity, 0.1f, 0, 0, 1e-4f);
  NEAR3(state(b).angular_velocity, 0, 0.6f, 0, 1e-2f); // r x F / (1 / 6)
  AFTER(lub_phys3d_add_impulse(ctx, b, v3(0, 2, 0), true));
  NEAR3(state(b).velocity, 0, 2, 0, 1e-5f);
  AFTER(lub_phys3d_add_impulse_at(ctx, b, v3(0, 0.1f, 0), v3(1, 0, 0), true));
  NEAR3(state(b).velocity, 0, 0.1f, 0, 1e-4f);
  NEAR3(state(b).angular_velocity, 0, 0, 0.6f, 1e-2f);
  AFTER(lub_phys3d_add_torque(ctx, b, v3(1, 0, 0), true));
  NEAR3(state(b).angular_velocity, 0.1f, 0, 0, 1e-3f);
  AFTER(lub_phys3d_add_angular_impulse(ctx, b, v3(0, 0, 0.5f), true));
  NEAR3(state(b).angular_velocity, 0, 0, 3, 1e-3f);
  AFTER(lub_phys3d_set_velocity(ctx, b, v3(1, 2, 3), v3(0, 4, 0), true));
  NEAR3(state(b).velocity, 1, 2, 3, 1e-5f);
  NEAR3(state(b).angular_velocity, 0, 4, 0, 1e-3f);
  AFTER(lub_phys3d_teleport(ctx, b, v3(7, 8, 9), turn(v3(0, 1, 0), PI / 2),
                            true));
  NEAR3(state(b).position, 7, 8, 9, 1e-5f);
  NEAR3(rotate(state(b).rotation, v3(1, 0, 0)), 0, 0, -1, 1e-3f);
  LubVec3 p = {0};
  OK(lub_phys3d_world_point(ctx, b, v3(1, 1, 0), &p));
  NEAR3(p, 7, 9, 8, 1e-3f);
  OK(lub_phys3d_local_point(ctx, b, v3(7, 9, 8), &p));
  NEAR3(p, 1, 1, 0, 1e-3f);

  o.type = KINEMATIC;
  AFTER(lub_phys3d_set_target(ctx, b, v3(1, 0, 0), turn(v3(0, 0, 1), 0.1f),
                              0.5f, true));
  NEAR3(state(b).velocity, 2, 0, 0, 1e-4f);
  NEAR3(state(b).angular_velocity, 0, 0, 0.2f, 1e-3f);
  OK(lub_phys3d_velocity_at(ctx, b, v3(state(b).position.x, 1, 0), &p));
  NEAR3(p, 2 - 0.2f, 0, 0, 1e-2f);
  FAILS(lub_phys3d_set_target(ctx, b, v3(0, 0, 0), no_turn, 0, true),
        "seconds");
  FAILS(lub_phys3d_teleport(ctx, b, v3(0, INFINITY, 0), no_turn, true),
        "finite");

  // wake = false leaves a sleeping body alone.
  o.type = DYNAMIC;
  o.awake = false;
  AFTER(lub_phys3d_add_impulse(ctx, b, v3(0, 2, 0), false));
  CHECK(!state(b).awake);
  AFTER(lub_phys3d_set_velocity(ctx, b, v3(0, 2, 0), v3(0, 0, 0), false));
  CHECK(!state(b).awake);
  NEAR3(state(b).position, 0, 0, 0, 0);
  AFTER(lub_phys3d_add_impulse(ctx, b, v3(0, 2, 0), true));
  CHECK(state(b).awake);
  NEAR(state(b).velocity.y, 2, 1e-5f);
  o.awake = true;

  // They wait for Step, and are for the body as it was.
  begin(w);
  b = cube(w, "b", o);
  OK(lub_phys3d_add_impulse(ctx, b, v3(0, 2, 0), true));
  NEAR(state(b).velocity.y, 0, 0);
  o.version++;
  b = cube(w, "b", o);
  step(w);
  NEAR(state(b).velocity.y, 0, 0);
#undef AFTER
}

// A force lasts for the time of its Step, whatever the rate of the frames.
static void test_force_and_time(void) {
  static const struct {
    float dt;
    int frames;
  } rates[] = {{DT, 30}, {DT / 2, 60}, {DT * 2, 15}, {DT * 0.75f, 40}};
  LubBodyOptions3d o = body_options(DYNAMIC, v3(0, 0, 0));
  LubBodyRef3d b = {0};
  for (size_t i = 0; i < sizeof(rates) / sizeof(rates[0]); ++i) {
    LubWorldRef3d w = new_world(v3(0, 0, 0));
    for (int k = 0; k < rates[i].frames; ++k) {
      begin(w);
      b = cube(w, "b", o);
      OK(lub_phys3d_add_force(ctx, b, v3(6, 0, 0), true));
      OK(lub_phys3d_add_force_at(ctx, b, v3(0, 2, 0), v3(0, 0, 0), true));
      OK(lub_phys3d_add_torque(ctx, b, v3(0, 0, 0), true));
      step_dt(w, rates[i].dt);
    }
    LubVec3 v = state(b).velocity; // F t / m, with t = 0.5
    NEAR(v.x, 3, 1e-3f);
    // Its point stays behind the center, so it turns the body, but the push of
    // the force is the same.
    NEAR(v.y, 1, 1e-3f);
  }

  LubWorldRef3d w = new_world(v3(0, 0, 0));
#define PUSH(dt)                                                               \
  (o.version++, begin(w), b = cube(w, "b", o),                                 \
   OK(lub_phys3d_add_force(ctx, b, v3(6, 0, 0), true)),                        \
   OK(lub_phys3d_add_torque(ctx, b, v3(0, 1, 0), true)), step_dt(w, dt))
  PUSH(DT * 2);
  NEAR(state(b).velocity.x, 0.2f, 1e-5f);
  NEAR(state(b).angular_velocity.y, 0.2f, 1e-3f); // 1 / (1 / 6) / 30
  // Of a Step that is too long, only what max_steps leaves.
  PUSH(1);
  NEAR(state(b).velocity.x, 6 * 4 * DT, 1e-5f);
  // No time, no push, also not later. An impulse needs none.
  w = new_world(v3(0, 0, 0));
  PUSH(0);
  step(w);
  NEAR3(state(b).velocity, 0, 0, 0, 0);
  NEAR3(state(b).angular_velocity, 0, 0, 0, 0);
  begin(w);
  b = cube(w, "b", o);
  OK(lub_phys3d_add_impulse(ctx, b, v3(0, 2, 0), true));
  step_dt(w, 0);
  NEAR(state(b).velocity.y, 2, 1e-5f);
#undef PUSH
}

static LubContactEvent3d first_contact(LubWorldRef3d w, LubPhys3dEventKind kind,
                                       int32_t want) {
  const LubContactEvent3d *events = NULL;
  int32_t count = 0;
  OK(lub_phys3d_contacts(ctx, w, kind, &events, &count));
  CHECK(count == want);
  return count > 0 ? events[0] : (LubContactEvent3d){0};
}

static LubSensorEvent3d first_sensor(LubWorldRef3d w, LubPhys3dEventKind kind,
                                     int32_t want) {
  const LubSensorEvent3d *events = NULL;
  int32_t count = 0;
  OK(lub_phys3d_sensors(ctx, w, kind, &events, &count));
  CHECK(count == want);
  return count > 0 ? events[0] : (LubSensorEvent3d){0};
}

#define BEGIN LUB_PHYS3D_EVENT_KIND_BEGIN
#define END LUB_PHYS3D_EVENT_KIND_END
#define HIT LUB_PHYS3D_EVENT_KIND_HIT

static void test_contact_events(void) {
  LubWorldRef3d w = new_world(v3(0, -10, 0));
  LubShapeOptions events_on = shape_options();
  events_on.contact_events = events_on.hit_events = true;
  events_on.tag = S("ball tag");
  events_on.material_name = S("rubber");
  events_on.material_id = 5;
  LubBodyRef3d b = {0};
  int landed = -1;
  for (int i = 0; i < 60 && landed < 0; ++i) {
    begin(w);
    floor_with(w, shape_options());
    b = body(w, "ball", body_options(DYNAMIC, v3(1, 1.5f, 2)));
    shape(b, "round", sphere(0.5f), events_on);
    LubStepInfo info = step(w);
    if (info.contact_begins == 0) {
      CHECK(info.contact_ends == 0 && info.contact_hits == 0);
      continue;
    }
    landed = i;
    CHECK(info.contact_begins == 1 && info.contact_hits == 1);
    LubContactEvent3d e = first_contact(w, BEGIN, 1);
    // The one that was made first is A.
    CHECK(lub_str_eq(e.a.body, "floor") && lub_str_eq(e.a.shape, "box"));
    CHECK(lub_str_eq(e.b.body, "ball") && lub_str_eq(e.b.shape, "round"));
    CHECK(lub_str_eq(e.b.tag, "ball tag") && e.b.material_id == 5);
    CHECK(lub_str_eq(e.b.material_name, "rubber"));
    CHECK(e.a.valid && e.b.valid && e.approach_speed == 0);
    NEAR3(e.normal, 0, 1, 0, 1e-3f);
    NEAR3(e.point, 1, 0, 2, 0.05f);
    // It fell a meter: v = sqrt(2 g 1).
    e = first_contact(w, HIT, 1);
    NEAR(e.approach_speed, sqrtf(20), 0.15f);
    NEAR3(e.normal, 0, 1, 0, 1e-3f);
    NEAR3(e.point, 1, 0, 2, 0.05f);
    first_contact(w, END, 0);
  }
  CHECK(landed > 0);
  LubContact3d contact = {0};
  const LubContact3d *contacts = NULL;
  int32_t count = 0;
  OK(lub_phys3d_body_contacts(ctx, b, &contacts, &count));
  CHECK(count == 1);
  if (count == 1)
    contact = contacts[0];
  CHECK(contact.point_count == 1 && lub_str_eq(contact.b.body, "ball"));
  NEAR3(contact.normal, 0, 1, 0, 1e-3f);
  NEAR3(contact.point, 1, 0, 2, 0.05f);
  NEAR(contact.separation, 0, 0.05f);

  // The ball is not declared: its End still has all its names.
  begin(w);
  floor_with(w, shape_options());
  LubStepInfo info = step(w);
  CHECK(info.contact_ends == 1 && info.contact_begins == 0);
  LubContactEvent3d e = first_contact(w, END, 1);
  CHECK(lub_str_eq(e.a.body, "floor") && e.a.valid);
  CHECK(lub_str_eq(e.b.body, "ball") && !e.b.valid);
  CHECK(lub_str_eq(e.b.shape, "round") && lub_str_eq(e.b.tag, "ball tag"));
  CHECK(lub_str_eq(e.b.material_name, "rubber") && e.b.material_id == 5);
  NEAR3(e.point, 0, 0, 0, 0);
  NEAR3(e.normal, 0, 0, 0, 0);

  // The list of this frame holds although the world goes on.
  const LubContactEvent3d *kept = NULL;
  OK(lub_phys3d_contacts(ctx, w, END, &kept, &count));
  begin(w);
  floor_with(w, shape_options());
  CHECK(step(w).contact_ends == 0);
  first_contact(w, END, 0);
  CHECK(count == 1 && lub_str_eq(kept[0].b.tag, "ball tag"));
  FAILS(lub_phys3d_contacts(ctx, w, (LubPhys3dEventKind)3, &kept, &count),
        "kind");
}

static void test_events_of_every_step(void) {
  LubWorldRef3d w = new_world(v3(0, -10, 0));
  LubShapeOptions so = shape_options();
  so.contact_events = true;
  // Up and away from the floor within one Step of 4 fixed steps, and gone to
  // sleep in it.
  begin(w);
  floor_with(w, so);
  LubBodyOptions3d o = body_options(DYNAMIC, v3(0, 0.5f, 0));
  LubBodyRef3d b = body(w, "ball", o);
  shape(b, "ball", sphere(0.5f), so);
  step(w);
  first_contact(w, BEGIN, 1);
  begin(w);
  floor_with(w, so);
  body(w, "ball", o);
  shape(b, "ball", sphere(0.5f), so);
  OK(lub_phys3d_set_velocity(ctx, b, v3(0, 10, 0), v3(0, 0, 0), true));
  LubStepInfo info = step_dt(w, 4 * DT);
  CHECK(info.steps == 4 && info.contact_ends == 1 && info.body_events == 1);

  // It comes to rest in one of the steps of a Step.
  int slept = 0;
  const LubBodyEvent3d *moves;
  int32_t count;
  for (int i = 0; i < 100; ++i) {
    begin(w);
    floor_with(w, so);
    body(w, "ball", o);
    shape(b, "ball", sphere(0.5f), so);
    step_dt(w, 4 * DT);
    OK(lub_phys3d_body_events(ctx, w, &moves, &count));
    CHECK(count == (slept ? 0 : 1));
    if (count == 0)
      continue;
    CHECK(lub_str_eq(moves[0].body, "ball"));
    LubVec3 at = state(b).position;
    NEAR3(moves[0].position, at.x, at.y, at.z, 0);
    slept += moves[0].fell_asleep;
  }
  CHECK(slept == 1);

  // The cube goes to sleep, and the ball wakes it up in the same Step.
  LubWorldOptions3d wo = world_options(v3(0, -10, 0));
  wo.max_steps = 100;
  w = world("long", wo);
  begin(w);
  floor_with(w, so);
  LubBodyRef3d c = cube(w, "cube", body_options(DYNAMIC, v3(0, 0.5f, 0)));
  b = body(w, "ball", body_options(DYNAMIC, v3(0, 6.5f, 0)));
  shape(b, "ball", sphere(0.5f), so);
  CHECK(step_dt(w, 66.5f * DT).steps == 66);
  CHECK(state(c).awake);
  OK(lub_phys3d_body_events(ctx, w, &moves, &count));
  CHECK(count == 2);
  for (int32_t i = 0; i < count; ++i)
    CHECK(moves[i].fell_asleep ==
          (moves[i].body.len == 4 && moves[i].body.ptr[0] == 'c'));
}

static void test_sensor_events(void) {
  LubWorldRef3d w = new_world(v3(0, 0, 0));
  LubShapeOptions gate = shape_options(), visitor = shape_options();
  gate.sensor = gate.sensor_events = visitor.sensor_events = true;
  gate.tag = S("gate tag");
  visitor.tag = S("visitor tag");
#define DECLARE(with_gate, with_ball)                                          \
  begin(w);                                                                    \
  if (with_gate)                                                               \
    shape(body(w, "gate", body_options(STATIC, v3(0, 0, 0))), "area",          \
          box(1, 1, 1), gate);                                                 \
  if (with_ball) {                                                             \
    LubBodyOptions3d o = body_options(DYNAMIC, v3(-5, 0, 0));                  \
    o.velocity = v3(6, 0, 0);                                                  \
    o.version = version;                                                       \
    b = body(w, "ball", o);                                                    \
    shape(b, "ball", sphere(0.5f), visitor);                                   \
  }
  LubBodyRef3d b = {0};
  int version = 0, begins = 0, ends = 0;
  for (int i = 0; i < 120; ++i) {
    DECLARE(true, true);
    LubStepInfo info = step(w);
    float x = state(b).position.x;
    if (info.sensor_begins) {
      begins++;
      NEAR(x, -1.5f, 0.15f);
      LubSensorEvent3d e = first_sensor(w, BEGIN, 1);
      CHECK(lub_str_eq(e.sensor.body, "gate") && e.sensor.valid);
      CHECK(lub_str_eq(e.sensor.shape, "area"));
      CHECK(lub_str_eq(e.sensor.tag, "gate tag"));
      CHECK(lub_str_eq(e.visitor.body, "ball") && e.visitor.valid);
      CHECK(lub_str_eq(e.visitor.tag, "visitor tag"));
    }
    if (info.sensor_ends) {
      ends++;
      NEAR(x, 1.5f, 0.15f);
      first_sensor(w, END, 1);
    }
  }
  CHECK(begins == 1 && ends == 1);
  NEAR(state(b).velocity.x, 6, 0); // it met nothing solid

  // One of the two is destroyed: once the sensor, once the visitor.
  for (int round = 0; round < 2; ++round) {
    version++;
    for (int i = 0; i < 50; ++i) {
      DECLARE(true, true);
      step(w);
    }
    DECLARE(round == 1, round == 0);
    ends = step(w).sensor_ends;
    LubSensorEvent3d e = {0};
    for (int i = 0; i < 3 && ends == 0; ++i) {
      DECLARE(round == 1, round == 0);
      ends = step(w).sensor_ends;
    }
    CHECK(ends == 1);
    e = first_sensor(w, END, 1);
    CHECK(lub_str_eq(e.sensor.body, "gate") && e.sensor.valid == (round == 1));
    CHECK(lub_str_eq(e.sensor.tag, "gate tag"));
    CHECK(lub_str_eq(e.visitor.body, "ball") &&
          e.visitor.valid == (round == 0));
    CHECK(lub_str_eq(e.visitor.tag, "visitor tag"));
  }
#undef DECLARE
}

// ------------------------------------------------------ the functions of Step

typedef struct Asked {
  LubWorldRef3d world;
  LubBodyRef3d body;
  int calls;
  bool answer;
  LubContact3d contact;
  LubMaterialValue a, b;
  float value;
} Asked;

static bool on_filter(void *user, const LubShapeView3d *a,
                      const LubShapeView3d *b) {
  Asked *asked = user;
  asked->calls++;
  CHECK(a->valid && b->valid);
  CHECK(lub_str_eq(a->body, "cube") || lub_str_eq(b->body, "cube"));
  return asked->answer;
}

static bool on_pre_solve(void *user, const LubContact3d *contact) {
  Asked *asked = user;
  asked->calls++;
  asked->contact = *contact;
  return asked->answer;
}

static float on_mix(void *user, LubMaterialValue a, LubMaterialValue b) {
  Asked *asked = user;
  asked->calls++;
  asked->a = a;
  asked->b = b;
  return asked->value;
}

static bool on_filter_that_calls(void *user, const LubShapeView3d *a,
                                 const LubShapeView3d *b) {
  Asked *asked = user;
  (void)a;
  (void)b;
  asked->calls++;
  LubBodyState3d s;
  LubRayHit3d hit;
  LubStepInfo info;
  LubWorldRef3d w = asked->world;
  LubWorldOptions3d o = world_options(v3(0, 0, 0));
  const char *word = "cannot be called from a function of Step";
  FAILS(lub_phys3d_body_state(ctx, asked->body, &s), word);
  FAILS(lub_phys3d_raycast(ctx, w, v3(0, 5, 0), v3(0, -9, 0), everything, &hit),
        word);
  FAILS(lub_phys3d_begin(ctx, w, true), word);
  FAILS(lub_phys3d_world(ctx, S("inner"), &o, &w), word);
  FAILS(lub_phys3d_add_force(ctx, asked->body, v3(0, 0, 0), true), word);
  LubStatus status = step_and_info(ctx, w, DT, NULL, NULL, NULL, NULL, NULL,
                                   NULL, NULL, NULL, &info);
  FAILS(status, word);
  return true;
}

// The height of a cube that was let fall on the floor.
static float fall_with(Asked *asked, int version, bool filter, bool pre_solve,
                       bool with_flag) {
  LubWorldRef3d w = asked->world;
  LubShapeOptions so = shape_options();
  so.pre_solve = with_flag;
  so.version = version;
  LubBodyOptions3d o = body_options(DYNAMIC, v3(0, 1, 0));
  o.version = version;
  for (int i = 0; i < 90; ++i) {
    begin(w);
    floor_with(w, shape_options());
    LubBodyRef3d b = asked->body = body(w, "cube", o);
    shape(b, "box", box(0.5f, 0.5f, 0.5f), so);
    LubStepInfo info;
    OK(step_and_info(ctx, w, DT, filter ? on_filter : NULL, asked,
                     pre_solve ? on_pre_solve : NULL, asked, NULL, NULL, NULL,
                     NULL, &info));
  }
  return state(asked->body).position.y;
}

static void test_functions(void) {
  Asked asked = {.world = new_world(v3(0, -10, 0)), .answer = true};
  NEAR(fall_with(&asked, 1, true, false, false), 0.5f, 0.02f);
  CHECK(asked.calls > 0);
  asked.answer = false;
  CHECK(fall_with(&asked, 2, true, false, false) < -1);

  asked.calls = 0;
  NEAR(fall_with(&asked, 3, false, true, false), 0.5f, 0.02f);
  CHECK(asked.calls == 0); // no shape has PreSolve
  CHECK(fall_with(&asked, 4, false, true, true) < -1);
  CHECK(asked.calls > 0);
  asked.answer = true;
  NEAR(fall_with(&asked, 5, false, true, true), 0.5f, 0.02f);
  LubContact3d c = asked.contact;
  CHECK(c.point_count == 1 && c.separation == 0);
  NEAR(fabsf(c.normal.y), 1, 1e-3f);
  NEAR(c.point.y, 0, 0.05f);
  // The strings of a contact hold for the frame, not only for the call.
  CHECK(lub_str_eq(c.a.body, "floor") || lub_str_eq(c.b.body, "floor"));

  // Without a function in this Step, nobody is asked.
  asked.calls = 0;
  asked.answer = false;
  NEAR(fall_with(&asked, 6, false, false, true), 0.5f, 0.02f);
  CHECK(asked.calls == 0);

  // Nor for a body so fast that it would be through the floor in one step.
  LubShapeOptions so = shape_options();
  so.pre_solve = true;
  LubBodyOptions3d fast = body_options(DYNAMIC, v3(0, 3, 0));
  fast.velocity = v3(0, -300, 0);
  LubWorldRef3d w = {0};
  for (int with_function = 0; with_function < 2; ++with_function) {
    w = new_world(v3(0, 0, 0));
    LubBodyRef3d b = {0};
    for (int i = 0; i < 3; ++i) {
      begin(w);
      floor_with(w, shape_options());
      b = body(w, "cube", fast);
      shape(b, "box", box(0.1f, 0.1f, 0.1f), so);
      LubStepInfo info;
      OK(step_and_info(ctx, w, DT, NULL, NULL,
                       with_function ? on_pre_solve : NULL, &asked, NULL, NULL,
                       NULL, NULL, &info));
    }
    CHECK(with_function ? state(b).position.y < -5 : state(b).position.y > 0);
    CHECK((asked.calls > 0) == (with_function == 1));
  }

  // A mesh is always solid, for a slow body and for a fast one.
  static const LubVec3 corners[] = {
      {-9, 0, -9}, {9, 0, -9}, {9, 0, 9}, {-9, 0, 9}};
  static const int32_t triangles[] = {0, 2, 1, 0, 3, 2};
  LubShape3d ground = {.which = LUB_SHAPE3D_MESH_SHAPE3D,
                       .of.mesh_shape3d = {.positions = corners,
                                           .positions_count = 4,
                                           .indices = triangles,
                                           .indices_count = 6,
                                           .scale = {1, 1, 1}}};
  asked.calls = 0;
  for (int round = 0; round < 2; ++round) {
    w = new_world(v3(0, -10, 0));
    LubBodyRef3d b = {0};
    fast.velocity = v3(0, round == 0 ? 0 : -300, 0);
    for (int i = 0; i < 90; ++i) {
      begin(w);
      shape(body(w, "ground", body_options(STATIC, v3(0, 0, 0))), "mesh",
            ground, so);
      b = body(w, "cube", fast);
      shape(b, "box", box(0.1f, 0.1f, 0.1f), so);
      LubStepInfo info;
      OK(step_and_info(ctx, w, DT, NULL, NULL, on_pre_solve, &asked, NULL, NULL,
                       NULL, NULL, &info));
    }
    if (round == 0)
      NEAR(state(b).position.y, 0.1f, 0.02f);
    CHECK(state(b).position.y > 0); // a fast one is thrown back
  }
  CHECK(asked.calls == 0);

  w = new_world(v3(0, -10, 0));
  begin(w);
  floor_with(w, shape_options());
  Asked caller = {.world = w};
  caller.body = cube(w, "cube", body_options(DYNAMIC, v3(0, 0.5f, 0)));
  LubStepInfo info;
  OK(step_and_info(ctx, w, DT, on_filter_that_calls, &caller, NULL, NULL, NULL,
                   NULL, NULL, NULL, &info));
  CHECK(caller.calls == 1);
  state(caller.body); // allowed again
}

static void test_mixing(void) {
  LubWorldRef3d w = new_world(v3(0, -10, 0));
  LubShapeOptions so = shape_options(), ground = shape_options();
  so.friction = 0.25f;
  so.material_id = 3;
  ground.material_id = 4;
  Asked friction = {.value = 0}, restitution = {.value = 0};
  LubBodyRef3d b = {0};
  LubBodyOptions3d o = body_options(DYNAMIC, v3(0, 0.5f, 0));
  o.velocity = v3(6, 0, 0);
#define FRAMES(n, with)                                                        \
  for (int i = 0; i < (n); ++i) {                                              \
    begin(w);                                                                  \
    floor_with(w, ground);                                                     \
    b = body(w, "cube", o);                                                    \
    shape(b, "box", box(0.5f, 0.5f, 0.5f), so);                                \
    LubStepInfo info;                                                          \
    OK(step_and_info(ctx, w, DT, NULL, NULL, NULL, NULL,                       \
                     (with) ? on_mix : NULL, &friction,                        \
                     (with) ? on_mix : NULL, &restitution, &info));            \
  }
  FRAMES(30, true);
  NEAR(state(b).velocity.x, 6, 1e-3f);
  CHECK(friction.calls > 0 && restitution.calls > 0);
  CHECK(friction.a.material_id + friction.b.material_id == 7);
  NEAR(friction.a.value + friction.b.value, 0.85f, 1e-6f);
  // Its answer can change from one Step to the next.
  friction.value = 0.5f;
  FRAMES(30, true);
  NEAR(state(b).velocity.x, 6 - 0.5f * 10 * 0.5f, 0.1f);
  // It gets to a body at rest too: on a slope of 0.3 it slides from now on.
  LubWorldOptions3d tilted = world_options(v3(3, -10, 0));
  tilted.version = 1000;
  tilted.sleep = false;
  w = world("tilted", tilted);
  o = body_options(DYNAMIC, v3(0, 0.5f, 0));
  FRAMES(30, true);
  NEAR(state(b).velocity.x, 0, 1e-2f);
  friction.value = 0.1f;
  FRAMES(30, true);
  NEAR(state(b).velocity.x, (3 - 0.1f * 10) * 0.5f, 0.1f);
  // And to one that is asleep, and is woken by a feather within the Step.
  tilted.version++;
  tilted.sleep = true;
  tilted.max_steps = 100;
  w = world("tilted", tilted);
  friction.value = 0.8f;
  FRAMES(60, true);
  CHECK(!state(b).awake);
  begin(w);
  floor_with(w, ground);
  b = body(w, "cube", o);
  shape(b, "box", box(0.5f, 0.5f, 0.5f), so);
  LubShapeOptions light = so;
  light.density = 1e-4f;
  shape(body(w, "feather", body_options(DYNAMIC, v3(0, 1.5f, 0))), "ball",
        sphere(0.5f), light);
  friction.value = 0.1f;
  LubStepInfo long_step;
  OK(step_and_info(ctx, w, 60.5f * DT, NULL, NULL, NULL, NULL, on_mix,
                   &friction, NULL, NULL, &long_step));
  CHECK(long_step.steps == 60);
  NEAR(state(b).velocity.x, 3 - 0.1f * 10, 0.1f);

  // sqrt(0.25 * 0.6)
  w = new_world(v3(0, -10, 0));
  o.velocity = v3(6, 0, 0);
  FRAMES(30, false);
  NEAR(state(b).velocity.x, 6 - sqrtf(0.15f) * 10 * 0.5f, 0.1f);

  // The greater restitution counts.
  so.restitution = 0.5f;
  o = body_options(DYNAMIC, v3(0, 1.75f, 0));
  o.version = 2;
  float top = 0;
  for (int turn_back = 0; turn_back < 1; ++turn_back) {
    bool up = false;
    for (int k = 0; k < 90; ++k) {
      FRAMES(1, false);
      LubBodyState3d s = state(b);
      up = up || s.velocity.y > 0.5f;
      if (up && s.position.y > top)
        top = s.position.y;
    }
  }
  // It fell 1.25 m, and comes back with half the speed to a quarter of it.
  NEAR(top, 0.5f + 1.25f / 4, 0.05f);
#undef FRAMES
}

// Another app has worlds of its own, and may be stepped from in there.
static float on_mix_that_steps_an_app(void *user, LubMaterialValue a,
                                      LubMaterialValue b) {
  Asked *inner = user;
  LubContext *outer = ctx;
  ctx = lub_api_ctx(&g_other);
  begin(inner->world);
  floor_with(inner->world, shape_options());
  cube(inner->world, "cube", body_options(DYNAMIC, v3(0, 0.5f, 0)));
  LubStepInfo info;
  OK(step_and_info(ctx, inner->world, DT, NULL, NULL, NULL, NULL, on_mix, inner,
                   NULL, NULL, &info));
  ctx = outer;
  return sqrtf(a.value * b.value);
}

static void test_app_in_app(void) {
  LubContext *outer = ctx;
  phys3d_state_init(&g_other.phys3, &g_other.versions);
  ctx = lub_api_ctx(&g_other);
  Asked inner = {.world = new_world(v3(0, -10, 0)), .value = 0.5f};
  ctx = outer;
  LubWorldRef3d w = new_world(v3(0, -10, 0));
  LubBodyOptions3d o = body_options(DYNAMIC, v3(0, 0.5f, 0));
  o.velocity = v3(6, 0, 0);
  LubBodyRef3d b = {0};
  LubStepInfo info;
  for (int i = 0; i < 30; ++i) {
    begin(w);
    floor_with(w, shape_options());
    b = cube(w, "cube", o);
    cube(w, "second", body_options(DYNAMIC, v3(0, 0.5f, 5)));
    OK(step_and_info(ctx, w, DT, NULL, NULL, NULL, NULL,
                     on_mix_that_steps_an_app, &inner, NULL, NULL, &info));
  }
  CHECK(inner.calls > 0);
  NEAR(state(b).velocity.x, 6 - 0.6f * 10 * 0.5f, 0.1f);
  phys3d_state_shutdown(&g_other.phys3);
  app_frame_garbage_free(&g_other);
}

// ----------------------------------------------------------------- queries

static void test_queries(void) {
  LubWorldRef3d w = new_world(v3(0, 0, 0));
  begin(w);
  static const char *const names[] = {"c", "a", "d", "b"};
  static const float places[] = {6, 2, 8, 4};
  LubShapeRef3d first = {0};
  LubBodyRef3d body_a = {0};
  for (int i = 0; i < 4; ++i) {
    LubShapeOptions so = shape_options();
    so.filter.category = i == 1 ? 1 : (int64_t)1 << 40;
    so.material_id = i;
    LubBodyRef3d b =
        body(w, names[i], body_options(STATIC, v3(places[i], 0, 0)));
    LubShapeRef3d s = shape(b, "box", box(0.5f, 0.5f, 0.5f), so);
    if (i == 1) {
      first = s;
      body_a = b;
    }
  }
  step(w);

  LubVec3 from = v3(0, 0, 0), along = v3(10, 0, 0);
  LubRayHit3d hit = {0};
  OK(lub_phys3d_raycast(ctx, w, from, along, everything, &hit));
  CHECK(lub_str_eq(hit.shape.body, "a") && lub_str_eq(hit.shape.shape, "box"));
  CHECK(hit.material_id == 1 && hit.triangle == 0 && hit.child == 0);
  NEAR3(hit.point, 1.5f, 0, 0, 1e-4f);
  NEAR3(hit.normal, -1, 0, 0, 1e-4f);
  NEAR(hit.fraction, 0.15f, 1e-5f);
  LubCollisionFilter far_ones = {-1, (int64_t)1 << 40, 0};
  OK(lub_phys3d_raycast(ctx, w, from, along, far_ones, &hit));
  CHECK(lub_str_eq(hit.shape.body, "b"));
  hit.child = 77;
  CHECK(lub_phys3d_raycast(ctx, w, from, v3(0, 10, 0), everything, &hit) ==
        LUB_NONE);
  CHECK(hit.child == 77); // nothing was written
  FAILS(lub_phys3d_raycast(ctx, w, from, v3(0, 0, 0), everything, &hit),
        "translation");

  const LubRayHit3d *hits = NULL;
  int32_t count = 0;
  OK(lub_phys3d_raycast_all(ctx, w, from, along, everything, &hits, &count));
  CHECK(count == 4);
  for (int i = 0; i < count; ++i) {
    CHECK(hits[i].shape.body.ptr[0] == "abcd"[i]);
    NEAR(hits[i].fraction, 0.15f + 0.2f * (float)i, 1e-5f);
  }
  OK(lub_phys3d_raycast_all(ctx, w, from, v3(0, 1, 0), everything, &hits,
                            &count));
  CHECK(count == 0);

  LubSolidShape3d ball = solid_sphere(v3(0, 0.6f, 0), 0.25f);
  OK(lub_phys3d_shape_cast(ctx, w, &ball, along, everything, &hit));
  CHECK(lub_str_eq(hit.shape.body, "a"));
  // The ball meets the edge of the box 0.1 below its center.
  float reach = sqrtf(0.25f * 0.25f - 0.1f * 0.1f);
  NEAR(hit.fraction, (1.5f - reach) / 10, 2e-3f);
  LubSolidShape3d brick = solid_box(v3(0, 0, 0), v3(0.5f, 0.1f, 0.1f));
  OK(lub_phys3d_shape_cast_all(ctx, w, &brick, along, everything, &hits,
                               &count));
  CHECK(count == 4);
  for (int i = 0; i < count; ++i) {
    CHECK(hits[i].shape.body.ptr[0] == "abcd"[i]);
    NEAR(hits[i].fraction, 0.1f + 0.2f * (float)i, 2e-3f);
  }
  ball.of.sphere_shape3d.center.y = 5;
  CHECK(lub_phys3d_shape_cast(ctx, w, &ball, along, everything, &hit) ==
        LUB_NONE);

  const LubShapeView3d *shapes = NULL;
  LubBounds3d area = {{3.6f, -1, -1}, {6.4f, 1, 1}};
  OK(lub_phys3d_overlap_bounds(ctx, w, area, everything, &shapes, &count));
  CHECK(count == 2);
  area = (LubBounds3d){{1, 0, 0}, {0, 1, 1}};
  FAILS(lub_phys3d_overlap_bounds(ctx, w, area, everything, &shapes, &count),
        "Min");
  // The corner of the bounds of "a" is in reach of the ball, its box is not.
  ball = solid_sphere(v3(2.9f, 0.9f, 0), 0.5f);
  OK(lub_phys3d_overlap_shape(ctx, w, &ball, everything, &shapes, &count));
  CHECK(count == 0);
  ball.of.sphere_shape3d.radius = 0.6f;
  OK(lub_phys3d_overlap_shape(ctx, w, &ball, everything, &shapes, &count));
  CHECK(count == 1 && lub_str_eq(shapes[0].body, "a"));
  OK(lub_phys3d_overlap_shape(ctx, w, &ball, far_ones, &shapes, &count));
  CHECK(count == 0);
  LubSolidShape3d rod = {.which = LUB_SOLID_SHAPE3D_CAPSULE_SHAPE3D,
                         .of.capsule_shape3d = {{1, 0, 0}, {5, 0, 0}, 0.1f}};
  OK(lub_phys3d_overlap_shape(ctx, w, &rod, everything, &shapes, &count));
  CHECK(count == 2);

  // A capsule that stands, and goes until its skin meets the box.
  LubCapsuleShape3d man = {{0, -0.2f, 0}, {0, 0.2f, 0}, 0.3f};
  float fraction = 0;
  OK(lub_phys3d_cast_mover(ctx, w, man, v3(4, 0, 0), everything, &fraction));
  NEAR(fraction, 1.2f / 4, 0.01f);
  OK(lub_phys3d_cast_mover(ctx, w, man, v3(0, 0, 4), everything, &fraction));
  NEAR(fraction, 1, 0);
  fraction = 0;
  OK(lub_phys3d_cast_mover(ctx, w, man, v3(0, 0, 0), everything, &fraction));
  NEAR(fraction, 1, 0);
  FAILS(
      lub_phys3d_cast_mover(ctx, w, man, v3(0, NAN, 0), everything, &fraction),
      "translation");
  const LubMoverPlane3d *planes = NULL;
  man.a.x = man.b.x = 1.25f;
  OK(lub_phys3d_collide_mover(ctx, w, man, everything, &planes, &count));
  CHECK(count == 1);
  if (count == 1) {
    CHECK(lub_str_eq(planes[0].shape.body, "a"));
    NEAR3(planes[0].normal, -1, 0, 0, 1e-3f);
    NEAR(planes[0].point.x, 1.5f, 1e-3f);
    NEAR(planes[0].depth, 0.3f - 0.25f, 1e-3f);
  }
  man.radius = 0.01f;
  FAILS(lub_phys3d_collide_mover(ctx, w, man, everything, &planes, &count),
        "Radius");

  // One shape alone.
  OK(lub_phys3d_shape_raycast(ctx, first, v3(2, 5, 0), v3(0, -9, 0), &hit));
  NEAR(hit.fraction, 0.5f, 1e-5f);
  NEAR3(hit.normal, 0, 1, 0, 1e-4f);
  CHECK(hit.material_id == 1);
  CHECK(lub_phys3d_shape_raycast(ctx, first, v3(4, 5, 0), v3(0, -9, 0), &hit) ==
        LUB_NONE);
  LubVec3 p = {0};
  OK(lub_phys3d_shape_closest_point(ctx, first, v3(2, 3, 0.25f), &p));
  NEAR3(p, 2, 0.5f, 0.25f, 1e-3f);
  OK(lub_phys3d_body_shapes(ctx, body_a, &shapes, &count));
  CHECK(count == 1 && lub_str_eq(shapes[0].shape, "box"));

  LubPhysicsProfile profile = {.step = -1};
  OK(lub_phys3d_profile(ctx, w, &profile));
  CHECK(profile.step >= 0);
}

// The point of a plane is on the shape, also of a round one, and Depth is what
// brings the mover out of it.
static void test_mover_at_round_shape(void) {
  LubWorldRef3d w = new_world(v3(0, 0, 0));
  LubBodyOptions3d o = body_options(STATIC, v3(5, 0, 1));
  o.rotation = turn(v3(0, 0, 1), PI / 2); // its x is up
  static LubCompoundPart3d parts[1];
  parts[0].form = solid_sphere(v3(1, 0, 0), 0.5f);
  const LubShape3d forms[] = {
      {.which = LUB_SHAPE3D_SPHERE_SHAPE3D,
       .of.sphere_shape3d = parts[0].form.of.sphere_shape3d},
      {.which = LUB_SHAPE3D_CAPSULE_SHAPE3D,
       .of.capsule_shape3d = {{1, 0, 0}, {-3, 0, 0}, 0.5f}},
      {.which = LUB_SHAPE3D_COMPOUND_SHAPE3D,
       .of.compound_shape3d = {parts, 1}},
  };
  for (int i = 0; i < 3; ++i) {
    begin(w);
    shape(body(w, "round", o), "s", forms[i], shape_options());
    step(w);
    // Beside the top end, 0.7 from the middle of it.
    LubCapsuleShape3d man = {{5.7f, 1, 1}, {5.7f, 2, 1}, 0.3f};
    const LubMoverPlane3d *planes = NULL;
    int32_t count = 0;
    OK(lub_phys3d_collide_mover(ctx, w, man, everything, &planes, &count));
    CHECK(count == 1);
    if (count != 1)
      continue;
    NEAR3(planes[0].normal, 1, 0, 0, 1e-3f);
    NEAR3(planes[0].point, 5.5f, 1, 1, 1e-3f);
    NEAR(planes[0].depth, 0.5f + 0.3f - 0.7f, 1e-3f);
    man.a.x = man.b.x = 5.7f + planes[0].depth + 1e-3f;
    OK(lub_phys3d_collide_mover(ctx, w, man, everything, &planes, &count));
    CHECK(count == 0);
  }
}

// The planes of a corner are all there, not only the first.
static void test_mover_in_corner(void) {
  LubWorldRef3d w = new_world(v3(0, 0, 0));
  static const LubVec3 positions[] = {{-5, 0, -5}, {5, 0, -5},  {5, 0, 5},
                                      {-5, 0, 5},  {-5, 5, -5}, {5, 5, -5}};
  // A floor and a wall at z = -5.
  static const int32_t indices[] = {0, 2, 1, 0, 3, 2, 0, 1, 5, 0, 5, 4};
  LubShape3d room = {.which = LUB_SHAPE3D_MESH_SHAPE3D,
                     .of.mesh_shape3d = {.positions = positions,
                                         .positions_count = 6,
                                         .indices = indices,
                                         .indices_count = 12,
                                         .scale = {1, 1, 1},
                                         .identify_edges = true}};
  begin(w);
  shape(body(w, "room", body_options(STATIC, v3(0, 0, 0))), "mesh", room,
        shape_options());
  step(w);
  LubCapsuleShape3d man = {{1, 0.45f, -4.55f}, {1, 1.5f, -4.55f}, 0.5f};
  const LubMoverPlane3d *planes = NULL;
  int32_t count = 0;
  OK(lub_phys3d_collide_mover(ctx, w, man, everything, &planes, &count));
  bool floor = false, wall = false;
  for (int32_t i = 0; i < count; ++i) {
    NEAR(planes[i].depth, 0.5f - 0.45f, 1e-3f);
    floor = floor || planes[i].normal.y > 0.99f;
    wall = wall || planes[i].normal.z > 0.99f;
  }
  CHECK(floor && wall);
}

// ---------------------------------------------------------------- mistakes

static void test_mistakes(void) {
  LubWorldRef3d w;
  LubWorldOptions3d wo = world_options(v3(0, 0, 0));
  FAILS(lub_phys3d_world(ctx, S(""), &wo, &w), "key is empty");
  wo.fixed_dt = 0;
  FAILS(lub_phys3d_world(ctx, S("x"), &wo, &w), "FixedDt");
  wo = world_options(v3(0, 0, 0));
  wo.hit_event_threshold = -1;
  FAILS(lub_phys3d_world(ctx, S("x"), &wo, &w), "HitEventThreshold");
  w = new_world(v3(0, 0, 0));
  LubBodyOptions3d bo = body_options(DYNAMIC, v3(0, 0, 0));
  LubBodyRef3d b;
  FAILS(lub_phys3d_body(ctx, w, S("b"), &bo, &b), "Begin");
  begin(w);
  bo.position.y = NAN;
  FAILS(lub_phys3d_body(ctx, w, S("b"), &bo, &b), "Position");
  bo.position.y = 0;
  bo.type = (LubPhys3dBodyType)9;
  FAILS(lub_phys3d_body(ctx, w, S("b"), &bo, &b), "Type");
  bo.type = DYNAMIC;
  OK(lub_phys3d_body(ctx, w, S("b"), &bo, &b));
  LubBodyRef3d other = body(w, "other", bo);

  LubShapeRef3d s;
  LubShapeOptions so = shape_options();
  LubShape3d form = box(1, 0, 1);
  FAILS(shape_and_find(ctx, b, S("s"), &form, &so, &s), "HalfSize");
  form = sphere(-1);
  FAILS(shape_and_find(ctx, b, S("s"), &form, &so, &s), "Radius");
  so.density = -1;
  form = sphere(1);
  FAILS(shape_and_find(ctx, b, S("s"), &form, &so, &s), "Density");
  so.density = 1;
  static const LubVec3 flat[] = {{0, 0, 0}, {1, 0, 0}, {1, 0, 1}, {0, 0, 1}};
  LubShape3d hull = {.which = LUB_SHAPE3D_HULL_SHAPE3D,
                     .of.hull_shape3d = {flat, 4, 128}};
  FAILS(shape_and_find(ctx, b, S("s"), &hull, &so, &s), "plane");
  hull.of.hull_shape3d.max_vertices = 3;
  FAILS(shape_and_find(ctx, b, S("s"), &hull, &so, &s), "4 to 128");
  hull.of.hull_shape3d.max_vertices = 129;
  FAILS(shape_and_find(ctx, b, S("s"), &hull, &so, &s), "4 to 128");
  static const int32_t wrong[] = {0, 1, 4};
  LubShape3d mesh = {.which = LUB_SHAPE3D_MESH_SHAPE3D,
                     .of.mesh_shape3d = {.positions = flat,
                                         .positions_count = 4,
                                         .indices = wrong,
                                         .indices_count = 3,
                                         .scale = {1, 1, 1}}};
  FAILS(shape_and_find(ctx, b, S("s"), &mesh, &so, &s), "Indices");
  CHECK(lub_phys3d_find_shape(ctx, b, S("s"), &s) == LUB_NONE);

  LubJointOptions3d jo = {.body_a = b,
                          .body_b = b,
                          .rest_rotation = no_turn,
                          .constraint = {60, 2},
                          .kind.which = LUB_JOINT_KIND3D_REVOLUTE_JOINT3D};
  LubJointRef3d j;
  FAILS(joint_and_find(ctx, w, S("j"), &jo, &j), "same body");
  jo.body_b = other;
  FAILS(joint_and_find(ctx, w, S("j"), &jo, &j), "Axis");
  jo.kind.of.revolute_joint3d.axis = v3(0, 0, 1);
  jo.kind.of.revolute_joint3d.has_limit = true;
  jo.kind.of.revolute_joint3d.limit = (LubJointLimit){1, -1};
  FAILS(joint_and_find(ctx, w, S("j"), &jo, &j), "limit");
  jo.kind.of.revolute_joint3d.limit = (LubJointLimit){-4, 0};
  FAILS(joint_and_find(ctx, w, S("j"), &jo, &j), "-pi to pi");
  jo.kind =
      (LubJointKind3d){.which = LUB_JOINT_KIND3D_DISTANCE_JOINT3D,
                       .of.distance_joint3d = {
                           .length = 1, .has_limit = true, .limit = {-1, 1}}};
  FAILS(joint_and_find(ctx, w, S("j"), &jo, &j), "the Lower of a distance");

  // Between Step and the next declaration of the body, what is put on it would
  // go without a word.
  step(w);
  FAILS(shape_and_find(ctx, b, S("s"), &form, &so, &s), "Begin");
  begin(w);
  FAILS(shape_and_find(ctx, b, S("s"), &form, &so, &s), "body 'b'");
  jo.body_a = body(w, "b", bo);
  FAILS(joint_and_find(ctx, w, S("j"), &jo, &j), "declare body 'other'");
}

// Step tells the digest of every call, also of one that fails.
static void test_digest(void) {
  uint64_t seen[4];
  LubWorldRef3d w = new_world(v3(0, 0, 0));
  LubStepInfo info;
  g_app.digest.enabled = true;
  for (int i = 0; i < 4; ++i) {
    g_app.digest.h = 0;
    step_and_info(ctx, i == 3 ? (LubWorldRef3d){-5} : w, i == 1 ? 0 : DT, NULL,
                  NULL, NULL, NULL, NULL, NULL, NULL, NULL, &info);
    seen[i] = g_app.digest.h;
  }
  g_app.digest.enabled = false;
  CHECK(seen[0] == seen[2] && seen[0] != seen[1]);
  CHECK(seen[3] != 0 && seen[3] != seen[0]);
}

int main(void) {
  static const struct {
    const char *name;
    void (*run)(void);
  } tests[] = {
      {"fall and rest", test_fall_and_rest},
      {"remake", test_remake},
      {"apply to world and body", test_apply_world_and_body},
      {"apply to shape", test_apply_shape},
      {"forms", test_forms},
      {"forms with lists", test_lists},
      {"distance joint", test_distance_joint},
      {"filter joint", test_filter_joint},
      {"motor joint", test_motor_joint},
      {"parallel joint", test_parallel_joint},
      {"prismatic joint", test_prismatic_joint},
      {"revolute joint", test_revolute_joint},
      {"spherical joint", test_spherical_joint},
      {"weld joint", test_weld_joint},
      {"wheel joint", test_wheel_joint},
      {"motion lock joint", test_motion_lock_joint},
      {"remake of a joint", test_joint_remake},
      {"refs and prune", test_refs_and_prune},
      {"two worlds", test_two_worlds},
      {"time", test_time},
      {"commands", test_commands},
      {"force and time", test_force_and_time},
      {"contact events", test_contact_events},
      {"events of every fixed step", test_events_of_every_step},
      {"sensor events", test_sensor_events},
      {"functions of Step", test_functions},
      {"mixing", test_mixing},
      {"an app in an app", test_app_in_app},
      {"queries", test_queries},
      {"mover at a round shape", test_mover_at_round_shape},
      {"mover in a corner", test_mover_in_corner},
      {"mistakes", test_mistakes},
      {"digest", test_digest},
  };
  phys3d_state_init(&g_app.phys3, &g_app.versions);
  ctx = lub_api_ctx(&g_app);
  for (size_t i = 0; i < sizeof(tests) / sizeof(tests[0]); ++i) {
    g_test = tests[i].name;
    tests[i].run();
    app_frame_garbage_drain(&g_app);
  }
  phys3d_state_shutdown(&g_app.phys3);
  app_frame_garbage_free(&g_app);
  if (g_failures) {
    fprintf(stderr, "phys3d smoke: %d failure(s)\n", g_failures);
    return 1;
  }
  printf("phys3d smoke OK\n");
  return 0;
}
