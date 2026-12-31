// What a reload did to values appears at the bottom edge of the window that shows their declaration.
//   - The changed initial value of a field, which the objects do not take: "Shift+F5 で作り直すと入る"
//   - The values that the game could not keep, in the words of lub (AppStatus.ReloadNotes). While no window shows the declaration, the focused one tells them, with the file
//   - Why the game started over with what was saved. Not when the user (Shift+F5) or the game itself made it start over
// They disappear when the next reload is applied.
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
        // A long one takes several rows
        Test.Check(Cells.Wrap("Game.score: it has another type", 14).Join("|") == "Game.score: |it has |another type", $"wrapped as {Cells.Wrap("Game.score: it has another type", 14).Join("|")}");
        Test.Check(Cells.Wrap("初期値は入りません", 8).Join("|") == "初期値は|入りませ|ん", $"wrapped as {Cells.Wrap("初期値は入りません", 8).Join("|")}");
        // A word is not cut where there are full-width letters to break at, and what closes a sentence stays behind it
        Test.Check(Cells.Wrap("3 つの float の組。位置に使う。", 12).Join("|") == "3 つの |float の組。|位置に使う。", $"wrapped as {Cells.Wrap("3 つの float の組。位置に使う。", 12).Join("|")}");
        Test.Check(Cells.Wrap("組。位置に使う。", 14).Join("|") == "組。位置に使|う。", $"wrapped as {Cells.Wrap("組。位置に使う。", 14).Join("|")}");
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
            var notices = lider.NoticesOf(lider.FocusWindow());
            Test.Check(w.InitChanged.Count == 1 && w.InitChanged[0] == "ReloadNotesTarget.Hp", $"got the notes {w.InitChanged.Join(", ")}");
            Test.Check(notices.Count == 1 && notices[0].StartsWith("4: ReloadNotesTarget.Hp ") && notices[0].Contains("Shift+F5"), $"the window shows {notices.Join(", ")}");
            if (Test.Failed)
                return;
            Save("Hp * 2", "2", "3");
            return;
        }
        if (lider.Reloads() == reloads)
            return;
        var shown = lider.NoticesOf(lider.FocusWindow());
        if (stage == 2)
        {
            Test.Check(w.InitChanged.Count == 0 && shown.Count == 0, $"the note stayed after the next reload: {shown.Join(", ")}");
            Save("Best = 7", "7", "9");
        }
        else if (stage == 3)
        {
            Test.Check(shown.Count == 1 && shown[0].StartsWith("5: ReloadNotesTarget.Best: ") && shown[0].Contains("initial value"), $"a static with another initial value: the window shows {shown.Join(", ")}");
            Save("public int Size", "int", "long");
        }
        else if (stage == 4)
        {
            Test.Check(shown.Count == 1 && shown[0].StartsWith("6: ") && shown[0].Contains("ReloadNotesTarget.Size has another type"), $"a field with another type: the window shows {shown.Join(", ")}");
            w.FocusOn(Options.TestFile.Replace("Target.cs", "Game.cs"));
            var elsewhere = lider.NoticesOf(lider.FocusWindow());
            Test.Check(elsewhere.Count == 1 && elsewhere[0].Contains("Target.cs:6: "), $"a field of a file that no window shows: the window shows {elsewhere.Join(", ")}");
            w.FocusOn(Options.TestFile);
            Ed.Retype(doc ?? throw new Exception("no doc"), "Mood Mood", "Angry", "Calm");
            Save("enum Mood", "Angry", "Cross");
        }
        else if (stage == 5)
        {
            // The type is what has lost it, not the field of the same name
            Test.Check(shown.Any(line => line.StartsWith("16: ") && line.Contains("Mood.Angry is gone")), $"an enum without the value: the window shows {shown.Join(", ")}");
            // The Hat that is there has no value for the required field
            Ed.Retype(doc ?? throw new Exception("no doc"), "Hat Hat", "{ }", "{ Height = 2 }");
            Save("class Hat", "= 1;", "= 1; public required int Height;");
        }
        else if (stage == 6)
        {
            Test.Check(lider.Restarts() == 1, $"the game started over {lider.Restarts()} times");
            Test.Check(shown.Count == 1 && shown[0].Contains("最初からやり直しました: ") && shown[0].Contains("Hat.Height is new"), $"a game that started over: the window shows {shown.Join(", ")}");
            reloads = lider.Reloads();
            lider.Press(Key.F5, KeyMods.Shift);
            stage++;
            waited = 0;
        }
        else if (stage == 7)
        {
            Test.Check(lider.Restarts() == 2 && shown.Count == 0, $"started over {lider.Restarts()} times, by Shift+F5: the window shows {shown.Join(", ")}");
            Save("bool IsOver", "false", "true");
        }
        else if (stage == 8 && lider.Restarts() > 2)
        {
            Test.Check(shown.Count == 0, $"started over by itself: the window shows {shown.Join(", ")}");
            Test.Pass();
        }
    }

    // Changes the file, and goes on when the game took it in
    void Save(string line, string from, string to)
    {
        reloads = lider.Reloads();
        Replace(line, from, to);
        stage++;
        waited = 0;
    }

    // Types to in the place of from in line, and saves
    void Replace(string line, string from, string to)
    {
        var d = doc ?? throw new Exception("no doc");
        Ed.Retype(d, line, from, to);
        Ed.SaveFile(d);
    }
}
