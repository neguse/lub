struct Seen {
  float4 color : SV_Target;
  float depth : SV_Depth;
};

struct Back {
  float3 at : TEXCOORD0;
};

[shader("fragment")] Seen fs_main(Back i) {
  float3 to = i.at - f.eye;
  float end = length(to);
  float3 way = to / end;
  float3 a = (float3(-2.6, -1.6, 3.0) - f.eye) / way;
  float3 b = (float3(4.6, 4.6, 7.0) - f.eye) / way;
  float3 near = min(a, b);
  float t = max(max(near.x, 0.05), max(near.y, near.z));
  bool found = false;
  for (int step = 0; step < 96; step++) {
    if (t > end)
      break;
    float gap = umibozu(f.eye + way * t, f.time).distance;
    if (gap < t * 0.0004) {
      found = true;
      break;
    }
    t += gap;
  }
  if (!found)
    discard;
  float3 at = f.eye + way * t;
  float3 normal = float3(0.0, 0.0, 0.0);
  for (int k = 0; k < 4; k++) {
    float3 corner = float3((((k + 3) >> 1) & 1) * 2 - 1, ((k >> 1) & 1) * 2 - 1,
                           (k & 1) * 2 - 1);
    normal += corner * umibozu(at + corner * (t * 0.0005), f.time).distance;
  }
  float4 place = mul(f.view, float4(at, 1.0));
  Seen o;
  o.color = shade(at, normalize(normal), umibozu(at, f.time).paint, 30.0);
  o.depth = place.z / place.w;
  return o;
}
