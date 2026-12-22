using Lub;
using Lubx;

// The shader of the hall, the pins and the ball: the light of Renderer3d, and in smooth things the lamps of the hall as a mirror shows them.
static class Surface
{
    const string Vs = """
        struct V { float3 pos; float pad0; float3 normal; float pad1; float3 color; float pad2; float2 mr; float2 pad3; };
        StructuredBuffer<V> verts;
        struct Out {
            float3 normal : TEXCOORD0; float3 world : TEXCOORD1;
            float4 shadow : TEXCOORD2; float2 mr : TEXCOORD3;
            float4 color : COLOR0; float4 pos : SV_Position;
        };
        // The veins of the ball. The ring has less blue than red, and stays as it is.
        float3 paint(V v) {
            if (!MARBLE || v.color.b <= v.color.r) return v.color;
            float3 at = v.pos / RADIUS;
            float vein = pow(0.5 + 0.5 * sin(at.x * 15 + at.y * 9 + 3 * sin(at.z * 7)), 5);
            return float3(0.10, 0.23, 0.43) + vein * float3(0.22, 0.40, 0.34);
        }
        [shader("vertex")] Out vs_main(uint id : LUB_VERTEX_ID) {
            V v = verts[id]; Out o;
            float4 world = mul(r3d.model, float4(v.pos, 1));
            o.pos = mul(r3d.mvp, float4(v.pos, 1));
            o.world = world.xyz; o.normal = mul(r3d.model, float4(v.normal, 0)).xyz;
            o.shadow = mul(r3d.light_mvp, world); o.mr = v.mr;
            o.color = float4(pow(paint(v) * r3d.tint.rgb, float3(2.2, 2.2, 2.2)), r3d.tint.a);
            return o;
        }
        """;

    const string Fs = """
        LUB_TEXTURE2D(shadow_map);
        struct In {
            float3 normal : TEXCOORD0; float3 world : TEXCOORD1;
            float4 shadow : TEXCOORD2; float2 mr : TEXCOORD3; float4 color : COLOR0;
        };
        [shader("fragment")] float4 fs_main(In i) : SV_Target {
            float3 n = normalize(i.normal);
            float3 v = normalize(r3d.cam_pos.xyz - i.world);
            float3 p = i.shadow.xyz / i.shadow.w;
            p.xy = p.xy * float2(0.5, -0.5) + 0.5;
            float3 dx = ddx(p), dy = ddy(p);
            float det = dx.x * dy.y - dx.y * dy.x;
            float2 gradient = abs(det) < 1e-15 ? float2(0, 0)
                : float2(dx.z * dy.y - dy.z * dx.y, dx.x * dy.z - dy.x * dx.z) / det;
            float2 uv = p.xy;
            float shadow = 1;
            if (r3d.shadow_p.z > 0.5 && all(uv > 0) && all(uv < 1) && p.z > 0 && p.z < 1) {
                shadow = 0;
                float texel = r3d.shadow_p.x;
                float2 coord = uv / texel - 0.5;
                float2 base = floor(coord), fraction = frac(coord);
                for (int y = -1; y <= 2; y++)
                    for (int x = -1; x <= 2; x++) {
                        float2 at = clamp((base + float2(x, y) + 0.5) * texel, texel * 0.5, 1 - texel * 0.5);
                        float depth = LUB_SAMPLE_LOD(shadow_map, at).r;
                        float receiver = p.z + dot(gradient, at - uv);
                        float wx = x == -1 ? 1 - fraction.x : (x == 2 ? fraction.x : 1);
                        float wy = y == -1 ? 1 - fraction.y : (y == 2 ? fraction.y : 1);
                        shadow += receiver - r3d.shadow_p.y <= depth ? wx * wy / 9 : 0;
                    }
            }
            float3 ambient = lerp(r3d.ground_col.rgb, r3d.sky_col.rgb, n.y * 0.5 + 0.5) * r3d.sky_col.w;
            float3 diffuse = r3d.light_col.rgb * saturate(dot(n, r3d.light_dir.xyz)) * shadow;
            float3 deckLight = float3(0, 0.57, 18.30) - i.world;
            float deckDistance = max(dot(deckLight, deckLight), 0.01);
            diffuse += float3(1.6, 1.4, 1.1) * saturate(dot(n, deckLight * rsqrt(deckDistance)))
                / (1 + deckDistance * 2) * smoothstep(17, 18, i.world.z);
            float3 r = reflect(-v, n);
            float3 ceiling = i.world + r * ((4.54 - i.world.y) / max(r.y, 0.001));
            float across = abs(frac(ceiling.x / 2.25 + 0.5) - 0.5) * 2.25;
            float along = abs(frac((ceiling.z - 1) / 5 + 0.5) - 0.5) * 5;
            float soft = 0.025 + i.mr.y * i.mr.y * 0.65;
            float lamps = (1 - smoothstep(0.135, 0.135 + soft, across))
                * (1 - smoothstep(1.5, 1.5 + soft, along))
                * step(0.01, r.y) * step(abs(ceiling.x), 5.6)
                * step(-0.5, ceiling.z) * step(ceiling.z, 17.5);
            float fresnel = 0.06 + 0.94 * pow(1 - saturate(dot(n, v)), 5);
            float3 specular = float3(4.8, 3.8, 2.5) * lamps * fresnel
                * (1 - smoothstep(0.35, 0.55, i.mr.y));
            float highlight = pow(saturate(dot(n, normalize(v + r3d.light_dir.xyz))), 64);
            specular += r3d.light_col.rgb * highlight * (1 - i.mr.y) * 0.3 * shadow;
            return float4(i.color.rgb * (ambient + diffuse) + specular, i.color.a);
        }
        """;

    public static ShaderRef Shader() => Make("bw25_surface", false);

    // The same with light veins through the dark blue of the ball.
    public static ShaderRef Marble() => Make("bw25_marble", true);

    static ShaderRef Make(string key, bool isMarble) => Gfx.UseShader(key,
        $"{Renderer3d.ShaderUniforms}static const bool MARBLE = {(isMarble ? "true" : "false")}; static const float RADIUS = {Ball.Radius};\n{Vs}",
        $"{Renderer3d.ShaderUniforms}{Fs}", 1);
}
