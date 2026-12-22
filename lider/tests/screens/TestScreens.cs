// Shows screen outlines and name tags, and moves a screen by grabbing its tag.
//   - Tags appear only while Alt is held
//   - Tags appear inside the display. Grabbing the tag of a movable screen with the right button and moving it makes the grabbed point follow the pointed point
//   - Turning the wheel while grabbing changes the depth
//   - After moving, windows can be pointed at where they are visible
//   - The tag of a screen that cannot be moved cannot be grabbed
//   - A command can change the anchor, and restoring the arrangement also restores the screen's position and anchor
using Lub;
using LiderCore;

class TestScreens : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    float waited = 0;
    float windowX = 0;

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
        if (frames == 2)
            w.FocusOn(Options.TestFile);
        if (frames < 6)
            return;
        waited += dt;
        if (waited < 0.4f)
            return;
        waited = 0;
        var code = w.CodeScreen;
        var window = lider.FocusWindow();
        var now = stage;
        stage++;
        switch (now)
        {
            case 0:
                Test.Check(!lider.ScreensLit() && lider.TagOf(code) == null, "the tags are out without Alt");
                w.SetMods(KeyMods.Alt);
                break;
            case 1:
                Test.Check(lider.ScreensLit() && lider.TagOf(code) != null && lider.TagOf(lider.Backdrop()) != null, "the tags are not out while Alt is down");
                // The tag of a screen that cannot be moved (the game view at the back) cannot be grabbed
                var fixedAt = TagPx(lider.Backdrop());
                lider.MouseDown(fixedAt.X, fixedAt.Y, MouseButton.Right);
                Test.Check(lider.HeldScreen() == null, "a screen that cannot move was grabbed");
                lider.MouseUp(fixedAt.X, fixedAt.Y, MouseButton.Right);
                var at = TagPx(code);
                Test.Check(at.X > 0 && at.X < 1280 && at.Y > 0 && at.Y < 720, $"the tag of the code screen is off the viewport: {at.X} {at.Y}");
                // The grabbed point (a point on the screen's surface) follows the pointed point
                var held = lider.TagOf(code) ?? throw new Exception("no tag");
                lider.MouseDown(at.X, at.Y, MouseButton.Right);
                Test.Check(lider.HeldScreen() == code, "the code screen was not grabbed by its tag");
                lider.MouseMove(at.X + 100, at.Y + 50);
                var moved = lider.SurfacePx(code, held.X, held.Y);
                Test.Near(moved.X, at.X + 100, "the held point x after the drag", 1.5f);
                Test.Near(moved.Y, at.Y + 50, "the held point y after the drag", 1.5f);
                Test.Check(code.Position.Y < 0 && code.Angle() > 0, $"the screen did not move right and down: {code.Angle()} {code.Position.Y}");
                Test.Near(code.Radius(), Space.R, "the depth after the drag", 0.001f);
                // Turning the wheel toward you moves it farther away
                lider.MouseWheel(-2);
                Test.Near(code.Radius(), Space.R * 1.21f, "the depth after the wheel", 0.001f);
                lider.MouseUp(at.X + 100, at.Y + 50, MouseButton.Right);
                Test.Check(lider.HeldScreen() == null, "the screen is still held after the release");
                w.SetMods(0);
                Test.Check(!lider.ScreensLit(), "the tags are out after Alt went up");
                break;
            case 2:
                // Grab the moved window at its visible center and drag it to the right
                var center = lider.ViewportPoint(Space.At(lider.WindowAngle(window), lider.WindowY(window), Space.R));
                Test.Check(center.X > 0 && center.X < 1280 && center.Y > 0 && center.Y < 720, $"the window is off the viewport: {center.X} {center.Y}");
                windowX = Position(window).X;
                lider.MouseDown(center.X, center.Y, MouseButton.Right);
                lider.MouseMove(center.X + 60, center.Y);
                Test.Check(Position(window).X > windowX + 0.01f, "the window was not grabbed where it is drawn");
                lider.MouseUp(center.X + 60, center.Y, MouseButton.Right);
                break;
            case 3:
                Test.Check(code.Anchor == ScreenAnchor.World, "the screen is fixed to the view at first");
                lider.Run("screen:anchor");
                Test.Check(code.Anchor == ScreenAnchor.View, "screen:anchor did not fix the screen to the view");
                break;
            case 4:
                var fixedCenter = lider.ViewportPoint(Space.At(lider.WindowAngle(window), lider.WindowY(window), Space.R));
                Test.Check(fixedCenter.X > 0 && fixedCenter.X < 1280 && fixedCenter.Y > 0 && fixedCenter.Y < 720, $"the window is off the viewport on the view: {fixedCenter.X} {fixedCenter.Y}");
                // Restoring the arrangement also restores the screen's position and anchor
                lider.Run($"arrange:{Lider.Overlay}");
                Test.Check(code.Anchor == ScreenAnchor.World, "the arrangement did not put the screen back on the world");
                Test.Near(code.Radius(), Space.R, "the depth after the arrangement", 0.001f);
                Test.Near(code.Position.Y, 0, "the height after the arrangement", 0.001f);
                Test.Pass();
                break;
            default:
                break;
        }
    }

    static Vec3 Position(Window window) => window.Position ?? throw new Exception("the window is not placed");

    // Display px of the center of screen's name tag
    Vec2 TagPx(Screen screen)
    {
        var tag = lider.TagOf(screen) ?? throw new Exception("no tag");
        return lider.SurfacePx(screen, tag.X, tag.Y);
    }
}
