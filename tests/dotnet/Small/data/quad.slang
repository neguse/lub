struct Corner {
  float2 at;
  float2 uv;
};
StructuredBuffer<Corner> corners;
struct Uniforms {
  float2 screen;
  float2 only_alpha;
  float4 tint;
};
ConstantBuffer<Uniforms> u;
LUB_TEXTURE2D(picture);
struct Out {
  float2 uv : TEXCOORD0;
  float4 at : SV_Position;
};
[shader("vertex")] Out vs_main(uint vid : LUB_VERTEX_ID) {
  Corner c = corners[vid];
  Out o;
  o.at = float4(c.at.x / u.screen.x * 2 - 1, 1 - c.at.y / u.screen.y * 2, 0, 1);
  o.uv = c.uv;
  return o;
}[shader("fragment")] float4 fs_main(Out i)
    : SV_Target {
  float4 p = LUB_SAMPLE(picture, i.uv);
  return u.only_alpha.x > 0 ? float4(u.tint.rgb, u.tint.a * p.r) : p * u.tint;
}
