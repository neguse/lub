// A triangle that turns: the shader multiplies each corner with a matrix that is new in every frame.
// Run: lub samples/04_mvp/Mvp04.csproj
using Lub;

// The same as V in data/04_mvp.vs.slang
record struct Vertex(Vec3 Position, float Pad, Color Color);

class Mvp04 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.5f, 0), 0, new Color(1, 0, 0)),
        new Vertex(new Vec3(-0.5f, -0.5f, 0), 0, new Color(0, 1, 0)),
        new Vertex(new Vec3(0.5f, -0.5f, 0), 0, new Color(0, 0, 1)),
    ];

    // Seconds since the start
    float time = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        time += dt;

        var vertex = Io.LoadText("data/04_mvp.vs.slang").Text;
        var fragment = Io.LoadText("data/04_mvp.fs.slang").Text;
        if (vertex is not { } vs || fragment is not { } fs) return;

        var shader = Gfx.UseShader("mvp_shader", vs, fs);
        var vertices = Gfx.UseBuffer("mvp_verts", Triangle, 1);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        // One radian in a second, clockwise
        Gfx.Draw(shader, 3, [new Binding("verts", vertices), new Binding("mvp", Mat4.RotateZ(-time))],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
