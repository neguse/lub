// R is 1 if expressions over members of a buffer element give the right
// values, G if the sign of a whole sum is turned.
struct Vertex {
  float3 pos;
  float pad;
  float3 nrm;
  float pad2;
};
StructuredBuffer<Vertex> verts;

struct FSIn {
  float2 uv : TEXCOORD0;
};

static const float3x3 kTurn = {0, 1, 0, 0, 0, 1, 1, 0, 0};

bool near(float3 a, float3 b) { return all(abs(a - b) < 0.001); }

[shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
  // uv is inside of (0, 1), and the compiler doesn't know the values
  int first = int(i.uv.x);
  bool members =
      near(mul(kTurn, verts[first].nrm), float3(0.5, 1.0, 0.25)) &&
      near(verts[first].nrm + verts[first + 1].nrm.zyx * 2.0,
           float3(0.75, 2.5, 2.0)) &&
      abs(dot(verts[first].nrm, verts[first + 2].nrm) - 0.875) < 0.001 &&
      near(lerp(verts[first].pos, verts[first + 1].pos, 0.5),
           float3(1.0, -1.0, 0.0));
  // Each sum stands in one place only: a sum that two places use gets a
  // variable of its own, and the sign is then before a name
  float3 a = verts[first].nrm;
  float3 b = float3(i.uv.x < 1.0 ? 2.0 : 0.0, 1.0, 4.0);
  bool signs = near(-(a + b), float3(-2.25, -1.5, -5.0)) &&
               near(exp(-(a.zxy + b)), exp(float3(-3.0, -1.25, -4.5))) &&
               near(b - -(a - b.zxy), float3(-1.75, -0.5, 4.0)) &&
               near(2.0 * -(a.yzx * b), float3(-2.0, -2.0, -2.0));
  return float4(members ? 1.0 : 0.0, signs ? 1.0 : 0.0, 0.0, 1.0);
}
