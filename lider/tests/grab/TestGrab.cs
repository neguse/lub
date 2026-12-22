// Grabbing and moving windows, spreading them with both hands (Grab), hit testing of windows whose height and size were changed, and moving with the keyboard.
//   - Grabbing with one hand and moving the pointed point makes the window follow, keeping the offset between the grabbed point and the window center
//   - Doubling the distance between both hands doubles the window, stopping at Grab.MaxScale and MinScale
//   - Going back from both hands to one hand grabs again from that point and moves
//   - A window whose height and size were changed is hit by the ray at that position and size
//   - Alt + PageUp makes it larger
//   - Outside XR, the cylinder is unrolled onto a plane and windows open large. Right-dragging moves a window, the wheel during a drag changes its size, and releasing puts it back at its position in the row. Right-dragging outside a window does not grab the window
using Lub;
using LiderCore;

class TestGrab : IGame
{
    Lider lider = new Lider { };
    int frame = 0;
    bool failed = false;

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

    void Near(float got, float want, string what)
    {
        if (Math.Abs(got - want) > 0.001f)
            Check(false, $"{what}: {got}, want {want}");
    }

    void TestFrame(float dt)
    {
        frame++;
        if (frame == 1)
            Curved();
        else if (frame == 2)
            Sized();
        else if (frame == 4)
            Dragged();
    }

    void Curved()
    {
        var target = Options.TestFile;
        var w = Lider.Work;
        Check(target != "" && w != null, "--test-file or the workspace is missing");
        if (failed)
            return;
        // Put the inspector away so the window is placed in the middle of the screen
        Lider.Inspector.Shown = false;
        var wNow = w ?? throw new Exception("no w");
        // TODO(tcs): take the value out with is { } or is not { }
        wNow.FocusOn(target!);
        var window = wNow.FocusWindow ?? throw new Exception("no focus window");
        // The grab position and the move target are (x, y) on the surface of the code screen
        var position = new Vec3(0.2f, 0.1f, 0);
        window.Position = position;
        window.Size = window.UnscaledSize();

        var grab = new Grab { };
        grab.Start(window, 0.25f, 0.0f);
        grab.Move(0.45f, -0.2f);
        // TODO(tcs): grab.Move() may have put another window.Position in place
        Near(position.X, 0.4f, "x after a one-hand move");
        // TODO(tcs): grab.Move() may have put another window.Position in place
        Near(position.Y, -0.1f, "height after a one-hand move");

        grab.StartTwo(new Vec3(-0.1f, 0, 0.3f), new Vec3(0.1f, 0, 0.3f));
        grab.MoveTwo(new Vec3(-0.2f, 0, 0.3f), new Vec3(0.2f, 0, 0.3f));
        Near(window.Scale, 2, "scale after doubling the hands' distance");
        grab.Move(0.9f, 0.9f);
        // TODO(tcs): grab.Move() may have put another window.Position in place
        Near(position.X, 0.4f, "a one-hand move during a two-hand grab");
        grab.MoveTwo(new Vec3(-5, 0, 0.3f), new Vec3(5, 0, 0.3f));
        Near(window.Scale, Grab.MaxScale, "scale clamped at the maximum");
        grab.MoveTwo(new Vec3(-0.001f, 0, 0.3f), new Vec3(0.001f, 0, 0.3f));
        Near(window.Scale, Grab.MinScale, "scale clamped at the minimum");

        grab.ReleaseTwo(0.5f, 0.0f);
        grab.Move(0.6f, 0.1f);
        // TODO(tcs): grab.Move() may have put another window.Position in place
        Near(position.X, 0.5f, "x after going back to one hand");
        // TODO(tcs): grab.Move() may have put another window.Position in place
        Near(position.Y, 0.0f, "height after going back to one hand");
        grab.Release();
        Check(!grab.Holding(), "still holding after release");

        // Near the top edge of a window with height 0.2 and size 1.5, the ray hits even at a height that would miss at size 1
        window.Scale = 1.5f;
        var edge = 0.2f + PanelView.BaseH * 1.5f * 0.45f;
        var ray = new Ray(new Vec3(0, 0, 0), new Vec3(Math.Sin(0.5f) * Space.R, edge, Math.Cos(0.5f) * Space.R));
        Check(Space.HitCurved(ray, 0.5f, 0.2f, Space.R, PanelView.BaseW * window.Scale, PanelView.BaseH * window.Scale) != null,
            "the scaled and raised window was not hit near its top");
        Check(Space.HitCurved(ray, 0.5f, 0.2f, Space.R, PanelView.BaseW, PanelView.BaseH) == null,
            "an unscaled window was hit where only the scaled one should be");

        window.Position = null;
        window.Scale = 1;
        _ = Lider.Run("window:grow");
        Near(window.Scale, 1.1f, "scale after Alt+PageUp");
        window.Position = null;
    }

    // After going through one lider frame, the window becomes a readable size on the non-XR plane
    void Sized()
    {
        var work = Lider.Work ?? throw new Exception("no work");
        var window = work.FocusWindow ?? throw new Exception("no focus window");
        Check(Space.Flat, "not flat without XR");
        Near(window.Scale, Space.FlatScale, "scale of a window opened without XR");
        window.Scale = 1;

        // The point at angle a and height y is at x = R * a, y on the plane
        var a = 0.25f;
        var ray = new Ray(new Vec3(0, 0, 0), new Vec3(a * Space.R, 0.2f, Space.R));
        var at = Space.OnCylinderAt(ray, Space.R) ?? throw new Exception("no at");
        Near(at.Angle, a, "angle on the plane");
        Near(at.Y, 0.2f, "height on the plane");
        var uv = Space.HitCurved(ray, a, 0.2f, Space.R, PanelView.BaseW, PanelView.BaseH) ?? throw new Exception("no uv");
        Near(uv.X, 0.5f, "u at the center of a flat window");
        Near(uv.Y, 0.5f, "v at the center of a flat window");
    }

    void Dragged()
    {
        var work = Lider.Work ?? throw new Exception("no work");
        var window = work.FocusWindow ?? throw new Exception("no focus window");
        var (sw, sh) = Gfx.Size();
        float cx = sw * 0.5f;
        float cy = sh * 0.5f;

        Mouse(EventKind.MouseButtonDown, 1, 1);
        Mouse(EventKind.MouseMotion, cx, cy);
        Near(Lider.WindowAngle(work, window), 0, "right drag from outside the window moved it");
        Mouse(EventKind.MouseButtonUp, cx, cy);

        Mouse(EventKind.MouseButtonDown, cx, cy);
        Mouse(EventKind.MouseMotion, cx + sw * 0.1f, cy - sh * 0.1f);
        Check(Lider.WindowAngle(work, window) > 0.05f, $"right drag to the right: angle {Lider.WindowAngle(work, window)}");
        Check(Lider.WindowY(work, window) > 0.05f, $"right drag up: y {Lider.WindowY(work, window)}");
        lider.OnEvent(new MouseWheelEvent(new Vec2(0, 1)));
        Near(window.Scale, 1.1f, "scale after the wheel during a right drag");
        Mouse(EventKind.MouseButtonUp, cx + sw * 0.1f, cy - sh * 0.1f);

        work.Arrange(null);
        Near(Lider.WindowAngle(work, window), 0, "the only window did not go back to its place after the release");
        Near(Lider.WindowY(work, window), 0, "the window did not go back to the row after the release");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    void Mouse(EventKind kind, float x, float y)
    {
        // TODO(tcs): an InputEvent is one of several record structs: new KeyDownEvent(…), new MouseMoveEvent(…)
        lider.OnEvent(new InputEvent { Kind = kind, Button = 3, X = x, Y = y });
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
