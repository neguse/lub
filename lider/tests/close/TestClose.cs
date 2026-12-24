// Focus can be moved to any window, and the close operation works the same on every window.
//   - Alt+I (inspector:toggle) moves focus to the inspector if it does not have focus, and closes it if it does. If it is closed, shows it and moves focus to it
//   - Ctrl+W closes the focused window (for the inspector, focus goes back to Code; for Code, it closes the tab)
//   - Pressing the inspector body moves focus to it, and pressing the close mark in its title closes it
using Lub;
using LiderCore;

class TestClose : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    float waited = 0;

    public void Init()
    {
        lider.Init(1280, 720);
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
        var board = lider.BoardViewport();
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Test.Check(lider.Inspector().Shown && w.Focused() == w.FocusWindow && w.FocusWindow != null, "the focus is not on the code at first");
                lider.Press(Key.I, KeyMods.Alt);
                Test.Check(lider.Inspector().Shown && w.Focused() == inspector, "Alt+I did not move the focus to the inspector");
                lider.Press(Key.I, KeyMods.Alt);
                Test.Check(!lider.Inspector().Shown && w.Focused() == w.FocusWindow, "Alt+I on the focused inspector did not close it");
                lider.Press(Key.I, KeyMods.Alt);
                Test.Check(lider.Inspector().Shown && w.Focused() == inspector, "Alt+I did not open the inspector with the focus");
                break;
            case 1:
                lider.Press(Key.W, KeyMods.Ctrl);
                Test.Check(!lider.Inspector().Shown && w.Focused() == w.FocusWindow, "Ctrl+W did not close the focused inspector");
                Test.Check(w.Windows().Count == 1, "Ctrl+W on the inspector closed a code window");
                lider.Press(Key.I, KeyMods.Alt);
                lider.Press(Key.F1);
                lider.Press(Key.F1);
                Test.Check(w.Focused() == w.FocusWindow, "F1 did not bring the focus back to the code");
                break;
            case 2:
                lider.Click((board.X + board.Z) * 0.5f, board.W - 8);
                Test.Check(w.Focused() == inspector, "a click on the inspector did not move the focus to it");
                lider.Press(Key.F1);
                lider.Press(Key.F1);
                // The title band is right above the board, and its right end is the close mark
                lider.Click((board.X + board.Z) * 0.5f, board.Y - 8);
                Test.Check(lider.Inspector().Shown && w.Focused() == inspector, "a click on the title did not move the focus");
                lider.Click(board.Z - 8, board.Y - 8);
                Test.Check(!lider.Inspector().Shown && w.Focused() == w.FocusWindow, "a click on the close mark did not close the inspector");
                break;
            case 3:
                lider.Press(Key.W, KeyMods.Ctrl);
                Test.Check(w.Windows().Count == 0, "Ctrl+W on the code did not close its last tab");
                Test.Pass();
                break;
            default:
                break;
        }
    }
}
