// Display position of the cursor in the focused panel (Lider.CaretViewport; also written to standard output with --caret-log).
//   - It is inside the display, and its height is about the line height
//   - Moving it down 1 line moves it down by the line height, at the same x
using Lub;
using LiderCore;
using LiderEditor;

class TestCaret : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    Vec3 before = new Vec3(0, 0, 0);
    float waited = 0;
    int stage = 0;

    public void Init()
    {
        lider.Init(640, 360);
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
            lider.FocusFile().MoveTo(3, 4);
        }
        // Wait until the panel opens and stops (2 seconds)
        if (stage == 0 && frames > 2 && waited > 2)
        {
            stage = 1;
            waited = 0;
            before = lider.CaretViewport();
            var (sw, sh) = Gfx.Size();
            Test.Check(before.X > 0 && before.X < sw && before.Y > 0 && before.Y < sh, $"the caret is off the viewport: {before.X},{before.Y}");
            Test.Check(before.Z > 5 && before.Z < 60, $"the caret height is {before.Z}");
            lider.FocusFile().MoveTo(4, 4);
        }
        if (stage == 1 && waited > 1)
        {
            stage = 2;
            var after = lider.CaretViewport();
            Test.Check(Math.Abs(after.X - before.X) < 1, $"moving down changed x: {before.X} -> {after.X}");
            Test.Check(Math.Abs(after.Y - before.Y - before.Z) < 2, $"moving down one line moved y by {after.Y - before.Y}, the line is {before.Z}");
            Test.Pass();
        }
    }
}
