// Draws screens on the display.
// Fills the display with black and, starting from the farthest screen, copies each window's content image into the window's rectangle on the display.
// Image colors are copied as opaque and blended with the screen's opacity.
using Lub;
using LiderCore;

static class ScreenView
{
    // rect is the destination rectangle (top-left x, y and bottom-right x, y in clip space), tint.a is the opacity
    const string Vs = """
        struct Uniforms { float4 rect; float4 tint; };
        ConstantBuffer<Uniforms> u;
        struct VSOut { float2 uv : TEXCOORD0; float alpha : COLOR; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          VSOut o;
          o.pos = float4(lerp(u.rect.x, u.rect.z, c.x), lerp(u.rect.y, u.rect.w, c.y), 0.0, 1.0);
          o.uv = c;
          o.alpha = u.tint.a;
          return o;
        }

        """;
    const string Fs = """
        LUB_TEXTURE2D(tex);
        struct FSIn { float2 uv : TEXCOORD0; float alpha : COLOR; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          return float4(LUB_SAMPLE(tex, i.uv).rgb, i.alpha);
        }

        """;

    // viewportW and viewportH are the display size (display coordinates).
    // behind is the game image placed in Space (null if none). Copied full-screen, behind every screen
    public static void Draw(List<Screen> screens, float viewportW, float viewportH, TextureRef? behindOrNull)
    {
        var shader = Gfx.UseShader("lider_screen", Vs, Fs, 1);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        if (behindOrNull is { } behind)
        {
            Gfx.Draw(shader, 4,
                [
                    new Binding("tex", behind),
                    new Binding("rect", new Vec4(-1, 1, 1, -1)),
                    new Binding("tint", new Vec4(1, 1, 1, 1)),
                ],
                new DrawOptions {
                Blend = Blends.Alpha,
                Cull = GfxCull.None,
                Primitive = GfxPrimitive.TriangleStrip,
                Depth = false,
            });
        }
        foreach (var screen in FarFirst(screens))
            {
                // Draw only flat screens (the cylinder of code panels is drawn by DrawScene)
                if (screen.Shape != ScreenShape.Plane)
                    continue;
                foreach (var window in screen.Windows)
                {
                    var atOrNull = window.ContentRect;
                    var texOrNull = window.Content.Texture();
                    if (atOrNull is not { } at || texOrNull is not { } tex)
                        continue;
                    Gfx.Draw(shader, 4,
                        [
                            new Binding("tex", tex),
                            new Binding("rect", new Vec4(at.X / viewportW * 2 - 1, 1 - at.Y / viewportH * 2, (at.X + at.W) / viewportW * 2 - 1, 1 - (at.Y + at.H) / viewportH * 2)),
                            new Binding("tint", new Vec4(1, 1, 1, screen.Opacity)),
                        ],
                        new DrawOptions {
                        Blend = Blends.Alpha,
                        Cull = GfxCull.None,
                        Primitive = GfxPrimitive.TriangleStrip,
                        Depth = false,
                    });
                }
            }
        Gfx.EndPass();
    }

    // Farthest from the view first
    static List<Screen> FarFirst(List<Screen> screens)
    {
        List<Screen> sorted = [.. screens];
        for (var i = 1; i < sorted.Count; i++)
        {
            var s = sorted[i];
            var j = i - 1;
            while (j >= 0 && sorted[j].Distance() < s.Distance())
            {
                sorted[j + 1] = sorted[j];
                j--;
            }
            sorted[j + 1] = s;
        }
        return sorted;
    }
}
