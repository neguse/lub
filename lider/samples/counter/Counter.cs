// A small game to run behind lider: a square moves from side to side, and a row of marks counts the frames.
// Change Speed and save. The square moves on from where it is, and the count does not start again.
// In XR the same picture is on a board, 2 m in front of the eyes.
using Lub;
using Lubx;

class Counter : IGame
{
    // The picture has this size, however large the window is
    const int Width = 1280;
    const int Height = 720;

    static readonly Color Background = new Color(0.08f, 0.1f, 0.16f);

    const string BoardVs = """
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

    const string BoardFs = """
        LUB_TEXTURE2D(screen);
        struct FSIn { float2 uv : TEXCOORD0; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return LUB_SAMPLE(screen, i.uv); }
        """;

    int frames = 0;
    float time = 0;
    SpriteBatch batch = new SpriteBatch { Key = "counter", LogicalW = Width, LogicalH = Height };
    XrAnchor anchor = new XrAnchor { };

    static float Speed() => 1;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = Width, Height = Height });
    }

    public void Frame(float dt)
    {
        frames++;
        time += dt * Speed();

        if (!Xr.Active())
        {
            DrawPicture(Gfx.MainTex);
            return;
        }
        // XR has no screen to draw on
        var screen = Assets.RenderTarget("counter_screen", Width, Height, GfxPixelFormat.Rgba8);
        DrawPicture(screen);
        DrawBoard(screen);
    }

    void DrawPicture(TextureRef target)
    {
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = Background });
        batch.Begin();
        var x = Width * 0.5f + Math.Sin(time) * Width * 0.35f;
        batch.Rect(x - 40, Height * 0.5f - 40, 80, 80, new Color(0.95f, 0.75f, 0.2f));
        for (var i = 0; i < frames % 120; i++) batch.Rect(20 + i * 6, Height - 30, 4, 12, new Color(0.4f, 0.8f, 0.5f));
        batch.Flush();
        Gfx.EndPass();
    }

    void DrawBoard(TextureRef screen)
    {
        var shader = Gfx.UseShader("counter_screen_quad", BoardVs, BoardFs, 1);
        if (Xr.View(XrEye.Left, 0.05f, 100) is not { } left || Xr.View(XrEye.Right, 0.05f, 100) is not { } right) return;
        if (!anchor.IsSet()) anchor.Recenter(left, right);

        // 1.6 m wide. In front is -z here, as in OpenXR.
        var board = Mat4.Translate(new Vec3(0, 0, -2)) * Mat4.Scale(new Vec3(1.6f, 0.9f, 1));
        List<XrView> eyes = [left, right];
        foreach (var eye in eyes)
        {
            Gfx.BeginPass(new PassOptions { Target = eye.Target, ClearColor = Background });
            Gfx.Draw(shader, 4, [new Binding("screen", screen), new Binding("mvp", anchor.ViewProjection(eye) * board)],
                new DrawOptions { Primitive = GfxPrimitive.TriangleStrip, Cull = GfxCull.None, Depth = false });
            Gfx.EndPass();
        }
    }
}
