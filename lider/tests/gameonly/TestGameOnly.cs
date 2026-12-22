// Shows only the game view (command screen:hide).
//   - In the side-by-side layout, the code windows are lined up on the same screen as the game view
//   - Showing only the game view makes the view fill the screen, hides the other windows, and moves focus to the game. The order is not changed
//   - Moving focus back to Code shows them in the original order
using Lub;
using LiderCore;

class TestGameOnly : IGame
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
        var backdrop = Lider.Screens[0];
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        waited += dt;
        if (waited < 0.4f)
            return;
        waited = 0;
        var game = backdrop.Windows[0];
        var code = w.FocusWindow ?? throw new Exception("no focus window");
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
                Check(game.Content is GameView && backdrop.Windows.Count == 3 && w.ScreenOf(code) == backdrop, "not side-by-side at first");
                Check(game.ContentRect is { } contentRect && Math.Abs(contentRect.W - 640) <= 1 && code.ContentRect != null, "the game is not the left half at first");
                Check(Lider.Run("screen:hide") && Lider.Hidden() && w.OnGame(), "screen:hide did not leave the game only");
                break;
            case 1:
                Check(game.ContentRect is { } cr && cr.X == 0 && cr.Y == 0 && Math.Abs(cr.W - 1280) <= 1 && Math.Abs(cr.H - 720) <= 1,
                    $"the game does not fill the viewport: {(game.ContentRect is { } contentRectNow ? $"{contentRectNow.W}x{contentRectNow.H}" : "none")}");
                Check(code.Position == null && code.ContentRect == null && Lider.InspectWindow.Position == null, "the other windows are still out");
                Check(backdrop.Windows[0] == game && backdrop.Windows[1] == code && backdrop.Windows[2] == Lider.InspectWindow, "the order changed while hidden");
                Lider.FocusCode();
                Check(!Lider.Hidden() && !w.OnGame(), "the focus did not come back to the code");
                break;
            case 2:
                Check(game.ContentRect is { } cr2 && Math.Abs(cr2.W - 640) <= 1, "the game did not go back to the left half");
                Check(code.Position != null && code.ContentRect != null && Lider.InspectWindow.Position != null, "the other windows did not come back");
                Check(backdrop.Windows[0] == game && backdrop.Windows[1] == code && backdrop.Windows[2] == Lider.InspectWindow, "the order changed after showing again");
                if (!failed)
                {
                    Console.WriteLine("PASS");
                    App.Quit(0);
                }
                break;
        }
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
