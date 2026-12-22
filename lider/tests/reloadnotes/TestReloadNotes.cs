// When the initial value of a field is changed and saved, the game's reload notice (Lider.GameReloadNotes) arrives, and "Shift+F5 で作り直すと入る" appears at the bottom edge of the window that declares that field.
// It disappears when the next reload is applied.
// The window rewrites and saves game/Target.cs (part of the game build lider opens), so this goes through lub's watch and tcs.
// The rewrite happens after the game starts running.
using Lub;
using LiderCore;
using LiderEditor;

class TestReloadNotes : IGame
{
    Lider lider = new Lider { };
    const int Delete = 76;
    int frames = 0;
    int stage = 0;
    int reloads = 0;
    float waited = 0;
    bool failed = false;
    Document? doc = null;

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
        Check(waited < 60, $"stage {stage} did not finish in 60 seconds ({w.InitChanged.Count} notes, {Lider.Reloads} reloads)");
        if (stage == 0)
        {
            w.FocusOn(Options.TestFile);
            doc = w.Focus() ?? throw new Exception("no focus");
            Lider.Search.Refresh(w);
            Replace("Hp = 40", "40", "100");
            stage = 1;
            waited = 0;
            return;
        }
        if (stage == 1)
        {
            if (w.InitChanged.Count == 0)
                return;
            var notices = Lider.InitNotices(w, w.FocusWindow ?? throw new Exception("no focus window"));
            Check(w.InitChanged.Count == 1 && w.InitChanged[0] == "ReloadNotesTarget.Hp", $"got the notes {w.InitChanged.Join(", ")}");
            Check(notices.Count == 1 && notices[0].StartsWith("4: ReloadNotesTarget.Hp ") && notices[0].Contains("Shift+F5"), $"the window shows {notices.Join(", ")}");
            if (failed)
                return;
            reloads = Lider.Reloads;
            Replace("Hp * 2", "2", "3");
            stage = 2;
            waited = 0;
            return;
        }
        if (Lider.Reloads == reloads)
            return;
        Check(w.InitChanged.Count == 0, "the note stayed after the next reload");
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    // Retype from as to in line, and save
    void Replace(string line, string from, string to)
    {
        var d = doc ?? throw new Exception("no doc");
        var at = IndexOf(d.Lines(), line);
        var col = Utf8.IndexOf(d.Text(at), from);
        EditorHost.Focus(d.Id);
        d.MoveTo(at, col);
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
