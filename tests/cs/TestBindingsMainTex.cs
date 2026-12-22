// MainTex is a special handle that is not in the resource table, so it is an error as a draw binding.
// Checks that the same error is returned every time across frames, and that the same list can draw with another texture in its place.
// The single-eye XR target is the same kind of special handle, but it cannot be tested here without an XR session.
using Lub;

class TestBindingsMainTex : IGame
{
    const string Fs = """

        LUB_TEXTURE2D(tex);
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return LUB_SAMPLE(tex, float2(0.5, 0.5)); }
        """;
    const string Want = "binding 'tex' handle -1 was destroyed or swept";

    List<Binding> kept = [];
    int frame = 0;
    int phase = 0;
    bool requested = false;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < 300, "test_bindings_main_tex: never finished");
        var sh = Gfx.UseShader("sh", BindingsTestUtil.Vs, Fs, 1);
        List<byte> pixels = [0, 255, 0, 255];
        var green = Gfx.UseTexture("green", 1, 1, GfxPixelFormat.Rgba8, pixels, 1,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var rt = BindingsTestUtil.Target("rt", 1, 1);
        var opts = BindingsTestUtil.Flat();
        if (kept.Count == 0)
        {
            kept.Add(new Binding("cell", new Vec4(0, 0, 1, 1)));
            kept.Add(new Binding("tex", Gfx.MainTex));
        }
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        if (phase < 3)
        {
            // The same error across frames with the same list
            phase++;
            Check.Error($"MainTex in the kept bindings, frame {phase}", Want);
            Gfx.Draw(sh, 6, kept, opts);
            return;
        }
        BindingsTestUtil.Set(kept, "tex", green);
        Gfx.Draw(sh, 6, kept, opts);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();
        var picture = BindingsTestUtil.Read("bindings_main_tex", rt, !requested);
        requested = true;
        if (picture is not { } bytes) return;
        Check.That(BindingsTestUtil.Is(bytes, 0, 0, 255, 0), $"want green, got {bytes.At(0)} {bytes.At(1)} {bytes.At(2)}");
        Check.Pass();
    }
}
