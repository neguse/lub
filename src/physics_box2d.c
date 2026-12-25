// Immediate-mode layer over Box2D.
// The game declares worlds, bodies, shapes, chains and joints by key every
// frame. Tables by key hold the object of Box2D that stands for each of them.
#include "physics_box2d.h"
#include "log.h"

#include "api_internal.h"
#include "digest.h"

#include <SDL3/SDL.h>
#include <box2d/box2d.h>
#include <box2d/constants.h>
#include <box2d/math_functions.h>
#include <math.h>
#include <stdbool.h>
#include <stdlib.h>
#include <string.h>

// ---------------------------------------------------------------- tables

// The order in which the buckets are walked decides which ids Box2D gives out
// again, and with them the numbers of a simulation. Another size or another
// hash of the keys makes recordings differ.
#define BODY_BUCKETS 256u
#define SHAPE_BUCKETS 64u
#define CHAIN_BUCKETS 32u
#define JOINT_BUCKETS 128u

// What everything that is declared by key starts with.
// An entry stands for a living object of Box2D: when that is made anew the
// entry stays, and with it the ref that the game has; when it is destroyed for
// good, the entry goes and the ref is stale.
typedef struct PhysEntry {
  struct PhysEntry *next;
  char *key;
  int32_t handle;
  uint64_t seen; // generation of the world at the last declaration
  uint64_t made; // hash of the values that it was made from
} PhysEntry;

// A shape, or a chain, which is a row of shapes for Box2D.
typedef struct PhysShape {
  PhysEntry entry;
  struct PhysBody *body;
  LubPhys2dShapeKind kind; // CHAIN_SEGMENT: a chain
  b2ShapeId id;
  b2ChainId chain;
  bool point_materials; // chain: made with a material for each point
  bool sensor_events;   // chain: what its segments have
  Version version;      // chain: of the points
  char *tag;
  char *material_name;
} PhysShape;

typedef struct PhysBody {
  PhysEntry entry;
  struct PhysWorld *world;
  b2BodyId id;
  PhysEntry *shapes[SHAPE_BUCKETS];
  PhysEntry *chains[CHAIN_BUCKETS];
  // Its event in the list of the world, if moved_in is the last Step.
  uint64_t moved_in;
  int32_t moved_at;
} PhysBody;

typedef struct PhysJoint {
  PhysEntry entry;
  LubPhys2dJointType type;
  b2JointId id;
  PhysBody *a, *b;
  uint64_t applied; // hash of the values that it has now
} PhysJoint;

typedef struct PhysList {
  void *items;
  int32_t count, cap;
} PhysList;

// A shape that is gone, for the End events that still name its id.
typedef struct PhysBuried {
  uint64_t id;
  LubShapeView2d view;
} PhysBuried;

typedef enum PhysCommandKind {
  COMMAND_FORCE,
  COMMAND_FORCE_AT,
  COMMAND_IMPULSE,
  COMMAND_IMPULSE_AT,
  COMMAND_TORQUE,
  COMMAND_ANGULAR_IMPULSE,
  COMMAND_VELOCITY,
  COMMAND_TELEPORT,
  COMMAND_TARGET,
  COMMAND_MASS,
  COMMAND_EXPLODE,
} PhysCommandKind;

// What the game asked for between two Steps.
typedef struct PhysCommand {
  PhysCommandKind kind;
  int32_t body;    // handle
  b2BodyId target; // the body as it was made when the game asked
  bool wake;
  b2Vec2 vector; // force, impulse, velocity or position
  b2Vec2 point;
  float scalar; // torque, impulse, angular velocity or angle
  float seconds;
  b2MassData mass;
  b2ExplosionDef explosion;
} PhysCommand;

typedef struct PhysWorld {
  PhysEntry entry;
  PhysState *state;
  b2WorldId id;
  float fixed_dt;
  int32_t substeps, max_steps;
  double accumulator;
  uint64_t generation; // counts Begin
  bool begun, prune, begin_missed;
  bool mixed; // the last Step had a function that mixes materials
  PhysEntry *bodies[BODY_BUCKETS];
  PhysEntry *joints[JOINT_BUCKETS];
  PhysList commands; // PhysCommand
  PhysList buried;   // PhysBuried, since the last fixed step
  // What happened in the last Step. The strings of the views are on the heap.
  uint64_t steps;       // counts Step
  PhysList contacts[3]; // LubContactEvent2d, by LubPhys2dEventKind
  PhysList sensors[2];  // LubSensorEvent2d, by LubPhys2dEventKind
  PhysList moves;       // LubBodyEvent2d
  LubStepInfo last;
  // Room for one call.
  PhysList hits;
  PhysList ids;
} PhysWorld;

static void *need(void *memory) {
  if (!memory) {
    log_error("phys2d: out of memory");
    abort();
  }
  return memory;
}

// Makes room for count items, whatever was in the list.
static void *list_room(PhysList *list, int32_t count, size_t size) {
  if (count > list->cap) {
    list->cap = count;
    list->items = need(SDL_realloc(list->items, (size_t)count * size));
  }
  list->count = count;
  return list->items;
}

static void *list_push(PhysList *list, size_t size) {
  if (list->count == list->cap) {
    list->cap = list->cap ? list->cap * 2 : 16;
    list->items = need(SDL_realloc(list->items, (size_t)list->cap * size));
  }
  void *item = (char *)list->items + (size_t)list->count++ * size;
  memset(item, 0, size);
  return item;
}

static void list_free(PhysList *list) {
  SDL_free(list->items);
  *list = (PhysList){0};
}

static PhysEntry **entry_bucket(PhysEntry **table, uint32_t buckets,
                                const char *key) {
  return &table[phys_hash_str32(key) & (buckets - 1)];
}

static void *entry_find(PhysEntry **table, uint32_t buckets, const char *key) {
  PhysEntry *e = *entry_bucket(table, buckets, key);
  while (e && strcmp(e->key, key) != 0)
    e = e->next;
  return e;
}

static void *entry_add(PhysState *state, PhysEntry **table, uint32_t buckets,
                       const char *key, size_t size, PhysHandleKind kind) {
  PhysEntry *e = need(SDL_calloc(1, size));
  PhysEntry **bucket = entry_bucket(table, buckets, key);
  e->key = need(phys_strdup(key));
  e->handle = phys_handle_alloc(&state->handles, e, kind);
  if (!e->handle)
    need(NULL);
  e->next = *bucket;
  *bucket = e;
  return e;
}

static void entry_unlink(PhysEntry **table, uint32_t buckets, PhysEntry *e) {
  PhysEntry **at = entry_bucket(table, buckets, e->key);
  while (*at != e)
    at = &(*at)->next;
  *at = e->next;
}

static void entry_free(PhysState *state, PhysEntry *e) {
  phys_handle_release(&state->handles, e->handle);
  SDL_free(e->key);
  SDL_free(e);
}

// ----------------------------------------------------------------- views

static b2Vec2 b2_of(LubVec2 v) { return (b2Vec2){v.x, v.y}; }
static LubVec2 vec2_of(b2Vec2 v) { return (LubVec2){v.x, v.y}; }

static b2Filter filter_of(LubCollisionFilter f) {
  return (b2Filter){(uint64_t)f.category, (uint64_t)f.mask, f.group};
}

// The strings are those of the entry, so the view is good only until the game
// declares the shape again.
static LubShapeView2d live_view(b2ShapeId id) {
  const PhysShape *s = b2Shape_GetUserData(id);
  LubStr key = phys_str(s->entry.key);
  return (LubShapeView2d){
      .body = phys_str(s->body->entry.key),
      .shape = key,
      .chain =
          s->kind == LUB_PHYS2D_SHAPE_KIND_CHAIN_SEGMENT ? key : phys_str(""),
      .tag = phys_str(s->tag),
      .material_name = phys_str(s->material_name),
      .material_id = (int32_t)b2Shape_GetUserMaterial(id),
      .valid = true,
  };
}

static size_t view_text_size(const LubShapeView2d *v) {
  return (size_t)v->body.len + (size_t)v->shape.len + (size_t)v->chain.len +
         (size_t)v->tag.len + (size_t)v->material_name.len;
}

// The view with its strings moved to `text`. The one of the body comes first.
static LubShapeView2d view_on(LubShapeView2d v, char *text) {
  LubStr *strings[] = {&v.body, &v.shape, &v.chain, &v.tag, &v.material_name};
  for (size_t i = 0; i < SDL_arraysize(strings); ++i) {
    LubStr *s = strings[i];
    if (s->len > 0)
      memcpy(text, s->ptr, (size_t)s->len);
    s->ptr = text;
    text += s->len;
  }
  return v;
}

// For the game: good until the end of the frame.
static LubShapeView2d give_view(App *app, LubShapeView2d v) {
  return view_on(v, lub_api_frame_memory(app, view_text_size(&v)));
}

static LubShapeView2d give_shape(App *app, b2ShapeId id) {
  return give_view(app, live_view(id));
}

// For the world: good until view_free.
static LubShapeView2d keep_view(LubShapeView2d v) {
  return view_on(v, need(SDL_malloc(view_text_size(&v) + 1)));
}

static void view_free(LubShapeView2d *v) { SDL_free((char *)v->body.ptr); }

// ---------------------------------------------------------------- destroy

static const b2ShapeId *body_shape_ids(PhysBody *b, int32_t *count) {
  PhysList *ids = &b->world->ids;
  list_room(ids, b2Body_GetShapeCount(b->id), sizeof(b2ShapeId));
  *count = b2Body_GetShapes(b->id, ids->items, ids->count);
  return ids->items;
}

static const b2ShapeId *chain_segment_ids(PhysShape *c, int32_t *count) {
  PhysList *ids = &c->body->world->ids;
  list_room(ids, b2Chain_GetSegmentCount(c->chain), sizeof(b2ShapeId));
  *count = b2Chain_GetSegments(c->chain, ids->items, ids->count);
  return ids->items;
}

// Box2D tells of the end of a contact in the step after the shape was
// destroyed, and then only by its id.
static void bury(PhysWorld *w, const b2ShapeId *ids, int32_t count) {
  for (int32_t i = 0; i < count; ++i) {
    PhysBuried *b = list_push(&w->buried, sizeof(PhysBuried));
    b->id = b2StoreShapeId(ids[i]);
    b->view = keep_view(live_view(ids[i]));
    b->view.valid = false;
  }
}

static void clear_buried(PhysWorld *w) {
  PhysBuried *buried = w->buried.items;
  for (int32_t i = 0; i < w->buried.count; ++i)
    view_free(&buried[i].view);
  w->buried.count = 0;
}

static void clear_events(PhysWorld *w) {
  for (int k = 0; k < 3; ++k) {
    LubContactEvent2d *events = w->contacts[k].items;
    for (int32_t i = 0; i < w->contacts[k].count; ++i) {
      view_free(&events[i].a);
      view_free(&events[i].b);
    }
    w->contacts[k].count = 0;
  }
  for (int k = 0; k < 2; ++k) {
    LubSensorEvent2d *events = w->sensors[k].items;
    for (int32_t i = 0; i < w->sensors[k].count; ++i) {
      view_free(&events[i].sensor);
      view_free(&events[i].visitor);
    }
    w->sensors[k].count = 0;
  }
  LubBodyEvent2d *moves = w->moves.items;
  for (int32_t i = 0; i < w->moves.count; ++i)
    SDL_free((char *)moves[i].body.ptr);
  w->moves.count = 0;
}

// Only the entry: what it stood for in Box2D is gone already.
static void shape_free(PhysShape *s) {
  PhysState *state = s->body->world->state;
  version_drop(state->versions, &s->version);
  SDL_free(s->tag);
  SDL_free(s->material_name);
  entry_free(state, &s->entry);
}

static void unmake_shape(PhysShape *s) {
  if (s->kind == LUB_PHYS2D_SHAPE_KIND_CHAIN_SEGMENT) {
    int32_t count;
    const b2ShapeId *ids = chain_segment_ids(s, &count);
    bury(s->body->world, ids, count);
    b2DestroyChain(s->chain);
  } else {
    bury(s->body->world, &s->id, 1);
    b2DestroyShape(s->id, true);
  }
}

static void destroy_shape(PhysEntry *e) {
  unmake_shape((PhysShape *)e);
  shape_free((PhysShape *)e);
}

static void free_shapes(PhysEntry **table, uint32_t buckets) {
  for (uint32_t i = 0; i < buckets; ++i) {
    for (PhysEntry *e = table[i], *next; e; e = next) {
      next = e->next;
      shape_free((PhysShape *)e);
    }
    table[i] = NULL;
  }
}

static void destroy_joint(PhysState *state, PhysJoint *j) {
  b2DestroyJoint(j->id);
  entry_free(state, &j->entry);
}

// Shapes, chains and joints of a body go with it.
static void unmake_body(PhysBody *b) {
  PhysWorld *w = b->world;
  for (uint32_t i = 0; i < JOINT_BUCKETS; ++i) {
    for (PhysEntry **at = &w->joints[i]; *at;) {
      PhysJoint *j = (PhysJoint *)*at;
      if (j->a == b || j->b == b) {
        *at = j->entry.next;
        destroy_joint(w->state, j);
      } else {
        at = &j->entry.next;
      }
    }
  }
  int32_t count;
  const b2ShapeId *ids = body_shape_ids(b, &count);
  bury(w, ids, count);
  b2DestroyBody(b->id);
  free_shapes(b->shapes, SHAPE_BUCKETS);
  free_shapes(b->chains, CHAIN_BUCKETS);
}

// Leaves the entry of the world and what the game set in it.
static void unmake_world(PhysWorld *w) {
  b2DestroyWorld(w->id);
  for (uint32_t i = 0; i < JOINT_BUCKETS; ++i) {
    for (PhysEntry *e = w->joints[i], *next; e; e = next) {
      next = e->next;
      entry_free(w->state, e);
    }
    w->joints[i] = NULL;
  }
  for (uint32_t i = 0; i < BODY_BUCKETS; ++i) {
    for (PhysEntry *e = w->bodies[i], *next; e; e = next) {
      next = e->next;
      free_shapes(((PhysBody *)e)->shapes, SHAPE_BUCKETS);
      free_shapes(((PhysBody *)e)->chains, CHAIN_BUCKETS);
      entry_free(w->state, e);
    }
    w->bodies[i] = NULL;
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
static void world_free(PhysWorld *w) {
  for (int k = 0; k < 3; ++k)
    list_free(&w->contacts[k]);
  for (int k = 0; k < 2; ++k)
    list_free(&w->sensors[k]);
  list_free(&w->moves);
  list_free(&w->commands);
  list_free(&w->buried);
  list_free(&w->hits);
  list_free(&w->ids);
  entry_free(w->state, &w->entry);
}

void phys2d_state_init(PhysState *state, Versions *versions) {
  memset(state, 0, sizeof(*state));
  phys_handles_init(&state->handles);
  state->versions = versions;
}

void phys2d_state_shutdown(PhysState *state) {
  for (uint32_t i = 0; i < PHYS2D_WORLD_BUCKETS; ++i) {
    for (PhysEntry *e = state->worlds[i], *next; e; e = next) {
      next = e->next;
      unmake_world((PhysWorld *)e);
      world_free((PhysWorld *)e);
    }
  }
  phys_handles_free(&state->handles);
  memset(state, 0, sizeof(*state));
}

// ---------------------------------------------------------------- checks
// Each of these gives false or NULL after lub_api_fail.
// Box2D asserts what it asks of its arguments, or leaves a call undone with a
// line in the log, so what the game gives is checked before it goes there.

static bool check_outside(App *app, const char *fn) {
  if (app->phys.callback_depth == 0)
    return true;
  lub_api_fail(app, "%s: Phys2d cannot be called from a function of Step", fn);
  return false;
}

static void *check_ref(App *app, int32_t handle, PhysHandleKind kind,
                       const char *what, const char *fn) {
  if (!check_outside(app, fn))
    return NULL;
  void *entry = phys_handle_get(&app->phys.handles, handle, kind);
  if (!entry)
    lub_api_fail(app, "%s: the %s is gone, or was never declared", fn, what);
  return entry;
}

static PhysWorld *check_world(App *app, LubWorldRef2d ref, const char *fn) {
  return check_ref(app, ref.id, PHYS_HANDLE_WORLD, "world", fn);
}

static PhysBody *check_body(App *app, LubBodyRef2d ref, const char *fn) {
  return check_ref(app, ref.id, PHYS_HANDLE_BODY, "body", fn);
}

static PhysShape *check_shape(App *app, LubShapeRef2d ref, const char *fn) {
  return check_ref(app, ref.id, PHYS_HANDLE_SHAPE, "shape", fn);
}

static bool has_begun(App *app, const PhysWorld *w, const char *fn) {
  if (w->begun)
    return true;
  lub_api_fail(app, "%s: call Phys2d.Begin(world) first", fn);
  return false;
}

static PhysWorld *check_begun(App *app, LubWorldRef2d ref, const char *fn) {
  PhysWorld *w = check_world(app, ref, fn);
  return w && has_begun(app, w, fn) ? w : NULL;
}

// What is put on a body goes with it. That is in the next Step for a body that
// was not declared since Begin, unless this Begin keeps those.
static bool check_stays(App *app, const PhysBody *b, const char *fn) {
  const PhysWorld *w = b->world;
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

static bool check_numbers(App *app, const char *fn, const char *what, float min,
                          const float *values, size_t count) {
  for (size_t i = 0; i < count; ++i) {
    if (!isfinite(values[i])) {
      lub_api_fail(app, "%s: %s must not be NaN or infinite", fn, what);
      return false;
    }
    if (values[i] < min) {
      lub_api_fail(app, "%s: %s must be 0 or more", fn, what);
      return false;
    }
  }
  return true;
}

#define FLOATS(...)                                                            \
  (const float[]){__VA_ARGS__},                                                \
      sizeof((const float[]){__VA_ARGS__}) / sizeof(float)
#define CHECK_FINITE(app, fn, what, ...)                                       \
  check_numbers(app, fn, what, -INFINITY, FLOATS(__VA_ARGS__))
#define CHECK_NOT_NEGATIVE(app, fn, what, ...)                                 \
  check_numbers(app, fn, what, 0.0f, FLOATS(__VA_ARGS__))

// Box2D has no segment, capsule or edge that is shorter than this.
static bool too_close(b2Vec2 a, b2Vec2 b) {
  return b2DistanceSquared(a, b) <= B2_LINEAR_SLOP * B2_LINEAR_SLOP;
}

static bool check_translation(App *app, const char *fn, LubVec2 from,
                              LubVec2 translation) {
  if (!CHECK_FINITE(app, fn, "from and translation", from.x, from.y,
                    translation.x, translation.y))
    return false;
  if (b2LengthSquared(b2_of(translation)) <= 1e-12f) {
    lub_api_fail(app, "%s: translation is 0", fn);
    return false;
  }
  return true;
}

static uint64_t hash_vec2(uint64_t h, LubVec2 v) {
  return phys_hash_f32(phys_hash_f32(h, v.x), v.y);
}

static uint64_t hash_filter(uint64_t h, LubCollisionFilter f) {
  h = phys_hash_i64(h, f.category);
  h = phys_hash_i64(h, f.mask);
  return phys_hash_i64(h, f.group);
}

// ----------------------------------------------------------------- world

LubStatus lub_phys2d_world(LubContext *ctx, LubStr key,
                           const LubWorldOptions2d *options,
                           LubWorldRef2d *out) {
  App *app = lub_api_app(ctx);
  PhysState *state = &app->phys;
  const char *fn = "phys2d.world";
  char name[PHYS_KEY_MAX];
  if (!check_outside(app, fn) || !check_key(app, key, name, fn) ||
      !CHECK_FINITE(app, fn, "Gravity", options->gravity.x,
                    options->gravity.y) ||
      !CHECK_NOT_NEGATIVE(app, fn, "FixedDt and HitEventThreshold",
                          options->fixed_dt, options->hit_event_threshold))
    return LUB_ERROR;
  if (options->fixed_dt == 0.0f || options->substeps < 1 ||
      options->max_steps < 1)
    return lub_api_fail(
        app, "%s: FixedDt, Substeps and MaxSteps must be above 0", fn);

  PhysWorld *w = entry_find(state->worlds, PHYS2D_WORLD_BUCKETS, name);
  uint64_t made = (uint64_t)options->version;
  if (!w || w->entry.made != made) {
    if (w)
      unmake_world(w);
    b2WorldDef def = b2DefaultWorldDef();
    // With one worker, Box2D calls the functions of the game on the thread
    // that called Step.
    def.workerCount = 1;
    b2WorldId id = b2CreateWorld(&def);
    if (B2_IS_NULL(id)) {
      if (w) {
        entry_unlink(state->worlds, PHYS2D_WORLD_BUCKETS, &w->entry);
        world_free(w);
      }
      return lub_api_fail(app, "%s: more than %d worlds", fn, B2_MAX_WORLDS);
    }
    if (!w) {
      w = entry_add(state, state->worlds, PHYS2D_WORLD_BUCKETS, name,
                    sizeof(PhysWorld), PHYS_HANDLE_WORLD);
      w->state = state;
      w->prune = true;
    }
    w->id = id;
    w->entry.made = made;
  }
  b2World_SetGravity(w->id, b2_of(options->gravity));
  b2World_EnableSleeping(w->id, options->sleep);
  b2World_EnableContinuous(w->id, options->continuous);
  b2World_SetHitEventThreshold(w->id, options->hit_event_threshold);
  w->fixed_dt = options->fixed_dt;
  w->substeps = options->substeps;
  w->max_steps = options->max_steps;
  *out = (LubWorldRef2d){w->entry.handle};
  return LUB_OK;
}

LubStatus lub_phys2d_begin(LubContext *ctx, LubWorldRef2d world, bool prune) {
  PhysWorld *w = check_world(lub_api_app(ctx), world, "phys2d.begin");
  if (!w)
    return LUB_ERROR;
  w->generation++;
  w->prune = prune;
  w->begun = true;
  return LUB_OK;
}

// ------------------------------------------------------------------ body

static uint64_t hash_body(const LubBodyOptions2d *o) {
  uint64_t h = phys_hash_init();
  h = phys_hash_i64(h, o->version);
  h = hash_vec2(h, o->position);
  h = phys_hash_f32(h, o->angle);
  h = hash_vec2(h, o->velocity);
  h = phys_hash_f32(h, o->angular_velocity);
  return phys_hash_bool(h, o->awake);
}

// What is missing here, apply_body sets.
static void make_body(PhysBody *b, const LubBodyOptions2d *o) {
  b2BodyDef def = b2DefaultBodyDef();
  def.userData = b;
  def.type = (b2BodyType)o->type;
  def.position = b2_of(o->position);
  def.rotation = b2MakeRot(o->angle);
  def.linearVelocity = b2_of(o->velocity);
  def.angularVelocity = o->angular_velocity;
  def.fixedRotation = o->fixed_rotation;
  def.gravityScale = o->gravity_scale;
  def.isAwake = o->awake;
  def.isEnabled = o->enabled;
  def.enableSleep = o->sleep;
  b->id = b2CreateBody(b->world->id, &def);
}

// Box2D does nothing in these for a value that the body has already.
static void apply_body(PhysBody *b, const LubBodyOptions2d *o) {
  b2Body_SetType(b->id, (b2BodyType)o->type);
  b2Body_SetFixedRotation(b->id, o->fixed_rotation);
  b2Body_SetBullet(b->id, o->bullet);
  if (b2Body_GetGravityScale(b->id) != o->gravity_scale) {
    b2Body_SetGravityScale(b->id, o->gravity_scale);
    b2Body_SetAwake(b->id, true); // else it hangs in the air
  }
  b2Body_SetLinearDamping(b->id, o->linear_damping);
  b2Body_SetAngularDamping(b->id, o->angular_damping);
  b2Body_EnableSleeping(b->id, o->sleep);
  b2Body_SetSleepThreshold(b->id, o->sleep_threshold);
  if (o->enabled)
    b2Body_Enable(b->id);
  else
    b2Body_Disable(b->id);
}

LubStatus lub_phys2d_body(LubContext *ctx, LubWorldRef2d world, LubStr key,
                          const LubBodyOptions2d *options, LubBodyRef2d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.body";
  char name[PHYS_KEY_MAX];
  PhysWorld *w = check_begun(app, world, fn);
  if (!w || !check_key(app, key, name, fn) ||
      !CHECK_FINITE(
          app, fn,
          "Position, Angle, Velocity, AngularVelocity and GravityScale",
          options->position.x, options->position.y, options->angle,
          options->velocity.x, options->velocity.y, options->angular_velocity,
          options->gravity_scale) ||
      !CHECK_NOT_NEGATIVE(app, fn,
                          "SleepThreshold, LinearDamping and AngularDamping",
                          options->sleep_threshold, options->linear_damping,
                          options->angular_damping))
    return LUB_ERROR;
  if (options->type < LUB_PHYS2D_BODY_TYPE_STATIC ||
      options->type > LUB_PHYS2D_BODY_TYPE_DYNAMIC)
    return lub_api_fail(app, "%s: no such Type: %d", fn, (int)options->type);

  PhysBody *b = entry_find(w->bodies, BODY_BUCKETS, name);
  uint64_t made = hash_body(options);
  if (!b || b->entry.made != made) {
    if (b) {
      unmake_body(b);
    } else {
      b = entry_add(w->state, w->bodies, BODY_BUCKETS, name, sizeof(PhysBody),
                    PHYS_HANDLE_BODY);
      b->world = w;
    }
    make_body(b, options);
    b->entry.made = made;
  }
  apply_body(b, options);
  b->entry.seen = w->generation;
  *out = (LubBodyRef2d){b->entry.handle};
  return LUB_OK;
}

// ----------------------------------------------------------------- shape

// A form as Box2D takes it.
typedef struct Form {
  LubPhys2dShapeKind kind;
  b2Circle circle;
  b2Capsule capsule;
  b2Segment segment;
  b2Polygon polygon; // also of a box
} Form;

static bool read_box(App *app, const char *fn, const LubBoxShape2d *box,
                     Form *out) {
  float hx = box->half_size.x, hy = box->half_size.y;
  if (!CHECK_FINITE(app, fn, "a value of BoxShape2d", hx, hy, box->center.x,
                    box->center.y, box->angle))
    return false;
  if (hx <= 0.0f || hy <= 0.0f) {
    lub_api_fail(app, "%s: HalfSize of a box must be above 0", fn);
    return false;
  }
  bool moved =
      box->center.x != 0.0f || box->center.y != 0.0f || box->angle != 0.0f;
  out->kind = LUB_PHYS2D_SHAPE_KIND_BOX;
  out->polygon =
      moved ? b2MakeOffsetBox(hx, hy, b2_of(box->center), b2MakeRot(box->angle))
            : b2MakeBox(hx, hy);
  return true;
}

static bool read_circle(App *app, const char *fn, const LubCircleShape2d *c,
                        Form *out) {
  if (!CHECK_FINITE(app, fn, "a value of CircleShape2d", c->radius, c->center.x,
                    c->center.y))
    return false;
  if (c->radius <= 0.0f) {
    lub_api_fail(app, "%s: Radius of a circle must be above 0", fn);
    return false;
  }
  out->kind = LUB_PHYS2D_SHAPE_KIND_CIRCLE;
  out->circle = (b2Circle){b2_of(c->center), c->radius};
  return true;
}

static bool read_ends(App *app, const char *fn, LubVec2 a, LubVec2 b) {
  if (!CHECK_FINITE(app, fn, "A and B", a.x, a.y, b.x, b.y))
    return false;
  if (too_close(b2_of(a), b2_of(b))) {
    lub_api_fail(app, "%s: A and B must be more than %g apart", fn,
                 (double)B2_LINEAR_SLOP);
    return false;
  }
  return true;
}

static bool read_capsule(App *app, const char *fn, const LubCapsuleShape2d *c,
                         Form *out) {
  if (!read_ends(app, fn, c->a, c->b) ||
      !CHECK_FINITE(app, fn, "Radius", c->radius))
    return false;
  if (c->radius <= 0.0f) {
    lub_api_fail(app, "%s: Radius of a capsule must be above 0", fn);
    return false;
  }
  out->kind = LUB_PHYS2D_SHAPE_KIND_CAPSULE;
  out->capsule = (b2Capsule){b2_of(c->a), b2_of(c->b), c->radius};
  return true;
}

static bool read_segment(App *app, const char *fn, const LubSegmentShape2d *s,
                         Form *out) {
  if (!read_ends(app, fn, s->a, s->b))
    return false;
  out->kind = LUB_PHYS2D_SHAPE_KIND_SEGMENT;
  out->segment = (b2Segment){b2_of(s->a), b2_of(s->b)};
  return true;
}

static bool read_polygon(App *app, const char *fn, const LubPolygonShape2d *p,
                         Form *out) {
  if (p->points_count < 3 || p->points_count > B2_MAX_POLYGON_VERTICES) {
    lub_api_fail(app, "%s: a polygon has 3 to %d points, not %d", fn,
                 B2_MAX_POLYGON_VERTICES, (int)p->points_count);
    return false;
  }
  if (!CHECK_NOT_NEGATIVE(app, fn, "Radius of a polygon", p->radius))
    return false;
  b2Vec2 points[B2_MAX_POLYGON_VERTICES];
  for (int32_t i = 0; i < p->points_count; ++i) {
    points[i] = b2_of(p->points[i]);
    if (!CHECK_FINITE(app, fn, "a point", points[i].x, points[i].y))
      return false;
  }
  b2Hull hull = b2ComputeHull(points, p->points_count);
  if (hull.count < 3) {
    lub_api_fail(app, "%s: the points of a polygon must span an area", fn);
    return false;
  }
  out->kind = LUB_PHYS2D_SHAPE_KIND_POLYGON;
  out->polygon = b2MakePolygon(&hull, p->radius);
  return true;
}

static bool read_form(App *app, const char *fn, const LubShape2d *form,
                      Form *out) {
  switch (form->which) {
  case LUB_SHAPE2D_BOX_SHAPE2D:
    return read_box(app, fn, &form->of.box_shape2d, out);
  case LUB_SHAPE2D_CIRCLE_SHAPE2D:
    return read_circle(app, fn, &form->of.circle_shape2d, out);
  case LUB_SHAPE2D_CAPSULE_SHAPE2D:
    return read_capsule(app, fn, &form->of.capsule_shape2d, out);
  case LUB_SHAPE2D_SEGMENT_SHAPE2D:
    return read_segment(app, fn, &form->of.segment_shape2d, out);
  case LUB_SHAPE2D_POLYGON_SHAPE2D:
    return read_polygon(app, fn, &form->of.polygon_shape2d, out);
  }
  lub_api_fail(app, "%s: no such form: %d", fn, (int)form->which);
  return false;
}

static uint64_t hash_form(uint64_t h, const LubShape2d *form) {
  h = phys_hash_i64(h, form->which);
  switch (form->which) {
  case LUB_SHAPE2D_BOX_SHAPE2D: {
    const LubBoxShape2d *box = &form->of.box_shape2d;
    h = hash_vec2(h, box->half_size);
    h = hash_vec2(h, box->center);
    return phys_hash_f32(h, box->angle);
  }
  case LUB_SHAPE2D_CIRCLE_SHAPE2D:
    h = phys_hash_f32(h, form->of.circle_shape2d.radius);
    return hash_vec2(h, form->of.circle_shape2d.center);
  case LUB_SHAPE2D_CAPSULE_SHAPE2D:
    h = hash_vec2(h, form->of.capsule_shape2d.a);
    h = hash_vec2(h, form->of.capsule_shape2d.b);
    return phys_hash_f32(h, form->of.capsule_shape2d.radius);
  case LUB_SHAPE2D_SEGMENT_SHAPE2D:
    h = hash_vec2(h, form->of.segment_shape2d.a);
    return hash_vec2(h, form->of.segment_shape2d.b);
  case LUB_SHAPE2D_POLYGON_SHAPE2D: {
    const LubPolygonShape2d *p = &form->of.polygon_shape2d;
    h = phys_hash_i64(h, p->points_count);
    for (int32_t i = 0; i < p->points_count; ++i)
      h = hash_vec2(h, p->points[i]);
    return phys_hash_f32(h, p->radius);
  }
  }
  return h;
}

static uint64_t hash_shape(const LubShape2d *form, const LubShapeOptions *o) {
  uint64_t h = phys_hash_init();
  h = phys_hash_i64(h, o->version);
  h = phys_hash_bool(h, o->sensor);
  h = hash_filter(h, o->filter);
  return hash_form(h, form);
}

// What is missing here, apply_shape sets.
static void make_shape(PhysShape *s, const Form *form,
                       const LubShapeOptions *o) {
  b2ShapeDef def = b2DefaultShapeDef();
  def.userData = s;
  def.density = o->density;
  def.isSensor = o->sensor;
  def.filter = filter_of(o->filter);
  // Box2D asks the filter of Step only about pairs with a shape that has this.
  def.enableCustomFiltering = true;
  s->kind = form->kind;
  switch (form->kind) {
  case LUB_PHYS2D_SHAPE_KIND_CIRCLE:
    s->id = b2CreateCircleShape(s->body->id, &def, &form->circle);
    break;
  case LUB_PHYS2D_SHAPE_KIND_CAPSULE:
    s->id = b2CreateCapsuleShape(s->body->id, &def, &form->capsule);
    break;
  case LUB_PHYS2D_SHAPE_KIND_SEGMENT:
    s->id = b2CreateSegmentShape(s->body->id, &def, &form->segment);
    break;
  default:
    s->id = b2CreatePolygonShape(s->body->id, &def, &form->polygon);
    break;
  }
}

static void set_text(char **text, LubStr value) {
  if (value.len > 0 && *text && lub_str_eq(value, *text))
    return;
  if (!phys_owned_string_set(text, value))
    need(NULL);
}

// False when m has these already. To set them all the same makes Box2D work the
// contacts of the shape out again (set_recycling).
static bool change_material(b2SurfaceMaterial *m, float friction,
                            float restitution, int32_t material_id) {
  if (m->friction == friction && m->restitution == restitution &&
      m->userMaterialId == (uint64_t)material_id)
    return false;
  m->friction = friction;
  m->restitution = restitution;
  m->userMaterialId = (uint64_t)material_id;
  return true;
}

static void apply_shape(PhysShape *s, const LubShapeOptions *o) {
  b2Shape_SetDensity(s->id, o->density, true);
  b2SurfaceMaterial m = b2Shape_GetSurfaceMaterial(s->id);
  if (change_material(&m, o->friction, o->restitution, o->material_id))
    b2Shape_SetSurfaceMaterial(s->id, &m);
  b2Shape_EnableContactEvents(s->id, o->contact_events);
  b2Shape_EnableSensorEvents(s->id, o->sensor_events);
  if (b2Shape_AreHitEventsEnabled(s->id) != o->hit_events)
    b2Shape_EnableHitEvents(s->id, o->hit_events);
  if (b2Shape_ArePreSolveEventsEnabled(s->id) != o->pre_solve)
    b2Shape_EnablePreSolveEvents(s->id, o->pre_solve);
  set_text(&s->tag, o->tag);
  set_text(&s->material_name, o->material_name);
}

LubStatus lub_phys2d_shape(LubContext *ctx, LubBodyRef2d body, LubStr key,
                           const LubShape2d *form,
                           const LubShapeOptions *options) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.shape";
  char name[PHYS_KEY_MAX];
  PhysBody *b = check_body(app, body, fn);
  if (!b || !check_stays(app, b, fn) || !check_key(app, key, name, fn) ||
      !CHECK_NOT_NEGATIVE(app, fn, "Density, Friction and Restitution",
                          options->density, options->friction,
                          options->restitution))
    return LUB_ERROR;

  PhysShape *s = entry_find(b->shapes, SHAPE_BUCKETS, name);
  uint64_t made = hash_shape(form, options);
  if (!s || s->entry.made != made) {
    Form f;
    if (!read_form(app, fn, form, &f))
      return LUB_ERROR;
    if (s) {
      unmake_shape(s);
    } else {
      s = entry_add(b->world->state, b->shapes, SHAPE_BUCKETS, name,
                    sizeof(PhysShape), PHYS_HANDLE_SHAPE);
      s->body = b;
    }
    make_shape(s, &f, options);
    s->entry.made = made;
    // Finite numbers can still be too large to work with.
    if (B2_IS_NULL(s->id)) {
      entry_unlink(b->shapes, SHAPE_BUCKETS, &s->entry);
      shape_free(s);
      return lub_api_fail(app, "%s: Box2D cannot make this form", fn);
    }
  }
  apply_shape(s, options);
  s->entry.seen = b->world->generation;
  return LUB_OK;
}

// ----------------------------------------------------------------- chain

static uint64_t hash_chain(const LubChainOptions2d *o) {
  uint64_t h = phys_hash_init();
  h = phys_hash_i64(h, o->version);
  h = phys_hash_bool(h, o->loop);
  return hash_filter(h, o->filter);
}

// The points and materials of a chain that is to be made, in the memory of the
// frame.
static bool read_chain(App *app, const char *fn, const LubVec2 *from,
                       int32_t count, const LubChainOptions2d *o,
                       b2Vec2 **out_points, b2SurfaceMaterial **out_materials) {
  if (count < 4) {
    lub_api_fail(app, "%s: a chain has 4 points or more, not %d", fn,
                 (int)count);
    return false;
  }
  if (o->materials_count != 0 && o->materials_count != count) {
    lub_api_fail(app, "%s: %d materials for %d points", fn,
                 (int)o->materials_count, (int)count);
    return false;
  }
  b2Vec2 *points = lub_api_frame_memory(app, (size_t)count * sizeof(*points));
  for (int32_t i = 0; i < count; ++i) {
    points[i] = b2_of(from[i]);
    if (!CHECK_FINITE(app, fn, "a point", points[i].x, points[i].y))
      return false;
  }
  for (int32_t i = o->loop ? 0 : 1; i < count; ++i) {
    int32_t before = i > 0 ? i - 1 : count - 1;
    if (too_close(points[before], points[i])) {
      lub_api_fail(app, "%s: points %d and %d must be more than %g apart", fn,
                   (int)before, (int)i, (double)B2_LINEAR_SLOP);
      return false;
    }
  }
  b2SurfaceMaterial *materials = lub_api_frame_memory(
      app, (size_t)o->materials_count * sizeof(*materials));
  for (int32_t i = 0; i < o->materials_count; ++i) {
    const LubSurfaceMaterial *m = &o->materials[i];
    if (!CHECK_NOT_NEGATIVE(app, fn, "Friction and Restitution of a material",
                            m->friction, m->restitution))
      return false;
    materials[i] = b2DefaultSurfaceMaterial();
    materials[i].friction = m->friction;
    materials[i].restitution = m->restitution;
    materials[i].userMaterialId = (uint64_t)m->material_id;
  }
  *out_points = points;
  *out_materials = materials;
  return true;
}

// What is missing here, apply_chain sets.
static void make_chain(PhysShape *c, const b2Vec2 *points, int32_t count,
                       const b2SurfaceMaterial *materials,
                       const LubChainOptions2d *o) {
  b2ChainDef def = b2DefaultChainDef();
  def.userData = c;
  def.filter = filter_of(o->filter);
  def.isLoop = o->loop;
  if (o->loop) {
    def.points = points;
    def.pointCount = count;
  } else {
    // The first and the last point of an open chain are ghosts: they tell the
    // segment beside them where the chain goes on, and nothing collides with
    // them. Box2D takes the two apart from the points.
    def.ghost1 = points[0];
    def.points = points + 1;
    def.pointCount = count - 2;
    def.ghost2 = points[count - 1];
  }
  c->point_materials = o->materials_count > 0;
  if (c->point_materials) {
    // The game gives a material for each point, and a segment has the one of
    // the point where it starts. Box2D wants one for each segment.
    def.materials = o->loop ? materials : materials + 1;
    def.materialCount = o->loop ? def.pointCount : def.pointCount - 1;
  }
  c->kind = LUB_PHYS2D_SHAPE_KIND_CHAIN_SEGMENT;
  c->chain = b2CreateChain(c->body->id, &def);
  c->sensor_events = def.enableSensorEvents;
}

static void apply_chain(PhysShape *c, const LubChainOptions2d *o) {
  b2SurfaceMaterial m = b2Chain_GetSurfaceMaterial(c->chain, 0);
  if (!c->point_materials &&
      change_material(&m, o->friction, o->restitution, o->material_id)) {
    int32_t count;
    const b2ShapeId *ids = chain_segment_ids(c, &count);
    // The setter of the chain leaves the contacts as they are
    for (int32_t i = 0; i < count; ++i)
      b2Shape_SetSurfaceMaterial(ids[i], &m);
  }
  if (c->sensor_events != o->sensor_events) {
    int32_t count;
    const b2ShapeId *ids = chain_segment_ids(c, &count);
    for (int32_t i = 0; i < count; ++i)
      b2Shape_EnableSensorEvents(ids[i], o->sensor_events);
    c->sensor_events = o->sensor_events;
  }
  set_text(&c->tag, o->tag);
  set_text(&c->material_name, o->material_name);
}

LubStatus lub_phys2d_chain(LubContext *ctx, LubBodyRef2d body, LubStr key,
                           const LubVec2 *points, int32_t points_count,
                           const LubChainOptions2d *options) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.chain";
  char name[PHYS_KEY_MAX];
  PhysBody *b = check_body(app, body, fn);
  if (!b || !check_stays(app, b, fn) || !check_key(app, key, name, fn) ||
      !CHECK_NOT_NEGATIVE(app, fn, "Friction and Restitution",
                          options->friction, options->restitution))
    return LUB_ERROR;

  PhysShape *c = entry_find(b->chains, CHAIN_BUCKETS, name);
  uint64_t made = hash_chain(options);
  if (!c || c->entry.made != made ||
      !version_is(&app->versions, &c->version, options->version)) {
    b2Vec2 *own_points;
    b2SurfaceMaterial *materials;
    if (!read_chain(app, fn, points, points_count, options, &own_points,
                    &materials))
      return LUB_ERROR;
    if (c) {
      unmake_shape(c);
    } else {
      c = entry_add(b->world->state, b->chains, CHAIN_BUCKETS, name,
                    sizeof(PhysShape), PHYS_HANDLE_CHAIN);
      c->body = b;
      uint64_t of = version_key(VERSION_PHYS2D, b->world->entry.key);
      c->version.key = version_key(version_key(of, b->entry.key), name);
    }
    make_chain(c, own_points, points_count, materials, options);
    c->entry.made = made;
    version_give(&app->versions, &c->version, options->version);
  }
  apply_chain(c, options);
  c->entry.seen = b->world->generation;
  return LUB_OK;
}

// ----------------------------------------------------------------- joint

// The parts that most kinds of joint have. One that is off is all 0.
typedef struct JointParts {
  bool spring_on, limit_on, motor_on;
  LubJointSpring spring;
  LubJointLimit limit;
  LubJointMotor motor;
} JointParts;

static LubJointSpring spring_or_0(bool on, LubJointSpring spring) {
  return on ? spring : (LubJointSpring){0};
}

#define JOINT_PARTS(joint)                                                     \
  (JointParts) {                                                               \
    .spring_on = (joint).has_spring, .limit_on = (joint).has_limit,            \
    .motor_on = (joint).has_motor,                                             \
    .spring = spring_or_0((joint).has_spring, (joint).spring),                 \
    .limit = (joint).has_limit ? (joint).limit : (LubJointLimit){0},           \
    .motor = (joint).has_motor ? (joint).motor : (LubJointMotor){0},           \
  }

static bool check_spring(App *app, const char *fn, LubJointSpring s) {
  return CHECK_NOT_NEGATIVE(app, fn, "Hertz and DampingRatio of a spring",
                            s.hertz, s.damping_ratio);
}

// Box2D knows no turns, so an angle outside of these is never reached.
static bool check_angle(App *app, const char *fn, const char *what,
                        float angle) {
  if (fabsf(angle) <= B2_PI)
    return true;
  lub_api_fail(app, "%s: %s must be from -pi to pi", fn, what);
  return false;
}

static bool check_parts(App *app, const char *fn, const JointParts *p) {
  if (!check_spring(app, fn, p->spring) ||
      !CHECK_FINITE(app, fn, "Limit and Speed", p->limit.lower, p->limit.upper,
                    p->motor.speed) ||
      !CHECK_NOT_NEGATIVE(app, fn, "MaxStrength of a motor",
                          p->motor.max_strength))
    return false;
  if (p->limit.lower > p->limit.upper) {
    lub_api_fail(app, "%s: Lower of a limit is above Upper", fn);
    return false;
  }
  return true;
}

static uint64_t hash_spring(uint64_t h, LubJointSpring s) {
  return phys_hash_f32(phys_hash_f32(h, s.hertz), s.damping_ratio);
}

static uint64_t hash_parts(uint64_t h, const JointParts *p) {
  h = phys_hash_bool(h, p->spring_on);
  h = phys_hash_bool(h, p->limit_on);
  h = phys_hash_bool(h, p->motor_on);
  h = hash_spring(h, p->spring);
  h = phys_hash_f32(h, p->limit.lower);
  h = phys_hash_f32(h, p->limit.upper);
  h = phys_hash_f32(h, p->motor.speed);
  return phys_hash_f32(h, p->motor.max_strength);
}

// The values that are applied to a living joint: checks them and gives their
// hash.
static bool check_joint_kind(App *app, const char *fn, const LubJointKind2d *k,
                             uint64_t *applied) {
  uint64_t h = phys_hash_init();
  JointParts p = {0};
  switch (k->which) {
  case LUB_JOINT_KIND2D_DISTANCE_JOINT2D: {
    const LubDistanceJoint2d *o = &k->of.distance_joint2d;
    p = JOINT_PARTS(*o);
    if (!CHECK_FINITE(app, fn, "Length", o->length))
      return false;
    if (o->length <= 0.0f) {
      lub_api_fail(app, "%s: Length must be above 0", fn);
      return false;
    }
    if (!CHECK_NOT_NEGATIVE(app, fn, "the Limit of a distance", p.limit.lower,
                            p.limit.upper))
      return false;
    h = phys_hash_f32(h, o->length);
    break;
  }
  case LUB_JOINT_KIND2D_FILTER_JOINT2D:
    break;
  case LUB_JOINT_KIND2D_MOTOR_JOINT2D: {
    const LubMotorJoint2d *o = &k->of.motor_joint2d;
    if (!CHECK_FINITE(app, fn, "Velocity and AngularVelocity", o->velocity.x,
                      o->velocity.y, o->angular_velocity) ||
        !CHECK_NOT_NEGATIVE(
            app, fn, "MaxForce, MaxTorque, MaxSpringForce and MaxSpringTorque",
            o->max_force, o->max_torque, o->max_spring_force,
            o->max_spring_torque) ||
        !check_spring(app, fn, o->linear_spring) ||
        !check_spring(app, fn, o->angular_spring))
      return false;
    h = hash_vec2(h, o->velocity);
    h = phys_hash_f32(h, o->angular_velocity);
    h = phys_hash_f32(h, o->max_force);
    h = phys_hash_f32(h, o->max_torque);
    h = hash_spring(h, o->linear_spring);
    h = hash_spring(h, o->angular_spring);
    h = phys_hash_f32(h, o->max_spring_force);
    h = phys_hash_f32(h, o->max_spring_torque);
    break;
  }
  case LUB_JOINT_KIND2D_PRISMATIC_JOINT2D:
    p = JOINT_PARTS(k->of.prismatic_joint2d);
    if (!CHECK_FINITE(app, fn, "Target", k->of.prismatic_joint2d.target))
      return false;
    h = phys_hash_f32(h, k->of.prismatic_joint2d.target);
    break;
  case LUB_JOINT_KIND2D_REVOLUTE_JOINT2D:
    p = JOINT_PARTS(k->of.revolute_joint2d);
    if (!check_angle(app, fn, "TargetAngle",
                     k->of.revolute_joint2d.target_angle) ||
        !check_angle(app, fn, "Lower of a limit", p.limit.lower) ||
        !check_angle(app, fn, "Upper of a limit", p.limit.upper))
      return false;
    h = phys_hash_f32(h, k->of.revolute_joint2d.target_angle);
    break;
  case LUB_JOINT_KIND2D_WELD_JOINT2D: {
    const LubWeldJoint2d *o = &k->of.weld_joint2d;
    LubJointSpring linear = spring_or_0(o->has_linear_spring, o->linear_spring);
    LubJointSpring angular =
        spring_or_0(o->has_angular_spring, o->angular_spring);
    if (!check_spring(app, fn, linear) || !check_spring(app, fn, angular))
      return false;
    h = hash_spring(h, linear);
    h = hash_spring(h, angular);
    break;
  }
  case LUB_JOINT_KIND2D_WHEEL_JOINT2D:
    p = JOINT_PARTS(k->of.wheel_joint2d);
    break;
  default:
    lub_api_fail(app, "%s: no such kind: %d", fn, (int)k->which);
    return false;
  }
  *applied = hash_parts(h, &p);
  return check_parts(app, fn, &p);
}

// The x axis of frame A. A kind without an axis has the one of the body.
static bool joint_axis(App *app, const char *fn, const LubJointKind2d *k,
                       b2Vec2 *out) {
  *out = (b2Vec2){1.0f, 0.0f};
  if (k->which == LUB_JOINT_KIND2D_PRISMATIC_JOINT2D)
    *out = b2_of(k->of.prismatic_joint2d.axis);
  if (k->which == LUB_JOINT_KIND2D_WHEEL_JOINT2D)
    *out = b2_of(k->of.wheel_joint2d.axis);
  if (!CHECK_FINITE(app, fn, "Axis", out->x, out->y))
    return false;
  float length_squared = b2LengthSquared(*out);
  if (length_squared <= 1e-12f || !isfinite(length_squared)) {
    lub_api_fail(app, "%s: Axis must be a direction, about 1 long", fn);
    return false;
  }
  *out = b2Normalize(*out);
  return true;
}

static uint64_t hash_joint(const LubJointOptions2d *o, b2Vec2 axis) {
  uint64_t h = phys_hash_init();
  h = phys_hash_i64(h, o->version);
  h = phys_hash_i64(h, o->kind.which);
  h = phys_hash_i64(h, o->body_a.id);
  h = phys_hash_i64(h, o->body_b.id);
  h = hash_vec2(h, o->anchor_a);
  h = hash_vec2(h, o->anchor_b);
  h = hash_vec2(h, vec2_of(axis));
  h = phys_hash_f32(h, o->rest_angle);
  return phys_hash_bool(h, o->collide_connected);
}

// Box2D holds a joint as a frame on each body and works to bring the two
// together. Frame A has the axis for its x. Frame B is turned back by the rest
// angle, by the inverse of the very rotation that a body of that angle gets
// (b2MakeRot is not exact), so that a body declared at the rest angle is at
// rest.
static b2JointDef joint_frames(b2JointDef def, PhysJoint *j,
                               const LubJointOptions2d *o, b2Vec2 axis) {
  b2Rot turn = {axis.x, axis.y};
  def.userData = j;
  def.bodyIdA = j->a->id;
  def.bodyIdB = j->b->id;
  def.localFrameA = (b2Transform){b2_of(o->anchor_a), turn};
  def.localFrameB = (b2Transform){b2_of(o->anchor_b),
                                  b2InvMulRot(b2MakeRot(o->rest_angle), turn)};
  def.collideConnected = o->collide_connected;
  return def;
}

// What is missing here, apply_joint sets.
static void make_joint(PhysJoint *j, b2WorldId world,
                       const LubJointOptions2d *o, b2Vec2 axis) {
  switch (o->kind.which) {
  case LUB_JOINT_KIND2D_DISTANCE_JOINT2D: {
    b2DistanceJointDef def = b2DefaultDistanceJointDef();
    def.base = joint_frames(def.base, j, o, axis);
    def.length = o->kind.of.distance_joint2d.length;
    j->id = b2CreateDistanceJoint(world, &def);
    j->type = LUB_PHYS2D_JOINT_TYPE_DISTANCE;
    break;
  }
  case LUB_JOINT_KIND2D_FILTER_JOINT2D: {
    b2FilterJointDef def = b2DefaultFilterJointDef();
    def.base = joint_frames(def.base, j, o, axis);
    // Keeping its bodies from colliding is all that this joint does.
    def.base.collideConnected = false;
    j->id = b2CreateFilterJoint(world, &def);
    j->type = LUB_PHYS2D_JOINT_TYPE_FILTER;
    break;
  }
  case LUB_JOINT_KIND2D_MOTOR_JOINT2D: {
    b2MotorJointDef def = b2DefaultMotorJointDef();
    def.base = joint_frames(def.base, j, o, axis);
    j->id = b2CreateMotorJoint(world, &def);
    j->type = LUB_PHYS2D_JOINT_TYPE_MOTOR;
    break;
  }
  case LUB_JOINT_KIND2D_PRISMATIC_JOINT2D: {
    b2PrismaticJointDef def = b2DefaultPrismaticJointDef();
    def.base = joint_frames(def.base, j, o, axis);
    j->id = b2CreatePrismaticJoint(world, &def);
    j->type = LUB_PHYS2D_JOINT_TYPE_PRISMATIC;
    break;
  }
  case LUB_JOINT_KIND2D_REVOLUTE_JOINT2D: {
    b2RevoluteJointDef def = b2DefaultRevoluteJointDef();
    def.base = joint_frames(def.base, j, o, axis);
    j->id = b2CreateRevoluteJoint(world, &def);
    j->type = LUB_PHYS2D_JOINT_TYPE_REVOLUTE;
    break;
  }
  case LUB_JOINT_KIND2D_WELD_JOINT2D: {
    b2WeldJointDef def = b2DefaultWeldJointDef();
    def.base = joint_frames(def.base, j, o, axis);
    j->id = b2CreateWeldJoint(world, &def);
    j->type = LUB_PHYS2D_JOINT_TYPE_WELD;
    break;
  }
  case LUB_JOINT_KIND2D_WHEEL_JOINT2D: {
    b2WheelJointDef def = b2DefaultWheelJointDef();
    def.base = joint_frames(def.base, j, o, axis);
    j->id = b2CreateWheelJoint(world, &def);
    j->type = LUB_PHYS2D_JOINT_TYPE_WHEEL;
    break;
  }
  }
}

static void apply_distance_joint(b2JointId id, const LubDistanceJoint2d *o) {
  // Setting the length also drops the impulses that hold the joint, so it must
  // be left alone when another value changed.
  float length = b2ClampFloat(o->length, B2_LINEAR_SLOP, B2_HUGE);
  if (b2DistanceJoint_GetRestLength(id) != length)
    b2DistanceJoint_SetRestLength(id, length);
  JointParts p = JOINT_PARTS(*o);
  // Without its spring the joint of the library is a rod, whatever its limit
  // and motor say. A spring of 0 Hz leaves the bodies to those two.
  b2DistanceJoint_EnableSpring(id, p.spring_on || p.limit_on || p.motor_on);
  b2DistanceJoint_SetSpringHertz(id, p.spring.hertz);
  b2DistanceJoint_SetSpringDampingRatio(id, p.spring.damping_ratio);
  b2DistanceJoint_EnableLimit(id, p.limit_on);
  b2DistanceJoint_SetLimits(id, p.limit.lower, p.limit.upper);
  b2DistanceJoint_EnableMotor(id, p.motor_on);
  b2DistanceJoint_SetTargetMotorSpeed(id, p.motor.speed);
  b2DistanceJoint_SetMaxMotorForce(id, p.motor.max_strength);
}

static void apply_motor_joint(b2JointId id, const LubMotorJoint2d *o) {
  b2MotorJoint_SetLinearVelocity(id, b2_of(o->velocity));
  b2MotorJoint_SetAngularVelocity(id, o->angular_velocity);
  b2MotorJoint_SetMaxVelocityForce(id, o->max_force);
  b2MotorJoint_SetMaxVelocityTorque(id, o->max_torque);
  b2MotorJoint_SetLinearHertz(id, o->linear_spring.hertz);
  b2MotorJoint_SetLinearDampingRatio(id, o->linear_spring.damping_ratio);
  b2MotorJoint_SetAngularHertz(id, o->angular_spring.hertz);
  b2MotorJoint_SetAngularDampingRatio(id, o->angular_spring.damping_ratio);
  b2MotorJoint_SetMaxSpringForce(id, o->max_spring_force);
  b2MotorJoint_SetMaxSpringTorque(id, o->max_spring_torque);
}

static void apply_prismatic_joint(b2JointId id, const LubPrismaticJoint2d *o) {
  JointParts p = JOINT_PARTS(*o);
  b2PrismaticJoint_EnableSpring(id, p.spring_on);
  b2PrismaticJoint_SetSpringHertz(id, p.spring.hertz);
  b2PrismaticJoint_SetSpringDampingRatio(id, p.spring.damping_ratio);
  b2PrismaticJoint_SetTargetTranslation(id, o->target);
  b2PrismaticJoint_EnableLimit(id, p.limit_on);
  b2PrismaticJoint_SetLimits(id, p.limit.lower, p.limit.upper);
  b2PrismaticJoint_EnableMotor(id, p.motor_on);
  b2PrismaticJoint_SetTargetMotorSpeed(id, p.motor.speed);
  b2PrismaticJoint_SetMaxMotorForce(id, p.motor.max_strength);
}

static void apply_revolute_joint(b2JointId id, const LubRevoluteJoint2d *o) {
  JointParts p = JOINT_PARTS(*o);
  b2RevoluteJoint_EnableSpring(id, p.spring_on);
  b2RevoluteJoint_SetSpringHertz(id, p.spring.hertz);
  b2RevoluteJoint_SetSpringDampingRatio(id, p.spring.damping_ratio);
  b2RevoluteJoint_SetTargetAngle(id, o->target_angle);
  b2RevoluteJoint_EnableLimit(id, p.limit_on);
  b2RevoluteJoint_SetLimits(id, p.limit.lower, p.limit.upper);
  b2RevoluteJoint_EnableMotor(id, p.motor_on);
  b2RevoluteJoint_SetTargetMotorSpeed(id, p.motor.speed);
  b2RevoluteJoint_SetMaxMotorTorque(id, p.motor.max_strength);
}

static void apply_weld_joint(b2JointId id, const LubWeldJoint2d *o) {
  // For Box2D, a spring of 0 hertz is a rigid weld.
  LubJointSpring linear = spring_or_0(o->has_linear_spring, o->linear_spring);
  LubJointSpring angular =
      spring_or_0(o->has_angular_spring, o->angular_spring);
  b2WeldJoint_SetLinearHertz(id, linear.hertz);
  b2WeldJoint_SetLinearDampingRatio(id, linear.damping_ratio);
  b2WeldJoint_SetAngularHertz(id, angular.hertz);
  b2WeldJoint_SetAngularDampingRatio(id, angular.damping_ratio);
}

static void apply_wheel_joint(b2JointId id, const LubWheelJoint2d *o) {
  JointParts p = JOINT_PARTS(*o);
  b2WheelJoint_EnableSpring(id, p.spring_on);
  b2WheelJoint_SetSpringHertz(id, p.spring.hertz);
  b2WheelJoint_SetSpringDampingRatio(id, p.spring.damping_ratio);
  b2WheelJoint_EnableLimit(id, p.limit_on);
  b2WheelJoint_SetLimits(id, p.limit.lower, p.limit.upper);
  b2WheelJoint_EnableMotor(id, p.motor_on);
  b2WheelJoint_SetTargetMotorSpeed(id, p.motor.speed);
  b2WheelJoint_SetMaxMotorTorque(id, p.motor.max_strength);
}

static void apply_joint(PhysJoint *j, const LubJointKind2d *k) {
  switch (k->which) {
  case LUB_JOINT_KIND2D_DISTANCE_JOINT2D:
    apply_distance_joint(j->id, &k->of.distance_joint2d);
    break;
  case LUB_JOINT_KIND2D_FILTER_JOINT2D:
    break;
  case LUB_JOINT_KIND2D_MOTOR_JOINT2D:
    apply_motor_joint(j->id, &k->of.motor_joint2d);
    break;
  case LUB_JOINT_KIND2D_PRISMATIC_JOINT2D:
    apply_prismatic_joint(j->id, &k->of.prismatic_joint2d);
    break;
  case LUB_JOINT_KIND2D_REVOLUTE_JOINT2D:
    apply_revolute_joint(j->id, &k->of.revolute_joint2d);
    break;
  case LUB_JOINT_KIND2D_WELD_JOINT2D:
    apply_weld_joint(j->id, &k->of.weld_joint2d);
    break;
  case LUB_JOINT_KIND2D_WHEEL_JOINT2D:
    apply_wheel_joint(j->id, &k->of.wheel_joint2d);
    break;
  }
}

static PhysBody *joint_body(App *app, const char *fn, const char *what,
                            PhysWorld *w, LubBodyRef2d ref) {
  PhysBody *b = check_ref(app, ref.id, PHYS_HANDLE_BODY, what, fn);
  if (!b)
    return NULL;
  if (b->world != w) {
    lub_api_fail(app, "%s: body '%s' is of another world", fn, b->entry.key);
    return NULL;
  }
  return check_stays(app, b, fn) ? b : NULL;
}

LubStatus lub_phys2d_joint(LubContext *ctx, LubWorldRef2d world, LubStr key,
                           const LubJointOptions2d *options) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.joint";
  char name[PHYS_KEY_MAX];
  PhysWorld *w = check_begun(app, world, fn);
  if (!w || !check_key(app, key, name, fn))
    return LUB_ERROR;
  PhysBody *a = joint_body(app, fn, "BodyA", w, options->body_a);
  PhysBody *b = a ? joint_body(app, fn, "BodyB", w, options->body_b) : NULL;
  if (!b)
    return LUB_ERROR;
  if (a == b)
    return lub_api_fail(app, "%s: BodyA and BodyB are both '%s'", fn,
                        a->entry.key);
  b2Vec2 axis;
  uint64_t applied;
  if (!CHECK_FINITE(app, fn, "AnchorA, AnchorB and RestAngle",
                    options->anchor_a.x, options->anchor_a.y,
                    options->anchor_b.x, options->anchor_b.y,
                    options->rest_angle) ||
      !joint_axis(app, fn, &options->kind, &axis) ||
      !check_joint_kind(app, fn, &options->kind, &applied))
    return LUB_ERROR;

  PhysJoint *j = entry_find(w->joints, JOINT_BUCKETS, name);
  uint64_t made = hash_joint(options, axis);
  if (!j || j->entry.made != made) {
    if (j)
      b2DestroyJoint(j->id);
    else
      j = entry_add(w->state, w->joints, JOINT_BUCKETS, name, sizeof(PhysJoint),
                    PHYS_HANDLE_JOINT);
    j->a = a;
    j->b = b;
    make_joint(j, w->id, options, axis);
    apply_joint(j, &options->kind);
    j->entry.made = made;
  } else if (j->applied != applied) {
    apply_joint(j, &options->kind);
    // A motor that starts moves bodies that have come to rest.
    b2Joint_WakeBodies(j->id);
  }
  j->applied = applied;
  j->entry.seen = w->generation;
  return LUB_OK;
}

// ------------------------------------------------------------------ step

// What Step got from the game, for the callbacks of Box2D.
typedef struct StepFunctions {
  App *app;
  bool (*filter)(void *user, const LubShapeView2d *, const LubShapeView2d *);
  void *filter_user;
  bool (*pre_solve)(void *user, const LubContact2d *);
  void *pre_solve_user;
  float (*friction)(void *user, LubMaterialValue, LubMaterialValue);
  void *friction_user;
  float (*restitution)(void *user, LubMaterialValue, LubMaterialValue);
  void *restitution_user;
} StepFunctions;

// Box2D gives no context to the functions that mix materials.
static const StepFunctions *g_mixing;

static bool on_filter(b2ShapeId a, b2ShapeId b, void *context) {
  const StepFunctions *f = context;
  LubShapeView2d view_a = give_shape(f->app, a);
  LubShapeView2d view_b = give_shape(f->app, b);
  f->app->phys.callback_depth++;
  bool collide = f->filter(f->filter_user, &view_a, &view_b);
  f->app->phys.callback_depth--;
  return collide;
}

static bool ask_pre_solve(const StepFunctions *f, const LubContact2d *contact) {
  f->app->phys.callback_depth++;
  bool solve = f->pre_solve(f->pre_solve_user, contact);
  f->app->phys.callback_depth--;
  return solve;
}

static LubContact2d contact_of(App *app, b2ShapeId a, b2ShapeId b,
                               const b2Manifold *m) {
  LubContact2d contact = {
      .a = give_shape(app, a),
      .b = give_shape(app, b),
      .normal = vec2_of(m->normal),
      .point_count = m->pointCount,
  };
  if (m->pointCount > 0) {
    // Box2D holds a point as the way to it from the center of mass.
    b2Vec2 center = b2Body_GetWorldCenter(b2Shape_GetBody(a));
    contact.point = vec2_of(b2Add(center, m->points[0].anchorA));
    contact.separation = m->points[0].separation;
  }
  return contact;
}

// Box2D comes with a contact in two places: with the points of two shapes that
// touch, before it solves them, and with the hit of a fast body, before it
// stops the body there. A contact that the game refuses, like that of a one-way
// platform, has to be refused in both.
static void on_pre_solve(b2ShapeId a, b2ShapeId b, b2Manifold *manifold,
                         void *context) {
  const StepFunctions *f = context;
  LubContact2d contact = contact_of(f->app, a, b, manifold);
  if (!ask_pre_solve(f, &contact))
    manifold->pointCount = 0;
}

static bool on_pre_continuous(b2ShapeId a, b2ShapeId b, b2Vec2 point,
                              b2Vec2 normal, void *context) {
  const StepFunctions *f = context;
  LubContact2d contact = {
      .a = give_shape(f->app, a),
      .b = give_shape(f->app, b),
      .normal = vec2_of(normal),
      .point_count = 1,
      .point = vec2_of(point),
  };
  return ask_pre_solve(f, &contact);
}

static float on_friction(float a, uint64_t material_a, float b,
                         uint64_t material_b) {
  const StepFunctions *f = g_mixing;
  f->app->phys.callback_depth++;
  float mixed =
      f->friction(f->friction_user, (LubMaterialValue){a, (int32_t)material_a},
                  (LubMaterialValue){b, (int32_t)material_b});
  f->app->phys.callback_depth--;
  return mixed;
}

static float on_restitution(float a, uint64_t material_a, float b,
                            uint64_t material_b) {
  const StepFunctions *f = g_mixing;
  f->app->phys.callback_depth++;
  float mixed = f->restitution(f->restitution_user,
                               (LubMaterialValue){a, (int32_t)material_a},
                               (LubMaterialValue){b, (int32_t)material_b});
  f->app->phys.callback_depth--;
  return mixed;
}

// Without a function, Box2D itself mixes as Phys2d.Step says.
static void set_functions(b2WorldId world, StepFunctions *f) {
  b2World_SetCustomFilterCallback(world, f->filter ? on_filter : NULL, f);
  b2World_SetPreSolveCallback(world, f->pre_solve ? on_pre_solve : NULL,
                              f->pre_solve ? on_pre_continuous : NULL, f);
  b2World_SetFrictionCallback(world, f->friction ? on_friction : NULL);
  b2World_SetRestitutionCallback(world, f->restitution ? on_restitution : NULL);
}

static void prune_joints(PhysWorld *w) {
  for (uint32_t i = 0; i < JOINT_BUCKETS; ++i) {
    for (PhysEntry **at = &w->joints[i]; *at;) {
      PhysEntry *e = *at;
      if (e->seen == w->generation) {
        at = &e->next;
      } else {
        *at = e->next;
        destroy_joint(w->state, (PhysJoint *)e);
      }
    }
  }
}

static void prune_shapes(PhysEntry **table, uint32_t buckets,
                         uint64_t generation) {
  for (uint32_t i = 0; i < buckets; ++i) {
    for (PhysEntry **at = &table[i]; *at;) {
      PhysEntry *e = *at;
      if (e->seen == generation) {
        at = &e->next;
      } else {
        *at = e->next;
        destroy_shape(e);
      }
    }
  }
}

static void prune_world(PhysWorld *w) {
  prune_joints(w);
  for (uint32_t i = 0; i < BODY_BUCKETS; ++i) {
    for (PhysEntry **at = &w->bodies[i]; *at;) {
      PhysBody *b = (PhysBody *)*at;
      if (b->entry.seen == w->generation) {
        prune_shapes(b->shapes, SHAPE_BUCKETS, w->generation);
        prune_shapes(b->chains, CHAIN_BUCKETS, w->generation);
        at = &b->entry.next;
      } else {
        *at = b->entry.next;
        unmake_body(b);
        entry_free(w->state, &b->entry);
      }
    }
  }
}

// Box2D uses a force up in the next fixed step. force_share is the part of a
// force that does there what the force does in the dt of the Step.
static void run_command(PhysWorld *w, const PhysCommand *c, float force_share) {
  if (c->kind == COMMAND_EXPLODE) {
    b2World_Explode(w->id, &c->explosion);
    return;
  }
  b2BodyId id = c->target;
  if (!b2Body_IsValid(id)) {
    PhysBody *b =
        phys_handle_get(&w->state->handles, c->body, PHYS_HANDLE_BODY);
    if (b)
      log_error(
          "phys2d.step: body '%s' was made anew after a force or a velocity "
          "was given to it, which is dropped",
          b->entry.key);
    return;
  }
  switch (c->kind) {
  case COMMAND_FORCE:
    b2Body_ApplyForceToCenter(id, b2MulSV(force_share, c->vector), c->wake);
    return;
  case COMMAND_FORCE_AT:
    b2Body_ApplyForce(id, b2MulSV(force_share, c->vector), c->point, c->wake);
    return;
  case COMMAND_IMPULSE:
    b2Body_ApplyLinearImpulseToCenter(id, c->vector, c->wake);
    return;
  case COMMAND_IMPULSE_AT:
    b2Body_ApplyLinearImpulse(id, c->vector, c->point, c->wake);
    return;
  case COMMAND_TORQUE:
    b2Body_ApplyTorque(id, force_share * c->scalar, c->wake);
    return;
  case COMMAND_ANGULAR_IMPULSE:
    b2Body_ApplyAngularImpulse(id, c->scalar, c->wake);
    return;
  case COMMAND_VELOCITY:
    // Box2D wakes a body for a velocity whether it is asked to or not.
    if (!c->wake && !b2Body_IsAwake(id))
      return;
    b2Body_SetLinearVelocity(id, c->vector);
    b2Body_SetAngularVelocity(id, c->scalar);
    break;
  case COMMAND_TELEPORT:
    b2Body_SetTransform(id, c->vector, b2MakeRot(c->scalar));
    break;
  case COMMAND_TARGET:
    b2Body_SetTargetTransform(id,
                              (b2Transform){c->vector, b2MakeRot(c->scalar)},
                              c->seconds, c->wake);
    return;
  case COMMAND_MASS:
    b2Body_SetMassData(id, c->mass);
    break;
  case COMMAND_EXPLODE:
    return;
  }
  if (c->wake)
    b2Body_SetAwake(id, true);
}

static void run_commands(PhysWorld *w, float dt) {
  const PhysCommand *commands = w->commands.items;
  float longest = (float)w->max_steps * w->fixed_dt;
  float force_share = b2ClampFloat(dt, 0, longest) / w->fixed_dt;
  for (int32_t i = 0; i < w->commands.count; ++i)
    run_command(w, &commands[i], force_share);
  w->commands.count = 0;
}

static int compare_buried(const void *a, const void *b) {
  uint64_t x = ((const PhysBuried *)a)->id, y = ((const PhysBuried *)b)->id;
  return (x > y) - (x < y);
}

// The shape of an event, which can be gone by now. The buried ones are sorted.
static LubShapeView2d event_view(const PhysWorld *w, b2ShapeId id) {
  if (b2Shape_IsValid(id))
    return keep_view(live_view(id));
  PhysBuried key = {.id = b2StoreShapeId(id)};
  const PhysBuried *found =
      SDL_bsearch(&key, w->buried.items, (size_t)w->buried.count, sizeof(key),
                  compare_buried);
  return keep_view(found ? found->view : (LubShapeView2d){0});
}

static LubContactEvent2d *push_contact(PhysWorld *w, LubPhys2dEventKind kind,
                                       b2ShapeId a, b2ShapeId b) {
  LubContactEvent2d *e =
      list_push(&w->contacts[kind], sizeof(LubContactEvent2d));
  e->a = event_view(w, a);
  e->b = event_view(w, b);
  return e;
}

static void read_contact_events(PhysWorld *w) {
  b2ContactEvents events = b2World_GetContactEvents(w->id);
  for (int i = 0; i < events.beginCount; ++i) {
    const b2ContactBeginTouchEvent *from = &events.beginEvents[i];
    LubContactEvent2d *e = push_contact(w, LUB_PHYS2D_EVENT_KIND_BEGIN,
                                        from->shapeIdA, from->shapeIdB);
    // The point is not in the event but in the contact, which can have ended
    // in the same step.
    if (!b2Contact_IsValid(from->contactId))
      continue;
    b2Manifold m = b2Contact_GetData(from->contactId).manifold;
    e->normal = vec2_of(m.normal);
    if (m.pointCount > 0) {
      b2Vec2 center = b2Body_GetWorldCenter(b2Shape_GetBody(from->shapeIdA));
      e->point = vec2_of(b2Add(center, m.points[0].anchorA));
    }
  }
  for (int i = 0; i < events.endCount; ++i)
    push_contact(w, LUB_PHYS2D_EVENT_KIND_END, events.endEvents[i].shapeIdA,
                 events.endEvents[i].shapeIdB);
  for (int i = 0; i < events.hitCount; ++i) {
    const b2ContactHitEvent *from = &events.hitEvents[i];
    LubContactEvent2d *e = push_contact(w, LUB_PHYS2D_EVENT_KIND_HIT,
                                        from->shapeIdA, from->shapeIdB);
    e->point = vec2_of(from->point);
    e->normal = vec2_of(from->normal);
    e->approach_speed = from->approachSpeed;
  }
}

static void push_sensor(PhysWorld *w, LubPhys2dEventKind kind, b2ShapeId sensor,
                        b2ShapeId visitor) {
  LubSensorEvent2d *e = list_push(&w->sensors[kind], sizeof(LubSensorEvent2d));
  e->sensor = event_view(w, sensor);
  e->visitor = event_view(w, visitor);
}

static void read_sensor_events(PhysWorld *w) {
  b2SensorEvents events = b2World_GetSensorEvents(w->id);
  for (int i = 0; i < events.beginCount; ++i)
    push_sensor(w, LUB_PHYS2D_EVENT_KIND_BEGIN,
                events.beginEvents[i].sensorShapeId,
                events.beginEvents[i].visitorShapeId);
  for (int i = 0; i < events.endCount; ++i)
    push_sensor(w, LUB_PHYS2D_EVENT_KIND_END, events.endEvents[i].sensorShapeId,
                events.endEvents[i].visitorShapeId);
}

// A body has one event for the whole Step: where it is at the end, and whether
// it fell asleep in any of the fixed steps.
static void read_body_events(PhysWorld *w) {
  b2BodyEvents events = b2World_GetBodyEvents(w->id);
  for (int i = 0; i < events.moveCount; ++i) {
    const b2BodyMoveEvent *from = &events.moveEvents[i];
    PhysBody *b = from->userData;
    if (b->moved_in != w->steps) {
      b->moved_in = w->steps;
      b->moved_at = w->moves.count;
      LubBodyEvent2d *e = list_push(&w->moves, sizeof(LubBodyEvent2d));
      e->body = phys_str(need(phys_strdup(b->entry.key)));
    }
    LubBodyEvent2d *e = (LubBodyEvent2d *)w->moves.items + b->moved_at;
    e->position = vec2_of(from->transform.p);
    e->angle = b2Rot_GetAngle(from->transform.q);
    e->fell_asleep = e->fell_asleep || from->fellAsleep;
  }
}

// Any setter of the material makes Box2D forget the contacts of the shape. The
// segments of a chain only touch other shapes.
static void forget_contacts(PhysWorld *w) {
  for (uint32_t i = 0; i < BODY_BUCKETS; ++i) {
    for (PhysEntry *e = w->bodies[i]; e; e = e->next) {
      const PhysBody *b = (PhysBody *)e;
      for (uint32_t k = 0; k < SHAPE_BUCKETS; ++k) {
        for (PhysEntry *at = b->shapes[k]; at; at = at->next) {
          b2ShapeId id = ((PhysShape *)at)->id;
          b2SurfaceMaterial m = b2Shape_GetSurfaceMaterial(id);
          b2Shape_SetSurfaceMaterial(id, &m);
        }
      }
    }
  }
}

// Box2D keeps the contact of bodies that hardly move as it worked it out, with
// the material that it mixed for it then, until it forgets it. A function of
// the game can mix differently in every fixed step, so with one it keeps none.
// After the last Step with one, the contacts still have its answers. (It never
// keeps a contact that preSolve is asked of.)
// This is for the whole Step: if its fixed steps were not all treated the same,
// a world would depend on how many of them a Step has, which is up to how fast
// the machine draws.
static void set_recycling(PhysWorld *w, const StepFunctions *f) {
  bool mixes = f->friction || f->restitution;
  b2World_SetContactRecycleDistance(w->id,
                                    mixes ? 0.0f : B2_CONTACT_RECYCLE_DISTANCE);
  if (w->mixed && !mixes)
    forget_contacts(w);
  w->mixed = mixes;
}

static void fixed_step(PhysWorld *w, const StepFunctions *functions) {
  // A function of the game can step another app.
  const StepFunctions *outer = g_mixing;
  g_mixing = functions;
  b2World_Step(w->id, w->fixed_dt, w->substeps);
  g_mixing = outer;
  // The events are only of the last step of Box2D, so they are read after each.
  if (w->buried.count > 1)
    SDL_qsort(w->buried.items, (size_t)w->buried.count, sizeof(PhysBuried),
              compare_buried);
  read_contact_events(w);
  read_sensor_events(w);
  read_body_events(w);
  clear_buried(w);
}

static void step_world(PhysWorld *w, float dt, StepFunctions *functions) {
  if (!w->begun && !w->begin_missed) {
    log_error("phys2d.step: no Phys2d.Begin since the last Step of world '%s'; "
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
  set_recycling(w, functions);
  // A dt that is a part of fixed_dt does not add up to it exactly.
  const double slack = 1e-9;
  if (dt > 0.0f)
    w->accumulator += (double)dt;
  int32_t steps = 0;
  while (w->accumulator + slack >= (double)w->fixed_dt &&
         steps < w->max_steps) {
    fixed_step(w, functions);
    // The step can come up to that much too early.
    w->accumulator = SDL_max(w->accumulator - (double)w->fixed_dt, 0.0);
    steps++;
  }
  bool dropped = w->accumulator + slack >= (double)w->fixed_dt;
  if (dropped)
    w->accumulator = 0.0;
  set_functions(w->id, &(StepFunctions){0});
  w->begun = false;

  w->last = (LubStepInfo){
      .steps = steps,
      .alpha = (float)(w->accumulator / (double)w->fixed_dt),
      .dropped = dropped,
      .contact_begins = w->contacts[LUB_PHYS2D_EVENT_KIND_BEGIN].count,
      .contact_ends = w->contacts[LUB_PHYS2D_EVENT_KIND_END].count,
      .contact_hits = w->contacts[LUB_PHYS2D_EVENT_KIND_HIT].count,
      .sensor_begins = w->sensors[LUB_PHYS2D_EVENT_KIND_BEGIN].count,
      .sensor_ends = w->sensors[LUB_PHYS2D_EVENT_KIND_END].count,
      .body_events = w->moves.count,
  };
}

LubStatus lub_phys2d_step(
    LubContext *ctx, LubWorldRef2d world, float dt,
    bool (*filter)(void *user, const LubShapeView2d *, const LubShapeView2d *),
    void *filter_user, bool (*pre_solve)(void *user, const LubContact2d *),
    void *pre_solve_user,
    float (*friction)(void *user, LubMaterialValue, LubMaterialValue),
    void *friction_user,
    float (*restitution)(void *user, LubMaterialValue, LubMaterialValue),
    void *restitution_user) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.step";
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
  PhysWorld *w = check_world(app, world, fn);
  if (w && CHECK_FINITE(app, fn, "dt", dt))
    step_world(w, dt, &functions);
  else
    w = NULL;
  if (app->digest.enabled) {
    digest_tag(app, "phys2d_step");
    digest_i32(app, world.id);
    digest_i32(app, w ? w->last.steps : -1);
  }
  return w ? LUB_OK : LUB_ERROR;
}

// ------------------------------------------------------------------ find

LubStatus lub_phys2d_find_body(LubContext *ctx, LubWorldRef2d world, LubStr key,
                               LubBodyRef2d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.find_body";
  char name[PHYS_KEY_MAX];
  PhysWorld *w = check_world(app, world, fn);
  if (!w || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const PhysBody *b = entry_find(w->bodies, BODY_BUCKETS, name);
  if (!b)
    return LUB_NONE;
  *out = (LubBodyRef2d){b->entry.handle};
  return LUB_OK;
}

LubStatus lub_phys2d_find_shape(LubContext *ctx, LubBodyRef2d body, LubStr key,
                                LubShapeRef2d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.find_shape";
  char name[PHYS_KEY_MAX];
  PhysBody *b = check_body(app, body, fn);
  if (!b || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const PhysShape *s = entry_find(b->shapes, SHAPE_BUCKETS, name);
  if (!s)
    return LUB_NONE;
  *out = (LubShapeRef2d){s->entry.handle};
  return LUB_OK;
}

LubStatus lub_phys2d_find_chain(LubContext *ctx, LubBodyRef2d body, LubStr key,
                                LubChainRef2d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.find_chain";
  char name[PHYS_KEY_MAX];
  PhysBody *b = check_body(app, body, fn);
  if (!b || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const PhysShape *c = entry_find(b->chains, CHAIN_BUCKETS, name);
  if (!c)
    return LUB_NONE;
  *out = (LubChainRef2d){c->entry.handle};
  return LUB_OK;
}

LubStatus lub_phys2d_find_joint(LubContext *ctx, LubWorldRef2d world,
                                LubStr key, LubJointRef2d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.find_joint";
  char name[PHYS_KEY_MAX];
  PhysWorld *w = check_world(app, world, fn);
  if (!w || !check_key(app, key, name, fn))
    return LUB_ERROR;
  const PhysJoint *j = entry_find(w->joints, JOINT_BUCKETS, name);
  if (!j)
    return LUB_NONE;
  *out = (LubJointRef2d){j->entry.handle};
  return LUB_OK;
}

// ------------------------------------------------------------ read a body

LubStatus lub_phys2d_body_state(LubContext *ctx, LubBodyRef2d body,
                                LubBodyState2d *out) {
  PhysBody *b = check_body(lub_api_app(ctx), body, "phys2d.body_state");
  if (!b)
    return LUB_ERROR;
  b2Transform at = b2Body_GetTransform(b->id);
  *out = (LubBodyState2d){
      .position = vec2_of(at.p),
      .angle = b2Rot_GetAngle(at.q),
      .velocity = vec2_of(b2Body_GetLinearVelocity(b->id)),
      .angular_velocity = b2Body_GetAngularVelocity(b->id),
      .awake = b2Body_IsAwake(b->id),
  };
  return LUB_OK;
}

LubStatus lub_phys2d_mass(LubContext *ctx, LubBodyRef2d body,
                          LubMassData2d *out) {
  PhysBody *b = check_body(lub_api_app(ctx), body, "phys2d.mass");
  if (!b)
    return LUB_ERROR;
  *out = (LubMassData2d){
      .mass = b2Body_GetMass(b->id),
      .inertia = b2Body_GetRotationalInertia(b->id),
      .center = vec2_of(b2Body_GetWorldCenter(b->id)),
      .local_center = vec2_of(b2Body_GetLocalCenter(b->id)),
  };
  return LUB_OK;
}

static PhysBody *check_body_point(App *app, LubBodyRef2d body, LubVec2 point,
                                  const char *fn) {
  PhysBody *b = check_body(app, body, fn);
  return b && CHECK_FINITE(app, fn, "point", point.x, point.y) ? b : NULL;
}

LubStatus lub_phys2d_world_point(LubContext *ctx, LubBodyRef2d body,
                                 LubVec2 point, LubVec2 *out) {
  PhysBody *b =
      check_body_point(lub_api_app(ctx), body, point, "phys2d.world_point");
  if (!b)
    return LUB_ERROR;
  *out = vec2_of(b2Body_GetWorldPoint(b->id, b2_of(point)));
  return LUB_OK;
}

LubStatus lub_phys2d_local_point(LubContext *ctx, LubBodyRef2d body,
                                 LubVec2 point, LubVec2 *out) {
  PhysBody *b =
      check_body_point(lub_api_app(ctx), body, point, "phys2d.local_point");
  if (!b)
    return LUB_ERROR;
  *out = vec2_of(b2Body_GetLocalPoint(b->id, b2_of(point)));
  return LUB_OK;
}

LubStatus lub_phys2d_velocity_at(LubContext *ctx, LubBodyRef2d body,
                                 LubVec2 point, LubVec2 *out) {
  PhysBody *b =
      check_body_point(lub_api_app(ctx), body, point, "phys2d.velocity_at");
  if (!b)
    return LUB_ERROR;
  *out = vec2_of(b2Body_GetWorldPointVelocity(b->id, b2_of(point)));
  return LUB_OK;
}

static const LubShapeView2d *give_shapes(App *app, const b2ShapeId *ids,
                                         int32_t count) {
  LubShapeView2d *views =
      lub_api_frame_memory(app, (size_t)count * sizeof(*views));
  for (int32_t i = 0; i < count; ++i)
    views[i] = give_shape(app, ids[i]);
  return views;
}

LubStatus lub_phys2d_body_shapes(LubContext *ctx, LubBodyRef2d body,
                                 const LubShapeView2d **out,
                                 int32_t *out_count) {
  App *app = lub_api_app(ctx);
  PhysBody *b = check_body(app, body, "phys2d.body_shapes");
  if (!b)
    return LUB_ERROR;
  int32_t count;
  const b2ShapeId *ids = body_shape_ids(b, &count);
  *out = give_shapes(app, ids, count);
  *out_count = count;
  return LUB_OK;
}

static LubJointView2d give_joint(App *app, const PhysJoint *j) {
  return (LubJointView2d){
      .joint = lub_api_frame_str(app, j->entry.key),
      .type = j->type,
      .a = lub_api_frame_str(app, j->a->entry.key),
      .b = lub_api_frame_str(app, j->b->entry.key),
  };
}

LubStatus lub_phys2d_body_joints(LubContext *ctx, LubBodyRef2d body,
                                 const LubJointView2d **out,
                                 int32_t *out_count) {
  App *app = lub_api_app(ctx);
  PhysBody *b = check_body(app, body, "phys2d.body_joints");
  if (!b)
    return LUB_ERROR;
  int32_t count = b2Body_GetJointCount(b->id);
  b2JointId *ids = lub_api_frame_memory(app, (size_t)count * sizeof(*ids));
  LubJointView2d *views =
      lub_api_frame_memory(app, (size_t)count * sizeof(*views));
  count = b2Body_GetJoints(b->id, ids, count);
  for (int32_t i = 0; i < count; ++i)
    views[i] = give_joint(app, b2Joint_GetUserData(ids[i]));
  *out = views;
  *out_count = count;
  return LUB_OK;
}

LubStatus lub_phys2d_body_contacts(LubContext *ctx, LubBodyRef2d body,
                                   const LubContact2d **out,
                                   int32_t *out_count) {
  App *app = lub_api_app(ctx);
  PhysBody *b = check_body(app, body, "phys2d.body_contacts");
  if (!b)
    return LUB_ERROR;
  int32_t count = b2Body_GetContactCapacity(b->id);
  b2ContactData *data =
      lub_api_frame_memory(app, (size_t)count * sizeof(*data));
  count = b2Body_GetContactData(b->id, data, count);
  LubContact2d *contacts =
      lub_api_frame_memory(app, (size_t)count * sizeof(*contacts));
  for (int32_t i = 0; i < count; ++i)
    contacts[i] =
        contact_of(app, data[i].shapeIdA, data[i].shapeIdB, &data[i].manifold);
  *out = contacts;
  *out_count = count;
  return LUB_OK;
}

LubStatus lub_phys2d_chain_segments(LubContext *ctx, LubChainRef2d chain,
                                    const LubShapeView2d **out,
                                    int32_t *out_count) {
  App *app = lub_api_app(ctx);
  PhysShape *c = check_ref(app, chain.id, PHYS_HANDLE_CHAIN, "chain",
                           "phys2d.chain_segments");
  if (!c)
    return LUB_ERROR;
  int32_t count;
  const b2ShapeId *ids = chain_segment_ids(c, &count);
  *out = give_shapes(app, ids, count);
  *out_count = count;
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

// Box2D's own b2Joint_GetLinearSeparation and b2Joint_GetAngularSeparation take
// the x axis of body A for the axis of every joint and leave the rest angle
// out, so a slider along y would be off by as much as it has moved.
static void joint_separation(const PhysJoint *j, LubJointInfo2d *out) {
  b2JointId id = j->id;
  b2Transform a = b2MulTransforms(b2Body_GetTransform(j->a->id),
                                  b2Joint_GetLocalFrameA(id));
  b2Transform b = b2MulTransforms(b2Body_GetTransform(j->b->id),
                                  b2Joint_GetLocalFrameB(id));
  b2Vec2 off = b2InvTransformPoint(a, b.p);
  float turned = b2RelativeAngle(a.q, b.q);
  out->linear_separation = b2Joint_GetLinearSeparation(id);
  switch (j->type) {
  case LUB_PHYS2D_JOINT_TYPE_PRISMATIC:
    out->linear_separation =
        hypotf(off.y, beyond(off.x, b2PrismaticJoint_IsLimitEnabled(id),
                             b2PrismaticJoint_GetLowerLimit(id),
                             b2PrismaticJoint_GetUpperLimit(id)));
    out->angular_separation = turned;
    break;
  case LUB_PHYS2D_JOINT_TYPE_WHEEL:
    out->linear_separation =
        hypotf(off.y, beyond(off.x, b2WheelJoint_IsLimitEnabled(id),
                             b2WheelJoint_GetLowerLimit(id),
                             b2WheelJoint_GetUpperLimit(id)));
    break;
  case LUB_PHYS2D_JOINT_TYPE_REVOLUTE:
    out->angular_separation = beyond(turned, b2RevoluteJoint_IsLimitEnabled(id),
                                     b2RevoluteJoint_GetLowerLimit(id),
                                     b2RevoluteJoint_GetUpperLimit(id));
    break;
  case LUB_PHYS2D_JOINT_TYPE_WELD:
    if (b2WeldJoint_GetAngularHertz(id) == 0.0f)
      out->angular_separation = turned;
    break;
  default:
    break;
  }
}

LubStatus lub_phys2d_joint_info(LubContext *ctx, LubJointRef2d joint,
                                LubJointInfo2d *out) {
  App *app = lub_api_app(ctx);
  PhysJoint *j =
      check_ref(app, joint.id, PHYS_HANDLE_JOINT, "joint", "phys2d.joint_info");
  if (!j)
    return LUB_ERROR;
  b2JointId id = j->id;
  LubJointInfo2d info = {
      .view = give_joint(app, j),
      .force = vec2_of(b2Joint_GetConstraintForce(id)),
      .torque = b2Joint_GetConstraintTorque(id),
  };
  joint_separation(j, &info);
  switch (j->type) {
  case LUB_PHYS2D_JOINT_TYPE_DISTANCE:
    info.has_length = info.has_motor_force = true;
    info.length = b2DistanceJoint_GetCurrentLength(id);
    info.motor_force = b2DistanceJoint_GetCurrentMotorForce(id);
    break;
  case LUB_PHYS2D_JOINT_TYPE_PRISMATIC:
    info.has_translation = info.has_speed = info.has_motor_force = true;
    info.translation = b2PrismaticJoint_GetCurrentTranslation(id);
    info.speed = b2PrismaticJoint_GetCurrentSpeed(id);
    info.motor_force = b2PrismaticJoint_GetCurrentMotorForce(id);
    break;
  case LUB_PHYS2D_JOINT_TYPE_REVOLUTE:
    info.has_angle = info.has_speed = info.has_motor_torque = true;
    info.angle = b2RevoluteJoint_GetCurrentAngle(id);
    info.speed = b2RevoluteJoint_GetCurrentSpeed(id);
    info.motor_torque = b2RevoluteJoint_GetCurrentMotorTorque(id);
    break;
  case LUB_PHYS2D_JOINT_TYPE_WHEEL:
    info.has_motor_torque = true;
    info.motor_torque = b2WheelJoint_GetCurrentMotorTorque(id);
    break;
  default:
    break;
  }
  *out = info;
  return LUB_OK;
}

LubStatus lub_phys2d_shape_info(LubContext *ctx, LubShapeRef2d shape,
                                LubShapeInfo2d *out) {
  App *app = lub_api_app(ctx);
  PhysShape *s = check_shape(app, shape, "phys2d.shape_info");
  if (!s)
    return LUB_ERROR;
  b2ShapeId id = s->id;
  b2Filter filter = b2Shape_GetFilter(id);
  b2AABB bounds = b2Shape_GetBounds(id);
  *out = (LubShapeInfo2d){
      .view = give_shape(app, id),
      .kind = s->kind,
      .density = b2Shape_GetDensity(id),
      .friction = b2Shape_GetFriction(id),
      .restitution = b2Shape_GetRestitution(id),
      .filter = {(int64_t)filter.categoryBits, (int64_t)filter.maskBits,
                 filter.groupIndex},
      .sensor = b2Shape_IsSensor(id),
      .contact_events = b2Shape_AreContactEventsEnabled(id),
      .hit_events = b2Shape_AreHitEventsEnabled(id),
      .sensor_events = b2Shape_AreSensorEventsEnabled(id),
      .pre_solve = b2Shape_ArePreSolveEventsEnabled(id),
      .bounds = {vec2_of(bounds.lowerBound), vec2_of(bounds.upperBound)},
  };
  return LUB_OK;
}

static PhysShape *check_shape_point(App *app, LubShapeRef2d shape,
                                    LubVec2 point, const char *fn) {
  PhysShape *s = check_shape(app, shape, fn);
  return s && CHECK_FINITE(app, fn, "point", point.x, point.y) ? s : NULL;
}

LubStatus lub_phys2d_shape_test_point(LubContext *ctx, LubShapeRef2d shape,
                                      LubVec2 point, bool *out) {
  PhysShape *s = check_shape_point(lub_api_app(ctx), shape, point,
                                   "phys2d.shape_test_point");
  if (!s)
    return LUB_ERROR;
  *out = b2Shape_TestPoint(s->id, b2_of(point));
  return LUB_OK;
}

LubStatus lub_phys2d_shape_closest_point(LubContext *ctx, LubShapeRef2d shape,
                                         LubVec2 point, LubVec2 *out) {
  PhysShape *s = check_shape_point(lub_api_app(ctx), shape, point,
                                   "phys2d.shape_closest_point");
  if (!s)
    return LUB_ERROR;
  *out = vec2_of(b2Shape_GetClosestPoint(s->id, b2_of(point)));
  return LUB_OK;
}

LubStatus lub_phys2d_shape_raycast(LubContext *ctx, LubShapeRef2d shape,
                                   LubVec2 from, LubVec2 translation,
                                   LubRayHit2d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.shape_raycast";
  PhysShape *s = check_shape(app, shape, fn);
  if (!s || !check_translation(app, fn, from, translation))
    return LUB_ERROR;
  b2WorldCastOutput hit =
      b2Shape_CastRay(s->id, b2_of(from), b2_of(translation));
  if (!hit.hit)
    return LUB_NONE;
  *out = (LubRayHit2d){
      .shape = give_shape(app, s->id),
      .point = vec2_of(hit.point),
      .normal = vec2_of(hit.normal),
      .fraction = hit.fraction,
  };
  return LUB_OK;
}

// ---------------------------------------------------------- read a world

LubStatus lub_phys2d_world_info(LubContext *ctx, LubWorldRef2d world,
                                LubWorldInfo2d *out) {
  PhysWorld *w = check_world(lub_api_app(ctx), world, "phys2d.world_info");
  if (!w)
    return LUB_ERROR;
  *out = (LubWorldInfo2d){
      .gravity = vec2_of(b2World_GetGravity(w->id)),
      .fixed_dt = w->fixed_dt,
      .substeps = w->substeps,
      .max_steps = w->max_steps,
      .accumulator = (float)w->accumulator,
      .awake_bodies = b2World_GetAwakeBodyCount(w->id),
  };
  return LUB_OK;
}

LubStatus lub_phys2d_step_info(LubContext *ctx, LubWorldRef2d world,
                               LubStepInfo *out) {
  const PhysWorld *w = check_world(lub_api_app(ctx), world, "phys2d.step_info");
  if (!w)
    return LUB_ERROR;
  *out = w->last;
  return LUB_OK;
}

LubStatus lub_phys2d_contacts(LubContext *ctx, LubWorldRef2d world,
                              LubPhys2dEventKind kind,
                              const LubContactEvent2d **out,
                              int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.contacts";
  PhysWorld *w = check_world(app, world, fn);
  if (!w)
    return LUB_ERROR;
  if (kind < LUB_PHYS2D_EVENT_KIND_BEGIN || kind > LUB_PHYS2D_EVENT_KIND_HIT)
    return lub_api_fail(app, "%s: no such kind: %d", fn, (int)kind);
  const PhysList *list = &w->contacts[kind];
  LubContactEvent2d *events = lub_api_frame_copy(
      app, list->items, (size_t)list->count * sizeof(*events));
  for (int32_t i = 0; i < list->count; ++i) {
    events[i].a = give_view(app, events[i].a);
    events[i].b = give_view(app, events[i].b);
  }
  *out = events;
  *out_count = list->count;
  return LUB_OK;
}

LubStatus lub_phys2d_sensors(LubContext *ctx, LubWorldRef2d world,
                             LubPhys2dEventKind kind,
                             const LubSensorEvent2d **out, int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.sensors";
  PhysWorld *w = check_world(app, world, fn);
  if (!w)
    return LUB_ERROR;
  if (kind != LUB_PHYS2D_EVENT_KIND_BEGIN && kind != LUB_PHYS2D_EVENT_KIND_END)
    return lub_api_fail(app, "%s: kind must be Begin or End", fn);
  const PhysList *list = &w->sensors[kind];
  LubSensorEvent2d *events = lub_api_frame_copy(
      app, list->items, (size_t)list->count * sizeof(*events));
  for (int32_t i = 0; i < list->count; ++i) {
    events[i].sensor = give_view(app, events[i].sensor);
    events[i].visitor = give_view(app, events[i].visitor);
  }
  *out = events;
  *out_count = list->count;
  return LUB_OK;
}

LubStatus lub_phys2d_body_events(LubContext *ctx, LubWorldRef2d world,
                                 const LubBodyEvent2d **out,
                                 int32_t *out_count) {
  App *app = lub_api_app(ctx);
  PhysWorld *w = check_world(app, world, "phys2d.body_events");
  if (!w)
    return LUB_ERROR;
  LubBodyEvent2d *events = lub_api_frame_copy(
      app, w->moves.items, (size_t)w->moves.count * sizeof(*events));
  for (int32_t i = 0; i < w->moves.count; ++i)
    events[i].body = lub_api_frame_str(app, events[i].body.ptr);
  *out = events;
  *out_count = w->moves.count;
  return LUB_OK;
}

// --------------------------------------------------------------- queries

typedef struct QueryHit {
  b2ShapeId shape;
  b2Vec2 point, normal;
  float fraction;
} QueryHit;

static b2QueryFilter query_filter(LubCollisionFilter f) {
  b2QueryFilter q = b2DefaultQueryFilter();
  q.categoryBits = (uint64_t)f.category;
  q.maskBits = (uint64_t)f.mask;
  return q;
}

// Box2D finds them in the order of its tree. A hit goes in behind those that
// are nearer or as near.
static float on_hit(b2ShapeId shape, b2Vec2 point, b2Vec2 normal,
                    float fraction, void *context) {
  PhysList *hits = context;
  list_push(hits, sizeof(QueryHit));
  QueryHit *all = hits->items;
  int32_t i = hits->count - 1;
  for (; i > 0 && all[i - 1].fraction > fraction; --i)
    all[i] = all[i - 1];
  all[i] = (QueryHit){shape, point, normal, fraction};
  return 1.0f; // go on, as far as before
}

static bool on_overlap(b2ShapeId shape, void *context) {
  QueryHit *hit = list_push(context, sizeof(QueryHit));
  hit->shape = shape;
  return true;
}

static LubRayHit2d give_hit(App *app, const QueryHit *hit) {
  return (LubRayHit2d){
      .shape = give_shape(app, hit->shape),
      .point = vec2_of(hit->point),
      .normal = vec2_of(hit->normal),
      .fraction = hit->fraction,
  };
}

static void give_hits(App *app, const PhysList *hits, const LubRayHit2d **out,
                      int32_t *out_count) {
  LubRayHit2d *given =
      lub_api_frame_memory(app, (size_t)hits->count * sizeof(*given));
  for (int32_t i = 0; i < hits->count; ++i)
    given[i] = give_hit(app, (const QueryHit *)hits->items + i);
  *out = given;
  *out_count = hits->count;
}

LubStatus lub_phys2d_raycast(LubContext *ctx, LubWorldRef2d world, LubVec2 from,
                             LubVec2 translation, LubCollisionFilter filter,
                             LubRayHit2d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.raycast";
  PhysWorld *w = check_world(app, world, fn);
  if (!w || !check_translation(app, fn, from, translation))
    return LUB_ERROR;
  b2RayResult hit = b2World_CastRayClosest(
      w->id, b2_of(from), b2_of(translation), query_filter(filter));
  if (!hit.hit)
    return LUB_NONE;
  *out = give_hit(
      app, &(QueryHit){hit.shapeId, hit.point, hit.normal, hit.fraction});
  return LUB_OK;
}

LubStatus lub_phys2d_raycast_all(LubContext *ctx, LubWorldRef2d world,
                                 LubVec2 from, LubVec2 translation,
                                 LubCollisionFilter filter,
                                 const LubRayHit2d **out, int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.raycast_all";
  PhysWorld *w = check_world(app, world, fn);
  if (!w || !check_translation(app, fn, from, translation))
    return LUB_ERROR;
  w->hits.count = 0;
  b2World_CastRay(w->id, b2_of(from), b2_of(translation), query_filter(filter),
                  on_hit, &w->hits);
  give_hits(app, &w->hits, out, out_count);
  return LUB_OK;
}

static b2ShapeProxy form_proxy(const Form *f) {
  switch (f->kind) {
  case LUB_PHYS2D_SHAPE_KIND_CIRCLE:
    return b2MakeProxy(&f->circle.center, 1, f->circle.radius);
  case LUB_PHYS2D_SHAPE_KIND_CAPSULE: {
    b2Vec2 ends[] = {f->capsule.center1, f->capsule.center2};
    return b2MakeProxy(ends, 2, f->capsule.radius);
  }
  case LUB_PHYS2D_SHAPE_KIND_SEGMENT: {
    b2Vec2 ends[] = {f->segment.point1, f->segment.point2};
    return b2MakeProxy(ends, 2, 0.0f);
  }
  default:
    return b2MakeProxy(f->polygon.vertices, f->polygon.count,
                       f->polygon.radius);
  }
}

// The hits of a moved form, in the list of the world.
static bool cast_form(App *app, const char *fn, PhysWorld *w,
                      const LubShape2d *form, LubVec2 translation,
                      LubCollisionFilter filter) {
  Form f;
  if (!w || !read_form(app, fn, form, &f) ||
      !check_translation(app, fn, (LubVec2){0}, translation))
    return false;
  b2ShapeProxy proxy = form_proxy(&f);
  w->hits.count = 0;
  b2World_CastShape(w->id, b2Pos_zero, &proxy, b2_of(translation),
                    query_filter(filter), on_hit, &w->hits);
  return true;
}

LubStatus lub_phys2d_shape_cast(LubContext *ctx, LubWorldRef2d world,
                                const LubShape2d *form, LubVec2 translation,
                                LubCollisionFilter filter, LubRayHit2d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.shape_cast";
  PhysWorld *w = check_world(app, world, fn);
  if (!cast_form(app, fn, w, form, translation, filter))
    return LUB_ERROR;
  if (w->hits.count == 0)
    return LUB_NONE;
  *out = give_hit(app, w->hits.items);
  return LUB_OK;
}

LubStatus lub_phys2d_shape_cast_all(LubContext *ctx, LubWorldRef2d world,
                                    const LubShape2d *form, LubVec2 translation,
                                    LubCollisionFilter filter,
                                    const LubRayHit2d **out,
                                    int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.shape_cast_all";
  PhysWorld *w = check_world(app, world, fn);
  if (!cast_form(app, fn, w, form, translation, filter))
    return LUB_ERROR;
  give_hits(app, &w->hits, out, out_count);
  return LUB_OK;
}

static bool check_bounds(App *app, const char *fn, LubBounds2d bounds) {
  if (!CHECK_FINITE(app, fn, "Min and Max", bounds.min.x, bounds.min.y,
                    bounds.max.x, bounds.max.y))
    return false;
  if (bounds.min.x > bounds.max.x || bounds.min.y > bounds.max.y) {
    lub_api_fail(app, "%s: Min of the bounds is above Max", fn);
    return false;
  }
  return true;
}

LubStatus lub_phys2d_overlap_bounds(LubContext *ctx, LubWorldRef2d world,
                                    LubBounds2d bounds,
                                    LubCollisionFilter filter,
                                    const LubShapeView2d **out,
                                    int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.overlap_bounds";
  PhysWorld *w = check_world(app, world, fn);
  if (!w || !check_bounds(app, fn, bounds))
    return LUB_ERROR;
  w->hits.count = 0;
  b2World_OverlapAABB(w->id, b2Pos_zero,
                      (b2AABB){b2_of(bounds.min), b2_of(bounds.max)},
                      query_filter(filter), on_overlap, &w->hits);
  const QueryHit *hits = w->hits.items;
  LubShapeView2d *views =
      lub_api_frame_memory(app, (size_t)w->hits.count * sizeof(*views));
  for (int32_t i = 0; i < w->hits.count; ++i)
    views[i] = give_shape(app, hits[i].shape);
  *out = views;
  *out_count = w->hits.count;
  return LUB_OK;
}

static bool read_mover(App *app, const char *fn, const LubCapsuleShape2d *mover,
                       b2Capsule *out) {
  Form f;
  if (!read_capsule(app, fn, mover, &f))
    return false;
  // Box2D asserts more than 2 slops. A little above keeps clear of rounding.
  const float thinnest = 2.2f * B2_LINEAR_SLOP;
  if (mover->radius <= thinnest) {
    lub_api_fail(app, "%s: Radius of a mover must be above %g", fn,
                 (double)thinnest);
    return false;
  }
  *out = f.capsule;
  return true;
}

LubStatus lub_phys2d_cast_mover(LubContext *ctx, LubWorldRef2d world,
                                LubCapsuleShape2d mover, LubVec2 translation,
                                LubCollisionFilter filter, float *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.cast_mover";
  b2Capsule capsule;
  PhysWorld *w = check_world(app, world, fn);
  if (!w || !read_mover(app, fn, &mover, &capsule) ||
      !CHECK_FINITE(app, fn, "translation", translation.x, translation.y))
    return LUB_ERROR;
  // Box2D can not cast a mover that stands still.
  *out = b2LengthSquared(b2_of(translation)) <= 1e-12f
             ? 1
             : b2World_CastMover(w->id, b2Pos_zero, &capsule,
                                 b2_of(translation), query_filter(filter));
  return LUB_OK;
}

typedef struct MoverPlanes {
  App *app;
  b2Capsule mover;
  PhysList list; // LubMoverPlane2d
} MoverPlanes;

// The point of Box2D is as the body sees it and, for a round shape, in the
// middle of it. The game gets one on the face, in the world.
static bool on_plane(b2ShapeId shape, const b2PlaneResult *plane,
                     void *context) {
  MoverPlanes *planes = context;
  const b2Capsule *mover = &planes->mover;
  b2Vec2 normal = plane->plane.normal;
  float depth = plane->plane.offset;
  float deepest =
      b2MinFloat(b2Dot(normal, mover->center1), b2Dot(normal, mover->center2)) -
      mover->radius;
  float face = deepest + depth;
  b2Vec2 inside = b2Body_GetWorldPoint(b2Shape_GetBody(shape), plane->point);
  LubMoverPlane2d *p = list_push(&planes->list, sizeof(*p));
  p->shape = give_shape(planes->app, shape);
  p->point = vec2_of(b2MulAdd(inside, face - b2Dot(normal, inside), normal));
  p->normal = vec2_of(normal);
  p->depth = depth;
  return true;
}

// Moves a list that was built for the game to the memory of the frame.
static const void *give_list(App *app, PhysList *list, size_t size,
                             int32_t *count) {
  const void *given =
      lub_api_frame_copy(app, list->items, (size_t)list->count * size);
  *count = list->count;
  list_free(list);
  return given;
}

LubStatus lub_phys2d_collide_mover(LubContext *ctx, LubWorldRef2d world,
                                   LubCapsuleShape2d mover,
                                   LubCollisionFilter filter,
                                   const LubMoverPlane2d **out,
                                   int32_t *out_count) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.collide_mover";
  b2Capsule capsule;
  PhysWorld *w = check_world(app, world, fn);
  if (!w || !read_mover(app, fn, &mover, &capsule))
    return LUB_ERROR;
  MoverPlanes planes = {.app = app, .mover = capsule};
  b2World_CollideMover(w->id, b2Pos_zero, &capsule, query_filter(filter),
                       on_plane, &planes);
  *out = give_list(app, &planes.list, sizeof(LubMoverPlane2d), out_count);
  return LUB_OK;
}

LubStatus lub_phys2d_explode(LubContext *ctx, LubWorldRef2d world,
                             LubVec2 position, float radius, float falloff,
                             float impulse_per_length, int64_t mask) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.explode";
  PhysWorld *w = check_world(app, world, fn);
  if (!w ||
      !CHECK_FINITE(app, fn, "position and impulsePerLength", position.x,
                    position.y, impulse_per_length) ||
      !CHECK_NOT_NEGATIVE(app, fn, "radius and falloff", radius, falloff))
    return LUB_ERROR;
  PhysCommand *c = list_push(&w->commands, sizeof(PhysCommand));
  c->kind = COMMAND_EXPLODE;
  c->explosion = b2DefaultExplosionDef();
  c->explosion.position = b2_of(position);
  c->explosion.radius = radius;
  c->explosion.falloff = falloff;
  c->explosion.impulsePerLength = impulse_per_length;
  c->explosion.maskBits = (uint64_t)mask;
  return LUB_OK;
}

// ----------------------------------------------------------------- debug

typedef struct DebugLists {
  App *app;
  PhysList segments, circles, capsules, polygons, points;
} DebugLists;

static LubColor debug_color(b2HexColor color, float alpha) {
  uint32_t rgb = (uint32_t)color;
  return (LubColor){
      .r = (float)((rgb >> 16) & 0xffu) / 255.0f,
      .g = (float)((rgb >> 8) & 0xffu) / 255.0f,
      .b = (float)(rgb & 0xffu) / 255.0f,
      .a = alpha,
  };
}

// What lies behind the area of a solid shape is still to be seen.
#define SOLID_ALPHA 0.55f

static void draw_line(b2Vec2 a, b2Vec2 b, b2HexColor color, void *context) {
  DebugLists *lists = context;
  LubDebugSegment2d *s = list_push(&lists->segments, sizeof(*s));
  *s = (LubDebugSegment2d){vec2_of(a), vec2_of(b), debug_color(color, 1.0f)};
}

static void push_circle(DebugLists *lists, b2Vec2 center, float radius,
                        LubColor color) {
  LubDebugCircle2d *c = list_push(&lists->circles, sizeof(*c));
  *c = (LubDebugCircle2d){vec2_of(center), radius, color};
}

static void draw_circle(b2Vec2 center, float radius, b2HexColor color,
                        void *context) {
  push_circle(context, center, radius, debug_color(color, 1.0f));
}

static void draw_solid_circle(b2Transform at, b2Vec2 center, float radius,
                              b2HexColor color, void *context) {
  push_circle(context, b2TransformPoint(at, center), radius,
              debug_color(color, SOLID_ALPHA));
}

static void draw_solid_capsule(b2Vec2 a, b2Vec2 b, float radius,
                               b2HexColor color, void *context) {
  DebugLists *lists = context;
  LubDebugCapsule2d *c = list_push(&lists->capsules, sizeof(*c));
  *c = (LubDebugCapsule2d){vec2_of(a), vec2_of(b), radius,
                           debug_color(color, SOLID_ALPHA)};
}

static void push_polygon(DebugLists *lists, b2Transform at,
                         const b2Vec2 *vertices, int count, bool solid,
                         LubColor color) {
  LubVec2 *points =
      lub_api_frame_memory(lists->app, (size_t)count * sizeof(*points));
  for (int i = 0; i < count; ++i)
    points[i] = vec2_of(b2TransformPoint(at, vertices[i]));
  LubDebugPolygon2d *p = list_push(&lists->polygons, sizeof(*p));
  *p = (LubDebugPolygon2d){points, count, solid, color};
}

static void draw_polygon(b2Transform at, const b2Vec2 *vertices, int count,
                         b2HexColor color, void *context) {
  push_polygon(context, at, vertices, count, false, debug_color(color, 1.0f));
}

static void draw_solid_polygon(b2Transform at, const b2Vec2 *vertices,
                               int count, float radius, b2HexColor color,
                               void *context) {
  (void)radius;
  push_polygon(context, at, vertices, count, true,
               debug_color(color, SOLID_ALPHA));
}

static void draw_bounds(b2AABB bounds, b2HexColor color, void *context) {
  b2Vec2 corners[] = {
      bounds.lowerBound,
      {bounds.upperBound.x, bounds.lowerBound.y},
      bounds.upperBound,
      {bounds.lowerBound.x, bounds.upperBound.y},
  };
  draw_polygon(b2Transform_identity, corners, 4, color, context);
}

static void draw_transform(b2Transform at, void *context) {
  const float length = 0.25f;
  draw_line(at.p, b2TransformPoint(at, (b2Vec2){length, 0.0f}), b2_colorRed,
            context);
  draw_line(at.p, b2TransformPoint(at, (b2Vec2){0.0f, length}), b2_colorGreen,
            context);
}

static void draw_point(b2Vec2 position, float size, b2HexColor color,
                       void *context) {
  DebugLists *lists = context;
  LubDebugPoint2d *p = list_push(&lists->points, sizeof(*p));
  *p = (LubDebugPoint2d){vec2_of(position), size, debug_color(color, 1.0f)};
}

LubStatus lub_phys2d_debug(LubContext *ctx, LubWorldRef2d world,
                           const LubDebugOptions2d *options,
                           LubDebugShapes2d *out) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.debug";
  PhysWorld *w = check_world(app, world, fn);
  if (!w || (options->has_area && !check_bounds(app, fn, options->area)))
    return LUB_ERROR;
  DebugLists lists = {.app = app};
  b2DebugDraw draw = b2DefaultDebugDraw();
  draw.context = &lists;
  draw.DrawPolygonFcn = draw_polygon;
  draw.DrawSolidPolygonFcn = draw_solid_polygon;
  draw.DrawCircleFcn = draw_circle;
  draw.DrawSolidCircleFcn = draw_solid_circle;
  draw.DrawSolidCapsuleFcn = draw_solid_capsule;
  draw.DrawLineFcn = draw_line;
  draw.DrawTransformFcn = draw_transform;
  draw.DrawPointFcn = draw_point;
  draw.DrawBoundsFcn = draw_bounds;
  draw.drawShapes = options->shapes;
  draw.drawJoints = options->joints;
  draw.drawJointExtras = options->joint_extras;
  draw.drawBounds = options->bounds;
  draw.drawMass = options->mass;
  draw.drawContacts = options->contacts;
  draw.drawGraphColors = options->graph_colors;
  draw.drawContactNormals = options->contact_normals;
  draw.drawContactForces = options->contact_forces;
  draw.drawFrictionForces = options->friction_forces;
  draw.drawIslands = options->islands;
  if (options->has_area)
    draw.drawingBounds =
        (b2AABB){b2_of(options->area.min), b2_of(options->area.max)};
  b2World_Draw(w->id, &draw);

  out->segments = give_list(app, &lists.segments, sizeof(LubDebugSegment2d),
                            &out->segments_count);
  out->circles = give_list(app, &lists.circles, sizeof(LubDebugCircle2d),
                           &out->circles_count);
  out->capsules = give_list(app, &lists.capsules, sizeof(LubDebugCapsule2d),
                            &out->capsules_count);
  out->polygons = give_list(app, &lists.polygons, sizeof(LubDebugPolygon2d),
                            &out->polygons_count);
  out->points = give_list(app, &lists.points, sizeof(LubDebugPoint2d),
                          &out->points_count);
  return LUB_OK;
}

LubStatus lub_phys2d_profile(LubContext *ctx, LubWorldRef2d world,
                             LubPhysicsProfile *out) {
  PhysWorld *w = check_world(lub_api_app(ctx), world, "phys2d.profile");
  if (!w)
    return LUB_ERROR;
  b2Profile p = b2World_GetProfile(w->id);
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

LubStatus lub_phys2d_counters(LubContext *ctx, LubWorldRef2d world,
                              LubPhysicsCounters *out) {
  PhysWorld *w = check_world(lub_api_app(ctx), world, "phys2d.counters");
  if (!w)
    return LUB_ERROR;
  b2Counters c = b2World_GetCounters(w->id);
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

static PhysCommand *push_command(App *app, LubBodyRef2d body,
                                 PhysCommandKind kind, bool wake,
                                 const char *fn) {
  PhysBody *b = check_body(app, body, fn);
  if (!b)
    return NULL;
  PhysCommand *c = list_push(&b->world->commands, sizeof(PhysCommand));
  c->kind = kind;
  c->body = b->entry.handle;
  c->target = b->id;
  c->wake = wake;
  return c;
}

static LubStatus push_vector(LubContext *ctx, LubBodyRef2d body,
                             PhysCommandKind kind, LubVec2 vector,
                             LubVec2 point, bool wake, const char *fn) {
  App *app = lub_api_app(ctx);
  if (!CHECK_FINITE(app, fn, "a value", vector.x, vector.y, point.x, point.y))
    return LUB_ERROR;
  PhysCommand *c = push_command(app, body, kind, wake, fn);
  if (!c)
    return LUB_ERROR;
  c->vector = b2_of(vector);
  c->point = b2_of(point);
  return LUB_OK;
}

static LubStatus push_scalar(LubContext *ctx, LubBodyRef2d body,
                             PhysCommandKind kind, float scalar, bool wake,
                             const char *fn) {
  App *app = lub_api_app(ctx);
  if (!CHECK_FINITE(app, fn, "a value", scalar))
    return LUB_ERROR;
  PhysCommand *c = push_command(app, body, kind, wake, fn);
  if (!c)
    return LUB_ERROR;
  c->scalar = scalar;
  return LUB_OK;
}

LubStatus lub_phys2d_add_force(LubContext *ctx, LubBodyRef2d body,
                               LubVec2 force, bool wake) {
  return push_vector(ctx, body, COMMAND_FORCE, force, (LubVec2){0}, wake,
                     "phys2d.add_force");
}

LubStatus lub_phys2d_add_force_at(LubContext *ctx, LubBodyRef2d body,
                                  LubVec2 force, LubVec2 point, bool wake) {
  return push_vector(ctx, body, COMMAND_FORCE_AT, force, point, wake,
                     "phys2d.add_force_at");
}

LubStatus lub_phys2d_add_impulse(LubContext *ctx, LubBodyRef2d body,
                                 LubVec2 impulse, bool wake) {
  return push_vector(ctx, body, COMMAND_IMPULSE, impulse, (LubVec2){0}, wake,
                     "phys2d.add_impulse");
}

LubStatus lub_phys2d_add_impulse_at(LubContext *ctx, LubBodyRef2d body,
                                    LubVec2 impulse, LubVec2 point, bool wake) {
  return push_vector(ctx, body, COMMAND_IMPULSE_AT, impulse, point, wake,
                     "phys2d.add_impulse_at");
}

LubStatus lub_phys2d_add_torque(LubContext *ctx, LubBodyRef2d body,
                                float torque, bool wake) {
  return push_scalar(ctx, body, COMMAND_TORQUE, torque, wake,
                     "phys2d.add_torque");
}

LubStatus lub_phys2d_add_angular_impulse(LubContext *ctx, LubBodyRef2d body,
                                         float impulse, bool wake) {
  return push_scalar(ctx, body, COMMAND_ANGULAR_IMPULSE, impulse, wake,
                     "phys2d.add_angular_impulse");
}

// The position or velocity goes to vector, the angle or its velocity to scalar.
static PhysCommand *push_pose(LubContext *ctx, LubBodyRef2d body,
                              PhysCommandKind kind, LubVec2 vector,
                              float scalar, bool wake, const char *fn) {
  App *app = lub_api_app(ctx);
  if (!CHECK_FINITE(app, fn, "a value", vector.x, vector.y, scalar))
    return NULL;
  PhysCommand *c = push_command(app, body, kind, wake, fn);
  if (!c)
    return NULL;
  c->vector = b2_of(vector);
  c->scalar = scalar;
  return c;
}

LubStatus lub_phys2d_set_velocity(LubContext *ctx, LubBodyRef2d body,
                                  LubVec2 velocity, float angular_velocity,
                                  bool wake) {
  return push_pose(ctx, body, COMMAND_VELOCITY, velocity, angular_velocity,
                   wake, "phys2d.set_velocity")
             ? LUB_OK
             : LUB_ERROR;
}

LubStatus lub_phys2d_teleport(LubContext *ctx, LubBodyRef2d body,
                              LubVec2 position, float angle, bool wake) {
  return push_pose(ctx, body, COMMAND_TELEPORT, position, angle, wake,
                   "phys2d.teleport")
             ? LUB_OK
             : LUB_ERROR;
}

LubStatus lub_phys2d_set_target(LubContext *ctx, LubBodyRef2d body,
                                LubVec2 position, float angle, float seconds,
                                bool wake) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.set_target";
  if (!isfinite(seconds) || seconds <= 0.0f)
    return lub_api_fail(app, "%s: seconds must be above 0", fn);
  PhysCommand *c =
      push_pose(ctx, body, COMMAND_TARGET, position, angle, wake, fn);
  if (!c)
    return LUB_ERROR;
  c->seconds = seconds;
  return LUB_OK;
}

LubStatus lub_phys2d_set_mass(LubContext *ctx, LubBodyRef2d body, float mass,
                              float inertia, LubVec2 center, bool wake) {
  App *app = lub_api_app(ctx);
  const char *fn = "phys2d.set_mass";
  if (!CHECK_FINITE(app, fn, "center", center.x, center.y) ||
      !CHECK_NOT_NEGATIVE(app, fn, "mass and inertia", mass, inertia))
    return LUB_ERROR;
  PhysCommand *c = push_command(app, body, COMMAND_MASS, wake, fn);
  if (!c)
    return LUB_ERROR;
  c->mass = (b2MassData){mass, b2_of(center), inertia};
  return LUB_OK;
}
