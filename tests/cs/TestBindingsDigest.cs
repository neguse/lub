// The same declaration makes the same C API calls whether its list is new every time, reused, or cleared and filled again.
// The word mode=new, mode=reuse or mode=clear says which.
// reuse and clear use one list for all draws. clear empties it for each draw and adds everything again, reuse replaces the values in it.
// The test runner (tests/lub-test, cs.TestBindingsDigest) compares the digests.
using Lub;

class TestBindingsDigest : IGame
{
    const string Fs = """

        struct FsUniforms { float4 tint; float2 extra; };
        ConstantBuffer<FsUniforms> fu;
        LUB_TEXTURE2D(tex);
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          return float4(fu.tint.rgb + float3(fu.extra, 0.0) * 0.0, 1.0) * LUB_SAMPLE(tex, float2(0.5, 0.5));
        }
        """;

    // A shader whose extra is a float (for the draw that changes the value length under the same name)
    const string Fs1 = """

        struct FsUniforms { float4 tint; float extra; };
        ConstantBuffer<FsUniforms> fu;
        LUB_TEXTURE2D(tex);
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          return float4(fu.tint.rgb + fu.extra * 0.0, 1.0) * LUB_SAMPLE(tex, float2(0.5, 0.5));
        }
        """;

    string mode = "";
    int frames = 0;
    List<Binding> kept = [];

    public void Init()
    {
        mode = Words.Value("mode") ?? "";
        Check.That(mode == "new" || mode == "reuse" || mode == "clear", $"no mode={mode}");
    }

    // The k-th draw.
    // Odd draws pass extra as float2; even draws change the length under the same name and draw with the shader whose extra is a float.
    void DrawOne(int k, ShaderRef sh, ShaderRef sh1, TextureRef tex)
    {
        var tint = new Vec4(k * 0.25f, 0, 1, 1);
        var cell = new Vec4(k, 0, 4, 1);
        var extra = new Vec2(1, 2);
        List<Binding> b = mode == "new" ? [] : kept;
        if (mode == "clear")
            b.Clear();
        BindingsTestUtil.Set(b, "tex", tex);
        BindingsTestUtil.Set(b, "cell", cell);
        BindingsTestUtil.Set(b, "tint", tint);
        if (k % 2 == 1)
        {
            BindingsTestUtil.Set(b, "extra", extra);
            Gfx.Draw(sh, 6, b, BindingsTestUtil.Flat());
        }
        else
        {
            BindingsTestUtil.Set(b, "extra", extra.X);
            Gfx.Draw(sh1, 6, b, BindingsTestUtil.Flat());
        }
    }

    // Draws whose set of names differs per draw (no texture is passed; they draw with the default texture).
    // A list that is reused has to be cleared for it.
    void DrawFewer(ShaderRef sh)
    {
        List<Binding> b = mode == "new" ? [] : kept;
        b.Clear();
        b.Add(new Binding("cell", new Vec4(0, 0, 4, 1)));
        b.Add(new Binding("tint", new Vec4(0, 0, 1, 1)));
        b.Add(new Binding("extra", new Vec2(1, 2)));
        Gfx.Draw(sh, 6, b, BindingsTestUtil.Flat());
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        if (frames > 20)
        {
            Check.Pass();
            return;
        }
        var sh = Gfx.UseShader("sh", BindingsTestUtil.Vs, Fs, 1);
        var sh1 = Gfx.UseShader("sh1", BindingsTestUtil.Vs, Fs1, 1);
        List<byte> pixels = [255, 255, 255, 255];
        var tex = Gfx.UseTexture("tex", 1, 1, GfxPixelFormat.Rgba8, pixels, 1,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var rt = BindingsTestUtil.Target("rt", 4, 1);
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        for (int k = 0; k < 4; k++) DrawOne(k, sh, sh1, tex);
        DrawFewer(sh);
        for (int k = 0; k < 4; k++) DrawOne(k, sh, sh1, tex);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();
    }
}
