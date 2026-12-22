// App.Config names openxr, a backend that cannot draw without a window.
// tests/lub-test/Tests/Backends.cs runs it with --headless: with --backend, the pair of the flag draws and lub logs that it overrides App.Config;
// without it, App.Config is the choice, and lub stops at startup.
// The web draws with webgpu whatever App.Config says, so there it passes.
using Lub;

class TestBackendConfig : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions { Backend = "openxr" });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 1) });
        Gfx.EndPass();
        Check.Pass();
    }
}
