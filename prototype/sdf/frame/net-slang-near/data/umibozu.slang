struct Far {
  float distance;
  float3 paint;
};

float unit(float x) { return max(0.0, min(1.0, x)); }

Far smooth_union(Far a, Far b, float k) {
  float h = unit(0.5 + 0.5 * (b.distance - a.distance) / k);
  Far o;
  o.distance = lerp(b.distance, a.distance, h) - k * h * (1.0 - h);
  o.paint = lerp(b.paint, a.paint, h);
  return o;
}

float round_cone(float3 p, float3 a, float3 b, float ra, float rb) {
  float3 along = b - a;
  float3 from = p - a;
  float l2 = dot(along, along);
  float rr = ra - rb;
  float a2 = l2 - rr * rr;
  float t = dot(from, along);
  float u = t - l2;
  float3 w = from * l2 - along * t;
  float x2 = dot(w, w);
  float t2 = t * t * l2;
  float u2 = u * u * l2;
  float k = sign(rr) * rr * rr * x2;
  if (sign(u) * a2 * u2 > k)
    return sqrt(x2 + u2) / l2 - rb;
  if (sign(t) * a2 * t2 < k)
    return sqrt(x2 + t2) / l2 - ra;
  return (sqrt(x2 * a2 / l2) + t * rr) / l2 - ra;
}

Far far(float distance, float3 paint) {
  Far o;
  o.distance = distance;
  o.paint = paint;
  return o;
}

Far umibozu(float3 p, float time) {
  const float3 skin = float3(36.0, 56.0, 74.0) / 255.0;
  const float3 eye = float3(245.0, 215.0, 110.0) / 255.0;
  float sway = sin(time * 0.8) * 0.35;
  float3 here = p - float3(1.0, sin(time * 0.7) * 0.2, 5.0);
  float3 stretched =
      here - clamp(here, float3(0.0, -1.2, 0.0), float3(0.0, 1.2, 0.0));
  Far body = far(length(stretched) - 1.3, skin);
  Far head = far(length(here - float3(sway, 2.9, 0.0)) - 1.0, skin);
  Far left = far(round_cone(here, float3(-1.0, 1.0, 0.0),
                            float3(-2.7, 1.3 + sway, -0.7), 0.45, 0.2),
                 skin);
  Far right = far(round_cone(here, float3(1.0, 1.0, 0.0),
                             float3(2.7, 1.3 - sway, -0.7), 0.45, 0.2),
                  skin);
  float3 face = here - float3(sway, 3.1, -0.85);
  Far eyes = far(length(float3(abs(face.x) - 0.36, face.y, face.z)) - 0.2, eye);
  Far all = smooth_union(smooth_union(smooth_union(body, head, 0.8), left, 0.5),
                         right, 0.5);
  return eyes.distance < all.distance ? eyes : all;
}
