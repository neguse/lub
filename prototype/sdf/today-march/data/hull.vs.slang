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

struct Boat {
  float2 at;
  float heading;
  float height;
  float4 paint;
};
StructuredBuffer<Boat> boats;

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

static const float3 sides[6] = {float3(1, 0, 0), float3(-1, 0, 0),
                                float3(0, 1, 0), float3(0, -1, 0),
                                float3(0, 0, 1), float3(0, 0, -1)};

[shader("vertex")] Out vs_main(uint i : LUB_VERTEX_ID,
                               uint one : LUB_INSTANCE_ID) {
  Boat boat = boats[one];
  float3 side = sides[i / 6];
  float2 turn = turns[i % 6] * 2.0 - 1.0;
  float3 across = side.yzx;
  float3 box = side + across * turn.x + cross(side, across) * turn.y;
  float3 scaled = box * float3(0.9, 0.35, box.y > 0.0 ? 0.45 : 0.3);

  float3 up = sea_normal(boat.at, u.time);
  float3 ahead = float3(cos(boat.heading), 0.0, sin(boat.heading));
  float3 right = normalize(cross(up, ahead));
  float3 front = cross(right, up);

  Out o;
  o.at = float3(boat.at.x, boat.height + 0.15, boat.at.y) + front * scaled.x +
         up * scaled.y + right * scaled.z;
  o.normal = front * side.x + up * side.y + right * side.z;
  o.paint = boat.paint;
  o.position = mul(u.view, float4(o.at, 1.0));
  return o;
}
