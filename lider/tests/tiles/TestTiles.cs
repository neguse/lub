// User operations change the settings of the tiling rule (MainStack).
//   - In the side-by-side layout at startup, the first window (the game view) is in the left column and the rest are stacked in the right column
//   - Using a command to increase the number of windows lined up one per column at the front adds columns (game view | Code | Inspector). Decreasing it goes back
//   - Dragging a column border (the right edge of a window) with the mouse changes the column width ratio
//   - Dragging the border between stacked windows (the bottom edge) changes the height ratio
//   - A command can change the width of the focused window (for the rightmost column, the left border moves)
//   - Changed settings appear in the written form of the rule, and reloading gives the same layout
//   - Zooming (the wheel outside windows) does not move the flat screen
using Lub;
using LiderCore;

class TestTiles : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    int stage = 0;
    bool failed = false;
    PixelRect? kept = null;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 1200, Height = 600 });
        lider.Init();
    }

    public void Frame(float dt)
    {
        TestFrame();
        lider.Frame(dt);
    }

    void TestFrame()
    {
        if (failed)
            return;
        frames++;
        var w = Lider.Work ?? throw new Exception("no work");
        var backdrop = Lider.Screens[0];
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        // After each operation, wait until the layout is redone and the rectangles on the display are settled
        if (frames < 10 || frames % 5 != 0)
            return;
        var game = backdrop.Windows[0];
        var code = w.FocusWindow ?? throw new Exception("no focus window");
        var inspector = Lider.InspectWindow;
        var g = game.ViewportRect;
        var c = code.ViewportRect;
        var i = inspector.ViewportRect;
        Check(g != null && c != null && i != null, $"a window on the backdrop has no rectangle at stage {stage}");
        if (failed)
            return;
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Check(Near((g ?? throw new Exception("no g")).W, 600) && Near((c ?? throw new Exception("no c")).X, 600) && Near((c ?? throw new Exception("no c")).W, 600) && Near((c ?? throw new Exception("no c")).H, 300) && Near((i ?? throw new Exception("no i")).X, 600) && Near((i ?? throw new Exception("no i")).Y, 300),
                    $"at first: game {Show(g ?? throw new Exception("no g"))} code {Show(c ?? throw new Exception("no c"))} inspector {Show(i ?? throw new Exception("no i"))}");
                _ = Lider.Run("layout:more-mains");
                break;
            case 1:
                Check(Near((g ?? throw new Exception("no g")).W, 400) && Near((c ?? throw new Exception("no c")).X, 400) && Near((c ?? throw new Exception("no c")).W, 400) && Near((c ?? throw new Exception("no c")).H, 600) && Near((i ?? throw new Exception("no i")).X, 800) && Near((i ?? throw new Exception("no i")).H, 600),
                    $"with two mains: game {Show(g ?? throw new Exception("no g"))} code {Show(c ?? throw new Exception("no c"))} inspector {Show(i ?? throw new Exception("no i"))}");
                _ = Lider.Run("layout:fewer-mains");
                break;
            case 2:
                var gNow = g ?? throw new Exception("no g");
                Check(Near((g ?? throw new Exception("no g")).W, 600) && Near((c ?? throw new Exception("no c")).H, 300), $"back to one main: game {Show(gNow)} code {Show(c ?? throw new Exception("no c"))}");
                // Press just outside the right edge of the game view and drag left
                Mouse(EventKind.MouseButtonDown, gNow.X + gNow.W + 3, 150);
                Mouse(EventKind.MouseMotion, 450, 150);
                Mouse(EventKind.MouseButtonUp, 450, 150);
                Check(w.Focused() == code, "dragging an edge moved the focus");
                break;
            case 3:
                var cNow = c ?? throw new Exception("no c");
                Check(Near((g ?? throw new Exception("no g")).W, 450) && Near((c ?? throw new Exception("no c")).X, 450) && Near((c ?? throw new Exception("no c")).W, 750) && Near((i ?? throw new Exception("no i")).W, 750),
                    $"after dragging the column edge: game {Show(g ?? throw new Exception("no g"))} code {Show(cNow)} inspector {Show(i ?? throw new Exception("no i"))}");
                // Press just outside the bottom edge of Code and drag down
                Mouse(EventKind.MouseButtonDown, 800, cNow.Y + cNow.H + 3);
                Mouse(EventKind.MouseMotion, 800, 420);
                Mouse(EventKind.MouseButtonUp, 800, 420);
                break;
            case 4:
                Check(Near((c ?? throw new Exception("no c")).H, 420) && Near((i ?? throw new Exception("no i")).Y, 420) && Near((i ?? throw new Exception("no i")).H, 180),
                    $"after dragging the stacked edge: code {Show(c ?? throw new Exception("no c"))} inspector {Show(i ?? throw new Exception("no i"))}");
                var text = Layouts.Describe(backdrop.Layout);
                Check(text.Contains("mains=1") && text.Contains("widths=") && text.Contains("heights="), $"the layout is written as {text}");
                var gNow2 = g ?? throw new Exception("no g");
                var before = gNow2.W;
                backdrop.Layout = Layouts.Parse(text);
                backdrop.Arrange();
                Check(Near(game.Size.X / backdrop.Size.X * 1200, before), $"the layout read back differs: {Layouts.Describe(backdrop.Layout)}");
                // Focus is on Code (the rightmost column). Widening it moves the left border
                _ = Lider.Run("window:widen");
                break;
            case 5:
                var gNow3 = g ?? throw new Exception("no g");
                Check((g ?? throw new Exception("no g")).W < 445 && Near((c ?? throw new Exception("no c")).X, (g ?? throw new Exception("no g")).W) && Near((c ?? throw new Exception("no c")).X + (c ?? throw new Exception("no c")).W, 1200), $"after window:widen: game {Show(gNow3)} code {Show(c ?? throw new Exception("no c"))}");
                // Zooming (the wheel outside windows) does not move the flat screen
                kept = gNow3;
                // The test cannot set the mouse position (the wheel is received at the current position), so it is sent while dragging an edge (while lider receives the mouse input)
                Lider.StartEdge(game, 1);
                lider.OnEvent(new MouseWheelEvent(new Vec2(0, 3)));
                Lider.EndEdge();
                break;
            case 6:
                Check(Near((g ?? throw new Exception("no g")).X, (kept ?? throw new Exception("no kept")).X) && Near((g ?? throw new Exception("no g")).W, (kept ?? throw new Exception("no kept")).W) && Near((g ?? throw new Exception("no g")).H, (kept ?? throw new Exception("no kept")).H), $"zooming moved the plane screen: game {Show(kept ?? throw new Exception("no kept"))} -> {Show(g ?? throw new Exception("no g"))}");
                Console.WriteLine("PASS");
                App.Quit(0);
                break;
        }
    }

    static bool Near(float a, float b)
    {
        return Math.Abs(a - b) <= 2;
    }

    static string Show(PixelRect r)
    {
        return $"{r.X},{r.Y} {r.W}x{r.H}";
    }

    void Mouse(EventKind kind, float x, float y)
    {
        // TODO(tcs): an InputEvent is one of several record structs: new KeyDownEvent(…), new MouseMoveEvent(…)
        lider.OnEvent(new InputEvent { Kind = kind, Button = 1, X = x, Y = y });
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
