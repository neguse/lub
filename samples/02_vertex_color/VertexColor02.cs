// A triangle with a color at each corner. The GPU blends them in between.
// Run: lub samples/02_vertex_color/VertexColor02.csproj
using Lub;

record struct Vertex(Vec3 Position, Color Color);

class VertexColor02 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.5f, 0), new Color(1, 0, 0)),
        new Vertex(new Vec3(-0.5f, -0.5f, 0), new Color(0, 1, 0)),
        new Vertex(new Vec3(0.5f, -0.5f, 0), new Color(0, 0, 1)),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        // A pixel gets what the three corners pass, blended: the nearer a corner, the more of it
        Gpu.Draw(3, (i, k) => Corner(Triangle[i]), color => color, new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    static Corner<Color> Corner(Vertex vertex) => new Corner<Color>(Vec4.FromVec3(vertex.Position, 1), vertex.Color);
}
