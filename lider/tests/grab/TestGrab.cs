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
    LiderTest lider = new LiderTest { };
    int frame = 0;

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
        var w = lider.Work();
        // Put the inspector away so the window is placed in the middle of the screen
        lider.Inspector().Shown = false;
        w.FocusOn(target);
        var window = lider.FocusWindow();
        // The grab position and the move target are (x, y) on the surface of the code screen
        window.Position = new Vec3(0.2f, 0.1f, 0);
        window.Size = window.UnscaledSize();

        var grab = new Grab { };
        grab.Start(window, 0.25f, 0.0f);
        grab.Move(0.45f, -0.2f);
        Test.Near(Position(window).X, 0.4f, "x after a one-hand move");
        Test.Near(Position(window).Y, -0.1f, "height after a one-hand move");

        grab.StartTwo(new Vec3(-0.1f, 0, 0.3f), new Vec3(0.1f, 0, 0.3f));
        grab.MoveTwo(new Vec3(-0.2f, 0, 0.3f), new Vec3(0.2f, 0, 0.3f));
        Test.Near(window.Scale, 2, "scale after doubling the hands' distance");
        grab.Move(0.9f, 0.9f);
        Test.Near(Position(window).X, 0.4f, "a one-hand move during a two-hand grab");
        grab.MoveTwo(new Vec3(-5, 0, 0.3f), new Vec3(5, 0, 0.3f));
        Test.Near(window.Scale, Grab.MaxScale, "scale clamped at the maximum");
        grab.MoveTwo(new Vec3(-0.001f, 0, 0.3f), new Vec3(0.001f, 0, 0.3f));
        Test.Near(window.Scale, Grab.MinScale, "scale clamped at the minimum");

        grab.ReleaseTwo(0.5f, 0.0f);
        grab.Move(0.6f, 0.1f);
        Test.Near(Position(window).X, 0.5f, "x after going back to one hand");
        Test.Near(Position(window).Y, 0.0f, "height after going back to one hand");
        grab.Release();
        Test.Check(!grab.Holding(), "still holding after release");

        // Near the top edge of a window with height 0.2 and size 1.5, the ray hits even at a height that would miss at size 1
        window.Scale = 1.5f;
        var edge = 0.2f + PanelView.BaseH * 1.5f * 0.45f;
        var ray = new Ray(new Vec3(0, 0, 0), new Vec3(Math.Sin(0.5f) * Space.R, edge, Math.Cos(0.5f) * Space.R));
        Test.Check(Space.HitCurved(ray, 0.5f, 0.2f, Space.R, PanelView.BaseW * window.Scale, PanelView.BaseH * window.Scale) != null,
            "the scaled and raised window was not hit near its top");
        Test.Check(Space.HitCurved(ray, 0.5f, 0.2f, Space.R, PanelView.BaseW, PanelView.BaseH) == null,
            "an unscaled window was hit where only the scaled one should be");

        window.Position = null;
        window.Scale = 1;
        lider.Run("window:grow");
        Test.Near(window.Scale, 1.1f, "scale after Alt+PageUp");
        window.Position = null;
    }

    // After going through one lider frame, the window becomes a readable size on the non-XR plane
    void Sized()
    {
        var work = lider.Work();
        var window = lider.FocusWindow();
        Test.Check(Space.Flat, "not flat without XR");
        Test.Near(window.Scale, Space.FlatScale, "scale of a window opened without XR");
        window.Scale = 1;

        // The point at angle a and height y is at x = R * a, y on the plane
        var a = 0.25f;
        var ray = new Ray(new Vec3(0, 0, 0), new Vec3(a * Space.R, 0.2f, Space.R));
        var at = Space.OnCylinderAt(ray, Space.R) ?? throw new Exception("no at");
        Test.Near(at.Angle, a, "angle on the plane");
        Test.Near(at.Y, 0.2f, "height on the plane");
        var uv = Space.HitCurved(ray, a, 0.2f, Space.R, PanelView.BaseW, PanelView.BaseH) ?? throw new Exception("no uv");
        Test.Near(uv.X, 0.5f, "u at the center of a flat window");
        Test.Near(uv.Y, 0.5f, "v at the center of a flat window");
    }

    static Vec3 Position(Window window) => window.Position ?? throw new Exception("the window is not placed");

    void Dragged()
    {
        var work = lider.Work();
        var window = lider.FocusWindow();
        var (sw, sh) = Gfx.Size();
        float cx = sw * 0.5f;
        float cy = sh * 0.5f;

        lider.MouseDown(1, 1, MouseButton.Right);
        lider.MouseMove(cx, cy);
        Test.Near(lider.WindowAngle(window), 0, "right drag from outside the window moved it");
        lider.MouseUp(cx, cy, MouseButton.Right);

        lider.MouseDown(cx, cy, MouseButton.Right);
        lider.MouseMove(cx + sw * 0.1f, cy - sh * 0.1f);
        Test.Check(lider.WindowAngle(window) > 0.05f, $"right drag to the right: angle {lider.WindowAngle(window)}");
        Test.Check(lider.WindowY(window) > 0.05f, $"right drag up: y {lider.WindowY(window)}");
        lider.MouseWheel(1);
        Test.Near(window.Scale, 1.1f, "scale after the wheel during a right drag");
        lider.MouseUp(cx + sw * 0.1f, cy - sh * 0.1f, MouseButton.Right);

        work.Arrange(null);
        Test.Near(lider.WindowAngle(window), 0, "the only window did not go back to its place after the release");
        Test.Near(lider.WindowY(window), 0, "the window did not go back to the row after the release");
        Test.Pass();
    }
}
