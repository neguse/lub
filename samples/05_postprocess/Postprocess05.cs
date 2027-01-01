// Two passes: a triangle is drawn into a texture, and the whole screen is painted with a function that reads that texture.
// Run: lub samples/05_postprocess/Postprocess05.csproj
using Lub;
using Lubx;

record struct Vertex(Vec3 Position, Color Color);

class Postprocess05 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.7f, 0), new Color(1, 0, 0)),
        new Vertex(new Vec3(-0.7f, -0.7f, 0), new Color(0, 1, 0)),
        new Vertex(new Vec3(0.7f, -0.7f, 0), new Color(0, 0, 1)),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        var scene = Assets.RenderTarget("rt_scene", 256, 256, GfxPixelFormat.Rgba8);
        Gfx.BeginPass(new PassOptions { Target = scene, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gpu.Draw(3, (i, k) => Corner(Triangle[i]), color => color, new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        // A pass of its own. The function runs for every pixel of the screen, and Gpu.Pixels makes a value of it that Fill.Paint can take.
        Fill.Paint(Gfx.MainTex, Gpu.Pixels<Vec2, Color>(uv => Post(scene, uv)));
    }

    static Corner<Color> Corner(Vertex vertex) => new Corner<Color>(Vec4.FromVec3(vertex.Position, 1), vertex.Color);

    // The colors inverted, and darker toward the edges. uv is the place on the screen: (0, 0) is its upper left corner, (1, 1) the lower right.
    static Color Post(TextureRef scene, Vec2 uv)
    {
        var color = Gpu.Sample(scene, uv);
        var fromMiddle = uv - Vec2.Splat(0.5f);
        var light = 1 - MathUtil.Saturate(fromMiddle.Dot(fromMiddle) * 1.8f);
        return new Color((1 - color.R) * light, (1 - color.G) * light, (1 - color.B) * light);
    }
}
