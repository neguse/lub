// The GPU calculates a list, the corners of a triangle, and the pass after it draws them.
// The game itself never has the corners.
// Run: lub samples/07_compute/Compute07.csproj
using Lub;

record struct Vertex(Vec2 Position, Color Color);

class Compute07 : IGame
{
    public void Init() { }

    public void Frame(float dt)
    {
        // Each item is a function of its number. As long as nothing that the function reads changes, the GPU keeps the list.
        var triangle = Gpu.Fill("compute_verts", 3, i => At(i));

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.05f, 0.05f, 0.1f) });
        // Only a function that runs on the GPU can read the list
        Gpu.Draw(3, (i, k) => Corner(triangle.At(i)), color => color, new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    static Vertex At(int i) => i switch
    {
        0 => new Vertex(new Vec2(-0.6f, -0.5f), new Color(1, 0.2f, 0)),
        1 => new Vertex(new Vec2(0.6f, -0.5f), new Color(0.2f, 1, 0)),
        _ => new Vertex(new Vec2(0, 0.6f), new Color(0.2f, 0.2f, 0.6f)),
    };

    static Corner<Color> Corner(Vertex vertex) =>
        new Corner<Color>(new Vec4(vertex.Position.X, vertex.Position.Y, 0, 1), vertex.Color);
}
