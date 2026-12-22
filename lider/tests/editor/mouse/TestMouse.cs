// Selects by pressing the mouse inside the view.
//   - The cursor moves before the character at the pressed point (after it, on the right half of the character)
//   - Pressing, moving, and releasing selects from the pressed point to there. Moving after releasing does not change it
//   - Pressing twice in a row selects a word, and three times selects a line
//   - Pressing the gutter moves to the start of the line
//   - The scroll position goes into LineY
using Lub;

class TestMouse : IGame
{
    const string Word = "abcdefghijklmnopqrstuvwxyz";
    int stage = 0;
    float next = 0;
    int id = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    // px of the point dx columns from the left edge of the character at column col of line line (1-based, on an ASCII line)
    float X(int col, float dx)
    {
        return Ed.TextX(id) + (col - 1 + dx) * Ed.CellW;
    }

    float Y(int line)
    {
        return Ed.LineY(id, line) + Ed.LineH * 0.5f;
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        if (Test.Failed || Sys.Seconds() < next)
            return;
        // Wait longer than 0.4 seconds so it does not count as a press in a row with the press of the previous stage
        next = Sys.Seconds() + 0.5f;
        if (stage == 0)
        {
            Ed.Boot();
            var text = "";
            for (var i = 0; i < 40; i++)
                text = $"{text}// {Word} {Word}\n";
            id = Ed.Open(Ed.Write("Mouse.cs", text));
            Ed.Click(id, X(5, 0.25f), Y(3));
            Ed.CheckCursor(id, 3, 5);
            Ed.Click(id, X(5, 0.75f), Y(4));
            Ed.CheckCursor(id, 4, 6);
            // gutter
            Ed.Click(id, 5, Y(6));
            Ed.CheckCursor(id, 6, 1);
        }
        else if (stage == 1)
        {
            Ed.PressAt(id, X(4, 0), Y(2));
            Ed.Drag(id, X(8, 0), Y(4));
            Ed.Release(id, X(8, 0), Y(4));
            var s = Ed.Selection(id);
            Test.Check(s == $"{Word} {Word}\n// {Word} {Word}\n// abcd", $"dragging selected '{s}'");
            Ed.Drag(id, X(8, 0), Y(9));
            Test.Check(Ed.Selection(id) == s, "moving after the release changed the selection");
        }
        else if (stage == 2)
        {
            Ed.Click(id, X(10, 0), Y(2));
            Ed.Click(id, X(10, 0), Y(2));
            Test.Check(Ed.Selection(id) == Word, $"a double click selected '{Ed.Selection(id)}'");
            Ed.Click(id, X(10, 0), Y(2));
            Test.Check(Ed.Selection(id) == $"// {Word} {Word}\n", $"a triple click selected '{Ed.Selection(id)}'");
        }
        else if (stage == 3)
        {
            // Line 11 comes below the top margin (y = 7). Line 10, half visible in the top margin, also counts as a visible line (same as Lite XL's get_visible_line_range)
            Ed.ScrollToLine(id, 11);
            Test.Check(Ed.FirstLine(id) == 10 && Ed.LineY(id, 11) == 7, $"ScrollToLine 11: first line {Ed.FirstLine(id)} at {Ed.LineY(id, 11)}");
            Ed.Click(id, X(1, 0), Y(12));
            Ed.CheckCursor(id, 12, 1);
            // Pressing and calling Step does not move the visible area
            Ed.Step();
            Test.Check(Ed.FirstLine(id) == 10, $"the click scrolled to line {Ed.FirstLine(id)}");
            Test.Pass();
            return;
        }
        stage++;
    }
}
