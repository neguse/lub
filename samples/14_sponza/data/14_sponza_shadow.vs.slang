struct ShadowUniforms {
  float4x4 light_mvp;
  float4x4 model;
  float4 base_color_factor;
  float4 material; // x metallic, y roughness, z alpha cutoff, w alpha mode
};
ConstantBuffer<ShadowUniforms> u;

// The layout of MeshLayout.PositionNormalUvTangent.
struct V {
  float3 pos;
  float pad0;
  float3 normal;
  float pad1;
  float2 uv;
  float2 pad2;
  float4 tangent;
};
StructuredBuffer<V> verts;

struct VSOut {
  float depth : TEXCOORD0;
  float2 uv : TEXCOORD1;
  float4 base_color_factor : TEXCOORD2;
  float4 material : TEXCOORD3;
  float4 pos : SV_Position;
};

[shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
  V i = verts[vid];
  VSOut o;
  float4 p = mul(u.light_mvp, mul(u.model, float4(i.pos, 1.0)));
  o.pos = p;
  o.depth = p.z / p.w;
  o.uv = i.uv;
  o.base_color_factor = u.base_color_factor;
  o.material = u.material;
  return o;
}
