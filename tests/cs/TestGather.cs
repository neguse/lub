// LUB_GATHER returns the red value of the 4 texels around a place, of a color texture as of a depth texture, in the same order on every backend:
// lower left, lower right, upper right, upper left.
using Lub;

class TestGather : IGame
{
    // Red goes up by 10 for each texel to the right and by 40 for each one down. Green is there to be ignored
    List<byte> numbers = [];
    // The texels (1, 2), (2, 2), (2, 1), (1, 1). The depth of a texel is 0.1 x + 0.2 y
    static readonly List<int> want = [90, 100, 60, 50, 128, 153, 102, 77];
    bool requested = false;
    int frames = 0;

    public void Init()
    {
        for (var y = 0; y < 4; y++)
            for (var x = 0; x < 4; x++)
            {
                numbers.Add((byte)(10 * x + 40 * y));
                numbers.Add(200);
                numbers.Add(0);
                numbers.Add(255);
            }
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_gather: the picture was never read back");
        var vsOrNull = Io.LoadText("data/test_gather.vs.slang").Text;
        var depthFsOrNull = Io.LoadText("data/test_gather_depth.fs.slang").Text;
        var fsOrNull = Io.LoadText("data/test_gather.fs.slang").Text;
        if (vsOrNull is not { } vs || depthFsOrNull is not { } depthFs || fsOrNull is not { } fs)
            return;
        var writeDepth = Gfx.UseShader("depth", vs, depthFs);
        var gather = Gfx.UseShader("gather", vs, fs);
        var color = Gfx.UseTexture("numbers", 4, 4, GfxPixelFormat.Rgba8, numbers, 1,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var depth = Gfx.UseTextureEmpty("depths", 4, 4, GfxPixelFormat.Depth32f,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var target = Gfx.UseTextureEmpty("target", 2, 1, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });

        Gfx.BeginPass(new PassOptions { DepthTarget = depth, ClearDepth = 1.0f });
        Gfx.Draw(writeDepth, 3, [], new DrawOptions { Depth = true, Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(gather, 3, [new Binding("numbers", color), new Binding("depths", depth)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        int? askOrNull = requested ? null : 1;
        requested = true;
        if (askOrNull is { } ask) Gfx.RequestRead("read", target, ask);
        if (Gfx.TakeRead("read") is not { } read) return;
        Check.That(read.Width == 2 && read.Height == 1 && read.Format == GfxPixelFormat.Rgba8, "unexpected readback shape");
        for (var i = 0; i < want.Count; i++)
            Check.That(Math.Abs(read.Pixels.At(i) - want[i]) <= 1, $"{(i < 4 ? "color" : "depth")}: value {i % 4}: got {read.Pixels.At(i)}, want {want[i]}");
        Check.Pass();
    }
}
