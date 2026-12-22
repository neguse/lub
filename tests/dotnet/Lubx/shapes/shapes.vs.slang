// MeshLayout.PositionNormalColor of Lub.
struct Vertex {
  float3 pos;
  float pad0;
  float3 normal;
  float pad1;
  float3 color;
  float pad2;
  float2 metal_rough;
  float2 pad3;
};
StructuredBuffer<Vertex> verts;
struct Uniforms {
  float4x4 mvp;
};
ConstantBuffer<Uniforms> u;
struct VSOut {
  float3 normal : TEXCOORD0;
  float3 color : COLOR;
  float4 pos : SV_Position;
};

[shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
  VSOut o;
  o.pos = mul(u.mvp, float4(verts[vid].pos, 1.0f));
  o.normal = verts[vid].normal;
  o.color = verts[vid].color;
  return o;
}
