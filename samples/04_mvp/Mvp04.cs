// A triangle that turns: the GPU multiplies each corner with a matrix that is new in every frame.
// Run: lub samples/04_mvp/Mvp04.csproj
using Lub;

record struct Vertex(Vec3 Position, Color Color);

class Mvp04 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.5f, 0), new Color(1, 0, 0)),
        new Vertex(new Vec3(-0.5f, -0.5f, 0), new Color(0, 1, 0)),
        new Vertex(new Vec3(0.5f, -0.5f, 0), new Color(0, 0, 1)),
    ];

    // Seconds since the start
    float time = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        time += dt;
        // One radian in a second, clockwise. It is calculated here once, and the function of the corners reads it three times.
        var turn = Mat4.RotateZ(-time);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gpu.Draw(3, (i, k) => Corner(Triangle[i], turn), color => color, new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }

    static Corner<Color> Corner(Vertex vertex, Mat4 turn) =>
        new Corner<Color>(turn * Vec4.FromVec3(vertex.Position, 1), vertex.Color);
}
