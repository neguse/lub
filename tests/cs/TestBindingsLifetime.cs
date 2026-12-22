// A list of bindings that is kept holds its contents while many others are made and dropped, through many garbage collections.
// It has a uniform of 200 values and more names than a small draw.
using Lub;

class TestBindingsLifetime : IGame
{
    const string Fs = """

        struct FsUniforms { float4 tint; float4 big[50]; };
        ConstantBuffer<FsUniforms> fu;
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return float4(fu.tint.rgb + fu.big[49].rgb, 1.0); }
        """;

    const int PerFrame = 2000;
    const int Frames = 50;

    List<Binding> kept = [];
    List<float> big = [];
    int frames = 0;
    bool requested = false;

    public void Init()
    {
        // Only big[49] is green
        for (int i = 0; i < 200; i++) big.Add(i == 197 ? 1 : 0);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < Frames + 300, "test_bindings_lifetime: readback never became ready");
        var sh = Gfx.UseShader("sh", BindingsTestUtil.Vs, Fs, 1);
        var rt = BindingsTestUtil.Target("rt", 1, 1);
        List<byte> pixels = [0, 0, 0, 255];
        var filler = Gfx.UseTexture("filler", 1, 1, GfxPixelFormat.Rgba8, pixels, 1,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        if (kept.Count == 0)
        {
            kept.Add(new Binding("cell", new Vec4(0, 0, 1, 1)));
            kept.Add(new Binding("tint", new Vec4(1, 0, 0, 1)));
            kept.Add(new Binding("big", big));
            // Textures that the shader does not read
            for (int j = 0; j < 8; j++) kept.Add(new Binding($"name_longer_than_the_inline_space_{j}", filler));
        }
        for (int i = 0; i < PerFrame; i++)
        {
            List<Binding> b = [new Binding("v", new Vec4(1, 2, 3, 4))];
            if (i % 2 == 0)
                continue;
            b.Add(new Binding("big", big));
            for (int j = 0; j < 8; j++) b.Add(new Binding($"name_longer_than_the_inline_space_{j}", 1.0f));
        }
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 6, kept, BindingsTestUtil.Flat());
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();
        if (frames < Frames)
            return;
        var picture = BindingsTestUtil.Read("bindings_lifetime", rt, !requested);
        requested = true;
        if (picture is not { } bytes) return;
        Check.That(BindingsTestUtil.Is(bytes, 0, 255, 255, 0), $"the kept bindings changed: {bytes.At(0)} {bytes.At(1)} {bytes.At(2)}");
        Check.Pass();
    }
}
