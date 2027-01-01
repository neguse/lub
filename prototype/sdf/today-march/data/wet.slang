float reaches(float3 at, float3 to_light, float near, float end,
              float softness) {
  float light = 1.0;
  float t = near;
  for (int i = 0; i < 24; i++) {
    if (t > end)
      return light;
    float gap = umibozu(at + to_light * t, f.time).distance;
    if (gap < 0.001)
      return 0.0;
    light = min(light, gap / (t * softness));
    t += max(gap, 0.02);
  }
  return light;
}

[shader("fragment")] float4 fs_main(In i) : SV_Target {
  float foam = max(0.0, 1.0 - umibozu(i.at, f.time).distance * 2.5) * 0.8;
  float light = 0.45 + 0.55 * reaches(i.at, f.sun, 0.05, 8.0, 0.12);
  return shade(i.at, normalize(i.normal), (i.paint.rgb + foam) * light,
               f.shine);
}
