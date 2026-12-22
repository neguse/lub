// Lines longer than the window, and horizontal scrolling of the window.
//   - Moving the cursor to the end of a line longer than the window scrolls the window horizontally, and the cursor is visible inside the window
//   - Moving to a line where the cursor is visible without scrolling returns the window to the left edge
using Lub;
using LiderCore;
using LiderEditor;

class TestLongLine : IGame
{
    LiderTest lider = new LiderTest { };
    // The line of Target.cs that is longer than the window, and the short line below it (0-based)
    const int LongLine = 3;
    const int ShortLine = 4;
    int frames = 0;
    float waited = 0;
    int stage = 0;
    float left = 0;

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
        frames++;
        waited += dt;
        if (Test.Failed)
            return;
        var w = lider.Work();
        if (frames == 2)
        {
            waited = 0;
            w.FocusOn(Options.TestFile);
            lider.FocusFile().MoveTo(LongLine, 0);
            return;
        }
        // Wait until the window has opened and stopped (2 seconds)
        if (frames < 3 || waited < 1.5f)
            return;
        var doc = lider.FocusFile();
        var view = lider.FocusWindow().Code().ViewId();
        if (stage == 0)
        {
            Test.Check(InWindow(w), "the caret at the start of the long line is outside the window");
            left = Ed.TextX(view);
            doc.MoveTo(LongLine, doc.Text(LongLine).ByteCount());
        }
        else if (stage == 1)
        {
            Test.Check(Ed.TextX(view) < left, $"the window did not scroll to the end of the long line: text at {Ed.TextX(view)}, left {left}");
            Test.Check(InWindow(w), "the caret at the end of the long line is outside the window");
            doc.MoveTo(ShortLine, 4);
        }
        else
        {
            Test.Check(Ed.TextX(view) == left, $"the window stayed scrolled on a short line: text at {Ed.TextX(view)}, want {left}");
            Test.Check(InWindow(w), "the caret on the short line is outside the window");
            Test.Pass();
            return;
        }
        stage++;
        waited = 1;
    }

    // Whether the cursor of the focused window (Lider.CaretViewport) is between the left and right edges of the window
    bool InWindow(Workspace w)
    {
        var window = lider.FocusWindow();
        var angle = lider.WindowAngle(window);
        var half = window.UnscaledSize().X * window.Scale * 0.5f;
        var y = lider.WindowY(window);
        var l = lider.ViewportPoint(Space.At(angle - half / Space.R, y, Space.R));
        var r = lider.ViewportPoint(Space.At(angle + half / Space.R, y, Space.R));
        var x = lider.CaretViewport().X;
        if (x > l.X && x < r.X)
            return true;
        Console.WriteLine($"caret x {x}, window {l.X} - {r.X}");
        return false;
    }
}
