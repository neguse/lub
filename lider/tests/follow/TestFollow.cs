// Copies a file rewritten outside (the version formatted after saving on the web) into a window that has no edits.
//   - Only the changed lines are copied, and the file does not become unsaved. The cursor stays on the same character. The difference from the game's version is handled the same as on save
//   - Not copied into a window that is being edited
//   - Not copied without --follow-disk
using Lub;
using LiderCore;
using LiderEditor;

class TestFollow : IGame
{
    LiderTest lider = new LiderTest { };
    const string Formatted = "public static class Target\n{\n    static int One(int a, int b)\n    {\n        return a + b;\n    }\n}\n";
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

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var w = lider.Work();
        var path = Options.TestFile;
        Test.Check(!w.FollowDisk, "following without --follow-disk");
        w.FocusOn(path);
        var doc = lider.FocusFile();
        w.FollowDisk = true;
        w.Tick(0);

        // Put the cursor on the character b of a line where only whitespace changes
        Test.Check(doc.Find("b)"), "no 'b)'");
        var saved = doc.Saved;
        _ = Io.SaveText(path, Formatted);
        w.Tick(0);
        doc.Sync();
        Test.Check(doc.Text(2) == "    static int One(int a, int b)", $"line 3: {doc.Text(2)}");
        Test.Check(doc.Text(4) == "        return a + b;", $"line 5: {doc.Text(4)}");
        Test.Check(!Ed.Dirty(doc.Id), "the formatted file is dirty");
        Test.Check(doc.Saved > saved, "not treated as a save");
        Test.Check(doc.Text(2).ByteAt(doc.Col()) == 'b', $"the cursor moved to column {doc.Col()}");

        // Not copied into a window that is being edited
        doc.Type("// typing\n");
        var typed = doc.Lines().Count;
        _ = Io.SaveText(path, "public static class Target\n{\n}\n");
        w.Tick(0);
        Test.Check(doc.Lines().Count == typed, "overwrote a dirty window");
        Test.Pass();
    }
}
