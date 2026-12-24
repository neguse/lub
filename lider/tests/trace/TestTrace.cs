// Checks lider's record of executed lines (TraceLog).
//   - A "file:line" key is split at the last ':' (the file path may contain ':'), and keys that cannot be read are discarded
//   - Frame advances by 1 per Take, and Age is how many frames ago the line ran (-1 after Fade frames)
//   - Active is whether any part of the file ran within Fade frames
//   - The site "file:line:col:target" of an assigned value is split at the last 3 ':', and ValuesAt returns the values of a line in column order (they disappear after Fade frames).
//     ChangedAt is the frame where the text changed (a value seen for the first time does not count as changed), and Steady is the number of frames the text before the change lasted. For numbers, the values of the most recent Fade frames are kept in Samples
//   - After Forget, no line has run and no value was assigned, but the file still counts as one that runs
//   - Even if written differently, paths whose tails match at '/' boundaries are the same file, and files that come later are matched again
//   - If several files match, it chooses in the order of the same path, then the single longest match, and if it cannot choose, it picks none of them.
//     Workspace.Resolve, which looks up from the minimap list, chooses the same way
using Lub;
using LiderCore;

class TestTrace : IGame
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

    // Check only once on the first frame
    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        CheckLog();
        CheckValues();
        CheckSameName();
        Test.Pass();
    }

    void CheckLog()
    {
        var log = new TraceLog { };
        log.Take([], []);
        Test.Check(log.Frame == 1, $"Frame is {log.Frame} after one Take, want 1");
        log.Hit("C:/src/a/Foo.cs:3");
        log.Hit("C:/src/a/Foo.cs:x");
        log.Hit(":4");
        log.Hit("Foo.cs");
        Test.Check(log.Age("a/Foo.cs", 3) == 0, $"line 3 of a/Foo.cs has age {log.Age("a/Foo.cs", 3)}, want 0");
        Test.Check(log.Age("a/Foo.cs", 4) == -1, $"line 4 of a/Foo.cs was never hit but has age {log.Age("a/Foo.cs", 4)}");
        log.Hit("C:/src/xa/Baz.cs:1");
        Test.Check(log.Age("a/Baz.cs", 1) == -1, "xa/Baz.cs was taken as a/Baz.cs");
        Test.Check(log.Active("C:/src/a/Foo.cs"), "a/Foo.cs is not active after a hit");
        for (var i = 0; i < TraceLog.Fade - 1; i++)
            log.Take([], []);
        Test.Check(log.Frame == TraceLog.Fade, $"Frame is {log.Frame}, want {TraceLog.Fade}");
        Test.Check(log.Age("a/Foo.cs", 3) == TraceLog.Fade - 1, $"line 3 has age {log.Age("a/Foo.cs", 3)}, want {TraceLog.Fade - 1}");
        Test.Check(log.Active("a/Foo.cs"), $"a/Foo.cs is not active {TraceLog.Fade - 1} frames after a hit");
        log.Take([], []);
        Test.Check(log.Age("a/Foo.cs", 3) == -1, $"line 3 has age {log.Age("a/Foo.cs", 3)} after fading, want -1");
        Test.Check(!log.Active("a/Foo.cs"), "a/Foo.cs is still active after fading");

        // A path that could not be matched is matched again when its file comes
        Test.Check(log.Age("/r/b/Bar.cs", 1) == -1, "b/Bar.cs has an age before any hit");
        log.Hit("b/Bar.cs:1");
        Test.Check(log.Age("/r/b/Bar.cs", 1) == 0, "b/Bar.cs was not found after its first hit");
    }

    void CheckValues()
    {
        var log = new TraceLog { };
        log.Take([], []);
        log.Value("C:/src/a/Foo.cs:3:20:b.Hp", "7");
        log.Value("C:/src/a/Foo.cs:3:9:a", "\"x:y\"");
        log.Value("C:/src/a/Foo.cs:x:9:a", "1");
        log.Value("Foo.cs:9", "1");
        var vs = log.ValuesAt("a/Foo.cs", 3);
        Test.Check(vs.Count == 2 && vs[0].Label == "a" && vs[0].Col == 9 && vs[1].Label == "b.Hp" && vs[1].Text == "7",
            $"line 3 has {vs.Count} values, want a then b.Hp");
        Test.Check(vs.Count == 2 && vs[0].Text == "\"x:y\"", "the text of a was not kept as is");
        Test.Check(log.ValuesAt("a/Foo.cs", 4).Count == 0, "line 4 has values");
        Test.Check(vs.Count == 2 && vs[1].ChangedAt < 0, "the first value counted as a change");
        Test.Check(vs.Count == 2 && vs[1].Count == 1 && vs[1].Samples[0] == 7, "the number 7 was not sampled");
        Test.Check(vs.Count == 2 && vs[0].Count == 0, "a string was sampled");
        log.Take([], []);
        log.Value("C:/src/a/Foo.cs:3:20:b.Hp", "7");
        Test.Check(vs.Count == 2 && vs[1].ChangedAt < 0, "the same text counted as a change");
        log.Take([], []);
        log.Value("C:/src/a/Foo.cs:3:20:b.Hp", "8.5");
        Test.Check(vs.Count == 2 && vs[1].ChangedAt == log.Frame, $"the change to 8.5 is at {vs[1].ChangedAt}, want {log.Frame}");
        Test.Check(vs.Count == 2 && vs[1].Steady == 2, $"7 lasted {vs[1].Steady} frames before the change, want 2");
        Test.Check(vs.Count == 2 && vs[1].Count == 3 && vs[1].Samples[2] == 8.5f && vs[1].SampleAt[2] == log.Frame, "8.5 was not sampled after 7 and 7");
        // Values whose assignments stopped disappear after Fade frames. The last frame is frame 1 for a and frame 3 for b.Hp
        for (var i = 0; i < TraceLog.Fade - 2; i++)
            log.Take([], []);
        Test.Check(log.ValuesAt("a/Foo.cs", 3).Count == 1, $"line 3 has {log.ValuesAt("a/Foo.cs", 3).Count} values after a faded, want 1");
        for (var i = 0; i < 2; i++)
            log.Take([], []);
        Test.Check(log.ValuesAt("a/Foo.cs", 3).Count == 0, "values of line 3 did not fade");
        // Numeric values are kept up to Fade, overwriting the oldest first
        for (var i = 0; i < TraceLog.Fade + 5; i++)
        {
            log.Take([], []);
            log.Value("C:/src/a/Foo.cs:3:20:b.Hp", $"{i}");
        }
        Test.Check(vs[1].Count == TraceLog.Fade, $"kept {vs[1].Count} samples, want {TraceLog.Fade}");
        log.Hit("C:/src/a/Foo.cs:3");
        log.Forget();
        Test.Check(log.Age("a/Foo.cs", 3) == -1 && log.ValuesAt("a/Foo.cs", 3).Count == 0 && log.Active("a/Foo.cs"), "did not forget the line and its values, or the file");
        log.Value("C:/src/a/Foo.cs:3:20:b.Hp", "9");
        var again = log.ValuesAt("a/Foo.cs", 3);
        Test.Check(again.Count == 1 && again[0].Count == 1 && again[0].ChangedAt < 0, "a value after Forget is not the first one");
    }

    void CheckSameName()
    {
        var log = new TraceLog { };
        log.Hit("p/Same.cs:1");
        log.Hit("q/Same.cs:2");
        Test.Check(log.Age("Same.cs", 1) == -1 && log.Age("Same.cs", 2) == -1, "Same.cs was taken as one of p/Same.cs and q/Same.cs");
        Test.Check(log.Age("/r/p/Same.cs", 1) == 0, "/r/p/Same.cs was not taken as p/Same.cs");
        Test.Check(TraceLog.Match("Same.cs", ["p/Same.cs", "Same.cs"]) == "Same.cs", "Match did not prefer the same path");
        Test.Check(TraceLog.Match("/r/src/Foo.cs", ["Foo.cs", "src/Foo.cs"]) == "src/Foo.cs", "Match did not prefer the longest match");

        var root = Options.Root;
        var w = lider.Work();
        _ = Io.SaveText($"{root}/p/Same.cs", "// p\n");
        _ = Io.SaveText($"{root}/q/Same.cs", "// q\n");
        w.Rescan();
        Test.Check(w.Resolve("Same.cs") == null, $"Resolve took Same.cs as {w.Resolve("Same.cs") ?? ""}");
        Test.Check(w.Resolve("p/Same.cs") == $"{root}/p/Same.cs", $"Resolve took p/Same.cs as {w.Resolve("p/Same.cs") ?? ""}");
    }
}
