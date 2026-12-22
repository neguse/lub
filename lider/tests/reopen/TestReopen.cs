// lub discards textures whose declarations have stopped, so a board whose declaration stopped is redrawn entirely.
//   - Closing a window, waiting SweepFrames, and reopening it redraws everything
//   - Hiding lider, waiting SweepFrames, and showing it again redraws everything
//   - If the declaration has not stopped, typing redraws only the band (the characters of the hint that typing shows are put into the atlas first, then measured)
using Lub;
using LiderCore;

class TestReopen : IGame
{
    LiderTest lider = new LiderTest { };
    // Wait longer than the number of frames until lub discards it
    const int SweepFrames = 130;
    int frames = 0;
    int stage = 0;
    int waitUntil = 0;
    string file = "";
    Window? closed = null;

    public void Init()
    {
        lider.Init(320, 180, overlay: true);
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
        if (Test.Failed || frames < waitUntil)
            return;
        var w = lider.Work();
        switch (stage)
        {
            case 0:
                file = Options.TestFile;
                w.FocusOn(file);
                waitUntil = frames + 10;
                break;
            case 1:
                // Typing shows a hint (F9). At density 1, the hint and the window share the glyph atlas, and a character appearing in the hint for the first time redraws the whole window, so it is shown first
                lider.FocusFile().Type("x");
                waitUntil = frames + 3;
                break;
            case 2:
                lider.Panel(lider.FocusWindow()).RedrawnLines = Untouched;
                lider.FocusFile().Type("x");
                waitUntil = frames + 3;
                break;
            case 3:
                Test.Check(lider.Panel(lider.FocusWindow()).RedrawnLines >= 0, $"typing redrew everything: {lider.Panel(lider.FocusWindow()).RedrawnLines}");
                closed = lider.FocusWindow();
                w.CloseFocusedTab();
                break;
            case 4:
                // Declarations continue during the closing animation
                if (lider.MotionOf(closed ?? throw new Exception("no closed")) != null)
                    return;
                var c = closed ?? throw new Exception("no closed");
                lider.Panel(c).RedrawnLines = Untouched;
                waitUntil = frames + SweepFrames;
                break;
            case 5:
                w.FocusOn(file);
                waitUntil = frames + 3;
                break;
            case 6:
                Test.Check(lider.Panel(lider.FocusWindow()).RedrawnLines == -1, $"reopening did not redraw everything: {lider.Panel(lider.FocusWindow()).RedrawnLines}");
                lider.Panel(lider.FocusWindow()).RedrawnLines = Untouched;
                lider.SetHidden(true);
                waitUntil = frames + SweepFrames;
                break;
            case 7:
                lider.FocusCode();
                waitUntil = frames + 3;
                break;
            default:
                Test.Check(lider.Panel(lider.FocusWindow()).RedrawnLines == -1, $"showing lider again did not redraw everything: {lider.Panel(lider.FocusWindow()).RedrawnLines}");
                Test.Pass();
                break;
        }
        stage++;
    }

    // Marker for "not redrawn"
    const int Untouched = -2;
}
