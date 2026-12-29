// Creates a file with Ctrl+P and deletes it with Alt+Delete.
//   - Typing a new type name shows a "create" entry at the end of the candidates, and confirming creates and opens a file containing only the type declaration
//   - No "create" entry for a name whose file already exists, or for characters that cannot form a type name
//   - A file that another program made since the last scan of the directory is opened as it is
//   - A file that cannot be created opens no window, and the focused one says why
//   - Even while asking, the band background does not cover the whole panel (the text stays visible)
//   - Alt+Delete asks before deleting, and nothing happens if the answer is not to delete. Deleting closes the panel and removes the file from the list
using Lub;
using LiderCore;
using LiderEditor;

class TestCreate : IGame
{
    LiderTest lider = new LiderTest { };
    bool ran = false;
    int waited = 0;
    Document? asked = null;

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
        var w = lider.Work();
        if (asked is { } a)
        {
            waited++;
            if (waited < 3)
                return;
            Finish(w, a);
            return;
        }
        if (ran)
            return;
        ran = true;
        var search = lider.Search();
        w.FocusOn(Options.TestFile);

        Test.Check(!Offers(w, "Target"), "offered a file that exists");
        Test.Check(!Offers(w, "a b"), "offered a name with a space");
        Test.Check(!Offers(w, "1st"), "offered a name that starts with a digit");
        Test.Check(Offers(w, "Fresh.cs"), "did not offer Fresh.cs");
        search.Cancel(w);

        // A directory has the name of the file
        var fresh = w.PathOf("Fresh.cs");
        _ = Ed.Write($"{fresh}/inside", "");
        Create(w);
        Test.Check(w.Focus() is { } still && still.Path() == Options.TestFile, "focused a file that could not be created");
        Test.Check(lider.NoticesOf(lider.FocusWindow()).Any(line => line.StartsWith($"{fresh} に書けません: ")), "did not tell why the file could not be created");
        Test.Check(Io.Remove($"{fresh}/inside") == null && Io.Remove(fresh) == null, $"cannot remove {fresh}");

        Create(w);
        Test.Check(lider.NoticesOf(lider.FocusWindow()).Count == 0, "still tells why the file could not be created");
        Test.Check(!search.Shown, "the search stayed open");
        Test.Check(w.Files.Contains(fresh), "the file is not listed");
        Test.Check(w.Focus() is { } focus && focus.Path() == fresh, "the new file is not focused");
        Test.Check(lider.FocusFile().Text(0) == "class Fresh", $"the new file has {lider.FocusFile().Text(0)}");

        var made = w.PathOf("Made.cs");
        search.Open(w);
        search.Type(w, "Made");
        _ = Ed.Write(made, "class Made { int kept; }\n");
        search.Selected = search.Results.Count - 1;
        search.Commit(w);
        Test.Check(Ed.Read(made) == "class Made { int kept; }\n" && lider.FocusFile().Text(0) == "class Made { int kept; }", $"wrote over a file that was there: '{Ed.Read(made)}'");
        w.FocusOn(fresh);

        asked = lider.FocusFile();
        Ed.Focus(lider.FocusFile().View);
        lider.Run("file:delete");
        Test.Check(Ed.Modal(), "Alt+Delete did not ask");
    }

    void Finish(Workspace w, Document doc)
    {
        var search = lider.Search();
        var fresh = w.PathOf("Fresh.cs");
        asked = null;
        var n = Ed.Draw(doc.View, PanelView.BasePxW, PanelView.BasePxH);
        var tallest = 0f;
        for (var i = 0; i < n; i++)
            if (Ed.CmdLine(i) < 0 && Ed.CmdKind(i) == DrawKind.Rect)
                tallest = Math.Max(tallest, Ed.CmdH(i));
        Test.Check(tallest > 0 && tallest < PanelView.BasePxH / 2, $"the question covers the window: {tallest}");
        lider.PressInCode(Key.N);
        w.Tick(0);
        Test.Check(!Ed.Modal(), "the question stayed");
        Test.Check(w.Files.Contains(fresh) && w.FocusWindow != null && w.Focus() == doc, "answering no deleted the file");

        lider.Run("file:delete");
        lider.PressInCode(Key.Y);
        w.Tick(0);
        Test.Check(!Ed.Modal(), "the question stayed after yes");
        Test.Check(!w.Files.Contains(fresh), "the deleted file is listed");
        Test.Check(w.WindowOf(doc) == null && w.DocAt(fresh) == null, "the window of the deleted file stayed");
        search.Open(w);
        search.Type(w, "Fresh");
        Test.Check(Offers(w, "Fresh"), "the deleted file is not offered again");
        search.Cancel(w);
        Test.Pass();
    }

    // Creates Fresh.cs by the last of the candidates
    void Create(Workspace w)
    {
        var search = lider.Search();
        search.Open(w);
        search.Type(w, "Fresh");
        search.Selected = search.Results.Count - 1;
        search.Commit(w);
    }

    bool Offers(Workspace w, string query)
    {
        var search = lider.Search();
        search.Cancel(w);
        search.Open(w);
        search.Type(w, query);
        foreach (var r in search.Results)
            if (r.Create)
                return true;
        return false;
    }
}
