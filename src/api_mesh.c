// C API of Mesh. What it gives lies in the memory of surfacenets.c and sdf.c,
// handed over to the frame, or in the frame memory.
#include "api_internal.h"
#include "sdf.h"
#include "surfacenets.h"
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
