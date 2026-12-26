// Copies a file rewritten outside (one that was dropped on the page of the site) into a window that has no edits.
//   - Only the changed lines are copied, and the file does not become unsaved. The cursor stays on the same character. The difference from the game's version is handled the same as on save
//   - Not copied into a window that is being edited
//   - Not copied without --follow-disk
using Lub;
using LiderCore;
using LiderEditor;

class TestFollow : IGame
{
    LiderTest lider = new LiderTest { };
    const string Rewritten = "static class Target\n{\n    static int One(int a, int b)\n    {\n        var c = a + b;\n        return c * 2;\n    }\n}\n";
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

        // Put the cursor on the character b, in front of what changes
        Test.Check(Ed.GoTo(doc, "b)"), "no 'b)'");
        var saved = doc.Saved;
        _ = Io.SaveText(path, Rewritten);
        w.Tick(0);
        _ = doc.Sync();
        Test.Check(doc.Text(2) == "    static int One(int a, int b)", $"line 3: {doc.Text(2)}");
        Test.Check(doc.Text(4) == "        var c = a + b;" && doc.Text(5) == "        return c * 2;", $"line 5: {doc.Text(4)} / {doc.Text(5)}");
        Test.Check(!Ed.Dirty(doc.View), "the rewritten file is dirty");
        Test.Check(doc.Saved > saved, "not treated as a save");
        Test.Check(doc.Text(2).ByteAt(doc.Col()) == 'b', $"the cursor moved to column {doc.Col()}");

        // Not copied into a window that is being edited
        Ed.Put(doc, "// typing\n");
        var typed = doc.Lines().Count;
        _ = Io.SaveText(path, "static class Target\n{\n}\n");
        w.Tick(0);
        Test.Check(doc.Lines().Count == typed, "overwrote a dirty window");
        Test.Pass();
    }
}
