// Checks the mapping between the lines of the text and the lines of the version the game is running (LiveLines).
//   - LineDiff.Match maps lines with the same content to lines of the previous version, even with added, removed, and changed lines. The mapping is increasing, and has the largest possible count
//   - Even when lines are added above, the lines below map to the same lines of the live version and are not treated as changed. Only added and changed lines are changed lines
//   - The window looks up executed lines and values by the line numbers of the live version, so values follow their line even when lines are added. They are not shown on changed or added lines
//   - When a reload is applied, the lines of the text become the lines of the live version as they are
using Lub;
using LiderCore;
using LiderEditor;

class TestLiveLine : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;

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
        frames++;
        if (Test.Failed || frames != 3)
            return;
        lider.FocusGame();
        CheckMatch();
        CheckDocument();
        Test.Pass();
    }

    void CheckMatch()
    {
        Same(LineDiff.Match(L("a b c"), L("a x b c")), [0, -1, 1, 2], "an added line");
        Same(LineDiff.Match(L("a b c"), L("a c")), [0, 2], "a removed line");
        Same(LineDiff.Match(L("a b c"), L("a x c")), [0, -1, 2], "a changed line");
        Same(LineDiff.Match(L("a b c d e"), L("a x c y e")), [0, -1, 2, -1, 4], "two changed lines");
        Same(LineDiff.Match(L(""), L("a")), [-1], "an empty before");
        Same(LineDiff.Match(L("a"), L("")), Lists.Repeat(0, 0), "an empty after");

        // Between versions made of lines of only a few kinds, whether the mapping is correct and the largest
        var seed = 1;
        for (var round = 0; round < 200 && !Test.Failed; round++)
        {
            List<string> before = [];
            List<string> after = [];
            seed = (seed * 75 + 74) % 65537;
            var n = seed % 12;
            seed = (seed * 75 + 74) % 65537;
            var m = seed % 12;
            for (var i = 0; i < n; i++)
            {
                seed = (seed * 75 + 74) % 65537;
                before.Add($"{seed % 3}");
            }
            for (var i = 0; i < m; i++)
            {
                seed = (seed * 75 + 74) % 65537;
                after.Add($"{seed % 3}");
            }
            var map = LineDiff.Match(before, after);
            var last = -1;
            var count = 0;
            for (var i = 0; i < m; i++)
            {
                if (map[i] < 0)
                    continue;
                Test.Check(map[i] > last && after[i] == before[map[i]], $"round {round}: line {i} is matched to {map[i]}");
                last = map[i];
                count++;
            }
            Test.Check(count == Lcs(before, after), $"round {round}: matched {count} lines, want {Lcs(before, after)}");
        }
    }

    void CheckDocument()
    {
        var text = MonoText.Make("test_liveline_mono", "data/UDEVGothic-Regular.ttf", 15);
        var doc = Ed.OpenFile(Options.TestFile, text);
        // Lines 8 and 9 (1-based) of the live version are Hp = 1 and Hp = 2
        var log = new TraceLog { };
        log.Take([], []);
        log.Hit("Target.cs:8");
        log.Value("Target.cs:8:9:Hp", "1");
        log.Value("Target.cs:9:9:Hp", "2");
        Test.Check(Shown(doc, log, 8) == "1" && Shown(doc, log, 9) == "2", $"values before editing are {Shown(doc, log, 8)} and {Shown(doc, log, 9)}");

        // Add one line below the '{' of Step: Hp = 1 becomes line 9 and Hp = 2 becomes line 10
        doc.MoveTo(6, doc.Text(6).ByteCount());
        Ed.Put(doc, "\n        var x = 0;");
        Ed.Step();
        Test.Check(doc.Text(8) == "        Hp = 1;", $"line 9 is {doc.Text(8)}");
        Test.Check(doc.LineChanged(7), "the added line 8 is not changed");
        Test.Check(!doc.LineChanged(8) && !doc.LineChanged(9) && !doc.LineChanged(10), "lines below the added line are changed");
        Test.Check(doc.LiveLine(8) == 7 && doc.LiveLine(10) == 9, $"line 9 is live line {doc.LiveLine(8)}, want 7");
        Test.Check(Shown(doc, log, 8) == "", $"the added line 8 shows {Shown(doc, log, 8)}");
        Test.Check(Shown(doc, log, 9) == "1" && Shown(doc, log, 10) == "2", $"values after adding are {Shown(doc, log, 9)} and {Shown(doc, log, 10)}");
        Test.Check(PanelView.AgeAt(doc, log, 9) == 0 && PanelView.AgeAt(doc, log, 8) == -1, "the hit line 8 did not follow to line 9");

        // Rewrite Hp = 2: no value is shown on that line
        doc.MoveTo(9, doc.Text(9).ByteCount() - 1);
        Ed.Put(doc, "0");
        Ed.Step();
        Test.Check(doc.Text(9) == "        Hp = 20;", $"line 10 is {doc.Text(9)}");
        Test.Check(doc.LineChanged(9) && Shown(doc, log, 10) == "", $"the changed line 10 shows {Shown(doc, log, 10)}");
        Test.Check(Shown(doc, log, 9) == "1", $"the untouched line 9 shows {Shown(doc, log, 9)}");

        // When a reload is applied, the text becomes the live version as it is
        Ed.SaveFile(doc);
        _ = doc.Reloaded(new DeclarationReader { }, null);
        Test.Check(doc.LiveLine(9) == 9 && !doc.LineChanged(7) && !doc.LineChanged(9), "lines are still changed after the reload");
    }

    // Value shown on line line (1-based) of the window ("" if none)
    static string Shown(Document doc, TraceLog log, int line)
    {
        var values = PanelView.ValuesAt(doc, log, line);
        return values.Count > 0 ? values[0].Text : "";
    }

    static List<string> L(string s)
    {
        List<string> list = [];
        foreach (var w in s.SplitBy(" "))
            if (w != "")
                list.Add(w);
        return list;
    }

    static int Lcs(List<string> a, List<string> b)
    {
        var t = Lists.Repeat(0, (a.Count + 1) * (b.Count + 1));
        var w = b.Count + 1;
        for (var i = 1; i <= a.Count; i++)
            for (var j = 1; j <= b.Count; j++)
                t[i * w + j] = a[i - 1] == b[j - 1] ? t[(i - 1) * w + j - 1] + 1 : Math.Max(t[(i - 1) * w + j], t[i * w + j - 1]);
        return t[a.Count * w + b.Count];
    }

    void Same(List<int> got, List<int> want, string what)
    {
        var ok = got.Count == want.Count;
        for (var i = 0; ok && i < got.Count; i++)
            ok = got[i] == want[i];
        Test.Check(ok, $"{what}: got [{got.Select(item => $"{item}").Join(",")}], want [{want.Select(item => $"{item}").Join(",")}]");
    }
}
