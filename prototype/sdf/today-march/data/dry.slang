[shader("fragment")] float4 fs_main(In i) : SV_Target {
  return shade(i.at, normalize(i.normal), i.paint.rgb, f.shine);
}
