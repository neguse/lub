struct V {
  float3 pos;
  float pad0;
  float3 normal;
  float pad1;
  float3 color;
  float pad2;
  float2 mr;
  float2 pad3;
};
StructuredBuffer<V> verts;

struct Uniforms {
  float4x4 view;
};
ConstantBuffer<Uniforms> u;

struct Out {
  float3 at : TEXCOORD0;
  float3 normal : TEXCOORD1;
  float4 paint : TEXCOORD2;
  float4 position : SV_Position;
};

[shader("vertex")] Out vs_main(uint i : LUB_VERTEX_ID) {
  V v = verts[i];
  Out o;
  o.at = v.pos;
  o.normal = v.normal;
  o.paint = float4(v.color, 1.0);
  o.position = mul(u.view, float4(v.pos, 1.0));
  return o;
}
