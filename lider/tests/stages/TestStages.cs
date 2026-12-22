// Moving focus between the game view and Code, and hiding the screens other than the game view.
//   - F1 moves focus to the game: input goes to the game, windows stay faintly in the same place, and window contents such as compile errors keep being drawn. F1 again goes back to Code, and the windows become opaque again
//   - While focus is on the game, Zen's expanded window goes back to its original size, and expands again when going back to Code. Search is closed
//   - The screen:hide command hides the screens other than the game view, and running it again shows them. Pressing F1 while they are hidden shows them and moves focus to Code
//   - Pressing the game view moves focus to the game, and pressing a window goes back to Code
using Lub;
using LiderCore;

class TestStages : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    float waited = 0;
    Window? window = null;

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
        var path = Options.TestFile;
        if (frames == 2)
            w.FocusOn(path);
        if (frames < 6)
            return;
        waited += dt;
        // Wait until the window opacity animation finishes
        if (waited < 0.6f)
            return;
        waited = 0;
        // The first window that was there, also when another has the focus
        var code = window ?? w.Windows()[0];
        window = code;
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Test.Check(!w.OnGame() && !lider.Hidden() && lider.Opacity() == 1, "not editing at first");
                lider.Press(Key.Enter, KeyMods.Alt);
                break;
            case 1:
                Test.Check(code.PxW > PanelView.BasePxW, $"Alt+Enter did not widen the window: {code.PxW}");
                lider.Search().Open(w);
                lider.Press(Key.F1);
                Test.Check(w.OnGame() && !lider.Hidden(), "F1 did not hand the input to the game");
                Test.Check(!lider.Search().Shown, "the search stayed open");
                w.TakeErrors([new BuildError(path, 3, 1, "broken")]);
                break;
            case 2:
                Test.Check(lider.Opacity() < 0.5f && lider.Opacity() > 0, $"the windows are not faint: {lider.Opacity()}");
                Test.Check(code.PxW == PanelView.BasePxW, $"the Zen window stays wide: {code.PxW}");
                Test.Check(lider.Panel(code).Errors.Count == 1, "the window did not take the error");
                lider.Press(Key.F1);
                Test.Check(!w.OnGame(), "F1 did not return to editing");
                break;
            case 3:
                Test.Check(lider.Opacity() == 1, $"the windows did not come back: {lider.Opacity()}");
                Test.Check(code.PxW > PanelView.BasePxW, $"Zen did not come back: {code.PxW}");
                lider.Press(Key.F1);
                lider.Run("screen:hide");
                Test.Check(w.OnGame() && lider.Hidden(), "screen:hide did not show the game only");
                break;
            case 4:
                lider.Run("screen:hide");
                Test.Check(w.OnGame() && !lider.Hidden(), "screen:hide did not show the screens again");
                lider.Run("screen:hide");
                lider.Press(Key.F1);
                Test.Check(!w.OnGame() && !lider.Hidden(), "F1 did not return from the game only to editing");
                break;
            case 5:
                // Pressing the game view (where there is no window) moves focus to the game, and pressing a window goes back to Code
                lider.Click(2, 2);
                Test.Check(w.OnGame() && w.Focused() != code, "a click on the game did not move the focus to the game");
                Test.Check(w.FocusWindow == code, "the code window was forgotten");
                break;
            case 6:
                lider.Click(lider.CaretViewport().X + 4, lider.CaretViewport().Y + 4);
                Test.Check(!w.OnGame() && w.Focused() == code, "a click on the window did not move the focus to the code");
                Test.Pass();
                break;
            default:
                break;
        }
    }
}
