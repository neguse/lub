// One pass writes two textures at once, as deferred lighting needs it (the G-buffer), and a second pass shows them side by side.
// Run: lub samples/06_deferred/Deferred06.csproj
using Lub;
using Lubx;

// The same as V in data/06_gbuffer.vs.slang. Color0 goes to the first texture, Color1 to the second.
record struct Vertex(Vec3 Position, float Pad, Color Color0, Color Color1);

class Deferred06 : IGame
{
    const int Size = 256;

    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.7f, 0), 0, new Color(1, 0, 0), new Color(0, 1, 1)),
        new Vertex(new Vec3(-0.7f, -0.7f, 0), 0, new Color(0, 1, 0), new Color(1, 0, 1)),
        new Vertex(new Vec3(0.7f, -0.7f, 0), 0, new Color(0, 0, 1), new Color(1, 1, 0)),
    ];

    // Runs a shader for every pixel of a target
    Fill view = new Fill { Key = "view_shader", Path = "data/06_view.fs.slang" };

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
        Gfx.Draw(write, 3, [new Binding("verts", triangle)], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        // The left half of the screen, and the right one: x, y, width and height, where the whole is 1 wide and 1 high
        view.Draw(Gfx.MainTex, [new Binding("gbuf", first)], new Vec4(0, 0, 0.5f, 1));
        view.Draw(Gfx.MainTex, [new Binding("gbuf", second)], new Vec4(0.5f, 0, 0.5f, 1));
    }
}
