struct Corner {
  float2 at;
  float2 pad;
  float4 color;
};
StructuredBuffer<Corner> corners;
struct Turn {
  float angle;
};
ConstantBuffer<Turn> turn;
struct Out {
  float4 color : COLOR;
  float4 at : SV_Position;
};
[shader("vertex")] Out vs_main(uint vid : LUB_VERTEX_ID) {
  Corner c = corners[vid];
  float s = sin(turn.angle), k = cos(turn.angle);
  Out o;
  o.at = float4(c.at.x * k - c.at.y * s, c.at.x * s + c.at.y * k, 0, 1);
  o.color = c.color;
  return o;
}[shader("fragment")] float4 fs_main(Out i)
    : SV_Target {
  return i.color;
}
