// Feeds keys and characters into the editor core and checks the text, cursor, undo, saving, and drawn commands (the same operations as the former TestLiteXl).
//   - Ctrl+Home, followed by typed ASCII and Japanese, goes into the text even when queued in the same frame
//   - Moves with up/down/left/right and End, and does not stop in the middle of a Japanese character
//   - Typed characters replace the range selected with Shift+End
//   - Ctrl+Z undoes and Ctrl+Y redoes. Edits within 0.3 seconds are merged into one, so operations are spaced 0.4 seconds apart
//   - The contents of the file saved with Ctrl+S
//   - In the list of drawn commands, the typed line appears at the position of line 1 to the right of the gutter, with a width that counts full-width characters as 2 columns
//   - Scrolling by one wheel notch moves the first visible line
// Finally, prints the time taken by Step and Draw of a 1280 x 720 view.
using Lub;

class TestBasics : IGame
{
    const string Original = "// TestBasics が開いて書き換える file。\npublic static class Target\n{\n    public static int Value()\n    {\n        return 1;\n    }\n}\n";

    int stage = 0;
    float next = 0;
    int id = 0;
    string path = "";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        if (Test.Failed || Sys.Seconds() < next)
            return;
        next = Sys.Seconds() + 0.4f;
        if (stage == 0)
        {
            Ed.Boot();
            path = Ed.Write("Target.cs", Original);
            id = Ed.Open(path);
            Test.Check(Ed.LineCount(id) == 8, $"opened {Ed.LineCount(id)} lines");
            Test.Check(!Ed.Dirty(id), "dirty after opening");
        }
        else if (stage == 1)
        {
            Ed.Ctrl(Key.Home);
            Ed.Text("// abc ");
            Ed.Text("日本語");
            Ed.Press(Key.Enter);
            Ed.Step();
            Test.Check(Ed.Line(id, 1) == "// abc 日本語", $"typed line 1: {Ed.Line(id, 1)}");
            Test.Check(Ed.Line(id, 2) == "// TestBasics が開いて書き換える file。", $"line 2: {Ed.Line(id, 2)}");
            Ed.CheckCursor(id, 2, 1);
        }
        else if (stage == 2)
        {
            // 2 characters left from the end of the line, before "本" (byte position 11)
            Ed.Press(Key.Up);
            Ed.Press(Key.End);
            Ed.Press(Key.Left);
            Ed.Press(Key.Left);
            Ed.Step();
            Ed.CheckCursor(id, 1, 11);
        }
        else if (stage == 3)
        {
            Ed.Shift(Key.End);
            Ed.Step();
            Test.Check(Ed.Selection(id) == "本語", $"selected '{Ed.Selection(id)}'");
            Ed.Text("ほんご");
            Ed.Step();
            Test.Check(Ed.Line(id, 1) == "// abc 日ほんご", $"replaced line 1: {Ed.Line(id, 1)}");
        }
        else if (stage == 4)
        {
            Ed.Ctrl(Key.Z);
            Ed.Step();
            Test.Check(Ed.Line(id, 1) == "// abc 日本語", $"undo: {Ed.Line(id, 1)}");
            Test.Check(Ed.Selection(id) == "本語", $"undo restored the selection '{Ed.Selection(id)}'");
        }
        else if (stage == 5)
        {
            Ed.Ctrl(Key.Y);
            Ed.Step();
            Test.Check(Ed.Line(id, 1) == "// abc 日ほんご", $"redo: {Ed.Line(id, 1)}");
            Test.Check(Ed.Dirty(id), "not dirty before saving");
        }
        else if (stage == 6)
        {
            var saves = Ed.SaveCount(id);
            Ed.Ctrl(Key.S);
            Ed.Step();
            Test.Check(!Ed.Dirty(id), "still dirty after Ctrl+S");
            Test.Check(Ed.SaveCount(id) == saves + 1, "Ctrl+S was not counted");
            var text = Ed.Read(path);
            Test.Check(text == $"// abc 日ほんご\n{Original}", $"saved file: {text}");
        }
        else if (stage == 7)
            CheckDraw();
        else
        {
            Measure();
            Test.Check(Ed.LastError() == "", $"error: {Ed.LastError()}");
            Test.Pass();
            return;
        }
        stage++;
    }

    // Text command of line 1: right of the gutter, at the height of line 1, with a width of the 7 columns of "// abc " plus the 4 characters of "日ほんご" x 2 columns
    void CheckDraw()
    {
        var n = Ed.Draw(id, 1280, 720);
        Test.Check(n > 0 && Ed.CmdKind(0) == Ed.Clip && Ed.CmdW(0) == 1280 && Ed.CmdH(0) == 720, "the first command is not the clip of the view");
        var found = -1;
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == Ed.Glyphs && Ed.CmdText(i) == "// abc 日ほんご")
                found = i;
        Test.Check(found >= 0, $"no text command for the typed line in {n} commands");
        if (Test.Failed)
            return;
        var x = Ed.CmdX(found);
        var y = Ed.CmdY(found);
        var w = Ed.CmdW(found);
        // The gutter is a 1-digit line number plus 14 px of left and right padding
        Test.Check(x == Ed.CellW + 28, $"typed line at x {x}");
        Test.Check(y == 7, $"typed line at y {y}");
        Test.Check(Ed.CmdLine(found) == 1, $"typed line is tagged {Ed.CmdLine(found)}");
        Test.Check(w == 15 * Ed.CellW, $"typed line is {w} px wide, want {15 * Ed.CellW}");
        Test.Check(Ed.CmdFont(found) == "JetBrainsMono-Regular.ttf", $"typed line in font {Ed.CmdFont(found)}");
        Test.Check(Ed.TextX(id) == x && Ed.LineY(id, 1) == y && Ed.LineHeight(id) == Ed.LineH, "TextX, LineY or LineHeight do not match the command");
        // Line 2 is one line height lower
        var below = -1;
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == Ed.Glyphs && Ed.CmdText(i) == "// TestBasics が開いて書き換える file。")
                below = i;
        Test.Check(below >= 0 && Ed.CmdY(below) == y + Ed.LineH && Ed.CmdX(below) == x, "line 2 is not one line below line 1");
        // Line numbers are right-aligned in the gutter and are not attached to the line
        var number = -1;
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == Ed.Glyphs && Ed.CmdText(i) == "9")
                number = i;
        Test.Check(number >= 0 && Ed.CmdLine(number) == 0 && Ed.CmdX(number) == 14, "the line number 9 is not in the gutter");
        // The cursor is not drawn as a command (before "本" on line 1)
        Test.Check(Ed.CaretCount(id) == 1, $"carets: {Ed.CaretCount(id)}");
        Test.Check(Ed.CaretY(id, 0) == y, $"caret at y {Ed.CaretY(id, 0)}");
    }

    // Open a long file in a 1280 x 720 view and measure the time of one Step and one Draw
    static void Measure()
    {
        var text = "";
        for (var i = 0; i < 2000; i++)
            text = $"{text}    public static int Value{i}() {{ return \"text\" + {i} /* note */; }} // comment\n";
        var big = Ed.Open(Ed.Write("Big.cs", text));
        _ = Ed.Draw(big, 1280, 720);
        var top = Ed.FirstLine(big);
        Ed.Scroll(big, -3);
        Ed.Step();
        _ = Ed.Draw(big, 1280, 720);
        Test.Check(Ed.FirstLine(big) > top, $"scrolling 3 notches down kept the first line at {Ed.FirstLine(big)} (was {top})");
        Test.Check(Ed.ScrollY(big) == 150, $"scrolled to {Ed.ScrollY(big)} px");
        var rounds = 100;
        var t0 = Sys.Seconds();
        for (var i = 0; i < rounds; i++)
            Ed.Step();
        var t1 = Sys.Seconds();
        var cmds = 0;
        for (var i = 0; i < rounds; i++)
            cmds = Ed.Draw(big, 1280, 720);
        var t2 = Sys.Seconds();
        for (var i = 0; i < rounds; i++)
        {
            Ed.Text("x");
            Ed.Step();
            _ = Ed.Draw(big, 1280, 720);
        }
        var t3 = Sys.Seconds();
        // Jumping to the end highlights the lines up to there
        Ed.Ctrl(Key.End);
        Ed.Step();
        _ = Ed.Draw(big, 1280, 720);
        var t4 = Sys.Seconds();
        Console.WriteLine($"cost: step {Ms(t1 - t0, rounds)} ms, draw {Ms(t2 - t1, rounds)} ms ({cmds} commands), type+step+draw {Ms(t3 - t2, rounds)} ms, jump to the end {Ms(t4 - t3, 1)} ms, {Ed.LineCount(big)} lines");
        Ed.Close(big);
    }

    static string Ms(float seconds, int rounds)
    {
        return $"{Math.Round(seconds * 1000 / rounds * 100) / 100}";
    }
}
