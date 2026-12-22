// Checks cursor movement and the edit commands of the keymap.
//   - Moving up/down keeps the visual column (full-width characters are 2 columns) and does not stop in the middle of a UTF-8 character. It goes back to the earlier column even after passing through a short line
//   - Moving left/right or typing keeps that column
//   - Ctrl+[ and Ctrl+] move to the ends of blocks separated by blank lines, and Ctrl+Left/Right move to word boundaries
//   - Home moves after the indentation, and pressing it again moves to the start of the line
//   - Return carries over the indentation, and Backspace deletes 4 spaces at once
//   - Tab and Shift+Tab add and remove indentation, and Ctrl+/ toggles line comments
//   - Ctrl+D selects a word, and pressing it again adds a cursor at the next occurrence of the same word (typing goes into both)
//   - Ctrl+X cuts the line and Ctrl+V pastes it
using Lub;

class TestMoves : IGame
{
    const string Text = "class A\n{\n    // 日本語のコメント\n    {\n        return 1;\n    }\n\n    int x = 1; int y = x;\n}\n";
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
        Ed.Boot();
        var id = Ed.Open(Ed.Write("Moves.cs", Text));
        // Up from column 11 of line 5 (after "        re"): through the short line "    {" to the same visual column on the full-width line
        Ed.SetCursor(id, 5, 11);
        Ed.Press(Key.Up);
        Ed.CheckCursor(id, 4, 6);
        Ed.Press(Key.Up);
        // Column 10 is left of the middle of "本" after "    // 日" (9 columns), so it is before "本" (byte position 11)
        Ed.CheckCursor(id, 3, 11);
        Ed.Press(Key.Down);
        Ed.Press(Key.Down);
        Ed.CheckCursor(id, 5, 11);
        // Moving left by one gives column 9, which on the line above is right of the middle of "日", so it is again before "本"
        Ed.Press(Key.Left);
        Ed.Press(Key.Up);
        Ed.Press(Key.Up);
        Ed.CheckCursor(id, 3, 11);
        Ed.Press(Key.Right);
        Ed.CheckCursor(id, 3, 14);
        // Block and word boundaries
        Ed.Ctrl(Key.RightBracket);
        Ed.CheckCursor(id, 7, 1);
        Ed.SetCursor(id, 9, 1);
        Ed.Ctrl(Key.LeftBracket);
        Ed.CheckCursor(id, 8, 5);
        Ed.Ctrl(Key.Right);
        Ed.CheckCursor(id, 8, 8);
        Ed.Ctrl(Key.Right);
        Ed.CheckCursor(id, 8, 10);
        Ed.Ctrl(Key.Left);
        Ed.CheckCursor(id, 8, 9);
        Ed.Press(Key.Home);
        Ed.CheckCursor(id, 8, 5);
        Ed.Press(Key.Home);
        Ed.CheckCursor(id, 8, 1);
        // Newline that carries over the indentation, and Backspace over 4 spaces
        Ed.SetCursor(id, 5, 18);
        Ed.Press(Key.Enter);
        Test.Check(Ed.Line(id, 6) == "        ", $"newline indent: '{Ed.Line(id, 6)}'");
        Ed.Press(Key.Backspace);
        Test.Check(Ed.Line(id, 6) == "    ", $"backspace in the indent: '{Ed.Line(id, 6)}'");
        Ed.Type("z");
        Test.Check(Ed.Line(id, 6) == "    z", $"typed: '{Ed.Line(id, 6)}'");
        Ed.Press(Key.Tab);
        Test.Check(Ed.Line(id, 6) == "    z    ", $"tab after text: '{Ed.Line(id, 6)}'");
        Ed.Shift(Key.Tab);
        Test.Check(Ed.Line(id, 6) == "z    ", $"shift+tab: '{Ed.Line(id, 6)}'");
        Ed.Ctrl(Key.Slash);
        Test.Check(Ed.Line(id, 6) == "// z    ", $"ctrl+/: '{Ed.Line(id, 6)}'");
        Ed.Ctrl(Key.Slash);
        Test.Check(Ed.Line(id, 6) == "z    ", $"ctrl+/ again: '{Ed.Line(id, 6)}'");
        // Ctrl+D: select x and add the next x
        Ed.SetCursor(id, 9, 9);
        Ed.Ctrl(Key.D);
        Test.Check(Ed.Selection(id) == "x", $"ctrl+d selected '{Ed.Selection(id)}'");
        Ed.Ctrl(Key.D);
        Ed.Type("q");
        Test.Check(Ed.Line(id, 9) == "    int q = 1; int y = q;", $"ctrl+d twice and typing: {Ed.Line(id, 9)}");
        Ed.Press(Key.Escape);
        _ = Ed.Draw(id);
        Test.Check(Ed.CaretCount(id) == 1, $"escape kept {Ed.CaretCount(id)} cursors");
        // Cut and paste a line
        var lines = Ed.LineCount(id);
        Ed.SetCursor(id, 1, 3);
        Ed.Ctrl(Key.X);
        Test.Check(Ed.LineCount(id) == lines - 1 && Ed.Line(id, 1) == "{", $"ctrl+x cut the line: {Ed.Line(id, 1)}");
        Ed.Ctrl(Key.V);
        Test.Check(Ed.Line(id, 1) == "class A" && Ed.Line(id, 2) == "{", $"ctrl+v pasted the line above: {Ed.Line(id, 1)}");
        Test.Pass();
    }
}
