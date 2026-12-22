// Alt+L (arrange:next) changes the arrangement: it toggles between the layout where code windows overlay the game view and the side-by-side layout.
//   - In the side-by-side layout, the code windows move to the background screen (a plane fixed to the viewpoint) and appear on the right half of the display
//   - In that window, pressing the middle of the right half twice in a row selects a word (where it is drawn matches where it is hit)
//   - Pressing the left half of the display does not hit the code window
//   - Grabbing a window with the right button and dragging it into the game view's tile swaps the order
//   - Alt+L again goes back to the code screen
using Lub;
using LiderCore;
using LiderEditor;

class TestTiled : IGame
{
    Lider lider = new Lider { };
    const string Word = "abcdefghijklmnopqrstuvwxyz";
    int stage = 0;
    float next = 0;
    bool failed = false;
    int id = 0;
    // Remaining time of the window's opening animation. The animation advances by dt, so with heavy frames it does not finish even when waiting in real time
    float opening = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
        lider.Init();
        // Start from the overlay layout and switch to the side-by-side layout
        _ = Lider.Arrange(Lider.Overlay);
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        opening -= dt;
        if (failed || opening > 0 || Sys.Seconds() < next)
            return;
        next = Sys.Seconds() + 0.5f;
        var (sw, sh) = Gfx.Size();
        var w = Lider.Work ?? throw new Exception("no work");
        if (stage == 0)
        {
            var path = Options.TestFile;
            Check(path != "", "--test-file is missing");
            if (failed)
                return;
            Lider.Inspector.Shown = false;
            // TODO(tcs): take the value out with is { } or is not { }
            w.FocusOn(path!);
            var focusWindow = w.FocusWindow ?? throw new Exception("no focus window");
            id = focusWindow.Code().ViewId();
            opening = 1.5f;
        }
        else if (stage == 1)
        {
            var focusWindow = w.FocusWindow ?? throw new Exception("no focus window");
            Check(w.ScreenOf(focusWindow) == w.CodeScreen, "the window did not start on the code screen");
            NextLayout();
            // TODO(tcs): NextLayout() may have put another w.FocusWindow in place
            Check(Lider.Tiled() && w.ScreenOf(focusWindow) == Lider.Screens[0], "Alt+L did not move the window to the backdrop");
            opening = 1.5f;
        }
        else if (stage == 2)
        {
            var focusWindow = w.FocusWindow ?? throw new Exception("no focus window");
            var atOrNull = focusWindow.ViewportRect;
            Check(atOrNull is { } at && Math.Abs(at.X - sw * 0.5f) <= 1 && Math.Abs(at.W - sw * 0.5f) <= 1 && at.Y == 0 && Math.Abs(at.H - sh) <= 1,
                $"the window is not the right half: {(atOrNull is { } a ? $"{a.X},{a.Y} {a.W}x{a.H}" : "none")}");
            var gameOrNull = Lider.Screens[0].Windows[0].ViewportRect;
            Check(gameOrNull is { } game && game.X == 0 && Math.Abs(game.W - sw * 0.5f) <= 1, "the game is not the left half");
            // Pressing the left half does not hit the code window
            EditorHost.Focus(id);
            focusWindow.Code().Doc().MoveTo(0, 0);
            var before = EditorHost.CursorLine(id);
            Click(sw * 0.25f, sh * 0.5f);
            Check(EditorHost.CursorLine(id) == before, $"a click on the game moved the cursor to line {EditorHost.CursorLine(id)}");
            // Pressing the middle of the right half twice selects the word there
            Click(sw * 0.75f, sh * 0.5f);
            Click(sw * 0.75f, sh * 0.5f);
            Check(EditorHost.Selection(id) == Word, $"a double click on the tiled window selected '{EditorHost.Selection(id)}'");
        }
        else if (stage == 3)
        {
            // Grabbing the window with the right button and dragging it to the left half (the game view's tile) swaps the order
            lider.OnEvent(new MouseDownEvent(MouseButton.Right, new Vec2(sw * 0.75f, sh * 0.5f)));
            lider.OnEvent(new MouseMoveEvent(new Vec2(sw * 0.25f, sh * 0.5f), new Vec2(0, 0)));
        }
        else if (stage == 4)
        {
            Check(Lider.Screens[0].Windows[0] == w.FocusWindow, "dragging the window over the game did not swap the order");
            lider.OnEvent(new MouseUpEvent(MouseButton.Right, new Vec2(sw * 0.25f, sh * 0.5f)));
        }
        else if (stage == 5)
        {
            var focusWindow = w.FocusWindow ?? throw new Exception("no focus window");
            var atOrNull = focusWindow.ViewportRect;
            Check(atOrNull is { } at && at.X == 0 && Math.Abs(at.W - sw * 0.5f) <= 1, "the dropped window is not the left half");
            var gameOrNull = Lider.Screens[0].Windows[1].ViewportRect;
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            Check(Lider.Screens[0].Windows[1].Content is GameView && gameOrNull is { } game && Math.Abs(game.X - sw * 0.5f) <= 1, "the game is not the right half");
            // Put it back
            lider.OnEvent(new MouseDownEvent(MouseButton.Right, new Vec2(sw * 0.25f, sh * 0.5f)));
            lider.OnEvent(new MouseMoveEvent(new Vec2(sw * 0.75f, sh * 0.5f), new Vec2(0, 0)));
        }
        else if (stage == 6)
        {
            lider.OnEvent(new MouseUpEvent(MouseButton.Right, new Vec2(sw * 0.75f, sh * 0.5f)));
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            Check(Lider.Screens[0].Windows[0].Content is GameView, "dragging the window back did not restore the order");
        }
        else if (stage == 7)
        {
            NextLayout();
            Check(!Lider.Tiled() && w.ScreenOf(w.FocusWindow ?? throw new Exception("no focus window")) == w.CodeScreen, "Alt+L did not move the window back");
            Check(Lider.Screens[0].Windows.Count == 1, $"the backdrop kept {Lider.Screens[0].Windows.Count} windows");
            opening = 1.5f;
        }
        else if (stage == 8)
        {
            // Back in the overlay layout, the window is in the middle of the display
            Click(sw * 0.5f, sh * 0.5f);
            Click(sw * 0.5f, sh * 0.5f);
            Check(EditorHost.Selection(id) == Word, $"a double click after going back selected '{EditorHost.Selection(id)}'");
        }
        else
        {
            Console.WriteLine("PASS");
            App.Quit(0);
            return;
        }
        if (!failed && EditorHost.LastError() != "")
            Check(false, $"editor error: {EditorHost.LastError()}");
        stage++;
    }

    // Alt+L (to the next arrangement)
    void NextLayout()
    {
        lider.OnEvent(new KeyDownEvent(15, Keys.ModAlt, 0, 0));
        lider.OnEvent(new KeyUpEvent(15, 0, 0, 0));
    }

    void Click(float x, float y)
    {
        lider.OnEvent(new MouseDownEvent(MouseButton.Left, new Vec2(x, y)));
        lider.OnEvent(new MouseUpEvent(MouseButton.Left, new Vec2(x, y)));
    }

    void Check(bool cond, string message)
    {
        if (cond || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL: {message}");
        App.Quit(1);
    }
}
