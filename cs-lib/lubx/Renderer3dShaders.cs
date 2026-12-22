namespace Lubx;

/// `Renderer3d` の shader。
/// 頂点は `Mesh3d` の buffer を番号で読む。V の並びは `MeshLayout` にある。
static class Renderer3dShaders
{
    const string staticUniforms = """
        struct Uniforms {
          float4x4 mvp;
          float4x4 model;
          float4x4 light_mvp;
          float4 tint;
        };
        ConstantBuffer<Uniforms> u;
        """;

    const string skinnedUniforms = """
        struct Uniforms {
          float4x4 mvp;
          float4x4 model;
          float4x4 light_mvp;
          float4 tint;
          float4x4 bones[16];
        };
        ConstantBuffer<Uniforms> u;
        """;

    const string shadowStaticUniforms = """
        struct U {
          float4x4 light_mvp;
          float4x4 model;
        };
        ConstantBuffer<U> u;
        """;

    const string shadowSkinnedUniforms = """
        struct U {
          float4x4 light_mvp;
          float4x4 model;
          float4x4 bones[16];
        };
        ConstantBuffer<U> u;
        """;

    // MeshLayout.PositionNormalColor
    const string staticVertex = """
        struct V {
          float3 pos;
          float pad0;
          float3 normal;
          float pad1;
          float3 color;
          float pad2;
          float2 mr; // metallic, roughness
          float2 pad3;
        };
        StructuredBuffer<V> verts;
        """;

    // MeshLayout.PositionNormalColorSkin
    const string skinnedVertex = """
        struct V {
          float3 pos;
          float pad0;
          float3 normal;
          float pad1;
          float3 color;
          float pad2;
          float2 mr; // metallic, roughness
          float2 pad3;
          float4 skin; // j0, w0, j1, w1
        };
        StructuredBuffer<V> verts;
        """;

    const string litOutput = """
        struct VSOut {
          float3 wn : TEXCOORD0;
          float3 wp : TEXCOORD1;
          float4 lpos : TEXCOORD2;
          float2 mr : TEXCOORD3;
          float4 albedo : COLOR0;
          float4 pos : SV_Position;
        };
        """;

    const string litStaticMain = """
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          V i = verts[vid];
          VSOut o;
          float4 wp4 = mul(u.model, float4(i.pos, 1.0f));
          o.pos = mul(u.mvp, float4(i.pos, 1.0f));
          o.wn = mul(u.model, float4(i.normal, 0.0f)).xyz;
          o.wp = wp4.xyz;
          o.lpos = mul(u.light_mvp, wp4);
          // The colors are sRGB, and light is added up in linear values.
          float3 srgb = i.color * u.tint.rgb;
          o.albedo = float4(pow(srgb, float3(2.2f, 2.2f, 2.2f)), u.tint.a);
          o.mr = i.mr;
          return o;
        }
        """;

    const string litSkinnedMain = """
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          V i = verts[vid];
          VSOut o;
          int j0 = int(i.skin.x);
          int j1 = int(i.skin.z);
          float4 p4 = float4(i.pos, 1.0f);
          float3 sp =
              (mul(u.bones[j0], p4) * i.skin.y + mul(u.bones[j1], p4) * i.skin.w).xyz;
          float3 sn = mul((float3x3)u.bones[j0], i.normal) * i.skin.y +
                      mul((float3x3)u.bones[j1], i.normal) * i.skin.w;
          float4 wp4 = mul(u.model, float4(sp, 1.0f));
          o.pos = mul(u.mvp, float4(sp, 1.0f));
          o.wn = mul(u.model, float4(sn, 0.0f)).xyz;
          o.wp = wp4.xyz;
          o.lpos = mul(u.light_mvp, wp4);
          float3 srgb = i.color * u.tint.rgb;
          o.albedo = float4(pow(srgb, float3(2.2f, 2.2f, 2.2f)), u.tint.a);
          o.mr = i.mr;
          return o;
        }
        """;

    const string shadowStaticMain = """
        struct VSOut {
          float4 pos : SV_Position;
        };

        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          V i = verts[vid];
          VSOut o;
          o.pos = mul(u.light_mvp, mul(u.model, float4(i.pos, 1.0f)));
          return o;
        }
        """;

    const string shadowSkinnedMain = """
        struct VSOut {
          float4 pos : SV_Position;
        };

        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          V i = verts[vid];
          VSOut o;
          int j0 = int(i.skin.x);
          int j1 = int(i.skin.z);
          float4 p4 = float4(i.pos, 1.0f);
          float3 sp =
              (mul(u.bones[j0], p4) * i.skin.y + mul(u.bones[j1], p4) * i.skin.w).xyz;
          o.pos = mul(u.light_mvp, mul(u.model, float4(sp, 1.0f)));
          return o;
        }
        """;

    public const string LitStaticVs = $"{staticUniforms}\n{staticVertex}\n{litOutput}\n{litStaticMain}";
    public const string LitSkinnedVs = $"{skinnedUniforms}\n{skinnedVertex}\n{litOutput}\n{litSkinnedMain}";
    public const string ShadowStaticVs = $"{shadowStaticUniforms}\n{staticVertex}\n{shadowStaticMain}";
    public const string ShadowSkinnedVs = $"{shadowSkinnedUniforms}\n{skinnedVertex}\n{shadowSkinnedMain}";

    // One directional light with a shadow, and light from the sky and the ground. The result is not cut off at 1.
    public const string LitFs = """
        LUB_TEXTURE2D(shadow_map);
        struct FsU {
          float4 light_dir; // world, toward light (normalized)
          float4 light_col; // rgb * intensity
          float4 sky_col;   // hemispheric ambient (top), w = ambient intensity
          float4 ground_col; // hemispheric ambient (bottom)
          float4 cam_pos;   // world camera (for specular)
          float4 shadow_p;  // x = 1/texsize, y = bias, z = enabled
        };
        ConstantBuffer<FsU> f;
        struct FSIn {
          float3 wn : TEXCOORD0;
          float3 wp : TEXCOORD1;
          float4 lpos : TEXCOORD2;
          float2 mr : TEXCOORD3;
          float4 albedo : COLOR0;
        };

        // Called before any per-pixel divergent branch so that derivatives match those of neighboring pixels.
        float2 shadow_depth_gradient(float4 lpos) {
          float3 p = lpos.xyz / lpos.w;
          p.xy = p.xy * float2(0.5f, -0.5f) + 0.5f;
          float3 dx = ddx(p), dy = ddy(p);
          float det = dx.x * dy.y - dx.y * dy.x;
          if (abs(det) < 1e-15f)
            return float2(0.0f, 0.0f);
          return float2(dx.z * dy.y - dy.z * dx.y,
                        dx.x * dy.z - dy.x * dx.z) / det;
        }

        float shadow_factor(float4 lpos, float2 dz) {
          if (f.shadow_p.z < 0.5f)
            return 1.0f;
          float3 ndc = lpos.xyz / lpos.w;
          float2 uv = ndc.xy * 0.5f + 0.5f;
          uv.y = 1.0f - uv.y; // shadow map stored y-down vs the lookup uv
          if (uv.x < 0.0f || uv.x > 1.0f || uv.y < 0.0f || uv.y > 1.0f || ndc.z < 0.0f ||
              ndc.z > 1.0f)
            return 1.0f;
          float texel = f.shadow_p.x;
          // Align the center of the texel being read with the position of the receiving surface's depth.
          float2 coord = uv / texel - 0.5f;
          float2 base = floor(coord), fracUv = frac(coord);
          float lit = 0.0f;
          // Interpolate the 3x3 PCF according to the position.
          // The 4x4 weights sum to 9.
          for (int y = -1; y <= 2; ++y)
            for (int x = -1; x <= 2; ++x) {
              float2 sampleUv = (base + float2(float(x), float(y)) + 0.5f) * texel;
              sampleUv = clamp(sampleUv, texel * 0.5f, 1.0f - texel * 0.5f);
              float closest = LUB_SAMPLE_LOD(shadow_map, sampleUv).r;
              float receiver = ndc.z + dot(dz, sampleUv - uv);
              float wx = x == -1 ? 1.0f - fracUv.x : (x == 2 ? fracUv.x : 1.0f);
              float wy = y == -1 ? 1.0f - fracUv.y : (y == 2 ? fracUv.y : 1.0f);
              lit += receiver - f.shadow_p.y <= closest ? wx * wy : 0.0f;
            }
          return lit / 9.0f;
        }

        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float3 n = normalize(i.wn);
          float3 l = f.light_dir.xyz;
          float metal = i.mr.x;
          float rough = i.mr.y;
          float ndl = dot(n, l);
          // Both diffuse and specular apply only on the lit side; the back side is lit by the ambient light.
          float2 shadowGradient = shadow_depth_gradient(i.lpos);
          float sh = ndl > 0.0f ? shadow_factor(i.lpos, shadowGradient) : 0.0f;
          float up = n.y * 0.5f + 0.5f;
          float3 hemi = lerp(f.ground_col.rgb, f.sky_col.rgb, up) * f.sky_col.w;
          float3 v = normalize(f.cam_pos.xyz - i.wp);
          float3 hv = normalize(l + v);

          // Dielectric: Lambert + hemispheric ambient + specular narrowed by roughness
          float diff = saturate(ndl);
          float3 direct = f.light_col.rgb * diff * sh;
          float spec =
              pow(max(dot(n, hv), 0.0f), 32.0f) * (1.0f - rough) * 0.5f * sh;
          float3 dielectric = i.albedo.rgb * (direct + hemi) + f.light_col.rgb * spec;

          // Metal: top-bottom gradient environment + strong specular
          float3 env = lerp(f.ground_col.rgb * 0.8f, f.sky_col.rgb * 1.6f, up);
          float3 metallic = env * lerp(i.albedo.rgb, float3(1.0f, 1.0f, 1.0f), 0.5f);
          metallic +=
              f.light_col.rgb * pow(max(dot(n, hv), 0.0f), 64.0f) * (1.0f - rough) * 1.2f * sh;

          return float4(lerp(dielectric, metallic, metal), i.albedo.a);
        }
        """;

    // The shadow map is only depth.
    public const string ShadowFs = """
        [shader("fragment")] void fs_main() {
        }
        """;

    // A pass over the whole of its target.
    public const string QuadVs = """
        struct Q {
          float2 pos;
          float2 uv;
        };
        StructuredBuffer<Q> verts;
        struct VSOut {
          float2 uv : TEXCOORD0;
          float4 pos : SV_Position;
        };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          Q i = verts[vid];
          VSOut o;
          o.pos = float4(i.pos, 0.0f, 1.0f);
          o.uv = i.uv;
          return o;
        }
        """;

    // The last pass, into a part of the screen. dst is left, bottom, right and top of it in clip space.
    public const string PresentVs = """
        struct Q {
          float2 pos;
          float2 uv;
        };
        StructuredBuffer<Q> verts;
        struct PresentU {
          float4 dst;
        };
        ConstantBuffer<PresentU> pr;
        struct VSOut {
          float2 uv : TEXCOORD0;
          float4 pos : SV_Position;
        };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          Q i = verts[vid];
          VSOut o;
          o.pos = float4(lerp(pr.dst.xy, pr.dst.zw, i.pos * 0.5f + 0.5f), 0.0f, 1.0f);
          o.uv = i.uv;
          return o;
        }
        """;

    // How much the things close by hide the light from around. The position and the normal come from the depth.
    public const string SsaoFs = """
        LUB_TEXTURE2D(depth_tex);
        struct FsU {
          float4 pp;    // m0, m5, A (m10), B (m11)
          float4 ao_p;  // x = radius (view), y = strength, z = 1/w, w = 1/h
        };
        ConstantBuffer<FsU> f;
        struct FSIn {
          float2 uv : TEXCOORD0;
        };

        float3 view_pos(float2 uv) {
          float d = LUB_SAMPLE_LOD(depth_tex, uv).r;
          // Inverse of the LH projection (m10 = A, m11 = B < 0): z = B / (d - A).
          // d - A is always negative.
          float vz = f.pp.w / min(d - f.pp.z, -1e-6f);
          float x = (uv.x * 2.0f - 1.0f) * vz / f.pp.x;
          float y = (1.0f - uv.y * 2.0f) * vz / f.pp.y;
          return float3(x, y, vz);
        }

        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float3 p = view_pos(i.uv);
          // view_pos is x right, y up, z into the screen.
          // The cross product with the screen's downward derivative makes it face the camera, and occluders in front of the surface are counted.
          float3 n = normalize(cross(ddx(p), ddy(p)));
          // 12-point spiral offsets (screen space) scaled by the view radius
          float rpx = f.ao_p.x / p.z * f.pp.y * 0.5f; // radius to uv scale
          float occ = 0.0f;
          float ang = 2.399963f; // golden angle
          for (int k = 0; k < 12; ++k) {
            float fk = (float(k) + 0.5f) / 12.0f;
            float r = sqrt(fk) * rpx;
            float a = float(k) * ang;
            float2 duv = float2(cos(a) * r, sin(a) * r);
            float3 q = view_pos(i.uv + duv);
            float3 dq = q - p;
            float dist = length(dq);
            float ndotd = dot(n, dq / max(dist, 1e-6f));
            // Count as occlusion only surfaces that protrude in front within the radius
            float range = saturate(1.0f - dist / f.ao_p.x);
            occ += saturate(ndotd - 0.02f) * range;
          }
          float ao = 1.0f - saturate(occ / 12.0f * 2.2f) * f.ao_p.y;
          return float4(ao, ao, ao, 1.0f);
        }
        """;

    // What is brighter than the threshold, with a soft beginning.
    public const string BrightFs = """
        LUB_TEXTURE2D(scene);
        struct FsU {
          float4 bl; // x = threshold, y = knee
        };
        ConstantBuffer<FsU> f;
        struct FSIn {
          float2 uv : TEXCOORD0;
        };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float3 c = LUB_SAMPLE_LOD(scene, i.uv).rgb;
          float lum = max(c.r, max(c.g, c.b));
          float knee = f.bl.y;
          float soft = saturate(lum - f.bl.x + knee) ;
          soft = soft * soft / (4.0f * max(knee, 1e-4f));
          float w = max(soft, lum - f.bl.x) / max(lum, 1e-4f);
          return float4(c * saturate(w), 1.0f);
        }
        """;

    // To the next smaller or larger size, from four points around each pixel.
    public const string TentFs = """
        LUB_TEXTURE2D(scene);
        struct FsU {
          float4 st; // x = 1/srcW, y = 1/srcH, z = gain
        };
        ConstantBuffer<FsU> f;
        struct FSIn {
          float2 uv : TEXCOORD0;
        };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float2 t = f.st.xy;
          float3 c = LUB_SAMPLE_LOD(scene, i.uv + float2(-t.x, -t.y)).rgb;
          c += LUB_SAMPLE_LOD(scene, i.uv + float2(t.x, -t.y)).rgb;
          c += LUB_SAMPLE_LOD(scene, i.uv + float2(-t.x, t.y)).rgb;
          c += LUB_SAMPLE_LOD(scene, i.uv + float2(t.x, t.y)).rgb;
          return float4(c * 0.25f * f.st.z, 1.0f);
        }
        """;

    // The scene with ao, bloom, outline and fog.
    // ao darkens all of the light, also the direct one: ao for the ambient light alone needs a pass of depth before the scene is lit.
    public const string CompositeFs = """
        LUB_TEXTURE2D(scene);
        LUB_TEXTURE2D(ao_tex);
        LUB_TEXTURE2D(bloom_tex);
        LUB_TEXTURE2D(depth_tex);
        struct FsU {
          float4 pp;      // m0, m5, A, B (view reconstruction)
          float4 en;      // x = ao on, y = bloom strength, z = fog on, w = outline on
          float4 fog_col; // rgb, w = density
          float4 ol;      // rgb = outline color, w = depth threshold (view)
          float4 px;      // x = 1/w, y = 1/h
        };
        ConstantBuffer<FsU> f;
        struct FSIn {
          float2 uv : TEXCOORD0;
        };

        float view_z(float2 uv) {
          float d = LUB_SAMPLE_LOD(depth_tex, uv).r;
          return f.pp.w / min(d - f.pp.z, -1e-6f);
        }

        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float3 c = LUB_SAMPLE_LOD(scene, i.uv).rgb;
          if (f.en.x > 0.5f)
            c *= LUB_SAMPLE_LOD(ao_tex, i.uv).r;
          c += LUB_SAMPLE_LOD(bloom_tex, i.uv).rgb * f.en.y;
          float vz = view_z(i.uv);
          if (f.en.w > 0.5f) {
            // depth edge detection (4 neighbors)
            float2 t = f.px.xy;
            float zn = view_z(i.uv + float2(0.0f, -t.y));
            float zs = view_z(i.uv + float2(0.0f, t.y));
            float ze = view_z(i.uv + float2(t.x, 0.0f));
            float zw = view_z(i.uv + float2(-t.x, 0.0f));
            float edge = max(max(abs(zn - vz), abs(zs - vz)), max(abs(ze - vz), abs(zw - vz)));
            float o = saturate((edge - f.ol.w) / f.ol.w);
            c = lerp(c, f.ol.rgb, saturate(o) * 0.85f);
          }
          if (f.en.z > 0.5f) {
            float fogf = 1.0f - exp2(-vz * f.fog_col.w);
            c = lerp(c, f.fog_col.rgb, saturate(fogf));
          }
          return float4(c, 1.0f);
        }
        """;

    // AgX, a fit in a few terms: from light of any strength to the colors of the screen.
    public const string TonemapFs = """
        LUB_TEXTURE2D(scene);
        struct FsU {
          float4 grade; // x = exposure (stops), y = vignette, z = dither, w = screen height
        };
        ConstantBuffer<FsU> f;
        struct FSIn {
          float2 uv : TEXCOORD0;
        };

        float3 agx_contrast(float3 x) {
          float3 x2 = x * x;
          float3 x4 = x2 * x2;
          return 15.5f * x4 * x2 - 40.14f * x4 * x + 31.96f * x4 - 6.868f * x2 * x +
                 0.4298f * x2 + 0.1191f * x - 0.00232f;
        }

        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float3 c = LUB_SAMPLE_LOD(scene, i.uv).rgb;
          c *= exp2(f.grade.x);
          // AgX inset matrix
          float3 v = float3(0.842479f * c.r + 0.0784336f * c.g + 0.0792237f * c.b,
                            0.0423282f * c.r + 0.878468f * c.g + 0.0791661f * c.b,
                            0.0423756f * c.r + 0.0784336f * c.g + 0.879142f * c.b);
          // log2 encode
          float min_ev = -12.47393f;
          float max_ev = 4.026069f;
          v = clamp(log2(max(v, 1e-10f)), min_ev, max_ev);
          v = (v - min_ev) / (max_ev - min_ev);
          v = agx_contrast(v);
          // outset matrix
          float3 o = float3(1.19688f * v.r - 0.0980209f * v.g - 0.0990297f * v.b,
                            -0.0528968f * v.r + 1.15190f * v.g - 0.0989612f * v.b,
                            -0.0529716f * v.r - 0.0980434f * v.g + 1.15107f * v.b);
          o = saturate(o);
          // punchy look: slight tightening + saturation restore (AgX is dull on its own)
          o = pow(o, float3(1.08f, 1.08f, 1.08f));
          float lum = dot(o, float3(0.2126f, 0.7152f, 0.0722f));
          o = lum + (o - lum) * 1.28f;
          // vignette (grade.y = strength)
          float2 d2 = i.uv - 0.5f;
          o *= 1.0f - dot(d2, d2) * 2.0f * f.grade.y;
          // triangular dither (on with grade.z = 1).
          // It is a coordinate hash, so it is deterministic.
          float h = frac(sin(dot(i.uv * f.grade.w, float2(12.9898f, 78.233f))) * 43758.5453f);
          o += (h - 0.5f) * (2.0f / 255.0f) * f.grade.z;
          return float4(saturate(o), 1.0f);
        }
        """;

    // Smooths the edges in the finished picture.
    public const string FxaaFs = """
        LUB_TEXTURE2D(scene);
        struct FsU {
          float4 px; // x = 1/w, y = 1/h
        };
        ConstantBuffer<FsU> f;
        struct FSIn {
          float2 uv : TEXCOORD0;
        };
        float luma(float3 c) { return dot(c, float3(0.299f, 0.587f, 0.114f)); }
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float2 t = f.px.xy;
          float3 cM = LUB_SAMPLE_LOD(scene, i.uv).rgb;
          float lM = luma(cM);
          float lNW = luma(LUB_SAMPLE_LOD(scene, i.uv + float2(-t.x, -t.y)).rgb);
          float lNE = luma(LUB_SAMPLE_LOD(scene, i.uv + float2(t.x, -t.y)).rgb);
          float lSW = luma(LUB_SAMPLE_LOD(scene, i.uv + float2(-t.x, t.y)).rgb);
          float lSE = luma(LUB_SAMPLE_LOD(scene, i.uv + float2(t.x, t.y)).rgb);
          float lMin = min(lM, min(min(lNW, lNE), min(lSW, lSE)));
          float lMax = max(lM, max(max(lNW, lNE), max(lSW, lSE)));
          if (lMax - lMin < max(0.0312f, lMax * 0.125f))
            return float4(cM, 1.0f);
          float2 dir = float2(-((lNW + lNE) - (lSW + lSE)), (lNW + lSW) - (lNE + lSE));
          float dirReduce = max((lNW + lNE + lSW + lSE) * 0.03125f, 0.0078125f);
          float rcpMin = 1.0f / (min(abs(dir.x), abs(dir.y)) + dirReduce);
          dir = clamp(dir * rcpMin, float2(-8.0f, -8.0f), float2(8.0f, 8.0f)) * t;
          float3 a = 0.5f * (LUB_SAMPLE_LOD(scene, i.uv + dir * (1.0f / 3.0f - 0.5f)).rgb +
                            LUB_SAMPLE_LOD(scene, i.uv + dir * (2.0f / 3.0f - 0.5f)).rgb);
          float3 b = a * 0.5f + 0.25f * (LUB_SAMPLE_LOD(scene, i.uv + dir * -0.5f).rgb +
                                       LUB_SAMPLE_LOD(scene, i.uv + dir * 0.5f).rgb);
          float lB = luma(b);
          return float4((lB < lMin || lB > lMax) ? a : b, 1.0f);
        }
        """;

    public const string PresentFs = """
        LUB_TEXTURE2D(scene);
        struct FSIn {
          float2 uv : TEXCOORD0;
        };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          return float4(LUB_SAMPLE_LOD(scene, i.uv).rgb, 1.0f);
        }
        """;
}
