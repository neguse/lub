// Saved copy of the worlds of a state (App.Save / App.Load). Included at the
// end of physics_box2d.c.
// A world is written as the snapshot Box2D makes of it, with what this layer
// keeps beside it: the tables by key, the handles the game holds, the
// accumulator, the events of the last Step and the commands waiting for the
// next one.
// Callbacks are not written. The game passes them again when it declares the
// world.
// The bytes are read only by the process that wrote them (the Box2D snapshot
// is a copy of its structs), so values are written as they are in memory.

#define PHYS2D_STATE_MAGIC 0x54533250u // "P2ST"

// ---------------------------------------------------------------- writing

typedef struct StateOut {
  uint8_t *p;
  size_t n, cap;
  bool failed;
} StateOut;

// Room for n more bytes (NULL if out of memory).
static uint8_t *out_reserve(StateOut *o, size_t n) {
  if (o->failed)
    return NULL;
  if (o->n + n > o->cap) {
    size_t cap = o->cap ? o->cap * 2 : 4096;
    while (cap < o->n + n)
      cap *= 2;
    uint8_t *p = (uint8_t *)SDL_realloc(o->p, cap);
    if (!p) {
      o->failed = true;
      return NULL;
    }
    o->p = p;
    o->cap = cap;
  }
  return o->p + o->n;
}

static void out_bytes(StateOut *o, const void *data, size_t n) {
  uint8_t *at = out_reserve(o, n);
  if (!at)
    return;
  memcpy(at, data, n);
  o->n += n;
}

#define OUT(o, value) out_bytes((o), &(value), sizeof(value))

// NULL is kept apart from "".
static void out_str(StateOut *o, const char *s) {
  int32_t n = s ? (int32_t)strlen(s) : -1;
  OUT(o, n);
  if (n > 0)
    out_bytes(o, s, (size_t)n);
}

// Lists are written as a 1 before each item and a 0 after the last.
static void out_more(StateOut *o, bool more) {
  uint8_t b = more ? 1 : 0;
  OUT(o, b);
}

static void state_write_shape(StateOut *o, const PhysShape *s) {
  out_str(o, s->key);
  out_str(o, s->tag);
  out_str(o, s->material_name);
  OUT(o, s->id);
  OUT(o, s->handle);
  OUT(o, s->seen_generation);
  OUT(o, s->desc_hash);
  OUT(o, s->constructor_hash);
  OUT(o, s->constructor_warned);
  OUT(o, s->material_id);
  OUT(o, s->kind);
}

static void state_write_chain(StateOut *o, const PhysChain *c) {
  out_str(o, c->key);
  out_str(o, c->tag);
  out_str(o, c->material_name);
  OUT(o, c->id);
  OUT(o, c->handle);
  OUT(o, c->seen_generation);
  OUT(o, c->version);
  OUT(o, c->constructor_hash);
  OUT(o, c->constructor_warned);
  OUT(o, c->material_id);
}

static void state_write_body(StateOut *o, const PhysBody *b) {
  out_str(o, b->key);
  OUT(o, b->id);
  OUT(o, b->handle);
  OUT(o, b->seen_generation);
  OUT(o, b->version);
  OUT(o, b->constructor_hash);
  OUT(o, b->constructor_warned);
  for (int i = 0; i < PHYS2D_SHAPE_BUCKETS; ++i) {
    for (const PhysShape *s = b->shapes[i]; s; s = s->next) {
      out_more(o, true);
      state_write_shape(o, s);
    }
  }
  out_more(o, false);
  for (int i = 0; i < PHYS2D_CHAIN_BUCKETS; ++i) {
    for (const PhysChain *c = b->chains[i]; c; c = c->next) {
      out_more(o, true);
      state_write_chain(o, c);
    }
  }
  out_more(o, false);
}

static void state_write_joint(StateOut *o, const PhysJoint *j) {
  out_str(o, j->key);
  out_str(o, j->body_a ? j->body_a->key : NULL);
  out_str(o, j->body_b ? j->body_b->key : NULL);
  OUT(o, j->id);
  OUT(o, j->handle);
  OUT(o, j->seen_generation);
  OUT(o, j->version);
  OUT(o, j->constructor_hash);
  OUT(o, j->constructor_warned);
  OUT(o, j->kind);
}

// The whole struct is written, and then the strings its pointers own. The
// reader puts its own copies of the strings in place of the pointers.
static void state_write_contacts(StateOut *o, const PhysContactSnapshot *items,
                                 int count) {
  OUT(o, count);
  for (int i = 0; i < count; ++i) {
    const PhysContactSnapshot *e = &items[i];
    OUT(o, *e);
    out_str(o, e->a_body);
    out_str(o, e->a_shape);
    out_str(o, e->a_tag);
    out_str(o, e->a_material);
    out_str(o, e->b_body);
    out_str(o, e->b_shape);
    out_str(o, e->b_tag);
    out_str(o, e->b_material);
  }
}

static void state_write_world(StateOut *o, const PhysWorld *w) {
  out_str(o, w->key);
  OUT(o, w->handle);
  OUT(o, w->accumulator);
  OUT(o, w->fixed_dt);
  OUT(o, w->substeps);
  OUT(o, w->max_steps);
  OUT(o, w->generation);
  OUT(o, w->begun);
  OUT(o, w->prune);
  OUT(o, w->step_without_begin_logged);
  OUT(o, w->version);

  // A world declared but not created has no snapshot.
  int32_t image_size = 0;
  if (B2_IS_NON_NULL(w->id) && b2World_IsValid(w->id)) {
    image_size = b2World_GetSnapshot(w->id, NULL, 0);
    if (image_size <= 0)
      o->failed = true;
  }
  OUT(o, image_size);
  uint8_t *image = image_size > 0 ? out_reserve(o, (size_t)image_size) : NULL;
  if (image) {
    if (b2World_GetSnapshot(w->id, image, image_size) == image_size)
      o->n += (size_t)image_size;
    else
      o->failed = true;
  }

  for (int i = 0; i < PHYS2D_BODY_BUCKETS; ++i) {
    for (const PhysBody *b = w->bodies[i]; b; b = b->next) {
      out_more(o, true);
      state_write_body(o, b);
    }
  }
  out_more(o, false);
  for (int i = 0; i < PHYS2D_JOINT_BUCKETS; ++i) {
    for (const PhysJoint *j = w->joints[i]; j; j = j->next) {
      out_more(o, true);
      state_write_joint(o, j);
    }
  }
  out_more(o, false);
  for (int i = 0; i < PHYS2D_TOMBSTONE_BUCKETS; ++i) {
    for (const PhysShapeTombstone *t = w->shape_tombstones[i]; t; t = t->next) {
      out_more(o, true);
      OUT(o, t->id_key);
      out_str(o, t->body);
      out_str(o, t->shape);
      out_str(o, t->tag);
      out_str(o, t->material);
      OUT(o, t->material_id);
    }
  }
  out_more(o, false);

  const PhysEventBuffer *ev = &w->events;
  state_write_contacts(o, ev->begins, ev->begin_count);
  state_write_contacts(o, ev->ends, ev->end_count);
  state_write_contacts(o, ev->hits, ev->hit_count);
  state_write_contacts(o, ev->sensor_begins, ev->sensor_begin_count);
  state_write_contacts(o, ev->sensor_ends, ev->sensor_end_count);
  OUT(o, ev->move_count);
  for (int i = 0; i < ev->move_count; ++i) {
    OUT(o, ev->moves[i]);
    out_str(o, ev->moves[i].body);
  }

  OUT(o, w->commands.count);
  for (int i = 0; i < w->commands.count; ++i) {
    OUT(o, w->commands.items[i]);
    out_str(o, w->commands.items[i].body_key);
  }
}

bool phys2d_state_save(PhysState *state, uint8_t **bytes, size_t *size) {
  StateOut o = {0};
  uint32_t magic = PHYS2D_STATE_MAGIC;
  OUT(&o, magic);
  OUT(&o, state->handles.next_handle);
  for (int i = 0; i < PHYS2D_WORLD_BUCKETS; ++i) {
    for (const PhysWorld *w = state->worlds[i]; w; w = w->next) {
      out_more(&o, true);
      state_write_world(&o, w);
    }
  }
  out_more(&o, false);
  if (o.failed) {
    SDL_free(o.p);
    return false;
  }
  *bytes = o.p;
  *size = o.n;
  return true;
}

// ---------------------------------------------------------------- reading

typedef struct StateIn {
  const uint8_t *p;
  size_t n, at;
  bool failed;
} StateIn;

static void in_bytes(StateIn *in, void *data, size_t n) {
  if (in->failed || n > in->n - in->at) {
    in->failed = true;
    memset(data, 0, n);
    return;
  }
  memcpy(data, in->p + in->at, n);
  in->at += n;
}

#define IN(in, value) in_bytes((in), &(value), sizeof(value))

static char *in_str(StateIn *in) {
  int32_t n;
  IN(in, n);
  if (in->failed || n < 0)
    return NULL;
  if ((size_t)n > in->n - in->at) {
    in->failed = true;
    return NULL;
  }
  char *s = (char *)SDL_malloc((size_t)n + 1);
  if (!s) {
    in->failed = true;
    return NULL;
  }
  memcpy(s, in->p + in->at, (size_t)n);
  s[n] = '\0';
  in->at += (size_t)n;
  return s;
}

static bool in_more(StateIn *in) {
  uint8_t b;
  IN(in, b);
  return !in->failed && b != 0;
}

// The ids in the bytes name the world they were written from. Box2D keeps the
// index and generation of every object in a world made from a snapshot, so
// only the world part of an id changes.
#define IN_ID(in, id, world)                                                   \
  do {                                                                         \
    IN((in), (id));                                                            \
    if (B2_IS_NON_NULL(id))                                                    \
      (id).world0 = (world);                                                   \
  } while (0)

static void state_handle_put(StateIn *in, PhysState *state, int32_t handle,
                             void *ptr, int kind) {
  if (!phys_handle_put(&state->handles, handle, ptr, kind))
    in->failed = true;
}

// A table keeps the order its items were written in: an item goes after the
// ones already in its bucket. The order decides the order of prune, and with
// it the ids Box2D hands out next.
#define APPEND(Type, bucket, item)                                             \
  do {                                                                         \
    Type **at_ = &(bucket);                                                    \
    while (*at_)                                                               \
      at_ = &(*at_)->next;                                                     \
    *at_ = (item);                                                             \
  } while (0)

// An object is put in its table as soon as it has a key, so that freeing the
// state frees it when a later read fails.
static void state_read_shape(StateIn *in, PhysBody *b, uint16_t world0) {
  PhysShape *s = (PhysShape *)SDL_calloc(1, sizeof(*s));
  char *key = in_str(in);
  if (!s || !key) {
    in->failed = true;
    SDL_free(s);
    SDL_free(key);
    return;
  }
  s->key = key;
  s->body = b;
  APPEND(PhysShape,
         b->shapes[phys_hash_str32(key) & (PHYS2D_SHAPE_BUCKETS - 1)], s);
  s->tag = in_str(in);
  s->material_name = in_str(in);
  IN_ID(in, s->id, world0);
  IN(in, s->handle);
  IN(in, s->seen_generation);
  IN(in, s->desc_hash);
  IN(in, s->constructor_hash);
  IN(in, s->constructor_warned);
  IN(in, s->material_id);
  IN(in, s->kind);
  state_handle_put(in, b->world->state, s->handle, s, PHYS_HANDLE_SHAPE);
  if (in->failed || B2_IS_NULL(s->id))
    return;
  if (b2Shape_IsValid(s->id))
    b2Shape_SetUserData(s->id, s);
  else
    in->failed = true;
}

static void state_read_chain(StateIn *in, PhysBody *b, uint16_t world0) {
  PhysChain *c = (PhysChain *)SDL_calloc(1, sizeof(*c));
  char *key = in_str(in);
  if (!c || !key) {
    in->failed = true;
    SDL_free(c);
    SDL_free(key);
    return;
  }
  c->key = key;
  c->body = b;
  APPEND(PhysChain,
         b->chains[phys_hash_str32(key) & (PHYS2D_CHAIN_BUCKETS - 1)], c);
  c->tag = in_str(in);
  c->material_name = in_str(in);
  IN_ID(in, c->id, world0);
  IN(in, c->handle);
  IN(in, c->seen_generation);
  IN(in, c->version);
  IN(in, c->constructor_hash);
  IN(in, c->constructor_warned);
  IN(in, c->material_id);
  state_handle_put(in, b->world->state, c->handle, c, PHYS_HANDLE_CHAIN);
  if (!in->failed && B2_IS_NON_NULL(c->id) && !b2Chain_IsValid(c->id))
    in->failed = true;
}

static void state_read_body(StateIn *in, PhysWorld *w, uint16_t world0) {
  PhysBody *b = (PhysBody *)SDL_calloc(1, sizeof(*b));
  char *key = in_str(in);
  if (!b || !key) {
    in->failed = true;
    SDL_free(b);
    SDL_free(key);
    return;
  }
  b->key = key;
  b->world = w;
  APPEND(PhysBody, w->bodies[phys_hash_str32(key) & (PHYS2D_BODY_BUCKETS - 1)],
         b);
  IN_ID(in, b->id, world0);
  IN(in, b->handle);
  IN(in, b->seen_generation);
  IN(in, b->version);
  IN(in, b->constructor_hash);
  IN(in, b->constructor_warned);
  state_handle_put(in, w->state, b->handle, b, PHYS_HANDLE_BODY);
  if (!in->failed && B2_IS_NON_NULL(b->id)) {
    if (b2Body_IsValid(b->id))
      b2Body_SetUserData(b->id, b);
    else
      in->failed = true;
  }
  while (in_more(in))
    state_read_shape(in, b, world0);
  while (in_more(in))
    state_read_chain(in, b, world0);
}

static void state_read_joint(StateIn *in, PhysWorld *w, uint16_t world0) {
  PhysJoint *j = (PhysJoint *)SDL_calloc(1, sizeof(*j));
  char *key = in_str(in);
  if (!j || !key) {
    in->failed = true;
    SDL_free(j);
    SDL_free(key);
    return;
  }
  j->key = key;
  j->world = w;
  APPEND(PhysJoint,
         w->joints[phys_hash_str32(key) & (PHYS2D_JOINT_BUCKETS - 1)], j);
  char *body_a = in_str(in);
  char *body_b = in_str(in);
  j->body_a = body_get(w, body_a);
  j->body_b = body_get(w, body_b);
  // A joint always has its two bodies.
  if (!j->body_a || !j->body_b)
    in->failed = true;
  SDL_free(body_a);
  SDL_free(body_b);
  IN_ID(in, j->id, world0);
  IN(in, j->handle);
  IN(in, j->seen_generation);
  IN(in, j->version);
  IN(in, j->constructor_hash);
  IN(in, j->constructor_warned);
  IN(in, j->kind);
  state_handle_put(in, w->state, j->handle, j, PHYS_HANDLE_JOINT);
  if (in->failed || B2_IS_NULL(j->id))
    return;
  if (b2Joint_IsValid(j->id))
    b2Joint_SetUserData(j->id, j);
  else
    in->failed = true;
}

static void state_read_tombstone(StateIn *in, PhysWorld *w, uint16_t world0) {
  uint64_t id_key;
  IN(in, id_key);
  b2ShapeId id = b2LoadShapeId(id_key);
  id.world0 = world0;
  char *body = in_str(in);
  char *shape = in_str(in);
  char *tag = in_str(in);
  char *material = in_str(in);
  int material_id;
  IN(in, material_id);
  if (!in->failed) {
    shape_tombstone_put(w, id, body, shape, tag, material, material_id);
    if (!shape_tombstone_get(w, id))
      in->failed = true;
  }
  SDL_free(body);
  SDL_free(shape);
  SDL_free(tag);
  SDL_free(material);
}

static void state_read_contacts(StateIn *in, PhysContactSnapshot **items,
                                int *count, int *cap) {
  int n;
  IN(in, n);
  for (int i = 0; i < n && !in->failed; ++i) {
    PhysContactSnapshot *e = event_push(items, count, cap);
    if (!e) {
      in->failed = true;
      return;
    }
    IN(in, *e);
    e->a_body = e->a_shape = e->a_tag = e->a_material = NULL;
    e->b_body = e->b_shape = e->b_tag = e->b_material = NULL;
    e->a_body = in_str(in);
    e->a_shape = in_str(in);
    e->a_tag = in_str(in);
    e->a_material = in_str(in);
    e->b_body = in_str(in);
    e->b_shape = in_str(in);
    e->b_tag = in_str(in);
    e->b_material = in_str(in);
  }
}

static void state_read_world(StateIn *in, PhysState *state) {
  PhysWorld *w = (PhysWorld *)SDL_calloc(1, sizeof(*w));
  char *key = in_str(in);
  if (!w || !key) {
    in->failed = true;
    SDL_free(w);
    SDL_free(key);
    return;
  }
  w->key = key;
  w->state = state;
  w->id = b2_nullWorldId;
  APPEND(PhysWorld,
         state->worlds[phys_hash_str32(key) & (PHYS2D_WORLD_BUCKETS - 1)], w);
  IN(in, w->handle);
  IN(in, w->accumulator);
  IN(in, w->fixed_dt);
  IN(in, w->substeps);
  IN(in, w->max_steps);
  IN(in, w->generation);
  IN(in, w->begun);
  IN(in, w->prune);
  IN(in, w->step_without_begin_logged);
  IN(in, w->version);
  state_handle_put(in, state, w->handle, w, PHYS_HANDLE_WORLD);

  int32_t image_size;
  IN(in, image_size);
  if (in->failed || image_size < 0 || (size_t)image_size > in->n - in->at) {
    in->failed = true;
    return;
  }
  if (image_size > 0) {
    // One worker, as in world_create_or_recreate.
    w->id = b2CreateWorldFromSnapshot(in->p + in->at, image_size, 1);
    in->at += (size_t)image_size;
    if (B2_IS_NULL(w->id)) {
      in->failed = true;
      return;
    }
    callbacks_install(w);
  }
  uint16_t world0 = B2_IS_NON_NULL(w->id) ? (uint16_t)(w->id.index1 - 1) : 0;

  while (in_more(in))
    state_read_body(in, w, world0);
  while (in_more(in))
    state_read_joint(in, w, world0);
  while (in_more(in))
    state_read_tombstone(in, w, world0);

  PhysEventBuffer *ev = &w->events;
  state_read_contacts(in, &ev->begins, &ev->begin_count, &ev->begin_cap);
  state_read_contacts(in, &ev->ends, &ev->end_count, &ev->end_cap);
  state_read_contacts(in, &ev->hits, &ev->hit_count, &ev->hit_cap);
  state_read_contacts(in, &ev->sensor_begins, &ev->sensor_begin_count,
                      &ev->sensor_begin_cap);
  state_read_contacts(in, &ev->sensor_ends, &ev->sensor_end_count,
                      &ev->sensor_end_cap);
  int move_count;
  IN(in, move_count);
  for (int i = 0; i < move_count && !in->failed; ++i) {
    PhysBodyEventSnapshot *e =
        body_event_push(&ev->moves, &ev->move_count, &ev->move_cap);
    if (!e) {
      in->failed = true;
      break;
    }
    IN(in, *e);
    e->body = NULL;
    e->body = in_str(in);
  }

  int command_count;
  IN(in, command_count);
  for (int i = 0; i < command_count && !in->failed; ++i) {
    PhysCommand *cmd = command_queue_slot(&w->commands);
    if (!cmd) {
      in->failed = true;
      break;
    }
    IN(in, *cmd);
    cmd->body_key = NULL;
    cmd->body_key = in_str(in);
    if (cmd->body_id_key) {
      b2BodyId id = b2LoadBodyId(cmd->body_id_key);
      id.world0 = world0;
      cmd->body_id_key = b2StoreBodyId(id);
    }
  }
}

bool phys2d_state_read(PhysState *out, const uint8_t *bytes, size_t size) {
  phys2d_state_init(out);
  StateIn in = {bytes, size, 0, false};
  uint32_t magic;
  int32_t next_handle;
  IN(&in, magic);
  IN(&in, next_handle);
  if (magic != PHYS2D_STATE_MAGIC)
    in.failed = true;
  while (in_more(&in))
    state_read_world(&in, out);
  if (in.failed || in.at != in.n) {
    phys2d_state_shutdown(out);
    phys2d_state_init(out);
    return false;
  }
  // Handles freed before the save stay unused, so a ref the game still holds
  // to a freed object does not come to name a new one.
  if (out->handles.next_handle < next_handle)
    out->handles.next_handle = next_handle;
  return true;
}

void phys2d_state_take(PhysState *state, PhysState *from) {
  phys2d_state_shutdown(state);
  *state = *from;
  for (int i = 0; i < PHYS2D_WORLD_BUCKETS; ++i) {
    for (PhysWorld *w = state->worlds[i]; w; w = w->next)
      w->state = state;
  }
  phys2d_state_init(from);
}
