// Draws a textured board in 3D.
// The board is 1 x 1 centered on the origin (x right, y up, facing +z), placed by the model matrix.
// lider's boards are overlaid on the game image, so depth is not used and they overlap in drawing order (drawn from back to front).
using Lub;
using Lubx;

namespace LiderCore;

static class Quad3d
{
    const string Vs = """
        struct Uniforms { float4x4 mvp; float4 tint; float4 uv; };
        ConstantBuffer<Uniforms> u;
        struct VSOut { float2 uv : TEXCOORD0; float4 tint : COLOR; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          VSOut o;
          o.pos = mul(u.mvp, float4(c.x - 0.5, 0.5 - c.y, 0.0, 1.0));
          o.uv = lerp(u.uv.xy, u.uv.zw, c);
          o.tint = u.tint;
          return o;
        }

        """;

    const string Fs = """
        LUB_TEXTURE2D(tex);
        struct FSIn { float2 uv : TEXCOORD0; float4 tint : COLOR; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float4 t = LUB_SAMPLE(tex, i.uv);
          float4 c = float4(saturate(t.rgb / max(t.a, 0.004)), t.a) * i.tint;
          if (c.a < 0.004) discard;
          return c;
        }

        """;

    // Board curved along the cylinder surface.
    // Vertices are built from their index (a triangle strip of Segments vertical bands).
    // shape is (center angle, angle width, center height, height), radius is (radius, v at the texture top edge, v at the bottom edge, 1 to unroll flat)
    const int Segments = 32;
    const string CurvedVs = """
        struct Uniforms { float4x4 vp; float4 tint; float4 shape; float4 radius; };
        ConstantBuffer<Uniforms> u;
        struct VSOut { float2 uv : TEXCOORD0; float4 tint : COLOR; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          float s = float(vid >> 1) / 32.0;
          float top = float(vid & 1);
          float a = u.shape.x + u.shape.y * (s - 0.5);
          float2 xz = u.radius.w > 0.5 ? float2(a, 1.0) : float2(sin(a), cos(a));
          float3 p = float3(u.radius.x * xz.x, u.shape.z + u.shape.w * (top - 0.5), u.radius.x * xz.y);
          VSOut o;
          o.pos = mul(u.vp, float4(p, 1.0));
          o.uv = float2(s, lerp(u.radius.y, u.radius.z, 1.0 - top));
          o.tint = u.tint;
          return o;
        }

        """;

    // Rounded-corner surface. round is (width, height, corner radius, edge blur width)
    const string RoundVs = """
        struct Uniforms { float4x4 vp; float4 tint; float4 shape; float4 radius; float4 round; };
        ConstantBuffer<Uniforms> u;
        struct VSOut { float2 uv : TEXCOORD0; float4 tint : COLOR; float4 round : TEXCOORD1; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          float s = float(vid >> 1) / 32.0;
          float top = float(vid & 1);
          float a = u.shape.x + u.shape.y * (s - 0.5);
          float2 xz = u.radius.w > 0.5 ? float2(a, 1.0) : float2(sin(a), cos(a));
          float3 p = float3(u.radius.x * xz.x, u.shape.z + u.shape.w * (top - 0.5), u.radius.x * xz.y);
          VSOut o;
          o.pos = mul(u.vp, float4(p, 1.0));
          o.uv = float2(s, 1.0 - top);
          o.tint = u.tint;
          o.round = u.round;
          return o;
        }

        """;
    const string RoundFs = """
        struct FSIn { float2 uv : TEXCOORD0; float4 tint : COLOR; float4 round : TEXCOORD1; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          float2 q = abs((i.uv - 0.5) * i.round.xy) - i.round.xy * 0.5 + i.round.z;
          float d = length(max(q, float2(0, 0))) + min(max(q.x, q.y), 0.0) - i.round.z;
          float edge = max(fwidth(d), i.round.w);
          float4 c = i.tint;
          c.a *= 1.0 - smoothstep(-edge, edge * 0.5, d);
          if (c.a < 0.004) discard;
          return c;
        }

        """;

    // Multiplied into the opacity of everything drawn
    public static float Opacity = 1;

    static ShaderRef? shader = null;
    static ShaderRef? curved = null;
    static ShaderRef? round = null;
    static Atlas? white = null;
    // Circle that is dense in the middle and fades to 0 toward the edge
    static Atlas? soft = null;
    static readonly List<float> fullUv = [0, 0, 1, 1];

    public static bool Ensure()
    {
        shader = Gfx.UseShader("lider_quad", Vs, Fs, 1);
        curved = Gfx.UseShader("lider_curved", CurvedVs, Fs, 1);
        round = Gfx.UseShader("lider_round", RoundVs, RoundFs, 1);
        var w = white ?? Atlas.FromPixels("lider_white", 4, 4, WhitePixels());
        white = w;
        _ = w.Ensure();
        var s = soft ?? Atlas.FromPixels("lider_soft", 32, 32, SoftPixels());
        soft = s;
        _ = s.Ensure();
        return shader != null && curved != null && w.Texture != null;
    }

    static List<byte> SoftPixels()
    {
        List<byte> px = [];
        for (var y = 0; y < 32; y++)
            for (var x = 0; x < 32; x++)
            {
                var dx = (x + 0.5f) / 16 - 1;
                var dy = (y + 0.5f) / 16 - 1;
                var d = Math.Min(1, Math.Sqrt(dx * dx + dy * dy));
                px.Add(255);
                px.Add(255);
                px.Add(255);
                px.Add((byte)(int)(255 * (1 - d) * (1 - d)));
            }
        return px;
    }

    static List<byte> WhitePixels()
    {
        List<byte> px = [];
        for (var i = 0; i < 4 * 4 * 4; i++)
            px.Add(255);
        return px;
    }

    public static void Textured(Mat4 mvp, TextureRef tex, Color tint)
    {
        Part(mvp, tex, tint, fullUv);
    }

    // Pastes only the part of the texture at uv (top left u0, v0, bottom right u1, v1)
    public static void Part(Mat4 mvp, TextureRef tex, Color tint, List<float> uv)
    {
        if (shader is not { } s)
            return;
        Gfx.Draw(s, 4,
            [
                new Binding("tex", tex),
                new Binding("mvp", mvp),
                new Binding("tint", new Vec4(tint.R, tint.G, tint.B, tint.A * Opacity)),
                new Binding("uv", uv),
            ],
            new DrawOptions {
            Blend = Blends.Alpha,
            Cull = GfxCull.None,
            Primitive = GfxPrimitive.TriangleStrip,
            Depth = false,
        });
    }

    // Curved board centered at angle angle and height y on the cylinder (radius r), with arc length w and height h
    // v0 to v1 is the vertical part of the texture to paste (top edge 0, bottom edge 1)
    public static void Curved(Mat4 vp, TextureRef tex, Color tint, float angle, float y, float r, float w, float h, float v0, float v1)
    {
        if (curved is not { } c)
            return;
        Gfx.Draw(c, 2 * (Segments + 1),
            [
                new Binding("tex", tex),
                new Binding("vp", vp),
                new Binding("tint", new Vec4(tint.R, tint.G, tint.B, tint.A * Opacity)),
                new Binding("shape", new Vec4(angle, w / r, y, h)),
                new Binding("radius", new Vec4(r, v0, v1, Space.Flat ? 1 : 0)),
            ],
            new DrawOptions {
            Blend = Blends.Alpha,
            Cull = GfxCull.None,
            Primitive = GfxPrimitive.TriangleStrip,
            Depth = false,
        });
    }

    // Rounded-corner surface along the cylinder. soft is the edge blur width (used for shadows)
    public static void Round(Mat4 vp, Color color, float angle, float y, float r, float w, float h, float corner, float soft)
    {
        if (round is not { } roundNow)
            return;
        Gfx.Draw(roundNow, 2 * (Segments + 1),
            [
                new Binding("vp", vp),
                new Binding("tint", new Vec4(color.R, color.G, color.B, color.A * Opacity)),
                new Binding("shape", new Vec4(angle, w / r, y, h)),
                new Binding("radius", new Vec4(r, 0, 1, Space.Flat ? 1 : 0)),
                new Binding("round", new Vec4(w, h, corner, soft)),
            ],
            new DrawOptions {
            Blend = Blends.Alpha,
            Cull = GfxCull.None,
            Primitive = GfxPrimitive.TriangleStrip,
            Depth = false,
        });
    }

    public static void CurvedSolid(Mat4 vp, Color color, float angle, float y, float r, float w, float h)
    {
        if (white is { } whiteNow && whiteNow.Texture is { } texture)
            Curved(vp, texture, color, angle, y, r, w, h, 0, 1);
    }

    // Round glow fading toward the edge
    public static void Soft(Mat4 mvp, Color color)
    {
        if (soft is { } s && s.Texture is { } texture)
            Textured(mvp, texture, color);
    }

    public static void Solid(Mat4 mvp, Color color)
    {
        if (white is { } w && w.Texture is { } texture)
            Textured(mvp, texture, color);
    }
}
