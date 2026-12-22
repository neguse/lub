// Visual test that Load = Gfx.LoadAction.Load in BeginPass keeps both color and depth.
// pass 1: red clear + green quad on the left (z=0.4).
// pass 2: Load = LoadAction.Load, large blue quad in the center (z=0.8, with depth test).
// Expected: the red background remains (color load), and the green quad occludes the blue quad (depth load).
// Pass/fail is decided by the rendering golden (tests/golden/TestLoadOp_*.png).
using Lub;

class TestLoadOp : IGame
{
    static List<float> QuadVerts(float x0, float y0, float x1, float y1)
    {
        return [x0, y0, x1, y0, x1, y1, x0, y0, x1, y1, x0, y1];
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var vsFile = Io.LoadText("data/test_load_op.vs.slang");
        var fsFile = Io.LoadText("data/test_load_op.fs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs)
            return;
        var s = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);

        var green = Gfx.UseBuffer("vb_green", QuadVerts(-0.8f, -0.4f, -0.2f, 0.4f), 1);
        var blue = Gfx.UseBuffer("vb_blue", QuadVerts(-0.6f, -0.6f, 0.6f, 0.6f), 1);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(1, 0, 0) });
        Gfx.Draw(s, 6,
            [
                new Binding("verts", green),
                new Binding("zcol", new Vec4(0.4f, 0.0f, 1.0f, 0.0f)),
            ],
            new DrawOptions { Depth = true, Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        Gfx.Draw(s, 6,
            [
                new Binding("verts", blue),
                new Binding("zcol", new Vec4(0.8f, 0.0f, 0.0f, 1.0f)),
            ],
            new DrawOptions { Depth = true, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
