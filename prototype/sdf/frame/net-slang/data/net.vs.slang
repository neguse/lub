StructuredBuffer<float> field;
StructuredBuffer<uint> squares;
StructuredBuffer<uint> count;

struct Out {
  float3 at : TEXCOORD0;
  float4 position : SV_Position;
};

float3 middle(int3 cell) {
  float d[8];
  for (int i = 0; i < 8; i++)
    d[i] = field[row(cell + int3(i & 1, i >> 1 & 1, i >> 2))];
  float3 sum = float3(0.0);
  float n = 0.0;
  for (int a = 0; a < 8; a++)
    for (int bit = 1; bit < 8; bit <<= 1) {
      if ((a & bit) != 0)
        continue;
      int b = a | bit;
      if ((d[a] < 0.0) == (d[b] < 0.0))
        continue;
      float t = d[a] / (d[a] - d[b]);
      sum += lerp(float3(a & 1, a >> 1 & 1, a >> 2),
                  float3(b & 1, b >> 1 & 1, b >> 2), t);
      n += 1.0;
    }
  return place(cell) + sum / max(n, 1.0) * g.cell;
}

static const int corners[6] = {0, 1, 2, 0, 2, 3};

[shader("vertex")] Out vs_main(uint i : LUB_VERTEX_ID) {
  Out o;
  o.at = float3(0.0);
  o.position = float4(0.0, 0.0, 2.0, 1.0);
  if (i / 6 >= count[0])
    return o;
  uint square = squares[i / 6];
  int3 p = int3(square & 511, square >> 9 & 511, square >> 18 & 511);
  int axis = square >> 27 & 3;
  int corner = corners[i % 6];
  if ((square >> 29 & 1) != 0)
    corner = (4 - corner) % 4;
  int a = corner == 1 || corner == 2 ? -1 : 0;
  int b = corner >= 2 ? -1 : 0;
  o.at = middle(axis == 0   ? p + int3(0, a, b)
                : axis == 1 ? p + int3(b, 0, a)
                            : p + int3(a, b, 0));
  o.position = mul(g.view, float4(o.at, 1.0));
  return o;
}
