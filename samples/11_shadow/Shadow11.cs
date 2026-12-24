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
        var things = Things(time);
        var casters = Mesh.PartsMesh(things);
        var everything = Mesh.PartsMesh([.. Floor(), .. things]);

        var light = LightView();

        Gfx.BeginPass(new PassOptions { Target = shadowMap, DepthTarget = shadowDepth, ClearColor = Color.White });
        Gfx.Draw(depth, casters.Indices.Count, [.. Buffers(casters), new Binding("light_mvp", light)],
            new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.09f, 0.12f, 0.15f) });
        Gfx.Draw(lit, everything.Indices.Count,
            [
                .. Buffers(everything),
                new Binding("shadow_map", shadowMap),
                new Binding("mvp", CameraView(time)),
                new Binding("light_mvp", light),
            ],
            new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();
    }

    // Sends a mesh for this frame only: its corners, and which three of them make each triangle
    static List<Binding> Buffers(MeshData mesh) =>
    [
        new Binding("verts", Gfx.FrameData(Mesh.Interleave(mesh, MeshLayout.PositionNormalColor))),
        new Binding("indices", Gfx.FrameIndices(mesh.Indices)),
    ];

    // The camera sways a little
    static Mat4 CameraView(float time)
    {
        var eye = new Vec3(2 + Math.Sin(time * 0.25f) * 0.12f, 1.35f, -2.85f);
        return Mat4.PerspectiveLh(MathUtil.Radians(52), 16f / 9, 0.1f, 40) * Mat4.LookAtLh(eye, new Vec3(0.05f, 0.34f, 0.12f), Vec3.Up);
    }

    // The light shines from one direction, so it sees without perspective
    static Mat4 LightView() =>
        Mat4.OrthoLh(3.4f, 3.4f, 0.1f, 7) * Mat4.LookAtLh(new Vec3(-2, 3.3f, -1.5f), new Vec3(0.08f, 0.24f, 0.08f), Vec3.Up);

    static List<MeshPart> Things(float time)
    {
        var ball = new Vec3(
            0.62f + Math.Cos(time * 1.1f) * 0.20f,
            0.58f + Math.Sin(time * 1.7f) * 0.08f,
            -0.18f + Math.Sin(time * 0.8f) * 0.22f);
        return [
            Shapes.Box(new Vec3(-0.05f, 0.12f, 0.48f), new Vec3(0.44f, 0.12f, 0.17f), new Color(0.95f, 0.76f, 0.38f)),
            Shapes.Box(new Vec3(-0.58f, 0.52f + Math.Sin(time * 1.4f) * 0.07f, -0.12f), Vec3.Splat(0.21f), new Color(0.18f, 0.72f, 0.78f)),
            Shapes.Sphere(ball, 0.22f, new Color(0.95f, 0.28f, 0.34f)),
            Shapes.Box(new Vec3(0.92f, 0.34f, 0.36f), new Vec3(0.09f, 0.34f, 0.09f), new Color(0.48f, 0.39f, 0.86f)),
        ];
    }

    // A slab with thin lines on it, every 0.48
    static List<MeshPart> Floor()
    {
        List<MeshPart> parts = [Rectangle(-2.3f, 2.3f, -1.55f, 1.75f, 0, new Color(0.50f, 0.55f, 0.50f))];
        var line = new Color(0.38f, 0.42f, 0.39f);
        for (var i = -4; i <= 4; i++) parts.Add(Rectangle(i * 0.48f - 0.005f, i * 0.48f + 0.005f, -1.55f, 1.75f, 0.003f, line));
        for (var i = -3; i <= 3; i++) parts.Add(Rectangle(-2.3f, 2.3f, i * 0.48f - 0.005f, i * 0.48f + 0.005f, 0.003f, line));
        return parts;
    }

    // Lies flat at the height y
    static MeshPart Rectangle(float left, float right, float front, float back, float y, Color color) =>
        Shapes.Quad(
            new Vec3(left, y, front), new Vec3(right, y, front), new Vec3(right, y, back), new Vec3(left, y, back),
            Vec3.Up, color);
}
