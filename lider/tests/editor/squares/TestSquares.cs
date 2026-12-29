// A square stands in front of each color that is written in numbers. It takes the room of two characters, and is none of the text.
//   - What is written behind it is drawn, selected and pressed where it is seen: the column under a place and the place of a column stay each other's inverse
//   - The text, what is copied and what is saved have nothing of it
//   - It shows the color of the numbers as they are now, and a color that lets something through as such
//   - There is none in a comment, in a file that is no C#, and in a prompt
using Lub;
using LiderCore;
using LiderEditor;

class TestSquares : IGame
{
    const string Ink = "    static readonly Color Ink = new Color(1, 0.5f, 0);";
    const string Two = "\tDraw(\"色\", Color.Hex(0x336699), new Color(1, 0, 0, 0.5f), 9);";
    const string Source = $"class A\n{{\n{Ink}\n{Two}\n// new Color(1, 0, 0)\nColor.Hex(0x102030)\n}}\n";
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
        var view = Ed.Open(Ed.Write("Squares.cs", Source));
        Places(view);
        Draws(view);
        Selects(view);
        Follows(view);
        AreNone();
        Test.Pass();
    }

    static int ColOf(string line, string part) => (line.IndexOrNull(part) ?? 0) + 1;

    static void Places(DocView view)
    {
        var at = ColOf(Ink, "new Color");
        Near(Ed.ColX(view, 3, at - 1) + 3 * Ed.CellW, Ed.ColX(view, 3, at), "the color behind its square");
        Near(Ed.ColX(view, 3, 1), Ed.TextX(view), "the line begins");
        // The tab is four characters wide
        Near(Ed.ColX(view, 4, ColOf(Two, "Color.Hex")), Ed.TextX(view) + 17 * Ed.CellW, "the first color of two");
        Near(Ed.ColX(view, 4, ColOf(Two, "new Color")), Ed.TextX(view) + 40 * Ed.CellW, "the second color of two");
        Near(Ed.ColX(view, 6, 1), Ed.TextX(view) + 2 * Ed.CellW, "a color at the start of a line");
        for (var line = 3; line <= 6; line++)
        {
            var s = Ed.Line(view, line);
            for (var b = 0; b <= s.ByteCount(); b = b < s.ByteCount() ? s.NextAt(b) : b + 1)
            {
                // A click near the right edge scrolls
                if (Ed.ColX(view, line, b + 1) > Ed.ViewW - 6 * Ed.CellW)
                    break;
                Ed.Click(view, Ed.ColX(view, line, b + 1) + 1, Ed.LineY(view, line) + 5);
                Ed.CheckCursor(view, line, b + 1);
            }
        }
        // On the square itself
        Ed.Click(view, Ed.ColX(view, 3, at) - 1.5f * Ed.CellW, Ed.LineY(view, 3) + 5);
        Ed.CheckCursor(view, 3, at);
    }

    static void Near(float got, float want, string what) => Test.Near(got, want, what);

    // The color of the largest rect that is drawn in the room in front of the column (0 if there is none)
    static int SquareAt(DocView view, int line, int col)
    {
        var right = Ed.ColX(view, line, col);
        var n = Ed.Draw(view);
        var color = 0;
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == DrawKind.Rect && Ed.CmdLine(i) == line && Ed.CmdX(i) >= right - 2 * Ed.CellW && Ed.CmdX(i) + Ed.CmdW(i) <= right)
                color = Ed.CmdColor(i);
        return color;
    }

    static void Draws(DocView view)
    {
        Ed.SetCursor(view, 1, 1);
        Test.Check(SquareAt(view, 3, ColOf(Ink, "new Color")) == (0xFF8000 << 8 | 0xFF), $"the square of {Ink} has the color {SquareAt(view, 3, ColOf(Ink, "new Color"))}");
        Test.Check(SquareAt(view, 4, ColOf(Two, "Color.Hex")) == (0x336699 << 8 | 0xFF), "the square of a hex color has another color");
        Test.Check(SquareAt(view, 4, ColOf(Two, "new Color")) == (0xFF0000 << 8 | 0x80), "the square does not show that a color lets something through");
        Test.Check(SquareAt(view, 5, 4) == 0, "a comment has a square");
        var word = Ed.Command(view, "new", 3);
        Test.Check(word >= 0, "the word behind the square is not drawn by itself");
        Near(Ed.CmdX(word), Ed.ColX(view, 3, ColOf(Ink, "new Color")), "the word behind the square is drawn");
        Near(Ed.CmdX(Ed.Command(view, "9", 4, 900)), Ed.ColX(view, 4, ColOf(Two, "9);")), "the text behind two squares is drawn");
    }

    static void Selects(DocView view)
    {
        Ed.Select(view, 3, ColOf(Ink, "= new"), 3, ColOf(Ink, "Color("));
        var n = Ed.Draw(view);
        var wide = 0.0f;
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == DrawKind.Rect && Ed.CmdLine(i) == 3 && Ed.CmdColor(i) == Style.Selection)
                wide = Ed.CmdW(i);
        Near(wide, 8 * Ed.CellW, "the width of '= new ' with the square in it");
        Test.Check(Ed.Selection(view) == "= new ", $"selected '{Ed.Selection(view)}'");
        Test.Check(Ed.AllText(view) == Source, "the squares are in the text");
        // To the end of a line that is as wide as the window only with its squares
        Ed.Ctrl(Key.S);
        Test.Check(!Ed.Read("Squares.cs").Contains("□") && Ed.Read("Squares.cs").Contains("static readonly Color Ink = new Color(1, 0.5f, 0);"), $"saved '{Ed.Read("Squares.cs")}'");
        var wideView = Ed.Open(Ed.Write("Wide.cs", $"{Ink} {Ink}\n"));
        Ed.SetCursor(wideView, 1, 2 * Ink.ByteCount() + 2);
        Ed.Step();
        Test.Check(Ed.TextX(wideView) < 0 && Ed.Carets(wideView)[0].X <= Ed.ViewW, "the end of the line is not scrolled to");
        _ = Ed.Draw(wideView);
        Test.Check(Ed.Carets(wideView)[0].X <= Ed.ViewW, $"the cursor is at {Ed.Carets(wideView)[0].X}, outside of the view");
        Ed.Focus(view);
    }

    static void Follows(DocView view)
    {
        var line = Test.LineWith([.. Ed.AllText(view).SplitBy("\n")], "Ink") + 1;
        var at = ColOf(Ed.Line(view, line), "new Color");
        Ed.SetCursor(view, line, ColOf(Ed.Line(view, line), "0.5f"));
        Ed.Press(Key.Delete);
        Ed.Type("1");
        Test.Check(Ed.Line(view, line).Contains("new Color(1, 1.5f, 0)"), $"typed: '{Ed.Line(view, line)}'");
        // What is brighter than the display is shown as bright as it can
        Test.Check(SquareAt(view, line, at) == (0xAAFF00 << 8 | 0xFF), "the square does not follow the text");
        Ed.SetCursor(view, line, at);
        Ed.Type("/");
        Ed.Type("/");
        Near(Ed.ColX(view, line, at + 2), Ed.TextX(view) + (at + 1) * Ed.CellW, "a color that became a comment stands without a square");
    }

    static void AreNone()
    {
        var plain = Ed.Open(Ed.Write("squares.txt", $"{Ink}\n"));
        Near(Ed.ColX(plain, 1, ColOf(Ink, "new Color")), Ed.TextX(plain) + (ColOf(Ink, "new Color") - 1) * Ed.CellW, "a color in a file that is no C#");
    }
}
