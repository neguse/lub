struct Lamp {
  float3 at;
  float pad;
  float4 light;
};
StructuredBuffer<Lamp> lamps;

struct Uniforms {
  float4x4 view;
  float3 eye;
  float time;
  float3 sun;
  float lamp_count;
  float shine;
};
ConstantBuffer<Uniforms> f;

struct In {
  float3 at : TEXCOORD0;
  float3 normal : TEXCOORD1;
  float4 paint : TEXCOORD2;
};

float4 shade(float3 at, float3 normal, float3 paint, float shine) {
  float3 eye = normalize(f.eye - at);
  float3 halfway = normalize(eye + f.sun);
  float3 light = max(dot(normal, f.sun), 0.0) * 0.8 + 0.2;
  for (int k = 0; k < int(f.lamp_count); k++) {
    Lamp lamp = lamps[k];
    float3 to = lamp.at - at;
    light += lamp.light.rgb *
             (max(dot(normal, normalize(to)), 0.0) * 6.0 / (1.0 + dot(to, to)));
  }
  float glint = pow(max(dot(normal, halfway), 0.0), shine) * 0.6;
  return float4(paint * light + glint, 1.0);
}
