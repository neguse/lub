// Visual test that draws a triangle into Gfx.PixelFormat.Depth32f in a depth-only pass (no color target), then samples that depth texture as a normal texture to visualize it.
// Expected: the triangle area is dark gray (z=0.25) and the background is white (ClearDepth=1.0).
// This is exactly the precondition for shadow mapping (depth-only pass + direct depth sampling).
// Pass/fail is decided by the rendering golden (tests/golden/TestDepthSample_*.png).
using Lub;

class TestDepthSample : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var wvsFile = Io.LoadText("data/test_depth_sample.vs.slang");
        var wvsOrNull = wvsFile.Text;
        var wfsFile = Io.LoadText("data/test_depth_sample.fs.slang");
        var rvsFile = Io.LoadText("data/test_depth_sample_read.vs.slang");
        var rfsFile = Io.LoadText("data/test_depth_sample_read.fs.slang");
        if (wvsOrNull is not { } wvs || wfsFile.Text is not { } wfs || rvsFile.Text is not { } rvs || rfsFile.Text is not { } rfs)
            return;
        var writeSh = Gfx.UseShader("sh_w", wvs, wfs, wvsFile.Version ^ wfsFile.Version);
        var readSh = Gfx.UseShader("sh_r", rvs, rfs, rvsFile.Version ^ rfsFile.Version);

        var dt2 = Gfx.UseTextureEmpty("dt", 256, 256, GfxPixelFormat.Depth32f,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });

        var tri = Gfx.UseBuffer("vb_tri", [-0.7f, -0.7f, 0.7f, -0.7f, 0.0f, 0.7f], 1);
        var quad = Gfx.UseBuffer("vb_quad", [-1f, -1, 1, -1, 1, 1, -1, -1, 1, 1, -1, 1], 1);

        Gfx.BeginPass(new PassOptions { DepthTarget = dt2, ClearDepth = 1.0f });
        Gfx.Draw(writeSh, 3, [new Binding("verts", tri), new Binding("z", new Vec4(0.25f, 0, 0, 0))],
            new DrawOptions { Depth = true, Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(1, 0, 1) });
        Gfx.Draw(readSh, 6, [new Binding("verts", quad), new Binding("dtex", dt2)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
    }
}
