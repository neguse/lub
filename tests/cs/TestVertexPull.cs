// Fetches 4 vertices from a StructuredBuffer by SV_VertexID (vertex pulling).
// Producing the same image as TestIndexedDraw without a vertex buffer or input layout verifies it.
// Pass/fail is decided by the rendering golden (tests/golden/TestVertexPull_*.png).
using Lub;

class TestVertexPull : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var vsOrNull = Io.LoadText("data/test_vertex_pull.vs.slang").Text;
        var fsOrNull = Io.LoadText("data/test_indexed_draw.fs.slang").Text;
        if (vsOrNull is not { } vs || fsOrNull is not { } fs)
            return;
        var s = Gfx.UseShader("sh", vs, fs);

        List<float> verts = [-0.6f, -0.6f, 0.6f, -0.6f, 0.6f, 0.6f, -0.6f, 0.6f];
        var sb = Gfx.UseBuffer("sb", verts, 1);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.05f, 0.05f, 0.1f) });
        Gfx.Draw(s, 6, [new Binding("verts", sb)], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
