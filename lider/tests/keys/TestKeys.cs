// Feeds lider key operations and checks the lines of the Document that opened Target.cs.
//   - Moving up/down keeps the visual column (full-width characters are 2 columns) and does not stop in the middle of a UTF-8 character
//   - lider's way of counting columns (Cells) matches the width the editor draws
//   - Even after passing through a short line, it goes back to the column from before moving up/down.
//     Moving left/right or typing keeps that column
//   - Hiding with F1 while holding Ctrl and then releasing Ctrl does not leave Ctrl held the next time it is shown
//   - Keys typed while hidden do not go into the Document
//   - Characters and the editor's key names are determined by the character lub passes, not by the physical position (JIS layout)
//   - Even if F1 is held down and repeated KeyDowns arrive, it toggles only once
using Lub;
using LiderCore;
using LiderEditor;

class TestKeys : IGame
{
    LiderTest lider = new LiderTest { };
    bool ran = false;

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

    // Feed only once on the first frame
    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var path = Options.TestFile;
        var w = lider.Work();
        w.FocusOn(path);
        if (w.Focus() is not { } doc)
        {
            Test.Check(false, $"cannot open {path}");
            return;
        }
        Test.Check(Ed.GoTo(doc, "static int"), $"no 'static int' in {path}");
        if (Test.Failed)
            return;

        // From column 11 of the ASCII line, go down through the short line `    {` to `        return 1;`
        var line = doc.Line();
        lider.PressInCode(Key.Down);
        lider.PressInCode(Key.Down);
        Test.Check(doc.Line() == line + 2 && doc.Col() == 11, $"Down twice moved to {doc.Line()}:{doc.Col()}, want {line + 2}:11");

        // Go up to the Japanese line and type. Column 11 is after "日本" (full-width characters are 2 columns)
        lider.PressInCode(Key.Up);
        lider.PressInCode(Key.Up);
        lider.PressInCode(Key.Up);
        lider.PressInCode(Key.A);
        Test.Check(doc.Line() == line - 1, $"Up moved to line {doc.Line()}, want {line - 1}");
        Test.Check(doc.Text(doc.Line()) == "    // 日本a語のコメント", $"typed after Up: {doc.Text(doc.Line())}");
        CheckCells(doc, doc.Text(doc.Line()), 2);

        // Go down at column 12 after typing, and go up at column 11 after moving left by one
        lider.PressInCode(Key.Down);
        Test.Check(doc.Col() == 12, $"Down after typing moved to column {doc.Col()}, want 12");
        lider.PressInCode(Key.Left);
        lider.PressInCode(Key.Up);
        lider.PressInCode(Key.Right);
        Test.Check(doc.Line() == line - 1 && doc.Col() == 14, $"Left, Up, Right moved to {doc.Line()}:{doc.Col()}, want {line - 1}:14");

        // With any physical key, if Mods is Ctrl it works as Ctrl (for setups that map CapsLock to Ctrl)
        lider.KeyDown(Key.CapsLock, KeyMods.Ctrl);
        Test.Check(lider.HeldMods().Ctrl, "Mods did not make Ctrl down");
        lider.KeyUp(Key.CapsLock);
        Test.Check(!lider.HeldMods().Ctrl, "Mods did not make Ctrl up");

        // Feed them in the order they arrive from lub.
        // The a typed while hidden belongs to the game and does not go into the Document
        lider.KeyDown(Key.F1);
        lider.KeyDown(Key.LeftCtrl, KeyMods.Ctrl);
        lider.KeyUp(Key.LeftCtrl);
        Test.Check(!lider.HeldMods().Ctrl, "Ctrl stayed down after it was released while hidden");
        lider.KeyUp(Key.F1);
        lider.KeyDown(Key.A);
        lider.KeyUp(Key.A);
        lider.KeyDown(Key.F1);
        lider.KeyUp(Key.F1);
        Test.Check(!w.OnGame(), "lider is not active after pressing F1 twice");
        lider.KeyDown(Key.A);
        lider.KeyUp(Key.A);
        Test.Check(doc.Text(doc.Line()) == "    // 日本aa語のコメント", $"typed after F1: {doc.Text(doc.Line())}");

        // JIS layout: the US [ position is @, Shift+2 is ", and the ¥ and "ろ" keys. Hankaku/Zenkaku does not type a character
        lider.PressAs(Key.LeftBracket, 0, '@', '@');
        lider.PressAs(Key.Digit2, KeyMods.Shift, '"', '2');
        lider.PressAs(Key.Unknown, 0, '\\', '\\');
        lider.PressAs(Key.Unknown, KeyMods.Shift, '_', '\\');
        lider.PressAs(Key.Grave, 0, 0, 0);
        lider.PressAs(Key.Unknown, 0, 0xA5, 0xA5);
        Test.Check(doc.Text(doc.Line()) == "    // 日本aa@\"\\_¥語のコメント", $"typed on JIS: {doc.Text(doc.Line())}");

        // The keymap is also looked up by logical key: Ctrl with the JIS @ does nothing, and Ctrl with the [ at the US ] position moves to the previous block
        var jisLine = doc.Line();
        lider.PressAs(Key.LeftBracket, KeyMods.Ctrl, '@', '@');
        Test.Check(doc.Line() == jisLine, $"Ctrl+@ ran the binding of Ctrl+[: line {doc.Line()}");
        var deep = Ed.GoTo(doc, "return 1;");
        Test.Check(deep, "no 'return 1;'");
        var bodyLine = doc.Line();
        lider.PressAs(Key.RightBracket, KeyMods.Ctrl, '[', '[');
        Test.Check(doc.Line() < bodyLine, $"Ctrl+[ on JIS did not move from line {bodyLine}");
        lider.KeyUp(Key.LeftCtrl);

        lider.KeyDown(Key.F1);
        lider.KeyDown(Key.F1);
        lider.KeyUp(Key.F1);
        Test.Check(w.OnGame(), "holding F1 toggled lider more than once");
        Test.Pass();
    }

    // lider's columns (Cells, the columns where MonoText places characters) match the width the editor drew: width of the full-width line = number of columns x the column width derived from the ASCII line (line asciiLine, 1-based).
    // The ASCII line is split into per-word commands by highlighting, so the widths of the text commands on that line are added up
    void CheckCells(Document doc, string wide, int asciiLine)
    {
        var n = Ed.Draw(doc.View, PanelView.BasePxW, PanelView.BasePxH);
        var ascii = doc.Text(asciiLine - 1);
        var wideW = -1.0f;
        var asciiW = 0.0f;
        for (var i = 0; i < n; i++)
        {
            if (Ed.CmdKind(i) != DrawKind.Text)
                continue;
            if (Ed.CmdText(i) == wide)
                wideW = Ed.CmdW(i);
            if (Ed.CmdLine(i) == asciiLine)
                asciiW += Ed.CmdW(i);
        }
        var cell = asciiW / ascii.ByteCount();
        Test.Check(wideW > 0 && cell > 0 && Math.Abs(wideW - Cells.Before(wide, wide.ByteCount()) * cell) < 0.01f,
            $"'{wide}' is {wideW} px wide in the editor, {Cells.Before(wide, wide.ByteCount())} cells of {cell} px in lider");
    }
}
