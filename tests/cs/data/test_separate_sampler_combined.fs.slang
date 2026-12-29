// The same image as test_separate_sampler.fs.slang, written with Sampler2D.
// Before it come a buffer and a texture that has no sampler, so that the
// textures and the samplers do not have the same numbers where the target
// counts the two apart.
StructuredBuffer<float4> tints;
Texture2D lut;
Sampler2D left;
Sampler2D right;

struct FSIn {
  float2 uv : TEXCOORD0;
};

[shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
  float4 l = left.SampleLevel(float2(1.25, 0.5), 0.0);
  float4 r = right.SampleLevel(float2(1.25, 0.5), 0.0);
  return (i.uv.x < 0.5 ? l : r) * lut.Load(int3(0, 0, 0)) * tints[0];
}
