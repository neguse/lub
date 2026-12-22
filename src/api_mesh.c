// C API of Mesh. What it gives lies in the memory of surfacenets.c and sdf.c,
// handed over to the frame, or in the frame memory.
#include "api_internal.h"
#include "sdf.h"
#include "surfacenets.h"
#include <math.h>
#include <stdlib.h>
#include <string.h>

_Static_assert(sizeof(LubVec3) == 3 * sizeof(float) &&
                   sizeof(LubVec2) == 2 * sizeof(float),
               "the vectors are plain floats");

void api_mesh_take(App *app, SnMesh *m, LubMeshData *out) {
  memset(out, 0, sizeof(*out));
  out->positions = (const LubVec3 *)m->positions;
  out->positions_count = (int32_t)m->vert_count;
  out->normals = (const LubVec3 *)m->normals;
  out->normals_count = m->normals ? (int32_t)m->vert_count : 0;
  out->indices = (const int32_t *)m->indices;
  out->indices_count = (int32_t)m->index_count;
  app_frame_garbage_push(app, m->positions);
  app_frame_garbage_push(app, m->normals);
  app_frame_garbage_push(app, m->indices);
  memset(m, 0, sizeof(*m));
}

LubStatus lub_mesh_surface_nets(LubContext *ctx, const float *grid,
                                int32_t grid_count, int32_t nx, int32_t ny,
                                int32_t nz, float cell, LubVec3 origin,
                                LubMeshData *out) {
  App *app = lub_api_app(ctx);
  if (nx < 2 || ny < 2 || nz < 2)
    return lub_api_fail(
        app, "surface_nets: grid dims must be >= 2 (got %dx%dx%d)", nx, ny, nz);
  if (!(cell > 0))
    return lub_api_fail(app, "surface_nets: cell must be > 0");
  size_t total = (size_t)nx * (size_t)ny * (size_t)nz;
  if (total > (size_t)1 << 27)
    return lub_api_fail(app, "surface_nets: grid too large (%dx%dx%d)", nx, ny,
                        nz);
  if ((size_t)grid_count < total)
    return lub_api_fail(app, "surface_nets: grid has %d values, need %zu",
                        grid_count, total);
  SnMesh nets = {0};
  if (!sn_mesh_from_grid(grid, nx, ny, nz, cell, origin.x, origin.y, origin.z,
                         &nets)) {
    sn_mesh_free(&nets);
    return lub_api_fail(app, "surface_nets: out of memory");
  }
  api_mesh_take(app, &nets, out);
  return LUB_OK;
}

LubStatus lub_mesh_sdf_mesh(LubContext *ctx, const LubSdfNode *nodes,
                            int32_t nodes_count, int32_t root, int32_t n,
                            float skin_k, LubMeshData *out) {
  App *app = lub_api_app(ctx);
  char err[256];
  SdfTree tree;
  if (!sdf_tree_convert(nodes, nodes_count, root, &tree, err, sizeof(err)))
    return lub_api_fail(app, "%s", err);
  SdfMeshOut sdf;
  if (!sdf_mesh_build(&tree, n, skin_k, &sdf, err, sizeof(err))) {
    sdf_mesh_out_free(&sdf);
    sdf_tree_free(&tree);
    return lub_api_fail(app, "%s", err);
  }
  int32_t count = (int32_t)sdf.mesh.vert_count;
  api_mesh_take(app, &sdf.mesh, out);
  if (sdf.colors) {
    out->colors = (const LubVec3 *)sdf.colors;
    out->colors_count = count;
    app_frame_garbage_push(app, sdf.colors);
  }
  if (sdf.metal_rough) {
    out->metal_rough = (const LubVec2 *)sdf.metal_rough;
    out->metal_rough_count = count;
    app_frame_garbage_push(app, sdf.metal_rough);
  }
  if (sdf.joints) {
    int32_t *joints = (int32_t *)lub_api_frame_memory(app, (size_t)count * 2 *
                                                               sizeof(int32_t));
    for (int32_t i = 0; i < count * 2; ++i)
      joints[i] = (int32_t)sdf.joints[i];
    free(sdf.joints);
    out->joints = joints;
    out->joints_count = count * 2;
  }
  if (sdf.weights) {
    out->weights = sdf.weights;
    out->weights_count = count * 2;
    app_frame_garbage_push(app, sdf.weights);
  }
  LubSdfBone *bones = (LubSdfBone *)lub_api_frame_memory(
      app, (size_t)tree.part_count * sizeof(*bones));
  for (int i = 0; i < tree.part_count; ++i) {
    const SdfPart *part = &tree.parts[i];
    bones[i].name = lub_api_frame_str(app, part->name);
    bones[i].pivot = (LubVec3){part->pivot[0], part->pivot[1], part->pivot[2]};
  }
  out->bones = bones;
  out->bones_count = tree.part_count;
  out->bounds_min = (LubVec3){sdf.mn[0], sdf.mn[1], sdf.mn[2]};
  out->bounds_max = (LubVec3){sdf.mx[0], sdf.mx[1], sdf.mx[2]};
  out->cell = sdf.cell;
  sdf_tree_free(&tree);
  return LUB_OK;
}

#define PART_MAX_CUTS 4096
#define PART_PI 3.14159265358979323846f

typedef struct PartsOut {
  LubVec3 *positions, *normals, *colors;
  LubVec2 *metal_rough;
  int32_t *indices;
  int32_t vertex_count, index_count;
} PartsOut;

static void part_vertex(PartsOut *o, const LubMeshPart *part, LubVec3 position,
                        LubVec3 normal) {
  int32_t at = o->vertex_count++;
  o->positions[at] = position;
  o->normals[at] = normal;
  o->colors[at] = (LubVec3){part->color.r, part->color.g, part->color.b};
  o->metal_rough[at] = (LubVec2){part->metallic, part->roughness};
}

static void part_triangle(PartsOut *o, int32_t a, int32_t b, int32_t c) {
  o->indices[o->index_count++] = a;
  o->indices[o->index_count++] = b;
  o->indices[o->index_count++] = c;
}

// The corners go along the edge.
static void part_quad(PartsOut *o, const LubMeshPart *part,
                      const LubVec3 corners[4], LubVec3 normal) {
  int32_t first = o->vertex_count;
  for (int i = 0; i < 4; ++i)
    part_vertex(o, part, corners[i], normal);
  part_triangle(o, first, first + 1, first + 2);
  part_triangle(o, first, first + 2, first + 3);
}

static void part_box(PartsOut *o, const LubMeshPart *part) {
  LubVec3 center = part->a, half = part->b;
  // Which side of x, y and z the four corners of each face are on
  static const signed char faces[6][4][3] = {
      {{1, -1, -1}, {1, 1, -1}, {1, 1, 1}, {1, -1, 1}},
      {{-1, -1, -1}, {-1, -1, 1}, {-1, 1, 1}, {-1, 1, -1}},
      {{-1, 1, -1}, {-1, 1, 1}, {1, 1, 1}, {1, 1, -1}},
      {{-1, -1, -1}, {1, -1, -1}, {1, -1, 1}, {-1, -1, 1}},
      {{-1, -1, 1}, {1, -1, 1}, {1, 1, 1}, {-1, 1, 1}},
      {{-1, -1, -1}, {-1, 1, -1}, {1, 1, -1}, {1, -1, -1}},
  };
  static const LubVec3 normals[6] = {{1, 0, 0},  {-1, 0, 0}, {0, 1, 0},
                                     {0, -1, 0}, {0, 0, 1},  {0, 0, -1}};
  for (int face = 0; face < 6; ++face) {
    LubVec3 corners[4];
    for (int i = 0; i < 4; ++i) {
      const signed char *side = faces[face][i];
      corners[i] = (LubVec3){center.x + (float)side[0] * half.x,
                             center.y + (float)side[1] * half.y,
                             center.z + (float)side[2] * half.z};
    }
    part_quad(o, part, corners, normals[face]);
  }
}

static void part_sphere(PartsOut *o, const LubMeshPart *part) {
  LubVec3 center = part->a;
  float r = part->b.x;
  int rings = part->rings, segs = part->segs;
  int32_t first = o->vertex_count;
  for (int ring = 0; ring <= rings; ++ring) {
    float up = -PART_PI * 0.5f + (float)ring / (float)rings * PART_PI;
    for (int seg = 0; seg <= segs; ++seg) {
      float around = (float)seg / (float)segs * PART_PI * 2;
      LubVec3 n = {cosf(around) * cosf(up), sinf(up), sinf(around) * cosf(up)};
      LubVec3 p = {center.x + n.x * r, center.y + n.y * r, center.z + n.z * r};
      part_vertex(o, part, p, n);
    }
  }
  for (int ring = 0; ring < rings; ++ring) {
    for (int seg = 0; seg < segs; ++seg) {
      int32_t a = first + ring * (segs + 1) + seg;
      int32_t d = a + segs + 1;
      part_triangle(o, a, a + 1, d + 1);
      part_triangle(o, a, d + 1, d);
    }
  }
}

static void part_cylinder(PartsOut *o, const LubMeshPart *part) {
  LubVec3 center = part->a;
  float r = part->b.x, half = part->b.y * 0.5f;
  int segs = part->segs;
  // The ring of the side at the bottom and at the top, and the two lids, each
  // with a point in the middle
  int32_t first = o->vertex_count;
  for (int up = -1; up <= 1; up += 2) {
    for (int lid = 0; lid <= 1; ++lid) {
      LubVec3 level = {center.x, center.y + (float)up * half, center.z};
      if (lid)
        part_vertex(o, part, level, (LubVec3){0, (float)up, 0});
      for (int seg = 0; seg < segs; ++seg) {
        float around = (float)seg / (float)segs * PART_PI * 2;
        LubVec3 side = {cosf(around), 0, sinf(around)};
        LubVec3 at = {level.x + side.x * r, level.y, level.z + side.z * r};
        part_vertex(o, part, at, lid ? (LubVec3){0, (float)up, 0} : side);
      }
    }
  }
  int32_t bottom = first + segs, top = first + segs * 2 + 1;
  int32_t cover = top + segs;
  // The lids come behind the whole side: a cylinder that is seen through shows
  // its triangles in this order
  for (int seg = 0; seg < segs; ++seg) {
    int next = (seg + 1) % segs;
    part_triangle(o, first + seg, top + seg, top + next);
    part_triangle(o, first + seg, top + next, first + next);
  }
  for (int seg = 0; seg < segs; ++seg)
    part_triangle(o, cover, cover + 1 + seg, cover + 1 + (seg + 1) % segs);
  for (int seg = 0; seg < segs; ++seg)
    part_triangle(o, bottom, bottom + 1 + (seg + 1) % segs, bottom + 1 + seg);
}

static bool part_cuts_fit(int32_t cuts, int32_t least) {
  return cuts >= least && cuts <= PART_MAX_CUTS;
}

LubStatus lub_mesh_parts_mesh(LubContext *ctx, const LubMeshPart *parts,
                              int32_t parts_count, LubMeshData *out) {
  App *app = lub_api_app(ctx);
  memset(out, 0, sizeof(*out));
  int64_t vertices = 0, indices = 0;
  for (int32_t i = 0; i < parts_count; ++i) {
    const LubMeshPart *part = &parts[i];
    switch (part->kind) {
    case LUB_MESH_PART_KIND_TRIANGLE:
      vertices += 3;
      indices += 3;
      break;
    case LUB_MESH_PART_KIND_QUAD:
      vertices += 4;
      indices += 6;
      break;
    case LUB_MESH_PART_KIND_BOX:
      vertices += 24;
      indices += 36;
      break;
    case LUB_MESH_PART_KIND_SPHERE:
      if (!part_cuts_fit(part->rings, 1) || !part_cuts_fit(part->segs, 3))
        return lub_api_fail(
            app, "mesh_parts: a sphere can not have %d rings of %d (part %d)",
            part->rings, part->segs, i);
      vertices += ((int64_t)part->rings + 1) * (part->segs + 1);
      indices += (int64_t)part->rings * part->segs * 6;
      break;
    case LUB_MESH_PART_KIND_CYLINDER:
      if (!part_cuts_fit(part->segs, 3))
        return lub_api_fail(
            app, "mesh_parts: a cylinder can not have %d sides (part %d)",
            part->segs, i);
      vertices += (int64_t)part->segs * 4 + 2;
      indices += (int64_t)part->segs * 12;
      break;
    default:
      return lub_api_fail(app, "mesh_parts: unknown kind %d (part %d)",
                          (int)part->kind, i);
    }
  }
  if (vertices * (int64_t)sizeof(LubVec3) > INT32_MAX ||
      indices * (int64_t)sizeof(int32_t) > INT32_MAX)
    return lub_api_fail(app, "mesh_parts: %lld vertices are too many",
                        (long long)vertices);
  PartsOut o = {0};
  size_t vectors = (size_t)vertices * sizeof(LubVec3);
  o.positions = (LubVec3 *)lub_api_frame_memory(app, vectors);
  o.normals = (LubVec3 *)lub_api_frame_memory(app, vectors);
  o.colors = (LubVec3 *)lub_api_frame_memory(app, vectors);
  o.metal_rough =
      (LubVec2 *)lub_api_frame_memory(app, (size_t)vertices * sizeof(LubVec2));
  o.indices =
      (int32_t *)lub_api_frame_memory(app, (size_t)indices * sizeof(int32_t));
  for (int32_t i = 0; i < parts_count; ++i) {
    const LubMeshPart *part = &parts[i];
    const LubVec3 corners[4] = {part->a, part->b, part->c, part->d};
    switch (part->kind) {
    case LUB_MESH_PART_KIND_TRIANGLE:
      for (int corner = 0; corner < 3; ++corner)
        part_vertex(&o, part, corners[corner], part->normal);
      part_triangle(&o, o.vertex_count - 3, o.vertex_count - 2,
                    o.vertex_count - 1);
      break;
    case LUB_MESH_PART_KIND_QUAD:
      part_quad(&o, part, corners, part->normal);
      break;
    case LUB_MESH_PART_KIND_BOX:
      part_box(&o, part);
      break;
    case LUB_MESH_PART_KIND_SPHERE:
      part_sphere(&o, part);
      break;
    case LUB_MESH_PART_KIND_CYLINDER:
      part_cylinder(&o, part);
      break;
    }
  }
  for (int32_t i = 0; i < o.vertex_count; ++i) {
    LubVec3 p = o.positions[i];
    if (i == 0)
      out->bounds_min = out->bounds_max = p;
    LubVec3 *low = &out->bounds_min, *high = &out->bounds_max;
    *low =
        (LubVec3){fminf(low->x, p.x), fminf(low->y, p.y), fminf(low->z, p.z)};
    *high = (LubVec3){fmaxf(high->x, p.x), fmaxf(high->y, p.y),
                      fmaxf(high->z, p.z)};
  }
  out->positions = o.positions;
  out->positions_count = o.vertex_count;
  out->normals = o.normals;
  out->normals_count = o.vertex_count;
  out->colors = o.colors;
  out->colors_count = o.vertex_count;
  out->metal_rough = o.metal_rough;
  out->metal_rough_count = o.vertex_count;
  out->indices = o.indices;
  out->indices_count = o.index_count;
  return LUB_OK;
}

// A column of the mesh is as long as the vertices need, or empty.
static bool column_fits(App *app, const char *name, int32_t have,
                        int32_t need) {
  if (have == 0 || have == need)
    return true;
  lub_api_fail(app, "mesh_interleave: %s has %d items, the vertices need %d",
               name, have, need);
  return false;
}

LubStatus lub_mesh_interleave(LubContext *ctx, const LubMeshData *m,
                              LubMeshLayout layout, const float **out,
                              int32_t *out_count) {
  App *app = lub_api_app(ctx);
  static const int strides[] = {
      [LUB_MESH_LAYOUT_POSITION_NORMAL] = 8,
      [LUB_MESH_LAYOUT_POSITION_NORMAL_UV] = 12,
      [LUB_MESH_LAYOUT_POSITION_NORMAL_UV_TANGENT] = 16,
      [LUB_MESH_LAYOUT_POSITION_NORMAL_COLOR] = 16,
      [LUB_MESH_LAYOUT_POSITION_NORMAL_COLOR_SKIN] = 20,
  };
  if (layout < LUB_MESH_LAYOUT_POSITION_NORMAL ||
      layout > LUB_MESH_LAYOUT_POSITION_NORMAL_COLOR_SKIN)
    return lub_api_fail(app, "mesh_interleave: unknown layout %d", (int)layout);
  int32_t n = m->positions_count;
  int stride = strides[layout];
  if (!column_fits(app, "Normals", m->normals_count, n) ||
      !column_fits(app, "Uvs", m->uvs_count, n) ||
      !column_fits(app, "Tangents", m->tangents_count, n) ||
      !column_fits(app, "Colors", m->colors_count, n) ||
      !column_fits(app, "MetalRough", m->metal_rough_count, n) ||
      !column_fits(app, "Joints", m->joints_count, n * 2) ||
      !column_fits(app, "Weights", m->weights_count, n * 2))
    return LUB_ERROR;
  if ((int64_t)n * stride * (int64_t)sizeof(float) > INT32_MAX)
    return lub_api_fail(app, "mesh_interleave: %d vertices are too many", n);
  size_t size = (size_t)n * (size_t)stride * sizeof(float);
  float *to = (float *)lub_api_frame_memory(app, size);
  memset(to, 0, size);
  bool uv = layout == LUB_MESH_LAYOUT_POSITION_NORMAL_UV ||
            layout == LUB_MESH_LAYOUT_POSITION_NORMAL_UV_TANGENT;
  bool color = layout >= LUB_MESH_LAYOUT_POSITION_NORMAL_COLOR;
  for (int32_t i = 0; i < n; ++i) {
    float *v = to + (size_t)i * (size_t)stride;
    memcpy(v, &m->positions[i], sizeof(LubVec3));
    LubVec3 normal = m->normals_count ? m->normals[i] : (LubVec3){0, 0, 1};
    memcpy(v + 4, &normal, sizeof(normal));
    if (uv && m->uvs_count)
      memcpy(v + 8, &m->uvs[i], sizeof(LubVec2));
    if (layout == LUB_MESH_LAYOUT_POSITION_NORMAL_UV_TANGENT) {
      // With w = 0 the shader takes the tangent from derivatives
      LubVec4 t = m->tangents_count ? m->tangents[i] : (LubVec4){1, 0, 0, 0};
      memcpy(v + 12, &t, sizeof(t));
    }
    if (color) {
      LubVec3 c = m->colors_count ? m->colors[i] : (LubVec3){0.8f, 0.8f, 0.8f};
      LubVec2 mr =
          m->metal_rough_count ? m->metal_rough[i] : (LubVec2){0, 0.8f};
      memcpy(v + 8, &c, sizeof(c));
      memcpy(v + 12, &mr, sizeof(mr));
    }
    if (layout == LUB_MESH_LAYOUT_POSITION_NORMAL_COLOR_SKIN) {
      bool skin = m->joints_count && m->weights_count;
      v[16] = skin ? (float)m->joints[i * 2] : 0;
      v[17] = skin ? m->weights[i * 2] : 1;
      v[18] = skin ? (float)m->joints[i * 2 + 1] : 0;
      v[19] = skin ? m->weights[i * 2 + 1] : 0;
    }
  }
  *out = to;
  *out_count = n * stride;
  return LUB_OK;
}
