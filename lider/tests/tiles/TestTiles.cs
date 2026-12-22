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
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    PixelRect? kept = null;

    public void Init()
    {
        lider.Init(1200, 600);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame();
        lider.Frame(dt);
    }

    void TestFrame()
    {
        if (Test.Failed)
            return;
        frames++;
        var w = lider.Work();
        var backdrop = lider.Backdrop();
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        // After each operation, wait until the layout is redone and the rectangles on the display are settled
        if (frames < 10 || frames % 5 != 0)
            return;
        var game = backdrop.Windows[0];
        var code = lider.FocusWindow();
        var inspector = lider.InspectWindow();
        if (game.ViewportRect is not { } g || code.ViewportRect is not { } c || inspector.ViewportRect is not { } i)
        {
            Test.Check(false, $"a window on the backdrop has no rectangle at stage {stage}");
            return;
        }
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Test.Check(Near(g.W, 600) && Near(c.X, 600) && Near(c.W, 600) && Near(c.H, 300) && Near(i.X, 600) && Near(i.Y, 300),
                    $"at first: game {Show(g)} code {Show(c)} inspector {Show(i)}");
                lider.Run("layout:more-mains");
                break;
            case 1:
                Test.Check(Near(g.W, 400) && Near(c.X, 400) && Near(c.W, 400) && Near(c.H, 600) && Near(i.X, 800) && Near(i.H, 600),
                    $"with two mains: game {Show(g)} code {Show(c)} inspector {Show(i)}");
                lider.Run("layout:fewer-mains");
                break;
            case 2:
                Test.Check(Near(g.W, 600) && Near(c.H, 300), $"back to one main: game {Show(g)} code {Show(c)}");
                // Press just outside the right edge of the game view and drag left
                lider.MouseDown(g.X + g.W + 3, 150);
                lider.MouseMove(450, 150);
                lider.MouseUp(450, 150);
                Test.Check(w.Focused() == code, "dragging an edge moved the focus");
                break;
            case 3:
                Test.Check(Near(g.W, 450) && Near(c.X, 450) && Near(c.W, 750) && Near(i.W, 750),
                    $"after dragging the column edge: game {Show(g)} code {Show(c)} inspector {Show(i)}");
                // Press just outside the bottom edge of Code and drag down
                lider.MouseDown(800, c.Y + c.H + 3);
                lider.MouseMove(800, 420);
                lider.MouseUp(800, 420);
                break;
            case 4:
                Test.Check(Near(c.H, 420) && Near(i.Y, 420) && Near(i.H, 180),
                    $"after dragging the stacked edge: code {Show(c)} inspector {Show(i)}");
                var text = Layouts.Describe(backdrop.Layout);
                Test.Check(text.Contains("mains=1") && text.Contains("widths=") && text.Contains("heights="), $"the layout is written as {text}");
                var before = g.W;
                backdrop.Layout = Layouts.Parse(text);
                backdrop.Arrange();
                Test.Check(Near(game.Size.X / backdrop.Size.X * 1200, before), $"the layout read back differs: {Layouts.Describe(backdrop.Layout)}");
                // Focus is on Code (the rightmost column). Widening it moves the left border
                lider.Run("window:widen");
                break;
            case 5:
                Test.Check(g.W < 445 && Near(c.X, g.W) && Near(c.X + c.W, 1200), $"after window:widen: game {Show(g)} code {Show(c)}");
                // Zooming (the wheel outside windows) does not move the flat screen
                kept = g;
                // The test cannot set the mouse position (the wheel is received at the current position), so it is sent while dragging an edge (while lider receives the mouse input)
                lider.StartEdge(game, 1);
                lider.MouseWheel(3);
                lider.EndEdge();
                break;
            case 6:
                Test.Check(kept is { } old && Near(g.X, old.X) && Near(g.W, old.W) && Near(g.H, old.H), $"zooming moved the plane screen: game {(kept is { } was ? Show(was) : "")} -> {Show(g)}");
                Test.Pass();
                break;
            default:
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
}
