// Shadows: the first pass draws how far away everything is from the light.
// The second asks for each pixel whether something else is nearer to the light.
// The functions at the end run on the GPU: save a change in one of them, and the next frame is drawn with it.
// Run: lub samples/11_shadow/Shadow11.csproj
using Lub;
using Lubx;

// What a corner passes on to its pixels. ToLight is where the light sees the place.
record struct Seen(Vec3 Normal, Vec3 Color, Vec4 ToLight);

class Shadow11 : IGame
{
    const int ShadowSize = 1024;
    // How much nearer to the light something else has to be to throw a shadow. Without this, a surface would throw one on itself.
    const float Bias = 0.0045f;
    // How much of the light is left in the shadow
    const float InShadow = 0.48f;

    // The direction toward the light
    static readonly Vec3 Sun = new Vec3(-0.48f, 1, -0.32f).Normalize();

    static readonly DrawOptions BothSides = new DrawOptions { Cull = GfxCull.None };

    float time = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        time += dt;

        // The distance is packed into the color. The depth texture only sorts what is in front.
        var shadowMap = Assets.RenderTarget("shadow_map", ShadowSize, ShadowSize, GfxPixelFormat.Rgba8, GfxFilter.Nearest);
        var shadowDepth = Assets.RenderTarget("shadow_depth", ShadowSize, ShadowSize, GfxPixelFormat.Depth16, GfxFilter.Nearest);

        // Only the things throw shadows, not the floor
        var things = Things(time);
        var casters = Mesh.PartsMesh(things);
        var everything = Mesh.PartsMesh([.. Floor(), .. things]);

        var toLight = LightView();
        var toScreen = CameraView(time);

        Gfx.BeginPass(new PassOptions { Target = shadowMap, DepthTarget = shadowDepth, ClearColor = Color.White });
        Gpu.Draw(casters.Indices.Count, (i, k) => Cast(casters, i, toLight), depth => Packed(depth), BothSides);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.09f, 0.12f, 0.15f) });
        Gpu.Draw(everything.Indices.Count, (i, k) => Show(everything, i, toScreen, toLight), seen => Lit(seen, shadowMap), BothSides);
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

    // --- What the GPU runs: for each corner of the triangles, and for each pixel between them ---

    // Where the light sees a corner, and how far away that is for it.
    static Corner<float> Cast(MeshData mesh, int corner, Mat4 toLight)
    {
        var at = toLight * Vec4.FromVec3(mesh.Positions[mesh.Indices[corner]], 1);
        return new Corner<float>(at, at.Z / at.W);
    }

    // The colors of the shadow map keep 8 bits of each number, so the depth is spread over three of them.
    static Color? Packed(float depth)
    {
        var v = MathUtil.Saturate(depth);
        var (high, middle, low) = (Fraction(v), Fraction(v * 255), Fraction(v * 65025));
        return new Color(high - middle / 255, middle - low / 255, low);
    }

    static float Unpacked(Color packed) => packed.R + packed.G / 255 + packed.B / 65025;

    static float Fraction(float x) => x - Math.Floor(x);

    static Corner<Seen> Show(MeshData mesh, int corner, Mat4 toScreen, Mat4 toLight)
    {
        var vertex = mesh.Indices[corner];
        var at = Vec4.FromVec3(mesh.Positions[vertex], 1);
        return new Corner<Seen>(toScreen * at, new Seen(mesh.Normals[vertex], mesh.Colors[vertex], toLight * at));
    }

    static Color? Lit(Seen seen, TextureRef shadowMap)
    {
        var normal = seen.Normal.Normalize();
        var direct = MathUtil.Saturate(normal.Dot(Sun)) * 0.88f;
        // What faces up gets a little more of the light from around
        var around = 0.22f + 0.18f * MathUtil.Saturate(normal.Y);
        var color = seen.Color * (around + direct) * Sunlit(seen.ToLight, shadowMap);
        return new Color(color.X, color.Y, color.Z);
    }

    // How much of the light arrives: the place in the shadow map and the eight around it, each of them in the light or not.
    static float Sunlit(Vec4 toLight, TextureRef shadowMap)
    {
        var at = toLight.Xyz() / toLight.W;
        // y goes up in what the light sees and down in the texture
        var uv = new Vec2(at.X, -at.Y) * 0.5f + Vec2.Splat(0.5f);
        if (uv.X < 0 || uv.X > 1 || uv.Y < 0 || uv.Y > 1 || at.Z < 0 || at.Z > 1) return 1;
        var light = 0f;
        for (var y = -1; y <= 1; y++)
        {
            for (var x = -1; x <= 1; x++)
            {
                var nearest = Unpacked(Gpu.Sample(shadowMap, uv + new Vec2(x, y) / ShadowSize));
                light += at.Z - Bias <= nearest ? 1 : InShadow;
            }
        }
        return light / 9;
    }
}
