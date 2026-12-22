// Turns docs opened by editor commands (Ctrl+N, Ctrl+O) into tabs of lider's window. Keys are fed through Workspace.Key.
//   - Ctrl+N adds and shows a tab for a doc without a name, and typed characters go into that doc. Saving under a name with Ctrl+S sets the path of the tab's Document to that file
//   - Typing a path after Ctrl+O and pressing Return adds a tab for that file. For a file that already has a tab, it shows that tab without adding one
using Lub;
using LiderCore;
using LiderEditor;

class TestOpen : IGame
{
    Lider lider = new Lider { };
    const int Return = 40;
    const int Period = 55;
    const int N = 17;
    const int O = 18;
    const int P = 19;
    const int S = 22;
    bool ran = false;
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
        App.Config(new ConfigOptions { Width = 320, Height = 180 });
    }

    void TestFrame(float dt)
    {
        if (ran)
            return;
        ran = true;
        var path = Options.TestFile;
        var w = Lider.Work;
        Check(path != "" && w != null, "--test-file or the workspace is missing");
        if (failed)
            return;
        var wNow = w ?? throw new Exception("no w");
        // TODO(tcs): take the value out with is { } or is not { }
        wNow.FocusOn(path!);
        var focusNow = wNow.Focus() ?? throw new Exception("no focus");
        var target = focusNow;
        var targetText = target.Text(0);

        Chord(wNow, Keys.ModCtrl, N);
        Check(wNow.Windows().Count == 1 && (wNow.FocusWindow ?? throw new Exception("no focus window")).Code().Tabs.Count == 2 && focusNow != target && focusNow.Path == "", "Ctrl+N did not add a tab for a new doc");
        if (failed)
            return;
        var untitled = focusNow;
        Type(wNow, "z");
        Check(untitled.Text(0) == "z" && target.Text(0) == targetText, $"typed after Ctrl+N: '{untitled.Text(0)}' in the new doc, '{target.Text(0)}' in Target.cs");
        Chord(wNow, Keys.ModCtrl, S);
        Check(EditorHost.Modal(), "Ctrl+S on the new doc did not ask for a name");
        Type(wNow, "made");
        Press(wNow, Period);
        Type(wNow, "cs");
        Press(wNow, Return);
        wNow.Sync();
        Check(untitled.Path.EndsWith("made.cs") && wNow.Resolve(untitled.Path) == untitled.Path && wNow.Docs.ContainsKey(untitled.Path) && wNow.Docs[untitled.Path] == untitled,
            $"after saving the new doc as made.cs, its path is '{untitled.Path}'");

        // TODO(tcs): take the value out with is { } or is not { }
        wNow.FocusOn(path!);
        OpenFile(wNow);
        Check(!EditorHost.Modal(), "Return did not close the open bar");
        var focusWindow = wNow.FocusWindow ?? throw new Exception("no focus window");
        Check((wNow.FocusWindow ?? throw new Exception("no focus window")).Code().Tabs.Count == 3 && focusNow.Path.EndsWith("other.cs") && focusNow.Text(1) == "public static class Other",
            $"Ctrl+O other.cs opened '{(focusNow is { } focus ? focus.Path : "")}' with {focusWindow.Code().Tabs.Count} tabs");
        if (failed)
            return;
        var other = focusNow;
        Check(wNow.Resolve(other.Path) == other.Path, $"the tab's path '{other.Path}' is not the workspace's path for the file");

        // TODO(tcs): take the value out with is { } or is not { }
        wNow.FocusOn(path!);
        OpenFile(wNow);
        // TODO(tcs): w.FocusOn() may have put another w.FocusWindow in place
        Check(focusWindow.Code().Tabs.Count == 3 && focusNow == other, $"opening other.cs again added a tab or did not show it ({focusWindow.Code().Tabs.Count} tabs)");

        if (failed)
            return;
        Console.WriteLine("PASS");
        App.Quit(0);
    }

    // Open other.cs with Ctrl+O
    void OpenFile(Workspace w)
    {
        Chord(w, Keys.ModCtrl, O);
        Check(EditorHost.Modal(), "Ctrl+O did not open the open bar");
        Type(w, "other");
        Press(w, Period);
        Type(w, "cs");
        Press(w, Return);
    }

    // Type lowercase letters by pressing keys
    static void Type(Workspace w, string s)
    {
        foreach (var c in Utf8.ByteList(s))
            Press(w, 4 + (c - 'a'));
    }

    static void Press(Workspace w, int key)
    {
        _ = w.Key(key, true);
        _ = w.Key(key, false);
    }

    static void Chord(Workspace w, int modifier, int key)
    {
        w.SetMods(modifier);
        Press(w, key);
        w.SetMods(0);
    }

    void Check(bool cond, string message)
    {
        if (cond || failed)
            return;
        failed = true;
        Console.WriteLine($"FAIL {message}");
        App.Quit(1);
    }
}
