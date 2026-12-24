// The shadow of the things that stand where they are in the world. It uses only
// the position of the vertices.
struct U {
  float4x4 light_mvp;
};
ConstantBuffer<U> u;

// MeshLayout.PositionNormalColor of Lub.
struct V {
  float3 pos;
  float pad0;
  float3 normal;
  float pad1;
  float3 color;
  float pad2;
  float2 metal_rough;
  float2 pad3;
};
StructuredBuffer<V> verts;
struct VSOut {
  float depth : TEXCOORD0;
  float4 pos : SV_Position;
};

[shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
  V i = verts[vid];
  VSOut o;
  float4 p = mul(u.light_mvp, float4(i.pos, 1.0));
  o.pos = p;
  o.depth = p.z / p.w;
  return o;
}
