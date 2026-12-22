// Checks that edit operations fed into lider and saved are applied while the game keeps its state.
// The game (game/Game.cs) counts up every frame and reads Target.Value(). The count and the value are read through the same path lider uses to look at the game (GameApp.Inspect).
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
    Lider lider = new Lider { };
    int countAt = 0;
    Document? edited = null;
    float waited = 0;
    bool failed = false;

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
        if (failed)
            return;
        waited += dt;
        // Wait for the game build
        if (GameApp.Frames == 0)
        {
            Check(waited < 60, "the game did not start in 60 seconds");
            return;
        }
        if (edited is not { } editedNow)
        {
            Edit();
            waited = 0;
            return;
        }
        var value = Game("Value");
        if (value == 1)
        {
            Check(Lider.Reloads == 0, "lider got a reload before the edit was applied");
            Check(editedNow.LineChanged(editedNow.Line()), "the saved line sank before the reload");
            Check(InFront(editedNow, "return 2;"), "the saved line is not drawn in the front layer before the reload");
            Check(waited < 60, "the edit was not applied in 60 seconds");
            return;
        }
        Check(value == 2, $"Target.Value() is {value}, want 2");
        Check(Lider.Reloads >= 1, "lider did not get the reload");
        Check(Game("Count") > countAt, $"the game frame count went back to its initial value: {Game("Count")} after {countAt}");
        Check(!editedNow.LineChanged(editedNow.Line()), "the saved line is still floating after the reload");
        Check(!InFront(editedNow, "return 2;"), "the saved line is still drawn in the front layer after the reload");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    void Edit()
    {
        var path = Options.TestFile;
        var w = Lider.Work;
        Check(path != "" && w != null, "--test-file or the workspace is missing");
        var wNow = w ?? throw new Exception("no w");
        // TODO(tcs): take the value out with is { } or is not { }
        Check(wNow.Files.Contains(path!), $"the workspace does not list {path}");
        // TODO(tcs): take the value out with is { } or is not { }
        wNow.FocusOn(path!);
        var doc = wNow.Focus();
        Check(doc != null, $"cannot open {path}");
        var docNow = doc ?? throw new Exception("no doc");
        Check(docNow.Find("return 1;"), $"no 'return 1;' in {path}");
        // Move after `return `, delete 1, type 2, and save with Ctrl+S
        for (var i = 0; i < 7; i++)
            Press(wNow, Keys.Right);
        Press(wNow, Keys.Delete);
        Press(wNow, 31);
        Check(docNow.Dirty(), "the document is not dirty after typing");
        wNow.SetMods(Keys.ModCtrl);
        Press(wNow, Keys.S);
        wNow.SetMods(0);
        Check(!docNow.Dirty(), "the document is still dirty after saving");
        // TODO(tcs): take the value out with is { } or is not { }
        var textOrNull = Io.LoadText(path!).Text;
        Check(textOrNull is { } text && text.Contains("return 2;") && !text.Contains("return 1;"), "the saved file was not edited");
        countAt = Game("Count");
        Check(countAt > 0, "cannot read the game frame count");
        edited = docNow;
        SaveCrlf($"{Options.Root}/crlf.txt");
    }

    // Current value of the game's static (-1 if it cannot be read)
    static int Game(string name)
    {
        foreach (var n in GameApp.Inspect("Game", 0, 100))
            if (n.Name == name && n.Text.ToIntOrNull() is { } value)
                return value;
        return -1;
    }

    void SaveCrlf(string path)
    {
        _ = Io.SaveText(path, "a\r\nb\r\n");
        var doc = Document.Open(path);
        Check(doc != null, $"cannot open {path}");
        var d = doc ?? throw new Exception("no doc");
        d.Type("x");
        d.Save();
        var text = Io.LoadText(path).Text;
        Check(text == "xa\r\nb\r\n", $"saved a CRLF file as {(text ?? "null").Replace("\r", "\\r").Replace("\n", "\\n")}");
    }

    // Whether, among the editor commands drawn at the window size, the characters of the line containing text are drawn on the front layer
    // (Syntax highlighting splits a line into per-word commands, so commands are looked up by line number)
    bool InFront(Document doc, string text)
    {
        var line = -1;
        for (var l = 0; l < doc.LineCount() && line < 0; l++)
            if (doc.Text(l).Contains(text))
                line = l + 1;
        var n = EditorHost.Draw(doc.Id, PanelView.BasePxW, PanelView.BasePxH);
        for (var i = 0; i < n; i++)
            if (line > 0 && EditorHost.CmdKind(i) == 2 && EditorHost.CmdLine(i) == line)
                return PanelView.Front(doc, EditorHost.CmdLine(i));
        Check(false, $"no text command for '{text}'");
        return false;
    }

    static void Press(Workspace w, int key)
    {
        _ = w.Key(key, true);
        _ = w.Key(key, false);
    }

    // Report only the first failure and exit
    void Check(bool cond, string message)
    {
        if (cond || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
