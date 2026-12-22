// A draw where both VS and FS read a StructuredBuffer (item) and a texture (tex) with the same names.
// If the resources are bound to both stages, the center pixel is (255, 128, 255).
// On a backend that binds them to only one stage, the draw itself fails or colors are missing.
// Expected: R = item[0] (VS), B = item[1] (FS), G = half of tex x 2 (VS + FS).
using Lub;

class TestDupBinding : IGame
{
    int frames = 0;
    bool requested = false;

    public void Init()
    {
    }

    static bool Near(int v, int want, int tol)
    {
        return Math.Abs(v - want) <= tol;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_dup_binding: readback never became ready");

        var vsFile = Io.LoadText("data/test_dup_binding.vs.slang");
        var fsFile = Io.LoadText("data/test_dup_binding.fs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var item = Gfx.UseBuffer("item", [1f, 0, 0, 0, 0, 0, 1, 0], 1);
        List<byte> pixels = [0, 128, 0, 255];
        var tex = Gfx.UseTexture("tex", 1, 1, GfxPixelFormat.Rgba8, pixels, 1, new TextureOptions
        {
            Filter = GfxFilter.Nearest,
            Wrap = GfxWrap.Clamp,
        });
        var rt = Gfx.UseTextureEmpty("rt", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions
        {
            Target = true,
            Filter = GfxFilter.Nearest,
            Wrap = GfxWrap.Clamp,
        });

        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 6, [new Binding("item", item), new Binding("tex", tex)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (!requested) Gfx.RequestRead("dup_binding", rt, 1);
        requested = true;
        if (Gfx.TakeRead("dup_binding") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == 4 && read.Height == 4, "unexpected readback result");
        int off = 2 * read.Stride + 2 * 4;
        int r = read.Pixels.At(off);
        int g = read.Pixels.At(off + 1);
        int b = read.Pixels.At(off + 2);
        Check.That(Near(r, 255, 3) && Near(g, 128, 3) && Near(b, 255, 3), $"test_dup_binding: pixel ({r}, {g}, {b}), want (255, 128, 255)");
        Check.Pass();
    }
}
