// The backend starts after Init.
// Calling APIs that use the backend (UseBuffer / BeginPass / UseTexture) inside Init is an error rather than a crash, which the first Frame can take.
// The same calls pass in Frame.
// Init ends at the first error, so each API has its own entry (TestGfxInOnInitBuffer and others).
using Lub;

static class TestGfxInOnInit
{
    static readonly List<float> data = [0, 0, 0, 1, 0, 0, 0, 1, 0];

    public static void Init(string api)
    {
        Check.Error($"{api} in Init", "not available in Init");
        if (api == "UseBuffer")
            _ = Gfx.UseBuffer("init_test", data, 1);
        else if (api == "BeginPass")
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        else
            _ = Gfx.UseTextureEmpty("init_tex", 2, 2, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
    }

    public static void Frame()
    {
        if (Check.Over()) return;
        _ = Gfx.UseBuffer("init_test", data, 1);
        _ = Gfx.UseTextureEmpty("init_tex", 2, 2, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Check.Pass();
    }
}

class TestGfxInOnInitBuffer : IGame
{
    public void Init() { TestGfxInOnInit.Init("UseBuffer"); }
    public void Frame(float dt) { TestGfxInOnInit.Frame(); }
}

class TestGfxInOnInitPass : IGame
{
    public void Init() { TestGfxInOnInit.Init("BeginPass"); }
    public void Frame(float dt) { TestGfxInOnInit.Frame(); }
}

class TestGfxInOnInitTexture : IGame
{
    public void Init() { TestGfxInOnInit.Init("UseTexture"); }
    public void Frame(float dt) { TestGfxInOnInit.Frame(); }
}
