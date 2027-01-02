// Shadows and reflections by rays, without any hardware for them: a ray is a function that looks for the first triangle on its way.
// The pixels first get the number of the triangle that they show, from an ordinary draw or from a ray of their own. Space switches, and the picture stays.
// Then one ray from each of them asks whether the sun is hidden, and another one what is mirrored there.
// - Scene.cs: which triangles there are
// - Tree.cs: what finds them fast
// - Rays.cs: how a ray goes through the tree
// Run: lub samples/29_raytrace/Raytrace29.csproj
// Words after --: detail=10 draws 10000 triangles instead of 102400 (100 times the square of the number), trace begins with a ray for each pixel, refit keeps the nodes of the
// tree and moves only the boxes, still stops the time, no-shadow and no-reflection leave these rays out, and times tells what the GPU takes for each frame.
using Lub;
using Lubx;

// What a ray, or the eye, sees of a triangle. Normal is the one that is mixed from the corners, and Flat the one of the triangle. Both are on the side that is seen.
record struct Spot(Vec3 At, Vec3 Normal, Vec3 Flat, int Thing);

// Right and Up go from the middle of the picture to its edges.
record struct View(Vec3 Eye, Vec3 Forward, Vec3 Right, Vec3 Up)
{
    public Ray RayAt(Vec2 uv) => Ray.Toward(Eye, Forward + Right * (uv.X * 2 - 1) + Up * (1 - uv.Y * 2));
}

// Which rays the pixels send.
record struct Sent(bool IsShadow, bool IsReflection);

class Raytrace29 : IGame
{
    const float Fov = 0.9f;
    // So far from a triangle a ray begins. Nearer, it can meet the one that it starts from.
    const float Apart = 0.002f;
    const float Around = 0.25f;

    // The direction toward the sun
    static readonly Vec3 Sun = new Vec3(0.5f, 0.8f, -0.45f).Normalize();

    int detail = 32;
    bool isTraced = false;
    bool isRefit = false;
    bool isStill = false;
    bool isTimed = false;
    Sent sent = new Sent(true, true);

    float time = 0;
    List<string> times = [];

    public void Init()
    {
        foreach (var word in App.Args())
        {
            switch (word)
            {
                case "trace": isTraced = true; break;
                case "refit": isRefit = true; break;
                case "still": isStill = true; break;
                case "times": isTimed = true; break;
                case "no-shadow": sent = sent with { IsShadow = false }; break;
                case "no-reflection": sent = sent with { IsReflection = false }; break;
                default:
                    if (word.Cut("=") is { } setting && setting.Before == "detail" && setting.After.ToIntOrNull() is { } number) detail = Math.Max(number, 1);
                    else Console.WriteLine($"unknown word: {word}");
                    break;
            }
        }
    }

    public void Frame(float dt)
    {
        if (!isStill) time += dt;
        if (Input.KeyPressed(Key.Space)) isTraced = !isTraced;
        if (isTimed) TellTimes();

        var triangles = Gpu.Fill("triangles", Scene.Count(detail), i => Scene.TriangleAt(i, detail, time));
        // As long as the time does not go into a list, it is made once
        var shape = isRefit ? Gpu.Fill("triangles at the start", Scene.Count(detail), i => Scene.TriangleAt(i, detail, 0)) : triangles;
        var tree = Trees.Of("tree", triangles, shape, Scene.Low, Scene.High);

        var (width, height) = Gfx.Size();
        var eye = new Vec3(5.5f, 3.2f, -8.5f);
        var target = new Vec3(0, 0.7f, 0);
        var forward = (target - eye).Normalize();
        var right = Vec3.Up.Cross(forward).Normalize();
        var tall = Math.Tan(Fov / 2);
        var aspect = (float)width / height;
        var view = new View(eye, forward, right * (tall * aspect), forward.Cross(right) * tall);

        // The number of the triangle that each pixel shows, and 1 more, because where there is none the texture has 0
        var seen = Assets.RenderTarget("seen", width, height, GfxPixelFormat.R32f, GfxFilter.Nearest);
        if (isTraced) Fill.Paint(seen, Gpu.Pixels<Vec2, Color>(uv => new Color(Rays.Hit(tree, view.RayAt(uv)) + 1, 0, 0)));
        else
        {
            var toScreen = Mat4.PerspectiveLh(Fov, aspect, 0.05f, 60) * Mat4.LookAtLh(eye, target, Vec3.Up);
            var depth = Assets.RenderTarget("depth", width, height, GfxPixelFormat.Depth32f, GfxFilter.Nearest);
            Gfx.BeginPass(new PassOptions { Target = seen, DepthTarget = depth, ClearColor = Color.Clear });
            Gpu.Draw(triangles.Most * 3, (i, k) => CornerOf(triangles.At(i / 3), i, toScreen), triangle => new Color(triangle + 1, 0, 0),
                new DrawOptions { Cull = GfxCull.None });
            Gfx.EndPass();
        }
        Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Shown(triangles, tree, (int)Gpu.Sample(seen, uv).R - 1, view.RayAt(uv), sent)));
    }

    // One line for each frame: how many milliseconds the GPU took for each Fill (dispatch) and each pass, in their order.
    void TellTimes()
    {
        Sys.ProfileLines(App.Self, true);
        foreach (var pass in Sys.TakeGpuPasses(App.Self))
        {
            times.Add($"{pass.Target} {(pass.Seconds ?? 0) * 1000:F3}");
            if (pass.Target != "main") continue;
            Console.WriteLine($"gpu: {times.Join(", ")}");
            times = [];
        }
    }

    // ---- What the GPU runs: for each corner of the triangles, and for each pixel

    static Corner<int> CornerOf(Triangle t, int corner, Mat4 toScreen)
    {
        var at = (corner % 3) switch { 0 => t.A.At, 1 => t.B.At, _ => t.C.At };
        return new Corner<int>(toScreen * Vec4.FromVec3(at, 1), corner / 3);
    }

    static Color Shown(GpuList<Triangle> triangles, Tree tree, int triangle, Ray ray, Sent sent)
    {
        if (triangle < 0) return ToScreen(Scene.Sky(ray.Dir));
        var spot = SpotOf(triangles.At(triangle), ray);
        var from = spot.At + spot.Flat * Apart;
        var isDark = sent.IsShadow && Rays.IsBlocked(tree, new Ray(from, Sun));
        var color = Lit(spot, isDark ? 0 : 1);
        if (!sent.IsReflection) return ToScreen(color);
        var mirrored = Mirrored(triangles, tree, new Ray(from, ray.Dir.Reflect(spot.Normal)));
        return ToScreen(color.Lerp(mirrored, Scene.MirrorOf(spot.Thing)));
    }

    // What is in a mirror has no shadows on it: that would take a third ray.
    static Vec3 Mirrored(GpuList<Triangle> triangles, Tree tree, Ray ray)
    {
        var hit = Rays.Hit(tree, ray);
        return hit < 0 ? Scene.Sky(ray.Dir) : Lit(SpotOf(triangles.At(hit), ray), 1);
    }

    static Spot SpotOf(Triangle t, Ray ray)
    {
        var (toB, toC) = (t.B.At - t.A.At, t.C.At - t.A.At);
        var crossing = Crossing.Of(ray, t.A.At, toB, toC);
        var flat = toB.Cross(toC).Normalize();
        var normal = (t.A.Normal + (t.B.Normal - t.A.Normal) * crossing.B + (t.C.Normal - t.A.Normal) * crossing.C).Normalize();
        return new Spot(ray.Origin + ray.Dir * crossing.Far, Toward(ray, normal), Toward(ray, flat), t.Thing);
    }

    static Vec3 Toward(Ray ray, Vec3 normal) => normal.Dot(ray.Dir) > 0 ? -normal : normal;

    static Vec3 Lit(Spot spot, float sun) =>
        Scene.ColorOf(spot.Thing, spot.At) * (Math.Max(spot.Normal.Dot(Sun), 0) * sun * 0.9f + Around);

    static Color ToScreen(Vec3 linear) => new Color(Math.Pow(linear.X, 1 / 2.2f), Math.Pow(linear.Y, 1 / 2.2f), Math.Pow(linear.Z, 1 / 2.2f));
}
