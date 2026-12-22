// Selects with the mouse inside lider's window. Events are fed to Lider.OnEvent, the same as those that come from lub.
// The window is placed in front (angle 0), so the center of the display hits a character on the middle line of the window. Every line of Target.cs is the same.
//   - Pressing, moving down, and releasing selects several lines from the pressed point. Moving after releasing does not change the selection
//   - Pressing twice in a row selects a word, and three times selects a line
using Lub;
using LiderCore;
using LiderEditor;

class TestSelect : IGame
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
        // Wait longer than 0.4 seconds so it does not count as a press in a row with the press of the previous stage
        next = Sys.Seconds() + 0.5f;
        var (sw, sh) = Gfx.Size();
        float cx = sw / 2;
        float cy = sh / 2;
        if (stage == 0)
        {
            var path = Options.TestFile;
            var w = lider.Work();
            // Put the inspector away so the window is placed in the middle of the screen
            lider.Inspector().Shown = false;
            w.FocusOn(path);
            id = lider.FocusWindow().Code().ViewId();
            // While it is moving, point at it using its visible size
            opening = 1.5f;
        }
        else if (stage == 1)
        {
            lider.MouseDown(cx, cy);
            lider.MouseMove(cx, cy + 60);
            lider.MouseUp(cx, cy + 60);
            var s = Ed.Selection(id);
            Test.Check(s.SplitBy("\n").Count >= 3, $"dragging down selected '{s}'");
            lider.MouseMove(cx, cy + 120);
            Test.Check(Ed.Selection(id) == s, $"moving after the release changed the selection to '{Ed.Selection(id)}'");
        }
        else if (stage == 2)
        {
            lider.Click(cx, cy);
            lider.Click(cx, cy);
            Test.Check(Ed.Selection(id) == Word, $"a double click selected '{Ed.Selection(id)}'");
            lider.Click(cx, cy);
            var line = $"// {Lists.Repeat(Word, 8).Join(" ")}";
            var s = Ed.Selection(id);
            Test.Check(s == line || s == $"{line}\n", $"a triple click selected '{s}'");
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
}
