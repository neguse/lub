// Windows lined up on the cylinder, and focus on the window being looked at.
//   - Moving a tab to the right from the rightmost window lines up 2 windows, and the second is placed right next to the first
//   - Windows do not overlap even when their size changes
//   - Alt + left/right and Alt + digit move focus, and Alt + Shift + left/right changes the order
//   - When a grabbed window passes the center of its neighbor, the order swaps, and releasing it settles it into the row
//   - Closing closes the gap and moves focus to the right neighbor. Closing a closed window again does nothing
//   - Alt released while lider is hidden does not stay held after lider is shown again
//   - The flat view moves until the focused window fits in it (Space.FollowX). The XR direction cue appears only outside the field of view (Space.OffView)
//   - Focus moves to the window being looked at after it has been looked at for Workspace.LookSeconds
//   - For Workspace.QuietSeconds after typing, focus does not move even when looking
//   - Pressing Escape in a window with one tab closes the window, and focus moves to a remaining window
//   - The window title shows the path from Root and the unsaved mark
//   - Pressing the title moves focus, and pressing the close mark closes the window (even a window without focus). Unsaved text remains after closing
using Lub;
using LiderCore;
using LiderEditor;

class TestWindows : IGame
{
    Lider lider = new Lider { };
    bool ran = false;
    bool failed = false;

    public void Init()
    {
        TestInit();
        lider.Init();
        // Put the inspector away so the first code window is at the head of the row
        Lider.Inspector.Shown = false;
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
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    // Keep looking at window while advancing time
    static void LookFor(Workspace w, Window window, float seconds)
    {
        var dt = 0.05f;
        for (var t = 0.0f; t < seconds - 0.001f; t += dt)
        {
            w.Tick(dt);
            w.Look(window, dt);
        }
    }

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var target = Options.TestFile;
        var w = Lider.Work;
        Check(target != "" && w != null, "--test-file or the workspace is missing");
        if (failed)
            return;
        // TODO(tcs): take the value out with is { } or is not { }
        var second = target!.Replace("Target.cs", "Second.cs");
        var wNow = w ?? throw new Exception("no w");
        wNow.FocusOn(target);
        var focusWindow = wNow.FocusWindow ?? throw new Exception("no focus window");
        var first = focusWindow;
        wNow.FocusOn(second);
        wNow.MoveTab(1);
        // TODO(tcs): w.FocusOn() may have put another w.FocusWindow in place
        var next = focusWindow;
        Check(wNow.Windows().Count == 2 && first != next, "moving a tab right of the last window did not make two windows");
        var a = Lider.WindowAngle(wNow, first);
        var b = Lider.WindowAngle(wNow, next);
        Check(b > a + PanelView.BaseW / Space.R, $"the second window is not right of the first: {a}, {b}");
        wNow.FocusOn(target);
        Check(wNow.Windows().Count == 2 && focusWindow == first, "opening an open file made another window");
        wNow.FocusOn(second);

        LookFor(wNow, first, Workspace.LookSeconds * 0.5f);
        Check(focusWindow == next, "focus moved before looking long enough");
        LookFor(wNow, first, Workspace.LookSeconds);
        Check(focusWindow == first, "focus did not move to the window looked at");

        _ = wNow.Key(Keys.A, true);
        _ = wNow.Key(Keys.A, false);
        LookFor(wNow, next, Workspace.QuietSeconds * 0.8f);
        Check(focusWindow == first, "focus moved while typing");
        LookFor(wNow, next, Workspace.QuietSeconds);
        Check(focusWindow == next, "focus did not move after the typing stopped");

        _ = Lider.Run("window:close");
        Check(wNow.Windows().Count == 1 && focusWindow == first, "window:close did not close the focused window");

        CheckStrip(wNow, first, target, second);
        // TODO(tcs): w.FocusOn() may have put another w.FocusWindow in place
        first = focusWindow;

        wNow.FocusOn(second);
        wNow.MoveTab(1);
        // TODO(tcs): w.FocusOn() may have put another w.FocusWindow in place
        next = focusWindow;
        Check(wNow.Title(next) == "Second.cs", $"the title is not the path under the root: {wNow.Title(next)}");
        Press(wNow, next, 0.5f);
        Check(focusWindow == next, "pressing the title changed the focus to the wrong window");
        Press(wNow, first, 0.5f);
        Check(focusWindow == first, "pressing the title did not move the focus");
        EditorHost.Insert(next.Code().ViewId(), "// x\n");
        Check(wNow.Title(next) == "Second.cs *", $"the title does not mark the unsaved text: {wNow.Title(next)}");
        Press(wNow, next, 0.99f);
        Check(wNow.Windows().Count == 1 && focusWindow == first, "the close mark did not close a window without focus");
        wNow.FocusOn(second);
        // TODO(tcs): w.FocusOn() may have put another w.FocusWindow in place
        Check(focusWindow.Code().Doc().Text(0) == "// x", "closing lost the unsaved text");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    void CheckStrip(Workspace w, Window first, string target, string second)
    {
        var third = target.Replace("Target.cs", "Third.cs");
        var b = first;
        w.FocusWindow = b;
        w.FocusOn(second);
        w.MoveTab(1);
        // TODO(tcs): w.FocusOn() may have put another w.FocusWindow in place
        w.FocusOn(third);
        w.MoveTab(1);
        // TODO(tcs): w.FocusOn() may have put another w.FocusWindow in place
        var c = b;
        _ = Lider.Run("window:move-back");
        Check(Order(w) == "Target Third Second", $"the windows are not in order: {Order(w)}");
        c.Scale = 2;
        w.Arrange(null);
        var a0 = Lider.WindowAngle(w, first);
        var a1 = Lider.WindowAngle(w, c);
        var a2 = Lider.WindowAngle(w, b);
        Check(a0 == 0, "the first window is not at the origin");
        Near((a1 - a0) * Space.R, PanelView.BaseW * (first.Scale + c.Scale) * 0.5f + Strip.Gap, "the gap after the first window");
        Near((a2 - a1) * Space.R, PanelView.BaseW * (c.Scale + b.Scale) * 0.5f + Strip.Gap, "the gap after the scaled window");
        c.Scale = 1;

        w.FocusWindow = first;
        _ = Lider.Run("window:focus-left");
        Check(w.FocusWindow == first, "Alt+Left at the left end moved the focus");
        _ = Lider.Run("window:focus-right");
        Check(w.FocusWindow == c, "Alt+Right did not move to the neighbour");
        _ = Lider.Run("window:focus-3");
        Check(w.FocusWindow == b, "Alt+3 did not move to the third window");
        _ = Lider.Run("window:move-back");
        Check(Order(w) == "Target Second Third" && w.FocusWindow == b, $"Alt+Shift+Left did not reorder: {Order(w)}");

        w.Arrange(null);
        var grab = new Grab { };
        var position = first.Position ?? throw new Exception("no position");
        grab.Start(first, position.X, 0);
        var p = b.Position ?? throw new Exception("no position");
        grab.Move(p.X + 0.01f, 0.2f);
        w.Arrange(first);
        Check(Order(w) == "Second Target Third", $"dragging over the neighbour's center did not reorder: {Order(w)}");
        // TODO(tcs): grab.Move() may have put another first.Position in place
        Check(position.Y == 0.2f, "the held window did not stay at the pointer");
        grab.Release();
        w.Arrange(null);
        // TODO(tcs): grab.Move() may have put another first.Position in place
        // TODO(tcs): grab.Move() may have put another b.Position in place
        Check(position.Y == 0 && p.X == 0, "the window did not settle in the row");

        w.FocusWindow = first;
        var positionNow = c.Position ?? throw new Exception("no position");
        var keep = positionNow.X;
        w.Close(first);
        w.Arrange(null);
        Check(w.FocusWindow == c && positionNow.X < keep, "closing did not close the gap or focus the right neighbour");
        w.Close(c);
        Check(w.FocusWindow == b, "closing the right end did not focus the left neighbour");
        w.Close(b);
        w.Close(b);
        Check(w.Windows().Count == 0 || w.FocusWindow != null, "closing a closed window broke the focus");

        w.SetMods(Keys.ModAlt);
        Check(w.Alt, "Alt is not tracked");
        w.FocusTo(new Window { Content = new GameView { } });
        w.SetMods(0);
        w.FocusCode();
        Check(!w.Alt, "Alt stayed down after it was released while hidden");

        Near(Space.FollowX(0, 0.5f, 0.3f, 1), 0, "a visible window moved the view");
        Near(Space.FollowX(0, 2, 0.3f, 1), 1.3f, "the view did not go right to the window");
        Near(Space.FollowX(2, 0, 0.3f, 1), 0.7f + 0.0f, "the view did not go left to the window");
        Near(Space.FollowX(0, 2, 1.5f, 1), 2, "a window wider than the viewport is not centered");
        Check(Space.OffView(0, 0.3f, 0.1f, 0.5f) == 0, "a visible window has a cue");
        Check(Space.OffView(0, 1.5f, 0.1f, 0.5f) == 1 && Space.OffView(0, -1.5f, 0.1f, 0.5f) == -1, "the cue points the wrong way");
        Check(Space.OffView(3.0f, -3.0f, 0.1f, 0.5f) == 0, "the angle does not wrap around");

        w.FocusOn(target);
    }

    static string Order(Workspace w)
    {
        var s = "";
        foreach (var window in w.Windows())
        {
            var name = window.Code().Doc().Path;
            name = Utf8.From(name, Utf8.Bytes(name) - 9);
            s = $"{s}{(s == "" ? "" : " ")}{name.Replace(".cs", "").Replace("/", "")}";
        }
        return s;
    }

    void Near(float got, float want, string what)
    {
        Check(Math.Abs(got - want) < 0.001f, $"{what}: {got}, want {want}");
    }

    // Press at horizontal position u on window's title bar from the viewer's position
    static void Press(Workspace w, Window window, float u)
    {
        var a = Lider.WindowAngle(w, window) + (u - 0.5f) * PanelView.BaseW * window.Scale / Space.R;
        var at = Space.At(a, Lider.Panel(window).TitleY(Lider.WindowY(w, window), window.Scale), Space.R);
        Lider.Click(w, new Ray(new Vec3(0, 0, 0), at), false);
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
