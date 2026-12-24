// Places a triangle that covers the whole screen, from members of a buffer
// element that no local variable holds.
struct Vertex {
  float3 pos;
  float pad;
  float3 nrm;
  float pad2;
};
StructuredBuffer<Vertex> verts;

struct VSOut {
  float2 uv : TEXCOORD0;
  float4 pos : SV_Position;
};

static const float3x3 kSame = {1, 0, 0, 0, 1, 0, 0, 0, 1};

[shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
  VSOut o;
  o.uv = verts[vid].pos.xy * 0.5 + 0.5;
  o.pos = float4(mul(kSame, verts[vid].pos), 1.0);
  return o;
}
