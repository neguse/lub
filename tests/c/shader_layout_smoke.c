// Buffer layout smoke: the elements of a StructuredBuffer<T> must have the same
// layout on every target, so shader_compile rejects a T whose std430 layout
// differs from tight packing and accepts one that is already aligned. The
// SDL_GPU (SPIR-V), WGSL and Metal targets must give the same verdicts, and
// Metal must declare the elements with the packed vector types that make the
// MSL layout tight. (shader_d3d12_smoke.c does this for DXIL.) It also checks
// that separately declared textures and samplers pair up, and that shapes lub
// can't bind fail the compile instead of reaching the GPU. The WGSL target
// (what the web player runs) checks the pairing and the bind groups the
// webgpu backend expects. Shaders that share a stage come out as they do
// without the other. A stage that tcs wrote is taken in the form of the target.
#include "../../src/dxc.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifndef _WIN32
// Only the lub of Windows has dxcompiler. What lub does with a stage besides is
// the same everywhere, so elsewhere this is what comes out for any HLSL.
bool dxc_compile(const char *hlsl, SglShaderStage stage, ShaderBlob *out,
                 char *err_buf, size_t err_buf_size) {
  (void)hlsl;
  (void)stage;
  (void)err_buf;
  (void)err_buf_size;
  out->bytes = 4;
  out->spirv = malloc(out->bytes);
  memcpy(out->spirv, "DXBC", out->bytes);
  return true;
}
#endif

static int g_failures = 0;

#define CHECK(cond, ...)                                                       \
  do {                                                                         \
    if (!(cond)) {                                                             \
      printf("FAIL: " __VA_ARGS__);                                            \
      printf("\n");                                                            \
      g_failures++;                                                            \
    }                                                                          \
  } while (0)

static const char *kFs =
    "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n"
    "  return float4(1.0, 0.5, 0.0, 1.0); }\n";

// `types` declares V, which has a pos.
static const char *vs_with(const char *types, char *buf, size_t cap) {
  snprintf(
      buf, cap,
      "%s\n"
      "StructuredBuffer<V> verts;\n"
      "struct VSOut { float4 pos : SV_Position; };\n"
      "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
      "  VSOut o; o.pos = float4(verts[vid].pos.xy, 0.0, 1.0); return o; }\n",
      types);
  return buf;
}

static ShaderTargetBackend g_target = SHADER_TARGET_SDLGPU;

static void expect_vs(const char *label, const char *vs, int should_pass,
                      int stride, const char *err_needle) {
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  int ok =
      shader_compile(vs, kFs, g_target, &vsb, &fsb, &refl, err, sizeof(err));
  if (should_pass) {
    CHECK(ok, "%s: compile failed: %s", label, err);
    if (ok) {
      CHECK(refl.storage_buf_count == 1, "%s: storage_buf_count %d != 1", label,
            refl.storage_buf_count);
      CHECK(refl.storage_bufs[0].elem_stride == stride, "%s: stride %d != %d",
            label, refl.storage_bufs[0].elem_stride, stride);
      if (g_target == SHADER_TARGET_METAL && strstr(vs, "float3 pos"))
        CHECK(strstr((const char *)vsb.spirv, "packed_float3 pos") != NULL,
              "%s: MSL does not pack float3", label);
    }
  } else {
    CHECK(!ok, "%s: compile should have failed", label);
    CHECK(strstr(err, "buffer layout") != NULL,
          "%s: error lacks 'buffer layout': %s", label, err);
    CHECK(strstr(err, err_needle) != NULL, "%s: error lacks '%s': %s", label,
          err_needle, err);
  }
  if (ok) {
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
  }
  printf("%s: %s%s%s\n", ok == should_pass ? "PASS" : "FAIL", label,
         ok ? "" : " -> ", ok ? "" : err);
}

// The buffer holds the V that these types declare.
static void expect_types(const char *label, const char *types, int should_pass,
                         int stride, const char *err_needle) {
  char vs[1024];
  vs_with(types, vs, sizeof(vs));
  expect_vs(label, vs, should_pass, stride, err_needle);
}

// The buffer holds structs of these members.
static void expect(const char *label, const char *members, int should_pass,
                   int stride, const char *err_needle) {
  char types[512];
  snprintf(types, sizeof(types), "struct V { %s };", members);
  expect_types(label, types, should_pass, stride, err_needle);
}

// The buffer holds this type itself.
static void expect_alone(const char *type, int should_pass, int stride,
                         const char *err_needle) {
  char vs[1024];
  snprintf(vs, sizeof(vs),
           "StructuredBuffer<%s> verts;\n"
           "struct VSOut { float4 pos : SV_Position; };\n"
           "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
           "  %s v = verts[vid];\n"
           "  VSOut o; o.pos = float4(0.0, 0.0, 0.0, 1.0); return o; }\n",
           type, type);
  expect_vs(type, vs, should_pass, stride, err_needle);
}

static void run_target(ShaderTargetBackend target) {
  g_target = target;
  expect("float2 pair", "float2 pos; float2 uv;", 1, 16, NULL);
  expect("padded float3", "float3 pos; float pad; float2 uv; float2 pad2;", 1,
         32, NULL);
  expect("float3 then float2", "float3 pos; float2 uv;", 0, 0, "uv");
  expect("size not multiple of 16", "float3 pos; float pad; float2 uv;", 0, 0,
         "multiple of 16");
  expect("float3 array", "float3 p[2]; float2 pos;", 0, 0, "stride");
  expect("float4x4 and int4", "float4 pos; float4x4 bind; int4 joints;", 1, 96,
         NULL);
  expect("rows of 3", "float4x3 bind; float4 pos;", 0, 0, "rows");
  expect("rows of a square", "float3x3 bind; float4 pos;", 0, 0, "rows");
  expect("columns of 3", "column_major float3x4 bind; float4 pos;", 0, 0,
         "columns");
  expect("columns of 4", "column_major float4x3 bind; float4 pos;", 1, 64,
         NULL);
  expect("columns of 2", "column_major float2x4 bind; float2 pos;", 1, 40,
         NULL);
  expect_types("fields of a base",
               "struct P { float4 pos; }; struct V : P { float4 uv; };", 1, 32,
               NULL);
  expect_types("a float after a base",
               "struct P { float4 pos; }; struct V : P { float b; };", 0, 0,
               "multiple of 16");
  expect_types("a base that ends short",
               "struct A { float2 a; }; struct B : A { float b; };\n"
               "struct V : B { float2 pos; };",
               0, 0, "verts.$base");
  expect_types("a float4 after a base",
               "struct P { float2 a; }; struct V : P { float4 pos; };", 0, 0,
               "verts.pos");
  expect_types("only a base", "struct P { float4 pos; }; struct V : P { };", 1,
               16, NULL);
  expect_types("a base of nothing",
               "struct P { }; struct V : P { float4 pos; };", 1, 16, NULL);
  expect_types("an enum",
               "enum Kind : uint { A, B };\n"
               "struct V { float2 pos; Kind kind; uint n; };",
               1, 16, NULL);
  if (target != SHADER_TARGET_WGSL) // Slang has no bytes there, and says so
    expect_types("an enum of bytes",
                 "enum Kind : uint8_t { A, B };\n"
                 "struct V { float2 pos; Kind kind; uint n; };",
                 0, 0, "verts.kind");
  expect("struct in a struct", "float4 pos; struct { float2 a; uint b; } in;",
         0, 0, "in");
  expect("bool", "float2 pos; bool on; int n;", 0, 0, "verts.on");
  expect("half", "float2 pos; half2 uv; int n;", 0, 0, "verts.uv");
  expect_alone("float", 1, 4, NULL);
  expect_alone("uint2", 1, 8, NULL);
  expect_alone("float4x4", 1, 64, NULL);
  expect_alone("float3", 0, 0, "stride");
  expect_alone("bool", 0, 0, "verts");
}

// Texture/sampler pairing and the SPIR-V descriptor layout check.
static const char *kQuadVs =
    "struct VSOut { float2 uv : TEXCOORD0; float4 pos : SV_Position; };\n"
    "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
    "  float2 p = float2((vid << 1) & 2, vid & 2);\n"
    "  VSOut o; o.uv = p; o.pos = float4(p * 2.0 - 1.0, 0.0, 1.0);\n"
    "  return o; }\n";

// `pairs` lists "<v|f|c>:<texture>=<sampler>" separated by spaces; each must
// appear in the reflection.
static void check_pairs(const char *label, const ShaderReflection *refl,
                        const char *pairs) {
  char buf[256];
  snprintf(buf, sizeof(buf), "%s", pairs ? pairs : "");
  for (char *tok = strtok(buf, " "); tok; tok = strtok(NULL, " ")) {
    SglShaderStage stage = tok[0] == 'v'   ? SGL_STAGE_VERTEX
                           : tok[0] == 'c' ? SGL_STAGE_COMPUTE
                                           : SGL_STAGE_FRAGMENT;
    char *tex = tok + 2;
    char *smp = strchr(tex, '=');
    *smp++ = '\0';
    int found = 0;
    for (int i = 0; i < refl->tex_count; i++) {
      const ShaderTexture *t = &refl->texs[i];
      if (t->stage == stage && strcmp(t->name, tex) == 0) {
        found = 1;
        CHECK(strcmp(t->smp_name, smp) == 0 && t->smp_slot >= 0,
              "%s: %s paired with '%s' (slot %d), want '%s'", label, tex,
              t->smp_name, t->smp_slot, smp);
      }
    }
    CHECK(found, "%s: texture %s not reflected", label, tex);
  }
}

static void report(const char *label, int ok, const char *err_needle,
                   const char *err) {
  if (err_needle) {
    CHECK(!ok, "%s: compile should have failed", label);
    CHECK(strstr(err, err_needle) != NULL, "%s: error lacks '%s': %s", label,
          err_needle, err);
  } else {
    CHECK(ok, "%s: compile failed: %s", label, err);
  }
  printf("%s: %s%s%s\n", ok == !err_needle ? "PASS" : "FAIL", label,
         ok ? "" : " -> ", ok ? "" : err);
}

static void expect_graphics(const char *label, const char *vs, const char *fs,
                            const char *pairs, const char *err_needle) {
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  int ok =
      shader_compile(vs, fs, g_target, &vsb, &fsb, &refl, err, sizeof(err));
  if (ok && !err_needle)
    check_pairs(label, &refl, pairs);
  if (ok) {
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
  }
  report(label, ok, err_needle, err);
}

static void expect_fs(const char *label, const char *decls, const char *body,
                      const char *pairs, const char *err_needle) {
  char fs[1024];
  snprintf(fs, sizeof(fs),
           "%s\nstruct FSIn { float2 uv : TEXCOORD0; };\n"
           "[shader(\"fragment\")] float4 fs_main(FSIn i) : SV_Target {\n"
           "  return %s; }\n",
           decls, body);
  expect_graphics(label, kQuadVs, fs, pairs, err_needle);
}

// Every vector that an MSL buffer holds is packed, also the ones inside of
// nested structs and arrays, and elements that are vectors themselves.
static void run_msl_packing(void) {
  const char *cs =
      "struct Bone { float3 tip; float w; };\n"
      "struct Limb { Bone root; Bone rest[2]; float4x4 bind; };\n"
      "StructuredBuffer<Limb> src;\n"
      "StructuredBuffer<float4> loose;\n"
      "RWStructuredBuffer<Limb> dst;\n"
      "[shader(\"compute\")][numthreads(1, 1, 1)]\n"
      "void cs_main(uint3 id : SV_DispatchThreadID) {\n"
      "  Limb l = src[id.x];\n"
      "  l.rest[1].tip = mul(l.bind, float4(src[id.y].root.tip, 1)).xyz;\n"
      "  dst[id.x] = l;\n"
      "  dst[id.x].rest[0].tip.y += loose[id.x].y; }\n";
  const char *want[] = {"packed_float3 tip", "packed_float4 device*",
                        "packed_float4, int(4)>"};
  const char *label = "msl packing";
  ShaderBlob b = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  int ok = shader_compile_compute(cs, SHADER_TARGET_METAL, &b, &refl, err,
                                  sizeof(err));
  if (ok) {
    const char *msl = (const char *)b.spirv;
    for (int i = 0; i < 3; i++)
      CHECK(strstr(msl, want[i]) != NULL, "%s: MSL lacks '%s'", label, want[i]);
    shader_blob_free(&b);
  }
  report(label, ok, NULL, err);
}

// SDL_GPU runs on Vulkan 1.0, which takes SPIR-V 1.0 only.
static void expect_spirv_1_0(const char *label, const char *vs,
                             const char *fs) {
  ShaderBlob b[2] = {{0}, {0}};
  ShaderReflection refl;
  char err[1024] = {0};
  int ok = shader_compile(vs, fs, SHADER_TARGET_SDLGPU, &b[0], &b[1], &refl,
                          err, sizeof(err));
  for (int i = 0; ok && i < 2; i++) {
    uint32_t version = ((const uint32_t *)b[i].spirv)[1];
    CHECK(version == 0x00010000, "%s: SPIR-V version %x in stage %d", label,
          (unsigned)version, i);
    shader_blob_free(&b[i]);
  }
  report(label, ok, NULL, err);
}

static void run_spirv_version(void) {
  // Functions that other stages have too, in newer versions of SPIR-V
  expect_spirv_1_0(
      "spirv version of derivatives", kQuadVs,
      "struct FSIn { float2 uv : TEXCOORD0; };\n"
      "StructuredBuffer<float4> tints;\n"
      "[shader(\"fragment\")] float4 fs_main(FSIn i)\n"
      "    : SV_Target {\n"
      "  return tints[int(i.uv.x)] * (ddx(i.uv.x) + ddy(i.uv.y) +\n"
      "                               fwidth(i.uv.x)); }\n");
  // The stage still has to have what it uses
  expect_graphics("derivative in the vertex stage",
                  "struct VSOut { float4 pos : SV_Position; };\n"
                  "[shader(\"vertex\")] VSOut vs_main(uint vid :\n"
                  "    LUB_VERTEX_ID) {\n"
                  "  VSOut o; o.pos = ddx(float4(vid, 0, 0, 1)); return o; }\n",
                  kFs, NULL, "'vertex' stage");
}

static void run_texture_target(ShaderTargetBackend target) {
  g_target = target;
  expect_fs("macro texture", "LUB_TEXTURE2D(a);", "LUB_SAMPLE(a, i.uv)", NULL,
            NULL);
  expect_fs("named samplers",
            "Texture2D a; SamplerState a_sampler;\n"
            "Texture2D b; SamplerState b_sampler;",
            "a.Sample(a_sampler, i.uv) + b.Sample(b_sampler, i.uv)",
            "f:a=a_sampler f:b=b_sampler", NULL);
  expect_fs("named samplers in the other order",
            "Texture2D a; Texture2D b; SamplerState b_s; SamplerState a_s;",
            "a.Sample(a_s, i.uv) + b.Sample(b_s, i.uv)", "f:a=a_s f:b=b_s",
            NULL);
  expect_fs("sampler declared before its texture",
            "SamplerState albedoSampler; Texture2D albedo;",
            "albedo.Sample(albedoSampler, i.uv)", "f:albedo=albedoSampler",
            NULL);
  expect_fs("longest texture name wins",
            "Texture2D tex; Texture2D tex_detail;\n"
            "SamplerState tex_detail_s; SamplerState tex_s;",
            "tex.Sample(tex_s, i.uv) + tex_detail.Sample(tex_detail_s, i.uv)",
            "f:tex=tex_s f:tex_detail=tex_detail_s", NULL);
  expect_fs("unnamed sampler by order", "Texture2D a; SamplerState s;",
            "a.Sample(s, i.uv)", "f:a=s", NULL);
  expect_fs("Load-only texture next to a named sampler",
            "Texture2D img; SamplerState img_sampler; Texture2D lut;",
            "img.Sample(img_sampler, i.uv) + lut.Load(int3(0, 0, 0))",
            "f:img=img_sampler", NULL);
  expect_fs("unused sampler",
            "Texture2D a; SamplerState a_sampler; SamplerState spare;",
            "a.Sample(a_sampler, i.uv)", "f:a=a_sampler", NULL);
  expect_fs("unused texture next to an unnamed sampler",
            "Texture2D a; SamplerState s; Texture2D spare;",
            "a.Sample(s, i.uv)", "f:a=s", NULL);
  expect_fs("shared sampler", "Texture2D a; Texture2D b; SamplerState s;",
            "a.Sample(s, i.uv) + b.Sample(s, i.uv)", NULL, "can't be shared");
  expect_fs("Load-only texture next to an unnamed sampler",
            "Texture2D img; SamplerState s; Texture2D lut;",
            "img.Sample(s, i.uv) + lut.Load(int3(0, 0, 0))", NULL,
            "only read with Load");
  expect_fs("used sampler without texture",
            "Texture2D a; SamplerState a_sampler; SamplerState extra;",
            "a.Sample(a_sampler, i.uv) + a.Sample(extra, i.uv)", NULL,
            "'extra'");
  expect_fs("texture array", "Texture2D texs[2]; SamplerState s;",
            "texs[0].Sample(s, i.uv)", NULL, "texture arrays");

  // The vertex stage pairs on its own, also when it reuses a fragment-stage
  // global's name.
  const char *vs_tex =
      "Texture2D hm; SamplerState %s;\n"
      "struct VSOut { float2 uv : TEXCOORD0; float4 pos : SV_Position; };\n"
      "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
      "  float2 p = float2((vid << 1) & 2, vid & 2);\n"
      "  float h = hm.SampleLevel(%s, p, 0.0).r;\n"
      "  VSOut o; o.uv = p; o.pos = float4(p * 2.0 - 1.0, h, 1.0);\n"
      "  return o; }\n";
  char vs[1024];
  snprintf(vs, sizeof(vs), vs_tex, "hm_sampler", "hm_sampler");
  expect_graphics("vertex-stage sampler", vs,
                  "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n"
                  "  return float4(1, 1, 1, 1); }\n",
                  "v:hm=hm_sampler", NULL);
  snprintf(vs, sizeof(vs), vs_tex, "s", "s");
  expect_graphics("same sampler name in both stages", vs,
                  "Texture2D albedo; SamplerState s;\n"
                  "struct FSIn { float2 uv : TEXCOORD0; };\n"
                  "[shader(\"fragment\")] float4 fs_main(FSIn i) : SV_Target "
                  "{ return albedo.Sample(s, i.uv); }\n",
                  "v:hm=s f:albedo=s", NULL);

  ShaderBlob csb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  int ok = shader_compile_compute(
      "Texture2D src; SamplerState src_sampler;\n"
      "RWStructuredBuffer<float4> dst;\n"
      "[shader(\"compute\")][numthreads(1, 1, 1)]\n"
      "void cs_main(uint3 tid : SV_DispatchThreadID) {\n"
      "  dst[tid.x] = src.SampleLevel(src_sampler, float2(0.5, 0.5), 0.0); }\n",
      g_target, &csb, &refl, err, sizeof(err));
  if (ok) {
    check_pairs("compute-stage sampler", &refl, "c:src=src_sampler");
    shader_blob_free(&csb);
  }
  report("compute-stage sampler", ok, NULL, err);

  // What lub binds nothing to. Slang puts the first in a uniform block of its
  // own
  expect_fs("loose global", "float4 tint;", "tint", NULL, "descriptor layout");
  expect_fs("loose global behind a block",
            "cbuffer Params { float4 tint; }; float4 loose;", "tint * loose",
            NULL, "descriptor layout");
  expect_fs("unused loose global", "float4 tint;", "float4(1, 1, 1, 1)", NULL,
            NULL);
  expect_fs("textures in a struct",
            "struct Both { Texture2D t; SamplerState s; }; Both both;",
            "both.t.Sample(both.s, i.uv)", NULL, "descriptor layout");
  expect_fs("one texture in a struct",
            "struct One { Texture2D t; }; One one; Texture2D t;",
            "one.t.Load(int3(0, 0, 0))", NULL, "descriptor layout");
  expect_fs("textures in a block",
            "cbuffer Params { float4 tint; Texture2D t; SamplerState s; };",
            "tint * t.Sample(s, i.uv)", NULL, "descriptor layout");
  expect_fs("buffer in a block",
            "cbuffer Params { float4 tint; StructuredBuffer<float4> b; };",
            "tint * b[0]", NULL, "descriptor layout");
  expect_fs("parameter block",
            "struct Both { float4 tint; Texture2D t; SamplerState s; };\n"
            "ParameterBlock<Both> both;",
            "both.tint * both.t.Sample(both.s, i.uv)", NULL,
            "descriptor layout");
  expect_fs("parameter block of numbers",
            "struct Tint { float4 tint; }; ParameterBlock<Tint> block;",
            "block.tint", NULL, "descriptor layout");
  expect_fs("array of blocks",
            "struct Tint { float4 tint; }; ConstantBuffer<Tint> blocks[2];",
            "blocks[0].tint + blocks[1].tint", NULL, "arrays are not");

  // Textures and samplers of kinds that lub doesn't make
  static const struct {
    const char *decls, *read;
  } kinds[] = {
      {"TextureCube t; SamplerState s;", "t.Sample(s, float3(i.uv, 1))"},
      {"Texture2DArray t; SamplerState s;", "t.Sample(s, float3(i.uv, 0))"},
      {"Texture3D t; SamplerState s;", "t.Sample(s, float3(i.uv, 0))"},
      {"Texture1D t; SamplerState s;", "t.Sample(s, i.uv.x)"},
      {"Texture2DMS<float4> t;", "t.Load(int2(0, 0), 0)"},
      {"Texture2D<uint4> t;", "t.Load(int3(0, 0, 0))"},
      {"DepthTexture2D t; SamplerComparisonState s;",
       "t.SampleCmpLevelZero(s, i.uv, 0.5)"},
  };
  for (size_t i = 0; i < sizeof kinds / sizeof *kinds; i++) {
    expect_fs(kinds[i].decls, kinds[i].decls, kinds[i].read, NULL,
              "descriptor layout");
    char unused[128];
    snprintf(unused, sizeof unused, "unused %s", kinds[i].decls);
    expect_fs(unused, kinds[i].decls, "float4(1, 1, 1, 1)", NULL, NULL);
  }
  if (target != SHADER_TARGET_WGSL) { // Slang has none of these there
    expect_fs("Buffer", "Buffer<float4> t;", "t[0]", NULL, "descriptor layout");
    expect_fs("Texture2D that is compared",
              "Texture2D t; SamplerComparisonState s;",
              "t.SampleCmpLevelZero(s, i.uv, 0.5)", NULL, "descriptor layout");
    expect_fs("halves", "Texture2D<half4> t;", "t.Load(int3(0, 0, 0))", NULL,
              NULL);
  }
}

// Whether the WGSL declares the resource, which must then be where the
// reflection says that the webgpu backend binds it.
static int check_place(const char *label, const char *code, int group, int slot,
                       const char *name, const char *part) {
  char declared[128], want[64];
  snprintf(declared, sizeof(declared), " %s%s_0 : ", name, part);
  const char *line = strstr(code, declared);
  if (!line)
    return 0;
  while (line > code && line[-1] != '\n')
    line--;
  snprintf(want, sizeof(want), "@binding(%d) @group(%d) var", slot, group);
  CHECK(strncmp(line, want, strlen(want)) == 0, "%s: %.*s is not at %s", label,
        (int)strcspn(line, "\n"), line, want);
  return 1;
}

// Every resource that the WGSL declares is where the reflection says: uniform
// blocks in group 0, everything else in group 1. Storage textures are
// write-only, the only access WebGPU core allows.
static void check_wgsl(const char *label, const ShaderBlob *b,
                       const ShaderReflection *r, SglShaderStage stage) {
  const char *s = (const char *)b->spirv;
  CHECK(s && strstr(s, "fn ") != NULL, "%s: blob is not WGSL", label);
  if (!s)
    return;
  CHECK(strstr(s, "read_write>") == NULL, "%s: read_write storage texture",
        label);
  int declared = 0, placed = 0;
  for (const char *at = s; (at = strstr(at, "@binding(")); at++)
    declared++;
  for (int i = 0; i < r->ub_count; i++)
    if (r->ubs[i].stage == stage)
      placed += check_place(label, s, 0, r->ubs[i].slot, r->ubs[i].name, "");
  for (int i = 0; i < r->tex_count; i++) {
    const ShaderTexture *t = &r->texs[i];
    if (t->stage != stage)
      continue;
    // One without a sampler name is a Sampler2D, which WGSL has as two
    int split = t->smp_slot >= 0 && !t->smp_name[0];
    placed +=
        check_place(label, s, 1, t->img_slot, t->name, split ? "_texture" : "");
    if (t->smp_slot >= 0)
      placed +=
          check_place(label, s, 1, t->smp_slot, split ? t->name : t->smp_name,
                      split ? "_sampler" : "");
  }
  for (int i = 0; i < r->storage_buf_count; i++)
    if (r->storage_bufs[i].stage == stage)
      placed += check_place(label, s, 1, r->storage_bufs[i].slot,
                            r->storage_bufs[i].name, "");
  for (int i = 0; i < r->storage_tex_count; i++)
    if (r->storage_texs[i].stage == stage)
      placed += check_place(label, s, 1, r->storage_texs[i].slot,
                            r->storage_texs[i].name, "");
  CHECK(placed == declared, "%s: %d of %d resources are in the reflection",
        label, placed, declared);
}

static void expect_wgsl(const char *label, const char *vs, const char *fs) {
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  int ok = shader_compile(vs, fs, SHADER_TARGET_WGSL, &vsb, &fsb, &refl, err,
                          sizeof(err));
  if (ok) {
    check_wgsl(label, &vsb, &refl, SGL_STAGE_VERTEX);
    check_wgsl(label, &fsb, &refl, SGL_STAGE_FRAGMENT);
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
  }
  report(label, ok, NULL, err);
}

static void run_wgsl_places(void) {
  expect_wgsl("wgsl places", kQuadVs,
              "cbuffer Params { float4 tint; };\n"
              "LUB_TEXTURE2D(albedo);\n"
              "struct FSIn { float2 uv : TEXCOORD0; };\n"
              "[shader(\"fragment\")] float4 fs_main(FSIn i) : SV_Target {\n"
              "  return LUB_SAMPLE(albedo, i.uv) * tint; }\n");
  // Slang numbers each stage from 0, and leaves out what the code does not use
  expect_wgsl(
      "wgsl places of two stages",
      "struct VSOut { float2 uv : TEXCOORD0; float4 pos : SV_Position; };\n"
      "cbuffer Camera { float4x4 view; };\n"
      "StructuredBuffer<float4> verts; StructuredBuffer<float4> spare;\n"
      "LUB_TEXTURE2D(height);\n"
      "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
      "  float4 v = verts[vid]; VSOut o; o.uv = v.xy;\n"
      "  v.y += height.SampleLevel(height_smp, v.xy, 0).r;\n"
      "  o.pos = mul(view, v); return o; }\n",
      "cbuffer Params { float4 tint; };\n"
      "LUB_TEXTURE2D(unused); Sampler2D albedo; LUB_TEXTURE2D(detail);\n"
      "struct FSIn { float2 uv : TEXCOORD0; };\n"
      "[shader(\"fragment\")] float4 fs_main(FSIn i) : SV_Target {\n"
      "  return albedo.Sample(i.uv) * LUB_SAMPLE(detail, i.uv) * tint; }\n");

  ShaderBlob csb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  int ok =
      shader_compile_compute("RWTexture2D<float4> dst;\n"
                             "[shader(\"compute\")][numthreads(8, 8, 1)]\n"
                             "void cs_main(uint3 tid : SV_DispatchThreadID) {\n"
                             "  dst[tid.xy] = float4(1, 0, 0, 1); }\n",
                             SHADER_TARGET_WGSL, &csb, &refl, err, sizeof(err));
  if (ok) {
    check_wgsl("wgsl storage texture", &csb, &refl, SGL_STAGE_COMPUTE);
    CHECK(refl.storage_tex_count == 1, "wgsl storage texture: count %d",
          refl.storage_tex_count);
    shader_blob_free(&csb);
  }
  report("wgsl storage texture", ok, NULL, err);

  ok = shader_compile_compute(
      "[format(\"rgba16f\")] RWTexture2D<float4> dst;\n"
      "void put(RWTexture2D<float4> to, uint2 at) { to[at] = 1.0; }\n"
      "[shader(\"compute\")][numthreads(8, 8, 1)]\n"
      "void cs_main(uint3 tid : SV_DispatchThreadID) { put(dst, tid.xy); }\n",
      SHADER_TARGET_WGSL, &csb, &refl, err, sizeof(err));
  if (ok) {
    check_wgsl("wgsl storage texture parameter", &csb, &refl,
               SGL_STAGE_COMPUTE);
    shader_blob_free(&csb);
  }
  report("wgsl storage texture parameter", ok, NULL, err);

  ok =
      shader_compile_compute("[format(\"rgba8\")] RWTexture2D<float4> dst;\n"
                             "[shader(\"compute\")][numthreads(8, 8, 1)]\n"
                             "void cs_main(uint3 tid : SV_DispatchThreadID) {\n"
                             "  dst[tid.xy] = dst[tid.xy] * 0.5; }\n",
                             SHADER_TARGET_WGSL, &csb, &refl, err, sizeof(err));
  if (ok)
    shader_blob_free(&csb);
  report("wgsl storage texture read", ok, "can only write", err);
}

// Format operand of a SPIR-V storage image.
// If it differs from reflection, Vulkan writes are undefined.
static int spirv_storage_image_format(const ShaderBlob *b) {
  const uint32_t *w = (const uint32_t *)b->spirv;
  size_t n = b->bytes / 4;
  for (size_t i = 5; i < n && (w[i] >> 16) > 0; i += w[i] >> 16) {
    if ((w[i] & 0xffff) == 25 /* OpTypeImage */ && (w[i] >> 16) >= 9 &&
        w[i + 7] == 2 /* storage */)
      return (int)w[i + 8];
  }
  return -1;
}

static void expect_storage_format(ShaderTargetBackend target, const char *decl,
                                  const char *value, SglPixelFormat want,
                                  int want_spirv, const char *want_wgsl) {
  char cs[512];
  snprintf(cs, sizeof(cs),
           "%s dst;\n"
           "[shader(\"compute\")][numthreads(1, 1, 1)]\n"
           "void cs_main(uint3 tid : SV_DispatchThreadID) {\n"
           "  dst[tid.xy] = %s; }\n",
           decl, value);
  ShaderBlob csb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  int ok = shader_compile_compute(cs, target, &csb, &refl, err, sizeof(err));
  if (!ok) {
    report(decl, 0, NULL, err);
    return;
  }
  CHECK(refl.storage_tex_count == 1 &&
            refl.storage_texs[0].access_format == want,
        "%s: access_format %d != %d", decl, refl.storage_texs[0].access_format,
        want);
  if (target == SHADER_TARGET_SDLGPU) {
    int got = spirv_storage_image_format(&csb);
    CHECK(got == want_spirv, "%s: SPIR-V format %d != %d", decl, got,
          want_spirv);
  } else {
    CHECK(strstr((const char *)csb.spirv, want_wgsl) != NULL,
          "%s: WGSL has no %s", decl, want_wgsl);
  }
  shader_blob_free(&csb);
  report(decl, 1, NULL, err);
}

// The format of a storage texture is determined by [format] or the element
// type, and the shader declaration and reflection match. Formats not in lub's
// PixelFormat fail at compile time.
static void run_storage_format_target(ShaderTargetBackend target) {
  static const char kFloat4[] = "float4(1, 0, 0, 1)";
  expect_storage_format(target, "RWTexture2D<float4>", kFloat4, SGL_PF_RGBA32F,
                        1, "rgba32float, write>");
  expect_storage_format(target, "RWTexture2D<float>", "1.0", SGL_PF_R32F, 3,
                        "r32float, write>");
  expect_storage_format(target, "[format(\"rgba32f\")] RWTexture2D<float4>",
                        kFloat4, SGL_PF_RGBA32F, 1, "rgba32float, write>");
  expect_storage_format(target, "[format(\"rgba16f\")] RWTexture2D<float4>",
                        kFloat4, SGL_PF_RGBA16F, 2, "rgba16float, write>");
  expect_storage_format(target, "[format(\"rgba8\")] RWTexture2D<float4>",
                        kFloat4, SGL_PF_RGBA8, 4, "rgba8unorm, write>");

  ShaderBlob csb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  int ok =
      shader_compile_compute("RWTexture2D<float2> dst;\n"
                             "[shader(\"compute\")][numthreads(1, 1, 1)]\n"
                             "void cs_main(uint3 tid : SV_DispatchThreadID) {\n"
                             "  dst[tid.xy] = float2(1, 0); }\n",
                             target, &csb, &refl, err, sizeof(err));
  CHECK(!ok && strstr(err, "[format"),
        "float2 storage texture without [format]: ok=%d err=%s", ok, err);
  if (ok)
    shader_blob_free(&csb);
}

// Uniform blocks share the 2-slot table across vertex and fragment stages (and
// within compute). Exceeding SGL_MAX_UNIFORM_BLOCKS fails shader_compile /
// shader_compile_compute instead of silently dropping the 3rd block.
static void run_ub_limit_target(ShaderTargetBackend target) {
  const char *vs1 =
      "struct A { float4 v; };\n"
      "ConstantBuffer<A> a;\n"
      "struct VSOut { float4 pos : SV_Position; };\n"
      "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
      "  VSOut o; o.pos = a.v; return o; }\n";
  const char *fs1 = "struct B { float4 extra; };\n"
                    "ConstantBuffer<B> b;\n"
                    "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n"
                    "  return b.extra; }\n";
  const char *fs2 = "struct A { float4 v; };\n"
                    "struct B { float4 extra; };\n"
                    "ConstantBuffer<A> a;\n"
                    "ConstantBuffer<B> b;\n"
                    "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n"
                    "  return a.v + b.extra; }\n";
  const char *fs3 = "struct A { float4 v; };\n"
                    "struct B { float4 w; };\n"
                    "struct C { float4 extra; };\n"
                    "ConstantBuffer<A> a;\n"
                    "ConstantBuffer<B> b;\n"
                    "ConstantBuffer<C> c;\n"
                    "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n"
                    "  return a.v + b.w + c.extra; }\n";
  // Declares a 3rd block and never reads it.
  const char *fs3_unused =
      "struct A { float4 v; };\n"
      "struct B { float4 w; };\n"
      "struct C { float4 extra; };\n"
      "ConstantBuffer<A> a;\n"
      "ConstantBuffer<B> b;\n"
      "ConstantBuffer<C> c;\n"
      "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n"
      "  return a.v + b.w; }\n";
  const char *cs2 = "struct A { float4 v; };\n"
                    "struct B { float4 w; };\n"
                    "ConstantBuffer<A> a;\n"
                    "ConstantBuffer<B> b;\n"
                    "RWStructuredBuffer<float4> out_buf;\n"
                    "[shader(\"compute\")][numthreads(1, 1, 1)]\n"
                    "void cs_main(uint3 tid : SV_DispatchThreadID) {\n"
                    "  out_buf[tid.x] = a.v + b.w; }\n";
  const char *cs3 = "struct A { float4 v; };\n"
                    "struct B { float4 w; };\n"
                    "struct C { float4 extra; };\n"
                    "ConstantBuffer<A> a;\n"
                    "ConstantBuffer<B> b;\n"
                    "ConstantBuffer<C> c;\n"
                    "RWStructuredBuffer<float4> out_buf;\n"
                    "[shader(\"compute\")][numthreads(1, 1, 1)]\n"
                    "void cs_main(uint3 tid : SV_DispatchThreadID) {\n"
                    "  out_buf[tid.x] = a.v + b.w + c.extra; }\n";

  ShaderBlob vsb = {0}, fsb = {0}, csb = {0};
  ShaderReflection refl;
  char err[1024] = {0};

  int ok =
      shader_compile(vs1, fs1, target, &vsb, &fsb, &refl, err, sizeof(err));
  CHECK(ok && refl.ub_count == 2, "1+1 uniform blocks: ok=%d count=%d err=%s",
        ok, refl.ub_count, err);
  if (ok) {
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
  }

  err[0] = '\0';
  ok = shader_compile(vs1, fs2, target, &vsb, &fsb, &refl, err, sizeof(err));
  CHECK(!ok && strstr(err, "at most 2 uniform blocks") != NULL &&
            strstr(err, "'b'") != NULL,
        "1+2 uniform blocks: ok=%d err=%s", ok, err);
  if (ok) {
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
  }

  err[0] = '\0';
  ok =
      shader_compile(kQuadVs, fs3, target, &vsb, &fsb, &refl, err, sizeof(err));
  CHECK(!ok && strstr(err, "at most 2 uniform blocks") != NULL &&
            strstr(err, "'c'") != NULL,
        "0+3 uniform blocks: ok=%d err=%s", ok, err);
  if (ok) {
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
  }

  // The limit counts declarations, read or not, the same as textures.
  err[0] = '\0';
  ok = shader_compile(kQuadVs, fs3_unused, target, &vsb, &fsb, &refl, err,
                      sizeof(err));
  CHECK(!ok && strstr(err, "at most 2 uniform blocks") != NULL &&
            strstr(err, "'c'") != NULL,
        "0+3 uniform blocks, 3rd unused: ok=%d err=%s", ok, err);
  if (ok) {
    shader_blob_free(&vsb);
    shader_blob_free(&fsb);
  }

  err[0] = '\0';
  ok = shader_compile_compute(cs2, target, &csb, &refl, err, sizeof(err));
  CHECK(ok && refl.ub_count == 2, "2 compute uniform blocks: ok=%d err=%s", ok,
        err);
  if (ok)
    shader_blob_free(&csb);

  err[0] = '\0';
  ok = shader_compile_compute(cs3, target, &csb, &refl, err, sizeof(err));
  CHECK(!ok && strstr(err, "at most 2 uniform blocks") != NULL &&
            strstr(err, "'c'") != NULL,
        "3 compute uniform blocks: ok=%d err=%s", ok, err);
  if (ok)
    shader_blob_free(&csb);
}

// The rows of a matrix and the elements of an array each begin at a multiple of
// 16 bytes, whichever reflection tells of them, so there is no gap after 4
// values. In Metal there is none after 1 and 2 values either.
static void run_uniform_target(ShaderTargetBackend target) {
  const char *vs =
      "[shader(\"vertex\")] float4 vs_main(uint v : LUB_VERTEX_ID) "
      ": SV_Position { return float4(v, 0.0, 0.0, 1.0); }\n";
  const char *fs =
      "struct U { float a[4]; float2 b[3]; float3 c[2]; float4 d[2];\n"
      "  float e[2][3]; float2x2 f; float3x3 g; float4x3 h; float3x4 i;\n"
      "  column_major float4x3 j; column_major float3x4 k; float4x4 l;\n"
      "  float2x2 m[3]; float3x3 n[2]; float3 o; float p; };\n"
      "ConstantBuffer<U> u;\n"
      "[shader(\"fragment\")] float4 fs_main() : SV_Target {\n"
      "  return float4(u.o, u.p); }\n";
  static const struct {
    int count, run; // The values of all, and of one row or element
  } want[] = {{4, 1},  {6, 2},  {6, 3},  {8, 4},  {6, 1},  {4, 2},
              {9, 3},  {12, 3}, {12, 4}, {12, 4}, {12, 3}, {16, 4},
              {12, 2}, {18, 3}, {3, 3},  {1, 1}};
  enum { COUNT = sizeof(want) / sizeof(want[0]) };
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  bool ok = shader_compile(vs, fs, target, &vsb, &fsb, &refl, err, sizeof(err));
  CHECK(ok, "uniforms: compile failed: %s", err);
  if (!ok)
    return;
  const ShaderUniformBlock *u = &refl.ubs[0];
  CHECK(refl.ub_count == 1 && u->member_count == COUNT, "uniforms: %d of %d",
        u->member_count, COUNT);
  for (int i = 0; i < COUNT && i < u->member_count; ++i) {
    const ShaderUniformMember *m = &u->members[i];
    bool has_gaps = want[i].count > want[i].run && want[i].run < 4 &&
                    (target != SHADER_TARGET_METAL || want[i].run == 3);
    CHECK(m->comp_count == want[i].count &&
              m->run_floats == (has_gaps ? want[i].run : want[i].count),
          "uniform %s: %d values in runs of %d", m->name, m->comp_count,
          m->run_floats);
    CHECK(!has_gaps || m->stride_floats == 4,
          "uniform %s: a run every %d floats", m->name, m->stride_floats);
  }
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);
}

static bool same_shader(const ShaderBlob *a, const ShaderBlob *b,
                        const ShaderReflection *ra,
                        const ShaderReflection *rb) {
  for (int i = 0; i < 2; i++)
    if (a[i].bytes != b[i].bytes || memcmp(a[i].spirv, b[i].spirv, a[i].bytes))
      return false;
  return memcmp(ra, rb, sizeof *ra) == 0;
}

// Two shaders share the vertex stage. The slots of a fragment stage go behind
// those of the vertex stage, so the code of each depends on both. Each has to
// come out as it does when no other shader has its stages.
static void run_shared_stage(ShaderTargetBackend target) {
  static const char kVs[] =
      "struct VSOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };\n"
      "ConstantBuffer<float4> place;\n"
      "StructuredBuffer<float4> verts;\n"
      "LUB_TEXTURE2D(heights);\n"
      "[shader(\"vertex\")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {\n"
      "  VSOut o; o.uv = verts[vid].xy;\n"
      "  o.pos = place + LUB_SAMPLE_LOD(heights, o.uv); return o; }\n";
  static const char *const kFss[] = {
      "ConstantBuffer<float4> tint;\n"
      "[shader(\"fragment\")] float4 fs_main(float2 uv : TEXCOORD0)\n"
      "    : SV_Target { return tint; }\n",
      "LUB_TEXTURE2D(front);\n"
      "LUB_TEXTURE2D(back);\n"
      "[shader(\"fragment\")] float4 fs_main(float2 uv : TEXCOORD0)\n"
      "    : SV_Target { return LUB_SAMPLE(front, uv) +\n"
      "                         LUB_SAMPLE(back, uv); }\n",
  };
  // The first one again at the end: the second one left the stages as they were
  static const int kOrder[] = {0, 1, 0};
  for (int i = 0; i < 3; i++) {
    const char *fs = kFss[kOrder[i]];
    // Another text with the same meaning
    char own_vs[1024], own_fs[1024];
    snprintf(own_vs, sizeof own_vs, "%s// %d\n", kVs, i);
    snprintf(own_fs, sizeof own_fs, "%s// %d\n", fs, i);
    ShaderBlob shared[2] = {0}, own[2] = {0};
    ShaderReflection shared_refl, own_refl;
    char err[1024] = {0};
    bool ok = shader_compile(kVs, fs, target, &shared[0], &shared[1],
                             &shared_refl, err, sizeof err) &&
              shader_compile(own_vs, own_fs, target, &own[0], &own[1],
                             &own_refl, err, sizeof err);
    CHECK(ok, "shared stage, target %d: %s", target, err);
    CHECK(!ok || same_shader(shared, own, &shared_refl, &own_refl),
          "shared stage, target %d: shader %d differs from the one with "
          "stages of its own",
          target, i);
    for (int k = 0; k < 2; k++) {
      shader_blob_free(&shared[k]);
      shader_blob_free(&own[k]);
    }
  }
}

// Stages that tcs wrote. The module is only the head of one, which is enough
// for what lub does with it.
#define TCS_SPIRV "//spirv\n0723020300010300000000000000000100000000\n"

static void expect_tcs(const char *label, const char *vs, const char *fs,
                       ShaderTargetBackend target, const char *err_needle) {
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  bool ok = shader_compile(vs, fs, target, &vsb, &fsb, &refl, err, sizeof err);
  if (err_needle)
    CHECK(!ok && strstr(err, err_needle), "%s: error lacks '%s': %s", label,
          err_needle, err);
  else
    CHECK(ok, "%s: %s", label, err);
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);
}

// The places of all that a shader of tcs binds: "<name> <slot>" for a buffer,
// "<name> <image>/<sampler>" for a texture. Every buffer is one of ints.
static void expect_places(const char *label, const ShaderReflection *refl,
                          const char *want) {
  char places[512] = {0};
  size_t at = 0;
  for (int i = 0; i < refl->tex_count; i++)
    at += (size_t)snprintf(places + at, sizeof places - at, "%s %d/%d, ",
                           refl->texs[i].name, refl->texs[i].img_slot,
                           refl->texs[i].smp_slot);
  for (int i = 0; i < refl->storage_buf_count; i++)
    at += (size_t)snprintf(places + at, sizeof places - at, "%s %d, ",
                           refl->storage_bufs[i].name,
                           refl->storage_bufs[i].slot);
  CHECK(!strcmp(places, want), "%s: the places are %s", label, places);
  for (int i = 0; i < refl->storage_buf_count; i++)
    CHECK(refl->storage_bufs[i].elem_stride == 4, "%s: stride %d of %s", label,
          refl->storage_bufs[i].elem_stride, refl->storage_bufs[i].name);
}

// The blocks of slots that a shader of tcs binds: "<name> <slot> <floats>".
// Each is one field with the name of the block, which takes all of it.
static void expect_blocks(const char *label, const ShaderReflection *refl,
                          const char *want) {
  char blocks[256] = {0};
  size_t at = 0;
  for (int i = 0; i < refl->ub_count; i++) {
    const ShaderUniformBlock *u = &refl->ubs[i];
    at += (size_t)snprintf(blocks + at, sizeof blocks - at, "%s %d %d, ",
                           u->name, u->slot, u->size_floats);
    const ShaderUniformMember *m = &u->members[0];
    CHECK(u->member_count == 1 && !strcmp(m->name, u->name) &&
              m->offset_floats == 0 && m->comp_count == u->size_floats &&
              m->run_floats == u->size_floats &&
              m->stride_floats == u->size_floats,
          "%s: %s is not one field of %d floats", label, u->name,
          u->size_floats);
  }
  CHECK(!strcmp(blocks, want), "%s: the blocks are %s", label, blocks);
}

// The front of what tcs writes for Metal: textures, samplers and buffers are
// counted apart, and by each stage for itself. The block of the slots is the
// last of the buffers.
static void run_tcs_stages_metal(void) {
  static const char kVs[] = "//tcs 2 1 0 1\n" TCS_SPIRV "//msl\n"
                            "[[vertex]] Given vs_main(\n"
                            "  const device int* corner_words [[buffer(0)]],\n"
                            "  const device int* corner_list_0 [[buffer(1)]],\n"
                            "  const device int4* corner_slots [[buffer(2)]],\n"
                            "  uint corner [[vertex_id]]) {\n";
  static const char kPixels[] =
      "//tcs 1 1 2 0\n//msl\n"
      "[[fragment]] Given fs_main(\n"
      "  texture2d<float> pixel_texture_0_texture [[texture(0)]],\n"
      "  sampler pixel_texture_0_sampler [[sampler(0)]],\n"
      "  texture2d<float> pixel_texture_1_texture [[texture(1)]],\n"
      "  sampler pixel_texture_1_sampler [[sampler(1)]],\n"
      "  const device int* pixel_words [[buffer(0)]],\n"
      "  const device int4* pixel_slots [[buffer(1)]]) {\n" TCS_SPIRV;
  static const char kItems[] =
      "//tcs 0 1 0 1\n//msl\n"
      "[[kernel]] void cs_main(\n"
      "  const device int* item_words [[buffer(0)]],\n"
      "  const device int* item_list_0 [[buffer(1)]],\n"
      "  device int* items [[buffer(2)]]) {\n";
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  bool ok = shader_compile(kVs, kPixels, SHADER_TARGET_METAL, &vsb, &fsb, &refl,
                           err, sizeof err);
  CHECK(ok, "tcs stages in MSL: %s", err);
  if (ok) {
    expect_places("tcs stages in MSL", &refl,
                  "pixel_texture_0 0/0, pixel_texture_1 1/1, corner_words 0, "
                  "corner_list_0 1, pixel_words 0, ");
    expect_blocks("tcs stages in MSL", &refl,
                  "corner_slots 2 8, pixel_slots 1 4, ");
    CHECK(!strcmp((const char *)vsb.spirv,
                  "[[vertex]] Given vs_main(\n"
                  "  const device int* corner_words [[buffer(0)]],\n"
                  "  const device int* corner_list_0 [[buffer(1)]],\n"
                  "  const device int4* corner_slots [[buffer(2)]],\n"
                  "  uint corner [[vertex_id]]) {\n"),
          "tcs stages in MSL: the corners are\n%s", (const char *)vsb.spirv);
  }
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);
  ok = shader_compile_compute(kItems, SHADER_TARGET_METAL, &vsb, &refl, err,
                              sizeof err);
  CHECK(ok, "tcs compute stage in MSL: %s", err);
  if (ok)
    expect_places("tcs compute stage in MSL", &refl,
                  "item_words 0, item_list_0 1, items 2, ");
  shader_blob_free(&vsb);

  expect_tcs("a tcs stage in MSL with a stage of Slang", kVs, kFs,
             SHADER_TARGET_METAL, NULL);
  expect_tcs("a tcs stage in MSL that takes what its first line does not say",
             kVs,
             "//tcs 0 0 1 0\n//msl\n[[fragment]] void fs_main(\n"
             "  const device int* pixel_words [[buffer(0)]]) {\n",
             SHADER_TARGET_METAL, "pixel_words");
  expect_tcs("a tcs stage in MSL that takes a block its first line does not "
             "say",
             kVs,
             "//tcs 0 0 0 0\n//msl\n[[fragment]] void fs_main(\n"
             "  const device int4* pixel_slots [[buffer(0)]]) {\n",
             SHADER_TARGET_METAL, "pixel_slots");
  expect_tcs("too many lists in MSL", "//tcs 0 1 0 4\n//msl\nx\n", kPixels,
             SHADER_TARGET_METAL, "corner_list_3");
  expect_tcs("too many buffers in MSL in two stages",
             "//tcs 0 1 0 2\n//msl\nx\n", "//tcs 0 1 0 1\n//msl\nx\n",
             SHADER_TARGET_METAL, "pixel_list_0");
  expect_tcs("too many textures in MSL", kVs, "//tcs 0 0 9 0\n//msl\nx\n",
             SHADER_TARGET_METAL, "pixel_texture_8");
}

// What tcs writes for D3D12. Both stages of a draw see the same registers, so
// the pixels have theirs behind all that corners may take. Of the blocks it is
// the corners that have theirs behind.
#define HLSL_CORNERS                                                           \
  "struct Given { float4 at : SV_Position; };\n"                               \
  "Given vs_main(uint corner : SV_VertexID) {\n"                               \
  "  Given given;\n"                                                           \
  "  given.at = float4(corner, 0.0f, 0.0f, 1.0f);\n"                           \
  "  return given;\n"                                                          \
  "}\n"
#define HLSL_PIXELS "void fs_main() {\n}\n"

static void run_tcs_stages_d3d12(void) {
  static const char kVs[] =
      "//tcs 2 1 0 1\n" TCS_SPIRV "//hlsl\n"
      "StructuredBuffer<int> corner_words : register(t0);\n"
      "StructuredBuffer<int> corner_list_0 : register(t1);\n"
      "cbuffer corner_slots_block : register(b1) { int4 corner_slots[2]; };\n"
      "struct Given { float4 at : SV_Position; };\n"
      "Given vs_main(uint corner : SV_VertexID) {\n"
      "  Given given;\n"
      "  given.at = float4(asfloat(corner_words[corner_list_0[corner]]), "
      "asfloat(corner_slots[1].x), 0.0f, 1.0f);\n"
      "  return given;\n"
      "}\n";
  static const char kPixels[] =
      "//tcs 1 1 2 0\n//hlsl\n"
      "Texture2D<float4> pixel_texture_0_texture : register(t12);\n"
      "SamplerState pixel_texture_0_sampler : register(s8);\n"
      "Texture2D<float4> pixel_texture_1_texture : register(t13);\n"
      "SamplerState pixel_texture_1_sampler : register(s9);\n"
      "StructuredBuffer<int> pixel_words : register(t14);\n"
      "cbuffer pixel_slots_block : register(b0) { int4 pixel_slots[1]; };\n"
      "float4 fs_main() : SV_Target0 {\n"
      "  float2 at = float2(asfloat(pixel_words[0]), "
      "asfloat(pixel_slots[0].y));\n"
      "  return pixel_texture_0_texture.SampleLevel(pixel_texture_0_sampler, "
      "at, 0.0f) + pixel_texture_1_texture.SampleLevel("
      "pixel_texture_1_sampler, at, 0.0f);\n"
      "}\n" TCS_SPIRV;
  static const char kItems[] =
      "//tcs 0 1 0 1\n//hlsl\n"
      "StructuredBuffer<int> item_words : register(t0);\n"
      "StructuredBuffer<int> item_list_0 : register(t1);\n"
      "RWStructuredBuffer<int> items : register(u0);\n"
      "[numthreads(64, 1, 1)] void cs_main(uint3 item : SV_DispatchThreadID) "
      "{\n"
      "  items[item.x] = item_list_0[item.x] + item_words[0];\n"
      "}\n";
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  bool ok = shader_compile(kVs, kPixels, SHADER_TARGET_D3D12, &vsb, &fsb, &refl,
                           err, sizeof err);
  CHECK(ok, "tcs stages in HLSL: %s", err);
  if (ok) {
    expect_places("tcs stages in HLSL", &refl,
                  "pixel_texture_0 12/8, pixel_texture_1 13/9, corner_words 0, "
                  "corner_list_0 1, pixel_words 14, ");
    expect_blocks("tcs stages in HLSL", &refl,
                  "corner_slots 1 8, pixel_slots 0 4, ");
    CHECK(!memcmp(vsb.spirv, "DXBC", 4) && !memcmp(fsb.spirv, "DXBC", 4),
          "tcs stages in HLSL: the backend does not get DXIL");
  }
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);
  ok = shader_compile_compute(kItems, SHADER_TARGET_D3D12, &vsb, &refl, err,
                              sizeof err);
  CHECK(ok, "tcs compute stage in HLSL: %s", err);
  if (ok)
    expect_places("tcs compute stage in HLSL", &refl,
                  "item_words 0, item_list_0 1, items 0, ");
  shader_blob_free(&vsb);

  // The most that a draw binds, with all of it in one stage
  ok = shader_compile("//tcs 0 1 8 3\n//hlsl\n" HLSL_CORNERS,
                      "//tcs 0 0 0 0\n//hlsl\n" HLSL_PIXELS,
                      SHADER_TARGET_D3D12, &vsb, &fsb, &refl, err, sizeof err);
  CHECK(ok, "the most of the corners in HLSL: %s", err);
  for (int i = 0; ok && i < refl.tex_count; i++)
    CHECK(refl.texs[i].img_slot < 12 && refl.texs[i].smp_slot < 8,
          "the most of the corners in HLSL: %s is among the pixels' registers",
          refl.texs[i].name);
  for (int i = 0; ok && i < refl.storage_buf_count; i++)
    CHECK(refl.storage_bufs[i].slot < 12,
          "the most of the corners in HLSL: %s is among the pixels' registers",
          refl.storage_bufs[i].name);
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);

  expect_tcs("a tcs stage in HLSL at a register that lub does not bind", kVs,
             "//tcs 0 1 0 0\n//hlsl\n"
             "StructuredBuffer<int> pixel_words : register(t0);\n" HLSL_PIXELS,
             SHADER_TARGET_D3D12, "pixel_words");
  expect_tcs("a tcs stage in HLSL with its block at the register of the "
             "corners",
             kVs,
             "//tcs 1 0 0 0\n//hlsl\n"
             "cbuffer pixel_slots_block : register(b1) { int4 pixel_slots[1]; "
             "};\n" HLSL_PIXELS,
             SHADER_TARGET_D3D12, "pixel_slots_block");
  expect_tcs("too many lists in HLSL", "//tcs 0 1 0 4\n//hlsl\n" HLSL_CORNERS,
             kPixels, SHADER_TARGET_D3D12, "corner_list_3");
  expect_tcs("too many buffers in HLSL in two stages",
             "//tcs 0 1 0 2\n//hlsl\n" HLSL_CORNERS,
             "//tcs 0 1 0 1\n//hlsl\n" HLSL_PIXELS, SHADER_TARGET_D3D12,
             "pixel_list_0");
  expect_tcs("too many textures in HLSL", kVs,
             "//tcs 0 0 9 0\n//hlsl\n" HLSL_PIXELS, SHADER_TARGET_D3D12,
             "pixel_texture_8");
}

static void run_tcs_stages(void) {
  ShaderBlob vsb = {0}, fsb = {0};
  ShaderReflection refl;
  char err[1024] = {0};
  bool ok =
      shader_compile("//tcs 2 1 0 1\n" TCS_SPIRV, "//tcs 1 1 2 0\n" TCS_SPIRV,
                     SHADER_TARGET_SDLGPU, &vsb, &fsb, &refl, err, sizeof err);
  CHECK(ok, "tcs stages: %s", err);
  if (ok) {
    // Each stage counts its blocks for itself
    expect_blocks("tcs stages", &refl, "corner_slots 0 8, pixel_slots 0 4, ");
    CHECK(vsb.bytes == 20 && vsb.spirv[0] == 0x07230203u &&
              vsb.spirv[1] == 0x00010300u,
          "tcs stages: another module came out");
    CHECK(refl.storage_buf_count == 3 && refl.tex_count == 2 &&
              !refl.is_compute,
          "tcs stages: %d buffers and %d textures", refl.storage_buf_count,
          refl.tex_count);
    static const struct {
      const char *name;
      int slot, stride;
    } kBufs[] = {
        {"corner_words", 0, 4}, {"corner_list_0", 1, 4}, {"pixel_words", 0, 4}};
    for (int i = 0; i < 3; i++) {
      const ShaderStorageBuf *b = &refl.storage_bufs[i];
      CHECK(!strcmp(b->name, kBufs[i].name) && b->slot == kBufs[i].slot &&
                b->elem_stride == kBufs[i].stride && b->readonly,
            "tcs stages: buffer %d is %s in slot %d with stride %d", i, b->name,
            b->slot, b->elem_stride);
    }
    CHECK(!strcmp(refl.texs[1].name, "pixel_texture_1") &&
              refl.texs[1].img_slot == 1 && refl.texs[1].smp_slot == 1 &&
              refl.texs[1].stage == SGL_STAGE_FRAGMENT,
          "tcs stages: texture 1 is %s", refl.texs[1].name);
  }
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);

  ok = shader_compile_compute("//tcs 0 1 0 1\n" TCS_SPIRV, SHADER_TARGET_SDLGPU,
                              &vsb, &refl, err, sizeof err);
  CHECK(ok, "tcs compute stage: %s", err);
  if (ok)
    CHECK(refl.is_compute && refl.workgroup[0] == 64 &&
              refl.storage_buf_count == 3 &&
              !strcmp(refl.storage_bufs[2].name, "items") &&
              refl.storage_bufs[2].slot == 0 && !refl.storage_bufs[2].readonly,
          "tcs compute stage: the items are not what it writes");
  shader_blob_free(&vsb);

  // As tcs writes them: every number of a binding is taken by both stages
  static const char kVs[] =
      "//tcs 2 1 0 1\n" TCS_SPIRV "//wgsl\n"
      "@binding(0) @group(0) var<storage, read> corner_words : "
      "array<i32>;\n"
      "@binding(1) @group(0) var<storage, read> corner_list_0 : array<i32>;\n"
      "@binding(2) @group(0) var<uniform> corner_slots : "
      "array<vec4<i32>, 2>;\n"
      "@vertex\n";
  static const char kPixels[] =
      "//tcs 1 1 1 0\n//wgsl\n"
      "@binding(0) @group(0) var pixel_texture_0_texture : texture_2d<f32>;\n"
      "@binding(1) @group(0) var pixel_texture_0_sampler : sampler;\n"
      "@binding(2) @group(0) var<storage, read> pixel_words : "
      "array<i32>;\n"
      "@binding(3) @group(0) var<uniform> pixel_slots : "
      "array<vec4<i32>, 1>;\n"
      "@fragment\n" TCS_SPIRV;
  ok = shader_compile(kVs, kPixels, SHADER_TARGET_WGSL, &vsb, &fsb, &refl, err,
                      sizeof err);
  CHECK(ok, "tcs stages in WGSL: %s", err);
  if (ok) {
    CHECK(!strcmp((const char *)vsb.spirv,
                  "@binding(0) @group(1) var<storage, read> corner_words : "
                  "array<i32>;\n"
                  "@binding(1) @group(1) var<storage, read> corner_list_0 : "
                  "array<i32>;\n"
                  "@binding(0) @group(0) var<uniform> corner_slots : "
                  "array<vec4<i32>, 2>;\n"
                  "@vertex\n"),
          "tcs stages in WGSL: the corners are\n%s", (const char *)vsb.spirv);
    char want[512];
    snprintf(want, sizeof want,
             "@binding(%d) @group(1) var pixel_texture_0_texture : "
             "texture_2d<f32>;\n"
             "@binding(%d) @group(1) var pixel_texture_0_sampler : sampler;\n"
             "@binding(%d) @group(1) var<storage, read> pixel_words : "
             "array<i32>;\n"
             "@binding(1) @group(0) var<uniform> pixel_slots : "
             "array<vec4<i32>, 1>;\n"
             "@fragment",
             refl.texs[0].img_slot, refl.texs[0].smp_slot,
             refl.storage_bufs[2].slot);
    CHECK(!strcmp((const char *)fsb.spirv, want),
          "tcs stages in WGSL: the pixels are\n%s", (const char *)fsb.spirv);
    unsigned taken = 0;
    for (int i = 0; i < refl.storage_buf_count; i++)
      taken |= 1u << refl.storage_bufs[i].slot;
    taken |= 1u << refl.texs[0].img_slot | 1u << refl.texs[0].smp_slot;
    CHECK(refl.storage_buf_count == 3 && refl.tex_count == 1 && taken == 0x1f,
          "tcs stages in WGSL: two resources share a binding");
    // The blocks are a group of their own, in which the pixels come behind
    expect_blocks("tcs stages in WGSL", &refl,
                  "corner_slots 0 8, pixel_slots 1 4, ");
  }
  shader_blob_free(&vsb);
  shader_blob_free(&fsb);

  static const char kOther[] = "//tcs 0 0 0 0\n//other\nx\n//more\ny\n";
  static const char kThis[] = "//tcs 0 0 0 0\n//other\nx\n" TCS_SPIRV;
  expect_tcs("a tcs stage with another form in front", kThis, kThis,
             SHADER_TARGET_SDLGPU, NULL);
  expect_tcs("a tcs stage without the form", kOther, kOther,
             SHADER_TARGET_SDLGPU,
             "as other and more, and this backend needs spirv");
  expect_tcs("a tcs stage without WGSL", kThis, kThis, SHADER_TARGET_WGSL,
             "as other and spirv, and this backend needs wgsl");
  expect_tcs("a tcs stage that declares what its first line does not say", kVs,
             "//tcs 0 0 1 0\n//wgsl\n@binding(0) @group(0) "
             "var<storage, read> pixel_words : array<i32>;\n",
             SHADER_TARGET_WGSL, "pixel_words");
  expect_tcs("a tcs stage without MSL", kThis, kThis, SHADER_TARGET_METAL,
             "as other and spirv, and this backend needs msl");
  expect_tcs("a tcs stage without HLSL", kThis, kThis, SHADER_TARGET_D3D12,
             "as other and spirv, and this backend needs hlsl");
  expect_tcs("a tcs stage with a stage of Slang", kThis, kFs,
             SHADER_TARGET_SDLGPU, NULL);
  expect_tcs("too many lists", "//tcs 0 1 0 4\n" TCS_SPIRV, kThis,
             SHADER_TARGET_SDLGPU, "corner_list_3");
  expect_tcs("too many textures", kThis, "//tcs 0 0 9 0\n" TCS_SPIRV,
             SHADER_TARGET_SDLGPU, "pixel_texture_8");
  expect_tcs("the most numbers", "//tcs 128 0 0 0\n" TCS_SPIRV, kThis,
             SHADER_TARGET_SDLGPU, NULL);
  expect_tcs("too many numbers", kThis, "//tcs 129 0 0 0\n" TCS_SPIRV,
             SHADER_TARGET_SDLGPU,
             "the pixels of this draw read 516 numbers outside of lists, and "
             "at most 512 go with a draw");
}

int main(void) {
  run_uniform_target(SHADER_TARGET_SDLGPU);
  run_uniform_target(SHADER_TARGET_WGSL);
  run_uniform_target(SHADER_TARGET_METAL);
  run_target(SHADER_TARGET_SDLGPU);
  run_texture_target(SHADER_TARGET_SDLGPU);
  run_spirv_version();
  run_target(SHADER_TARGET_WGSL);
  run_texture_target(SHADER_TARGET_WGSL);
  run_wgsl_places();
  run_storage_format_target(SHADER_TARGET_SDLGPU);
  run_storage_format_target(SHADER_TARGET_WGSL);
  run_ub_limit_target(SHADER_TARGET_SDLGPU);
  run_ub_limit_target(SHADER_TARGET_WGSL);
  run_shared_stage(SHADER_TARGET_SDLGPU);
  run_shared_stage(SHADER_TARGET_WGSL);
  run_target(SHADER_TARGET_METAL);
  run_msl_packing();
  run_texture_target(SHADER_TARGET_METAL);
  run_ub_limit_target(SHADER_TARGET_METAL);
  run_shared_stage(SHADER_TARGET_METAL);
  run_tcs_stages();
  run_tcs_stages_metal();
  run_tcs_stages_d3d12();
#ifdef _WIN32
  run_uniform_target(SHADER_TARGET_D3D12);
#endif
  if (g_failures) {
    printf("%d failure(s)\n", g_failures);
    return 1;
  }
  return 0;
}
