// Values are fixed at the time of Draw: a change of the list after Draw does not change the result of the previous draw.
// Pixel 0 is drawn with the red uniform and the white texture, pixel 1 with green instead, and at the end blue is put in but not drawn.
using Lub;

class TestBindingsImmediate : IGame
{
    const string Fs = """

        struct FsUniforms { float4 tint; };
        ConstantBuffer<FsUniforms> fu;
        LUB_TEXTURE2D(tex);
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          return float4(fu.tint.rgb, 1.0) * LUB_SAMPLE(tex, float2(0.5, 0.5));
        }
        """;

    int frames = 0;
    bool requested = false;

    public void Init()
    {
    }

    static TextureRef Solid(string key, int r, int g, int b)
    {
        List<byte> pixels = [(byte)r, (byte)g, (byte)b, 255];
        return Gfx.UseTexture(key, 1, 1, GfxPixelFormat.Rgba8, pixels, 1, new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_bindings_immediate: readback never became ready");
        var sh = Gfx.UseShader("sh", BindingsTestUtil.Vs, Fs, 1);
        var white = Solid("white", 255, 255, 255);
        var cyan = Solid("cyan", 0, 255, 255);
        var rt = BindingsTestUtil.Target("rt", 4, 1);
        var opts = BindingsTestUtil.Flat();

        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        List<Binding> b =
        [
            new Binding("tex", white),
            new Binding("cell", new Vec4(0, 0, 4, 1)),
            new Binding("tint", new Vec4(1, 0, 0, 1)),
        ];
        Gfx.Draw(sh, 6, b, opts);
        // Rewrite the uniform of the previous draw
        BindingsTestUtil.Set(b, "cell", new Vec4(1, 0, 4, 1));
        BindingsTestUtil.Set(b, "tint", new Vec4(0, 1, 0, 1));
        Gfx.Draw(sh, 6, b, opts);
        // Replace the texture of the previous draw
        BindingsTestUtil.Set(b, "cell", new Vec4(2, 0, 4, 1));
        BindingsTestUtil.Set(b, "tint", new Vec4(1, 1, 1, 1));
        BindingsTestUtil.Set(b, "tex", cyan);
        Gfx.Draw(sh, 6, b, opts);
        // A change without a draw draws nothing
        BindingsTestUtil.Set(b, "cell", new Vec4(3, 0, 4, 1));
        BindingsTestUtil.Set(b, "tint", new Vec4(0, 0, 1, 1));
        BindingsTestUtil.Set(b, "tex", white);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        var picture = BindingsTestUtil.Read("bindings_immediate", rt, !requested);
        requested = true;
        if (picture is not { } bytes) return;
        Check.That(BindingsTestUtil.Is(bytes, 0, 255, 0, 0), $"pixel 0 changed by a later change of the list: {bytes.At(0)} {bytes.At(1)} {bytes.At(2)}");
        Check.That(BindingsTestUtil.Is(bytes, 4, 0, 255, 0), $"pixel 1: {bytes.At(4)} {bytes.At(5)} {bytes.At(6)}");
        Check.That(BindingsTestUtil.Is(bytes, 8, 0, 255, 255), $"pixel 2: {bytes.At(8)} {bytes.At(9)} {bytes.At(10)}");
        Check.That(BindingsTestUtil.Is(bytes, 12, 0, 0, 0), $"pixel 3 drawn without a draw: {bytes.At(12)} {bytes.At(13)} {bytes.At(14)}");
        Check.Pass();
    }
}
