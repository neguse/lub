// DXIL smoke: shader_compile / shader_compile_compute with SHADER_TARGET_D3D12
// must produce signed DXIL containers and reflection whose slots are HLSL
// register indices, from Slang and from the HLSL that tcs writes. No D3D12
// device involved; this only exercises the compiler path (dxcompiler.dll must
// be loadable, see the DXC fetch in CMakeLists.txt).
#include "../../src/shader.h"
#include <stdio.h>
#include <string.h>

static int g_failures = 0;

#define CHECK(cond, ...)                                                       \
  do {                                                                         \
    if (!(cond)) {                                                             \
      printf("FAIL: " __VA_ARGS__);                                            \
      printf("\n");                                                            \
      g_failures++;                                                            \
    }                                                                          \
  } while (0)

static int is_dxil_container(const ShaderBlob *b) {
  if (!b->spirv || b->bytes < 4)
    return 0;
  const char *m = (const char *)b->spirv;
  return m[0] == 'D' && m[1] == 'X' && m[2] == 'B' && m[3] == 'C';
}

static void test_triangle(void) {
  const char *vs =
      "struct V { float3 pos; float pad0; };\n"
      "StructuredBuffer<V> verts;\n"
      "struct VSOut { float4 pos : SV_Position; };\n"
      "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
      "  VSOut o; o.pos = float4(verts[vid].pos, 1.0); return o; }\n";
  const char *fs = "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n"
                   "  return float4(1.0, 0.5, 0.0, 1.0); }\n";
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  if (!shader_compile(vs, fs, SHADER_TARGET_D3D12, &vsb, &fsb, &refl, err,
                      sizeof(err))) {
    CHECK(0, "triangle: compile failed: %s", err);
    return;
  }
  CHECK(is_dxil_container(&vsb), "triangle: vs blob is not a DXIL container");
  CHECK(is_dxil_container(&fsb), "triangle: fs blob is not a DXIL container");
  CHECK(refl.storage_buf_count == 1, "triangle: storage_buf_count %d != 1",
        refl.storage_buf_count);
  CHECK(refl.storage_bufs[0].elem_stride == 16, "triangle: stride %d != 16",
        refl.storage_bufs[0].elem_stride);
  CHECK(refl.storage_bufs[0].stage == SGL_STAGE_VERTEX,
        "triangle: verts not attributed to the vertex stage");
  printf("PASS: triangle (vs %zu bytes, fs %zu bytes)\n", vsb.bytes, fsb.bytes);
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);
}

static void test_uniforms_and_texture(void) {
  const char *vs =
      "cbuffer VSParams { float4x4 mvp; };\n"
      "struct V { float3 pos; float pad0; float2 uv; float2 pad1; };\n"
      "StructuredBuffer<V> verts;\n"
      "struct VSOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };\n"
      "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
      "  V i = verts[vid];\n"
      "  VSOut o; o.pos = mul(mvp, float4(i.pos, 1.0)); o.uv = i.uv;\n"
      "  return o; }\n";
  const char *fs =
      "cbuffer FSParams { float4 tint; };\n"
      "LUB_TEXTURE2D(diffuse);\n"
      "struct FSIn { float2 uv : TEXCOORD0; };\n"
      "[shader(\"fragment\")] float4 fs_main(FSIn i) : SV_Target {\n"
      "  return LUB_SAMPLE(diffuse, i.uv) * tint; }\n";
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  if (!shader_compile(vs, fs, SHADER_TARGET_D3D12, &vsb, &fsb, &refl, err,
                      sizeof(err))) {
    CHECK(0, "ub+tex: compile failed: %s", err);
    return;
  }
  CHECK(is_dxil_container(&vsb), "ub+tex: vs blob is not a DXIL container");
  CHECK(is_dxil_container(&fsb), "ub+tex: fs blob is not a DXIL container");
  CHECK(refl.ub_count == 2, "ub+tex: ub_count %d != 2", refl.ub_count);
  int vs_ub = -1, fs_ub = -1;
  for (int i = 0; i < refl.ub_count; i++) {
    if (refl.ubs[i].stage == SGL_STAGE_VERTEX)
      vs_ub = i;
    if (refl.ubs[i].stage == SGL_STAGE_FRAGMENT)
      fs_ub = i;
  }
  CHECK(vs_ub >= 0, "ub+tex: no VS uniform block");
  CHECK(fs_ub >= 0, "ub+tex: no FS uniform block");
  if (vs_ub >= 0) {
    CHECK(refl.ubs[vs_ub].size_floats == 16, "ub+tex: VS ub size %d != 16",
          refl.ubs[vs_ub].size_floats);
    printf("  VS ub '%s' -> b%d\n", refl.ubs[vs_ub].name, refl.ubs[vs_ub].slot);
  }
  if (fs_ub >= 0) {
    printf("  FS ub '%s' -> b%d\n", refl.ubs[fs_ub].name, refl.ubs[fs_ub].slot);
  }
  CHECK(refl.tex_count == 1, "ub+tex: tex_count %d != 1", refl.tex_count);
  if (refl.tex_count == 1) {
    CHECK(refl.texs[0].img_slot >= 0, "ub+tex: img_slot %d < 0",
          refl.texs[0].img_slot);
    CHECK(refl.texs[0].smp_slot >= 0, "ub+tex: smp_slot %d < 0",
          refl.texs[0].smp_slot);
    printf("  FS tex '%s' -> t%d s%d\n", refl.texs[0].name,
           refl.texs[0].img_slot, refl.texs[0].smp_slot);
  }
  printf("PASS: ub+tex\n");
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);
}

static void test_compute(void) {
  const char *cs = "cbuffer Params { uint count; };\n"
                   "RWStructuredBuffer<float> vals;\n"
                   "[shader(\"compute\")][numthreads(64, 1, 1)]\n"
                   "void cs_main(uint3 tid : SV_DispatchThreadID) {\n"
                   "  if (tid.x < count) vals[tid.x] = vals[tid.x] * 2.0; }\n";
  ShaderBlob csb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  if (!shader_compile_compute(cs, SHADER_TARGET_D3D12, &csb, &refl, err,
                              sizeof(err))) {
    CHECK(0, "compute: compile failed: %s", err);
    return;
  }
  CHECK(is_dxil_container(&csb), "compute: cs blob is not a DXIL container");
  CHECK(refl.is_compute, "compute: is_compute not set");
  CHECK(refl.workgroup[0] == 64, "compute: workgroup[0] %d != 64",
        refl.workgroup[0]);
  CHECK(refl.storage_buf_count == 1, "compute: storage_buf_count %d != 1",
        refl.storage_buf_count);
  if (refl.storage_buf_count == 1) {
    CHECK(!refl.storage_bufs[0].readonly, "compute: RW buf marked readonly");
    printf("  CS sbuf '%s' -> u%d\n", refl.storage_bufs[0].name,
           refl.storage_bufs[0].slot);
  }
  printf("PASS: compute (cs %zu bytes)\n", csb.bytes);
  shader_blob_free(&csb);
}

// Separately declared textures and samplers pair up, and a sampler shared by
// two textures fails the compile, as on the other targets.
static void test_separate_sampler(void) {
  const char *vs =
      "struct VSOut { float2 uv : TEXCOORD0; float4 pos : SV_Position; };\n"
      "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
      "  float2 p = float2((vid << 1) & 2, vid & 2);\n"
      "  VSOut o; o.uv = p; o.pos = float4(p * 2.0 - 1.0, 0.0, 1.0);\n"
      "  return o; }\n";
  const char *fs =
      "Texture2D a; SamplerState a_sampler;\n"
      "Texture2D b; SamplerState b_sampler;\n"
      "struct FSIn { float2 uv : TEXCOORD0; };\n"
      "[shader(\"fragment\")] float4 fs_main(FSIn i) : SV_Target {\n"
      "  return a.Sample(a_sampler, i.uv) + b.Sample(b_sampler, i.uv); }\n";
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  if (!shader_compile(vs, fs, SHADER_TARGET_D3D12, &vsb, &fsb, &refl, err,
                      sizeof(err))) {
    CHECK(0, "separate sampler: compile failed: %s", err);
    return;
  }
  CHECK(refl.tex_count == 2, "separate sampler: tex_count %d != 2",
        refl.tex_count);
  for (int i = 0; i < refl.tex_count; i++) {
    char want[40];
    snprintf(want, sizeof(want), "%s_sampler", refl.texs[i].name);
    CHECK(
        strcmp(refl.texs[i].smp_name, want) == 0 && refl.texs[i].smp_slot >= 0,
        "separate sampler: %s paired with '%s' (s%d), want '%s'",
        refl.texs[i].name, refl.texs[i].smp_name, refl.texs[i].smp_slot, want);
  }
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);

  const char *shared =
      "Texture2D a; Texture2D b; SamplerState s;\n"
      "struct FSIn { float2 uv : TEXCOORD0; };\n"
      "[shader(\"fragment\")] float4 fs_main(FSIn i) : SV_Target {\n"
      "  return a.Sample(s, i.uv) + b.Sample(s, i.uv); }\n";
  err[0] = '\0';
  if (shader_compile(vs, shared, SHADER_TARGET_D3D12, &vsb, &fsb, &refl, err,
                     sizeof(err))) {
    CHECK(0, "shared sampler: compile should have failed");
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
    return;
  }
  CHECK(strstr(err, "LUB_TEXTURE2D") != NULL,
        "shared sampler: error lacks LUB_TEXTURE2D: %s", err);
  printf("PASS: separate sampler\n");
}

// VS and FS are linked into one program whose registers are unique across
// the stages; a global name both stages declare must still go to each stage
// once, paired with that stage's own sampler register.
static void test_cross_stage_names(void) {
  const char *vs_fmt =
      "Texture2D %s; SamplerState %s;\n"
      "struct VSOut { float2 uv : TEXCOORD0; float4 pos : SV_Position; };\n"
      "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
      "  float2 p = float2((vid << 1) & 2, vid & 2);\n"
      "  float h = %s.SampleLevel(%s, p, 0.0).r;\n"
      "  VSOut o; o.uv = p; o.pos = float4(p * 2.0 - 1.0, h, 1.0);\n"
      "  return o; }\n";
  const char *fs_fmt =
      "Texture2D %s; SamplerState %s;\n"
      "struct FSIn { float2 uv : TEXCOORD0; };\n"
      "[shader(\"fragment\")] float4 fs_main(FSIn i) : SV_Target {\n"
      "  return %s.Sample(%s, i.uv); }\n";
  // {vs texture, vs sampler, fs texture, fs sampler}
  const char *cases[][4] = {{"hm", "s", "albedo", "s"},
                            {"t", "vs_s", "t", "fs_s"}};
  for (int c = 0; c < 2; c++) {
    const char **n = cases[c];
    char vs[1024], fs[1024];
    snprintf(vs, sizeof(vs), vs_fmt, n[0], n[1], n[0], n[1]);
    snprintf(fs, sizeof(fs), fs_fmt, n[2], n[3], n[2], n[3]);
    ShaderBlob vsb = {0}, fsb = {0};
    ShaderReflection refl;
    char err[1024] = {0};
    if (!shader_compile(vs, fs, SHADER_TARGET_D3D12, &vsb, &fsb, &refl, err,
                        sizeof(err))) {
      CHECK(0, "cross-stage %d: compile failed: %s", c, err);
      continue;
    }
    CHECK(refl.tex_count == 2, "cross-stage %d: tex_count %d != 2", c,
          refl.tex_count);
    const ShaderTexture *vt = NULL, *ft = NULL;
    for (int i = 0; i < refl.tex_count; i++) {
      if (refl.texs[i].stage == SGL_STAGE_VERTEX)
        vt = &refl.texs[i];
      else if (refl.texs[i].stage == SGL_STAGE_FRAGMENT)
        ft = &refl.texs[i];
    }
    CHECK(vt && strcmp(vt->name, n[0]) == 0 && strcmp(vt->smp_name, n[1]) == 0,
          "cross-stage %d: vertex texture not paired with its sampler", c);
    CHECK(ft && strcmp(ft->name, n[2]) == 0 && strcmp(ft->smp_name, n[3]) == 0,
          "cross-stage %d: fragment texture not paired with its sampler", c);
    if (vt && ft) {
      CHECK(vt->img_slot != ft->img_slot && vt->smp_slot != ft->smp_slot,
            "cross-stage %d: stages share registers (t%d/s%d vs t%d/s%d)", c,
            vt->img_slot, vt->smp_slot, ft->img_slot, ft->smp_slot);
      printf("  cross-stage %d: VS %s t%d s%d, FS %s t%d s%d\n", c, vt->name,
             vt->img_slot, vt->smp_slot, ft->name, ft->img_slot, ft->smp_slot);
    }
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
  }
  printf("PASS: cross-stage names\n");
}

// DXIL reads the elements of a buffer packed, so these shaders would run here,
// but not on the other targets (see shader_layout_smoke.c).
static void test_buffer_layout(void) {
  const char *vs = "struct V { float3 pos; float2 uv; };\n"
                   "StructuredBuffer<V> verts;\n"
                   "struct VSOut { float4 pos : SV_Position; };\n"
                   "[shader(\"vertex\")] VSOut vs_main(uint vid :\n"
                   "    LUB_VERTEX_ID) {\n"
                   "  VSOut o; o.pos = float4(verts[vid].pos, 1.0);\n"
                   "  return o; }\n";
  const char *fs = "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n"
                   "  return float4(1.0, 0.5, 0.0, 1.0); }\n";
  const char *cs = "StructuredBuffer<float3> from;\n"
                   "RWStructuredBuffer<float4> to;\n"
                   "[shader(\"compute\")][numthreads(1, 1, 1)]\n"
                   "void cs_main(uint3 id : SV_DispatchThreadID) {\n"
                   "  to[id.x] = float4(from[id.x], 1.0); }\n";
  ShaderBlob a = {0}, b = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  if (shader_compile(vs, fs, SHADER_TARGET_D3D12, &a, &b, &refl, err,
                     sizeof(err))) {
    CHECK(0, "buffer layout: float3 then float2 should have failed");
    shader_blob_free(&a);
    shader_blob_free(&b);
  } else {
    CHECK(strstr(err, "verts.uv comes at byte 12") != NULL,
          "buffer layout: float3 then float2: %s", err);
  }
  err[0] = '\0';
  if (shader_compile_compute(cs, SHADER_TARGET_D3D12, &a, &refl, err,
                             sizeof(err))) {
    CHECK(0, "buffer layout: elements of float3 should have failed");
    shader_blob_free(&a);
  } else {
    CHECK(strstr(err, "stride of 16") != NULL,
          "buffer layout: elements of float3: %s", err);
  }
  printf("PASS: buffer layout\n");
}

// The HLSL of a stage of tcs goes to dxc without Slang
static void test_tcs_stages(void) {
  static const char kVs[] =
      "//tcs 1 1 0 0\n//hlsl\n"
      "StructuredBuffer<int> corner_words : register(t0);\n"
      "cbuffer corner_slots_block : register(b1) { int4 corner_slots[1]; };\n"
      "struct Given {\n"
      "  float4 mixed0 : mixed0;\n"
      "  nointerpolation int4 whole0 : whole0;\n"
      "  float4 at : SV_Position;\n"
      "};\n"
      "Given vs_main(uint corner : SV_VertexID) {\n"
      "  Given given;\n"
      "  given.mixed0 = float4(asfloat(corner_slots[0].x), 0.0f, 0.0f, 0.0f);\n"
      "  given.whole0 = int4(corner_slots[0].y, 0, 0, 0);\n"
      "  given.at = float4(asfloat(corner_words[4 + corner]), 0.0f, 0.0f, "
      "1.0f);\n"
      "  return given;\n"
      "}\n";
  static const char kPixels[] =
      "//tcs 1 1 0 0\n//hlsl\n"
      "StructuredBuffer<int> pixel_words : register(t12);\n"
      "cbuffer pixel_slots_block : register(b0) { int4 pixel_slots[1]; };\n"
      "struct Passed {\n"
      "  float4 mixed0 : mixed0;\n"
      "  nointerpolation int4 whole0 : whole0;\n"
      "};\n"
      "float4 fs_main(Passed passed) : SV_Target0 {\n"
      "  return passed.mixed0 + float4(passed.whole0) + "
      "asfloat(pixel_slots[0].x) + asfloat(pixel_words[4]);\n"
      "}\n";
  static const char kWrong[] = "//tcs 0 0 0 0\n//hlsl\n"
                               "float4 fs_main() : SV_Target0 {\n"
                               "  return nothing;\n"
                               "}\n";
  // The pixels of Gfx.Pick (src/pick.c), which take nothing from the corners
  static const char kPick[] = "struct LubPick { float4 id; };\n"
                              "ConstantBuffer<LubPick> lub_pick;\n"
                              "[shader(\"fragment\")] float4 fs_main() : "
                              "SV_Target { return lub_pick.id; }\n";
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  bool ok = shader_compile(kVs, kPixels, SHADER_TARGET_D3D12, &vsb, &fsb, &refl,
                           err, sizeof(err));
  CHECK(ok, "tcs: compile failed: %s", err);
  if (ok) {
    CHECK(is_dxil_container(&vsb), "tcs: vs blob is not a DXIL container");
    CHECK(is_dxil_container(&fsb), "tcs: fs blob is not a DXIL container");
  }
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);

  ok = shader_compile(kVs, kPick, SHADER_TARGET_D3D12, &vsb, &fsb, &refl, err,
                      sizeof(err));
  CHECK(ok, "tcs and pick: compile failed: %s", err);
  if (ok) {
    CHECK(is_dxil_container(&fsb), "tcs and pick: fs blob is not a DXIL "
                                   "container");
    CHECK(refl.ub_count == 2 && refl.ubs[0].slot == 1 &&
              refl.ubs[0].stage == SGL_STAGE_VERTEX && refl.ubs[1].slot == 0 &&
              refl.ubs[1].stage == SGL_STAGE_FRAGMENT,
          "tcs and pick: the slots of the corners are not in b1, with the "
          "index of the draw in b0");
    CHECK(refl.storage_buf_count == 1 && refl.storage_bufs[0].slot == 0,
          "tcs and pick: the words of the corners are not in t0");
  }
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);

  ok = shader_compile(kVs, kWrong, SHADER_TARGET_D3D12, &vsb, &fsb, &refl, err,
                      sizeof(err));
  CHECK(!ok && strstr(err, "undeclared identifier 'nothing'"),
        "tcs: the message is not dxc's: %s", err);
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);
  printf("PASS: tcs\n");
}

int main(void) {
  test_triangle();
  test_uniforms_and_texture();
  test_compute();
  test_separate_sampler();
  test_cross_stage_names();
  test_buffer_layout();
  test_tcs_stages();
  if (g_failures > 0) {
    printf("%d check(s) failed\n", g_failures);
    return 1;
  }
  printf("All shader d3d12 smoke tests passed\n");
  return 0;
}
