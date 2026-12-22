// The app argument of the inspection APIs (Sys.Inspect and others): the opener reads the statics of an app opened with App.Use.
// Omitting app inspects the caller itself, so a static with the same name returns a different value.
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
    const int counter = 7;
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
        // Statics of the opened app
        var theirs = Sys.Inspect(child, "TestAppObserveChild", 0, 10);
        Check.That(Text(theirs, "counter") == $"{100 + frame}", $"frame {frame}: child counter is {Text(theirs, "counter")}");
        var items = Sys.Inspect(child, "TestAppObserveChild.items", 0, 100);
        Check.That(items.Count >= frame, $"frame {frame}: child items has {items.Count} nodes");
        // Also reaches the instance list of the opened app (the class has no instances, so it is empty and does not fail)
        _ = Sys.InspectInstances(child, 4, 100);
        // Omitting app means the caller itself
        var mine = Sys.Inspect(App.Self, "TestAppObserve", 0, 10);
        Check.That(Text(mine, "counter") == "7", $"own counter is {Text(mine, "counter")}");
        Check.That(Text(Sys.Inspect(App.Self, "TestAppObserveChild", 0, 10), "counter") != $"{100 + frame}",
            "Inspect without an app must not read the opened app");
        if (frame == 5)
            Check.Pass();
    }
}
