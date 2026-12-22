// Draws the pictures of the windows, those of the game and of the inspector.
// On flat screens they are copied to the display, each into the rectangle of its window, from the farthest screen on. Colors are copied as opaque and blended with the opacity of the screen.
// In XR there is no display to copy to: then, and on screens around the viewer, they are surfaces in space.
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
    public static void Draw(List<Screen> screens, float viewportW, float viewportH, TextureRef? behind)
    {
        var shader = Gfx.UseShader("lider_screen", Vs, Fs, 1);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        if (behind is { } game)
        {
            Gfx.Draw(shader, 4,
                [
                    new Binding("tex", game),
                    new Binding("rect", new Vec4(-1, 1, 1, -1)),
                    new Binding("tint", new Vec4(1, 1, 1, 1)),
                ],
                new DrawOptions { Blend = Blends.Alpha, Cull = GfxCull.None, Primitive = GfxPrimitive.TriangleStrip, Depth = false });
        }
        // Farthest from the view first
        foreach (var screen in screens.OrderByDescending(screen => screen.Distance()))
        {
            // Draw only flat screens (the cylinder of code panels is drawn by DrawScene)
            if (screen.Shape != ScreenShape.Plane)
                continue;
            foreach (var window in screen.Windows)
            {
                if (window.ContentRect is not { } at || window.Content.Picture() is not { } picture)
                    continue;
                Gfx.Draw(shader, 4,
                    [
                        new Binding("tex", picture),
                        new Binding("rect", new Vec4(at.X / viewportW * 2 - 1, 1 - at.Y / viewportH * 2, (at.X + at.W) / viewportW * 2 - 1, 1 - (at.Y + at.H) / viewportH * 2)),
                        new Binding("tint", new Vec4(1, 1, 1, screen.Opacity)),
                    ],
                    new DrawOptions { Blend = Blends.Alpha, Cull = GfxCull.None, Primitive = GfxPrimitive.TriangleStrip, Depth = false });
            }
        }
        Gfx.EndPass();
    }

    // In XR: the pictures on flat screens, as surfaces in space. The rectangle of the picture within that of the window is the one that the display would have
    public static void DrawFlat(Stage stage, Canvas world)
    {
        foreach (var screen in stage.Work.Screens)
        {
            if (!screen.Shown || !screen.OnPlane())
                continue;
            foreach (var window in screen.Windows)
            {
                if (window.ViewportRect is not { } whole || window.ContentRect is not { } part || window.Content.Picture() is not { } picture
                    || window.Position is not { } at || whole.W <= 0)
                    continue;
                var perM = whole.W / window.Size.X;
                var rect = new Vec4(at.X + (part.X + part.W * 0.5f - whole.X - whole.W * 0.5f) / perM,
                    at.Y - (part.Y + part.H * 0.5f - whole.Y - whole.H * 0.5f) / perM, part.W / perM, part.H / perM);
                stage.Eye.DrawRect(screen, world, rect, new Color(1, 1, 1, screen.Opacity), picture);
            }
        }
    }

    // The picture of the game in a window on a screen around the viewer. false while there is none
    public static bool DrawRound(Stage stage, Screen screen, Window window, Canvas world)
    {
        if (window.Content is not GameView || window.Content.Picture() is not { } picture || window.Position == null)
            return false;
        var angle = stage.AngleOf(window);
        var y = stage.HeightOf(window);
        var on = stage.Eye.CanvasOf(screen, world);
        Theme.Plate(on, Theme.Surface, angle, y, Space.R, window.Size.X, window.Size.Y);
        Quad3d.Curved(on, picture, new Color(1, 1, 1, 1), angle, y, Space.R, window.Size.X, window.Size.Y, 0, 1);
        return true;
    }
}
