// A saved .cs of the game is formatted before it is written, so the game takes in one build for one save, and then runs what the window shows.
using Lub;
using LiderCore;
using LiderEditor;

class TestFormat : IGame
{
    LiderTest lider = new LiderTest { };
    const string Formatted = "// The file TestFormat edits in a window (goes into the game build).\nstatic class Target\n{\n    public static int Number()\n    {\n        return 1 + 2;\n    }\n}\n";
    // Longer than lub needs to see a file that is written again, and to build it
    const float Quiet = 3;
    int reloads = 0;
    bool isSaved = false;
    float waited = 0;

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

    void TestFrame(float dt)
    {
        waited += dt;
        Test.Check(waited < 60, $"waited for 60 seconds: {lider.GameFrames()} frames of the game, {lider.Reloads()} reloads");
        if (Test.Failed || lider.GameFrames() == 0)
            return;
        var w = lider.Work();
        if (!isSaved)
        {
            w.FocusOn(Options.TestFile);
            reloads = lider.Reloads();
            Ed.Retype(lider.FocusFile(), "return 1;", "1;", "1+2 ;");
            Ed.SaveFile(lider.FocusFile());
            Test.Check(Ed.Read(Options.TestFile) == Formatted, $"wrote '{Ed.Read(Options.TestFile)}'");
            isSaved = true;
            waited = 0;
            return;
        }
        if (waited < Quiet || lider.Reloads() == reloads)
            return;
        Test.Check(lider.Reloads() == reloads + 1, $"{lider.Reloads() - reloads} builds for one save");
        var doc = lider.FocusFile();
        Test.Check(!Ed.Dirty(doc.View) && doc.LiveLines.Join("\n") == doc.Lines().Join("\n"), $"the game runs '{doc.LiveLines.Join("\n")}'");
        Test.Pass();
    }
}
