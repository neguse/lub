// Shows only the game view (command screen:hide).
//   - In the side-by-side layout, the code windows are lined up on the same screen as the game view
//   - Showing only the game view makes the view fill the screen, hides the other windows, and moves focus to the game. The order is not changed
//   - Moving focus back to Code shows them in the original order
using Lub;
using LiderCore;

class TestGameOnly : IGame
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
        var backdrop = lider.Backdrop();
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        waited += dt;
        if (waited < 0.4f)
            return;
        waited = 0;
        var game = backdrop.Windows[0];
        var code = lider.FocusWindow();
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Test.Check(game.Content is GameView && backdrop.Windows.Count == 3 && w.ScreenOf(code) == backdrop, "not side-by-side at first");
                Test.Check(game.ContentRect is { } contentRect && Math.Abs(contentRect.W - 640) <= 1 && code.ContentRect != null, "the game is not the left half at first");
                lider.Run("screen:hide");
                Test.Check(lider.Hidden() && w.OnGame(), "screen:hide did not leave the game only");
                break;
            case 1:
                Test.Check(game.ContentRect is { } cr && cr.X == 0 && cr.Y == 0 && Math.Abs(cr.W - 1280) <= 1 && Math.Abs(cr.H - 720) <= 1,
                    $"the game does not fill the viewport: {(game.ContentRect is { } contentRectNow ? $"{contentRectNow.W}x{contentRectNow.H}" : "none")}");
                Test.Check(code.Position == null && code.ContentRect == null && lider.InspectWindow().Position == null, "the other windows are still out");
                Test.Check(backdrop.Windows[0] == game && backdrop.Windows[1] == code && backdrop.Windows[2] == lider.InspectWindow(), "the order changed while hidden");
                lider.FocusCode();
                Test.Check(!lider.Hidden() && !w.OnGame(), "the focus did not come back to the code");
                break;
            case 2:
                Test.Check(game.ContentRect is { } cr2 && Math.Abs(cr2.W - 640) <= 1, "the game did not go back to the left half");
                Test.Check(code.Position != null && code.ContentRect != null && lider.InspectWindow().Position != null, "the other windows did not come back");
                Test.Check(backdrop.Windows[0] == game && backdrop.Windows[1] == code && backdrop.Windows[2] == lider.InspectWindow(), "the order changed after showing again");
                Test.Pass();
                break;
            default:
                break;
        }
    }
}
