// If the saved version has a compile error, the game build's diagnostics (Lider.GameBuildFailed) attach the error to the panel's file and line, and it disappears when the reload of the fixed version is applied.
// The panel rewrites and saves game/Target.cs (part of the build of the game lider opens), so it goes through lub's watch and tcs.
// The rewrite happens after the game starts running.
using Lub;
using LiderCore;
using LiderEditor;

class TestBuildError : IGame
{
    Lider lider = new Lider { };
    const int Delete = 76;
    int frames = 0;
    int stage = 0;
    float waited = 0;
    bool failed = false;
    Document? doc = null;
    int line = 0;
    int reloads = 0;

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
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    void TestFrame(float dt)
    {
        frames++;
        if (failed || frames < 3)
            return;
        var w = Lider.Work ?? throw new Exception("no work");
        waited += dt;
        // Wait for the game build
        if (GameApp.Frames == 0)
        {
            Check(waited < 60, "the game did not start in 60 seconds");
            return;
        }
        Check(waited < 60, $"stage {stage} did not finish in 60 seconds ({w.Errors.Count} errors, {Lider.Reloads} reloads)");
        if (stage == 0)
        {
            w.FocusOn(Options.TestFile);
            var d = w.Focus() ?? throw new Exception("no focus");
            doc = d;
            line = IndexOf(d.Lines(), "return 1;");
            reloads = Lider.Reloads;
            Replace(line, "1", "missing");
            stage = 1;
            waited = 0;
            return;
        }
        if (stage == 1)
        {
            if (w.Errors.Count == 0)
                return;
            var d = doc ?? throw new Exception("no doc");
            var mine = w.ErrorsIn(d.Path);
            Check(w.Failures == 1 && mine.Count == 1, $"got {w.Errors.Count} errors, {mine.Count} in {d.Path} ({(w.Errors.Count > 0 ? w.Errors[0].Path : "")})");
            if (failed)
                return;
            Check(Lider.Reloads == reloads, "the version with the error was reloaded");
            Check(mine[0].Line == line && mine[0].Message.Contains("'missing'"), $"the error is on line {mine[0].Line}: {mine[0].Message}");
            Replace(line, "missing", "2");
            stage = 2;
            waited = 0;
            return;
        }
        if (w.Errors.Count > 0 || Lider.Reloads == reloads)
            return;
        Check(w.Failures == 1, "the fixed save failed again");
        Check(Value() == 2, $"the game reads {Value()} from the fixed version, want 2");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    // Current value of the game's Value (-1 if it cannot be read)
    static int Value()
    {
        foreach (var n in GameApp.Inspect("Game", 0, 100))
            if (n.Name == "Value" && n.Text.ToIntOrNull() is { } value)
                return value;
        return -1;
    }

    // Retypes from as to on line line and saves
    void Replace(int line, string from, string to)
    {
        var d = doc ?? throw new Exception("no doc");
        var col = Utf8.IndexOf(d.Text(line), from);
        EditorHost.Focus(d.Id);
        d.MoveTo(line, col);
        for (var i = 0; i < from.ByteCount(); i++)
        {
            EditorHost.Key(Delete, true);
            EditorHost.Key(Delete, false);
        }
        d.Type(to);
        d.Save();
    }

    static int IndexOf(List<string> lines, string part)
    {
        for (var i = 0; i < lines.Count; i++)
            if (lines[i].Contains(part))
                return i;
        return -1;
    }

    void Check(bool ok, string message)
    {
        if (ok || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
