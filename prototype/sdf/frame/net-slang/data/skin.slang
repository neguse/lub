struct Skin {
  float3 at : TEXCOORD0;
};

[shader("fragment")] float4 fs_main(Skin i) : SV_Target {
  float3 normal = float3(0.0, 0.0, 0.0);
  for (int k = 0; k < 4; k++) {
    float3 corner = float3((((k + 3) >> 1) & 1) * 2 - 1, ((k >> 1) & 1) * 2 - 1,
                           (k & 1) * 2 - 1);
    normal += corner * umibozu(i.at + corner * 0.005, f.time).distance;
  }
  return shade(i.at, normalize(normal), umibozu(i.at, f.time).paint, 30.0);
}
