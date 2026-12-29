// Another program rewrites the file of a window (an editor, an agent, or a file that is dropped on the page of the site).
//   - A window without edits takes the text over. Only the changed lines are copied, and the file does not become unsaved. The cursor stays on the same character. The difference from the game's version is handled the same as on save
//   - A window with edits keeps its text. The version that the game runs is still the one on the disk
//   - A reload that changes nothing to tell does not redraw the windows
//   - Ctrl+S in it asks before it writes over the file. After no, undoing the edits takes the text of the file over
using Lub;
using LiderCore;
using LiderEditor;

class TestFollow : IGame
{
    LiderTest lider = new LiderTest { };
    const string Rewritten = "static class Target\n{\n    static int One(int a, int b)\n    {\n        var c = a + b;\n        return c * 2;\n    }\n}\n";
    const string Emptied = "static class Target\n{\n}\n";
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
        w.FocusOn(path);
        var doc = lider.FocusFile();
        Follow(w);

        // Put the cursor on the character b, in front of what changes
        Test.Check(Ed.GoTo(doc, "b)"), "no 'b)'");
        var saved = doc.Saved;
        _ = Io.SaveText(path, Rewritten);
        Follow(w);
        _ = doc.Sync();
        Test.Check(doc.Text(2) == "    static int One(int a, int b)", $"line 3: {doc.Text(2)}");
        Test.Check(doc.Text(4) == "        var c = a + b;" && doc.Text(5) == "        return c * 2;", $"line 5: {doc.Text(4)} / {doc.Text(5)}");
        Test.Check(!Ed.Dirty(doc.View), "the rewritten file is dirty");
        Test.Check(doc.Saved > saved, "not treated as a save");
        Test.Check(doc.Text(2).ByteAt(doc.Col()) == 'b', $"the cursor moved to column {doc.Col()}");

        w.Reloaded(false, [], path => null);
        Test.Check(!doc.Differs(), $"the game runs '{doc.LiveLines.Join("|")}'");
        var told = w.ErrorsVersion;
        w.Reloaded(false, [], path => null);
        Test.Check(w.ErrorsVersion == told, "a reload with nothing to tell redraws the windows");
        w.Reloaded(false, [new ReloadNote("Target", 0, "Target", "a note")], path => null);
        w.Reloaded(false, [], path => null);
        Test.Check(w.ErrorsVersion == told + 2, $"a note that came and went counts as {w.ErrorsVersion - told} changes, want 2");

        // Not copied into a window that is being edited
        doc.MoveTo(0, 0);
        Ed.Put(doc, "// typing\n");
        var typed = doc.Lines().Join("\n");
        _ = Io.SaveText(path, Emptied);
        Follow(w);
        Test.Check(doc.Lines().Join("\n") == typed, "overwrote a dirty window");
        w.Reloaded(false, [], path => null);
        Test.Check(doc.LiveLines.Join("\n") == "static class Target\n{\n}", $"the game runs '{doc.LiveLines.Join("|")}'");
        Test.Check(doc.LineChanged(0) && !doc.LineChanged(1) && doc.LineChanged(3), "the typed line and those that are gone from the file are not the changed ones");

        lider.Press(Key.S, KeyMods.Ctrl);
        Test.Check(Ed.Modal(), "Ctrl+S did not ask");
        lider.Press(Key.N);
        Test.Check(!Ed.Modal() && Ed.Read(path) == Emptied && doc.Lines().Join("\n") == typed, $"after no the file has '{Ed.Read(path)}'");
        lider.Press(Key.Z, KeyMods.Ctrl);
        Follow(w);
        w.Sync();
        Test.Check(doc.Lines().Join("\n") == "static class Target\n{\n}" && !doc.Dirty(), $"undoing the edits brought '{doc.Lines().Join("|")}'");
        Test.Check(!doc.Differs(), "the text of the file differs from what the game runs");
        Test.Pass();
    }

    // The frames in which a window takes a file over
    static void Follow(Workspace w)
    {
        w.Tick(0);
        w.Tick(0);
    }
}
