// The app argument of the inspection APIs (Sys.Inspect and others): the opener reads the values of an app opened with App.Use.
// App.Self is the caller itself, so a field with the same name has a different value there.
// The object of the game stands at game(<its class>).
using Lub;

class TestAppObserveChild : IGame
{
    int counter = 100;
    List<int> items = [];

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        counter++;
        items.Add(counter);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
    }
}

class TestAppObserve : IGame
{
    int counter = 7;
    int frame = 0;

    static string Text(List<InspectNode> nodes, string name)
    {
        foreach (var n in nodes)
        {
            if (n.Name == name) return n.Text;
        }
        return "(none)";
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rt = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var child = App.Use("child", ".lub/all.tcsb", "TestAppObserveChild");
        if (frame == 0)
        {
            // An app that has not loaded a module yet is empty
            Check.That(Sys.Inspect(child, "", 0, 10).Count == 0, "Inspect before the first Step must be empty");
        }
        Check.That(App.Step(child, rt, dt, new StepInput { }), $"frame {frame}: Step failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        frame++;
        // The fields of the opened app
        var theirs = Sys.Inspect(child, "game(TestAppObserveChild)", 0, 10);
        Check.That(Text(theirs, "counter") == $"{100 + frame}", $"frame {frame}: child counter is {Text(theirs, "counter")}");
        var items = Sys.Inspect(child, "game(TestAppObserveChild).items", 0, 100);
        Check.That(items.Count == frame, $"frame {frame}: child items has {items.Count} nodes");
        // The only object of the opened app is its game
        var instances = Sys.InspectInstances(child, 4, 100);
        Check.That(instances.Any(i => i.Path == "game(TestAppObserveChild)" && i.Type == "TestAppObserveChild"), "the game of the opened app is not among its objects");
        var mine = Sys.Inspect(App.Self, "game(TestAppObserve)", 0, 10);
        Check.That(Text(mine, "counter") == "7", $"own counter is {Text(mine, "counter")}");
        Check.That(Text(Sys.Inspect(App.Self, "game(TestAppObserveChild)", 0, 10), "counter") != $"{100 + frame}",
            "Inspect of the caller must not read the opened app");
        if (frame == 5)
            Check.Pass();
    }
}
