// Dispatches a compute shader with a uniform block with 2 groups (writing markers to mark) and 1 group (writing values to val), visualizes both storage buffers with a draw, and reads them back.
// A dispatch without uniforms is an error.
// Expected: the center pixel is (128, 128, 255).
using Lub;

class TestComputeUniformBlock : IGame
{
    int frames = 0;
    bool requested = false;
    bool omitted = false;

    static readonly List<float> zeros = [0, 0, 0, 0, 0, 0, 0, 0];

    public void Init()
    {
    }

    // lub export draws 1 frame and records the shaders and files used (the dispatch that checks the error is not run)
    void DrawForExport()
    {
        omitted = true;
        Frame(0);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (App.Exporting())
        {
            DrawForExport();
            return;
        }
        frames++;
        Check.That(frames < 300, "test_compute_uniform_block: readback never became ready");

        var csFile = Io.LoadText("data/test_compute_uniform_block.cs.slang");
        var vsFile = Io.LoadText("data/test_compute_uniform_block.vs.slang");
        var fsFile = Io.LoadText("data/test_compute_uniform_block.fs.slang");
        if (csFile.Text is not { } cs || vsFile.Text is not { } vs || fsFile.Text is not { } fs)
            return;
        var shC = Gfx.UseComputeShader("cs", cs, csFile.Version);
        var shR = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var mark = Gfx.UseBuffer("mark", zeros, 1);
        var val = Gfx.UseBuffer("val", zeros, 1);
        var rt = Gfx.UseTextureEmpty("rt", 4, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });

        if (!omitted)
        {
            omitted = true;
            Check.Error("a dispatch without the uniform block must fail", "missing 'value'");
            Gfx.Dispatch(shC, 2, 1, 1, [new Binding("out_buf", mark)]);
        }
        // tid 1 writes the marker (the value written by tid 0 is not read).
        Gfx.Dispatch(shC, 2, 1, 1, [new Binding("out_buf", mark), new Binding("value", new Vec4(0, 0, 0, 0))]);
        // tid 0 writes value.
        Gfx.Dispatch(shC, 1, 1, 1, [new Binding("out_buf", val), new Binding("value", new Vec4(0, 0.5f, 1, 0))]);

        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(shR, 6, [new Binding("mark", mark), new Binding("val", val)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (!requested) _ = Gfx.RequestRead("compute_uniform_block", rt, 1);
        requested = true;
        if (Gfx.TakeRead("compute_uniform_block") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == 4 && read.Height == 4, "unexpected readback result");
        var off = 2 * read.Stride + 2 * 4;
        var r = read.Pixels.At(off);
        var g = read.Pixels.At(off + 1);
        var b = read.Pixels.At(off + 2);
        Check.That(Math.Abs(r - 128) <= 3 && Math.Abs(g - 128) <= 3 && Math.Abs(b - 255) <= 3,
            $"test_compute_uniform_block: pixel ({r}, {g}, {b}), want (128, 128, 255)");
        Check.Pass();
    }
}
