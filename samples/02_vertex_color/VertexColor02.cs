// A triangle with a color at each corner. The GPU blends them in between.
// Run: lub samples/02_vertex_color/VertexColor02.csproj
using Lub;

// The same as V in data/02_vcol.vs.slang. A shader begins a float4 at a multiple of 16 bytes: Pad fills the gap.
record struct Vertex(Vec3 Position, float Pad, Color Color);

class VertexColor02 : IGame
{
    static readonly List<Vertex> Triangle = [
        new Vertex(new Vec3(0, 0.5f, 0), 0, new Color(1, 0, 0)),
        new Vertex(new Vec3(-0.5f, -0.5f, 0), 0, new Color(0, 1, 0)),
        new Vertex(new Vec3(0.5f, -0.5f, 0), 0, new Color(0, 0, 1)),
    ];

    public void Init() { }

    public void Frame(float dt)
    {
        var vertex = Io.LoadText("data/02_vcol.vs.slang");
        var fragment = Io.LoadText("data/02_vcol.fs.slang");
        if (vertex.Text is not { } vs || fragment.Text is not { } fs) return;

        var shader = Gfx.UseShader("vc_shader", vs, fs, vertex.Version * 31 + fragment.Version);
        var vertices = Gfx.UseBuffer("vc_verts", Triangle, 1);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gfx.Draw(shader, 3, [new Binding("verts", vertices)], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
