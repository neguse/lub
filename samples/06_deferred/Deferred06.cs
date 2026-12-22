// One pass writes two textures at once, as deferred lighting needs it (the G-buffer), and a second pass shows them side by side.
// Run: lub samples/06_deferred/Deferred06.csproj
using Lub;
using Lubx;

// The same as V in data/06_gbuffer.vs.slang. Color0 goes to the first texture, Color1 to the second.
record struct Vertex(Vec3 Position, float Pad, Color Color0, Color Color1);

// The same as V in data/06_view.vs.slang
record struct ScreenVertex(Vec2 Position, Vec2 Uv);

class Deferred06 : IGame
{
    const int Size = 256;

    static readonly DrawOptions Flat = new DrawOptions { Depth = false, Cull = GfxCull.None };

    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.7f, 0), 0, new Color(1, 0, 0), new Color(0, 1, 1)),
        new Vertex(new Vec3(-0.7f, -0.7f, 0), 0, new Color(0, 1, 0), new Color(1, 0, 1)),
        new Vertex(new Vec3(0.7f, -0.7f, 0), 0, new Color(0, 0, 1), new Color(1, 1, 0)),
    ];

    // Two triangles that cover the screen. As in 05_postprocess, they show a texture upside down.
    static readonly List<ScreenVertex> Screen = [
        new ScreenVertex(new Vec2(-1, -1), new Vec2(0, 0)),
        new ScreenVertex(new Vec2(1, -1), new Vec2(1, 0)),
        new ScreenVertex(new Vec2(1, 1), new Vec2(1, 1)),
        new ScreenVertex(new Vec2(-1, -1), new Vec2(0, 0)),
        new ScreenVertex(new Vec2(1, 1), new Vec2(1, 1)),
        new ScreenVertex(new Vec2(-1, 1), new Vec2(0, 1)),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        var first = Assets.RenderTarget("gbuf0", Size, Size, GfxPixelFormat.Rgba8);
        var second = Assets.RenderTarget("gbuf1", Size, Size, GfxPixelFormat.Rgba8);

        // The shader writes SV_Target0 to Target and SV_Target1 to the first of ExtraTargets
        if (Assets.Shader("gbuf_shader", "data/06_gbuffer.vs.slang", "data/06_gbuffer.fs.slang") is not { } write) return;
        var triangle = Gfx.UseBuffer("gbuf_verts", Triangle, 1);
        Gfx.BeginPass(new PassOptions
        {
            Target = first,
            ClearColor = new Color(0.1f, 0.1f, 0.15f),
            ExtraTargets = [new ColorTarget(second, new Color(0.15f, 0.1f, 0.1f))],
        });
        Gfx.Draw(write, 3, [new Binding("verts", triangle)], Flat);
        Gfx.EndPass();

        if (Assets.Shader("view_shader", "data/06_view.vs.slang", "data/06_view.fs.slang") is not { } view) return;
        var screen = Gfx.UseBuffer("view_verts", Screen, 1);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Show(view, screen, first, -0.5f);
        Show(view, screen, second, 0.5f);
        Gfx.EndPass();
    }

    // Draws a texture over half of the screen. `middle` is where the half has its middle, from -1 (left) to 1 (right).
    static void Show(ShaderRef view, BufferRef screen, TextureRef texture, float middle)
    {
        // The shader scales a corner with x and y and moves it by z and w
        var transform = new Vec4(0.5f, 1, middle, 0);
        Gfx.Draw(view, 6,
            [new Binding("verts", screen), new Binding("gbuf", texture), new Binding("transform", transform)], Flat);
    }
}
