// Shadows: the first pass draws how far away everything is from the light.
// The second asks for each pixel whether something else is nearer to the light.
// Run: lub samples/11_shadow/Shadow11.csproj
using Lub;
using Lubx;

class Shadow11 : IGame
{
    const int ShadowSize = 1024;

    float time = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        time += dt;

        if (Assets.Shader("shadow_depth_shader", "data/11_shadow_depth.vs.slang", "data/11_shadow_depth.fs.slang")
            is not { } depth) return;
        if (Assets.Shader("shadow_scene_shader", "data/11_shadow_scene.vs.slang", "data/11_shadow_scene.fs.slang")
            is not { } lit) return;

        // The distance is packed into the color. The depth texture only sorts what is in front.
        var shadowMap = Assets.RenderTarget("shadow_map", ShadowSize, ShadowSize, GfxPixelFormat.Rgba8, GfxFilter.Nearest);
        var shadowDepth = Assets.RenderTarget("shadow_depth", ShadowSize, ShadowSize, GfxPixelFormat.Depth16, GfxFilter.Nearest);

        // Only the things throw shadows, not the floor
        List<float> things = [];
        AddThings(things, time);
        List<float> floor = [];
        AddFloor(floor);
        List<float> all = [.. floor, .. things];
        var thingVertices = Gfx.FrameData(things);
        var allVertices = Gfx.FrameData(all);

        var light = LightView();

        Gfx.BeginPass(new PassOptions { Target = shadowMap, DepthTarget = shadowDepth, ClearColor = Color.White });
        Gfx.Draw(depth, things.Count / Shapes.Stride, [new Binding("verts", thingVertices), new Binding("light_mvp", light)],
            new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.09f, 0.12f, 0.15f) });
        Gfx.Draw(lit, all.Count / Shapes.Stride,
            [
                new Binding("verts", allVertices),
                new Binding("shadow_map", shadowMap),
                new Binding("mvp", CameraView(time)),
                new Binding("light_mvp", light),
            ],
            new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();
    }

    // The camera sways a little
    static Mat4 CameraView(float time)
    {
        var eye = new Vec3(2 + Math.Sin(time * 0.25f) * 0.12f, 1.35f, -2.85f);
        return Mat4.PerspectiveLh(MathUtil.Radians(52), 16f / 9, 0.1f, 40) * Mat4.LookAtLh(eye, new Vec3(0.05f, 0.34f, 0.12f), Vec3.Up);
    }

    // The light shines from one direction, so it sees without perspective
    static Mat4 LightView() =>
        Mat4.OrthoLh(3.4f, 3.4f, 0.1f, 7) * Mat4.LookAtLh(new Vec3(-2, 3.3f, -1.5f), new Vec3(0.08f, 0.24f, 0.08f), Vec3.Up);

    static void AddThings(List<float> vertices, float time)
    {
        var yellow = new Color(0.95f, 0.76f, 0.38f);
        var blue = new Color(0.18f, 0.72f, 0.78f);
        var red = new Color(0.95f, 0.28f, 0.34f);
        var purple = new Color(0.48f, 0.39f, 0.86f);
        Shapes.Box(vertices, -0.05f, 0.12f, 0.48f, 0.88f, 0.24f, 0.34f, yellow);
        Shapes.Box(vertices, -0.58f, 0.52f + Math.Sin(time * 1.4f) * 0.07f, -0.12f, 0.42f, 0.42f, 0.42f, blue);
        Shapes.Sphere(vertices,
            0.62f + Math.Cos(time * 1.1f) * 0.20f,
            0.58f + Math.Sin(time * 1.7f) * 0.08f,
            -0.18f + Math.Sin(time * 0.8f) * 0.22f,
            0.22f, red);
        Shapes.Box(vertices, 0.92f, 0.34f, 0.36f, 0.18f, 0.68f, 0.18f, purple);
    }

    // A slab with thin lines on it, every 0.48
    static void AddFloor(List<float> vertices)
    {
        AddRectangle(vertices, -2.3f, 2.3f, -1.55f, 1.75f, 0, new Color(0.50f, 0.55f, 0.50f));

        var line = new Color(0.38f, 0.42f, 0.39f);
        for (var i = -4; i <= 4; i++)
        {
            var x = i * 0.48f;
            AddRectangle(vertices, x - 0.005f, x + 0.005f, -1.55f, 1.75f, 0.003f, line);
        }
        for (var i = -3; i <= 3; i++)
        {
            var z = i * 0.48f;
            AddRectangle(vertices, -2.3f, 2.3f, z - 0.005f, z + 0.005f, 0.003f, line);
        }
    }

    // Lies flat at the height y
    static void AddRectangle(List<float> vertices, float left, float right, float front, float back, float y, Color color) =>
        Shapes.Quad(vertices,
            new Vec3(left, y, front), new Vec3(right, y, front), new Vec3(right, y, back), new Vec3(left, y, back),
            Vec3.Up, color);
}
