// Renderer3d.RenderScale: a line that is thinner than a px and stands between the middles of two columns of the screen is missing with 1, and shows in both columns with 2.
// TestRenderer3dRenderScaleChild draws the line twice, with 1 to the left and with 2 to the right. TestRenderer3dRenderScale opens it and looks at the px of its screen.
using Lub;
using Lubx;

class TestRenderer3dRenderScaleChild : IGame
{
    public const int Side = 16;

    Renderer3d plain = new Renderer3d { Key = "plain", Viewport = new Rect(0, 0, Side, Side) };
    Renderer3d fine = new Renderer3d { Key = "fine", Viewport = new Rect(Side, 0, Side, Side), RenderScale = 2 };
    Mesh3d line = new Mesh3d { Key = "line" };

    public void Init() { }

    public void Frame(float dt)
    {
        if (App.JustLoaded())
            line.SetParts([Shapes.Box(Vec3.Zero, new Vec3(0.3f, Side, 0.1f), Color.White)]);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        Draw(plain);
        Draw(fine);
    }

    void Draw(Renderer3d renderer)
    {
        renderer.Background = new Color(0, 0, 0);
        // Nothing else spreads the line over the px beside it
        renderer.Ssao.Enabled = false;
        renderer.Bloom.Enabled = false;
        renderer.Aa.Enabled = false;
        renderer.Dither = false;
        // The camera sees as many units as there are px where the line is
        renderer.Begin(new Camera
        {
            Eye = new Vec3(0, 0, -Side),
            Target = Vec3.Zero,
            Fov = 2 * Math.Atan2(0.5f, 1),
        });
        renderer.Draw(line, Mat4.Identity);
        renderer.End();
    }
}

// How bright the px to the left and to the right of the line are.
record struct Columns(int Left, int Right);

class TestRenderer3dRenderScale : IGame
{
    const int Side = TestRenderer3dRenderScaleChild.Side;
    int frame = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        var screen = Gfx.UseTextureEmpty("screen", Side * 2, Side, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "all.tcsb", "TestRenderer3dRenderScaleChild");
        Check.That(App.Step(child, screen, dt, new StepInput { }), "the app stopped");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        if (frame == 3) Gfx.RequestRead("screen", screen, frame);
        if (Gfx.TakeRead("screen") is not { } read)
        {
            Check.That(frame < 20, "the readback did not arrive");
            return;
        }
        var plain = BesideLine(read, 0);
        Check.That(plain.Left == 0 && plain.Right == 0, $"with 1 there is {plain}, want the background");
        var fine = BesideLine(read, Side);
        Check.That(fine.Left > 40 && fine.Right > 40, $"with 2 there is {fine}, want a part of the line in both");
        Check.Pass();
    }

    // The line stands on the edge between two columns, in the middle of its picture.
    static Columns BesideLine(TextureRead read, int from)
    {
        var at = Side / 2 * read.Stride + (from + Side / 2) * 4;
        return new Columns(read.Pixels.At(at - 4), read.Pixels.At(at));
    }
}
