// If the saved version has a compile error, the diagnostics of the game build (Workspace.TakeErrors) attach the error to the panel's file and line, and it disappears when the reload of the fixed version is applied.
// The panel rewrites and saves game/Target.cs (part of the build of the game lider opens), so it goes through lub's watch and tcs.
// The rewrite happens after the game starts running.
using Lub;
using LiderCore;
using LiderEditor;

class TestBuildError : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    int stage = 0;
    float waited = 0;
    Document? doc = null;
    int line = 0;
    int reloads = 0;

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
        Test.Check(waited < 60, $"stage {stage} did not finish in 60 seconds ({w.Errors.Count} errors, {lider.Reloads()} reloads)");
        if (stage == 0)
        {
            w.FocusOn(Options.TestFile);
            doc = lider.FocusFile();
            line = Test.LineWith(lider.FocusFile().Lines(), "return 1;");
            reloads = lider.Reloads();
            Replace("1", "missing");
            stage = 1;
            waited = 0;
            return;
        }
        if (stage == 1)
        {
            if (w.Errors.Count == 0)
                return;
            var mine = w.ErrorsIn(lider.FocusFile().Path());
            Test.Check(w.Failures == 1 && mine.Count == 1, $"got {w.Errors.Count} errors, {mine.Count} in {lider.FocusFile().Path()} ({(w.Errors.Count > 0 ? w.Errors[0].Path : "")})");
            if (Test.Failed)
                return;
            Test.Check(lider.Reloads() == reloads, "the version with the error was reloaded");
            Test.Check(mine[0].Line == line + 1 && mine[0].Text.Contains("missing"), $"the error is on line {mine[0].Line}: {mine[0].Text}");
            Replace("missing", "2");
            stage = 2;
            waited = 0;
            return;
        }
        if (w.Errors.Count > 0 || lider.Reloads() == reloads)
            return;
        Test.Check(w.Failures == 1, "the fixed save failed again");
        var value = lider.NumberOf(LiderTest.Game, "Value");
        Test.Check(value == 2, $"the game reads {value} from the fixed version, want 2");
        Test.Pass();
    }

    // Types to in the place of from in Value and saves
    void Replace(string from, string to)
    {
        var d = doc ?? throw new Exception("no doc");
        Ed.Retype(d, "return", from, to);
        Ed.SaveFile(d);
    }
}
