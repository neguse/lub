// Selects by pressing the mouse inside the view.
//   - The cursor moves before the character at the pressed point (after it, on the right half of the character)
//   - Pressing, moving, and releasing selects from the pressed point to there. Moving after releasing does not change it
//   - Pressing twice in a row selects a word, and three times selects a line
//   - Pressing the gutter moves to the start of the line
//   - The scroll position goes into LineY
using Lub;
using LiderEditor;

class TestMouse : IGame
{
    const string Word = "abcdefghijklmnopqrstuvwxyz";
    int stage = 0;
    float next = 0;
    DocView view = new DocView { Doc = new Doc { }, Metrics = new Metrics { } };

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    // px of the point dx columns from the left edge of the character at column col of line line (1-based, on an ASCII line)
    float X(int col, float dx)
    {
        return Ed.TextX(view) + (col - 1 + dx) * Ed.CellW;
    }

    float Y(int line)
    {
        return Ed.LineY(view, line) + Ed.LineH * 0.5f;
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
            var text = "";
            for (var i = 0; i < 40; i++)
                text = $"{text}// {Word} {Word}\n";
            view = Ed.Open(Ed.Write("Mouse.cs", text));
            Ed.Click(view, X(5, 0.25f), Y(3));
            Ed.CheckCursor(view, 3, 5);
            Ed.Click(view, X(5, 0.75f), Y(4));
            Ed.CheckCursor(view, 4, 6);
            // gutter
            Ed.Click(view, 5, Y(6));
            Ed.CheckCursor(view, 6, 1);
        }
        else if (stage == 1)
        {
            Ed.PressAt(view, X(4, 0), Y(2));
            Ed.Drag(view, X(8, 0), Y(4));
            Ed.Release(view);
            var s = Ed.Selection(view);
            Test.Check(s == $"{Word} {Word}\n// {Word} {Word}\n// abcd", $"dragging selected '{s}'");
            Ed.Drag(view, X(8, 0), Y(9));
            Test.Check(Ed.Selection(view) == s, "moving after the release changed the selection");
        }
        else if (stage == 2)
        {
            Ed.Click(view, X(10, 0), Y(2));
            Ed.Click(view, X(10, 0), Y(2));
            Test.Check(Ed.Selection(view) == Word, $"a double click selected '{Ed.Selection(view)}'");
            Ed.Click(view, X(10, 0), Y(2));
            Test.Check(Ed.Selection(view) == $"// {Word} {Word}\n", $"a triple click selected '{Ed.Selection(view)}'");
        }
        else if (stage == 3)
        {
            // Line 11 comes below the top margin (y = 7). Line 10, half visible in the top margin, also counts as a visible line (same as Lite XL's get_visible_line_range)
            Ed.ScrollToTop(view, 11);
            Test.Check(Ed.FirstLine(view) == 10 && Ed.LineY(view, 11) == 7, $"ScrollToLine 11: first line {Ed.FirstLine(view)} at {Ed.LineY(view, 11)}");
            Ed.Click(view, X(1, 0), Y(12));
            Ed.CheckCursor(view, 12, 1);
            // Pressing and calling Step does not move the visible area
            Ed.Step();
            Test.Check(Ed.FirstLine(view) == 10, $"the click scrolled to line {Ed.FirstLine(view)}");
            Test.Pass();
            return;
        }
        stage++;
    }
}
