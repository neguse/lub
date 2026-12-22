// A triangle: its corners in a buffer, and a shader that is read from two files.
// Run: lub samples/01_triangle/Triangle01.csproj
using Lub;

// The same as V in data/01_triangle.vs.slang. The next vertex begins at a multiple of 16 bytes, so 4 are left free.
record struct Vertex(Vec3 Position, float Pad = 0);

class Triangle01 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.5f, 0)),
        new Vertex(new Vec3(-0.5f, -0.5f, 0)),
        new Vertex(new Vec3(0.5f, -0.5f, 0)),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        var vertex = Io.LoadText("data/01_triangle.vs.slang");
        var fragment = Io.LoadText("data/01_triangle.fs.slang");
        // A file that is not here yet has no text. On the web that takes a few frames
        if (vertex.Text is not { } vs || fragment.Text is not { } fs) return;

        // A saved file has another version, so the shader is compiled again
        var shader = Gfx.UseShader("tri_shader", vs, fs, vertex.Version * 31 + fragment.Version);
        var vertices = Gfx.UseBuffer("tri_verts", Triangle, 1);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gfx.Draw(shader, 3, [new Binding("verts", vertices)], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
