// When the initializer of a game static (game/Target.cs) is removed and saved, lub recreates the game's VM and starts from OnInit (restart). lider's windows, tabs, focus, and cursors are kept across the recreation.
// lider's VM is not recreated, so the windows stay as they were placed.
// The recreation is checked by the game's count (incremented every frame by game/Game.cs) going back to its initial value, and the static whose initializer was removed becoming 0. Values are read through the same path lider uses to look at the game (GameApp.Inspect).
using Lub;
using LiderCore;

class TestRelayout : IGame
{
    LiderTest lider = new LiderTest { };
    bool changed = false;
    int before = 0;
    int reloads = 0;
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
        if (Test.Failed)
            return;
        waited += dt;
        var w = lider.Work();
        var target = Options.TestFile;
        var root = Options.Root;
        if (!changed)
        {
            // Wait until the game starts running and the count is far enough from its initial value
            Test.Check(waited < 60, "the game did not start in 60 seconds");
            if (lider.NumberOf(LiderTest.Game, "Count") < 30)
                return;
            w.FocusOn(target);
            w.FocusOn($"{root}/Second.cs");
            w.MoveTab(1);
            w.FocusOn(target);
            w.FocusOn($"{root}/Third.cs");
            lider.ShowTab(w.Windows()[0], 0);
            lider.FocusFile().MoveTo(3, 8);
            w.FocusNth(1);
            lider.FocusFile().MoveTo(3, 4);
            Test.Check(Shape(w) == "[*Target.cs Third.cs] [*Second.cs] focus 1", $"the layout before the restart is {Shape(w)}");
            Test.Check(lider.NumberOf("Target", "Value") == 1, $"the game has the initializer {lider.NumberOf("Target", "Value")} before the change, want 1");
            before = lider.NumberOf(LiderTest.Game, "Count");
            reloads = lider.Reloads();
            // Remove the static's initializer (this recreates the game's VM)
            _ = Io.SaveText(target, "// TestRelayout が開き、static の初期化子を消す file (ゲームの build に入る)。\npublic static class Target\n{\n    public static int Value;\n}\n");
            changed = true;
            waited = 0;
            return;
        }
        var count = lider.NumberOf(LiderTest.Game, "Count");
        if (lider.Reloads() == reloads || count < 0 || count >= before)
        {
            Test.Check(waited < 60, $"removing the static initializer did not restart the game: count {count} after {before}, {lider.Reloads() - reloads} reloads");
            return;
        }
        Test.Check(lider.NumberOf("Target", "Value") == 0, $"the restarted game has the removed initializer: {lider.NumberOf("Target", "Value")}");
        Test.Check(Shape(w) == "[*Target.cs Third.cs] [*Second.cs] focus 1", $"after the restart the layout is {Shape(w)}");
        Test.Check(w.Windows()[0].Code().Doc().Line() == 3 && w.Windows()[0].Code().Doc().Col() == 8, "the cursor of Target.cs is not kept");
        Test.Check(w.Focus() is { } f && f.Line() == 3 && f.Col() == 4, "the cursor of Second.cs is not kept");
        Test.Pass();
    }

    // Tab names per window (* on the current tab), and the index of the focused window
    static string Shape(Workspace w)
    {
        var s = "";
        foreach (var window in w.Windows())
        {
            List<string> tabs = [];
            for (var i = 0; i < window.Code().Tabs.Count; i++)
            {
                var p = window.Code().Tabs[i].Path;
                tabs.Add($"{(i == window.Code().Tab ? "*" : "")}{p.Slice((p.LastIndexOrNull("/") ?? -1) + 1)}");
            }
            s = $"{s}[{tabs.Join(" ")}] ";
        }
        return $"{s}focus {w.Windows().IndexOrNull(window => window == w.FocusWindow) ?? -1}";
    }
}
