// Turns docs opened by editor commands (Ctrl+N, Ctrl+O) into tabs of lider's window. Keys are fed through Workspace.Key.
//   - Ctrl+N adds and shows a tab for a doc without a name, and typed characters go into that doc. Saving under a name with Ctrl+S sets the path of the tab's Document to that file
//   - Typing a path after Ctrl+O and pressing Return adds a tab for that file. For a file that already has a tab, it shows that tab without adding one
using Lub;
using LiderCore;
using LiderEditor;

class TestOpen : IGame
{
    LiderTest lider = new LiderTest { };
    const Key Return = Key.Enter;
    const Key Period = Key.Period;
    bool ran = false;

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
        if (ran)
            return;
        ran = true;
        var path = Options.TestFile;
        var w = lider.Work();
        w.FocusOn(path);
        var target = lider.FocusFile();
        var targetText = target.Text(0);

        lider.PressInCode(Key.N, KeyMods.Ctrl);
        Test.Check(w.Windows().Count == 1 && lider.FocusWindow().Code().Tabs.Count == 2 && lider.FocusFile() != target && lider.FocusFile().Path == "", "Ctrl+N did not add a tab for a new doc");
        if (Test.Failed)
            return;
        var untitled = lider.FocusFile();
        lider.TypeInCode("z");
        Test.Check(untitled.Text(0) == "z" && target.Text(0) == targetText, $"typed after Ctrl+N: '{untitled.Text(0)}' in the new doc, '{target.Text(0)}' in Target.cs");
        lider.PressInCode(Key.S, KeyMods.Ctrl);
        Test.Check(Ed.Modal(), "Ctrl+S on the new doc did not ask for a name");
        lider.TypeInCode("made");
        lider.PressInCode(Period);
        lider.TypeInCode("cs");
        lider.PressInCode(Return);
        w.Sync();
        Test.Check(untitled.Path.EndsWith("made.cs") && w.Resolve(untitled.Path) == untitled.Path && w.Docs.ContainsKey(untitled.Path) && w.Docs[untitled.Path] == untitled,
            $"after saving the new doc as made.cs, its path is '{untitled.Path}'");

        w.FocusOn(path);
        OpenFile(w);
        Test.Check(!Ed.Modal(), "Return did not close the open bar");
        Test.Check(lider.FocusWindow().Code().Tabs.Count == 3 && lider.FocusFile().Path.EndsWith("other.cs") && lider.FocusFile().Text(1) == "public static class Other",
            $"Ctrl+O other.cs opened '{lider.FocusFile().Path}' with {lider.FocusWindow().Code().Tabs.Count} tabs");
        if (Test.Failed)
            return;
        var other = lider.FocusFile();
        Test.Check(w.Resolve(other.Path) == other.Path, $"the tab's path '{other.Path}' is not the workspace's path for the file");

        w.FocusOn(path);
        OpenFile(w);
        Test.Check(lider.FocusWindow().Code().Tabs.Count == 3 && lider.FocusFile() == other, $"opening other.cs again added a tab or did not show it ({lider.FocusWindow().Code().Tabs.Count} tabs)");

        Test.Pass();
    }

    // Open other.cs with Ctrl+O
    void OpenFile(Workspace w)
    {
        lider.PressInCode(Key.O, KeyMods.Ctrl);
        Test.Check(Ed.Modal(), "Ctrl+O did not open the open bar");
        lider.TypeInCode("other");
        lider.PressInCode(Period);
        lider.TypeInCode("cs");
        lider.PressInCode(Return);
    }
}
