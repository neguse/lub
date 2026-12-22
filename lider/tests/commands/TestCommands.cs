// Operations are named commands, and keys and search call the same commands.
//   - Commands are listed in the Ctrl+P search, and starting with ">" shows only commands. Confirming runs the command
//   - Alt+arrow moves focus to the visually adjacent window (including the inspector and the game image)
//   - While focus is on the game, no key other than the one that brings focus back becomes a command
//   - Search is a window at the top middle of the screen; while it is shown it has focus; canceling returns to the previous window, and confirming returns to Code
using Lub;
using LiderCore;

class TestCommands : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    float waited = 0;

    public void Init()
    {
        lider.Init(1280, 720, overlay: true);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        if (Test.Failed)
            return;
        frames++;
        var w = lider.Work();
        var inspector = lider.InspectWindow();
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        // Wait until the panels and the view finish moving
        waited += dt;
        if (waited < 0.6f)
            return;
        waited = 0;
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                lider.Press(Key.P, KeyMods.Ctrl);
                Test.Check(lider.Search().Shown, "Ctrl+P did not open the search");
                Type(">inspector:toggle");
                Test.Check(lider.Search().Results.Count > 0 && lider.Search().Results[0].Command == "inspector:toggle",
                    $"the search did not find the command: {(lider.Search().Results.Count > 0 ? lider.Search().Results[0].Text : "none")}");
                Test.Check(lider.Search().Results[0].Where.Contains("[Alt+I]"), $"the key is not shown: {lider.Search().Results[0].Where}");
                foreach (var item in lider.Search().Results)
                    Test.Check(item.Command != "", $"a file is listed after '>': {item.Text}");
                lider.Press(Key.Enter);
                Test.Check(!lider.Search().Shown && w.Focused() == inspector, "committing the command did not run it");
                break;
            case 1:
                // The inspector is to the left of the code panel
                lider.Press(Key.Right, KeyMods.Alt);
                Test.Check(w.Focused() == w.FocusWindow, "Alt+Right from the inspector did not move to the code");
                lider.Press(Key.Left, KeyMods.Alt);
                Test.Check(w.Focused() == inspector, "Alt+Left from the code did not move to the inspector");
                lider.Press(Key.F1);
                Test.Check(w.OnGame(), "F1 did not move the focus to the game");
                // While focus is on the game, Alt+I goes to the game
                lider.Press(Key.I, KeyMods.Alt);
                Test.Check(w.OnGame() && lider.Inspector().Shown, "a key other than F1 ran a command while the game had the focus");
                lider.Press(Key.F1);
                Test.Check(!w.OnGame(), "F1 did not bring the focus back");
                break;
            case 2:
                lider.Run("game:pause");
                Test.Check(!lider.TryRun("no:such-command"), "an unknown command ran");
                // Search is a window, and while it is shown it has focus
                lider.Press(Key.I, KeyMods.Alt);
                Test.Check(w.Focused() == inspector, "Alt+I did not move the focus to the inspector");
                lider.Press(Key.P, KeyMods.Ctrl);
                Test.Check(lider.Search().Shown && w.Focused() == lider.SearchWindow(), "the search did not take the focus");
                break;
            case 3:
                var (sw, sh) = Gfx.Size();
                var atOrNull = lider.SearchWindow().ViewportRect;
                Test.Check(atOrNull is { } at && Math.Abs(at.X + at.W * 0.5f - sw * 0.5f) <= 1 && at.Y > 0 && at.Y < sh * 0.1f,
                    $"the search is not at the top center: {(atOrNull is { } a ? $"{a.X},{a.Y} {a.W}x{a.H}" : "none")}");
                lider.Press(Key.Escape);
                Test.Check(!lider.Search().Shown && w.Focused() == inspector, "cancelling the search did not return the focus to the inspector");
                lider.Press(Key.P, KeyMods.Ctrl);
                Type("target");
                lider.Press(Key.Enter);
                Test.Check(!lider.Search().Shown && w.Focused() == w.FocusWindow, "committing the search did not move the focus to the code");
                break;
            case 4:
                Test.Check(lider.SearchWindow().Position == null, "the closed search is still on the screen");
                Test.Pass();
                break;
            default:
                break;
        }
    }

    // Types into the search field
    void Type(string text)
    {
        foreach (var letter in text.Chars())
            lider.PressAs(Key.Unknown, 0, letter.CodeAt(0), letter.CodeAt(0));
    }
}
