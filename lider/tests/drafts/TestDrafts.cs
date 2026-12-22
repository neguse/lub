// Drafts of unsaved text.
//   - A draft comes back to the window still unsaved, and does not change the file or the game's version. A draft whose original file is missing is discarded
//   - Written on typing and deleted on saving. Kept while unsaved even if the window is closed, and deleted when the file is deleted
//   - A draft that cannot be written is told, and tried again until it can. One that cannot be read is left alone
//   - Ctrl+P candidates get an unsaved mark
using Lub;
using LiderCore;

class TestDrafts : IGame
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

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var w = lider.Work();
        var path = Options.TestFile;
        var dir = $"{w.Root}/.drafts";
        var draft = $"{dir}/Target.cs";
        Test.Check(w.Drafts == null, "drafts without --drafts");
        var drafts = new Drafts { Dir = dir };
        w.Drafts = drafts;
        drafts.Restore(w);

        var doc = w.Open(path);
        Test.Check(w.WindowOf(doc) != null, "no window for the restored file");
        Test.Check(doc.Text(2) == "    public static int One() { return 2; }", $"restored: {doc.Text(2)}");
        Test.Check(doc.Dirty(), "the restored file is not dirty");
        Test.Check(doc.LiveLines[2] == "    public static int One() { return 1; }", $"the live version: {doc.LiveLines[2]}");
        Test.Check(!Test.Exists($"{dir}/Gone.cs"), "kept the draft of a missing file");
        Test.Check(Test.Exists(draft), "lost the draft on restore");

        // The Ctrl+P mark
        var search = new Search { };
        search.Open(w, "Target.cs");
        Test.Check(Marked(search, "Target.cs"), "no mark on the dirty file");
        search.Open(w, "Other.cs");
        Test.Check(!Marked(search, "Other.cs"), "a mark on the clean file");
        search.Cancel(w);

        // Typing writes it on the next Tick
        var before = Io.Stat(draft).Size;
        Ed.Put(doc, "// typing\n");
        w.Tick(Drafts.WriteSeconds);
        Test.Check(Io.Stat(draft).Size > before, "the draft did not grow");

        // Kept while unsaved even after the window is closed
        w.Close(w.WindowOf(doc) ?? throw new Exception("no window of"));
        w.Tick(Drafts.WriteSeconds);
        Test.Check(Test.Exists(draft), "closing the window dropped the draft");
        w.FocusOn(path);

        // Saving deletes it. The file gets the draft's text
        Ed.SaveFile(doc);
        w.Tick(Drafts.WriteSeconds);
        Test.Check(!Test.Exists(draft), "saving kept the draft");
        Test.Check(!doc.Dirty(), "dirty after saving");

        // A file with a deep path is also restored to the same path. A draft with the same text is discarded
        _ = Io.SaveText($"{dir}/Other.cs", "static class Other\n{\n}");
        drafts.Restore(w);
        Test.Check(!Test.Exists($"{dir}/Other.cs"), "kept a draft equal to the file");
        Test.Check(Drafts.NameOf("a/b%c.cs") == "a%2Fb%25c.cs", $"name: {Drafts.NameOf("a/b%c.cs")}");
        Test.Check(Drafts.PathOf("a%2Fb%25c.cs") == "a/b%c.cs", $"path: {Drafts.PathOf("a%2Fb%25c.cs")}");

        // Deleting the file also deletes the draft
        var other = w.PathOf("Other.cs");
        w.FocusOn(other);
        Ed.Put(lider.FocusFile(), "// typing\n");
        w.Tick(Drafts.WriteSeconds);
        Test.Check(Test.Exists($"{dir}/Other.cs"), "no draft of the other file");
        drafts.Forget(w, other);
        Test.Check(!Test.Exists($"{dir}/Other.cs"), "forgetting kept the draft");

        // Nothing can be written below a file
        drafts.Dir = path;
        Ed.Put(lider.FocusFile(), "// more\n");
        w.Tick(Drafts.WriteSeconds);
        Test.Check(lider.NoticesOf(lider.FocusWindow()).Any(line => line.Contains("Other.cs に書けません: ")), "did not tell that the draft could not be written");
        drafts.Dir = dir;
        w.Tick(Drafts.WriteSeconds);
        Test.Check(Test.Exists($"{dir}/Other.cs") && lider.NoticesOf(lider.FocusWindow()).Count == 0, "did not write the draft when it could");

        // A picture is no text
        List<byte> pixel = [255, 0, 0, 255];
        Test.Check(Png.Save(draft, pixel, 1, 1, 4) == null, "cannot write a picture as a draft");
        drafts.Restore(w);
        Test.Check(Test.Exists(draft), "removed a draft that it could not read");
        Test.Pass();
    }

    static bool Marked(Search search, string text)
    {
        foreach (var item in search.Results)
            if (item.Text == text)
                return item.Dirty;
        return false;
    }
}
