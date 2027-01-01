// Textures that are not made of ordinary colors: with one or two channels of floats, with a depth texture beside them,
// and written by a compute shader.
// Five panels on the screen show what is in them.
// The compute shader is a file of Slang (data/15_storage.cs.slang). Everything else is drawn with functions.
// Run: lub samples/15_render_primitives/RenderPrimitives15.csproj
using Lub;
using Lubx;

class RenderPrimitives15 : IGame
{
    const int PanelWidth = 160;
    const int PanelHeight = 90;

    static readonly DrawOptions Flat = new DrawOptions { Depth = false, Cull = GfxCull.None };

    // x and y on the screen, and the depth
    static readonly List<Vec3> Triangle = [new Vec3(-0.75f, -0.70f, 0.25f), new Vec3(0.85f, -0.65f, 0.75f), new Vec3(-0.10f, 0.82f, 0.55f)];

    // The corners of the two triangles of a panel
    static readonly List<Vec2> Square = [new Vec2(-1, -1), new Vec2(1, -1), new Vec2(1, 1), new Vec2(-1, -1), new Vec2(1, 1), new Vec2(-1, 1)];

    float time = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
    }

    public void Frame(float dt)
    {
        time += dt;

        if (Assets.ComputeShader("rp15_compute_tex", "data/15_storage.cs.slang") is not { } paint) return;

        var red = Target("rp15_r16f", GfxPixelFormat.R16f);
        var redGreen = Target("rp15_rg16f", GfxPixelFormat.Rg16f);
        var redFull = Target("rp15_r32f", GfxPixelFormat.R32f);
        var depthColor = Target("rp15_depth_color", GfxPixelFormat.Rgba8);
        var depth = Target("rp15_depth", GfxPixelFormat.Depth32f);
        // Storage: a compute shader may write it
        var painted = Gfx.UseTextureEmpty("rp15_storage", PanelWidth, PanelHeight, GfxPixelFormat.Rgba32f,
            new TextureOptions { Target = true, Storage = true, Wrap = GfxWrap.Clamp });

        // The channels that a format does not have are dropped
        Fill.Paint(red, Gpu.Pixels<Vec2, Color>(uv => new Color(0.25f, 0, 0)));
        Fill.Paint(redGreen, Gpu.Pixels<Vec2, Color>(uv => new Color(0.1f, 0.85f, 0)));
        Fill.Paint(redFull, Gpu.Pixels<Vec2, Color>(uv => new Color(0.85f, 0, 0)));

        // The corners pass on their depth, and the pixels show it as a gray
        Gfx.BeginPass(new PassOptions { Target = depthColor, DepthTarget = depth, ClearColor = new Color(0.02f, 0.02f, 0.04f) });
        Gpu.Draw(3, (i, k) => new Corner<float>(Vec4.FromVec3(Triangle[i], 1), Triangle[i].Z), gray => new Color(gray, gray, gray), new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();

        // The shader works on tiles of 8 x 8 pixels, so this is rounded up
        Gfx.Dispatch(paint, (PanelWidth + 7) / 8, (PanelHeight + 7) / 8, 1,
            [new Binding("dst", painted), new Binding("params", new Vec4(PanelWidth, PanelHeight, time * 0.6f, 0))]);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.025f, 0.03f, 0.04f) });
        DrawPanel(red, new Vec2(-0.66f, 0.47f), new Color(1, 0.35f, 0.25f));
        DrawPanel(redGreen, new Vec2(0, 0.47f), new Color(0.35f, 1, 0.55f));
        DrawPanel(redFull, new Vec2(0.66f, 0.47f), new Color(0.55f, 0.72f, 1));
        DrawPanel(depthColor, new Vec2(-0.34f, -0.48f), new Color(0.8f, 0.9f, 1));
        DrawPanel(painted, new Vec2(0.34f, -0.48f), Color.White);
        Gfx.EndPass();
    }

    static TextureRef Target(string key, GfxPixelFormat format) =>
        Assets.RenderTarget(key, PanelWidth, PanelHeight, format, GfxFilter.Nearest);

    // Draws a texture around a point of the screen, with its colors multiplied by the tint
    static void DrawPanel(TextureRef texture, Vec2 center, Color tint) =>
        Gpu.Draw(Square.Count, (i, k) => PanelCorner(Square[i], center), uv => Tinted(Gpu.Sample(texture, uv), tint), Flat);

    // The first row of a texture is at the top
    static Corner<Vec2> PanelCorner(Vec2 corner, Vec2 center)
    {
        var at = center + corner * new Vec2(0.29f, 0.42f);
        return new Corner<Vec2>(new Vec4(at.X, at.Y, 0, 1), new Vec2(corner.X + 1, 1 - corner.Y) * 0.5f);
    }

    static Color Tinted(Color color, Color tint) => new Color(color.R * tint.R, color.G * tint.G, color.B * tint.B);
}
