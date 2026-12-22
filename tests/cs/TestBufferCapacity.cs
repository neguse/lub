// Even when a buffer with the same key is redeclared with a different size, the count seen by the shader is the declared count and the contents are the declared contents.
// If a backend that reuses capacity fails to bind the range, the count seen by the shader becomes the capacity and the green at the end cannot be read.
using Lub;

class TestBufferCapacity : IGame
{
    static readonly List<int> sizes = [8, 9, 12, 4, 16, 2, 64, 3, 65];
    int step = 0;
    int frames = 0;
    bool requested = false;

    public void Init()
    {
    }

    // Only the last element is green; the others are red.
    static List<float> Colors(int n)
    {
        List<float> data = [];
        for (var i = 0; i < n; i++)
        {
            data.Add(i == n - 1 ? 0 : 1);
            data.Add(i == n - 1 ? 1 : 0);
            data.Add(0);
            data.Add(1);
        }
        return data;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 600, "test_buffer_capacity: readback never became ready");
        var vsFile = Io.LoadText("data/test_buffer_capacity.vs.slang");
        var fsFile = Io.LoadText("data/test_buffer_capacity.fs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var rt = Gfx.UseTextureEmpty("rt", 4, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var col = Gfx.UseBuffer("col", Colors(sizes[step]), step + 1);

        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 3,
            [
                new Binding("col", col),
                new Binding("declared", new Vec4(sizes[step], 0, 0, 0)),
            ],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (!requested) _ = Gfx.RequestRead("buffer_capacity", rt, step + 1);
        var readOrNull = Gfx.TakeRead("buffer_capacity");
        requested = true;
        if (readOrNull is not { } read)
            return;
        Check.That(read.Id == step + 1, "unexpected readback id");
        Check.That(read.Pixels.At(0) == 0 && read.Pixels.At(1) == 255,
            $"step {step}: {sizes[step]} elements: got ({read.Pixels.At(0)}, {read.Pixels.At(1)}, {read.Pixels.At(2)})");
        step++;
        requested = false;
        if (step == sizes.Count)
            Check.Pass();
    }
}
