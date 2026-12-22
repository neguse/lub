// Integer STORAGE (UseBufferInts and FrameBufferInts) is packed as int unchanged, and the shader reads the passed values through StructuredBuffer<int>.
// Values above 2^24 and negative values also stay unchanged.
// The shader draws with R = 1 if the UseBufferInts values match and G = 1 if the FrameBufferInts values match, and the test reads it back and checks both.
using Lub;

class TestBufferInts : IGame
{
    static readonly List<int> values = [7, 123456, 16777217, -5];
    int frames = 0;
    bool requested = false;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_buffer_ints: readback never became ready");
        var vsFile = Io.LoadText("data/test_buffer_ints.vs.slang");
        var fsFile = Io.LoadText("data/test_buffer_ints.fs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var buf = Gfx.UseBuffer("vals", values, 1);
        var rt = Gfx.UseTextureEmpty("rt", 2, 2, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });

        var frameVals = Gfx.FrameData(values);
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 3, [new Binding("use_vals", buf), new Binding("frame_vals", frameVals)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (!requested) _ = Gfx.RequestRead("buffer_ints", rt, 1);
        requested = true;
        if (Gfx.TakeRead("buffer_ints") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == 2 && read.Height == 2, "unexpected readback result");
        var off = 1 * read.Stride + 1 * 4;
        var r = read.Pixels.At(off);
        var g = read.Pixels.At(off + 1);
        Check.That(r > 247, $"UseBufferInts: the shader read other ints (R {r})");
        Check.That(g > 247, $"FrameBufferInts: the shader read other ints (G {g})");
        Check.Pass();
    }
}
