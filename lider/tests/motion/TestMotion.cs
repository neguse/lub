// Motion for operation feedback.
//   - Spring settles on the target in 1 second and overshoots a little (3% to 15%)
//   - An opened window starts out looking small and reaches the window size in 1 second
//   - The cursor is not drawn into the window texture but drawn separately. When moved, it slides instead of jumping and settles in 0.3 seconds
//   - Typed characters become a Landing and settle onto the surface in Landing.Seconds. Deleting does not create a Landing
//   - When characters disappear from the text (Backspace, typing over a selected range), particles scatter. A Backspace that deletes nothing does not scatter them
//   - Ease.Toward reaches the target in seconds, and is partway there before that
//   - While resizing with Alt, the window floats the same as when grabbed, and comes back when stopped
//   - A closed window fades out in WindowMotion.CloseSeconds
//   - Particles disappear at the end of their lifetime
using Lub;
using LiderCore;
using LiderEditor;

class TestMotion : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    Window? window = null;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    // Wait 1 frame per stage and check after lider has redrawn
    void TestFrame(float dt)
    {
        // After lider has drawn 1 frame
        frames++;
        if (Test.Failed || frames < 3)
            return;
        if (stage == 0)
            Open();
        else if (stage == 1)
            CaretShown();
        else
            Rest();
        stage++;
    }

    void Open()
    {
        var s = new Spring { Value = 0 };
        var peak = 0.0f;
        for (var i = 0; i < 60; i++)
        {
            s.Step(1, 1.0f / 60);
            peak = Math.Max(peak, s.Value);
        }
        Test.Check(Math.Abs(s.Value - 1) < 0.02f, $"the spring did not settle in 1 s: {s.Value}");
        Test.Check(peak > 1.03f && peak < 1.15f, $"the spring overshoot was {peak}");
        var e = Ease.Toward(0, 1, 1.0f / 60, 0.3f);
        Test.Check(e > 0.01f && e < 0.2f, $"Ease.Toward took one frame to {e}");
        for (var i = 0; i < 18; i++)
            e = Ease.Toward(e, 1, 1.0f / 60, 0.3f);
        Test.Check(e == 1, $"Ease.Toward did not arrive in 0.3 s: {e}");

        var target = Options.TestFile;
        var w = lider.Work();
        w.FocusOn(target);
        window = lider.FocusWindow();
        lider.Animate();
        var m = lider.MotionOf(lider.FocusWindow()) ?? throw new Exception("an opened window has no motion");
        Test.Check(m.Scale.Value < 0.5f, $"an opened window did not start small: {m.Scale.Value}");
        lider.Animate(60);
        Test.Check(Math.Abs(m.Scale.Value - lider.FocusWindow().Scale) < 0.03f, $"the window did not grow to its size: {m.Scale.Value}");
        Ed.SetCursor(lider.FocusWindow().Code().View(), 1, 1);
    }

    void CaretShown()
    {
        var w = window ?? throw new Exception("no window");
        var view = w.Code().View();
        var n = Ed.Draw(view, PanelView.BasePxW, PanelView.BasePxH);
        Test.Check(Ed.Carets(view).Count == 1, $"the view has {Ed.Carets(view).Count} carets, want 1");
        var x = Ed.Carets(view)[0].X;
        Test.Check(Math.Abs(x - Ed.TextX(view)) < 0.5f, $"the caret at column 1 is at x {x}, want {Ed.TextX(view)}");
        for (var i = 0; i < n; i++)
            Test.Check(!(Ed.CmdKind(i) == DrawKind.Rect && Ed.CmdX(i) == x && Ed.CmdW(i) == Style.CaretWidth),
                "the caret was drawn into the window texture");
        var mark = lider.ReactionOf(w);
        var y = Ed.Carets(view)[0].Y + Ed.ScrollY(view);
        Test.Check(Math.Abs(mark.CaretY.Value - y) < 0.5f, $"the shown caret is at {mark.CaretY.Value}, want {y}");
        var fromY = mark.CaretY.Value;
        // After advancing by only 1/60 second, it is still partway there
        Ed.SetCursor(view, 5, 1);
        _ = Ed.Draw(view, PanelView.BasePxW, PanelView.BasePxH);
        var to = Ed.Carets(view)[0].Y + Ed.ScrollY(view);
        Test.Check(to > fromY + 1, $"the caret on line 5 is not below line 1: {to} vs {fromY}");
        lider.Animate();
        Test.Check(mark.CaretY.Value > fromY + 0.5f && mark.CaretY.Value < to - 0.5f,
            $"the caret jumped: {fromY} -> {mark.CaretY.Value} (target {to})");
        lider.Animate(18);
        Test.Check(Math.Abs(mark.CaretY.Value - to) < 0.5f, $"the caret did not settle in 0.3 s: {mark.CaretY.Value} vs {to}");
        Typed(view);
    }

    // Advance by only 1/60 second right after typing and redrawing (the dt between frames can be long)
    void Typed(DocView view)
    {
        Ed.Text("ab");
        lider.Work().Sync();
        _ = Ed.Draw(view, PanelView.BasePxW, PanelView.BasePxH);
        lider.Animate();
        Test.Check(lider.Landings().Count == 1, $"typing 2 letters made {lider.Landings().Count} landings, want 1");
        if (Test.Failed)
            return;
        var l = lider.Landings()[0];
        Test.Check(l.Window == window && l.Line == 5 && l.X1 > l.X0, $"the landing is at line {l.Line} x {l.X0}..{l.X1}");
        for (var t = 0.0f; t < Landing.Seconds + 0.05f; t += 1.0f / 60)
            lider.Animate();
        Test.Check(lider.Landings().Count == 0, $"a landing outlived {Landing.Seconds} s");
        var before = lider.ParticleCount();
        Ed.Press(Key.Backspace);
        _ = Ed.Draw(view, PanelView.BasePxW, PanelView.BasePxH);
        lider.Animate();
        Test.Check(lider.Landings().Count == 0, "deleting made a landing");
        Test.Check(lider.ParticleCount() > before, "deleting a letter scattered no particles");
        Test.Check(Ed.Line(view, 5).StartsWith("a") && !Ed.Line(view, 5).StartsWith("ab"),
            $"backspace did not delete: {Ed.Line(view, 5)}");

        // Backspace at the start deletes nothing
        for (var t = 0.0f; t < 1; t += 1.0f / 60)
            lider.Animate();
        Ed.SetCursor(view, 1, 1);
        before = lider.ParticleCount();
        Ed.Press(Key.Backspace);
        lider.Animate();
        Test.Check(lider.ParticleCount() == 0 && before == 0, "a backspace that deleted nothing scattered particles");

        // Typing over a selected range (shift + right) scatters particles from where the text disappeared
        Ed.SetCursor(view, 5, 1);
        Ed.Shift(Key.Right);
        Ed.Text("z");
        _ = Ed.Draw(view, PanelView.BasePxW, PanelView.BasePxH);
        lider.Animate();
        Test.Check(Ed.Line(view, 5).StartsWith("z "), $"typing over the selection made: {Ed.Line(view, 5)}");
        Test.Check(lider.ParticleCount() > 0, "typing over a selection scattered no particles");
    }

    void Rest()
    {
        var w = lider.Work();
        w.FocusWindow = window;
        var closed = window ?? throw new Exception("no window");
        var m = lider.MotionOf(closed) ?? throw new Exception("no motion");
        for (var i = 0; i < 10; i++)
        {
            lider.Run("window:shrink");
            lider.Animate();
        }
        Test.Check(m.Z.Value < -0.3f * Grab.LiftDistance, $"resizing a window with Alt did not lift it: {m.Z.Value}");
        lider.Animate(60);
        Test.Check(m.Z.Value > -0.05f * Grab.LiftDistance, $"the window stayed lifted after the keys stopped: {m.Z.Value}");
        w.CloseFocusedTab();
        lider.Animate();
        Test.Check(lider.MotionOf(closed) != null, "a closed window vanished at once");
        for (var t = 0.0f; t < WindowMotion.CloseSeconds + 0.05f; t += 1.0f / 60)
            lider.Animate();
        Test.Check(lider.MotionOf(closed) == null, "a closed window was still drawn");

        var p = new Particles { };
        p.Burst(0, 0, Space.R, 10, 0.3f, -0.3f, new Color(1, 1, 1, 1), 0.5f);
        Test.Check(p.Live.Count == 10, $"the burst made {p.Live.Count} particles");
        for (var i = 0; i < 40; i++)
            p.Step(1.0f / 60);
        Test.Check(p.Live.Count == 0, $"{p.Live.Count} particles outlived their life");
        Test.Pass();
    }
}
