// The shaders the windows use are declared before any file window is open.
// If shader creation starts on the frame that first opens a file, that frame stalls while they are created.
// Declaring a key again with another version in the same frame is an error, so the test declares each of them after lider and looks for that error.
// The key of a draw names its two functions as the compiler does: the method that hands a function over, and the place of the function among those of the method.
using Lub;
using LiderCore;

class TestPanelShaders : IGame
{
    static readonly List<string> Keys =
    [
        "LiderCore.PanelView.ClearBands#0 + LiderCore.PanelView.ClearBands#1",
        "Lubx.Fill.Paint#0 + LiderCore.PanelView.Copy#0",
        "LiderCore.Quad3d.Part#0 + LiderCore.Quad3d.Part#1",
        "LiderCore.Quad3d.Curved#0 + LiderCore.Quad3d.Curved#1",
        "LiderCore.Quad3d.Round#0 + LiderCore.Quad3d.Round#1",
    ];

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
            _ = Gfx.UseShaderMade(Keys[asked], "", "", 1);
        else
            Test.Pass();
    }
}
