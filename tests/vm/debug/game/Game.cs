// The functions of Sys that look at a running app: the lines that ran, the values that were stored, and the tree of what it holds.
// Asking about the app that was opened (../child/Child.cs) begins to watch it, and nothing is said about the app that asks until it asks about itself.
using Lub;

class Game : IGame
{
    int frame = 0;
    bool failed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        frame += 1;
        var target = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        Expect("the step", $"{App.Step(child, target, dt, new StepInput { })}", "True");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        var lines = Sorted(Sys.TakeTrace(child));
        var values = Sorted(Sys.TakeValues(child).Select(value => $"{value.Site}={value.Text}"));
        switch (frame)
        {
            case 1: Expect("lines before anyone asked", lines, ""); break;
            case 3:
                Expect("the lines", lines, "Child.cs:30 Child.cs:32 Child.cs:33 Child.cs:34 Child.cs:35 Child.cs:36");
                Expect("the values", values, "Child.cs:32:9:score=3 Child.cs:33:9:doubled=6 Child.cs:34:9:At=Pos { X = 6, Y = 0 } Child.cs:35:9:Hp=6");
                LookAt(child);
                Expect("a value that is written", Sys.InspectSet(child, "game(Child).score", "1007") ?? "written", "written");
                Expect("a value that can not be", Sys.InspectSet(child, "game(Child).score", "many") is { } why && why != "" ? "refused" : "written", "refused");
                break;
            case 4:
                Expect("the branch", lines, "Child.cs:30 Child.cs:32 Child.cs:33 Child.cs:34 Child.cs:35 Child.cs:36 Child.cs:37");
                Expect("the score", Text(child, "game(Child)", "score"), "0");
                Expect("nothing of this app", Sorted(Sys.TakeTrace(App.Self)), "");
                break;
            case 5:
                Expect("this app", Sys.TakeTrace(App.Self).Contains("Game.cs:18") ? "watched" : "not watched", "watched");
                Expect("its values", Text(App.Self, "game(Game)", "frame"), "5");
                // App.Self is a static of the engine
                Expect("its roots", Nodes(App.Self, ""), "game(Game)=Game { frame = 5, failed = false }:Game(2)");
                Expect("a static of a library", Nodes(App.Self, "Lub.App"), "Self=AppRef { Id = 0 }:Lub.AppRef(1)");
                if (failed) return;
                Console.WriteLine("PASS");
                App.Quit();
                break;
            default: break;
        }
    }

    void LookAt(AppRef child)
    {
        Expect("the roots", Nodes(child, ""), "game(Child)=Child { score = 3, … }:Child(3) Score=:(1)");
        Expect("the game", Nodes(child, "game(Child)"), "score=3:int(0) player=Player { Hp = 6, At = Pos { X = 6, Y = 0 }, … }:Player(3) counts={1}:TinySystem.Dictionary<string, int>(1)");
        Expect("the player", Nodes(child, "game(Child).player"), "Hp=6:int(0) At=Pos { X = 6, Y = 0 }:Pos(2) Items=[1]:TinySystem.List<int>(1)");
        Expect("the items", Nodes(child, "game(Child).player.Items"), "[0]=7:int(0)");
        Expect("the counts", Nodes(child, "game(Child).counts"), "[\"a\"]=1:int(0)");
        Expect("a path that leads nowhere", Nodes(child, "game(Child).player.Nobody"), "");
        Expect("one of them", $"{Sys.Inspect(child, "game(Child)", 1, 1).Count}", "1");
        foreach (var node in Sys.Inspect(child, "game(Child)", 1, 1))
        {
            Sys.InspectPin(child, "p", node.Path);
            Expect("the pinned player", $"{Sys.InspectPinned(child, "p", node.Id)} {Sys.InspectPinned(child, "p", "0")} {Sys.InspectPinned(child, "q", node.Id)}", "True False False");
        }
    }

    // The children of a node
    static string Nodes(AppRef app, string path) => Sys.Inspect(app, path, 0, 10).Select(node => $"{node.Name}={node.Text}:{node.Type}({node.Count})").Join(" ");

    static string Text(AppRef app, string path, string name)
    {
        foreach (var node in Sys.Inspect(app, path, 0, 10))
            if (node.Name == name) return node.Text;
        return $"no {name}";
    }

    static string Sorted(List<string> lines) => lines.OrderBy(line => line).Join(" ");

    void Expect(string what, string got, string want)
    {
        if (got == want) return;
        failed = true;
        Console.WriteLine($"FAIL {what}: {got}, not {want}");
        App.Quit(1);
    }
}
