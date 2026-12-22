// The shaders the windows use are declared before any file window is open.
// If shader creation starts on the frame that first opens a file, that frame stalls while they are created.
// Declaring a key again with another version in the same frame is an error, so the test declares each of them after lider and looks for that error.
using Lub;
using LiderCore;

class TestPanelShaders : IGame
{
    const string Vs = "[shader(\"vertex\")] float4 vs_main() : SV_Position { return float4(0, 0, 0, 1); }\n";
    const string Fs = "[shader(\"fragment\")] float4 fs_main() : SV_Target { return float4(0, 0, 0, 0); }\n";
    static readonly List<string> Keys = ["lider_panel_clear", "lider_panel_copy"];

    LiderTest lider = new LiderTest { };
    int frames = 0;
    // The key that the last frame declared again
    int asked = -1;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        var error = App.TakeError() ?? "";
        if (asked < 0)
            Test.Check(error == "", error);
        else
            Test.Check(error.Contains(Keys[asked]) && error.Contains("different versions"), $"{Keys[asked]} is not declared before the first window opens: {error}");
        lider.Frame(dt);
        frames++;
        if (frames < 3)
            return;
        Test.Check(lider.Work().Windows().Count == 0, "a window is open already");
        asked++;
        if (asked < Keys.Count)
            _ = Gfx.UseShader(Keys[asked], Vs, Fs, 2);
        else
            Test.Pass();
    }
}
