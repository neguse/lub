// App.Config names openxr, a backend that cannot draw without a window.
// tests/lub-test/Tests/Backends.cs runs it with --headless: with --backend, the pair of the flag draws and lub logs that it overrides App.Config;
// without it, App.Config is the choice, and lub stops at startup.
// The web draws with webgpu whatever App.Config says, so there it passes.
using Lub;

public static class TestBackendConfig
{
    public static void OnInit()
    {
        App.Config(new ConfigOpts { Backend = "openxr" });
    }

    public static void OnFrame(float dt)
    {
        Gfx.BeginPass(new PassOpts { Target = Gfx.MainTex, ClearColor = new float[] { 0, 0, 1, 1 } });
        Gfx.EndPass();
        Check.Pass();
    }

    public static ErrorAction OnError(string message) { return Check.OnError(message); }
}
