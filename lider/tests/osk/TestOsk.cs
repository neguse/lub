// On-screen keyboard: pressing its keys works the same as a connected keyboard.
//   - The keyboard:toggle command shows and hides it
//   - Pressing a character key puts the character into the focused Code
//   - Shift applies only to the next keystroke
//   - Pressing Ctrl and then P opens search. Esc closes it
//   - F1 moves focus to the game, the keyboard can still be pressed meanwhile, and F1 again goes back
using Lub;
using LiderCore;

class TestOsk : IGame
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
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        waited += dt;
        if (waited < 0.4f)
            return;
        waited = 0;
        var osk = Lider.Keyboard;
        var window = Lider.KeyboardWindow;
        var focusWindow = w.FocusWindow ?? throw new Exception("no focus window");
        var doc = focusWindow.Code().Doc();
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Check(!osk.Shown && w.ScreenOf(window) == null, "the keyboard is out at first");
                Check(Lider.Run("keyboard:toggle") && osk.Shown, "keyboard:toggle did not show the keyboard");
                break;
            case 1:
                Check(w.ScreenOf(window) != null && window.Position != null && window.Size.X > 0, "the keyboard window is not placed");
                Press("h");
                Press("Shift");
                Check((osk.Mods & Keys.ModShift) != 0, "Shift is not held for the next key");
                // While Shift is active, character keys type uppercase characters
                Press("I");
                Check(osk.Mods == 0, "Shift is still held after a key");
                Press("1");
                break;
            case 2:
                Check(doc.Text(0).StartsWith("hI1"), $"typed '{doc.Text(0)}', want 'hI1'");
                Press("Ctrl");
                Press("p");
                Check(Lider.Search.Shown, "Ctrl then P did not open the search");
                Press("Esc");
                Check(!Lider.Search.Shown, "Esc did not close the search");
                Press("F1");
                Check(w.OnGame(), "F1 did not move the focus to the game");
                break;
            case 3:
                Press("F1");
                Check(!w.OnGame(), "F1 on the keyboard did not bring the focus back from the game");
                Check(Lider.Run("keyboard:toggle") && !osk.Shown, "keyboard:toggle did not hide the keyboard");
                break;
            case 4:
                Check(w.ScreenOf(window) == null && window.Position == null, "the keyboard window is still on a screen");
                if (!failed)
                {
                    Console.WriteLine("PASS");
                    App.Quit(0);
                }
                break;
        }
    }

    // Press the middle of the key labeled with the character, with the left mouse button
    void Press(string label)
    {
        var osk = Lider.Keyboard;
        var window = Lider.KeyboardWindow;
        var work = Lider.Work ?? throw new Exception("no work");
        if (work.ScreenOf(window) is not { } screen || window.Position is not { } position)
        {
            Check(false, "the keyboard is not out");
            return;
        }
        for (var r = 0; r < osk.Rows.Count; r++)
        {
            var left = 0.0f;
            foreach (var key in osk.Rows[r])
            {
                if (osk.Label(key) == label)
                {
                    var u = (left + key.W * 0.5f) / Osk.Units;
                    var v = (r + 0.5f) / osk.Rows.Count;
                    var at = Lider.SurfacePx(screen, position.X + (u - 0.5f) * window.Size.X, position.Y + (0.5f - v) * window.Size.Y);
                    lider.OnEvent(new MouseDownEvent(MouseButton.Left, new Vec2(at.X, at.Y)));
                    lider.OnEvent(new MouseUpEvent(MouseButton.Left, new Vec2(at.X, at.Y)));
                    return;
                }
                left += key.W;
            }
        }
        Check(false, $"no key {label}");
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
