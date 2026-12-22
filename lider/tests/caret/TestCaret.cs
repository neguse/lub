// Display position of the cursor in the focused panel (Lider.CaretViewport; also written to standard output with --caret-log).
//   - It is inside the display, and its height is about the line height
//   - Moving it down 1 line moves it down by the line height, at the same x
using Lub;
using LiderCore;
using LiderEditor;

class TestCaret : IGame
{
    Lider lider = new Lider { };
    int frames = 0;
    bool failed = false;
    Vec3 before = new Vec3(0, 0, 0);
    float waited = 0;
    int stage = 0;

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
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
    }

    void TestFrame(float dt)
    {
        frames++;
        waited += dt;
        if (failed)
            return;
        var w = Lider.Work ?? throw new Exception("no work");
        if (frames == 2)
        {
            waited = 0;
            w.FocusOn(Options.TestFile);
            var focus = w.Focus() ?? throw new Exception("no focus");
            focus.MoveTo(3, 4);
        }
        // Wait until the panel opens and stops (2 seconds)
        if (stage == 0 && frames > 2 && waited > 2)
        {
            stage = 1;
            waited = 0;
            before = Lider.CaretViewport;
            var (sw, sh) = Gfx.Size();
            Check(before.X > 0 && before.X < sw && before.Y > 0 && before.Y < sh, $"the caret is off the viewport: {before.X},{before.Y}");
            Check(before.Z > 5 && before.Z < 60, $"the caret height is {before.Z}");
            var focus = w.Focus() ?? throw new Exception("no focus");
            focus.MoveTo(4, 4);
        }
        if (stage == 1 && waited > 1)
        {
            stage = 2;
            var after = Lider.CaretViewport;
            Check(Math.Abs(after.X - before.X) < 1, $"moving down changed x: {before.X} -> {after.X}");
            Check(Math.Abs(after.Y - before.Y - before.Z) < 2, $"moving down one line moved y by {after.Y - before.Y}, the line is {before.Z}");
            if (failed)
                return;
            Console.WriteLine("PASS");
            App.Quit(0);
        }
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
