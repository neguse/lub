// Window resizing and Zen.
//   - Alt+Shift+PageUp and dragging the right edge of a window change the width of only that window. The text density does not change, so more of long lines is visible
//   - Width and height have lower limits
//   - F11 makes the focused window fill the display, and pressing it again returns it to the user's size. Neighboring windows do not change
using Lub;
using LiderCore;
using LiderEditor;

class TestZen : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;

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
        if (frames == 4)
        {
            // Create the neighboring window (opening puts it in the current window's tabs, so move it to the window on the right)
            w.FocusOn($"{Options.Root}/TestZen.cs");
            w.MoveTab(1);
        }
        // After lider places the 2 windows, advance 1 second until the windows finish expanding (do not rely on the progress made by the heavy frame that opened them)
        if (frames == 6)
            lider.Animate(60);
        if (frames < 8)
            return;
        var other = w.Windows()[1];
        var window = w.Windows()[0];
        if (frames == 8)
        {
            w.FocusWindow = window;
            Test.Check(window.PxW == PanelView.BasePxW, $"the width at first: {window.PxW}");
            lider.Press(Key.PageUp, KeyMods.Alt | KeyMods.Shift);
            Test.Check(window.WidthPx == PanelView.BasePxW + 64, $"Alt+Shift+PageUp: {window.WidthPx}");
            Test.Check(other.WidthPx == PanelView.BasePxW, $"the neighbor changed: {other.WidthPx}");
        }
        if (frames == 10)
        {
            Test.Check(window.PxW == PanelView.BasePxW + 64 && lider.Panel(window).PxW == window.PxW, $"the panel width: {lider.Panel(window).PxW}");
            Test.Check(Longest(window.Code().ViewId(), window.PxW) > PanelView.BasePxW, "the long line is cut at the old width");
            // Drag the right edge
            var scale = window.Scale;
            var angle = lider.WindowAngle(window);
            var right = angle + (window.UnscaledSize().X * scale * 0.5f + 0.005f) / Space.R;
            var ray = Space.At(right, lider.WindowY(window), Space.R);
            var edge = lider.EdgeAt(window, ray);
            Test.Check((edge & 1) != 0, $"the right edge is not found: {edge}");
            var before = window.WidthPx;
            lider.StartEdge(window, 1);
            lider.DragEdge(Space.At(right + 0.1f / Space.R, lider.WindowY(window), Space.R));
            lider.EndEdge();
            Test.Check(window.WidthPx > before, $"dragging did not widen: {before} -> {window.WidthPx}");
            window.Resize(1, 1);
            Test.Check(window.WidthPx == Window.MinPxW && window.HeightPx == Window.MinPxH, $"no lower limit: {window.WidthPx}");
            window.Resize(900, PanelView.BasePxH);
        }
        if (frames == 12)
            lider.Press(Key.Enter, KeyMods.Alt);
        if (frames == 16)
        {
            Test.Check(window.PxW > 900, $"F11 did not widen the window: {window.PxW}");
            Test.Check(window.WidthPx == 900, $"F11 changed the chosen width: {window.WidthPx}");
            Test.Check(other.PxW == PanelView.BasePxW, $"F11 widened the neighbor: {other.PxW}");
            lider.Press(Key.Enter, KeyMods.Alt);
        }
        if (frames == 20)
        {
            Test.Check(window.PxW == 900, $"F11 did not restore: {window.PxW}");
            Test.Pass();
        }
    }

    // Make it visible down to the last line, and measure the right edge of the draw commands
    static float Longest(int id, int pxW)
    {
        Ed.ScrollToLine(id, 90);
        var n = Ed.Draw(id, pxW, PanelView.BasePxH);
        var right = 0f;
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == DrawKind.Text)
                right = Math.Max(right, Ed.CmdX(i) + Ed.CmdW(i));
        return right;
    }
}
