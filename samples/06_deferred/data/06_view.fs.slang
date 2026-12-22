// Shows one texture. The sample draws it twice, once for each texture that the
// first pass wrote.
LUB_TEXTURE2D(gbuf);
struct FSIn {
  float2 uv : TEXCOORD0;
};
[shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
  return LUB_SAMPLE(gbuf, i.uv);
}
