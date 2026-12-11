// clang-format off
#include "game.c"
#include "binding.c"
// clang-format on
#include <assert.h>

const char *lub_last_error(LubContext *ctx) {
  (void)ctx;
  return "failure";
}
LubHandle lub_gfx_main_tex(LubContext *ctx) {
  (void)ctx;
  return -1;
}
bool lub_gfx_resource_info(LubContext *ctx, int32_t handle, LubStr *key,
                           int32_t *version) {
  (void)ctx;
  if (handle < 0)
    return false;
  assert(handle == 42);
  *key = (LubStr){"image", 5};
  *version = 7;
  return true;
}
void lub_input_mouse_pos(LubContext *ctx, float *x, float *y) {
  (void)ctx;
  *x = 12.5f;
  *y = -3;
}
void lub_ui_color_edit3(LubContext *ctx, LubStr label, float r, float g,
                        float b, float *new_r, float *new_g, float *new_b) {
  (void)ctx;
  assert(label.len == 1 && label.ptr[0] == 'c');
  *new_r = r * 2;
  *new_g = g * 2;
  *new_b = b * 2;
}
LubStatus lub_gfx_use_texture(LubContext *ctx, LubStr key, int32_t w, int32_t h,
                              int32_t format, const int32_t *data,
                              int32_t data_count, const int32_t *version,
                              const LubTextureOpts *opts, LubHandle *out) {
  (void)ctx;
  (void)format;
  assert(key.len == 5 && !memcmp(key.ptr, "image", 5));
  assert(w == 1 && h == 1 && data_count == 4 && data[1] == 128);
  assert(*version == 7 && opts->has_target && opts->target);
  *out = 42;
  return LUB_OK;
}
// Fake Bindings: the first block pretends to be too small, to check that the
// glue enlarges the block and retries.
struct LubBindings {
  int32_t scale;
  int seen;
};
size_t lub_bindings_size(int32_t scale) {
  (void)scale;
  return sizeof(LubBindings);
}
void lub_bindings_init(LubBindings *b, int32_t scale) {
  b->scale = scale;
  b->seen = 0;
}
int32_t lub_bindings_scale(const LubBindings *b) { return b->scale; }
void lub_bindings_grow_into(LubBindings *dst, LubBindings *src) {
  dst->seen = src->seen;
}
LubStatus lub_gfx_bindings_set_texture(LubContext *ctx, LubBindings *b,
                                       LubStr name, LubHandle texture) {
  (void)ctx;
  if (b->scale == 1)
    return LUB_BINDINGS_FULL;
  assert(name.len == 5 && !memcmp(name.ptr, "image", 5) && texture == 42);
  b->seen |= 1;
  return LUB_OK;
}
LubStatus lub_gfx_use_buffer_array(LubContext *ctx, LubStr key, int32_t type,
                                   const float *data, int32_t data_count,
                                   const int32_t *version, LubHandle *out) {
  (void)ctx;
  (void)type;
  assert(!memcmp(key.ptr, "array", 5) && data_count == 3 && data[2] == 3 &&
         !version);
  *out = 42;
  return LUB_OK;
}
LubStatus lub_gfx_bindings_set_float_array(LubContext *ctx, LubBindings *b,
                                           LubStr name, const float *values,
                                           int32_t values_count) {
  (void)ctx;
  assert(!memcmp(name.ptr, "color", 5) && values_count == 4 && values[3] == 4);
  b->seen |= 2;
  return LUB_OK;
}
LubStatus lub_gfx_bindings_set_floats(LubContext *ctx, LubBindings *b,
                                      LubStr name, const float *values,
                                      int32_t values_count) {
  (void)ctx;
  assert(!memcmp(name.ptr, "scale", 5) && values_count == 2 && values[1] == 6);
  b->seen |= 4;
  return LUB_OK;
}
LubStatus lub_gfx_draw(LubContext *ctx, int32_t count, LubBindings *bindings,
                       const LubDrawOpts *opts, int32_t instances) {
  (void)ctx;
  assert(count == 3 && opts->has_depth && !opts->depth);
  assert(opts->has_blend && opts->blend.src == LUB_GFX_BLEND_FACTOR_SRC_ALPHA);
  assert(opts->blend.dst == LUB_GFX_BLEND_FACTOR_ONE &&
         opts->blend.op == LUB_GFX_BLEND_OP_ADD);
  assert(opts->blend.src_alpha == LUB_GFX_BLEND_FACTOR_ONE &&
         opts->blend.dst_alpha == LUB_GFX_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA &&
         opts->blend.op_alpha == LUB_GFX_BLEND_OP_MAX);
  assert(instances == 1);
  assert(bindings->seen == 7);
  return LUB_OK;
}
LubStatus lub_xr_view(LubContext *ctx, int32_t eye, float near_plane,
                      float far_plane, LubXrView *out) {
  (void)ctx;
  assert(near_plane == .05f && far_plane == 500);
  if (eye == 1)
    return LUB_NOT_FOUND;
  memset(out, 0, sizeof(*out));
  out->target = -2;
  out->width = 123;
  out->view_projection[15] = 1;
  return LUB_OK;
}
bool lub_audio_voice(LubContext *ctx, LubStr key, int32_t snd,
                     const LubVoiceOpts *opts) {
  (void)ctx;
  (void)key;
  assert(snd == 12 && opts->has_loop && opts->loop);
  assert(opts->has_volume && opts->volume == .25f);
  return true;
}
int32_t lub_frame_index(LubContext *ctx) {
  (void)ctx;
  return 5;
}
LubStatus lub_io_load_bytes(LubContext *ctx, LubStr path, LubView *bytes,
                            int32_t *version, int32_t *status, LubStr *error) {
  (void)ctx;
  (void)path;
  (void)error;
  static const uint8_t data[] = {1, 2, 3};
  *bytes = (LubView){data, 3, 5};
  *version = 1;
  *status = 0;
  return LUB_OK;
}
LubStatus lub_audio_snd_bytes(LubContext *ctx, LubStr key, const uint8_t *data,
                              int32_t data_len, int32_t channels, int32_t rate,
                              const int32_t *version, int32_t *out, bool *has) {
  (void)ctx;
  (void)key;
  if (version && *version == 6) {
    assert(!data && data_len == 0);
    return LUB_NOT_FOUND;
  }
  if (version) {
    assert(*version == 5 && !data && data_len == 0);
    *out = 4;
    *has = true;
    return LUB_OK;
  }
  assert(data_len == 3 && data[2] == 3 && channels == 1 && rate == 48000);
  *out = 9;
  *has = true;
  return LUB_OK;
}
void lub_audio_info(LubContext *ctx, LubAudioInfo *out) {
  (void)ctx;
  memset(out, 0, sizeof(*out));
  out->rate = 48000;
}
LubStatus lub_mesh_sdf_mesh(LubContext *ctx, const LubSdfNodeDesc *nodes,
                            int32_t nodes_count, int32_t root, int32_t n,
                            const float *skin_k, LubMeshData *out) {
  (void)ctx;
  static const float positions[6] = {0, 1, 2, 3, 4, 5};
  static const LubSdfBone bones[1] = {{{"b", 1}, 1, 2, 3}};
  assert(nodes_count == 1 && root == 0 && n == 8 && !skin_k);
  assert(nodes[0].op == LUB_MESH_SDF_OP_SPHERE && nodes[0].a == -1);
  assert(nodes[0].params_count == 2 && nodes[0].params[1] == 2);
  assert(nodes[0].name.len == 4 && !memcmp(nodes[0].name.ptr, "root", 4));
  memset(out, 0, sizeof(*out));
  out->positions = positions;
  out->positions_count = 6;
  out->vert_count = 2;
  out->bones = bones;
  out->bones_count = 1;
  return LUB_OK;
}
LubStatus lub_io_interleave_pncm(LubContext *ctx, const LubMeshData *mesh,
                                 const float **out, int32_t *out_count) {
  (void)ctx;
  static const float packed[2] = {7, 8};
  assert(mesh->positions_count == 6 && mesh->positions[5] == 5);
  assert(mesh->vert_count == 2 && !mesh->uvs && mesh->uvs_count == 0);
  assert(mesh->bones_count == 1 && mesh->bones[0].x == 1);
  assert(mesh->bones[0].name.len == 1 && mesh->bones[0].name.ptr[0] == 'b');
  *out = packed;
  *out_count = 2;
  return LUB_OK;
}
LubStatus lub_font_glyph(LubContext *ctx, const uint8_t *ttf, int32_t ttf_len,
                         int32_t codepoint, float px, LubGlyphBitmap *out,
                         bool *has) {
  (void)ctx;
  static const uint8_t alpha[] = {9, 10, 11};
  assert(ttf_len == 3 && ttf[0] == 1 && px == 12);
  *has = codepoint == 66;
  memset(out, 0, sizeof(*out));
  out->w = 3;
  out->bytes = (LubView){alpha, 3, 5};
  return LUB_OK;
}
LubStatus lub_phys2d_world(LubContext *ctx, LubStr key,
                           const LubWorldOpts *opts, LubHandle *out) {
  (void)ctx;
  (void)key;
  assert(opts->has_substeps && opts->substeps == 4 && !opts->callbacks.filter);
  assert(!opts->has_gravity ||
         (opts->gravity.x == .5f && opts->gravity.y == -9.5f));
  *out = 50;
  return LUB_OK;
}
LubHandle lub_phys2d_find_body(LubContext *ctx, LubHandle world, LubStr key) {
  (void)ctx;
  assert(world == 50 && key.len == 1);
  return 60;
}
// Copies and returns the point passed by value (WorldPoint is (2x, y + 10),
// LocalPoint is its inverse)
LubStatus lub_phys2d_world_point(LubContext *ctx, LubHandle body, LubVec2d p,
                                 LubVec2d *out) {
  (void)ctx;
  assert(body == 60);
  *out = (LubVec2d){p.x * 2, p.y + 10};
  return LUB_OK;
}
LubStatus lub_phys2d_local_point(LubContext *ctx, LubHandle body, LubVec2d p,
                                 LubVec2d *out) {
  (void)ctx;
  assert(body == 60);
  *out = (LubVec2d){p.x / 2, p.y - 10};
  return LUB_OK;
}
LubStatus lub_phys2d_mass(LubContext *ctx, LubHandle body, LubMassData *out) {
  (void)ctx;
  assert(body == 60);
  memset(out, 0, sizeof(*out));
  out->center = (LubVec2d){1.25f, -0.5f};
  out->local_center = (LubVec2d){0, 4};
  return LUB_OK;
}
LubStatus lub_phys3d_world(LubContext *ctx, LubStr key,
                           const LubWorldOpts3d *opts, LubHandle *out) {
  (void)ctx;
  (void)key;
  assert(opts->has_gravity && opts->gravity.x == .5f &&
         opts->gravity.y == -9.5f && opts->gravity.z == 2 &&
         !opts->has_substeps);
  *out = 70;
  return LUB_OK;
}
LubHandle lub_phys3d_find_body(LubContext *ctx, LubHandle world, LubStr key) {
  (void)ctx;
  assert(world == 70 && key.len == 1);
  return 80;
}
// Copies and returns the point passed by value (WorldPoint is (2x, y + 10, -z),
// LocalPoint is its inverse)
LubStatus lub_phys3d_world_point(LubContext *ctx, LubHandle body, LubVec3d p,
                                 LubVec3d *out) {
  (void)ctx;
  assert(body == 80);
  *out = (LubVec3d){p.x * 2, p.y + 10, -p.z};
  return LUB_OK;
}
LubStatus lub_phys3d_local_point(LubContext *ctx, LubHandle body, LubVec3d p,
                                 LubVec3d *out) {
  (void)ctx;
  assert(body == 80);
  *out = (LubVec3d){p.x / 2, p.y - 10, -p.z};
  return LUB_OK;
}
LubStatus lub_phys3d_mass(LubContext *ctx, LubHandle body, LubMassData3d *out) {
  (void)ctx;
  assert(body == 80);
  memset(out, 0, sizeof(*out));
  out->center = (LubVec3d){1.25f, -0.5f, 6};
  out->local_center = (LubVec3d){7, 0, 0};
  return LUB_OK;
}
// The first call sets Quat and the second sets Euler: a nullable struct field
// is has + value
LubStatus lub_phys3d_teleport(LubContext *ctx, LubHandle body,
                              const LubPoseDesc3d *desc) {
  static int calls;
  (void)ctx;
  assert(body == 80 && !desc->has_x);
  if (calls++ == 0)
    assert(desc->has_quat && !desc->has_euler && desc->quat.x == .5f &&
           desc->quat.y == -.5f && desc->quat.z == .25f && desc->quat.w == 1);
  else
    assert(!desc->has_quat && desc->has_euler && desc->euler.x == 1 &&
           desc->euler.y == 2 && desc->euler.z == 3);
  return LUB_OK;
}
LubStatus lub_phys3d_capsule(LubContext *ctx, LubHandle body, LubStr key,
                             const LubCapsuleDesc3d *desc, LubHandle *out) {
  (void)ctx;
  (void)key;
  assert(body == 80 && desc->a.x == 0 && desc->a.y == .5f && desc->a.z == 0 &&
         desc->b.x == 0 && desc->b.y == 1.5f && desc->b.z == -1 &&
         desc->r == .25f);
  *out = 81;
  return LUB_OK;
}
LubHandle lub_phys3d_find_joint(LubContext *ctx, LubHandle world, LubStr key) {
  (void)ctx;
  assert(world == 70);
  return key.len == 1 ? 71 : 72;
}
LubStatus lub_phys3d_joint_motor_torque_vector(LubContext *ctx, LubHandle joint,
                                               LubVec3d *out, bool *has) {
  (void)ctx;
  *has = joint == 71;
  *out = (LubVec3d){0, 3.5f, 0};
  return LUB_OK;
}
LubHandle lub_phys2d_find_joint(LubContext *ctx, LubHandle world, LubStr key) {
  (void)ctx;
  assert(world == 50);
  return key.len == 1 ? 51 : 52;
}
LubStatus lub_phys2d_joint_angle(LubContext *ctx, LubHandle joint, float *out,
                                 bool *has) {
  (void)ctx;
  *has = joint == 51;
  *out = *has ? 2.5f : 0;
  return LUB_OK;
}
LubStatus lub_io_load_gltf(LubContext *ctx, LubStr path, LubGltfMesh *mesh,
                           bool *has_mesh, int32_t *version, int32_t *status,
                           LubStr *error) {
  (void)ctx;
  (void)error;
  memset(mesh, 0, sizeof(*mesh));
  *has_mesh = path.len == 5;
  mesh->mesh.vert_count = 11;
  *version = 1;
  *status = 0;
  return LUB_OK;
}
LubStatus lub_phys2d_raycast_all(LubContext *ctx, LubHandle world,
                                 const LubRaycastDesc *query,
                                 LubPhys2dRaycastAllVisitorFn visitor,
                                 void *visitor_user, const LubRayHit **out,
                                 int32_t *out_count) {
  static LubRayHit hits[2];
  (void)ctx;
  assert(world == 50 && query->has_dx && query->dx == 1);
  assert(query->has_filter && query->filter.has_category_bits);
  assert(query->filter.category_bits == 0x1f && !query->filter.has_mask_bits);
  memset(hits, 0, sizeof(hits));
  hits[0].fraction = .25f;
  hits[1].fraction = -1;
  hits[1].has_category_bits = true;
  hits[1].category_bits = 0xabc;
  int32_t kept = 0;
  for (int i = 0; i < 2; i++)
    if (visitor(visitor_user, &hits[i]) >= 0)
      hits[kept++] = hits[i];
  *out = hits;
  *out_count = kept;
  return LUB_OK;
}
