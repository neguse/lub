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
    Lider lider = new Lider { };
    int frames = 0;
    bool failed = false;
    // Angle of the value tree board before typing, and the width (angle) between the live version board and the window
    float boardBefore = 0;
    float oldSpan = 0;

    public void Init()
    {
        TestInit();
        lider.Init();
    }

    public void Frame(float dt)
    {
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 1280, Height = 720 });
    }

    void TestFrame(float dt)
    {
        if (failed)
            return;
        frames++;
        var w = Lider.Work ?? throw new Exception("no work");
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        // After lider places the window, advance 1 second until the window finishes expanding (do not rely on the progress made by the heavy frame that opened it)
        if (frames == 4)
            Settle(w);
        // Wait until the window has opened and finished moving (the angle of the value tree board is determined by the window's moving angle and size)
        if (frames < 60)
            return;
        var window = w.FocusWindow ?? throw new Exception("no focus window");
        var doc = window.Code().Doc();
        var panel = Lider.Panel(window);
        if (frames == 60)
        {
            Check(!doc.Differs() && !panel.OldShown, "the board is shown before editing");
            boardBefore = Lider.BoardAngle();
            // Add one line below the '{' of Step (line 7)
            doc.MoveTo(6, Utf8.Bytes(doc.Text(6)));
            doc.Type("\n        var x = 0;");
            EditorHost.Step();
        }
        // After the live version board appears, advance until the board and the window finish moving into place
        if (frames == 61)
            Settle(w);
        if (frames == 62)
        {
            Check(doc.Differs() && panel.OldShown, "the board is not shown after typing");
            // The cursor is on the added line (which has no counterpart), so the '{' above it is aligned
            var lh = EditorHost.LineHeight(window.Code().ViewId());
            Check(Math.Abs(panel.OldTop(doc) + 6 * lh - EditorHost.LineY(window.Code().ViewId(), 7)) < 0.5f,
                $"the live line 7 is at {panel.OldTop(doc) + 6 * lh}, want {EditorHost.LineY(window.Code().ViewId(), 7)}");
            oldSpan = (PanelView.OldW * window.Scale + PanelView.OldGap) / Space.R;
            Check(Math.Abs(boardBefore - Lider.BoardAngle()) < oldSpan * 0.01f, $"the inspector moved by {boardBefore - Lider.BoardAngle()}");
            _ = Lider.Run("code:diff-side");
        }
        if (frames == 64)
        {
            Check(!PanelView.SideBySide && !panel.OldShown, "code:diff-side did not hide the board");
            Check(Lider.DiffOf(window) == null && window.Children.Count == 0, "the hidden board is still a child of the window");
            Check(Math.Abs(Lider.BoardAngle() - boardBefore) < oldSpan * 0.01f, $"the inspector moved: {Lider.BoardAngle()}, want {boardBefore}");
            _ = Lider.Run("code:diff-side");
        }
        if (frames == 66)
        {
            Check(PanelView.SideBySide && panel.OldShown, "code:diff-side did not bring the board back");
            // The board is a child of the code window, is not in the screen's order, and sits in front of and to the left of its parent
            var boardOrNull = Lider.DiffOf(window);
            // TODO(tcs): a question about the kind of a class: a union, an enum of kinds or a method of an interface
            Check(boardOrNull is { } b && b.Parent == window && b.Content is Diff, "the board is not a child of the code window");
            Check(boardOrNull is { } boardNow && !(w.ScreenOf(window) ?? throw new Exception("no screen of")).Windows.Contains(boardNow), "the board is in the order of the screen");
            Check(boardOrNull is { } board && (board.Position ?? throw new Exception("no position")).X < -window.UnscaledSize().X * window.Scale * 0.5f && (board.Position ?? throw new Exception("no position")).Z < 0,
                "the board is not at the front left of its parent");
            doc.Save();
            doc.Reloaded();
        }
        if (frames == 68)
        {
            Check(!doc.Differs() && !panel.OldShown, "the board is still shown after the reload");
            if (!failed)
            {
                Console.WriteLine("PASS");
                App.Quit(0);
            }
        }
    }

    void Press(int key)
    {
        lider.OnEvent(new KeyDownEvent(key, 0, 0, 0));
        lider.OnEvent(new KeyUpEvent(key, 0, 0, 0));
    }

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }

    // Advance the window animation by 1 second
    static void Settle(Workspace w)
    {
        for (var i = 0; i < 60; i++)
            Lider.Animate(w, 1.0f / 60);
    }
}
