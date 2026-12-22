// Windows of any content can be placed on any screen.
//   - Even when the game image window is moved to the cylinder screen in space, the game advances and the image is drawn with pixels matching the window size
//   - Pointing at a game image placed in space passes the position within that image to the game
//   - When the inspector is moved to another screen, it stays there
using Lub;
using LiderCore;

class TestAnywhere : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    int stage = 0;
    int framesBefore = 0;
    bool failed = false;
    Window? game = null;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 1280, Height = 720 });
        lider.Init();
        // Check in the overlay arrangement (the code panels laid out in a single row on the cylinder screen in space)
        _ = Lider.Arrange(Lider.Overlay);
    }

    public void Frame(float dt)
    {
        TestFrame();
        lider.Frame(dt);
    }

    void TestFrame()
    {
        // Wait for the game build
        if (failed || GameApp.Frames == 0)
            return;
        frames++;
        if (frames % 10 != 0)
            return;
        var w = Lider.Work ?? throw new Exception("no work");
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                var g = Lider.Screens[0].Windows[0];
                game = g;
                // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
                Check(g.Content is GameView && g.ContentRect != null, "the game is not on the backdrop at first");
                Lider.MoveToNextScreen(w, g);
                Check(w.ScreenOf(g) == w.CodeScreen, "the game did not move to the code screen");
                framesBefore = GameApp.Frames;
                break;
            case 1:
                Check((game ?? throw new Exception("no game")).Position != null && (game ?? throw new Exception("no game")).ContentRect == null, "the game is not placed on the code screen");
                Check(GameApp.Frames > framesBefore, "the game stopped after it moved");
                var gameNow = game ?? throw new Exception("no game");
                var px = (int)(gameNow.Size.X * PanelView.BasePxW / PanelView.BaseW * Lider.PixelRatio);
                Check(gameNow.Size.X > 0 && GameApp.Map.W == px, $"the picture is {GameApp.Map.W} px wide, want {px}");
                // Point slightly to the bottom right of the image's middle
                var at = Lider.ViewportPoint(Space.At(Lider.WindowAngle(w, gameNow) + gameNow.Size.X * 0.25f / Space.R, Lider.WindowY(w, gameNow) - gameNow.Size.Y * 0.25f, Space.R));
                lider.OnEvent(new MouseMoveEvent(new Vec2(at.X, at.Y), new Vec2(0, 0)));
                Near(GameApp.Map.X(), GameApp.Map.W * 0.75f, GameApp.Map.W * 0.02f, "the pointed x in the picture");
                Near(GameApp.Map.Y(), GameApp.Map.H * 0.75f, GameApp.Map.H * 0.02f, "the pointed y in the picture");
                // Move the inspector to the next screen
                w.FocusTo(Lider.InspectWindow);
                Check(Lider.Run("window:move-to-next-screen"), "window:move-to-next-screen did not run");
                Check(w.ScreenOf(Lider.InspectWindow) == Lider.Screens[0], "the inspector did not move to the backdrop");
                break;
            case 2:
                Check(w.ScreenOf(Lider.InspectWindow) == Lider.Screens[0], "the inspector did not stay on the backdrop");
                if (!failed)
                {
                    Console.WriteLine("PASS");
                    App.Quit(0);
                }
                break;
        }
    }

    void Near(float got, float want, float within, string message)
    {
        Check(Math.Abs(got - want) <= within, $"{message}: {got}, want {want}");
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
