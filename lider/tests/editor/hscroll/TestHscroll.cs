// Horizontal scrolling.
//   - When the cursor goes past the right side of the window, scroll horizontally until the cursor is visible
//   - When the cursor comes back to where it is visible without scrolling, scroll back to the left edge so the start of lines is not cut off
using Lub;

class TestHscroll : IGame
{
    bool ran = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        if (ran)
            return;
        ran = true;
        var text = "using System;\nclass A\n{\n    // xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\n    int x = 1;\n}\n";
        var view = Ed.Open(Ed.Write("Hscroll.cs", text));
        var left = Ed.TextX(view);
        // To the end of line 4 (a line longer than the window)
        Ed.SetCursor(view, 4, 78);
        Ed.Step();
        _ = Ed.Draw(view);
        Test.Check(Ed.TextX(view) < left, $"the end of the long line did not scroll: text at {Ed.TextX(view)}, left {left}");
        // To the end of the short line below (column 9): visible without scrolling
        Ed.Press(Key.Down);
        Ed.Step();
        _ = Ed.Draw(view);
        Ed.CheckCursor(view, 5, 15);
        Test.Check(Ed.TextX(view) == left, $"the view stayed scrolled on a short line: text at {Ed.TextX(view)}, want {left}");
        Test.Pass();
    }
}
