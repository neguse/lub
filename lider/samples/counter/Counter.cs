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
        if (Xr.View(XrEye.Left, 0.05f, 100) is not { } left || Xr.View(XrEye.Right, 0.05f, 100) is not { } right) return;
        if (!anchor.IsSet()) anchor.Recenter(left, right);

        // 1.6 m wide. In front is -z here, as in OpenXR.
        var board = Mat4.Translate(new Vec3(0, 0, -2)) * Mat4.Scale(new Vec3(1.6f, 0.9f, 1));
        List<XrView> eyes = [left, right];
        foreach (var eye in eyes)
        {
            Gfx.BeginPass(new PassOptions { Target = eye.Target, ClearColor = Background });
            Gpu.Draw(6, (i, k) => BoardCorner(i, anchor.ViewProjection(eye) * board), uv => Gpu.Sample(screen, uv),
                new DrawOptions { Cull = GfxCull.None, Depth = false });
            Gfx.EndPass();
        }
    }
    // The board has sides of 1, and the picture is on all of it
    static Corner<Vec2> BoardCorner(int i, Mat4 toScreen)
    {
        var uv = new Vec2(i == 1 || i == 3 || i == 4 ? 1 : 0, i == 2 || i == 4 || i == 5 ? 1 : 0);
        return new Corner<Vec2>(toScreen * new Vec4(uv.X - 0.5f, 0.5f - uv.Y, 0, 1), uv);
    }
}
