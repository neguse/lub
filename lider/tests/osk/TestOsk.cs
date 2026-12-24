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
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        waited += dt;
        if (waited < 0.4f)
            return;
        waited = 0;
        var osk = lider.Keyboard();
        var window = lider.KeyboardWindow();
        var doc = lider.FocusWindow().Code().Doc();
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Test.Check(!osk.Shown && w.ScreenOf(window) == null, "the keyboard is out at first");
                lider.Run("keyboard:toggle");
                Test.Check(osk.Shown, "keyboard:toggle did not show the keyboard");
                break;
            case 1:
                Test.Check(w.ScreenOf(window) != null && window.Position != null && window.Size.X > 0, "the keyboard window is not placed");
                Press("h");
                Press("Shift");
                Test.Check((osk.Mods & KeyMods.Shift) != 0, "Shift is not held for the next key");
                // While Shift is active, character keys type uppercase characters
                Press("I");
                Test.Check(osk.Mods == 0, "Shift is still held after a key");
                Press("1");
                break;
            case 2:
                Test.Check(doc.Text(0).StartsWith("hI1"), $"typed '{doc.Text(0)}', want 'hI1'");
                Press("Ctrl");
                Press("p");
                Test.Check(lider.Search().Shown, "Ctrl then P did not open the search");
                Press("Esc");
                Test.Check(!lider.Search().Shown, "Esc did not close the search");
                Press("F1");
                Test.Check(w.OnGame(), "F1 did not move the focus to the game");
                break;
            case 3:
                Press("F1");
                Test.Check(!w.OnGame(), "F1 on the keyboard did not bring the focus back from the game");
                lider.Run("keyboard:toggle");
                Test.Check(!osk.Shown, "keyboard:toggle did not hide the keyboard");
                break;
            case 4:
                Test.Check(w.ScreenOf(window) == null && window.Position == null, "the keyboard window is still on a screen");
                Test.Pass();
                break;
            default:
                break;
        }
    }

    // Press the middle of the key labeled with the character, with the left mouse button
    void Press(string label)
    {
        var osk = lider.Keyboard();
        var window = lider.KeyboardWindow();
        if (lider.Work().ScreenOf(window) is not { } screen || window.Position is not { } position)
        {
            Test.Check(false, "the keyboard is not out");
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
                    var at = lider.SurfacePx(screen, position.X + (u - 0.5f) * window.Size.X, position.Y + (0.5f - v) * window.Size.Y);
                    lider.Click(at.X, at.Y);
                    return;
                }
                left += key.W;
            }
        }
        Test.Check(false, $"no key {label}");
    }
}
