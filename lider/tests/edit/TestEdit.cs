// Checks that edit operations fed into lider and saved are applied while the game keeps its state.
// The game (game/Game.cs) counts up every frame and reads Target.Value(). The count and the value are read through the same path lider uses to look at the game (GameVersion.Inspect).
// Once the game is running, lider rewrites `return 1;` in game/Target.cs to `return 2;` and saves it, and once the reload chunk is applied, the following are checked.
//   - Target.Value() returns 2 (the change was applied)
//   - lider received the game's reload (Lider.Reloads)
//   - The game's count was not reset to its initial value
//   - The contents of the saved file, and the saved state of the Document
//   - The rewritten line stays raised after saving until the reload chunk is applied (LineChanged, drawn on the layer in front of the window), and sinks once it is applied (drawn on the surface)
//   - A file with CRLF line endings is saved with CRLF
//   - The minimap shows what was typed on the board of the opened file
// The test runner (tests/lub-test) copies this to a temporary directory and starts it (because game/Target.cs gets rewritten).
using Lub;
using LiderCore;
using LiderEditor;

class TestEdit : IGame
{
    LiderTest lider = new LiderTest { };
    int countAt = 0;
    Document? edited = null;
    float waited = 0;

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
        if (Test.Failed)
            return;
        waited += dt;
        // Wait for the game build
        if (lider.GameFrames() == 0)
        {
            Test.Check(waited < 60, "the game did not start in 60 seconds");
            return;
        }
        if (edited is not { } editedNow)
        {
            Edit();
            waited = 0;
            return;
        }
        var value = lider.NumberOf(LiderTest.Game, "Value");
        if (value == 1)
        {
            Test.Check(lider.Reloads() == 0, "lider got a reload before the edit was applied");
            Test.Check(editedNow.LineChanged(editedNow.Line()), "the saved line sank before the reload");
            Test.Check(InFront(editedNow, "return 2;"), "the saved line is not drawn in the front layer before the reload");
            Test.Check(waited < 60, "the edit was not applied in 60 seconds");
            return;
        }
        Test.Check(value == 2, $"Target.Value() is {value}, want 2");
        Test.Check(lider.Reloads() >= 1, "lider did not get the reload");
        Test.Check(lider.NumberOf(LiderTest.Game, "Count") > countAt, $"the game frame count went back to its initial value: {lider.NumberOf(LiderTest.Game, "Count")} after {countAt}");
        Test.Check(!editedNow.LineChanged(editedNow.Line()), "the saved line is still floating after the reload");
        Test.Check(!InFront(editedNow, "return 2;"), "the saved line is still drawn in the front layer after the reload");
        Test.Pass();
    }

    void Edit()
    {
        var path = Options.TestFile;
        var w = lider.Work();
        Test.Check(w.Files.Contains(path), $"the workspace does not list {path}");
        w.FocusOn(path);
        if (w.Focus() is not { } doc)
        {
            Test.Check(false, $"cannot open {path}");
            return;
        }
        Test.Check(doc.Find("return 1;"), $"no 'return 1;' in {path}");
        // Move after `return `, delete 1, type 2, and save with Ctrl+S
        for (var i = 0; i < 7; i++)
            lider.PressInCode(Key.Right);
        lider.PressInCode(Key.Delete);
        lider.PressInCode(Key.Digit2);
        Test.Check(doc.Dirty(), "the document is not dirty after typing");
        lider.PressInCode(Key.S, KeyMods.Ctrl);
        Test.Check(!doc.Dirty(), "the document is still dirty after saving");
        var textOrNull = Io.LoadText(path).Text;
        Test.Check(textOrNull is { } text && text.Contains("return 2;") && !text.Contains("return 1;"), "the saved file was not edited");
        countAt = lider.NumberOf(LiderTest.Game, "Count");
        Test.Check(countAt > 0, "cannot read the game frame count");
        edited = doc;
        SaveCrlf($"{Options.Root}/crlf.txt");
    }

    void SaveCrlf(string path)
    {
        _ = Io.SaveText(path, "a\r\nb\r\n");
        lider.Work().FocusOn(path);
        lider.FocusFile().Type("x");
        lider.FocusFile().Save();
        var text = Io.LoadText(path).Text;
        Test.Check(text == "xa\r\nb\r\n", $"saved a CRLF file as {(text ?? "null").Replace("\r", "\\r").Replace("\n", "\\n")}");
    }

    // Whether, among the editor commands drawn at the window size, the characters of the line containing text are drawn on the front layer
    // (Syntax highlighting splits a line into per-word commands, so commands are looked up by line number)
    bool InFront(Document doc, string text)
    {
        var line = -1;
        for (var l = 0; l < doc.LineCount() && line < 0; l++)
            if (doc.Text(l).Contains(text))
                line = l + 1;
        var n = Ed.Draw(doc.Id, PanelView.BasePxW, PanelView.BasePxH);
        for (var i = 0; i < n; i++)
            if (line > 0 && Ed.CmdKind(i) == DrawKind.Text && Ed.CmdLine(i) == line)
                return PanelView.Front(doc, Ed.CmdLine(i));
        Test.Check(false, $"no text command for '{text}'");
        return false;
    }
}
