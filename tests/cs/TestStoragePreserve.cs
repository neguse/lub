// Storage buffers and storage textures that compute reads and writes keep the contents written by the previous dispatch (neguse/lub#184).
// For 3 consecutive frames, dispatches twice per frame; each dispatch reads acc[0], adds 1 and writes it back, and writes 1 to its own column of img (the dispatch number).
// In the last frame, draws acc and img into rt and reads it back.
// Expected: acc is 6, and all 6 columns of img are 1.
// On a backend that discards the previous contents and swaps in another region, acc does not reach 6 and the columns of earlier dispatches disappear.
using Lub;

class TestStoragePreserve : IGame
{
    const int frameCount = 3;
    const int perFrame = 2;
    const int n = frameCount * perFrame;

    int frames = 0;

    static readonly List<float> zeros = [0, 0, 0, 0];

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_storage_preserve: readback never became ready");

        var csFile = Io.LoadText("data/test_storage_preserve.cs.slang");
        var csOrNull = csFile.Text;
        var vsFile = Io.LoadText("data/test_storage_preserve.vs.slang");
        var vsOrNull = vsFile.Text;
        var fsFile = Io.LoadText("data/test_storage_preserve.fs.slang");
        var fsOrNull = fsFile.Text;
        Check.That(csOrNull != null && vsOrNull != null && fsOrNull != null, "test_storage_preserve: shader source missing");
        if (csOrNull is not { } cs || vsOrNull is not { } vs || fsOrNull is not { } fs) return;
        var shC = Gfx.UseComputeShader("cs", cs, csFile.Version);
        var shR = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var acc = Gfx.UseBuffer("acc", zeros, 1);
        var img = Gfx.UseTextureEmpty("img", n, 1, GfxPixelFormat.Rgba32f,
            new TextureOptions { Target = true, Storage = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var rt = Gfx.UseTextureEmpty("rt", n, 1, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });

        if (frames == 1)
        {
            Gfx.BeginPass(new PassOptions { Target = img, ClearColor = new Color(0, 0, 0, 0) });
            Gfx.EndPass();
        }
        if (frames <= frameCount)
        {
            for (var k = 0; k < perFrame; k++)
            {
                var texel = (frames - 1) * perFrame + k;
                Gfx.Dispatch(shC, 1, 1, 1,
                    [
                        new Binding("acc", acc),
                        new Binding("img", img),
                        new Binding("texel", new Vec4(texel, 0, 0, 0)),
                    ]);
            }
        }
        if (frames == frameCount)
        {
            Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
            Gfx.Draw(shR, 3, [new Binding("img", img), new Binding("acc", acc)],
                new DrawOptions { Depth = false, Cull = GfxCull.None });
            Gfx.EndPass();
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (frames < frameCount)
            return;
        if (frames == frameCount) _ = Gfx.RequestRead("storage_preserve", rt, 1);
        if (Gfx.TakeRead("storage_preserve") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == n && read.Height == 1, "test_storage_preserve: unexpected readback result");
        List<string> bad = [];
        for (var x = 0; x < n; x++)
        {
            var r = read.Pixels.At(x * 4);
            var g = read.Pixels.At(x * 4 + 1);
            if (r != 255 || g != n)
                bad.Add($"px {x}: img {r} want 255, acc {g} want {n}");
        }
        Check.That(bad.Count == 0, $"test_storage_preserve: {bad.Join("; ")}");
        Check.Pass();
    }
}
