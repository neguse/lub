// Creates a file with Ctrl+P and deletes it with Alt+Delete.
//   - Typing a new type name shows a "create" entry at the end of the candidates, and confirming creates and opens a file containing only the type declaration
//   - No "create" entry for a name whose file already exists, or for characters that cannot form a type name
//   - Even while asking, the band background does not cover the whole panel (the text stays visible)
//   - Alt+Delete asks before deleting, and nothing happens if the answer is not to delete. Deleting closes the panel and removes the file from the list
using Lub;
using LiderCore;
using LiderEditor;

class TestCreate : IGame
{
    Lider lider = new Lider { };
    bool ran = false;
    int waited = 0;
    Document? asked = null;
    bool failed = false;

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
        App.Config(new ConfigOptions { Width = 640, Height = 360 });
    }

    void TestFrame(float dt)
    {
        var w = Lider.Work ?? throw new Exception("no work");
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
        var search = Lider.Search;
        w.FocusOn(Options.TestFile);

        Check(!Offers(w, "Target"), "offered a file that exists");
        Check(!Offers(w, "a b"), "offered a name with a space");
        Check(!Offers(w, "1st"), "offered a name that starts with a digit");
        Check(Offers(w, "Fresh.cs"), "did not offer Fresh.cs");
        search.Cancel(w);

        search.Open(w);
        search.Type(w, "Fresh");
        search.Selected = search.Results.Count - 1;
        search.Commit(w);
        var fresh = w.PathOf("Fresh.cs");
        Check(!search.Shown, "the search stayed open");
        Check(w.Files.Contains(fresh), "the file is not listed");
        Check(w.Focus() is { } focus && focus.Path == fresh, "the new file is not focused");
        var f = w.Focus() ?? throw new Exception("no focus");
        Check(f.Text(0) == "public class Fresh", $"the new file has {f.Text(0)}");

        asked = f;
        EditorHost.Focus(f.Id);
        _ = Lider.Run("file:delete");
        Check(EditorHost.Modal(), "Alt+Delete did not ask");
    }

    void Finish(Workspace w, Document doc)
    {
        var search = Lider.Search;
        var fresh = w.PathOf("Fresh.cs");
        asked = null;
        var n = EditorHost.Draw(doc.Id, PanelView.BasePxW, PanelView.BasePxH);
        var tallest = 0f;
        for (var i = 0; i < n; i++)
            if (EditorHost.CmdLine(i) < 0 && EditorHost.CmdKind(i) == 1)
                tallest = Math.Max(tallest, EditorHost.CmdH(i));
        Check(tallest > 0 && tallest < PanelView.BasePxH / 2, $"the question covers the window: {tallest}");
        Press(w, 17); // n
        w.Tick(0);
        Check(!EditorHost.Modal(), "the question stayed");
        Check(w.Files.Contains(fresh) && w.FocusWindow != null && w.Focus() == doc, "answering no deleted the file");

        _ = Lider.Run("file:delete");
        Press(w, 28); // y
        w.Tick(0);
        Check(!EditorHost.Modal(), "the question stayed after yes");
        Check(!w.Files.Contains(fresh), "the deleted file is listed");
        Check(w.WindowOf(doc) == null && !w.Docs.ContainsKey(fresh), "the window of the deleted file stayed");
        search.Open(w);
        search.Type(w, "Fresh");
        Check(Offers(w, "Fresh"), "the deleted file is not offered again");
        search.Cancel(w);
        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    static bool Offers(Workspace w, string query)
    {
        var search = Lider.Search;
        search.Cancel(w);
        search.Open(w);
        search.Type(w, query);
        foreach (var r in search.Results)
            if (r.Create)
                return true;
        return false;
    }

    static void Press(Workspace w, int key)
    {
        _ = w.Key(key, true);
        _ = w.Key(key, false);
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
