struct Grid {
  float3 low;
  float cell;
  int3 cells;
  float time;
  float4x4 view;
};
ConstantBuffer<Grid> g;

// One point more than the cells on every side
int row(int3 p) {
  return (p.x + 1) +
         (g.cells.x + 3) * ((p.y + 1) + (g.cells.y + 3) * (p.z + 1));
}
float3 place(int3 p) { return g.low + float3(p) * g.cell; }
