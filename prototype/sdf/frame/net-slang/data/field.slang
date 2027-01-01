RWStructuredBuffer<float> field;

[shader("compute")][numthreads(4, 4, 4)] void
cs_main(uint3 id : SV_DispatchThreadID) {
  int3 p = int3(id) - 1;
  if (any(p > g.cells + 1))
    return;
  field[row(p)] = umibozu(place(p), g.time).distance;
}
