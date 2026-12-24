// Window tabs.
//   - Opening a file adds it to the tabs of the focused window, and no window is added. A file that is already open shows its tab
//   - Ctrl+Tab / Ctrl+Shift+Tab go to the adjacent tab (wrapping around from one end to the other)
//   - Ctrl+Alt+→ / ← moves the current tab to the adjacent window. At the end, a new window is created. A window left empty is closed
//   - Ctrl+W and Escape close the current tab, and closing the last tab also closes the window
//   - Tab names are lined up in the title bar, and pressing one shows that tab
using Lub;
using LiderCore;
using LiderEditor;

class TestTabs : IGame
{
    LiderTest lider = new LiderTest { };
    int frames = 0;
    Window? first = null;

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
        frames++;
        if (Test.Failed)
            return;
        var w = lider.Work();
        var target = Options.TestFile;
        var second = target.Replace("Target.cs", "Second.cs");
        var third = target.Replace("Target.cs", "Third.cs");
        if (frames == 1)
        {
            w.FocusOn(target);
            first = lider.FocusWindow();
            w.FocusOn(second);
            Test.Check(w.Windows().Count == 1 && lider.FocusWindow().Code().Tabs.Count == 2 && lider.FocusFile().Path() == second, $"opening a second file did not add a tab: {Shape(w)}");
            w.FocusOn(target);
            Test.Check(w.Windows().Count == 1 && lider.FocusWindow().Code().Tab == 0 && lider.FocusFile().Path() == target, $"opening an open file did not show its tab: {Shape(w)}");
            w.FocusOn(third);
            Test.Check(Shape(w) == "[Target.cs *Third.cs Second.cs]", $"a new tab goes right of the current tab: {Shape(w)}");

            lider.Press(Key.Tab, KeyMods.Ctrl);
            lider.Press(Key.Tab, KeyMods.Ctrl);
            Test.Check(Shape(w) == "[*Target.cs Third.cs Second.cs]", $"Ctrl+Tab did not wrap to the first tab: {Shape(w)}");
            lider.Press(Key.Tab, KeyMods.Ctrl | KeyMods.Shift);
            Test.Check(Shape(w) == "[Target.cs Third.cs *Second.cs]", $"Ctrl+Shift+Tab did not wrap to the last tab: {Shape(w)}");

            lider.Press(Key.Right, KeyMods.Ctrl | KeyMods.Alt);
            Test.Check(Shape(w) == "[Target.cs *Third.cs] [*Second.cs]", $"Ctrl+Alt+Right did not move the tab to a new window: {Shape(w)}");
            Test.Check(lider.FocusWindow() == w.Windows()[1], "the focus did not follow the moved tab");
            lider.Press(Key.Left, KeyMods.Ctrl | KeyMods.Alt);
            Test.Check(Shape(w) == "[Target.cs Third.cs *Second.cs]", $"Ctrl+Alt+Left did not move the tab back and close the empty window: {Shape(w)}");

            lider.Press(Key.W, KeyMods.Ctrl);
            Test.Check(Shape(w) == "[Target.cs *Third.cs]", $"Ctrl+W did not close the tab: {Shape(w)}");
            lider.Press(Key.Escape);
            Test.Check(Shape(w) == "[Target.cs *Third.cs]", $"Escape closed the tab: {Shape(w)}");
            lider.Press(Key.W, KeyMods.Ctrl);
            Test.Check(Shape(w) == "[*Target.cs]", $"Ctrl+W did not close the tab: {Shape(w)}");
            w.FocusOn(second);
            return;
        }
        if (frames == 3)
        {
            // Press the second tab in the title bar (its position after 1 frame has been drawn)
            var f = first ?? throw new Exception("no first");
            var panel = lider.TitleOf(f);
            var labels = panel.Tabs;
            Test.Check(labels.Count == 2 && labels[0] == "Target.cs" && labels[1] == "Second.cs", $"the title shows {labels.Join("|")}");
            if (Test.Failed)
                return;
            var at = panel.TabAt(panel.TabX(0) / panel.PxW);
            Test.Check(at == 0, $"the title at the first tab is tab {at}");
            lider.ShowTab(f, at);
            Test.Check(Shape(w) == "[*Target.cs Second.cs]", $"pressing the first tab did not show it: {Shape(w)}");
            lider.Press(Key.W, KeyMods.Ctrl);
            lider.Press(Key.W, KeyMods.Ctrl);
            Test.Check(w.Windows().Count == 0 && w.FocusWindow == null, $"closing the last tab did not close the window: {Shape(w)}");
            Test.Pass();
        }
    }

    // Tab names per window (* on the current tab)
    static string Shape(Workspace w)
    {
        var s = "";
        foreach (var window in w.Windows())
        {
            List<string> tabs = [];
            for (var i = 0; i < window.Code().Tabs.Count; i++)
            {
                var p = window.Code().Tabs[i].Path();
                tabs.Add($"{(i == window.Code().Tab ? "*" : "")}{p.Slice((p.LastIndexOrNull("/") ?? -1) + 1)}");
            }
            s = $"{s}{(s == "" ? "" : " ")}[{tabs.Join(" ")}]";
        }
        return s;
    }
}
