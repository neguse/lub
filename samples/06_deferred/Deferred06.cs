// One pass writes two textures at once, as deferred lighting needs it (the G-buffer), and two more show them side by side.
// Run: lub samples/06_deferred/Deferred06.csproj
using Lub;
using Lubx;

// What a pixel writes: First goes to the Target of the pass, and Second to the first of its ExtraTargets
record struct Surface(Color First, Color Second);

record struct Vertex(Vec3 Position, Surface Surface);

class Deferred06 : IGame
{
    const int Size = 256;

    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.7f, 0), new Surface(new Color(1, 0, 0), new Color(0, 1, 1))),
        new Vertex(new Vec3(-0.7f, -0.7f, 0), new Surface(new Color(0, 1, 0), new Color(1, 0, 1))),
        new Vertex(new Vec3(0.7f, -0.7f, 0), new Surface(new Color(0, 0, 1), new Color(1, 1, 0))),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        var first = Assets.RenderTarget("gbuf0", Size, Size, GfxPixelFormat.Rgba8);
        var second = Assets.RenderTarget("gbuf1", Size, Size, GfxPixelFormat.Rgba8);

        Gfx.BeginPass(new PassOptions
        {
            Target = first,
            ClearColor = new Color(0.1f, 0.1f, 0.15f),
            ExtraTargets = [new ColorTarget(second, new Color(0.15f, 0.1f, 0.1f))],
        });
        // The pixels of Gpu.Draw answer one color. To answer a record, the two functions are made values, and Gpu.DrawWith takes them.
        Gpu.DrawWith(3, Gpu.Corners((i, k) => Corner(Triangle[i])), Gpu.Pixels<Surface, Surface>(surface => surface),
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        // The left half of the screen, and the right one: x, y, width and height, where the whole is 1 wide and 1 high
        Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Gpu.Sample(first, uv)), new Vec4(0, 0, 0.5f, 1));
        Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Gpu.Sample(second, uv)), new Vec4(0.5f, 0, 0.5f, 1));
    }

    static Corner<Surface> Corner(Vertex vertex) => new Corner<Surface>(Vec4.FromVec3(vertex.Position, 1), vertex.Surface);
}
