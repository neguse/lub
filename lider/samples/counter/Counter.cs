// A small game for running with lider layered on top.
// Counts up every frame and moves a square left and right.
// If you edit and save this file in lider, the count does not rewind and only the motion changes.
// In XR, the same picture is drawn to a texture and put on a board 2 m in front of the eyes.
using Lub;
using Lubx;

class Counter : IGame
{
    public int Frames = 0;
    float t = 0;
    SpriteBatch? batch = null;
    XrAnchor anchor = new XrAnchor { };
    List<float> eyeVp = Lists.Repeat(0.0f, 16);
    Color background = new Color(0.08f, 0.1f, 0.16f);

    const string ScreenVs = """
        struct Uniforms { float4x4 mvp; };
        ConstantBuffer<Uniforms> u;
        struct VSOut { float2 uv : TEXCOORD0; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          float2 c = float2(float(vid & 1), float(vid >> 1));
          VSOut o;
          o.pos = mul(u.mvp, float4(c.x - 0.5, 0.5 - c.y, 0.0, 1.0));
          o.uv = c;
          return o;
        }

        """;
    const string ScreenFs = """
        LUB_TEXTURE2D(screen);
        struct FSIn { float2 uv : TEXCOORD0; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return LUB_SAMPLE(screen, i.uv); }

        """;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 1280, Height = 720 });
    }

    public static float Speed()
    {
        return 1.0f;
    }

    public void Frame(float dt)
    {
        Frames++;
        t += dt * Speed();
        // During XR there is no main_tex, so it draws to a texture in place of the screen
        var xr = Xr.Active();
        var target = xr
            ? Gfx.UseTextureEmpty("counter_screen", 1280, 720, GfxPixelFormat.Rgba8,
                new TextureOptions { Filter = GfxFilter.Linear, Wrap = GfxWrap.Clamp, Target = true })
            : Gfx.MainTex;
        var w = 1280;
        var h = 720;
        if (!xr)
            {
                var (wNow, hNow) = Gfx.Size();
                w = wNow;
                h = hNow;
            }
        var b = batch ?? new SpriteBatch { Key = "counter", LogicalW = w, LogicalH = h };
        batch = b;
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = background });
        b.Begin();
        var x = w * 0.5f + Math.Sin(t) * w * 0.35f;
        b.Rect(x - 40, h * 0.5f - 40, 80, 80, new Color(0.95f, 0.75f, 0.2f));
        for (var i = 0; i < Frames % 120; i++)
            b.Rect(20 + i * 6, h - 30, 4, 12, new Color(0.4f, 0.8f, 0.5f));
        b.Flush();
        Gfx.EndPass();
        if (xr)
            DrawInXr(target);
    }

    void DrawInXr(TextureRef screen)
    {
        var leftOrNull = Xr.View(XrEye.Left, 0.05f, 100);
        var rightOrNull = Xr.View(XrEye.Right, 0.05f, 100);
        var sh = Gfx.UseShader("counter_screen_quad", ScreenVs, ScreenFs, 1);
        if (leftOrNull is not { } left || rightOrNull is not { } right)
            return;
        if (!anchor.IsSet())
            anchor.Recenter(left, right);
        // In the reference space, -z is forward, as in OpenXR. The board is 1.6 m x 0.9 m
        var model = Mat4.Translate(new Vec3(0, 0, -2)) * Mat4.Scale(new Vec3(1.6f, 0.9f, 1));
        List<XrView> views = [left, right];
        foreach (var view in views)
        {
            // TODO(tcs): var eyeVp = anchor.ViewProjection(view); gives a Mat4
            anchor.ViewProjection(view, eyeVp);
            List<float> values = [];
            foreach (var v in eyeVp)
                values.Add(v);
            var vp = Mat4.FromList(values, 0);
            Gfx.BeginPass(new PassOptions { Target = view.Target, ClearColor = background });
            Gfx.Draw(sh, 4, [new Binding("screen", screen), new Binding("mvp", vp * model)],
                new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, Depth = false });
            Gfx.EndPass();
        }
    }
}
