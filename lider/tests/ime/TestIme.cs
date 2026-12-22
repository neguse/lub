// Types Japanese with jamo (kana-kanji conversion) in lider's window. Keys are fed through Workspace.Type.
//   - Ctrl+Space switches to kana mode, and typing romaji shows the kana being converted inline at the cursor in the text
//   - Converting with Space shows the candidate list on the layer in front of the window (commands with line number -1)
//   - Confirming with Return puts the kanji into the text
//   - Escape during conversion cancels it and does not close the window. With kana mode turned off, typing produces ASCII
//   - During input, F7 converts to katakana, F9 to full-width Latin letters, F10 to half-width Latin letters, and F6 to hiragana. F6, F7, F9 and F10 are fed as lub events, to check that frame stepping does not take them
//   - Confirming writes the learned data to liderdata/jamo-user.dat (lider's data directory)
// The dictionary is dict/mozc.dict (the mount lub edit gives).
using Lub;
using LiderCore;
using LiderEditor;

class TestIme : IGame
{
    LiderTest lider = new LiderTest { };
    const Key Return = Key.Enter;
    const Key Escape = Key.Escape;
    const Key Space = Key.Space;
    const Key End = Key.End;
    bool ran = false;

    public void Init()
    {
        lider.Init(320, 180);
    }

    public void Frame(float dt)
    {
        Test.CheckError();
        TestFrame(dt);
        lider.Frame(dt);
    }

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var path = Options.TestFile;
        var w = lider.Work();
        w.FocusOn(path);
        var doc = lider.FocusFile();
        // End of the `    // ` line (line 4)
        doc.MoveTo(3, 0);
        lider.PressInCode(End);
        var line = doc.Line();
        Test.Check(doc.Text(line) == "    // ", $"line {line} is '{doc.Text(line)}'");

        lider.PressInCode(Space, KeyMods.Ctrl);
        Test.Check(Ed.ImeEnabled(), "Ctrl+Space did not turn the kana mode on");
        lider.TypeInCode("kyouhaiitenkidesune");
        Test.Check(Ed.ImeComposing(), "typing romaji did not start a composition");
        Test.Check(doc.Text(line) == "    // きょうはいいてんきですね", $"the preedit is not inline: {doc.Text(line)}");

        lider.PressInCode(Space);
        Ed.Step();
        var n = Ed.Draw(doc.View, PanelView.BasePxW, PanelView.BasePxH);
        var candidates = 0;
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == DrawKind.Text && Ed.CmdLine(i) == -1 && Ed.CmdText(i).StartsWith("1 "))
                candidates++;
        Test.Check(candidates == 1, $"the candidate list is not drawn in the front layer ({candidates} first candidates)");

        lider.PressInCode(Return);
        Test.Check(!Ed.ImeComposing(), "Return did not commit");
        Test.Check(doc.Text(line) == "    // 今日はいい天気ですね", $"committed: {doc.Text(line)}");

        lider.TypeInCode("aiu");
        Test.Check(Ed.Modal(), "the composition does not hold Escape");
        lider.PressInCode(Escape);
        Test.Check(!Ed.ImeComposing() && w.Windows().Count == 1, "Escape did not cancel the composition, or closed the window");
        Test.Check(doc.Text(line) == "    // 今日はいい天気ですね", $"after Escape: {doc.Text(line)}");

        lider.TypeInCode("aiu");
        lider.Press(Key.F7);
        Test.Check(doc.Text(line) == "    // 今日はいい天気ですねアイウ", $"after F7: {doc.Text(line)}");
        lider.Press(Key.F9);
        Test.Check(doc.Text(line) == "    // 今日はいい天気ですねａｉｕ", $"after F9: {doc.Text(line)}");
        lider.Press(Key.F10);
        Test.Check(doc.Text(line) == "    // 今日はいい天気ですねaiu", $"after F10: {doc.Text(line)}");
        lider.Press(Key.F6);
        Test.Check(doc.Text(line) == "    // 今日はいい天気ですねあいう", $"after F6: {doc.Text(line)}");
        lider.PressInCode(Return);
        Test.Check(doc.Text(line) == "    // 今日はいい天気ですねあいう", $"committed after F6: {doc.Text(line)}");
        Test.Check(Io.Stat(Ed.ImeUserPath()).Size > 0, $"the learned data was not written to '{Ed.ImeUserPath()}'");

        lider.PressInCode(Space, KeyMods.Ctrl);
        lider.TypeInCode("a");
        Test.Check(!Ed.ImeEnabled() && doc.Text(line) == "    // 今日はいい天気ですねあいうa", $"after the kana mode off: {doc.Text(line)}");
        Test.Pass();
    }
}
