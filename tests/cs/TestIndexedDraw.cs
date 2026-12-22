// Minimal test that draws a 4-vertex quad as an indexed draw with 6 indices.
// Forming a quad without duplicated vertices verifies that indexed draw works.
// Pass/fail is decided by the rendering golden (tests/golden/TestIndexedDraw_*.png).
using Lub;

class TestIndexedDraw : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var vsFile = Io.LoadText("data/test_indexed_draw.vs.slang");
        var fsFile = Io.LoadText("data/test_indexed_draw.fs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs)
            return;
        var s = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);

        List<float> verts = [-0.6f, -0.6f, 0.6f, -0.6f, 0.6f, 0.6f, -0.6f, 0.6f];
        var vb = Gfx.UseBuffer("vb", verts, 1);
        List<int> indices = [0, 1, 2, 0, 2, 3];
        var ib = Gfx.UseIndices("ib", indices, 1);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.05f, 0.05f, 0.1f) });
        Gfx.Draw(s, 6, [new Binding("verts", vb), new Binding("indices", ib)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
