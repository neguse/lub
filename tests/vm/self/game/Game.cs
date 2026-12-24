// What Sys and Gfx.Pick say about one object of a class of the app that was opened (../child/Child.cs).
// - Sys.InspectInstances gives each object that the state holds once, with the path and the id that Sys.Inspect gives.
// - Sys.TakeTraceFor leaves out the lines that only other objects of the class of the pinned one ran, also in the first call after another was pinned.
//   Sys.TakeValues leaves out what they assigned.
// - A PickCaller has the id of `this` of each step on the way to the draw.
using Lub;

class Game : IGame
{
    int frame = 0;
    string left = "";
    string game = "";
    bool failed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (App.Quitting()) return;
        frame += 1;
        var target = Gfx.UseTextureEmpty("child", 64, 64, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        Expect("the step", App.Step(child, target, dt, new StepInput { }) ? "went well" : "stopped", "went well");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        switch (frame)
        {
            case 3:
                left = IdOf(child, "game(Child)", "left");
                game = IdOf(child, "", "game(Child)");
                var found = Sys.InspectInstances(child, 8, 1000).Select(one => $"{one.Type} {one.Path}{(one.Id == left ? " (left)" : "")}").Join(", ");
                Expect("the instances", found, "Child game(Child), Crate game(Child).left (left), Crate game(Child).right");
                Sys.InspectPin(child, "left", "game(Child).left");
                _ = Sys.TakeTraceFor(child, "left");
                _ = Spins(child);
                break;
            case 4:
                Expect("the lines of the left one", Of(Sys.TakeTraceFor(child, "left")), "Draw, Frame");
                Expect("the values of the left one", Spins(child), "");
                Sys.InspectPin(child, "left", "game(Child).right");
                break;
            case 5:
                Expect("the lines of the right one under the same key", Of(Sys.TakeTraceFor(child, "left")), "Draw, Spin, Frame");
                Expect("the values of the right one", Spins(child), "Child.cs:18:9:Spins = 5");
                break;
            case 6:
                // What ran in this frame was the right one's
                Sys.InspectPin(child, "left", "game(Child).left");
                Expect("the lines from before the key was given to another", Of(Sys.TakeTraceFor(child, "left")), "");
                Expect("the values from before", Spins(child), "");
                _ = Sys.TakeTraceFor(child, "");
                break;
            case 7:
                Expect("the lines of all", Of(Sys.TakeTraceFor(child, "")), "Draw, Spin, Frame");
                Expect("the values of all", Spins(child), "Child.cs:18:9:Spins = 7");
                Gfx.Pick(child, Gfx.MainTex, 16, 32);
                break;
            default: break;
        }
        if (frame > 7 && Gfx.PickResult(child) is { } hit)
        {
            Expect("the pick", hit.Callers.Select(caller => $"{caller.Site} {(caller.Self == left ? "left" : caller.Self == game ? "game" : caller.Self)}").Join(", "), "Child.cs:13 left, Child.cs:33 game");
            if (failed) return;
            Console.WriteLine("PASS");
            App.Quit();
        }
        if (frame > 1000) Expect("the pick", "nothing came", "a hit");
    }

    static string Of(List<string> lines)
    {
        List<string> names = [];
        if (lines.Contains("Child.cs:13")) names.Add("Draw");
        if (lines.Contains("Child.cs:18")) names.Add("Spin");
        if (lines.Contains("Child.cs:34")) names.Add("Frame");
        return names.Join(", ");
    }

    // What was assigned to Crate.Spins
    static string Spins(AppRef app) =>
        Sys.TakeValues(app).Where(value => value.Site.EndsWith(":Spins")).Select(value => $"{value.Site} = {value.Text}").Join(", ");

    static string IdOf(AppRef app, string path, string name)
    {
        foreach (var node in Sys.Inspect(app, path, 0, 10))
            if (node.Name == name) return node.Id;
        return $"no {name}";
    }

    void Expect(string what, string got, string want)
    {
        if (got == want) return;
        failed = true;
        Console.WriteLine($"FAIL {what}: {got}, not {want}");
        App.Quit(1);
    }
}
