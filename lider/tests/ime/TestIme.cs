// Types Japanese with jamo (kana-kanji conversion) in lider's window. Keys are fed through Workspace.Key.
//   - Ctrl+Space switches to kana mode, and typing romaji shows the kana being converted inline at the cursor in the text
//   - Converting with Space shows the candidate list on the layer in front of the window (commands with line number -1)
//   - Confirming with Return puts the kanji into the text
//   - Escape during conversion cancels it and does not close the window. With kana mode turned off, typing produces ASCII
//   - During input, F7 converts to katakana, F9 to full-width Latin letters, F10 to half-width Latin letters, and F6 to hiragana. F6 and F7 are fed as lub events, to check that frame stepping does not take them
//   - Confirming writes the learned data to liderdata/jamo-user.dat (lider's data directory)
// The dictionary is dict/mozc.dict (the mount lub edit gives).
using Lub;
using LiderCore;
using LiderEditor;

class TestIme : IGame
{
    Lider lider = new Lider { };
    int mods = 0;
    const int Return = 40;
    const int Escape = 41;
    const int Space = 44;
    const int End = 77;
    const int F6 = 63;
    const int F7 = 64;
    const int F9 = 66;
    const int F10 = 67;
    bool ran = false;
    bool failed = false;

    public void Init()
    {
        TestInit();
        lider.Init();
    }

    public void Frame(float dt)
    {
        if (App.TakeError() is { } error) _ = OnError(error);
        TestFrame(dt);
        lider.Frame(dt);
    }

    static void TestInit()
    {
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var path = Options.TestFile;
        var w = Lider.Work;
        Check(path != "" && w != null, "--test-file or the workspace is missing");
        if (failed)
            return;
        var wNow = w ?? throw new Exception("no w");
        // TODO(tcs): take the value out with is { } or is not { }
        wNow.FocusOn(path!);
        var doc = wNow.Focus() ?? throw new Exception("no focus");
        // End of the `    // ` line (line 4)
        doc.MoveTo(3, 0);
        Press(wNow, End);
        var line = doc.Line();
        Check(doc.Text(line) == "    // ", $"line {line} is '{doc.Text(line)}'");

        Chord(wNow, Keys.ModCtrl, Space);
        Check(EditorHost.ImeEnabled(), "Ctrl+Space did not turn the kana mode on");
        Type(wNow, "kyouhaiitenkidesune");
        Check(EditorHost.ImeComposing(), "typing romaji did not start a composition");
        Check(doc.Text(line) == "    // きょうはいいてんきですね", $"the preedit is not inline: {doc.Text(line)}");

        Press(wNow, Space);
        EditorHost.Step();
        var n = EditorHost.Draw(doc.Id, PanelView.BasePxW, PanelView.BasePxH);
        var candidates = 0;
        for (var i = 0; i < n; i++)
            if (EditorHost.CmdKind(i) == 2 && EditorHost.CmdLine(i) == -1 && EditorHost.CmdText(i).StartsWith("1 "))
                candidates++;
        Check(candidates == 1, $"the candidate list is not drawn in the front layer ({candidates} first candidates)");

        Press(wNow, Return);
        Check(!EditorHost.ImeComposing(), "Return did not commit");
        Check(doc.Text(line) == "    // 今日はいい天気ですね", $"committed: {doc.Text(line)}");

        Type(wNow, "aiu");
        Check(EditorHost.Modal(), "the composition does not hold Escape");
        Press(wNow, Escape);
        Check(!EditorHost.ImeComposing() && wNow.Windows().Count == 1, "Escape did not cancel the composition, or closed the window");
        Check(doc.Text(line) == "    // 今日はいい天気ですね", $"after Escape: {doc.Text(line)}");

        Type(wNow, "aiu");
        Fn(F7);
        Check(doc.Text(line) == "    // 今日はいい天気ですねアイウ", $"after F7: {doc.Text(line)}");
        Fn(F9);
        Check(doc.Text(line) == "    // 今日はいい天気ですねａｉｕ", $"after F9: {doc.Text(line)}");
        Fn(F10);
        Check(doc.Text(line) == "    // 今日はいい天気ですねaiu", $"after F10: {doc.Text(line)}");
        Fn(F6);
        Check(doc.Text(line) == "    // 今日はいい天気ですねあいう", $"after F6: {doc.Text(line)}");
        Press(wNow, Return);
        Check(doc.Text(line) == "    // 今日はいい天気ですねあいう", $"committed after F6: {doc.Text(line)}");
        var statOrNull = Disk.Stat(Ime.UserPath);
        Check(statOrNull is { } stat && stat.Size > 0, $"the learned data was not written to '{Ime.UserPath}'");

        Chord(wNow, Keys.ModCtrl, Space);
        Type(wNow, "a");
        Check(!EditorHost.ImeEnabled() && doc.Text(line) == "    // 今日はいい天気ですねあいうa", $"after the kana mode off: {doc.Text(line)}");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    // Press and release a key into Lider.OnEvent, the same as the events that come from lub
    void Fn(int key)
    {
        lider.OnEvent(new KeyDownEvent(key, mods, Keys.UsChar(key, false), Keys.UsChar(key, false)));
        lider.OnEvent(new KeyUpEvent(key, mods, Keys.UsChar(key, false), Keys.UsChar(key, false)));
    }

    // Type lowercase letters by pressing keys
    static void Type(Workspace w, string s)
    {
        foreach (var c in Utf8.ByteList(s))
            Press(w, 4 + (c - 'a'));
    }

    static void Press(Workspace w, int key)
    {
        _ = w.Key(key, true);
        _ = w.Key(key, false);
    }

    void Chord(Workspace w, int modifier, int key)
    {
        mods = modifier;
        w.SetMods(modifier);
        Press(w, key);
        mods = 0;
        w.SetMods(0);
    }

    void Check(bool cond, string message)
    {
        if (cond || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }

    // TODO(tcs): the engine only tells the text of an error: App.Quit(1) ends the game, nothing goes on
    ErrorAction OnError(string message)
    {
        Console.WriteLine($"FAIL {message}");
        return ErrorAction.Abort;
    }
}
