// gltf.c — glTF 2.0 mesh loader. Triangle primitives required. POSITION
// required; NORMAL / TEXCOORD_0 / TANGENT / indices optional. Other attributes
// (COLOR_0 / JOINTS / WEIGHTS / TEXCOORD_1+) are ignored with a one-time
// warning.

#define CGLTF_IMPLEMENTATION
#include "cgltf.h"

#include "files.h"
#include "gltf.h"
#include <SDL3/SDL.h>

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static void path_dirname(const char *path, char *out, size_t out_size) {
  if (out_size == 0)
    return;
  out[0] = '\0';
  const char *slash = strrchr(path, '/');
  const char *backslash = strrchr(path, '\\');
  const char *sep = slash > backslash ? slash : backslash;
  if (!sep)
    return;
  size_t n = (size_t)(sep - path + 1);
  if (n >= out_size)
    n = out_size - 1;
  memcpy(out, path, n);
  out[n] = '\0';
}

static bool uri_is_external_file(const char *uri) {
  if (!uri || !uri[0])
    return false;
  return strncmp(uri, "data:", 5) != 0 && strstr(uri, "://") == NULL;
}

static char *joined_uri(const char *base_dir, const char *uri) {
  if (!uri_is_external_file(uri))
    return NULL;
  size_t bl = base_dir ? strlen(base_dir) : 0;
  size_t ul = strlen(uri);
  char *s = (char *)malloc(bl + ul + 1);
  if (!s)
    return NULL;
  if (bl)
    memcpy(s, base_dir, bl);
  memcpy(s + bl, uri, ul + 1);
  return s;
}

// An accessor is so many elements of one type at one place in a buffer, or as
// many zeros without a view. A sparse one then has other values at some places:
// this is where they are.
static cgltf_accessor sparse_places(const cgltf_accessor *acc) {
  cgltf_component_type type = acc->sparse.indices_component_type;
  return (cgltf_accessor){.type = cgltf_type_scalar,
                          .component_type = type,
                          .count = acc->sparse.count,
                          .buffer_view = acc->sparse.indices_buffer_view,
                          .offset = acc->sparse.indices_byte_offset,
                          .stride = cgltf_component_size(type)};
}

static cgltf_accessor sparse_values(const cgltf_accessor *acc) {
  return (cgltf_accessor){.type = acc->type,
                          .component_type = acc->component_type,
                          .normalized = acc->normalized,
                          .count = acc->sparse.count,
                          .buffer_view = acc->sparse.values_buffer_view,
                          .offset = acc->sparse.values_byte_offset,
                          .stride =
                              cgltf_calc_size(acc->type, acc->component_type)};
}

static cgltf_accessor without_sparse(const cgltf_accessor *acc) {
  cgltf_accessor plain = *acc;
  plain.is_sparse = false;
  return plain;
}

static bool is_index(cgltf_component_type type) {
  return type == cgltf_component_type_r_8u ||
         type == cgltf_component_type_r_16u ||
         type == cgltf_component_type_r_32u;
}

// Whether all elements stand in bytes that have been read. The numbers are the
// ones of the file, so nothing here may add them up.
static bool stands_in_buffer(const cgltf_accessor *acc) {
  const cgltf_buffer_view *view = acc->buffer_view;
  const cgltf_buffer *buffer = view->buffer;
  cgltf_size size = cgltf_calc_size(acc->type, acc->component_type);
  if (!buffer->data || view->offset > buffer->size ||
      view->size > buffer->size - view->offset)
    return false;
  if (acc->count == 0)
    return true;
  return acc->offset <= view->size && size <= view->size - acc->offset &&
         acc->count - 1 <= (view->size - acc->offset - size) / acc->stride;
}

// Whether an accessor holds that many elements of that type. cgltf reads
// wherever the numbers of the file lead, so nothing else is read.
static bool holds(const cgltf_accessor *acc, cgltf_type type,
                  cgltf_size count) {
  if (acc->type != type || acc->count != count ||
      cgltf_component_size(acc->component_type) == 0)
    return false;
  if (acc->buffer_view && !stands_in_buffer(acc))
    return false;
  if (!acc->is_sparse)
    return true;
  cgltf_accessor places = sparse_places(acc), values = sparse_values(acc);
  if (!is_index(places.component_type) || !stands_in_buffer(&places) ||
      !stands_in_buffer(&values))
    return false;
  for (cgltf_size i = 0; i < places.count; ++i)
    if (cgltf_accessor_read_index(&places, i) >= count)
      return false;
  return true;
}

// The two below take what `holds`, and are false when there is no memory for
// it.
static bool unpack_floats(const cgltf_accessor *acc, float **out) {
  size_t components = cgltf_num_components(acc->type);
  size_t n = acc->count * components;
  *out = acc->count <= INT32_MAX / (components * sizeof(float))
             ? (float *)malloc((n ? n : 1) * sizeof(float))
             : NULL;
  if (!*out)
    return false;
  // cgltf would look for the sparse values as far apart as the others are
  cgltf_accessor plain = without_sparse(acc);
  cgltf_accessor_unpack_floats(&plain, *out, n);
  if (!acc->is_sparse)
    return true;
  cgltf_accessor places = sparse_places(acc), values = sparse_values(acc);
  for (cgltf_size i = 0; i < places.count; ++i)
    cgltf_accessor_read_float(
        &values, i, *out + cgltf_accessor_read_index(&places, i) * components,
        components);
  return true;
}

static bool unpack_indices(const cgltf_accessor *acc, uint32_t **out) {
  cgltf_size n = acc->count;
  *out = n <= INT32_MAX / sizeof(uint32_t)
             ? (uint32_t *)malloc((n ? n : 1) * sizeof(uint32_t))
             : NULL;
  if (!*out)
    return false;
  cgltf_accessor plain = without_sparse(acc);
  for (cgltf_size i = 0; i < n; ++i)
    (*out)[i] = (uint32_t)cgltf_accessor_read_index(&plain, i);
  if (!acc->is_sparse)
    return true;
  cgltf_accessor places = sparse_places(acc), values = sparse_values(acc);
  for (cgltf_size i = 0; i < places.count; ++i)
    (*out)[cgltf_accessor_read_index(&places, i)] =
        (uint32_t)cgltf_accessor_read_index(&values, i);
  return true;
}

static const char *texture_uri(const cgltf_texture_view *view) {
  if (view && view->texture && view->texture->image)
    return view->texture->image->uri;
  return NULL;
}

static void load_material(GltfMaterial *out, const cgltf_material *mat,
                          const char *base_dir) {
  static const cgltf_float default_color[4] = {1, 1, 1, 1};
  const cgltf_pbr_metallic_roughness *pbr =
      mat ? &mat->pbr_metallic_roughness : NULL;
  memcpy(out->base_color_factor, pbr ? pbr->base_color_factor : default_color,
         sizeof(out->base_color_factor));
  out->metallic_factor = pbr ? pbr->metallic_factor : 1.0f;
  out->roughness_factor = pbr ? pbr->roughness_factor : 1.0f;
  out->alpha_mode = 0;
  if (mat && mat->alpha_mode == cgltf_alpha_mode_mask)
    out->alpha_mode = 1;
  else if (mat && mat->alpha_mode == cgltf_alpha_mode_blend)
    out->alpha_mode = 2;
  out->alpha_cutoff = mat ? mat->alpha_cutoff : 0.5f;
  out->double_sided = mat ? mat->double_sided != 0 : false;
  out->normal_scale = mat ? mat->normal_texture.scale : 1.0f;
  out->base_color_path =
      joined_uri(base_dir, texture_uri(pbr ? &pbr->base_color_texture : NULL));
  out->metallic_roughness_path = joined_uri(
      base_dir, texture_uri(pbr ? &pbr->metallic_roughness_texture : NULL));
  out->normal_path =
      joined_uri(base_dir, texture_uri(mat ? &mat->normal_texture : NULL));
  out->name = (mat && mat->name) ? strdup(mat->name) : NULL;
}

static bool is_damaged(const char *what, const char *path, char *err,
                       size_t err_size) {
  snprintf(err, err_size, "load_gltf: damaged (%s): %s", what, path);
  return false;
}

// Whether the values are not in the file as they are.
static bool is_compressed(const cgltf_primitive *prim,
                          const cgltf_accessor *acc) {
  const cgltf_buffer_view *view = acc->buffer_view;
  return view ? view->has_meshopt_compression && !view->buffer->data
              : prim->has_draco_mesh_compression;
}

static bool load_primitive(GltfPrimitive *out, const cgltf_primitive *prim,
                           cgltf_material *materials,
                           cgltf_size materials_count, const char *path,
                           bool *warned_unknown, char *err, size_t err_size) {
  if (prim->type != cgltf_primitive_type_triangles) {
    snprintf(err, err_size, "load_gltf: non-triangle primitive (%d) in %s",
             (int)prim->type, path);
    return false;
  }
  struct {
    const char *name;
    cgltf_attribute_type kind;
    cgltf_type type;
    float **out;
    const cgltf_accessor *acc; // NULL when the primitive has none
  } reads[] = {
      {"POSITION", cgltf_attribute_type_position, cgltf_type_vec3,
       &out->positions, NULL},
      {"NORMAL", cgltf_attribute_type_normal, cgltf_type_vec3, &out->normals,
       NULL},
      {"TEXCOORD_0", cgltf_attribute_type_texcoord, cgltf_type_vec2, &out->uvs,
       NULL},
      {"TANGENT", cgltf_attribute_type_tangent, cgltf_type_vec4, &out->tangents,
       NULL},
  };
  enum { READS = sizeof(reads) / sizeof(reads[0]) };
  for (cgltf_size i = 0; i < prim->attributes_count; ++i) {
    const cgltf_attribute *a = &prim->attributes[i];
    bool is_read = false;
    for (int k = 0; k < READS; ++k)
      if (reads[k].kind == a->type && a->index == 0) {
        reads[k].acc = a->data;
        is_read = true;
      }
    if (!is_read && !*warned_unknown) {
      fprintf(stderr, "load_gltf: ignoring unsupported attribute(s) in %s\n",
              path);
      *warned_unknown = true;
    }
  }
  const cgltf_accessor *positions = reads[0].acc, *indices = prim->indices;
  if (!positions) {
    snprintf(err, err_size, "load_gltf: POSITION attribute missing in %s",
             path);
    return false;
  }
  bool has_packed = indices && is_compressed(prim, indices);
  for (int k = 0; k < READS; ++k)
    has_packed =
        has_packed || (reads[k].acc && is_compressed(prim, reads[k].acc));
  if (has_packed) {
    snprintf(err, err_size, "load_gltf: compressed vertices in %s", path);
    return false;
  }
  for (int k = 0; k < READS; ++k)
    if (reads[k].acc && !holds(reads[k].acc, reads[k].type, positions->count))
      return is_damaged(reads[k].name, path, err, err_size);
  if (indices && !(is_index(indices->component_type) &&
                   holds(indices, cgltf_type_scalar, indices->count)))
    return is_damaged("indices", path, err, err_size);
  bool has_room = !indices || unpack_indices(indices, &out->indices);
  for (int k = 0; k < READS; ++k)
    has_room = has_room &&
               (!reads[k].acc || unpack_floats(reads[k].acc, reads[k].out));
  if (!has_room) {
    snprintf(err, err_size, "load_gltf: out of memory");
    return false;
  }
  out->vert_count = (int)positions->count;
  out->index_count = indices ? (int)indices->count : 0;
  for (int i = 0; i < out->index_count; ++i)
    if (out->indices[i] >= positions->count)
      return is_damaged("indices", path, err, err_size);
  out->material_index = -1;
  if (prim->material && materials && prim->material >= materials &&
      prim->material < materials + materials_count)
    out->material_index = (int)(prim->material - materials);
  return true;
}

static void free_primitive(GltfPrimitive *p) {
  free(p->positions);
  free(p->normals);
  free(p->uvs);
  free(p->tangents);
  free(p->indices);
}

void gltf_free(GltfMesh *mesh) {
  if (!mesh)
    return;
  for (int i = 0; i < mesh->primitive_count; ++i)
    free_primitive(&mesh->primitives[i]);
  free(mesh->primitives);
  for (int i = 0; i < mesh->material_count; ++i) {
    free(mesh->materials[i].base_color_path);
    free(mesh->materials[i].metallic_roughness_path);
    free(mesh->materials[i].normal_path);
    free(mesh->materials[i].name);
  }
  free(mesh->materials);
  free(mesh);
}

// cgltf_load_buffers percent-decodes the uri before reading, so check the
// decoded one.
static bool buffer_uris_ok(const cgltf_data *data, GltfUriCheck uri_ok) {
  for (cgltf_size i = 0; i < data->buffers_count; ++i) {
    const char *uri = data->buffers[i].uri;
    if (!uri_is_external_file(uri))
      continue;
    size_t n = strlen(uri) + 1;
    char *decoded = (char *)malloc(n);
    if (!decoded)
      return false;
    memcpy(decoded, uri, n);
    cgltf_decode_uri(decoded);
    bool ok = uri_ok(decoded);
    free(decoded);
    if (!ok)
      return false;
  }
  return true;
}

// External buffers come through the file layer, in the view of the reader
static cgltf_result read_buffer(const struct cgltf_memory_options *memory,
                                const struct cgltf_file_options *file,
                                const char *path, cgltf_size *size,
                                void **data) {
  (void)memory;
  size_t len = 0;
  void *bytes = files_read((const FileView *)file->user_data, path, &len, NULL);
  if (!bytes)
    return cgltf_result_file_not_found;
  // *size is the size the glTF declares (0: the whole file)
  if (size && len < *size) {
    SDL_free(bytes);
    return cgltf_result_data_too_short;
  }
  if (size && !*size)
    *size = len;
  *data = bytes;
  return cgltf_result_success;
}

static void release_buffer(const struct cgltf_memory_options *memory,
                           const struct cgltf_file_options *file, void *data) {
  (void)memory;
  (void)file;
  SDL_free(data);
}

GltfMesh *gltf_load(const FileView *view, const char *file, const void *bytes,
                    size_t len, const char *path, GltfUriCheck uri_ok,
                    char *err, size_t err_size) {
  cgltf_options options = {0};
  options.file.read = read_buffer;
  options.file.release = release_buffer;
  options.file.user_data = (void *)view;
  cgltf_data *data = NULL;
  cgltf_result r = cgltf_parse(&options, bytes, len, &data);
  if (r != cgltf_result_success) {
    snprintf(err, err_size, "load_gltf: parse failed (%d): %s", (int)r, path);
    return NULL;
  }
  if (uri_ok && !buffer_uris_ok(data, uri_ok)) {
    snprintf(err, err_size, "load_gltf: external uri not allowed: %s", path);
    cgltf_free(data);
    return NULL;
  }
  r = cgltf_load_buffers(&options, data, file);
  if (r != cgltf_result_success) {
    snprintf(err, err_size, "load_gltf: load_buffers failed (%d): %s", (int)r,
             path);
    cgltf_free(data);
    return NULL;
  }
  cgltf_size primitive_count = 0;
  for (cgltf_size mi = 0; mi < data->meshes_count; ++mi)
    primitive_count += data->meshes[mi].primitives_count;
  if (data->meshes_count == 0 || primitive_count == 0) {
    snprintf(err, err_size, "load_gltf: no primitives in %s", path);
    cgltf_free(data);
    return NULL;
  }

  char base_dir[4096];
  path_dirname(path, base_dir, sizeof(base_dir));

  GltfMesh *mesh = (GltfMesh *)calloc(1, sizeof(GltfMesh));
  if (!mesh) {
    snprintf(err, err_size, "load_gltf: out of memory");
    cgltf_free(data);
    return NULL;
  }
  mesh->primitives =
      (GltfPrimitive *)calloc(primitive_count, sizeof(GltfPrimitive));
  mesh->materials = (GltfMaterial *)calloc(
      data->materials_count ? data->materials_count : 1, sizeof(GltfMaterial));
  if (!mesh->primitives || !mesh->materials) {
    snprintf(err, err_size, "load_gltf: out of memory");
    gltf_free(mesh);
    cgltf_free(data);
    return NULL;
  }
  bool warned_unknown = false;
  for (cgltf_size mi = 0; mi < data->meshes_count; ++mi) {
    cgltf_mesh *m = &data->meshes[mi];
    for (cgltf_size pi = 0; pi < m->primitives_count; ++pi) {
      if (!load_primitive(&mesh->primitives[mesh->primitive_count],
                          &m->primitives[pi], data->materials,
                          data->materials_count, path, &warned_unknown, err,
                          err_size)) {
        mesh->primitive_count++;
        gltf_free(mesh);
        cgltf_free(data);
        return NULL;
      }
      mesh->primitive_count++;
    }
  }
  for (cgltf_size i = 0; i < data->materials_count; ++i)
    load_material(&mesh->materials[i], &data->materials[i], base_dir);
  mesh->material_count = (int)data->materials_count;
  cgltf_free(data);
  return mesh;
}
