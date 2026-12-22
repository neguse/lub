// In the same pass, after a draw that binds all textures and storage buffers, a draw that binds nothing is layered over the same pixel.
// Unbound slots are filled with placeholder resources of the backend, and the later draw does not read the resources of the earlier draw.
// The values of the placeholder resources differ per backend (TestUnboundBindings), so it only checks that each channel is not the value of the earlier draw.
// The shader is the same as in TestUnboundBindings: R = tex_a, G = tex_b (FS), B = item (VS).
// That the later draw drew is checked by the A = 0 of the clear becoming the A = 1 of the draw.
using Lub;

class TestUnboundAfterBound : IGame
{
    const int a = 200;
    const int b = 100;
    const int itemValue = 153;

    int frames = 0;
    bool requested = false;

    public void Init()
    {
    }

    static void CheckNotPrevious(int ch, int got, int previous)
    {
        Check.That(Math.Abs(got - previous) > 2, $"channel {ch} is {got}, the value of the previous draw's resource");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "readback never became ready");

        var vsFile = Io.LoadText("data/test_unbound_bindings.vs.slang");
        var vs = vsFile.Text;
        var fsFile = Io.LoadText("data/test_unbound_bindings.fs.slang");
        var fs = fsFile.Text;
        Check.That(vs != null && fs != null, "shader source missing");
        var sh = Gfx.UseShader("sh", vs ?? throw new Exception("no vs"), fs ?? throw new Exception("no fs"), vsFile.Version ^ fsFile.Version);
        var texOpts = new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        List<byte> pixels = [a, 0, 0, 255];
        var texA = Gfx.UseTexture("tex_a", 1, 1, GfxPixelFormat.Rgba8, pixels, 1, texOpts);
        List<byte> pixels2 = [0, b, 0, 255];
        var texB = Gfx.UseTexture("tex_b", 1, 1, GfxPixelFormat.Rgba8, pixels2, 1, texOpts);
        var item = Gfx.UseBuffer("item", [0, 0, itemValue / 255.0f, 0], 1);
        var rt = Gfx.UseTextureEmpty("rt", 1, 1, GfxPixelFormat.Rgba8, new TextureOptions
        {
            Target = true,
            Filter = GfxFilter.Nearest,
            Wrap = GfxWrap.Clamp,
        });

        var opts = new DrawOptions { Depth = false, Cull = GfxCull.None };
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0, 0) });
        Gfx.Draw(sh, 3,
            [
                new Binding("tex_a", texA),
                new Binding("tex_b", texB),
                new Binding("item", item),
            ],
            opts);
        Gfx.Draw(sh, 3, [], opts);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (!requested) Gfx.RequestRead("unbound_after_bound", rt, 1);
        requested = true;
        if (Gfx.TakeRead("unbound_after_bound") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == 1 && read.Height == 1, "unexpected readback result");
        Check.That(read.Pixels.At(3) == 255, $"the draw without bindings did not draw (A is {read.Pixels.At(3)})");
        CheckNotPrevious(1, read.Pixels.At(0), a);
        CheckNotPrevious(2, read.Pixels.At(1), b);
        CheckNotPrevious(3, read.Pixels.At(2), itemValue);
        Check.Pass();
    }
}
