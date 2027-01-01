// A shape that is a function of a place (SdfPoint), drawn from that one function in two ways: as a mesh that the GPU spreads over it, and by rays that
// the pixels of a box around it send to it. A wall goes slantwise through the middle of the ball. In both pictures the ball has to cover the wall
// where its surface is nearer, and the wall the ball where the wall is.
// The CPU asks the same function how much light comes past a shape.
using Lub;
using Lubx;

record struct Seen(float X, string What);

class TestSdfPoint : IGame
{
    const int Size = 128;
    static readonly Vec3 Low = Vec3.Splat(-0.9f);
    static readonly Vec3 High = Vec3.Splat(0.9f);

    // Along x, what is seen at the height of the middle. The front of the ball lies at z = -sqrt(0.64 - x * x), and the wall at z = x.
    static readonly List<Seen> seen =
        [new Seen(-1.1f, "wall"), new Seen(-0.7f, "wall"), new Seen(-0.4f, "ball"), new Seen(0, "ball"), new Seen(0.4f, "ball"), new Seen(0.7f, "ball"), new Seen(1.1f, "wall")];

    int frame = 0;
    List<Renderer3d> renderers = [];
    Mesh3d spread = new Mesh3d { Key = "sdf_spread" };
    Mesh3d box = new Mesh3d { Key = "sdf_box" };
    Mesh3d wall = new Mesh3d { Key = "sdf_wall" };
    List<string> done = [];

    static Renderer3d Plain(string key)
    {
        var renderer = new Renderer3d { Key = key, Background = new Color(0, 0, 0), Dither = false };
        renderer.Shadow.Enabled = false;
        renderer.Ssao.Enabled = false;
        renderer.Bloom.Enabled = false;
        renderer.Aa.Enabled = false;
        return renderer;
    }

    static SdfSurface Ball(SdfPoint p) => p.Sphere(0.8f).Paint(new Color(1, 0, 0));

    public void Init()
    {
        App.Config(new ConfigOptions { Width = Size, Height = Size });
        renderers = [Plain("sdf_meshed"), Plain("sdf_marched")];
        LightPastAWall();
    }

    // A ray that goes along close to something takes many short steps before it meets what stands at its end.
    static void LightPastAWall()
    {
        var up = new Vec3(0, 1, 0);
        var toBall = SdfMarch.Light(p => p.Move(new Vec3(0.55f, 0, 0)).Box(new Vec3(0.5f, 9, 9)).Union(p.Move(new Vec3(0, 4, 0)).Sphere(0.3f)), Vec3.Zero, up, 0.02f, 5, 0.01f);
        Check.That(toBall == 0, $"behind a ball at the end of a wall there is {toBall} of the light, want none");
        var past = SdfMarch.Light(p => p.Move(new Vec3(0.55f, 0, 0)).Box(new Vec3(0.5f, 9, 9)), Vec3.Zero, up, 0.02f, 5, 0.001f);
        Check.That(past == 1, $"beside the wall alone there is {past} of the light, want all");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        if (frame == 1)
        {
            box.SetParts([Shapes.Box(Vec3.Zero, High, Color.White)]);
            wall.SetParts([Shapes.Box(Vec3.Zero, new Vec3(3, 3, 0.001f), new Color(0, 1, 0))]);
        }
        var field = SdfField.Of(Low, High, 24);
        var far = Gpu.Fill("far", field.Points(), i => Ball(new SdfPoint(field.Point(i))).Distance);
        var squares = Gpu.Collect("squares", field.Edges(), 4000, i => field.Square(far, i));
        spread.SetList(Gpu.Fill("corners", squares.Most * 6, i => field.Dressed(p => Ball(p), far, squares, i)));

        foreach (var renderer in renderers)
        {
            renderer.Begin(new Camera { Eye = new Vec3(0, 0, -5), Target = Vec3.Zero, Fov = MathUtil.Radians(40) });
            if (renderer.ViewProj is not { } toScreen) return;
            var light = renderer.Lighting();
            renderer.Draw(wall, Mat4.RotateY(Math.PI * -0.25f));
            if (renderer.Key == "sdf_meshed") renderer.Draw(spread, Mat4.Identity);
            else renderer.Draw(box, Mat4.Identity, new Draw3dOptions { Pixels = Gpu.Pixels<Renderer3dLit, Pixel>(back => Marched(back, light, toScreen)) });
            renderer.End();
            Look(renderer, toScreen);
        }
        Check.That(frame < 300, "readback never became ready");
        if (done.Count == renderers.Count) Check.Pass();
    }

    static Pixel? Marched(Renderer3dLit back, Renderer3dLighting light, Mat4 toScreen)
    {
        if (SdfMarch.Hit(p => Ball(p), Low, High, light.Eye, back.At) is not { } hit) return null;
        return new Pixel(new Color(hit.Surface.Rgb.X, hit.Surface.Rgb.Y, hit.Surface.Rgb.Z), SdfMarch.Depth(hit.At, toScreen));
    }

    void Look(Renderer3d renderer, Mat4 toScreen)
    {
        // A page shows the game at a size of its own
        var (w, h) = Gfx.Size();
        var picture = Assets.RenderTarget($"{renderer.Key}/ldr", w, h, GfxPixelFormat.Rgba8);
        if (frame == 3) Gfx.RequestRead(renderer.Key, picture, 1);
        if (Gfx.TakeRead(renderer.Key) is not { } read) return;
        foreach (var one in seen)
        {
            if (Camera3d.Project(toScreen, new Vec3(one.X, 0, 0), w, h) is not { } at) continue;
            var from = (int)at.Y * read.Stride + (int)at.X * 4;
            var (red, green) = (read.Pixels.At(from), read.Pixels.At(from + 1));
            var isThere = one.What == "ball" ? red > green + 20 : green > red + 20;
            Check.That(isThere, $"{renderer.Key}: at {one.X} the picture has red {red} and green {green}, want the {one.What}");
        }
        done.Add(renderer.Key);
    }
}
