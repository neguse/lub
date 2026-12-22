// Textures that are not made of ordinary colors: with one or two channels of floats, with a depth texture beside them,
// and written by a compute shader.
// Five panels on the screen show what is in them.
// Run: lub samples/15_render_primitives/RenderPrimitives15.csproj
using Lub;
using Lubx;

// The same as V in data/15_quad.vs.slang and data/15_present.vs.slang
record struct PanelVertex(Vec2 Position, Vec2 Uv);

// The same as V in data/15_depth_scene.vs.slang
record struct DepthVertex(Vec2 Position, float Depth, float Pad);

class RenderPrimitives15 : IGame
{
    const int PanelWidth = 160;
    const int PanelHeight = 90;

    static readonly DrawOptions Flat = new DrawOptions { Depth = false, Cull = GfxCull.None };

    // Two triangles that cover everything. The first row of a texture is at the top.
    static readonly List<PanelVertex> Quad = [
        new PanelVertex(new Vec2(-1, -1), new Vec2(0, 1)),
        new PanelVertex(new Vec2(1, -1), new Vec2(1, 1)),
        new PanelVertex(new Vec2(1, 1), new Vec2(1, 0)),
        new PanelVertex(new Vec2(-1, -1), new Vec2(0, 1)),
        new PanelVertex(new Vec2(1, 1), new Vec2(1, 0)),
        new PanelVertex(new Vec2(-1, 1), new Vec2(0, 0)),
    ];

    static readonly List<DepthVertex> Triangle = [
        new DepthVertex(new Vec2(-0.75f, -0.70f), 0.25f, 0),
        new DepthVertex(new Vec2(0.85f, -0.65f), 0.75f, 0),
        new DepthVertex(new Vec2(-0.10f, 0.82f), 0.55f, 0),
    ];

    float time = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
    }

    public void Frame(float dt)
    {
        time += dt;

        if (Assets.Shader("rp15_fill", "data/15_quad.vs.slang", "data/15_fill.fs.slang") is not { } fill) return;
        if (Assets.Shader("rp15_depth_scene", "data/15_depth_scene.vs.slang", "data/15_depth_scene.fs.slang")
            is not { } depthScene) return;
        if (Assets.Shader("rp15_present", "data/15_present.vs.slang", "data/15_present.fs.slang") is not { } present) return;
        var source = Io.LoadText("data/15_storage.cs.slang");
        if (source.Text is not { } text) return;
        var paint = Gfx.UseComputeShader("rp15_compute_tex", text, source.Version);

        var quad = Gfx.UseBuffer("rp15_quad", Quad, 1);
        var triangle = Gfx.UseBuffer("rp15_tri", Triangle, 1);

        var red = Target("rp15_r16f", GfxPixelFormat.R16f);
        var redGreen = Target("rp15_rg16f", GfxPixelFormat.Rg16f);
        var redFull = Target("rp15_r32f", GfxPixelFormat.R32f);
        var depthColor = Target("rp15_depth_color", GfxPixelFormat.Rgba8);
        var depth = Target("rp15_depth", GfxPixelFormat.Depth32f);
        // Storage: a compute shader may write it
        var painted = Gfx.UseTextureEmpty("rp15_storage", PanelWidth, PanelHeight, GfxPixelFormat.Rgba32f,
            new TextureOptions { Target = true, Storage = true, Wrap = GfxWrap.Clamp });

        // The channels that a format does not have are dropped
        Fill(red, fill, quad, new Color(0.25f, 0, 0));
        Fill(redGreen, fill, quad, new Color(0.1f, 0.85f, 0));
        Fill(redFull, fill, quad, new Color(0.85f, 0, 0));

        // The shader draws the depth as a gray
        Gfx.BeginPass(new PassOptions { Target = depthColor, DepthTarget = depth, ClearColor = new Color(0.02f, 0.02f, 0.04f) });
        Gfx.Draw(depthScene, 3, [new Binding("verts", triangle)], new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();

        // The shader works on tiles of 8 x 8 pixels, so this is rounded up
        Gfx.Dispatch(paint, (PanelWidth + 7) / 8, (PanelHeight + 7) / 8, 1,
            [new Binding("dst", painted), new Binding("params", new Vec4(PanelWidth, PanelHeight, time * 0.6f, 0))]);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.025f, 0.03f, 0.04f) });
        DrawPanel(present, quad, red, new Vec2(-0.66f, 0.47f), new Color(1, 0.35f, 0.25f));
        DrawPanel(present, quad, redGreen, new Vec2(0, 0.47f), new Color(0.35f, 1, 0.55f));
        DrawPanel(present, quad, redFull, new Vec2(0.66f, 0.47f), new Color(0.55f, 0.72f, 1));
        DrawPanel(present, quad, depthColor, new Vec2(-0.34f, -0.48f), new Color(0.8f, 0.9f, 1));
        DrawPanel(present, quad, painted, new Vec2(0.34f, -0.48f), Color.White);
        Gfx.EndPass();
    }

    static TextureRef Target(string key, GfxPixelFormat format) =>
        Assets.RenderTarget(key, PanelWidth, PanelHeight, format, GfxFilter.Nearest);

    static void Fill(TextureRef target, ShaderRef shader, BufferRef quad, Color color)
    {
        Gfx.BeginPass(new PassOptions { Target = target });
        Gfx.Draw(shader, 6, [new Binding("verts", quad), new Binding("fill", color)], Flat);
        Gfx.EndPass();
    }

    // Draws a texture around a point of the screen, with its colors multiplied by the tint
    static void DrawPanel(ShaderRef shader, BufferRef quad, TextureRef texture, Vec2 center, Color tint)
    {
        Gfx.Draw(shader, 6,
            [
                new Binding("verts", quad),
                new Binding("scene", texture),
                new Binding("transform", new Vec4(0.29f, 0.42f, center.X, center.Y)),
                new Binding("tint", tint),
                // x = 1 would show only the first channel, as a gray
                new Binding("mode", Vec4.Zero),
            ],
            Flat);
    }
}
