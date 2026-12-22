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
    LiderTest lider = new LiderTest { };
    bool ran = false;

    public void Init()
    {
        lider.Init(320, 180);
        // Put the inspector away so the first code window is at the head of the row
        lider.Inspector().Shown = false;
        lider.Arrange(Lider.Overlay);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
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
        var w = lider.Work();
        var second = target.Replace("Target.cs", "Second.cs");
        w.FocusOn(target);
        var first = lider.FocusWindow();
        w.FocusOn(second);
        w.MoveTab(1);
        var next = lider.FocusWindow();
        Test.Check(w.Windows().Count == 2 && first != next, "moving a tab right of the last window did not make two windows");
        var a = lider.WindowAngle(first);
        var b = lider.WindowAngle(next);
        Test.Check(b > a + PanelView.BaseW / Space.R, $"the second window is not right of the first: {a}, {b}");
        w.FocusOn(target);
        Test.Check(w.Windows().Count == 2 && lider.FocusWindow() == first, "opening an open file made another window");
        w.FocusOn(second);

        LookFor(w, first, Workspace.LookSeconds * 0.5f);
        Test.Check(lider.FocusWindow() == next, "focus moved before looking long enough");
        LookFor(w, first, Workspace.LookSeconds);
        Test.Check(lider.FocusWindow() == first, "focus did not move to the window looked at");

        lider.PressInCode(Key.A);
        LookFor(w, next, Workspace.QuietSeconds * 0.8f);
        Test.Check(lider.FocusWindow() == first, "focus moved while typing");
        LookFor(w, next, Workspace.QuietSeconds);
        Test.Check(lider.FocusWindow() == next, "focus did not move after the typing stopped");

        lider.Run("window:close");
        Test.Check(w.Windows().Count == 1 && lider.FocusWindow() == first, "window:close did not close the focused window");

        CheckStrip(w, first, target, second);
        first = lider.FocusWindow();

        w.FocusOn(second);
        w.MoveTab(1);
        next = lider.FocusWindow();
        Test.Check(w.Title(next) == "Second.cs", $"the title is not the path under the root: {w.Title(next)}");
        PressTitle(next, 0.5f);
        Test.Check(lider.FocusWindow() == next, "pressing the title changed the focus to the wrong window");
        PressTitle(first, 0.5f);
        Test.Check(lider.FocusWindow() == first, "pressing the title did not move the focus");
        Ed.Insert(next.Code().ViewId(), "// x\n");
        Test.Check(w.Title(next) == "Second.cs *", $"the title does not mark the unsaved text: {w.Title(next)}");
        PressTitle(next, 0.99f);
        Test.Check(w.Windows().Count == 1 && lider.FocusWindow() == first, "the close mark did not close a window without focus");
        w.FocusOn(second);
        Test.Check(lider.FocusWindow().Code().Doc().Text(0) == "// x", "closing lost the unsaved text");
        Test.Pass();
    }

    void CheckStrip(Workspace w, Window first, string target, string second)
    {
        var third = target.Replace("Target.cs", "Third.cs");
        w.FocusWindow = first;
        w.FocusOn(second);
        w.MoveTab(1);
        var b = lider.FocusWindow();
        w.FocusOn(third);
        w.MoveTab(1);
        var c = lider.FocusWindow();
        lider.Run("window:move-back");
        Test.Check(Order(w) == "Target Third Second", $"the windows are not in order: {Order(w)}");
        c.Scale = 2;
        w.Arrange(null);
        var a0 = lider.WindowAngle(first);
        var a1 = lider.WindowAngle(c);
        var a2 = lider.WindowAngle(b);
        Test.Check(a0 == 0, "the first window is not at the origin");
        Test.Near((a1 - a0) * Space.R, PanelView.BaseW * (first.Scale + c.Scale) * 0.5f + Strip.Gap, "the gap after the first window");
        Test.Near((a2 - a1) * Space.R, PanelView.BaseW * (c.Scale + b.Scale) * 0.5f + Strip.Gap, "the gap after the scaled window");
        c.Scale = 1;

        w.FocusWindow = first;
        lider.Run("window:focus-left");
        Test.Check(w.FocusWindow == first, "Alt+Left at the left end moved the focus");
        lider.Run("window:focus-right");
        Test.Check(w.FocusWindow == c, "Alt+Right did not move to the neighbour");
        lider.Run("window:focus-3");
        Test.Check(w.FocusWindow == b, "Alt+3 did not move to the third window");
        lider.Run("window:move-back");
        Test.Check(Order(w) == "Target Second Third" && w.FocusWindow == b, $"Alt+Shift+Left did not reorder: {Order(w)}");

        w.Arrange(null);
        var grab = new Grab { };
        grab.Start(first, Position(first).X, 0);
        grab.Move(Position(b).X + 0.01f, 0.2f);
        w.Arrange(first);
        Test.Check(Order(w) == "Second Target Third", $"dragging over the neighbour's center did not reorder: {Order(w)}");
        Test.Check(Position(first).Y == 0.2f, "the held window did not stay at the pointer");
        grab.Release();
        w.Arrange(null);
        Test.Check(Position(first).Y == 0 && Position(b).X == 0, "the window did not settle in the row");

        w.FocusWindow = first;
        var keep = Position(c).X;
        w.Close(first);
        w.Arrange(null);
        Test.Check(w.FocusWindow == c && Position(c).X < keep, "closing did not close the gap or focus the right neighbour");
        w.Close(c);
        Test.Check(w.FocusWindow == b, "closing the right end did not focus the left neighbour");
        w.Close(b);
        w.Close(b);
        Test.Check(w.Windows().Count == 0 || w.FocusWindow != null, "closing a closed window broke the focus");

        w.SetMods(KeyMods.Alt);
        Test.Check(lider.HeldMods().Alt, "Alt is not tracked");
        w.FocusTo(new Window { Content = new GameView { } });
        w.SetMods(0);
        w.FocusCode();
        Test.Check(!lider.HeldMods().Alt, "Alt stayed down after it was released while hidden");

        Test.Near(Space.FollowX(0, 0.5f, 0.3f, 1), 0, "a visible window moved the view");
        Test.Near(Space.FollowX(0, 2, 0.3f, 1), 1.3f, "the view did not go right to the window");
        Test.Near(Space.FollowX(2, 0, 0.3f, 1), 0.7f + 0.0f, "the view did not go left to the window");
        Test.Near(Space.FollowX(0, 2, 1.5f, 1), 2, "a window wider than the viewport is not centered");
        Test.Check(Space.OffView(0, 0.3f, 0.1f, 0.5f) == 0, "a visible window has a cue");
        Test.Check(Space.OffView(0, 1.5f, 0.1f, 0.5f) == 1 && Space.OffView(0, -1.5f, 0.1f, 0.5f) == -1, "the cue points the wrong way");
        Test.Check(Space.OffView(3.0f, -3.0f, 0.1f, 0.5f) == 0, "the angle does not wrap around");

        w.FocusOn(target);
    }

    static Vec3 Position(Window window) => window.Position ?? throw new Exception("the window is not placed");

    static string Order(Workspace w)
    {
        var s = "";
        foreach (var window in w.Windows())
        {
            var name = window.Code().Doc().Path;
            name = name.Slice(name.ByteCount() - 9);
            s = $"{s}{(s == "" ? "" : " ")}{name.Replace(".cs", "").Replace("/", "")}";
        }
        return s;
    }

    // Press at horizontal position u on window's title bar from the viewer's position
    void PressTitle(Window window, float u)
    {
        var a = lider.WindowAngle(window) + (u - 0.5f) * PanelView.BaseW * window.Scale / Space.R;
        var at = Space.At(a, lider.Panel(window).TitleY(lider.WindowY(window), window.Scale), Space.R);
        lider.ClickAlong(at);
    }
}
