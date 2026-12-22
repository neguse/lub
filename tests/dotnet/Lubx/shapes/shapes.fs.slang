struct FSIn {
  float3 normal : TEXCOORD0;
  float4 color : COLOR;
};

[shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
  return float4(i.color.rgb * (0.6f + 0.4f * i.normal.y), i.color.a);
}
