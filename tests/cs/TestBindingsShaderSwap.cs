// Even when the shader is replaced, a list of bindings that is kept is matched with the new one.
// Puts a = red, b = green in only once, then raises the version of the shader with the same key, changing the uniform layout and the values it uses.
// Version 1 reads a, version 2 reorders the layout and reads a (the offset changes), version 3 reads b.
// Version 4 reads a texture name that was not used up to version 3.
using Lub;

class TestBindingsShaderSwap : IGame
{
    const string FsAB = """

        struct FsUniforms { float4 a; float4 b; };
        ConstantBuffer<FsUniforms> fu;
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return float4(fu.a.rgb + fu.b.rgb * 0.0, 1.0); }
        """;
    const string FsBA = """

        struct FsUniforms { float4 b; float4 a; };
        ConstantBuffer<FsUniforms> fu;
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return float4(fu.a.rgb + fu.b.rgb * 0.0, 1.0); }
        """;
    const string FsReadB = """

        struct FsUniforms { float4 a; float4 b; };
        ConstantBuffer<FsUniforms> fu;
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return float4(fu.b.rgb + fu.a.rgb * 0.0, 1.0); }
        """;
    const string FsTex = """

        struct FsUniforms { float4 a; float4 b; };
        ConstantBuffer<FsUniforms> fu;
        LUB_TEXTURE2D(tex);
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return LUB_SAMPLE(tex, float2(0.5, 0.5)) + float4((fu.a.rgb + fu.b.rgb) * 0.0, 0.0); }
        """;

    List<Binding> kept = [];
    int frames = 0;
    int version = 1;
    int requested = 0;

    public void Init()
    {
    }

    static string Source(int v)
    {
        if (v == 1) return FsAB;
        if (v == 2) return FsBA;
        if (v == 3) return FsReadB;
        return FsTex;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 600, "test_bindings_shader_swap: readback never became ready");
        var sh = Gfx.UseShader("sh", BindingsTestUtil.Vs, Source(version), version);
        List<byte> pixels = [0, 0, 255, 255];
        var blue = Gfx.UseTexture("blue", 1, 1, GfxPixelFormat.Rgba8, pixels, 1,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var rt = BindingsTestUtil.Target("rt", 1, 1);
        if (kept.Count == 0)
        {
            kept.Add(new Binding("cell", new Vec4(0, 0, 1, 1)));
            kept.Add(new Binding("a", new Vec4(1, 0, 0, 1)));
            kept.Add(new Binding("b", new Vec4(0, 1, 0, 1)));
            kept.Add(new Binding("tex", blue));
        }
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 6, kept, BindingsTestUtil.Flat());
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (requested < version) _ = Gfx.RequestRead("bindings_shader_swap", rt, version);
        requested = version;
        if (Gfx.TakeRead("bindings_shader_swap") is not { } read || read.Id != version)
            return;
        var got = $"{read.Pixels.At(0)} {read.Pixels.At(1)} {read.Pixels.At(2)}";
        if (version <= 2)
            Check.That(BindingsTestUtil.Is(read.Pixels, 0, 255, 0, 0), $"shader version {version} should read a (red): {got}");
        else if (version == 3)
            Check.That(BindingsTestUtil.Is(read.Pixels, 0, 0, 255, 0), $"shader version 3 should read b (green): {got}");
        else
            Check.That(BindingsTestUtil.Is(read.Pixels, 0, 0, 0, 255), $"shader version 4 should read tex (blue): {got}");
        if (version == 4)
        {
            Check.Pass();
            return;
        }
        version++;
    }
}
