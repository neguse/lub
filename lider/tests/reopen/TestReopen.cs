// lub discards textures whose declarations have stopped, so a board whose declaration stopped is redrawn entirely.
//   - Closing a window, waiting SweepFrames, and reopening it redraws everything
//   - Hiding lider, waiting SweepFrames, and showing it again redraws everything
//   - If the declaration has not stopped, typing redraws only the band (the characters of the hint that typing shows are put into the atlas first, then measured)
using Lub;
using LiderCore;

class TestReopen : IGame
{
    Lider lider = new Lider { };
    // Wait longer than the number of frames until lub discards it
    const int SweepFrames = 130;
    int frames = 0;
    int stage = 0;
    int waitUntil = 0;
    bool failed = false;
    string file = "";
    Window? closed = null;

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
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    void TestFrame(float dt)
    {
        frames++;
        if (failed || frames < waitUntil)
            return;
        var w = Lider.Work ?? throw new Exception("no work");
        switch (stage)
        {
            case 0:
                file = Options.TestFile;
                w.FocusOn(file);
                waitUntil = frames + 10;
                break;
            case 1:
                // Typing shows a hint (F9). At density 1, the hint and the window share the glyph atlas, and a character appearing in the hint for the first time redraws the whole window, so it is shown first
                var focus = w.Focus() ?? throw new Exception("no focus");
                focus.Type("x");
                waitUntil = frames + 3;
                break;
            case 2:
                Lider.Panel(w.FocusWindow ?? throw new Exception("no focus window")).RedrawnLines = Untouched;
                var f = w.Focus() ?? throw new Exception("no focus");
                f.Type("x");
                waitUntil = frames + 3;
                break;
            case 3:
                var focusWindow = w.FocusWindow ?? throw new Exception("no focus window");
                Check(Lider.Panel(focusWindow).RedrawnLines >= 0, $"typing redrew everything: {Lider.Panel(focusWindow).RedrawnLines}");
                closed = focusWindow;
                w.CloseFocusedTab();
                break;
            case 4:
                // Declarations continue during the closing animation
                if (Lider.MotionOf(closed ?? throw new Exception("no closed")) != null)
                    return;
                var c = closed ?? throw new Exception("no closed");
                Lider.Panel(c).RedrawnLines = Untouched;
                waitUntil = frames + SweepFrames;
                break;
            case 5:
                w.FocusOn(file);
                waitUntil = frames + 3;
                break;
            case 6:
                var fw = w.FocusWindow ?? throw new Exception("no focus window");
                Check(Lider.Panel(fw).RedrawnLines == -1, $"reopening did not redraw everything: {Lider.Panel(fw).RedrawnLines}");
                Lider.Panel(fw).RedrawnLines = Untouched;
                Lider.SetHidden(true);
                waitUntil = frames + SweepFrames;
                break;
            case 7:
                Lider.FocusCode();
                waitUntil = frames + 3;
                break;
            default:
                var focusWindowNow = w.FocusWindow ?? throw new Exception("no focus window");
                Check(Lider.Panel(focusWindowNow).RedrawnLines == -1, $"showing lider again did not redraw everything: {Lider.Panel(focusWindowNow).RedrawnLines}");
                if (failed)
                    return;
                Console.WriteLine("PASS");
                App.Quit(0);
                break;
        }
        stage++;
    }

    // Marker for "not redrawn"
    const int Untouched = -2;

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
