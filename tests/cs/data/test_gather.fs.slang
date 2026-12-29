// The left half shows what is gathered from the color texture, the right half
// what is gathered from the depth texture.
LUB_TEXTURE2D(numbers);
LUB_TEXTURE2D(depths);

struct FSIn {
  float2 uv : TEXCOORD0;
};

[shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
  // The corner between the texels (1, 1), (2, 1), (1, 2) and (2, 2) of 4 x 4
  float4 color = LUB_GATHER(numbers, float2(0.5, 0.5));
  float4 depth = LUB_GATHER(depths, float2(0.5, 0.5));
  return i.uv.x < 0.5 ? color : depth;
}
