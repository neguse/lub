struct Lamp {
  float3 at;
  float pad;
  float4 light;
};
StructuredBuffer<Lamp> lamps;

struct Uniforms {
  float3 eye;
  float3 sun;
  float shine;
  float lamp_count;
};
ConstantBuffer<Uniforms> f;

struct In {
  float3 at : TEXCOORD0;
  float3 normal : TEXCOORD1;
  float4 paint : TEXCOORD2;
};

[shader("fragment")] float4 fs_main(In i) : SV_Target {
  float3 normal = normalize(i.normal);
  float3 eye = normalize(f.eye - i.at);
  float3 halfway = normalize(eye + f.sun);
  float3 light = max(dot(normal, f.sun), 0.0) * 0.8 + 0.2;
  for (int k = 0; k < int(f.lamp_count); k++) {
    Lamp lamp = lamps[k];
    float3 to = lamp.at - i.at;
    light += lamp.light.rgb *
             (max(dot(normal, normalize(to)), 0.0) * 6.0 / (1.0 + dot(to, to)));
  }
  float glint = pow(max(dot(normal, halfway), 0.0), f.shine) * 0.6;
  return float4(i.paint.rgb * light + glint, 1.0);
}
