static const float2 turns[6] = {float2(0, 0), float2(0, 1), float2(1, 0),
                                float2(0, 1), float2(1, 1), float2(1, 0)};
static const float3 sides[6] = {float3(1, 0, 0), float3(-1, 0, 0),
                                float3(0, 1, 0), float3(0, -1, 0),
                                float3(0, 0, 1), float3(0, 0, -1)};

struct Uniforms {
  float4x4 view;
};
ConstantBuffer<Uniforms> u;

struct Out {
  float3 at : TEXCOORD0;
  float4 position : SV_Position;
};

[shader("vertex")] Out vs_main(uint i : LUB_VERTEX_ID) {
  float3 side = sides[i / 6];
  float2 turn = turns[i % 6] * 2.0 - 1.0;
  float3 across = side.yzx;
  float3 box = side + across * turn.x + cross(side, across) * turn.y;
  Out o;
  o.at =
      lerp(float3(-2.6, -1.6, 3.0), float3(4.6, 4.6, 7.0), (box + 1.0) * 0.5);
  o.position = mul(u.view, float4(o.at, 1.0));
  return o;
}
