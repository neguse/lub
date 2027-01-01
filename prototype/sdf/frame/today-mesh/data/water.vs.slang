float height(float2 p, float time) {
  float sum = 0.0;
  float size = 0.35;
  float wave = 0.55;
  for (int i = 0; i < 4; i++) {
    sum += size * sin(p.x * wave + time * 1.3 + float(i)) *
           cos(p.y * wave * 0.8 - time);
    size *= 0.5;
    wave *= 1.9;
  }
  return sum;
}

float3 sea_normal(float2 p, float time) {
  float here = height(p, time);
  return normalize(float3(here - height(p + float2(0.05, 0.0), time), 0.05,
                          here - height(p + float2(0.0, 0.05), time)));
}

static const float2 turns[6] = {float2(0, 0), float2(0, 1), float2(1, 0),
                                float2(0, 1), float2(1, 1), float2(1, 0)};

struct Uniforms {
  float4x4 view;
  float time;
};
ConstantBuffer<Uniforms> u;

struct Out {
  float3 at : TEXCOORD0;
  float3 normal : TEXCOORD1;
  float4 paint : TEXCOORD2;
  float4 position : SV_Position;
};

[shader("vertex")] Out vs_main(uint i : LUB_VERTEX_ID) {
  uint square = i / 6;
  float2 turn = turns[i % 6];
  float2 p = float2((float(square % 96) + turn.x) * 0.3 - 14.4,
                    (float(square / 96) + turn.y) * 0.3 - 6.0);
  Out o;
  o.at = float3(p.x, height(p, u.time), p.y);
  o.normal = sea_normal(p, u.time);
  o.paint = float4(0.05, 0.25, 0.33, 1.0);
  o.position = mul(u.view, float4(o.at, 1.0));
  return o;
}
