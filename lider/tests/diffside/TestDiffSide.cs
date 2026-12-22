// The board showing the live version while the text differs from the version the game is running (side-by-side layout).
//   - Not shown while there is no difference. When typing creates a difference, it appears in front of and to the left of the focused window. The inspector window does not move
//   - The board aligns the line corresponding to the one near the cursor at the same height as in the window
//   - code:diff-side toggles between side-by-side and inline, and the board is not shown while inline
//   - When a reload is applied and the difference goes away, the board is removed
using Lub;
using LiderCore;
using LiderEditor;

class TestDiffSide : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    // Angle of the value tree board before typing, and the width (angle) between the live version board and the window
    float boardBefore = 0;
    float oldSpan = 0;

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
        if (Test.Failed)
            return;
        frames++;
        var w = lider.Work();
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        // After lider places the window, advance 1 second until the window finishes expanding (do not rely on the progress made by the heavy frame that opened it)
        if (frames == 4)
            Settle(w);
        // Wait until the window has opened and finished moving (the angle of the value tree board is determined by the window's moving angle and size)
        if (frames < 60)
            return;
        var window = lider.FocusWindow();
        var doc = window.Code().Doc();
        var panel = lider.Panel(window);
        if (frames == 60)
        {
            Test.Check(!doc.Differs() && !panel.OldShown, "the board is shown before editing");
            boardBefore = lider.BoardAngle();
            // Add one line below the '{' of Step (line 7)
            doc.MoveTo(6, doc.Text(6).ByteCount());
            doc.Type("\n        var x = 0;");
            Ed.Step();
        }
        // After the live version board appears, advance until the board and the window finish moving into place
        if (frames == 61)
            Settle(w);
        if (frames == 62)
        {
            Test.Check(doc.Differs() && panel.OldShown, "the board is not shown after typing");
            // The cursor is on the added line (which has no counterpart), so the '{' above it is aligned
            var lh = Ed.LineHeight(window.Code().ViewId());
            Test.Check(Math.Abs(panel.OldTop(doc) + 6 * lh - Ed.LineY(window.Code().ViewId(), 7)) < 0.5f,
                $"the live line 7 is at {panel.OldTop(doc) + 6 * lh}, want {Ed.LineY(window.Code().ViewId(), 7)}");
            oldSpan = (PanelView.OldW * window.Scale + PanelView.OldGap) / Space.R;
            Test.Check(Math.Abs(boardBefore - lider.BoardAngle()) < oldSpan * 0.01f, $"the inspector moved by {boardBefore - lider.BoardAngle()}");
            lider.Run("code:diff-side");
        }
        if (frames == 64)
        {
            Test.Check(!PanelView.SideBySide && !panel.OldShown, "code:diff-side did not hide the board");
            Test.Check(Lider.DiffOf(window) == null && window.Children.Count == 0, "the hidden board is still a child of the window");
            Test.Check(Math.Abs(lider.BoardAngle() - boardBefore) < oldSpan * 0.01f, $"the inspector moved: {lider.BoardAngle()}, want {boardBefore}");
            lider.Run("code:diff-side");
        }
        if (frames == 66)
        {
            Test.Check(PanelView.SideBySide && panel.OldShown, "code:diff-side did not bring the board back");
            // The board is a child of the code window, is not in the screen's order, and sits in front of and to the left of its parent
            var boardOrNull = Lider.DiffOf(window);
            Test.Check(boardOrNull is { } b && b.Parent == window && b.Content is Diff, "the board is not a child of the code window");
            Test.Check(boardOrNull is { } boardNow && !(w.ScreenOf(window) ?? throw new Exception("no screen of")).Windows.Contains(boardNow), "the board is in the order of the screen");
            Test.Check(boardOrNull is { } board && (board.Position ?? throw new Exception("no position")).X < -window.UnscaledSize().X * window.Scale * 0.5f && (board.Position ?? throw new Exception("no position")).Z < 0,
                "the board is not at the front left of its parent");
            doc.Save();
            _ = doc.Reloaded();
        }
        if (frames == 68)
        {
            Test.Check(!doc.Differs() && !panel.OldShown, "the board is still shown after the reload");
            Test.Pass();
        }
    }

    // Advance the window animation by 1 second
    void Settle(Workspace w)
    {
        lider.Animate(60);
    }
}
