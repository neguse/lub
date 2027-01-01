StructuredBuffer<float> field;
RWStructuredBuffer<uint> squares;
RWStructuredBuffer<uint> count;

[shader("compute")][numthreads(4, 4, 4)] void
cs_main(uint3 id : SV_DispatchThreadID) {
  int3 p = int3(id);
  if (any(p >= g.cells))
    return;
  bool from = field[row(p)] < 0.0;
  for (int axis = 0; axis < 3; axis++) {
    bool to = field[row(p + int3(axis == 0, axis == 1, axis == 2))] < 0.0;
    if (from == to)
      continue;
    uint at;
    InterlockedAdd(count[0], 1, at);
    if (at < 32768)
      squares[at] =
          p.x | p.y << 9 | p.z << 18 | axis << 27 | (to ? 1u << 29 : 0u);
  }
}
