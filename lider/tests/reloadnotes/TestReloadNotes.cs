// When the initial value of a field is changed and saved, the game's reload notice (Lider.GameReloadNotes) arrives, and "Shift+F5 で作り直すと入る" appears at the bottom edge of the window that declares that field.
// It disappears when the next reload is applied.
// The window rewrites and saves game/Target.cs (part of the game build lider opens), so this goes through lub's watch and tcs.
// The rewrite happens after the game starts running.
using Lub;
using LiderCore;
using LiderEditor;

class TestReloadNotes : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    int reloads = 0;
    float waited = 0;
    Document? doc = null;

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
        if (Test.Failed || frames < 3)
            return;
        var w = lider.Work();
        waited += dt;
        // Wait for the game build
        if (lider.GameFrames() == 0)
        {
            Test.Check(waited < 60, "the game did not start in 60 seconds");
            return;
        }
        Test.Check(waited < 60, $"stage {stage} did not finish in 60 seconds ({w.InitChanged.Count} notes, {lider.Reloads()} reloads)");
        if (stage == 0)
        {
            w.FocusOn(Options.TestFile);
            doc = lider.FocusFile();
            lider.Search().Refresh(w);
            Replace("Hp = 40", "40", "100");
            stage = 1;
            waited = 0;
            return;
        }
        if (stage == 1)
        {
            if (w.InitChanged.Count == 0)
                return;
            var notices = lider.InitNotices(lider.FocusWindow());
            Test.Check(w.InitChanged.Count == 1 && w.InitChanged[0] == "ReloadNotesTarget.Hp", $"got the notes {w.InitChanged.Join(", ")}");
            Test.Check(notices.Count == 1 && notices[0].StartsWith("4: ReloadNotesTarget.Hp ") && notices[0].Contains("Shift+F5"), $"the window shows {notices.Join(", ")}");
            if (Test.Failed)
                return;
            reloads = lider.Reloads();
            Replace("Hp * 2", "2", "3");
            stage = 2;
            waited = 0;
            return;
        }
        if (lider.Reloads() == reloads)
            return;
        Test.Check(w.InitChanged.Count == 0, "the note stayed after the next reload");
        Test.Pass();
    }

    // Types to in the place of from in line, and saves
    void Replace(string line, string from, string to)
    {
        var d = doc ?? throw new Exception("no doc");
        Ed.Retype(d, line, from, to);
        Ed.SaveFile(d);
    }
}
