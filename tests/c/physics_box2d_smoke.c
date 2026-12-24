// The 2D physics of the C API (lub_phys2d_* in include/lub/lub_api.h) on an App
// that is only memory: no GPU, no window, no VM.
// The numbers that are asserted follow from the declarations: the fall of a
// body, the sag of a spring, the length that a ray has gone.
#include "api_internal.h"
#include "digest.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

static App app, other;
static LubContext *ctx;
static const char *section;
static int failures;

static void report(int line, const char *what) {
  fprintf(stderr, "FAIL %s, line %d: %s", section, line, what);
  failures++;
}

#define CHECK(cond)                                                            \
  do {                                                                         \
    if (!(cond)) {                                                             \
      report(__LINE__, #cond);                                                 \
      fprintf(stderr, "\n");                                                   \
    }                                                                          \
  } while (0)

#define NEAR(got, want, tolerance)                                             \
  do {                                                                         \
    double got_ = (double)(got), want_ = (double)(want);                       \
    if (!(fabs(got_ - want_) <= (double)(tolerance))) {                        \
      report(__LINE__, #got);                                                  \
      fprintf(stderr, " is %g, want %g\n", got_, want_);                       \
    }                                                                          \
  } while (0)

#define OK(call)                                                               \
  do {                                                                         \
    if ((call) != LUB_OK) {                                                    \
      report(__LINE__, #call);                                                 \
      fprintf(stderr, ": %s\n", lub_last_error(ctx));                          \
    }                                                                          \
  } while (0)

#define NONE(call) CHECK((call) == LUB_NONE)

// The call is refused, and the message has `text` in it.
#define REFUSED(call, text)                                                    \
  do {                                                                         \
    app.last_error[0] = '\0';                                                  \
    if ((call) != LUB_ERROR || !strstr(lub_last_error(ctx), text)) {           \
      report(__LINE__, #call);                                                 \
      fprintf(stderr, " did not say '%s' but '%s'\n", text,                    \
              lub_last_error(ctx));                                            \
    }                                                                          \
  } while (0)

#define IS(str, want) CHECK(lub_str_eq(str, want))

static const float DT = 1.0f / 60.0f;
static const float PI = 3.14159265f;
static const LubCollisionFilter ALL = {1, -1, 0};

static LubStr S(const char *s) { return lub_str_c(s); }
static LubVec2 V(float x, float y) { return (LubVec2){x, y}; }

// The declarations and Step give nothing back. The checks want the ref of what
// was declared, and the numbers of the step.
static LubStatus shape_and_find(LubContext *c, LubBodyRef2d body, LubStr key,
                                const LubShape2d *form,
                                const LubShapeOptions *options,
                                LubShapeRef2d *out) {
  LubStatus status = lub_phys2d_shape(c, body, key, form, options);
  return status == LUB_OK ? lub_phys2d_find_shape(c, body, key, out) : status;
}

static LubStatus joint_and_find(LubContext *c, LubWorldRef2d world, LubStr key,
                                const LubJointOptions2d *options,
                                LubJointRef2d *out) {
  LubStatus status = lub_phys2d_joint(c, world, key, options);
  return status == LUB_OK ? lub_phys2d_find_joint(c, world, key, out) : status;
}

static LubStatus chain_and_find(LubContext *c, LubBodyRef2d body, LubStr key,
                                const LubVec2 *points, int32_t count,
                                const LubChainOptions2d *options,
                                LubChainRef2d *out) {
  LubStatus status = lub_phys2d_chain(c, body, key, points, count, options);
  return status == LUB_OK ? lub_phys2d_find_chain(c, body, key, out) : status;
}

static LubStatus step_and_info(
    LubContext *c, LubWorldRef2d world, float dt,
    bool (*filter)(void *, const LubShapeView2d *, const LubShapeView2d *),
    void *filter_user, bool (*pre_solve)(void *, const LubContact2d *),
    void *pre_solve_user,
    float (*friction)(void *, LubMaterialValue, LubMaterialValue),
    void *friction_user,
    float (*restitution)(void *, LubMaterialValue, LubMaterialValue),
    void *restitution_user, LubStepInfo *out) {
  LubStatus status = lub_phys2d_step(
      c, world, dt, filter, filter_user, pre_solve, pre_solve_user, friction,
      friction_user, restitution, restitution_user);
  return status == LUB_OK ? lub_phys2d_step_info(c, world, out) : status;
}

// ---------------------------------------------------------- declarations
// The values that the declaration of the engine gives to what a game leaves
// out.

static LubWorldOptions2d world_options(float gravity) {
  return (LubWorldOptions2d){.gravity = {0, gravity},
                             .fixed_dt = 1.0f / 60.0f,
                             .substeps = 4,
                             .max_steps = 4,
                             .sleep = true,
                             .continuous = true,
                             .hit_event_threshold = 1};
}

static LubBodyOptions2d body_options(LubPhys2dBodyType type, float x, float y) {
  return (LubBodyOptions2d){.type = type,
                            .position = {x, y},
                            .awake = true,
                            .enabled = true,
                            .sleep = true,
                            .sleep_threshold = 0.05f,
                            .gravity_scale = 1};
}

static LubShapeOptions shape_options(void) {
  return (LubShapeOptions){.density = 1,
                           .friction = 0.6f,
                           .tag = {"", 0},
                           .material_name = {"", 0},
                           .filter = ALL};
}

static LubChainOptions2d chain_options(void) {
  return (LubChainOptions2d){.friction = 0.6f,
                             .tag = {"", 0},
                             .material_name = {"", 0},
                             .filter = ALL};
}

static LubShape2d box(float hx, float hy) {
  return (LubShape2d){.which = LUB_SHAPE2D_BOX_SHAPE2D,
                      .of.box_shape2d = {.half_size = {hx, hy}}};
}

static LubShape2d circle(float x, float y, float radius) {
  return (LubShape2d){.which = LUB_SHAPE2D_CIRCLE_SHAPE2D,
                      .of.circle_shape2d = {radius, {x, y}}};
}

static LubShape2d capsule(LubVec2 a, LubVec2 b, float radius) {
  return (LubShape2d){.which = LUB_SHAPE2D_CAPSULE_SHAPE2D,
                      .of.capsule_shape2d = {a, b, radius}};
}

static LubShape2d segment(LubVec2 a, LubVec2 b) {
  return (LubShape2d){.which = LUB_SHAPE2D_SEGMENT_SHAPE2D,
                      .of.segment_shape2d = {a, b}};
}

static LubShape2d polygon(const LubVec2 *points, int32_t count, float radius) {
  return (LubShape2d){.which = LUB_SHAPE2D_POLYGON_SHAPE2D,
                      .of.polygon_shape2d = {points, count, radius}};
}

static LubWorldRef2d declare_world(const char *key,
                                   const LubWorldOptions2d *options) {
  LubWorldRef2d world = {0};
  OK(lub_phys2d_world(ctx, S(key), options, &world));
  OK(lub_phys2d_begin(ctx, world, true));
  return world;
}

static LubWorldRef2d begin(const char *key, float gravity) {
  LubWorldOptions2d options = world_options(gravity);
  return declare_world(key, &options);
}

static LubBodyRef2d declare_body(LubWorldRef2d world, const char *key,
                                 const LubBodyOptions2d *options) {
  LubBodyRef2d body = {0};
  OK(lub_phys2d_body(ctx, world, S(key), options, &body));
  return body;
}

static LubBodyRef2d fixed_body(LubWorldRef2d world, const char *key, float x,
                               float y) {
  LubBodyOptions2d o = body_options(LUB_PHYS2D_BODY_TYPE_STATIC, x, y);
  return declare_body(world, key, &o);
}

static LubBodyRef2d moving_body(LubWorldRef2d world, const char *key, float x,
                                float y) {
  LubBodyOptions2d o = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, x, y);
  return declare_body(world, key, &o);
}

static LubShapeRef2d declare_shape(LubBodyRef2d body, const char *key,
                                   LubShape2d form,
                                   const LubShapeOptions *options) {
  LubShapeRef2d shape = {0};
  OK(shape_and_find(ctx, body, S(key), &form, options, &shape));
  return shape;
}

static LubShapeRef2d plain_shape(LubBodyRef2d body, const char *key,
                                 LubShape2d form) {
  LubShapeOptions o = shape_options();
  return declare_shape(body, key, form, &o);
}

static LubJointOptions2d joint_options(LubBodyRef2d a, LubBodyRef2d b,
                                       LubJointKind2d kind) {
  return (LubJointOptions2d){.body_a = a, .body_b = b, .kind = kind};
}

static LubJointRef2d declare_joint(LubWorldRef2d world, const char *key,
                                   const LubJointOptions2d *options) {
  LubJointRef2d joint = {0};
  OK(joint_and_find(ctx, world, S(key), options, &joint));
  return joint;
}

static void end_frame(void) { app_frame_garbage_drain(&app); }

static LubStatus step_status(LubWorldRef2d world, float dt, LubStepInfo *info) {
  return step_and_info(ctx, world, dt, NULL, NULL, NULL, NULL, NULL, NULL, NULL,
                       NULL, info);
}

static LubStepInfo step(LubWorldRef2d world, float dt) {
  LubStepInfo info = {0};
  OK(step_status(world, dt, &info));
  return info;
}

static LubBodyState2d state_of(LubBodyRef2d body) {
  LubBodyState2d state = {0};
  OK(lub_phys2d_body_state(ctx, body, &state));
  return state;
}

static LubJointInfo2d info_of(LubJointRef2d joint) {
  LubJointInfo2d info = {0};
  OK(lub_phys2d_joint_info(ctx, joint, &info));
  return info;
}

static LubShapeInfo2d shape_info(LubShapeRef2d shape) {
  LubShapeInfo2d info = {0};
  OK(lub_phys2d_shape_info(ctx, shape, &info));
  return info;
}

typedef struct Contacts {
  const LubContactEvent2d *at;
  int32_t count;
} Contacts;

static Contacts contacts(LubWorldRef2d world, LubPhys2dEventKind kind) {
  Contacts c = {0};
  OK(lub_phys2d_contacts(ctx, world, kind, &c.at, &c.count));
  return c;
}

typedef struct Sensors {
  const LubSensorEvent2d *at;
  int32_t count;
} Sensors;

static Sensors sensors(LubWorldRef2d world, LubPhys2dEventKind kind) {
  Sensors s = {0};
  OK(lub_phys2d_sensors(ctx, world, kind, &s.at, &s.count));
  return s;
}

// ----------------------------------------------------------------- tests

static void test_fall_and_rest(void) {
  section = "fall and rest";
  int32_t first = 0;
  LubBodyRef2d ball = {0};
  bool slept = false;
  for (int frame = 1; frame <= 300; ++frame) {
    LubWorldRef2d world = begin("fall", -10);
    LubBodyRef2d ground = fixed_body(world, "ground", 0, -0.5f);
    plain_shape(ground, "top", box(10, 0.5f));
    ball = moving_body(world, "ball", 0, 5);
    plain_shape(ball, "skin", circle(0, 0, 0.5f));
    LubStepInfo info = step(world, DT);
    CHECK(info.steps == 1 && !info.dropped);
    if (frame == 1)
      first = ball.id;
    CHECK(ball.id == first);
    if (frame == 30) {
      // 120 parts of 1/240 s: the velocity goes first, then the position.
      LubBodyState2d s = state_of(ball);
      NEAR(s.velocity.y, -5, 1e-3);
      NEAR(s.position.y, 5 - 10.0 / (240 * 240) * 120 * 121 / 2, 1e-3);
      CHECK(s.awake);
    }
    const LubBodyEvent2d *moves;
    int32_t count;
    OK(lub_phys2d_body_events(ctx, world, &moves, &count));
    CHECK(info.body_events == count);
    for (int32_t i = 0; i < count; ++i) {
      IS(moves[i].body, "ball");
      NEAR(moves[i].position.y, state_of(ball).position.y, 0);
      slept = slept || moves[i].fell_asleep;
    }
    end_frame();
  }
  LubBodyState2d s = state_of(ball);
  NEAR(s.position.y, 0.5, 0.01);
  NEAR(s.velocity.y, 0, 1e-3);
  CHECK(!s.awake && slept);
}

// Only the first frame of a body in motion declares `o`; what is declared
// after half a second decides whether it is made anew.
static LubBodyState2d after_change(const LubBodyOptions2d *o,
                                   const LubBodyOptions2d *changed) {
  LubBodyRef2d body = {0};
  LubWorldOptions2d options = world_options(0);
  options.version = ++app.declare_epoch & 0xffff;
  for (int frame = 0; frame < 31; ++frame) {
    LubWorldRef2d world = declare_world("remake", &options);
    body = declare_body(world, "body", frame < 30 ? o : changed);
    plain_shape(body, "skin", circle(0, 0, 0.5f));
    step(world, frame < 30 ? DT : 0);
    end_frame();
  }
  return state_of(body);
}

static void test_body_remake(void) {
  section = "a body is made anew";
  LubBodyOptions2d o = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 1, 2);
  o.velocity = V(2, 0);
  o.angular_velocity = 1;
  LubBodyState2d s = after_change(&o, &o);
  NEAR(s.position.x, 2, 1e-3); // it goes on
  NEAR(s.angle, 0.5, 1e-3);

  LubBodyOptions2d c = o;
  c.version = 1;
  NEAR(after_change(&o, &c).position.x, 1, 0);
  c = o;
  c.position.y = 7;
  NEAR(after_change(&o, &c).position.x, 1, 0);
  NEAR(after_change(&o, &c).position.y, 7, 0);
  c = o;
  c.angle = 1;
  NEAR(after_change(&o, &c).position.x, 1, 0);
  NEAR(after_change(&o, &c).angle, 1, 2e-3);
  c = o;
  c.velocity.y = 3;
  NEAR(after_change(&o, &c).position.x, 1, 0);
  NEAR(after_change(&o, &c).velocity.y, 3, 0);
  c = o;
  c.angular_velocity = 4;
  NEAR(after_change(&o, &c).position.x, 1, 0);
  NEAR(after_change(&o, &c).angular_velocity, 4, 0);
  c = o;
  c.awake = false;
  NEAR(after_change(&o, &c).position.x, 1, 0);
  CHECK(!after_change(&o, &c).awake);

  section = "a value is applied to a living body";
  c = o;
  c.type = LUB_PHYS2D_BODY_TYPE_KINEMATIC;
  c.fixed_rotation = c.bullet = true;
  c.sleep = false;
  c.sleep_threshold = 0.2f;
  c.gravity_scale = 2;
  c.linear_damping = c.angular_damping = 1;
  s = after_change(&o, &c);
  NEAR(s.position.x, 2, 1e-3);
  NEAR(s.velocity.x, 2, 1e-3);
  NEAR(s.angular_velocity, 0, 0); // fixed_rotation
  c = o;
  c.enabled = false;
  s = after_change(&o, &c);
  NEAR(s.position.x, 2, 1e-3);
  CHECK(!s.awake);
}

static LubBodyOptions2d floating_body(float x, float y) {
  LubBodyOptions2d o = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, x, y);
  o.gravity_scale = 0;
  return o;
}

// The values of a body that need a while to be seen, each changed after half a
// second.
static void test_more_body_values(void) {
  section = "more of the applied values of a body";
  LubBodyRef2d held = {0}, turning = {0}, restless = {0}, slow = {0},
               bullet = {0};
  bool restless_slept = false, slow_slept = false;
  for (int frame = 0; frame < 60; ++frame) {
    bool later = frame >= 30;
    LubWorldRef2d world = begin("more body values", -10);
    LubBodyOptions2d o = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 40);
    if (later)
      o.type = LUB_PHYS2D_BODY_TYPE_STATIC;
    held = declare_body(world, "held", &o);
    plain_shape(held, "skin", circle(0, 0, 0.5f));

    o = floating_body(10, 20);
    o.angular_velocity = 1;
    o.angular_damping = later ? 2 : 0;
    turning = declare_body(world, "turning", &o);
    plain_shape(turning, "skin", circle(0, 0, 0.5f));

    o = floating_body(20, 20);
    o.sleep = later;
    restless = declare_body(world, "restless", &o);
    plain_shape(restless, "skin", circle(0, 0, 0.5f));

    o = floating_body(30, 20);
    o.velocity = V(0.1f, 0);
    o.sleep_threshold = later ? 0.2f : 0.05f;
    slow = declare_body(world, "slow", &o);
    plain_shape(slow, "skin", circle(0, 0, 0.5f));

    // A thin wall that moves: only a bullet does not pass it.
    o = floating_body(40, 0);
    o.type = LUB_PHYS2D_BODY_TYPE_KINEMATIC;
    plain_shape(declare_body(world, "wall", &o), "side", box(0.01f, 5));
    o = floating_body(40 - 100.0f * 40 / 60 - 0.8f, 0);
    o.velocity = V(100, 0);
    o.bullet = later;
    bullet = declare_body(world, "bullet", &o);
    plain_shape(bullet, "skin", circle(0, 0, 0.1f));

    step(world, DT);
    end_frame();
    if (frame == 28)
      CHECK(state_of(restless).awake);
    if (frame == 29) {
      NEAR(state_of(held).velocity.y, -5, 1e-3);
      NEAR(state_of(turning).angular_velocity, 1, 0);
      restless_slept = !state_of(restless).awake;
      slow_slept = !state_of(slow).awake;
    }
  }
  NEAR(state_of(held).position.y, 40 - 10.0 / (240 * 240) * 120 * 121 / 2,
       1e-3);
  NEAR(state_of(turning).angular_velocity, exp(-1), 5e-3);
  CHECK(!restless_slept && !state_of(restless).awake);
  CHECK(!slow_slept && !state_of(slow).awake);
  CHECK(state_of(bullet).position.x < 40);
}

static void test_applied_body_values(void) {
  section = "what the applied values of a body do";
  LubBodyRef2d floating = {0}, falling = {0}, asleep = {0}, off = {0},
               slowed = {0};
  for (int frame = 0; frame < 60; ++frame) {
    bool later = frame >= 30;
    LubWorldRef2d world = begin("applied body", -10);
    LubBodyOptions2d o = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 0);
    o.gravity_scale = 0;
    floating = declare_body(world, "floating", &o);
    plain_shape(floating, "skin", circle(0, 0, 0.5f));
    o.position.x = 2;
    o.sleep = false;
    o.gravity_scale = later ? 0.5f : 0;
    falling = declare_body(world, "falling", &o);
    plain_shape(falling, "skin", circle(0, 0, 0.5f));
    o = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 4, 0);
    o.awake = false;
    asleep = declare_body(world, "asleep", &o);
    plain_shape(asleep, "skin", circle(0, 0, 0.5f));
    o = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 6, 0);
    o.enabled = later;
    off = declare_body(world, "off", &o);
    plain_shape(off, "skin", circle(0, 0, 0.5f));
    o = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 5);
    o.gravity_scale = 0;
    o.velocity = V(1, 0);
    o.linear_damping = later ? 2 : 0;
    slowed = declare_body(world, "slowed", &o);
    plain_shape(slowed, "skin", circle(0, 0, 0.1f));
    step(world, DT);
    end_frame();
    if (frame == 29) {
      NEAR(state_of(falling).position.y, 0, 0);
      NEAR(state_of(off).position.y, 0, 0);
      NEAR(state_of(slowed).velocity.x, 1, 0);
    }
  }
  NEAR(state_of(floating).position.y, 0, 0);
  NEAR(state_of(falling).velocity.y, -2.5, 1e-3);
  NEAR(state_of(off).velocity.y, -5, 1e-3);
  NEAR(state_of(asleep).position.y, 0, 0);
  CHECK(!state_of(asleep).awake);
  // v' = -2v for half a second
  NEAR(state_of(slowed).velocity.x, exp(-1), 5e-3);
}

// A ball rests on a plate. Gives how many contacts ended because the plate of
// the first frames was destroyed for the one declared after.
static int32_t plates_destroyed(LubShape2d form_a, const LubShapeOptions *a,
                                LubShape2d form_b, const LubShapeOptions *b) {
  int32_t ends = 0;
  LubWorldOptions2d options = world_options(-10);
  options.version = ++app.declare_epoch & 0xffff;
  for (int frame = 0; frame < 12; ++frame) {
    LubWorldRef2d world = declare_world("plate", &options);
    LubBodyRef2d plate = fixed_body(world, "plate", 0, 0);
    declare_shape(plate, "top", frame < 10 ? form_a : form_b,
                  frame < 10 ? a : b);
    LubBodyRef2d ball = moving_body(world, "ball", 0, 1);
    LubShapeOptions o = shape_options();
    o.contact_events = o.sensor_events = true;
    declare_shape(ball, "skin", circle(0, 0, 0.5f), &o);
    LubStepInfo info = step(world, DT);
    if (frame == 0)
      CHECK(info.contact_begins + info.sensor_begins == 1);
    Contacts end = contacts(world, LUB_PHYS2D_EVENT_KIND_END);
    for (int32_t i = 0; i < end.count; ++i)
      ends += !end.at[i].a.valid || !end.at[i].b.valid;
    Sensors out = sensors(world, LUB_PHYS2D_EVENT_KIND_END);
    for (int32_t i = 0; i < out.count; ++i)
      ends += !out.at[i].sensor.valid || !out.at[i].visitor.valid;
    end_frame();
  }
  return ends;
}

static void test_shape_remake(void) {
  section = "a shape is made anew";
  LubShapeOptions o = shape_options();
  CHECK(plates_destroyed(box(2, 0.5f), &o, box(2, 0.5f), &o) == 0);
  LubShapeOptions c = o;
  c.version = 1;
  CHECK(plates_destroyed(box(2, 0.5f), &o, box(2, 0.5f), &c) == 1);
  c = o;
  c.sensor = c.sensor_events = true;
  CHECK(plates_destroyed(box(2, 0.5f), &o, box(2, 0.5f), &c) == 1);
  CHECK(plates_destroyed(box(2, 0.5f), &c, box(2, 0.5f), &o) == 1);
  c = o;
  c.filter.category = 2;
  CHECK(plates_destroyed(box(2, 0.5f), &o, box(2, 0.5f), &c) == 1);
  c = o;
  c.filter.group = 3;
  CHECK(plates_destroyed(box(2, 0.5f), &o, box(2, 0.5f), &c) == 1);

  // Each form, then the same with another number, then another form.
  LubVec2 points[] = {{-2, -0.5f}, {2, -0.5f}, {2, 0.5f}, {-2, 0.5f}};
  LubVec2 moved[] = {{-2, -0.5f}, {2, -0.5f}, {2, 0.5f}, {-2, 0.4f}};
  LubShape2d turned = box(2, 0.5f);
  turned.of.box_shape2d.angle = 0.01f;
  LubShape2d forms[][2] = {
      {box(2, 0.5f), turned},
      {circle(0, 0, 0.5f), circle(0.1f, 0, 0.5f)},
      {capsule(V(-1, 0), V(1, 0), 0.5f), capsule(V(-1, 0), V(1, 0), 0.4f)},
      {segment(V(-1, 0.5f), V(1, 0.5f)), segment(V(-2, 0.5f), V(1, 0.5f))},
      {polygon(points, 4, 0), polygon(moved, 4, 0)},
  };
  int32_t count = (int32_t)SDL_arraysize(forms);
  for (int32_t i = 0; i < count; ++i) {
    LubShape2d *next = forms[(i + 1) % count];
    CHECK(plates_destroyed(forms[i][0], &o, forms[i][0], &o) == 0);
    CHECK(plates_destroyed(forms[i][0], &o, forms[i][1], &o) == 1);
    CHECK(plates_destroyed(forms[i][0], &o, next[0], &o) == 1);
  }

  section = "a value is applied to a living shape";
  c = o;
  c.density = 3;
  c.friction = 0.1f;
  c.restitution = 0.2f;
  c.material_id = 9;
  c.tag = S("tag");
  c.material_name = S("name");
  c.contact_events = c.hit_events = c.sensor_events = c.pre_solve = true;
  CHECK(plates_destroyed(box(2, 0.5f), &o, box(2, 0.5f), &c) == 0);

  LubWorldRef2d world = begin("applied shape", 0);
  LubBodyRef2d body = moving_body(world, "body", 1, 0);
  LubShapeRef2d shape = declare_shape(body, "skin", box(0.5f, 1), &o);
  LubShapeInfo2d info = shape_info(shape);
  IS(info.view.body, "body");
  IS(info.view.shape, "skin");
  IS(info.view.chain, "");
  IS(info.view.tag, "");
  CHECK(info.view.valid && info.view.material_id == 0);
  CHECK(info.kind == LUB_PHYS2D_SHAPE_KIND_BOX);
  CHECK(!info.contact_events && !info.hit_events && !info.sensor_events &&
        !info.pre_solve && !info.sensor);
  // Box2D looks 2 cm ahead of a shape.
  NEAR(info.bounds.min.x, 0.5 - 0.02, 1e-5);
  NEAR(info.bounds.max.y, 1 + 0.02, 1e-5);
  LubMassData2d mass;
  OK(lub_phys2d_mass(ctx, body, &mass));
  NEAR(mass.mass, 2, 1e-5);
  NEAR(mass.inertia, 2 * (1.0 + 4.0) / 12, 1e-5);
  NEAR(mass.center.x, 1, 0);
  NEAR(mass.local_center.x, 0, 0);

  CHECK(declare_shape(body, "skin", box(0.5f, 1), &c).id == shape.id);
  info = shape_info(shape);
  IS(info.view.tag, "tag");
  IS(info.view.material_name, "name");
  CHECK(info.view.material_id == 9);
  NEAR(info.density, 3, 0);
  NEAR(info.friction, 0.1f, 0);
  NEAR(info.restitution, 0.2f, 0);
  CHECK(info.contact_events && info.hit_events && info.sensor_events &&
        info.pre_solve);
  CHECK(info.filter.category == 1 && info.filter.mask == -1);
  OK(lub_phys2d_mass(ctx, body, &mass));
  NEAR(mass.mass, 6, 1e-5);

  LubVec2 square[] = {
      {-0.5f, -0.5f}, {0.5f, -0.5f}, {0.5f, 0.5f}, {-0.5f, 0.5f}};
  info = shape_info(plain_shape(moving_body(world, "round", 9, 0), "skin",
                                polygon(square, 4, 0.25f)));
  CHECK(info.kind == LUB_PHYS2D_SHAPE_KIND_POLYGON);
  NEAR(info.bounds.max.x, 9 + 0.5 + 0.25 + 0.02, 1e-4);

  section = "the mass that the game sets";
  OK(lub_phys2d_set_mass(ctx, body, 10, 5, V(0.25f, 0), true));
  OK(lub_phys2d_mass(ctx, body, &mass));
  NEAR(mass.mass, 6, 1e-5); // not before Step
  step(world, 0);
  end_frame();
  for (int frame = 0; frame < 2; ++frame) {
    world = begin("applied shape", 0);
    body = moving_body(world, "body", 1, 0);
    declare_shape(body, "skin", box(0.5f, 1), &c);
    step(world, DT);
    end_frame();
  }
  OK(lub_phys2d_mass(ctx, body, &mass));
  NEAR(mass.mass, 10, 0);
  NEAR(mass.inertia, 5, 0);
  NEAR(mass.local_center.x, 0.25, 0);
  NEAR(mass.center.x, 1.25, 0);
  world = begin("applied shape", 0);
  body = moving_body(world, "body", 1, 0);
  declare_shape(body, "skin", box(0.5f, 1), &o); // density 1 again
  OK(lub_phys2d_mass(ctx, body, &mass));
  NEAR(mass.mass, 2, 1e-5);
  end_frame();
}

// A box slides on the ground at 5 m/s for half a second, then the friction of
// both changes for another half.
static void slide(const char *key, float box_1, float ground_1, float box_2,
                  float ground_2, float want_1, float want_2) {
  LubBodyRef2d slider = {0};
  for (int frame = 0; frame < 60; ++frame) {
    LubWorldRef2d world = begin(key, -10);
    LubBodyRef2d ground = fixed_body(world, "ground", 0, -0.5f);
    LubShapeOptions o = shape_options();
    o.friction = frame < 30 ? ground_1 : ground_2;
    declare_shape(ground, "top", box(20, 0.5f), &o);
    LubBodyOptions2d b = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 0.5f);
    b.velocity = V(5, 0);
    slider = declare_body(world, "slider", &b);
    o.friction = frame < 30 ? box_1 : box_2;
    declare_shape(slider, "skin", box(0.5f, 0.5f), &o);
    step(world, DT);
    end_frame();
    if (frame == 29)
      NEAR(state_of(slider).velocity.x, want_1, 0.1);
  }
  NEAR(state_of(slider).velocity.x, want_2, 0.1);
}

static void test_filter(void) {
  section = "filter of a shape";
  // Two boxes in one place push each other away if they collide.
  struct {
    LubCollisionFilter a, b;
    bool collide;
  } cases[] = {
      {{1, -1, 0}, {1, -1, 0}, true},
      {{1, 2, 0}, {2, 1, 0}, true},
      {{1, 2, 0}, {1, 2, 0}, false},
      {{1, 2, 0}, {2, 2, 0}, false},
      {{1, -1, -3}, {1, -1, -3}, false},
      {{1, 2, 3}, {1, 2, 3}, true},
      {{INT64_MIN, INT64_MIN, 0}, {INT64_MIN, INT64_MIN, 0}, true},
  };
  for (size_t i = 0; i < SDL_arraysize(cases); ++i) {
    char key[32];
    snprintf(key, sizeof(key), "filter %d", (int)i);
    LubBodyRef2d b = {0};
    for (int frame = 0; frame < 10; ++frame) {
      LubWorldRef2d world = begin(key, 0);
      LubShapeOptions o = shape_options();
      o.filter = cases[i].a;
      declare_shape(fixed_body(world, "a", 0, 0), "skin", box(1, 1), &o);
      o.filter = cases[i].b;
      b = moving_body(world, "b", 1, 0);
      declare_shape(b, "skin", box(1, 1), &o);
      step(world, DT);
      end_frame();
    }
    CHECK((state_of(b).position.x != 1) == cases[i].collide);
  }
}

static void test_world_values(void) {
  section = "a value is applied to a living world";
  LubBodyRef2d rests = {0}, fast = {0};
  LubWorldOptions2d o = world_options(0);
  o.sleep = false;
  o.continuous = false;
  o.hit_event_threshold = 1000;
  for (int frame = 0; frame < 80; ++frame) {
    if (frame == 40) {
      o.sleep = o.continuous = true;
      o.hit_event_threshold = 1;
    }
    LubWorldRef2d world = declare_world("world values", &o);
    rests = moving_body(world, "rests", 50, 0);
    plain_shape(rests, "skin", circle(0, 0, 0.5f));
    plain_shape(fixed_body(world, "wall", 0, 0), "side", box(0.01f, 5));
    LubBodyOptions2d b = floating_body(-2.5f, 0);
    b.velocity = V(100, 0);
    b.version = frame >= 40;
    fast = declare_body(world, "fast", &b);
    LubShapeOptions s = shape_options();
    s.hit_events = true;
    declare_shape(fast, "skin", circle(0, 0, 0.1f), &s);
    LubStepInfo info = step(world, DT);
    if (frame < 40)
      CHECK(info.contact_hits == 0);
    if (frame == 5)
      CHECK(state_of(fast).position.x > 0);
    if (frame == 39)
      CHECK(state_of(rests).awake);
    if (frame == 45)
      CHECK(state_of(fast).position.x < 0);
    end_frame();
  }
  CHECK(!state_of(rests).awake);

  // A ball meets a wall at 10 m/s in one step: slower than the threshold, then
  // faster.
  section = "the speed of a hit";
  for (int i = 0; i < 2; ++i) {
    o = world_options(0);
    o.hit_event_threshold = i == 0 ? 11 : 9;
    int32_t hits = 0;
    for (int frame = 0; frame < 10; ++frame) {
      LubWorldRef2d world = declare_world("hit", &o);
      plain_shape(fixed_body(world, "wall", 0, 0), "side", box(0.5f, 5));
      LubBodyOptions2d b = floating_body(-1.5f, 0);
      b.velocity = V(10, 0);
      b.version = i;
      LubShapeOptions s = shape_options();
      s.hit_events = true;
      declare_shape(declare_body(world, "ball", &b), "skin", circle(0, 0, 0.5f),
                    &s);
      hits += step(world, DT).contact_hits;
      end_frame();
    }
    CHECK(hits == i);
  }
}

static void test_friction(void) {
  section = "friction";
  // The square root of the product: 0.4, so 4 m/s less each second.
  slide("friction", 0.2f, 0.8f, 0.2f, 0.8f, 3, 1);
  section = "friction changes under a body";
  slide("friction to 0", 0.2f, 0.8f, 0, 0.8f, 3, 3);
  slide("friction of the ground", 0, 0.8f, 0.8f, 0.2f, 5, 3);
}

static void test_restitution(void) {
  section = "restitution";
  // The greater one: thrown back at 0.8 of the speed.
  LubBodyRef2d ball = {0};
  for (int frame = 0; frame < 30; ++frame) {
    LubWorldRef2d world = begin("restitution", 0);
    LubBodyRef2d wall = fixed_body(world, "wall", 0, 0);
    LubShapeOptions o = shape_options();
    o.restitution = 0.8f;
    declare_shape(wall, "side", box(1, 5), &o);
    LubBodyOptions2d b = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 3, 0);
    b.velocity = V(-10, 0);
    ball = declare_body(world, "ball", &b);
    o.restitution = 0.1f;
    declare_shape(ball, "skin", circle(0, 0, 0.5f), &o);
    step(world, DT);
    end_frame();
  }
  NEAR(state_of(ball).velocity.x, 8, 0.05);
}

static void test_chain(void) {
  section = "chain";
  LubVec2 low[] = {{-10, 0}, {-5, 0}, {0, 0}, {5, 0}, {10, 0}};
  LubVec2 high[] = {{-10, 1}, {-5, 1}, {0, 1}, {5, 1}, {10, 1}};
  LubSurfaceMaterial materials[] = {{0.6f, 0, 11},
                                    {0.6f, 0, 12},
                                    {0.6f, 0, 13},
                                    {0.6f, 0, 14},
                                    {0.6f, 0, 15}};
  LubBodyRef2d ball = {0};
  LubChainRef2d chain = {0};
  float rest[3] = {0};
  for (int frame = 0; frame < 270; ++frame) {
    int part = frame / 90;
    LubWorldRef2d world = begin("chain", -10);
    LubBodyRef2d ground = fixed_body(world, "ground", 0, 0);
    LubChainOptions2d o = chain_options();
    o.version = part == 2;
    o.tag = S("path");
    // Points alone change nothing. The right side of the way is the front, so
    // the chain goes from right to left to be stood on.
    LubVec2 back[5];
    for (int i = 0; i < 5; ++i)
      back[i] = (part == 0 ? low : high)[4 - i];
    OK(chain_and_find(ctx, ground, S("floor"), back, 5, &o, &chain));
    LubBodyOptions2d b = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 1, 3);
    ball = declare_body(world, "ball", &b);
    LubShapeOptions s = shape_options();
    s.contact_events = true;
    declare_shape(ball, "skin", circle(0, 0, 0.5f), &s);
    LubStepInfo info = step(world, DT);
    if (info.contact_begins > 0) {
      Contacts c = contacts(world, LUB_PHYS2D_EVENT_KIND_BEGIN);
      IS(c.at[0].a.chain, "floor");
      IS(c.at[0].a.shape, "floor");
      IS(c.at[0].a.body, "ground");
      IS(c.at[0].a.tag, "path");
      IS(c.at[0].b.chain, "");
    }
    if (part == 2 && frame % 90 == 0) {
      // The old chain went away under the ball, or in it.
      Contacts c = contacts(world, LUB_PHYS2D_EVENT_KIND_END);
      CHECK(c.count == 1);
      if (c.count == 1) {
        IS(c.at[0].a.chain, "floor");
        IS(c.at[0].a.tag, "path");
        CHECK(!c.at[0].a.valid && c.at[0].b.valid);
      }
    }
    end_frame();
    rest[part] = state_of(ball).position.y;
  }
  NEAR(rest[0], 0.5, 0.01);
  NEAR(rest[1], 0.5, 0.01);
  CHECK(fabsf(rest[2] - 0.5f) > 0.4f);

  section = "materials of a chain";
  LubWorldRef2d world = begin("chain materials", 0);
  LubBodyRef2d body = fixed_body(world, "body", 0, 0);
  const LubShapeView2d *views;
  int32_t count;
  LubChainOptions2d o = chain_options();
  o.materials = materials;
  o.materials_count = 5;
  OK(chain_and_find(ctx, body, S("open"), low, 5, &o, &chain));
  OK(lub_phys2d_chain_segments(ctx, chain, &views, &count));
  // The end points are ghosts, and a segment has the material of its start.
  CHECK(count == 2 && views[0].material_id == 12 && views[1].material_id == 13);
  LubVec2 loop[] = {{0, 0}, {1, 0}, {1, 1}, {0, 1}};
  o.loop = true;
  o.materials_count = 4;
  OK(chain_and_find(ctx, body, S("loop"), loop, 4, &o, &chain));
  OK(lub_phys2d_chain_segments(ctx, chain, &views, &count));
  CHECK(count == 4 && views[0].material_id == 11 && views[3].material_id == 14);
  o.materials_count = 0;
  o.material_id = 21;
  o.version = 1;
  LubChainRef2d same;
  OK(chain_and_find(ctx, body, S("loop"), loop, 4, &o, &same));
  CHECK(same.id == chain.id);
  o.material_id = 22;
  OK(chain_and_find(ctx, body, S("loop"), loop, 4, &o, &chain));
  OK(lub_phys2d_chain_segments(ctx, chain, &views, &count));
  CHECK(count == 4 && views[0].material_id == 22 && views[3].material_id == 22);
  OK(lub_phys2d_body_shapes(ctx, body, &views, &count));
  CHECK(count == 6 && views[0].valid);
  o.loop = false;
  OK(chain_and_find(ctx, body, S("loop"), loop, 4, &o, &chain));
  OK(lub_phys2d_chain_segments(ctx, chain, &views, &count));
  CHECK(count == 1);
  end_frame();

  section = "filter and sensor events of a chain";
  int32_t begins[3] = {0}, hits[2] = {0};
  for (int frame = 0; frame < 6; ++frame) {
    world = begin("chain filter", 0);
    body = fixed_body(world, "body", 0, 0);
    o = chain_options();
    o.sensor_events = frame / 2 == 1;
    o.filter.category = frame >= 4 ? 4 : 2;
    OK(chain_and_find(ctx, body, S("line"), low, 5, &o, &chain));
    LubShapeOptions z = shape_options();
    z.sensor = z.sensor_events = true;
    declare_shape(moving_body(world, "zone", 2, 0), "area", box(1, 1), &z);
    begins[frame / 2] += step(world, DT).sensor_begins;
    for (int i = 0; i < 2; ++i) {
      LubRayHit2d hit;
      hits[i] += lub_phys2d_raycast(ctx, world, V(2, -3), V(0, 6),
                                    (LubCollisionFilter){1, i ? 4 : 2, 0},
                                    &hit) == LUB_OK;
    }
    end_frame();
  }
  CHECK(begins[0] == 0 && begins[1] == 1 && begins[2] == 0);
  CHECK(hits[0] == 4 && hits[1] == 2);
}

// ---------------------------------------------------------------- joints

// What a joint of `kind` does to a ball of mass 1 (inertia 0.5) that starts at
// (x, y), for some frames. Body A is the ground, at 0.
typedef struct JointRun {
  LubWorldRef2d world;
  LubBodyRef2d a, b;
  LubJointRef2d joint;
  LubJointInfo2d info;
  LubBodyState2d state;
} JointRun;

static JointRun joint_frame(const char *key, float gravity, LubVec2 at,
                            const LubJointOptions2d *options) {
  JointRun run = {0};
  run.world = begin(key, gravity);
  run.a = fixed_body(run.world, "ground", 0, 0);
  run.b = moving_body(run.world, "ball", at.x, at.y);
  LubShapeOptions o = shape_options();
  o.density = 1 / PI;
  declare_shape(run.b, "skin", circle(0, 0, 1), &o);
  LubJointOptions2d j = *options;
  j.body_a = run.a;
  j.body_b = run.b;
  run.joint = declare_joint(run.world, "joint", &j);
  step(run.world, DT);
  run.info = info_of(run.joint);
  run.state = state_of(run.b);
  end_frame();
  return run;
}

static JointRun joint_frames(const char *key, int frames, float gravity,
                             LubVec2 at, const LubJointOptions2d *options) {
  JointRun run = {0};
  for (int i = 0; i < frames; ++i)
    run = joint_frame(key, gravity, at, options);
  return run;
}

static LubJointKind2d distance_joint(float length) {
  return (LubJointKind2d){.which = LUB_JOINT_KIND2D_DISTANCE_JOINT2D,
                          .of.distance_joint2d = {.length = length}};
}

static LubJointKind2d prismatic_joint(LubVec2 axis) {
  return (LubJointKind2d){.which = LUB_JOINT_KIND2D_PRISMATIC_JOINT2D,
                          .of.prismatic_joint2d = {.axis = axis}};
}

static LubJointKind2d revolute_joint(void) {
  return (LubJointKind2d){.which = LUB_JOINT_KIND2D_REVOLUTE_JOINT2D};
}

static LubJointKind2d wheel_joint(LubVec2 axis) {
  return (LubJointKind2d){.which = LUB_JOINT_KIND2D_WHEEL_JOINT2D,
                          .of.wheel_joint2d = {.axis = axis}};
}

// How far a spring gives way to 1 kg at 10 m/s2.
static float sag(float hertz) {
  float w = 2 * PI * hertz;
  return 10 / (w * w);
}

static void test_distance_joint(void) {
  section = "distance joint";
  LubJointOptions2d o = {.kind = distance_joint(2)};
  LubDistanceJoint2d *d = &o.kind.of.distance_joint2d;
  JointRun run = joint_frames("distance", 60, -10, V(0, -2), &o);
  CHECK(run.info.view.type == LUB_PHYS2D_JOINT_TYPE_DISTANCE);
  IS(run.info.view.joint, "joint");
  IS(run.info.view.a, "ground");
  IS(run.info.view.b, "ball");
  CHECK(run.info.has_length && run.info.has_motor_force &&
        !run.info.has_angle && !run.info.has_translation &&
        !run.info.has_speed && !run.info.has_motor_torque);
  NEAR(run.info.length, 2, 1e-3);
  NEAR(run.info.force.y, 10, 0.1);
  NEAR(run.info.linear_separation, 0, 1e-3);

  // The length goes to the living joint, which pulls the ball there.
  int32_t joint = run.joint.id;
  d->length = 1.5f;
  run = joint_frames("distance", 120, -10, V(0, -2), &o);
  CHECK(run.joint.id == joint);
  NEAR(run.info.length, 1.5, 0.01);

  d->length = 2;
  d->has_spring = true;
  d->spring = (LubJointSpring){1, 1};
  run = joint_frames("distance", 300, -10, V(0, -2), &o);
  NEAR(run.info.length, 2 + sag(1), 0.01);

  // Without a spring, the limit and the motor alone hold it.
  d->has_spring = false;
  d->has_limit = true;
  d->limit = (LubJointLimit){1, 3};
  run = joint_frames("distance", 120, -10, V(0, -2), &o);
  NEAR(run.info.length, 3, 0.01);
  d->has_motor = true;
  d->motor = (LubJointMotor){-1, 100};
  run = joint_frames("distance", 60, -10, V(0, -2), &o);
  NEAR(run.info.length, 2, 0.05);
  NEAR(run.info.motor_force, -10, 0.2); // against the way that is longer
  run = joint_frames("distance", 90, -10, V(0, -2), &o);
  NEAR(run.info.length, 1, 0.01);

  // null turns them off again.
  d->has_limit = d->has_motor = false;
  run = joint_frames("distance", 120, -10, V(0, -2), &o);
  NEAR(run.info.length, 2, 0.01);
}

static void test_revolute_joint(void) {
  section = "revolute joint";
  LubJointOptions2d o = {.anchor_a = {1, 1}, .kind = revolute_joint()};
  LubRevoluteJoint2d *r = &o.kind.of.revolute_joint2d;
  r->has_motor = true;
  r->motor = (LubJointMotor){2, 100};
  JointRun run = joint_frames("revolute", 30, 0, V(1, 1), &o);
  CHECK(run.info.has_angle && run.info.has_speed && run.info.has_motor_torque &&
        !run.info.has_length && !run.info.has_translation &&
        !run.info.has_motor_force);
  NEAR(run.info.angle, 1, 0.01);
  NEAR(run.info.speed, 2, 0.01);
  NEAR(run.state.angle, 1, 0.01);
  r->has_limit = true;
  r->limit = (LubJointLimit){-0.5f, 1.5f};
  run = joint_frames("revolute", 60, 0, V(1, 1), &o);
  NEAR(run.info.angle, 1.5, 0.01);
  NEAR(run.info.motor_torque, 100, 0.5); // it still pushes
  NEAR(run.info.angular_separation, 0, 0.01);
  r->has_motor = r->has_limit = false;
  r->has_spring = true;
  r->spring = (LubJointSpring){2, 1};
  r->target_angle = -0.75f;
  run = joint_frames("revolute", 180, 0, V(1, 1), &o);
  NEAR(run.info.angle, -0.75, 0.01);
  NEAR(run.state.position.x, 1, 1e-3);
  NEAR(run.state.position.y, 1, 1e-3);

  section = "rest angle";
  // The angle is counted from the rest angle, which makes the joint anew.
  r->has_spring = false;
  o.rest_angle = 0.25f;
  run = joint_frames("rest", 1, 0, V(1, 1), &o);
  NEAR(run.info.angle, -0.25, 2e-3);
  o.rest_angle = -0.5f;
  run = joint_frames("rest", 1, 0, V(1, 1), &o);
  NEAR(run.info.angle, 0.5, 2e-3);

  section = "a motor starts with bodies at rest";
  o = (LubJointOptions2d){.kind = revolute_joint()};
  // A joint that does not change lets its bodies sleep on.
  run = joint_frames("motor starts", 75, 0, V(0, 0), &o);
  CHECK(!run.state.awake);
  r->has_motor = true;
  r->motor = (LubJointMotor){1, 100};
  run = joint_frames("motor starts", 60, 0, V(0, 0), &o);
  NEAR(run.info.angle, 1, 0.02);
}

static void test_prismatic_joint(void) {
  section = "prismatic joint";
  LubJointOptions2d o = {.kind = prismatic_joint(V(0, 2))};
  LubPrismaticJoint2d *p = &o.kind.of.prismatic_joint2d;
  p->has_motor = true;
  p->motor = (LubJointMotor){1, 100};
  JointRun run = joint_frames("prismatic", 60, -10, V(0, 0), &o);
  CHECK(run.info.has_translation && run.info.has_speed &&
        run.info.has_motor_force && !run.info.has_angle &&
        !run.info.has_length && !run.info.has_motor_torque);
  NEAR(run.info.translation, 1, 0.01);
  NEAR(run.info.speed, 1, 0.01);
  NEAR(run.info.motor_force, 10, 0.1);
  NEAR(run.state.position.y, 1, 0.01);
  NEAR(run.state.position.x, 0, 1e-3);
  // It has slid along its axis, so it is where it should be.
  NEAR(run.info.linear_separation, 0, 1e-3);
  NEAR(run.info.angular_separation, 0, 1e-3);
  p->has_limit = true;
  p->limit = (LubJointLimit){-1, 1.5f};
  run = joint_frames("prismatic", 60, -10, V(0, 0), &o);
  NEAR(run.info.translation, 1.5, 0.01);
  p->has_motor = false;
  run = joint_frames("prismatic", 120, -10, V(0, 0), &o);
  NEAR(run.info.translation, -1, 0.01);
  p->has_limit = false;
  p->has_spring = true;
  p->spring = (LubJointSpring){1, 1};
  p->target = 0.5f;
  run = joint_frames("prismatic", 300, -10, V(0, 0), &o);
  NEAR(run.info.translation, 0.5f - sag(1), 0.01);

  section = "the axis turns with body A";
  // Another axis makes the joint anew.
  o.kind = prismatic_joint(V(3, 4));
  p->has_motor = true;
  p->motor = (LubJointMotor){1, 100};
  run = joint_frames("axis", 60, 0, V(0, 0), &o);
  NEAR(run.state.position.x, 0.6, 0.01);
  NEAR(run.state.position.y, 0.8, 0.01);
}

static void test_wheel_joint(void) {
  section = "wheel joint";
  LubJointOptions2d o = {.kind = wheel_joint(V(0, 1))};
  LubWheelJoint2d *w = &o.kind.of.wheel_joint2d;
  w->has_spring = true;
  w->spring = (LubJointSpring){2, 1};
  w->has_motor = true;
  w->motor = (LubJointMotor){3, 100};
  JointRun run = joint_frames("wheel", 180, -10, V(0, 0), &o);
  CHECK(run.info.has_motor_torque && !run.info.has_angle &&
        !run.info.has_translation && !run.info.has_length &&
        !run.info.has_motor_force);
  NEAR(run.state.position.y, -sag(2), 0.01);
  NEAR(run.state.position.x, 0, 1e-3);
  NEAR(run.state.angular_velocity, 3, 0.01);
  NEAR(run.info.linear_separation, 0, 1e-3);
  // Damped five times too much, it creeps there with a time of 2 * 5 / (2 pi
  // 2).
  w->spring.damping_ratio = 5;
  run = joint_frames("wheel damping", 48, -10, V(0, 0), &o);
  NEAR(run.state.position.y / -sag(2), 1 - exp(-1), 0.05);
  w->has_spring = w->has_motor = false;
  w->has_limit = true;
  w->limit = (LubJointLimit){-0.5f, 0.5f};
  run = joint_frames("wheel", 120, -10, V(0, 0), &o);
  NEAR(run.state.position.y, -0.5, 0.01);
}

static void test_weld_joint(void) {
  section = "weld joint";
  LubJointOptions2d o = {.anchor_a = {2, 0},
                         .kind = {.which = LUB_JOINT_KIND2D_WELD_JOINT2D}};
  JointRun run = joint_frames("weld", 120, -10, V(2, 0), &o);
  NEAR(run.state.position.y, 0, 0.01);
  NEAR(run.state.angle, 0, 0.01);
  CHECK(!run.info.has_angle && !run.info.has_length &&
        !run.info.has_translation && !run.info.has_speed &&
        !run.info.has_motor_force && !run.info.has_motor_torque);
  LubWeldJoint2d *w = &o.kind.of.weld_joint2d;
  w->has_linear_spring = true;
  w->linear_spring = (LubJointSpring){1, 1};
  run = joint_frames("weld", 300, -10, V(2, 0), &o);
  NEAR(run.state.position.y, -sag(1), 0.01);
  NEAR(run.state.angle, 0, 0.01);
  w->has_linear_spring = false;
  w->has_angular_spring = true;
  w->angular_spring = (LubJointSpring){1, 1};
  for (int frame = 0; frame < 300; ++frame) {
    if (frame > 0)
      OK(lub_phys2d_add_torque(ctx, run.b, 2, true));
    run = joint_frame("weld angle", 0, V(2, 0), &o);
  }
  // The inertia of the ball is 0.5.
  NEAR(run.state.angle, sag(1) / 10 * 2 / 0.5f, 0.01);

  section = "separation of a joint with a rest angle";
  w->has_angular_spring = false;
  o.rest_angle = 0.5f;
  run = joint_frames("weld rest", 60, 0, V(2, 0), &o);
  NEAR(run.state.angle, 0.5, 0.01);
  NEAR(run.info.angular_separation, 0, 0.01);
}

static void test_motor_joint(void) {
  section = "motor joint";
  LubJointOptions2d o = {.kind = {.which = LUB_JOINT_KIND2D_MOTOR_JOINT2D}};
  LubMotorJoint2d *m = &o.kind.of.motor_joint2d;
  m->velocity = V(0.5f, 0);
  m->max_force = 50;
  m->angular_velocity = 1;
  m->max_torque = 50;
  JointRun run = joint_frames("motor", 60, 0, V(-2, 1), &o);
  NEAR(run.state.position.x, -1.5, 0.02);
  NEAR(run.state.velocity.x, 0.5, 0.01);
  NEAR(run.state.angle, 1, 0.02);
  // The springs bring it to the anchor and to the rest angle.
  *m = (LubMotorJoint2d){.linear_spring = {4, 1},
                         .angular_spring = {4, 1},
                         .max_spring_force = 1000,
                         .max_spring_torque = 1000};
  run = joint_frames("motor", 180, 0, V(-2, 1), &o);
  NEAR(run.state.position.x, 0, 0.01);
  NEAR(run.state.position.y, 0, 0.01);
  NEAR(run.state.angle, 0, 0.01);
  // Without a limit of the force there is none.
  m->max_spring_force = 0;
  run = joint_frames("motor without force", 60, 0, V(-2, 1), &o);
  NEAR(run.state.position.x, -2, 1e-3);
}

static void test_filter_joint(void) {
  section = "filter joint";
  for (int joined = 0; joined < 2; ++joined) {
    LubBodyRef2d a = {0}, b = {0};
    const char *key = joined ? "filter joint" : "no filter joint";
    for (int frame = 0; frame < 60; ++frame) {
      LubWorldRef2d world = begin(key, 0);
      a = moving_body(world, "a", 0, 0);
      plain_shape(a, "skin", box(0.5f, 0.5f));
      b = moving_body(world, "b", 0.5f, 0);
      plain_shape(b, "skin", box(0.5f, 0.5f));
      LubJointOptions2d o = joint_options(
          a, b, (LubJointKind2d){.which = LUB_JOINT_KIND2D_FILTER_JOINT2D});
      o.collide_connected = true; // does not make sense for this one
      if (joined)
        declare_joint(world, "joint", &o);
      step(world, DT);
      end_frame();
    }
    float apart = state_of(b).position.x - state_of(a).position.x;
    if (joined)
      NEAR(apart, 0.5, 1e-3);
    else
      CHECK(apart > 0.9f);
  }

  section = "collide connected";
  // Two boxes on one hinge push each other apart only if they may.
  for (int collide = 0; collide < 2; ++collide) {
    LubBodyRef2d b = {0};
    const char *key = collide ? "collide connected" : "do not collide";
    for (int frame = 0; frame < 30; ++frame) {
      LubWorldRef2d world = begin(key, 0);
      LubBodyRef2d a = fixed_body(world, "a", 0, 0);
      plain_shape(a, "skin", box(0.5f, 0.5f));
      b = moving_body(world, "b", 0.5f, 0);
      plain_shape(b, "skin", box(0.5f, 0.5f));
      LubJointOptions2d o = joint_options(a, b, prismatic_joint(V(1, 0)));
      o.collide_connected = collide != 0;
      declare_joint(world, "joint", &o);
      step(world, DT);
      end_frame();
    }
    CHECK((state_of(b).position.x > 0.6f) == (collide != 0));
  }
}

static void test_joint_remake(void) {
  section = "a joint is made anew";
  // A joint that holds a weight has a force until it is made anew.
  for (int change = 0; change < 10; ++change) {
    LubJointOptions2d o = {.kind = distance_joint(2)};
    char key[32];
    snprintf(key, sizeof(key), "joint remake %d", change);
    joint_frames(key, 60, -10, V(0, -2), &o);
    bool anew = change >= 4;
    LubDistanceJoint2d *d = &o.kind.of.distance_joint2d;
    switch (change) {
    case 0:
      break;
    case 1:
      d->has_limit = true;
      d->limit = (LubJointLimit){1, 3};
      break;
    case 2:
      d->has_motor = true;
      d->motor = (LubJointMotor){1, 1};
      break;
    case 3:
      d->has_spring = true;
      d->spring = (LubJointSpring){5, 1};
      break;
    case 4:
      o.version = 1;
      break;
    case 5:
      o.anchor_a = V(0.1f, 0);
      break;
    case 6:
      o.anchor_b = V(0.1f, 0);
      break;
    case 7:
      o.rest_angle = 0.1f;
      break;
    case 8:
      o.collide_connected = true;
      break;
    case 9:
      o.kind = revolute_joint();
      break;
    }
    LubWorldRef2d world = begin(key, -10);
    o.body_a = fixed_body(world, "ground", 0, 0);
    o.body_b = moving_body(world, "ball", 0, -2);
    LubJointInfo2d info = info_of(declare_joint(world, "joint", &o));
    NEAR(info.force.y, anew ? 0 : 10, 0.1);
    end_frame();
  }
}

// ------------------------------------------------------------------ refs

static void test_refs(void) {
  section = "refs";
  LubWorldRef2d world = begin("refs", 0);
  LubBodyRef2d a = moving_body(world, "a", 0, 0);
  LubBodyRef2d b = moving_body(world, "b", 5, 0);
  LubShapeRef2d skin = plain_shape(a, "skin", circle(0, 0, 0.5f));
  LubVec2 line[] = {{0, 5}, {1, 5}, {2, 5}, {3, 5}};
  LubChainOptions2d chain_o = chain_options();
  LubChainRef2d chain;
  OK(chain_and_find(ctx, a, S("line"), line, 4, &chain_o, &chain));
  LubJointOptions2d o = joint_options(a, b, distance_joint(5));
  LubJointRef2d joint = declare_joint(world, "joint", &o);
  LubBodyRef2d found_body;
  LubShapeRef2d found_shape;
  LubJointRef2d found_joint;
  OK(lub_phys2d_find_body(ctx, world, S("a"), &found_body));
  OK(lub_phys2d_find_shape(ctx, a, S("skin"), &found_shape));
  OK(lub_phys2d_find_joint(ctx, world, S("joint"), &found_joint));
  CHECK(found_body.id == a.id && found_shape.id == skin.id &&
        found_joint.id == joint.id);
  NONE(lub_phys2d_find_body(ctx, world, S("c"), &found_body));
  NONE(lub_phys2d_find_shape(ctx, b, S("skin"), &found_shape));
  NONE(lub_phys2d_find_joint(ctx, world, S("a"), &found_joint));
  const LubJointView2d *joints;
  int32_t count;
  OK(lub_phys2d_body_joints(ctx, b, &joints, &count));
  CHECK(count == 1);
  IS(joints[0].joint, "joint");

  // The body is made anew: its ref stays, those of what was on it do not.
  LubBodyOptions2d changed = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 1, 0);
  CHECK(declare_body(world, "a", &changed).id == a.id);
  LubShapeInfo2d shape_i;
  LubJointInfo2d joint_i;
  LubBodyState2d s;
  const LubShapeView2d *views;
  NEAR(state_of(a).position.x, 1, 0);
  REFUSED(lub_phys2d_shape_info(ctx, skin, &shape_i), "phys2d.shape_info: the");
  REFUSED(lub_phys2d_joint_info(ctx, joint, &joint_i), "gone");
  REFUSED(lub_phys2d_chain_segments(ctx, chain, &views, &count), "gone");
  NONE(lub_phys2d_find_shape(ctx, a, S("skin"), &found_shape));
  NONE(lub_phys2d_find_joint(ctx, world, S("joint"), &found_joint));
  CHECK(plain_shape(a, "skin", circle(0, 0, 0.5f)).id != skin.id);

  // Nothing is a ref of nothing, and a ref is of one kind.
  REFUSED(lub_phys2d_body_state(ctx, (LubBodyRef2d){0}, &s), "gone");
  REFUSED(lub_phys2d_body_state(ctx, (LubBodyRef2d){world.id}, &s), "gone");
  REFUSED(lub_phys2d_body_state(ctx, (LubBodyRef2d){1 << 20}, &s), "gone");
  REFUSED(lub_phys2d_body_state(ctx, (LubBodyRef2d){-1}, &s), "gone");
  REFUSED(lub_phys2d_begin(ctx, (LubWorldRef2d){a.id}, true), "gone");
  REFUSED(lub_phys2d_add_force(ctx, (LubBodyRef2d){0}, V(1, 0), true), "gone");
  end_frame();
}

static void test_prune(void) {
  section = "prune";
  LubWorldRef2d world = begin("prune", 0);
  LubBodyRef2d stays = moving_body(world, "stays", 0, 0);
  LubShapeRef2d one = plain_shape(stays, "one", circle(0, 0, 0.5f));
  LubShapeRef2d two = plain_shape(stays, "two", circle(1, 0, 0.5f));
  LubBodyRef2d goes = moving_body(world, "goes", 5, 0);
  LubShapeRef2d skin = plain_shape(goes, "skin", circle(0, 0, 0.5f));
  LubJointOptions2d o = joint_options(stays, goes, distance_joint(5));
  LubJointRef2d joint = declare_joint(world, "joint", &o);
  step(world, DT);
  end_frame();

  // Without prune they stay, and take what is new as if they were declared.
  OK(lub_phys2d_begin(ctx, world, false));
  plain_shape(stays, "new", circle(2, 0, 0.5f));
  LubVec2 line[] = {{0, 5}, {1, 5}, {2, 5}, {3, 5}};
  LubChainOptions2d chain_o = chain_options();
  LubChainRef2d chain;
  OK(chain_and_find(ctx, stays, S("new line"), line, 4, &chain_o, &chain));
  o.collide_connected = true;
  declare_joint(world, "new joint", &o);
  step(world, DT);
  LubBodyState2d s;
  LubShapeInfo2d i;
  LubJointInfo2d j;
  LubPhysicsCounters c;
  OK(lub_phys2d_body_state(ctx, goes, &s));
  OK(lub_phys2d_joint_info(ctx, joint, &j));
  OK(lub_phys2d_counters(ctx, world, &c));
  CHECK(c.bodies == 2 && c.shapes == 5 && c.joints == 2);
  end_frame();

  world = begin("prune", 0);
  moving_body(world, "stays", 0, 0);
  plain_shape(stays, "one", circle(0, 0, 0.5f));
  OK(lub_phys2d_body_state(ctx, goes, &s)); // not before Step
  step(world, 0);
  REFUSED(lub_phys2d_body_state(ctx, goes, &s), "gone");
  REFUSED(lub_phys2d_shape_info(ctx, skin, &i), "gone");
  REFUSED(lub_phys2d_shape_info(ctx, two, &i), "gone");
  REFUSED(lub_phys2d_joint_info(ctx, joint, &j), "gone");
  OK(lub_phys2d_shape_info(ctx, one, &i));
  OK(lub_phys2d_counters(ctx, world, &c));
  CHECK(c.bodies == 1 && c.shapes == 1 && c.joints == 0);
  end_frame();

  // A joint and a chain can go alone.
  for (int frame = 0; frame < 2; ++frame) {
    world = begin("prune", 0);
    moving_body(world, "stays", 0, 0);
    plain_shape(stays, "one", circle(0, 0, 0.5f));
    goes = moving_body(world, "other", 5, 0);
    if (frame == 0) {
      OK(chain_and_find(ctx, stays, S("line"), line, 4, &chain_o, &chain));
      o = joint_options(stays, goes, distance_joint(5));
      joint = declare_joint(world, "joint", &o);
    }
    step(world, 0);
    end_frame();
  }
  const LubShapeView2d *views;
  int32_t count;
  REFUSED(lub_phys2d_joint_info(ctx, joint, &j), "gone");
  REFUSED(lub_phys2d_chain_segments(ctx, chain, &views, &count), "gone");
  OK(lub_phys2d_body_state(ctx, goes, &s));

  // A Step without Begin keeps what was declared.
  step(world, DT);
  OK(lub_phys2d_body_state(ctx, stays, &s));
  LubBodyOptions2d b = body_options(LUB_PHYS2D_BODY_TYPE_STATIC, 0, 0);
  REFUSED(lub_phys2d_body(ctx, world, S("late"), &b, &goes), "Begin");
  end_frame();
}

static void test_two_worlds(void) {
  section = "two worlds";
  LubBodyRef2d up = {0}, down = {0};
  LubWorldRef2d a = {0}, b = {0};
  for (int frame = 0; frame < 30; ++frame) {
    a = begin("world a", 10);
    b = begin("world b", -10);
    up = moving_body(a, "body", 0, 0);
    down = moving_body(b, "body", 0, 0);
    plain_shape(up, "skin", circle(0, 0, 0.5f));
    plain_shape(down, "skin", circle(0, 0, 0.5f));
    step(a, DT);
    step(b, DT);
    end_frame();
  }
  CHECK(a.id != b.id && up.id != down.id);
  NEAR(state_of(up).velocity.y, 5, 1e-3);
  NEAR(state_of(down).velocity.y, -5, 1e-3);
  LubJointOptions2d o = joint_options(up, down, distance_joint(1));
  LubJointRef2d joint;
  a = begin("world a", 10);
  moving_body(a, "body", 0, 0);
  REFUSED(joint_and_find(ctx, a, S("joint"), &o, &joint), "another world");

  // Another version makes the world anew with nothing in it.
  LubBodyRef2d other = moving_body(a, "other", 5, 0);
  o = joint_options(up, other, distance_joint(5));
  joint = declare_joint(a, "joint", &o);
  LubWorldOptions2d options = world_options(10);
  options.version = 1;
  LubWorldRef2d anew = declare_world("world a", &options);
  LubBodyState2d s;
  CHECK(anew.id == a.id);
  REFUSED(lub_phys2d_body_state(ctx, up, &s), "gone");
  LubJointInfo2d joint_i;
  REFUSED(lub_phys2d_joint_info(ctx, joint, &joint_i), "gone");
  NONE(lub_phys2d_find_joint(ctx, anew, S("joint"), &joint));
  OK(lub_phys2d_body_state(ctx, down, &s));
  LubPhysicsCounters c;
  OK(lub_phys2d_counters(ctx, anew, &c));
  CHECK(c.bodies == 0);
  LubStepInfo last;
  OK(lub_phys2d_step_info(ctx, b, &last));
  CHECK(last.steps == 1);
  OK(lub_phys2d_step_info(ctx, anew, &last)); // without a Step yet
  CHECK(last.steps == 0 && last.body_events == 0);
  end_frame();
}

// ------------------------------------------------------------------ time

static void test_time(void) {
  section = "time";
  LubWorldOptions2d o = world_options(-10);
  o.fixed_dt = 1.0f / 50.0f;
  o.max_steps = 2;
  o.substeps = 3;
  LubWorldRef2d world = declare_world("time", &o);
  LubStepInfo info = step(world, 0.01f);
  CHECK(info.steps == 0);
  NEAR(info.alpha, 0.5, 1e-4);
  LubWorldInfo2d w;
  OK(lub_phys2d_world_info(ctx, world, &w));
  NEAR(w.accumulator, 0.01, 1e-6);
  NEAR(w.gravity.y, -10, 0);
  NEAR(w.fixed_dt, 0.02f, 0);
  CHECK(w.substeps == 3 && w.max_steps == 2 && w.awake_bodies == 0);
  info = step(world, 0.015f);
  CHECK(info.steps == 1 && !info.dropped);
  NEAR(info.alpha, 0.25, 1e-3);
  info = step(world, 1);
  CHECK(info.steps == 2 && info.dropped);
  NEAR(info.alpha, 0, 0);
  CHECK(step(world, -1).steps == 0);

  // Ten parts of 1/60 are one step, though their sum is a little less.
  o = world_options(0);
  world = declare_world("parts", &o);
  for (int i = 1; i <= 10; ++i) {
    info = step(world, DT / 10);
    CHECK(info.steps == (i == 10));
  }
  CHECK(info.alpha == 0);
  OK(lub_phys2d_world_info(ctx, world, &w));
  CHECK(w.accumulator == 0);
  end_frame();
}

// -------------------------------------------------------------- commands

static LubBodyRef2d command_body(const char *key, LubPhys2dBodyType type,
                                 LubWorldRef2d *world) {
  *world = begin(key, 0);
  LubBodyOptions2d o = body_options(type, 0, 0);
  LubBodyRef2d body = declare_body(*world, "body", &o);
  LubShapeOptions s = shape_options();
  s.density = 2 / PI; // mass 2, inertia 1
  declare_shape(body, "skin", circle(0, 0, 1), &s);
  return body;
}

static void test_commands(void) {
  section = "commands";
  LubPhys2dBodyType dynamic = LUB_PHYS2D_BODY_TYPE_DYNAMIC;
  LubWorldRef2d w;
  LubBodyRef2d b = command_body("force", dynamic, &w);
  OK(lub_phys2d_add_force(ctx, b, V(120, 0), true));
  NEAR(state_of(b).velocity.x, 0, 0); // waits for Step
  step(w, DT);
  NEAR(state_of(b).velocity.x, 1, 1e-4);
  step(w, DT);
  NEAR(state_of(b).velocity.x, 1, 1e-4); // once

  // 2 N on 2 kg for a second, however long a frame is.
  const int rates[] = {30, 60, 90, 240};
  for (size_t i = 0; i < SDL_arraysize(rates); ++i) {
    char key[16];
    SDL_snprintf(key, sizeof(key), "force %d", rates[i]);
    b = command_body(key, dynamic, &w);
    for (int k = 0; k < rates[i]; ++k) {
      OK(lub_phys2d_add_force(ctx, b, V(2, 0), true));
      step(w, 1.0f / (float)rates[i]);
    }
    NEAR(state_of(b).velocity.x, 1, 0.02);
  }
  // Time that is dropped takes the force with it: MaxSteps is 4.
  b = command_body("force too long", dynamic, &w);
  OK(lub_phys2d_add_force(ctx, b, V(120, 0), true));
  step(w, 100);
  NEAR(state_of(b).velocity.x, 4, 1e-3);

  b = command_body("force at", dynamic, &w);
  OK(lub_phys2d_add_force_at(ctx, b, V(120, 0), V(0, 0.5f), true));
  step(w, DT);
  NEAR(state_of(b).velocity.x, 1, 1e-4);
  NEAR(state_of(b).angular_velocity, -1, 1e-4);

  b = command_body("impulse", dynamic, &w);
  OK(lub_phys2d_add_impulse(ctx, b, V(0, 6), true));
  step(w, 0);
  NEAR(state_of(b).velocity.y, 3, 1e-5);

  b = command_body("impulse at", dynamic, &w);
  OK(lub_phys2d_add_impulse_at(ctx, b, V(0, 6), V(0.5f, 0), true));
  step(w, 0);
  NEAR(state_of(b).velocity.y, 3, 1e-5);
  NEAR(state_of(b).angular_velocity, 3, 1e-5);

  b = command_body("torque", dynamic, &w);
  OK(lub_phys2d_add_torque(ctx, b, 60, true));
  step(w, DT);
  NEAR(state_of(b).angular_velocity, 1, 1e-4);

  b = command_body("angular impulse", dynamic, &w);
  OK(lub_phys2d_add_angular_impulse(ctx, b, 2, true));
  step(w, 0);
  NEAR(state_of(b).angular_velocity, 2, 1e-5);

  b = command_body("velocity", dynamic, &w);
  OK(lub_phys2d_set_velocity(ctx, b, V(1, 2), 3, true));
  step(w, 0);
  NEAR(state_of(b).velocity.x, 1, 0);
  NEAR(state_of(b).velocity.y, 2, 0);
  NEAR(state_of(b).angular_velocity, 3, 0);
  LubVec2 v;
  OK(lub_phys2d_velocity_at(ctx, b, V(0, 1), &v));
  NEAR(v.x, 1 - 3, 1e-5);
  NEAR(v.y, 2, 1e-5);

  b = command_body("teleport", dynamic, &w);
  OK(lub_phys2d_teleport(ctx, b, V(3, 4), PI / 2, true));
  step(w, 0);
  NEAR(state_of(b).position.x, 3, 0);
  NEAR(state_of(b).angle, PI / 2, 1e-3);
  OK(lub_phys2d_world_point(ctx, b, V(1, 0), &v));
  NEAR(v.x, 3, 1e-3);
  NEAR(v.y, 5, 1e-3);
  OK(lub_phys2d_local_point(ctx, b, v, &v));
  NEAR(v.x, 1, 1e-5);
  NEAR(v.y, 0, 1e-5);

  b = command_body("target", LUB_PHYS2D_BODY_TYPE_KINEMATIC, &w);
  OK(lub_phys2d_set_target(ctx, b, V(1, 2), 0.5f, 0.5f, true));
  for (int i = 0; i < 30; ++i)
    step(w, DT);
  NEAR(state_of(b).position.x, 1, 1e-3);
  NEAR(state_of(b).position.y, 2, 1e-3);
  NEAR(state_of(b).angle, 0.5, 2e-3);
  REFUSED(lub_phys2d_set_target(ctx, b, V(1, 2), 0, 0, true), "seconds");
  end_frame();

  section = "gravity wakes";
  w = begin("gravity wakes", -10);
  LubBodyOptions2d floats = body_options(dynamic, 0, 0);
  floats.gravity_scale = 0;
  plain_shape(declare_body(w, "body", &floats), "skin", circle(0, 0, 1));
  for (int i = 0; i < 60; ++i)
    step(w, DT);
  OK(lub_phys2d_begin(ctx, w, false));
  b = declare_body(w, "body", &floats);
  CHECK(!state_of(b).awake);
  floats.gravity_scale = 1;
  CHECK(state_of(declare_body(w, "body", &floats)).awake);
  end_frame();

  section = "a body that is asleep";
  for (int wake = 0; wake < 2; ++wake) {
    b = command_body(wake ? "wake" : "sleep on", dynamic, &w);
    for (int i = 0; i < 60; ++i)
      step(w, DT);
    CHECK(!state_of(b).awake);
    OK(lub_phys2d_add_force(ctx, b, V(10, 0), wake != 0));
    OK(lub_phys2d_add_impulse(ctx, b, V(10, 0), wake != 0));
    OK(lub_phys2d_set_velocity(ctx, b, V(1, 0), 0, wake != 0));
    step(w, DT);
    CHECK(state_of(b).awake == (wake != 0));
    CHECK((state_of(b).position.x > 0) == (wake != 0));
    end_frame();
    for (int i = 0; i < 60; ++i) {
      if (i == 0)
        OK(lub_phys2d_set_velocity(ctx, b, V(0, 0), 0, true));
      step(w, DT);
    }
    CHECK(!state_of(b).awake);
    OK(lub_phys2d_teleport(ctx, b, V(9, 0), 0, wake != 0));
    step(w, DT);
    NEAR(state_of(b).position.x, 9, 0);
    CHECK(state_of(b).awake == (wake != 0));
    end_frame();
  }

  section = "commands for a body that is made anew";
  b = command_body("anew", dynamic, &w);
  OK(lub_phys2d_set_velocity(ctx, b, V(1, 0), 0, true));
  LubBodyOptions2d o = body_options(dynamic, 0, 0);
  o.version = 1;
  declare_body(w, "body", &o);
  step(w, 0);
  NEAR(state_of(b).velocity.x, 0, 0);
  w = begin("anew", 0);
  OK(lub_phys2d_set_velocity(ctx, b, V(1, 0), 0, true));
  step(w, 0); // pruned
  LubBodyState2d s;
  REFUSED(lub_phys2d_body_state(ctx, b, &s), "gone");
  end_frame();

  section = "explode";
  // A circle meets the blast with its width, and all of it is in the radius.
  b = command_body("explode", dynamic, &w);
  OK(lub_phys2d_explode(ctx, w, V(-3, 0), 5, 0, 1, -1));
  NEAR(state_of(b).velocity.x, 0, 0);
  step(w, 0);
  CHECK(state_of(b).velocity.x > 0.1f);
  NEAR(state_of(b).velocity.y, 0, 1e-4);
  // The ball begins 2 m from the blast, which reaches 1 m and fades in 2 m.
  for (int i = 0; i < 2; ++i) {
    b = command_body(i ? "explode far" : "explode short", dynamic, &w);
    OK(lub_phys2d_explode(ctx, w, V(-3, 0), 1, i ? 2 : 0.5f, 1, -1));
    step(w, 0);
    CHECK((state_of(b).velocity.x > 0) == (i != 0));
  }
  b = command_body("explode others", dynamic, &w);
  OK(lub_phys2d_explode(ctx, w, V(-3, 0), 5, 0, 1, 2));
  step(w, 0);
  NEAR(state_of(b).velocity.x, 0, 0);
  end_frame();
}

// --------------------------------------------------------------- queries

static void test_queries(void) {
  section = "queries";
  LubWorldRef2d world = begin("queries", 0);
  // Three walls of 1 m, the nearest one declared last.
  const char *keys[] = {"far", "middle", "near"};
  LubShapeRef2d wall = {0};
  for (int i = 0; i < 3; ++i) {
    LubBodyRef2d b = fixed_body(world, keys[i], 9 - 3 * (float)i, 0);
    LubShapeOptions o = shape_options();
    o.filter.category = 1 << i;
    o.tag = S("wall");
    wall = declare_shape(b, "side", box(0.5f, 2), &o);
  }
  LubRayHit2d hit;
  OK(lub_phys2d_raycast(ctx, world, V(0, 1), V(10, 0), ALL, &hit));
  IS(hit.shape.body, "near");
  IS(hit.shape.shape, "side");
  IS(hit.shape.tag, "wall");
  NEAR(hit.fraction, 0.25, 1e-5);
  NEAR(hit.point.x, 2.5, 1e-5);
  NEAR(hit.point.y, 1, 1e-5);
  NEAR(hit.normal.x, -1, 1e-5);
  LubCollisionFilter only = {1, 3, 0};
  OK(lub_phys2d_raycast(ctx, world, V(0, 1), V(10, 0), only, &hit));
  IS(hit.shape.body, "middle");
  NONE(lub_phys2d_raycast(ctx, world, V(0, 1), V(2, 0), ALL, &hit));
  NONE(lub_phys2d_raycast(ctx, world, V(0, 1), V(-10, 0), ALL, &hit));
  REFUSED(lub_phys2d_raycast(ctx, world, V(0, 1), V(0, 0), ALL, &hit),
          "translation");

  const LubRayHit2d *hits;
  int32_t count;
  OK(lub_phys2d_raycast_all(ctx, world, V(0, 1), V(10, 0), ALL, &hits, &count));
  CHECK(count == 3);
  for (int32_t i = 0; i < count && i < 3; ++i) {
    IS(hits[i].shape.body, keys[2 - i]);
    NEAR(hits[i].fraction, 0.25 + 0.3 * i, 1e-5);
  }
  OK(lub_phys2d_raycast_all(ctx, world, V(0, 9), V(10, 0), ALL, &hits, &count));
  CHECK(count == 0);
  // The category of a query has to be in the mask of the shape.
  LubShapeOptions picky = shape_options();
  picky.filter.mask = 2;
  declare_shape(fixed_body(world, "picky", 5, 30), "side", box(1, 1), &picky);
  NONE(lub_phys2d_raycast(ctx, world, V(0, 30), V(10, 0), ALL, &hit));
  OK(lub_phys2d_raycast(ctx, world, V(0, 30), V(10, 0),
                        (LubCollisionFilter){2, -1, 0}, &hit));

  // Every form with its right side at 0.5.
  LubVec2 points[] = {
      {-0.5f, -0.5f}, {0.5f, -0.5f}, {0.5f, 0.5f}, {-0.5f, 0.5f}};
  LubShape2d forms[] = {
      box(0.5f, 0.5f),
      circle(0, 0, 0.5f),
      capsule(V(0, -0.2f), V(0, 0.2f), 0.5f),
      segment(V(0.5f, -0.5f), V(0.5f, 0.5f)),
      polygon(points, 4, 0),
  };
  for (size_t i = 0; i < SDL_arraysize(forms); ++i) {
    OK(lub_phys2d_shape_cast(ctx, world, &forms[i], V(10, 0), ALL, &hit));
    IS(hit.shape.body, "near");
    NEAR(hit.fraction, 0.2, 2e-3);
    NEAR(hit.point.x, 2.5, 0.01);
    NEAR(hit.normal.x, -1, 1e-3);
    OK(lub_phys2d_shape_cast_all(ctx, world, &forms[i], V(10, 0), ALL, &hits,
                                 &count));
    CHECK(count == 3);
    if (count == 3) {
      IS(hits[2].shape.body, "far");
      NEAR(hits[2].fraction, 0.8, 2e-3);
    }
    NONE(lub_phys2d_shape_cast(ctx, world, &forms[i], V(-10, 0), ALL, &hit));
  }
  // The place and the turn of a form are its own.
  LubShape2d moved = box(1, 0.5f);
  moved.of.box_shape2d.center = V(1, 0);
  moved.of.box_shape2d.angle = PI / 2;
  OK(lub_phys2d_shape_cast(ctx, world, &moved, V(10, 0), ALL, &hit));
  NEAR(hit.fraction, 0.1, 2e-3);

  const LubShapeView2d *views;
  LubBounds2d area = {{2, -1}, {7, 1}};
  OK(lub_phys2d_overlap_bounds(ctx, world, area, ALL, &views, &count));
  CHECK(count == 2);
  OK(lub_phys2d_overlap_bounds(ctx, world, area, only, &views, &count));
  CHECK(count == 1);
  IS(views[0].body, "middle");
  REFUSED(lub_phys2d_overlap_bounds(ctx, world, (LubBounds2d){{1, 0}, {0, 0}},
                                    ALL, &views, &count),
          "Min");

  LubCapsuleShape2d mover = {{0, -0.5f}, {0, 0.5f}, 0.5f};
  float fraction;
  OK(lub_phys2d_cast_mover(ctx, world, mover, V(4, 0), ALL, &fraction));
  NEAR(fraction, 0.5, 0.01);
  OK(lub_phys2d_cast_mover(ctx, world, mover, V(1, 0), ALL, &fraction));
  NEAR(fraction, 1, 0);
  OK(lub_phys2d_cast_mover(ctx, world, mover, V(0, 0), ALL, &fraction));
  NEAR(fraction, 1, 0);
  const LubMoverPlane2d *planes;
  OK(lub_phys2d_collide_mover(ctx, world, mover, ALL, &planes, &count));
  CHECK(count == 0);
  mover.a.x = mover.b.x = 2.1f; // 0.1 in the wall
  OK(lub_phys2d_collide_mover(ctx, world, mover, ALL, &planes, &count));
  CHECK(count == 1);
  if (count == 1) {
    IS(planes[0].shape.body, "near");
    NEAR(planes[0].normal.x, -1, 1e-4);
    NEAR(planes[0].point.x, 2.5, 1e-3);
    NEAR(planes[0].depth, 0.1, 1e-3);
  }
  // On a body that is turned, too.
  LubBodyOptions2d turned = body_options(LUB_PHYS2D_BODY_TYPE_STATIC, 0, 20);
  turned.angle = PI / 2;
  plain_shape(declare_body(world, "turned", &turned), "side", box(2, 0.5f));
  LubCapsuleShape2d beside = {{0.9f, 19.5f}, {0.9f, 20.5f}, 0.5f};
  OK(lub_phys2d_collide_mover(ctx, world, beside, ALL, &planes, &count));
  CHECK(count == 1);
  if (count == 1) {
    NEAR(planes[0].normal.x, 1, 1e-3);
    NEAR(planes[0].point.x, 0.5, 1e-3);
    NEAR(planes[0].depth, 0.1, 1e-3);
  }
  plain_shape(fixed_body(world, "round", 0, 60), "side", circle(0, 0, 1));
  beside = (LubCapsuleShape2d){{-0.5f, 61.4f}, {0.5f, 61.4f}, 0.5f};
  OK(lub_phys2d_collide_mover(ctx, world, beside, ALL, &planes, &count));
  CHECK(count == 1);
  if (count == 1) {
    NEAR(planes[0].normal.y, 1, 1e-3);
    NEAR(planes[0].point.y, 61, 1e-3);
    NEAR(planes[0].depth, 0.1, 1e-3);
  }
  mover.radius = 0.01f;
  REFUSED(lub_phys2d_cast_mover(ctx, world, mover, V(1, 0), ALL, &fraction),
          "Radius");

  section = "queries of one shape";
  bool inside;
  OK(lub_phys2d_shape_test_point(ctx, wall, V(3, 0), &inside));
  CHECK(inside);
  OK(lub_phys2d_shape_test_point(ctx, wall, V(2.4f, 0), &inside));
  CHECK(!inside);
  LubVec2 point;
  OK(lub_phys2d_shape_closest_point(ctx, wall, V(0, 1), &point));
  NEAR(point.x, 2.5, 1e-4);
  NEAR(point.y, 1, 1e-4);
  OK(lub_phys2d_shape_raycast(ctx, wall, V(6, 0), V(-5, 0), &hit));
  NEAR(hit.fraction, 0.5, 1e-5); // through the middle wall
  NEAR(hit.point.x, 3.5, 1e-5);
  NEAR(hit.normal.x, 1, 1e-5);
  IS(hit.shape.body, "near");
  NONE(lub_phys2d_shape_raycast(ctx, wall, V(6, 0), V(-2, 0), &hit));
  end_frame();
}

// ---------------------------------------------------------------- events

typedef enum Gone { GONE_NONE, GONE_BALL, GONE_SHAPE, GONE_REMADE } Gone;

// A ball falls on the ground and through a sensor in it, which then loses the
// ball. `idle` frames without a fixed step lie between that and the next one.
static void lose_ball(const char *key, Gone gone, int idle) {
  bool began = false, entered = false;
  for (int frame = 0; frame < 60; ++frame) {
    LubWorldRef2d world = begin(key, -10);
    LubBodyRef2d ground = fixed_body(world, "ground", 0, -0.5f);
    LubShapeOptions o = shape_options();
    o.tag = S("earth");
    declare_shape(ground, "top", box(5, 0.5f), &o);
    o.sensor = o.sensor_events = true;
    declare_shape(ground, "zone", box(1, 2), &o);
    LubBodyRef2d ball = moving_body(world, "ball", 0, 3);
    o = shape_options();
    o.tag = S("round");
    o.material_name = S("rubber");
    o.material_id = 7;
    o.contact_events = o.sensor_events = o.hit_events = true;
    declare_shape(ball, "skin", circle(0, 0, 0.5f), &o);
    LubStepInfo info = step(world, DT);
    Contacts c = contacts(world, LUB_PHYS2D_EVENT_KIND_BEGIN);
    CHECK(c.count == info.contact_begins);
    if (c.count > 0) {
      began = true;
      IS(c.at[0].a.shape, "top");
      IS(c.at[0].a.tag, "earth");
      IS(c.at[0].b.body, "ball");
      IS(c.at[0].b.material_name, "rubber");
      CHECK(c.at[0].b.material_id == 7);
      NEAR(c.at[0].normal.y, 1, 1e-3);
      NEAR(c.at[0].point.y, 0, 0.2);
      NEAR(c.at[0].approach_speed, 0, 0);
    }
    Contacts h = contacts(world, LUB_PHYS2D_EVENT_KIND_HIT);
    CHECK(h.count == info.contact_hits);
    if (h.count > 0) // 2.5 m of fall
      NEAR(h.at[0].approach_speed, sqrt(2 * 10 * 2.5), 0.3);
    Sensors s = sensors(world, LUB_PHYS2D_EVENT_KIND_BEGIN);
    CHECK(s.count == info.sensor_begins);
    if (s.count > 0) {
      entered = true;
      IS(s.at[0].sensor.shape, "zone");
      IS(s.at[0].visitor.shape, "skin");
    }
    end_frame();
  }
  CHECK(began && entered);

  Contacts ends = {0};
  Sensors leaves = {0};
  for (int frame = 0; frame <= idle; ++frame) {
    LubWorldRef2d world = begin(key, -10);
    LubBodyRef2d ground = fixed_body(world, "ground", 0, -0.5f);
    LubShapeOptions o = shape_options();
    o.tag = S("earth");
    declare_shape(ground, "top", box(5, 0.5f), &o);
    o.sensor = o.sensor_events = true;
    declare_shape(ground, "zone", box(1, 2), &o);
    if (gone != GONE_BALL) {
      LubBodyOptions2d b = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 3);
      b.version = gone == GONE_REMADE;
      LubBodyRef2d ball = declare_body(world, "ball", &b);
      o = shape_options();
      o.tag = S(gone == GONE_REMADE ? "new" : "round");
      o.material_name = S("rubber");
      o.material_id = 7;
      o.contact_events = o.sensor_events = o.hit_events = true;
      if (gone != GONE_SHAPE)
        declare_shape(ball, "skin", circle(0, 0, 0.5f), &o);
    }
    LubStepInfo info = step(world, frame < idle ? 0 : DT);
    CHECK(info.steps == (frame == idle));
    ends = contacts(world, LUB_PHYS2D_EVENT_KIND_END);
    leaves = sensors(world, LUB_PHYS2D_EVENT_KIND_END);
    CHECK(info.contact_ends == ends.count && info.sensor_ends == leaves.count);
    if (frame < idle)
      CHECK(ends.count == 0 && leaves.count == 0);
  }
  if (gone == GONE_NONE) {
    CHECK(ends.count == 0 && leaves.count == 0);
    end_frame();
    return;
  }
  CHECK(ends.count == 1 && leaves.count == 1);
  if (ends.count == 1 && leaves.count == 1) {
    LubShapeView2d balls[] = {ends.at[0].b, leaves.at[0].visitor};
    for (int i = 0; i < 2; ++i) {
      IS(balls[i].body, "ball");
      IS(balls[i].shape, "skin");
      IS(balls[i].tag, "round");
      IS(balls[i].material_name, "rubber");
      CHECK(balls[i].material_id == 7 && !balls[i].valid);
    }
    CHECK(ends.at[0].a.valid && leaves.at[0].sensor.valid);
    IS(ends.at[0].a.shape, "top");
    IS(leaves.at[0].sensor.shape, "zone");
    NEAR(ends.at[0].point.x, 0, 0);
    NEAR(ends.at[0].point.y, 0, 0);
    NEAR(ends.at[0].normal.y, 0, 0);
  }
  end_frame();
}

static void test_events(void) {
  section = "events of a ball that stays";
  lose_ball("events", GONE_NONE, 0);
  section = "events of a body that is gone";
  lose_ball("events body", GONE_BALL, 0);
  section = "events of a shape that is gone";
  lose_ball("events shape", GONE_SHAPE, 0);
  section = "events of a body that is made anew";
  lose_ball("events anew", GONE_REMADE, 0);
  section = "events of a body that is gone before a frame without a step";
  lose_ball("events idle", GONE_BALL, 3);

  section = "events of a sensor that is gone";
  LubWorldRef2d world = {0};
  for (int frame = 0; frame < 3; ++frame) {
    world = begin("sensor gone", 0);
    LubBodyRef2d body = moving_body(world, "body", 0, 0);
    LubShapeOptions o = shape_options();
    o.sensor_events = true;
    declare_shape(body, "skin", circle(0, 0, 0.5f), &o);
    if (frame < 2) {
      LubBodyRef2d zone = fixed_body(world, "zone", 0, 0);
      o.sensor = true;
      declare_shape(zone, "area", box(1, 1), &o);
    }
    step(world, DT);
  }
  Sensors s = sensors(world, LUB_PHYS2D_EVENT_KIND_END);
  CHECK(s.count == 1);
  if (s.count == 1) {
    IS(s.at[0].sensor.body, "zone");
    IS(s.at[0].sensor.shape, "area");
    CHECK(!s.at[0].sensor.valid && s.at[0].visitor.valid);
  }
  const LubSensorEvent2d *none;
  int32_t count;
  REFUSED(
      lub_phys2d_sensors(ctx, world, LUB_PHYS2D_EVENT_KIND_HIT, &none, &count),
      "Begin or End");
  end_frame();

  section = "events of every fixed step";
  // A ball flies through a sensor of 1 m at 60 m/s, 4 fixed steps a frame.
  int32_t in = 0, out = 0, moves = 0;
  for (int frame = 0; frame < 3; ++frame) {
    world = begin("fast", 0);
    LubBodyRef2d zone = fixed_body(world, "zone", 5, 0);
    LubShapeOptions o = shape_options();
    o.sensor = o.sensor_events = true;
    declare_shape(zone, "area", box(0.5f, 1), &o);
    LubBodyOptions2d b = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 3, 0);
    b.velocity = V(60, 0);
    LubBodyRef2d ball = declare_body(world, "ball", &b);
    o.sensor = false;
    declare_shape(ball, "skin", circle(0, 0, 0.1f), &o);
    LubStepInfo info = step(world, 4 * DT);
    CHECK(info.steps == 4);
    in += info.sensor_begins;
    out += info.sensor_ends;
    moves += info.body_events;
    end_frame();
  }
  CHECK(in == 1 && out == 1 && moves == 3);

  section = "contacts of a body";
  LubBodyRef2d top = {0};
  for (int frame = 0; frame < 60; ++frame) {
    world = begin("body contacts", -10);
    LubBodyRef2d ground = fixed_body(world, "ground", 0, -0.5f);
    plain_shape(ground, "top", box(5, 0.5f));
    top = moving_body(world, "box", 1, 0.5f);
    plain_shape(top, "skin", box(0.5f, 0.5f));
    step(world, DT);
    end_frame();
  }
  const LubContact2d *touching;
  OK(lub_phys2d_body_contacts(ctx, top, &touching, &count));
  CHECK(count == 1);
  if (count == 1) {
    IS(touching[0].a.body, "ground");
    IS(touching[0].b.body, "box");
    CHECK(touching[0].point_count == 2);
    NEAR(touching[0].normal.y, 1, 1e-4);
    NEAR(fabsf(touching[0].point.x - 1), 0.5, 0.01);
    NEAR(touching[0].point.y, 0, 0.01);
    NEAR(touching[0].separation, 0, 0.01);
  }
  end_frame();
}

// ----------------------------------------------------- functions of Step

typedef struct Asked {
  int filter, pre_solve, friction, restitution;
  bool filter_answer, pre_solve_answer;
  float friction_answer, restitution_answer;
  int refused; // calls of Phys2d from inside
  LubContact2d contact;
  LubMaterialValue ground, ball;
} Asked;

static void call_inside(Asked *asked) {
  LubWorldRef2d world;
  LubWorldInfo2d info;
  LubWorldOptions2d o = world_options(0);
  app.last_error[0] = '\0';
  asked->refused +=
      lub_phys2d_world_info(ctx, (LubWorldRef2d){1}, &info) == LUB_ERROR &&
      strstr(lub_last_error(ctx), "function of Step") &&
      lub_phys2d_world(ctx, S("inside"), &o, &world) == LUB_ERROR &&
      strstr(lub_last_error(ctx), "function of Step");
}

static bool ask_filter(void *user, const LubShapeView2d *a,
                       const LubShapeView2d *b) {
  Asked *asked = user;
  asked->filter++;
  call_inside(asked);
  CHECK(lub_str_eq(a->shape, "skin") != lub_str_eq(b->shape, "skin"));
  CHECK(a->valid && b->valid);
  return asked->filter_answer;
}

static bool ask_pre_solve(void *user, const LubContact2d *contact) {
  Asked *asked = user;
  asked->pre_solve++;
  call_inside(asked);
  asked->contact = *contact;
  IS(contact->a.body, "ground");
  IS(contact->b.body, "ball");
  return asked->pre_solve_answer;
}

static float ask_friction(void *user, LubMaterialValue a, LubMaterialValue b) {
  Asked *asked = user;
  asked->friction++;
  call_inside(asked);
  asked->ground = a;
  asked->ball = b;
  return asked->friction_answer;
}

static float ask_restitution(void *user, LubMaterialValue a,
                             LubMaterialValue b) {
  Asked *asked = user;
  asked->restitution++;
  call_inside(asked);
  asked->ground = a;
  asked->ball = b;
  return asked->restitution_answer;
}

typedef enum Ask {
  FILTER = 1,
  PRE_SOLVE = 2,
  FRICTION = 4,
  RESTITUTION = 8
} Ask;

// A ball falls 1 m on the ground, and slides on it at 5 m/s.
static LubBodyState2d ask_step(const char *key, int with, Asked *asked,
                               int frames) {
  LubBodyRef2d ball = {0};
  for (int frame = 0; frame < frames; ++frame) {
    LubWorldRef2d world = begin(key, -10);
    LubBodyRef2d ground = fixed_body(world, "ground", 0, -0.5f);
    LubShapeOptions o = shape_options();
    o.material_id = 1;
    o.friction = 0.5f;
    o.restitution = 0.25f;
    declare_shape(ground, "top", box(50, 0.5f), &o);
    LubBodyOptions2d b = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 1.5f);
    b.velocity = V(5, 0);
    b.fixed_rotation = true;
    ball = declare_body(world, "ball", &b);
    o.material_id = 2;
    o.friction = 0.5f;
    o.restitution = 0;
    o.pre_solve = true;
    declare_shape(ball, "skin", box(0.5f, 0.5f), &o);
    LubStepInfo info;
    OK(step_and_info(ctx, world, DT, with & FILTER ? ask_filter : NULL, asked,
                     with & PRE_SOLVE ? ask_pre_solve : NULL, asked,
                     with & FRICTION ? ask_friction : NULL, asked,
                     with & RESTITUTION ? ask_restitution : NULL, asked,
                     &info));
    end_frame();
  }
  return state_of(ball);
}

static void test_step_functions(void) {
  section = "filter";
  Asked asked = {.filter_answer = true};
  NEAR(ask_step("filter yes", FILTER, &asked, 120).position.y, 0.5, 0.01);
  CHECK(asked.filter > 0 && asked.refused == asked.filter);
  asked = (Asked){.filter_answer = false};
  CHECK(ask_step("filter no", FILTER, &asked, 120).position.y < -1);

  section = "preSolve";
  asked = (Asked){.pre_solve_answer = true};
  NEAR(ask_step("pre solve yes", PRE_SOLVE, &asked, 120).position.y, 0.5, 0.01);
  CHECK(asked.pre_solve > 60 && asked.refused == asked.pre_solve);
  CHECK(asked.contact.point_count == 2);
  NEAR(asked.contact.normal.y, 1, 1e-4);
  NEAR(asked.contact.point.y, 0, 0.01);
  NEAR(asked.contact.separation, 0, 0.01);
  asked.pre_solve = 0;
  ask_step("pre solve yes", 0, &asked, 5);
  CHECK(asked.pre_solve == 0); // the function was good for that Step only
  asked = (Asked){.pre_solve_answer = false};
  CHECK(ask_step("pre solve no", PRE_SOLVE, &asked, 120).position.y < -1);

  section = "preSolve before a fast body is stopped";
  // 100 m/s at a plate of 2 cm: only continuous collision can stop it.
  for (int solve = 0; solve < 2; ++solve) {
    LubBodyRef2d ball = {0};
    asked = (Asked){.pre_solve_answer = solve != 0};
    for (int frame = 0; frame < 5; ++frame) {
      LubWorldRef2d world = begin(solve ? "stopped" : "through", 0);
      LubBodyRef2d plate = fixed_body(world, "ground", 0, 0);
      plain_shape(plate, "top", box(5, 0.01f));
      LubBodyOptions2d b = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 2.5f);
      b.velocity = V(0, -100);
      ball = declare_body(world, "ball", &b);
      LubShapeOptions o = shape_options();
      o.pre_solve = true;
      declare_shape(ball, "skin", circle(0, 0, 0.1f), &o);
      LubStepInfo info;
      OK(step_and_info(ctx, world, DT, NULL, NULL, ask_pre_solve, &asked, NULL,
                       NULL, NULL, NULL, &info));
      end_frame();
    }
    CHECK(asked.pre_solve > 0);
    CHECK((state_of(ball).position.y > 0) == (solve != 0));
    if (!solve) {
      CHECK(asked.contact.point_count == 1);
      NEAR(asked.contact.separation, 0, 0);
      NEAR(asked.contact.normal.y, 1, 1e-3);
    }
  }

  section = "friction of the game";
  asked = (Asked){.friction_answer = 0};
  NEAR(ask_step("ice", FRICTION, &asked, 120).velocity.x, 5, 1e-3);
  CHECK(asked.friction > 0 && asked.refused == asked.friction);
  CHECK(asked.ground.material_id == 1 && asked.ball.material_id == 2);
  NEAR(asked.ground.value, 0.5, 0);
  // The answer changes under a body that lies there, and then nobody asks.
  asked.friction_answer = 0.2f;
  NEAR(ask_step("ice", FRICTION, &asked, 60).velocity.x, 3, 0.1);
  NEAR(ask_step("ice", 0, &asked, 30).velocity.x, 3 - 2.5, 0.1);

  section = "friction of the game under a body at rest";
  // Gravity pulls it aside, and only the friction holds it.
  LubBodyRef2d rests = {0};
  asked = (Asked){.friction_answer = 1};
  for (int frame = 0; frame < 60; ++frame) {
    if (frame == 30) {
      NEAR(state_of(rests).position.x, 0, 0.01);
      asked.friction_answer = 0;
    }
    LubWorldOptions2d w = world_options(-10);
    w.gravity.x = 3;
    LubWorldRef2d world = declare_world("at rest", &w);
    plain_shape(fixed_body(world, "ground", 0, -0.5f), "top", box(50, 0.5f));
    LubBodyOptions2d b = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 0.5f);
    b.sleep = false;
    rests = declare_body(world, "box", &b);
    plain_shape(rests, "skin", box(0.5f, 0.5f));
    LubStepInfo info;
    OK(step_and_info(ctx, world, DT, NULL, NULL, NULL, NULL, ask_friction,
                     &asked, NULL, NULL, &info));
    end_frame();
  }
  NEAR(state_of(rests).velocity.x, 1.5, 0.02);

  section = "restitution of the game";
  asked = (Asked){.restitution_answer = 1};
  // Down for 1 / sqrt(5) s, and back up for as long.
  NEAR(ask_step("bouncy", RESTITUTION, &asked, 54).position.y, 1.5, 0.1);
  CHECK(asked.restitution > 0 && asked.refused == asked.restitution);
  NEAR(asked.ground.value, 0.25, 0);
}

// Another app has worlds of its own, and may be stepped from in there.
static float steps_an_app(void *user, LubMaterialValue a, LubMaterialValue b) {
  LubContext *outer = ctx;
  ctx = lub_api_ctx(&other);
  ask_step("inner", FRICTION, user, 1);
  ctx = outer;
  return sqrtf(a.value * b.value);
}

static void test_app_in_app(void) {
  section = "an app that is stepped from a function of Step";
  phys2d_state_init(&other.phys, &other.versions);
  Asked inner = {.friction_answer = 1};
  LubBodyRef2d a = {0}, b = {0};
  for (int frame = 0; frame < 30; ++frame) {
    LubWorldRef2d world = begin("outer", -10);
    plain_shape(fixed_body(world, "ground", 0, -0.5f), "top", box(50, 0.5f));
    LubBodyOptions2d o = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 0.5f);
    o.velocity = V(6, 0);
    a = declare_body(world, "a", &o);
    plain_shape(a, "skin", box(0.5f, 0.5f));
    o.position.x = -10;
    b = declare_body(world, "b", &o);
    plain_shape(b, "skin", box(0.5f, 0.5f));
    LubStepInfo info;
    OK(step_and_info(ctx, world, DT, NULL, NULL, NULL, NULL, steps_an_app,
                     &inner, NULL, NULL, &info));
    end_frame();
  }
  CHECK(inner.friction > 0);
  NEAR(state_of(a).velocity.x, 6 - 0.6f * 10 * 0.5f, 0.1f);
  NEAR(state_of(b).velocity.x, 6 - 0.6f * 10 * 0.5f, 0.1f);
  phys2d_state_shutdown(&other.phys);
  app_frame_garbage_free(&other);
}

// ---------------------------------------------------------------- digest

static void test_digest(void) {
  section = "digest";
  LubWorldRef2d world = begin("digest", 0);
  app.digest.enabled = true;
  struct {
    int32_t world;
    float dt;
    int32_t steps;
  } cases[] = {
      {world.id, DT, 1}, {world.id, 0, 0}, {world.id, NAN, -1}, {0, DT, -1}};
  for (size_t i = 0; i < SDL_arraysize(cases); ++i) {
    LubStepInfo info;
    app.digest.h = 0;
    CHECK((step_status((LubWorldRef2d){cases[i].world}, cases[i].dt, &info) ==
           LUB_OK) == (cases[i].steps >= 0));
    uint64_t got = app.digest.h;
    app.digest.h = 0;
    digest_tag(&app, "phys2d_step");
    digest_i32(&app, cases[i].world);
    digest_i32(&app, cases[i].steps);
    CHECK(got == app.digest.h);
  }
  app.digest.enabled = false;
  app.digest.h = 0;
  end_frame();
}

// ----------------------------------------------------------------- debug

static void test_debug(void) {
  section = "debug";
  LubWorldRef2d world = begin("debug", 0);
  LubBodyRef2d a = moving_body(world, "a", 1, 2);
  LubBodyRef2d b = moving_body(world, "b", 5, 2);
  plain_shape(a, "box", box(0.5f, 0.5f));
  plain_shape(a, "capsule", capsule(V(0, 1), V(0, 2), 0.25f));
  plain_shape(b, "circle", circle(0, 0, 0.5f));
  plain_shape(b, "segment", segment(V(0, 1), V(1, 1)));
  LubJointOptions2d o = joint_options(a, b, distance_joint(4));
  declare_joint(world, "joint", &o);
  step(world, DT);
  LubDebugOptions2d d = {.shapes = true};
  LubDebugShapes2d s;
  OK(lub_phys2d_debug(ctx, world, &d, &s));
  CHECK(s.polygons_count == 1 && s.capsules_count == 1 &&
        s.circles_count == 1 && s.segments_count >= 1 && s.points_count == 0);
  CHECK(s.polygons[0].solid && s.polygons[0].points_count == 4);
  NEAR(s.polygons[0].points[0].x, 0.5, 1e-4);
  NEAR(s.polygons[0].points[0].y, 1.5, 1e-4);
  NEAR(s.polygons[0].color.a, 0.55f, 0);
  NEAR(s.circles[0].center.x, 5, 1e-4);
  NEAR(s.circles[0].radius, 0.5, 0);
  LubDebugShapes2d first = s;
  d = (LubDebugOptions2d){.joints = true, .bounds = true, .mass = true};
  OK(lub_phys2d_debug(ctx, world, &d, &s));
  CHECK(s.capsules_count == 0 && s.circles_count == 0);
  CHECK(s.polygons_count == 4 && !s.polygons[0].solid); // the bounds
  CHECK(s.segments_count > 4 && s.points_count >= 2);
  NEAR(first.circles[0].center.x, 5, 1e-4); // still there
  d = (LubDebugOptions2d){
      .shapes = true, .has_area = true, .area = {{4, 0}, {6, 2.4f}}};
  OK(lub_phys2d_debug(ctx, world, &d, &s));
  CHECK(s.circles_count == 1 && s.polygons_count == 0);
  LubPhysicsProfile p;
  OK(lub_phys2d_profile(ctx, world, &p));
  CHECK(p.step > 0);
  LubPhysicsCounters c;
  OK(lub_phys2d_counters(ctx, world, &c));
  CHECK(c.bodies == 2 && c.shapes == 4 && c.joints == 1 && c.bytes > 0);
  end_frame();
}

// -------------------------------------------------------------- mistakes

static void test_mistakes(void) {
  section = "mistakes";
  LubWorldRef2d world;
  LubWorldOptions2d w = world_options(0);
  REFUSED(lub_phys2d_world(ctx, S(""), &w, &world), "key");
  char longer[400];
  memset(longer, 'k', sizeof(longer));
  REFUSED(lub_phys2d_world(ctx, (LubStr){longer, 400}, &w, &world), "longer");
  w.fixed_dt = 0;
  REFUSED(lub_phys2d_world(ctx, S("w"), &w, &world), "FixedDt");
  w = world_options(NAN);
  REFUSED(lub_phys2d_world(ctx, S("w"), &w, &world), "Gravity");
  w = world_options(0);
  w.max_steps = 0;
  REFUSED(lub_phys2d_world(ctx, S("w"), &w, &world), "MaxSteps");

  world = begin("mistakes", 0);
  LubBodyRef2d a = moving_body(world, "a", 0, 0);
  LubBodyRef2d b = moving_body(world, "b", 2, 0);
  LubBodyRef2d body;
  LubBodyOptions2d bo = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, INFINITY, 0);
  REFUSED(lub_phys2d_body(ctx, world, S("c"), &bo, &body), "Position");
  bo = body_options((LubPhys2dBodyType)3, 0, 0);
  REFUSED(lub_phys2d_body(ctx, world, S("c"), &bo, &body), "Type");
  bo = body_options(LUB_PHYS2D_BODY_TYPE_DYNAMIC, 0, 0);
  bo.linear_damping = -1;
  REFUSED(lub_phys2d_body(ctx, world, S("c"), &bo, &body), "LinearDamping");

  LubVec2 line[] = {{0, 0}, {1, 0}, {2, 0}, {2, 0.001f}, {4, 0}};
  struct {
    LubShape2d form;
    const char *text;
  } forms[] = {
      {box(0, 1), "HalfSize"},
      {box(NAN, 1), "NaN"},
      {circle(0, 0, 0), "Radius"},
      {capsule(V(0, 0), V(0, 0), 1), "A and B"},
      {capsule(V(0, 0), V(1, 0), 0), "Radius"},
      {segment(V(1, 1), V(1, 1)), "A and B"},
      {polygon(line, 2, 0), "3 to 8"},
      {polygon(line, 3, 0), "area"},
      {polygon(line, 3, -1), "Radius"},
      {{.which = 9}, "form"},
  };
  LubShapeOptions so = shape_options();
  LubShapeRef2d kept = plain_shape(a, "skin", box(1, 1)), shape;
  for (size_t i = 0; i < SDL_arraysize(forms); ++i)
    REFUSED(shape_and_find(ctx, a, S("skin"), &forms[i].form, &so, &shape),
            forms[i].text);
  LubShapeInfo2d info;
  OK(lub_phys2d_shape_info(ctx, kept, &info)); // the one before is still there
  CHECK(info.kind == LUB_PHYS2D_SHAPE_KIND_BOX);
  so.friction = -1;
  LubShape2d good = box(1, 1);
  REFUSED(shape_and_find(ctx, a, S("skin"), &good, &so, &shape), "Friction");

  LubChainOptions2d co = chain_options();
  LubChainRef2d chain;
  REFUSED(chain_and_find(ctx, a, S("c"), line, 3, &co, &chain), "4 points");
  REFUSED(chain_and_find(ctx, a, S("c"), line, 5, &co, &chain),
          "points 2 and 3");
  LubSurfaceMaterial material = {0};
  LubVec2 square[] = {{0, 0}, {1, 0}, {1, 1}, {0, 1}};
  co.materials = &material;
  co.materials_count = 1;
  REFUSED(chain_and_find(ctx, a, S("c"), square, 4, &co, &chain),
          "1 materials");

  LubJointRef2d joint;
  LubJointOptions2d jo = joint_options(a, a, distance_joint(1));
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "both 'a'");
  jo = joint_options(a, (LubBodyRef2d){0}, distance_joint(1));
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "BodyB");
  jo = joint_options(a, b, distance_joint(0));
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "Length");
  jo = joint_options(a, b, prismatic_joint(V(0, 0)));
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "Axis");
  jo = joint_options(a, b, revolute_joint());
  jo.kind.of.revolute_joint2d.has_limit = true;
  jo.kind.of.revolute_joint2d.limit = (LubJointLimit){1, 0};
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "Lower");
  jo.kind.of.revolute_joint2d.has_limit = false;
  jo.kind.of.revolute_joint2d.has_spring = true;
  jo.kind.of.revolute_joint2d.spring.hertz = -1;
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "Hertz");
  jo.kind.of.revolute_joint2d.has_spring = false;
  jo.kind.of.revolute_joint2d.has_limit = true;
  jo.kind.of.revolute_joint2d.limit = (LubJointLimit){0, 4};
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "-pi to pi");
  jo.kind.of.revolute_joint2d.has_limit = false;
  jo.kind.of.revolute_joint2d.target_angle = -4;
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "TargetAngle");
  jo = joint_options(a, b, distance_joint(1));
  jo.kind.of.distance_joint2d.has_limit = true;
  jo.kind.of.distance_joint2d.limit = (LubJointLimit){-1, 1};
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "0 or more");

  // Between Step and the next declaration of the body, what is put on it would
  // go without a word.
  step(world, 0);
  co = chain_options();
  REFUSED(shape_and_find(ctx, a, S("skin"), &good, &so, &shape), "Begin");
  REFUSED(chain_and_find(ctx, a, S("c"), square, 4, &co, &chain), "Begin");
  OK(lub_phys2d_begin(ctx, world, true));
  REFUSED(shape_and_find(ctx, a, S("skin"), &good, &so, &shape), "body 'a'");
  REFUSED(chain_and_find(ctx, a, S("c"), square, 4, &co, &chain), "body 'a'");
  moving_body(world, "a", 0, 0);
  jo = joint_options(a, b, distance_joint(2));
  REFUSED(joint_and_find(ctx, world, S("j"), &jo, &joint), "declare body 'b'");

  LubStepInfo step_i;
  REFUSED(step_status(world, NAN, &step_i), "dt");
  REFUSED(lub_phys2d_add_force(ctx, a, V(NAN, 0), true), "NaN");
  REFUSED(lub_phys2d_set_mass(ctx, a, -1, 0, V(0, 0), true), "mass");
  REFUSED(lub_phys2d_explode(ctx, world, V(0, 0), -1, 0, 1, -1), "radius");
  end_frame();
}

int main(void) {
  ctx = lub_api_ctx(&app);
  phys2d_state_init(&app.phys, &app.versions);
  test_fall_and_rest();
  test_body_remake();
  test_applied_body_values();
  test_more_body_values();
  test_shape_remake();
  test_filter();
  test_world_values();
  test_friction();
  test_restitution();
  test_chain();
  test_distance_joint();
  test_revolute_joint();
  test_prismatic_joint();
  test_wheel_joint();
  test_weld_joint();
  test_motor_joint();
  test_filter_joint();
  test_joint_remake();
  test_refs();
  test_prune();
  test_two_worlds();
  test_time();
  test_commands();
  test_queries();
  test_events();
  test_step_functions();
  test_app_in_app();
  test_digest();
  test_debug();
  test_mistakes();
  phys2d_state_shutdown(&app.phys);
  app_frame_garbage_free(&app);
  if (failures) {
    fprintf(stderr, "phys2d smoke: %d failure(s)\n", failures);
    return 1;
  }
  printf("phys2d smoke OK\n");
  return 0;
}
