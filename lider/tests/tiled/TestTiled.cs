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
    LiderTest lider = new LiderTest { };
    const string Word = "abcdefghijklmnopqrstuvwxyz";
    int stage = 0;
    float next = 0;
    int id = 0;
    // Remaining time of the window's opening animation. The animation advances by dt, so with heavy frames it does not finish even when waiting in real time
    float opening = 0;

    public void Init()
    {
        lider.Init(640, 360, overlay: true);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        opening -= dt;
        if (Test.Failed || opening > 0 || Sys.Seconds() < next)
            return;
        next = Sys.Seconds() + 0.5f;
        var (sw, sh) = Gfx.Size();
        var w = lider.Work();
        if (stage == 0)
        {
            var path = Options.TestFile;
            Test.Check(path != "", "--test-file is missing");
            if (Test.Failed)
                return;
            lider.Inspector().Shown = false;
            w.FocusOn(path);
            id = lider.FocusWindow().Code().ViewId();
            opening = 1.5f;
        }
        else if (stage == 1)
        {
            Test.Check(w.ScreenOf(lider.FocusWindow()) == w.CodeScreen, "the window did not start on the code screen");
            NextLayout();
            Test.Check(lider.Tiled() && w.ScreenOf(lider.FocusWindow()) == lider.Backdrop(), "Alt+L did not move the window to the backdrop");
            opening = 1.5f;
        }
        else if (stage == 2)
        {
            var atOrNull = lider.FocusWindow().ViewportRect;
            Test.Check(atOrNull is { } at && Math.Abs(at.X - sw * 0.5f) <= 1 && Math.Abs(at.W - sw * 0.5f) <= 1 && at.Y == 0 && Math.Abs(at.H - sh) <= 1,
                $"the window is not the right half: {(atOrNull is { } a ? $"{a.X},{a.Y} {a.W}x{a.H}" : "none")}");
            var gameOrNull = lider.Backdrop().Windows[0].ViewportRect;
            Test.Check(gameOrNull is { } game && game.X == 0 && Math.Abs(game.W - sw * 0.5f) <= 1, "the game is not the left half");
            // Pressing the left half does not hit the code window
            Ed.Focus(id);
            lider.FocusWindow().Code().Doc().MoveTo(0, 0);
            var before = Ed.CursorLine(id);
            lider.Click(sw * 0.25f, sh * 0.5f);
            Test.Check(Ed.CursorLine(id) == before, $"a click on the game moved the cursor to line {Ed.CursorLine(id)}");
            // Pressing the middle of the right half twice selects the word there
            lider.Click(sw * 0.75f, sh * 0.5f);
            lider.Click(sw * 0.75f, sh * 0.5f);
            Test.Check(Ed.Selection(id) == Word, $"a double click on the tiled window selected '{Ed.Selection(id)}'");
        }
        else if (stage == 3)
        {
            // Grabbing the window with the right button and dragging it to the left half (the game view's tile) swaps the order
            lider.MouseDown(sw * 0.75f, sh * 0.5f, MouseButton.Right);
            lider.MouseMove(sw * 0.25f, sh * 0.5f);
        }
        else if (stage == 4)
        {
            Test.Check(lider.Backdrop().Windows[0] == w.FocusWindow, "dragging the window over the game did not swap the order");
            lider.MouseUp(sw * 0.25f, sh * 0.5f, MouseButton.Right);
        }
        else if (stage == 5)
        {
            var atOrNull = lider.FocusWindow().ViewportRect;
            Test.Check(atOrNull is { } at && at.X == 0 && Math.Abs(at.W - sw * 0.5f) <= 1, "the dropped window is not the left half");
            var gameOrNull = lider.Backdrop().Windows[1].ViewportRect;
            Test.Check(lider.Backdrop().Windows[1].Content is GameView && gameOrNull is { } game && Math.Abs(game.X - sw * 0.5f) <= 1, "the game is not the right half");
            // Put it back
            lider.MouseDown(sw * 0.25f, sh * 0.5f, MouseButton.Right);
            lider.MouseMove(sw * 0.75f, sh * 0.5f);
        }
        else if (stage == 6)
        {
            lider.MouseUp(sw * 0.75f, sh * 0.5f, MouseButton.Right);
            Test.Check(lider.Backdrop().Windows[0].Content is GameView, "dragging the window back did not restore the order");
        }
        else if (stage == 7)
        {
            NextLayout();
            Test.Check(!lider.Tiled() && w.ScreenOf(lider.FocusWindow()) == w.CodeScreen, "Alt+L did not move the window back");
            Test.Check(lider.Backdrop().Windows.Count == 1, $"the backdrop kept {lider.Backdrop().Windows.Count} windows");
            opening = 1.5f;
        }
        else if (stage == 8)
        {
            // Back in the overlay layout, the window is in the middle of the display
            lider.Click(sw * 0.5f, sh * 0.5f);
            lider.Click(sw * 0.5f, sh * 0.5f);
            Test.Check(Ed.Selection(id) == Word, $"a double click after going back selected '{Ed.Selection(id)}'");
        }
        else
        {
            Test.Pass();
            return;
        }
        if (!Test.Failed && Ed.LastError() != "")
            Test.Check(false, $"editor error: {Ed.LastError()}");
        stage++;
    }

    void NextLayout() => lider.Press(Key.L, KeyMods.Alt);
}
