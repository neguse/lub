RWStructuredBuffer<uint> count;
[shader("compute")][numthreads(1, 1, 1)] void cs_main() { count[0] = 0; }
