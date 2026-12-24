// When a required field is added to a class of the game (game/Target.cs) that has a living object, lub can not go on with that object and starts the game again from Init (restart).
// lider's windows, tabs, focus, and cursors are kept across the restart.
// The restart is seen in the game's count (incremented every frame by game/Game.cs), which goes back to its initial value, and in the new field.
using Lub;
using LiderCore;

class TestRelayout : IGame
{
    LiderTest lider = new LiderTest { };
    const string Seen = $"{LiderTest.Game}.Seen";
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
            Test.Check(lider.NumberOf(Seen, "Value") == 1 && lider.NumberOf(Seen, "Size") == -1, "the game has another Target before the change");
            before = lider.NumberOf(LiderTest.Game, "Count");
            reloads = lider.Reloads();
            _ = Io.SaveText(target, """
                // TestRelayout.cs opens this file and adds a required field to Target (part of the game build).
                class Target
                {
                    public int Value = 1;
                    public required int Size;

                    public static Target Make() => new Target { Size = 2 };
                }

                """);
            changed = true;
            waited = 0;
            return;
        }
        var count = lider.NumberOf(LiderTest.Game, "Count");
        if (lider.Reloads() == reloads || count < 0 || count >= before)
        {
            Test.Check(waited < 60, $"adding a required field did not restart the game: count {count} after {before}, {lider.Reloads() - reloads} reloads");
            return;
        }
        Test.Check(lider.NumberOf(Seen, "Size") == 2, $"the restarted game has the Size {lider.NumberOf(Seen, "Size")}, want 2");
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
                var p = window.Code().Tabs[i].Path();
                tabs.Add($"{(i == window.Code().Tab ? "*" : "")}{p.Slice((p.LastIndexOrNull("/") ?? -1) + 1)}");
            }
            s = $"{s}[{tabs.Join(" ")}] ";
        }
        return $"{s}focus {w.Windows().IndexOrNull(window => window == w.FocusWindow) ?? -1}";
    }
}
