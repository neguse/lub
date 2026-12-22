// Types Japanese with jamo (src/Jamo.ref.cs). The dictionary is dict/mozc.dict (the mount lub edit gives) (if missing, the test passes without checking).
//   - Ctrl+Space switches to kana mode, and typing romaji shows the kana being converted inline at the cursor in the text
//   - Converting with Space shows the candidate list on the same front layer as the bars (commands with line number -1)
//   - Confirming with Return puts the kanji into the text. Replacing characters during conversion does not count toward the removal count
//   - Escape during conversion cancels it (while Modal, the editor takes the keys)
//   - During input, F7 converts to katakana, F9 to full-width Latin letters, F10 to half-width Latin letters, and F6 to hiragana
//   - Confirming writes the learned data to liderdata/jamo-user.dat (lider's data directory)
//   - With kana mode turned off, typing produces ASCII
using Lub;
using LiderEditor;

class TestIme : IGame
{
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
        var dict = "dict/mozc.dict";
        if (Io.Stat(dict).Kind == IoKind.Missing)
        {
            Console.WriteLine($"SKIP no dictionary at {dict}");
            Test.Pass();
            return;
        }
        Ed.ImeDict(dict);
        var id = Ed.Open(Ed.Write("Ime.cs", "class A\n{\n    // \n}\n"));
        Ed.SetCursor(id, 3, 8);
        Ed.Mods(true, false);
        Ed.Press(Key.Space);
        Ed.Mods(false, false);
        Test.Check(Ed.ImeEnabled(), "Ctrl+Space did not turn the kana mode on");
        var removed = Ed.RemovedCount(id);
        Ed.Type("kyouhaiitenkidesune");
        Test.Check(Ed.ImeComposing() && Ed.Modal(), "typing romaji did not start a composition");
        Test.Check(Ed.Line(id, 3) == "    // きょうはいいてんきですね", $"the preedit is not inline: {Ed.Line(id, 3)}");
        Ed.Press(Key.Space);
        Ed.Step();
        var n = Ed.Draw(id);
        var candidates = 0;
        for (var i = 0; i < n; i++)
            if (Ed.CmdKind(i) == DrawKind.Text && Ed.CmdLine(i) == -1 && Ed.CmdText(i).StartsWith("1 "))
                candidates++;
        Test.Check(candidates == 1, $"the candidate list is not drawn in the front layer ({candidates} first candidates)");
        Ed.Press(Key.Enter);
        Test.Check(!Ed.ImeComposing(), "Return did not commit");
        Test.Check(Ed.Line(id, 3) == "    // 今日はいい天気ですね", $"committed: {Ed.Line(id, 3)}");
        Test.Check(Ed.RemovedCount(id) == removed, "replacing the preedit was counted as removing");

        Ed.Type("aiu");
        Ed.Press(Key.Escape);
        Test.Check(!Ed.ImeComposing() && Ed.Line(id, 3) == "    // 今日はいい天気ですね", $"after Escape: {Ed.Line(id, 3)}");

        Ed.Type("aiu");
        Ed.Press(Key.F7);
        Test.Check(Ed.Line(id, 3) == "    // 今日はいい天気ですねアイウ", $"after F7: {Ed.Line(id, 3)}");
        Ed.Press(Key.F9);
        Test.Check(Ed.Line(id, 3) == "    // 今日はいい天気ですねａｉｕ", $"after F9: {Ed.Line(id, 3)}");
        Ed.Press(Key.F10);
        Test.Check(Ed.Line(id, 3) == "    // 今日はいい天気ですねaiu", $"after F10: {Ed.Line(id, 3)}");
        Ed.Press(Key.F6);
        Test.Check(Ed.Line(id, 3) == "    // 今日はいい天気ですねあいう", $"after F6: {Ed.Line(id, 3)}");
        Ed.Press(Key.Enter);
        Test.Check(Io.Stat(Ed.ImeUserPath()).Size > 0, $"the learned data was not written to '{Ed.ImeUserPath()}'");

        Ed.Mods(true, false);
        Ed.Press(Key.Space);
        Ed.Mods(false, false);
        Ed.Type("a");
        Test.Check(!Ed.ImeEnabled() && Ed.Line(id, 3) == "    // 今日はいい天気ですねあいうa", $"after the kana mode off: {Ed.Line(id, 3)}");
        Test.Pass();
    }
}
