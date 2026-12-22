// Moving focus between the game view and Code, and hiding the screens other than the game view.
//   - F1 moves focus to the game: input goes to the game, windows stay faintly in the same place, and window contents such as compile errors keep being drawn. F1 again goes back to Code, and the windows become opaque again
//   - While focus is on the game, Zen's expanded window goes back to its original size, and expands again when going back to Code. Search is closed
//   - The screen:hide command hides the screens other than the game view, and running it again shows them. Pressing F1 while they are hidden shows them and moves focus to Code
//   - Pressing the game view moves focus to the game, and pressing a window goes back to Code
using Lub;
using LiderCore;

class TestStages : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    int stage = 0;
    float waited = 0;
    bool failed = false;
    Window? window = null;

    public void Init()
    {
        TestInit();
        lider.Init();
        // Check in the overlay layout (code windows lined up in a horizontal row on the cylindrical screen in space)
        _ = Lider.Arrange(Lider.Overlay);
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 1280, Height = 720 });
    }

    void TestFrame(float dt)
    {
        if (failed)
            return;
        frames++;
        var w = Lider.Work ?? throw new Exception("no work");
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
        var windowNow = window ?? w.Windows()[0];
        window = windowNow;
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Check(!w.OnGame() && !Lider.Hidden() && Lider.Opacity == 1, "not editing at first");
                Key(Keys.Return, Keys.ModAlt);
                break;
            case 1:
                Check(windowNow.PxW > PanelView.BasePxW, $"Alt+Enter did not widen the window: {windowNow.PxW}");
                Lider.Search.Open(w);
                Key(Keys.F1, 0);
                Check(w.OnGame() && !Lider.Hidden(), "F1 did not hand the input to the game");
                Check(!Lider.Search.Shown, "the search stayed open");
                w.BuildFailed($"{path}(3,1): error CS0001: broken");
                break;
            case 2:
                Check(Lider.Opacity < 0.5f && Lider.Opacity > 0, $"the windows are not faint: {Lider.Opacity}");
                Check(windowNow.PxW == PanelView.BasePxW, $"the Zen window stays wide: {windowNow.PxW}");
                Check(Lider.Panel(windowNow).Errors.Count == 1, "the window did not take the error");
                Key(Keys.F1, 0);
                Check(!w.OnGame(), "F1 did not return to editing");
                break;
            case 3:
                Check(Lider.Opacity == 1, $"the windows did not come back: {Lider.Opacity}");
                Check(windowNow.PxW > PanelView.BasePxW, $"Zen did not come back: {windowNow.PxW}");
                Key(Keys.F1, 0);
                _ = Lider.Run("screen:hide");
                Check(w.OnGame() && Lider.Hidden(), "screen:hide did not show the game only");
                break;
            case 4:
                _ = Lider.Run("screen:hide");
                Check(w.OnGame() && !Lider.Hidden(), "screen:hide did not show the screens again");
                _ = Lider.Run("screen:hide");
                Key(Keys.F1, 0);
                Check(!w.OnGame() && !Lider.Hidden(), "F1 did not return from the game only to editing");
                break;
            case 5:
                // Pressing the game view (where there is no window) moves focus to the game, and pressing a window goes back to Code
                Click(2, 2);
                Check(w.OnGame() && w.Focused() != windowNow, "a click on the game did not move the focus to the game");
                Check(w.FocusWindow == windowNow, "the code window was forgotten");
                break;
            case 6:
                Click(Lider.CaretViewport.X + 4, Lider.CaretViewport.Y + 4);
                Check(!w.OnGame() && w.Focused() == windowNow, "a click on the window did not move the focus to the code");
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
