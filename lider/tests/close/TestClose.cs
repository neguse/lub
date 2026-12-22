// Focus can be moved to any window, and the close operation works the same on every window.
//   - Alt+I (inspector:toggle) moves focus to the inspector if it does not have focus, and closes it if it does. If it is closed, shows it and moves focus to it
//   - Ctrl+W closes the focused window (for the inspector, focus goes back to Code; for Code, it closes the tab)
//   - Pressing the inspector body moves focus to it, and pressing the close mark in its title closes it
using Lub;
using LiderCore;

class TestClose : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    int stage = 0;
    float waited = 0;
    bool failed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 1280, Height = 720 });
        lider.Init();
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        if (failed)
            return;
        frames++;
        var w = Lider.Work ?? throw new Exception("no work");
        var inspector = Lider.InspectWindow;
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        // Wait until the panels and the view finish moving
        waited += dt;
        if (waited < 0.6f)
            return;
        waited = 0;
        var board = Lider.BoardViewport();
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Check(Lider.Inspector.Shown && w.Focused() == w.FocusWindow && w.FocusWindow != null, "the focus is not on the code at first");
                Key(12, Keys.ModAlt);
                Check(Lider.Inspector.Shown && w.Focused() == inspector, "Alt+I did not move the focus to the inspector");
                Key(12, Keys.ModAlt);
                Check(!Lider.Inspector.Shown && w.Focused() == w.FocusWindow, "Alt+I on the focused inspector did not close it");
                Key(12, Keys.ModAlt);
                Check(Lider.Inspector.Shown && w.Focused() == inspector, "Alt+I did not open the inspector with the focus");
                break;
            case 1:
                Key(26, Keys.ModCtrl);
                Check(!Lider.Inspector.Shown && w.Focused() == w.FocusWindow, "Ctrl+W did not close the focused inspector");
                Check(w.Windows().Count == 1, "Ctrl+W on the inspector closed a code window");
                Key(12, Keys.ModAlt);
                Key(Keys.F1, 0);
                Key(Keys.F1, 0);
                Check(w.Focused() == w.FocusWindow, "F1 did not bring the focus back to the code");
                break;
            case 2:
                Click((board.X + board.Z) * 0.5f, board.W - 8);
                Check(w.Focused() == inspector, "a click on the inspector did not move the focus to it");
                Key(Keys.F1, 0);
                Key(Keys.F1, 0);
                // The title band is right above the board, and its right end is the close mark
                Click((board.X + board.Z) * 0.5f, board.Y - 8);
                Check(Lider.Inspector.Shown && w.Focused() == inspector, "a click on the title did not move the focus");
                Click(board.Z - 8, board.Y - 8);
                Check(!Lider.Inspector.Shown && w.Focused() == w.FocusWindow, "a click on the close mark did not close the inspector");
                break;
            case 3:
                Key(26, Keys.ModCtrl);
                Check(w.Windows().Count == 0, "Ctrl+W on the code did not close its last tab");
                if (!failed)
                {
                    Console.WriteLine("PASS");
                    App.Quit(0);
                }
                break;
        }
    }

    void Click(float x, float y)
    {
        lider.OnEvent(new MouseDownEvent(MouseButton.Left, new Vec2(x, y)));
        lider.OnEvent(new MouseUpEvent(MouseButton.Left, new Vec2(x, y)));
    }

    void Key(int key, int mods)
    {
        lider.OnEvent(new KeyDownEvent(key, mods, 0, 0));
        lider.OnEvent(new KeyUpEvent(key, 0, 0, 0));
    }

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
