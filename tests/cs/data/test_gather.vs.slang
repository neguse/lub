// A triangle that covers the whole target. z goes with the place in the
// texture: 0.1 more for each texel to the right, 0.2 more for each one down.
struct VSOut {
  float2 uv : TEXCOORD0;
  float4 pos : SV_Position;
};

[shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
  float2 p = float2((vid << 1) & 2, vid & 2);
  VSOut o;
  o.uv = float2(p.x, 1.0 - p.y);
  o.pos = float4(p * 2.0 - 1.0, dot(o.uv, float2(0.4, 0.8)) - 0.15, 1.0);
  return o;
}
