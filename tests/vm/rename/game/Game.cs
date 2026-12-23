// What becomes of a running game (../child/Child.cs) whose class gets another name, or is no game for a while, or no longer the only one of its name. It starts
// again and lub says why (../expect.txt), or it goes on.
using Lub;

class Game : IGame
{
    const string File = "Child.cs";
    int frame = 0;
    bool failed = false;
    string text = "";
    const string second = "class Child : IGame { int frames = 0; public void Init() { } public void Frame(float dt) { frames += 1; } }\n";

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        text = Io.LoadText("test/child/Child.cs").Text ?? "";
    }

    public void Frame(float dt)
    {
        if (App.Quitting()) return;
        frame += 1;
        var target = Gfx.UseTextureEmpty("child", 64, 64, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        switch (frame)
        {
            // The only game has another name
            case 4: App.Edit(child, File, text.Replace("class Child", "class Kid")); break;
            // There is no game
            case 8: App.Edit(child, File, text.Replace("class Child : IGame", "class Kid")); break;
            // That is told once nothing else has changed for a while
            case 11: Wait(0.2f); break;
            // It is one again
            case 12: App.Edit(child, File, text.Replace("class Child", "class Kid")); break;
            // There is another one too, which has the name of the project
            case 16: App.Edit(child, File, $"{text.Replace("class Child", "class Kid")}{second}"); break;
            case 20: App.Restart(child); break;
            // The only game, in a namespace
            case 24: App.Edit(child, File, text.Replace("class Child", "namespace Cave;\nclass Child")); break;
            // Another one is called so too, and the name of the project does not say which of them is meant
            case 28: App.Edit(child, "Forest.cs", $"using Lub;\nnamespace Forest;\n{second}"); break;
            case 32: App.Restart(child); break;
            default: break;
        }
        var went = App.Step(child, target, dt, new StepInput { });
        var got = $"{(went ? "" : "stopped, ")}{Root(child)}, {App.Status(child).Restarts} restarts, {App.Status(child).BuildErrors.Select(error => error.Text).Join(" ")}";
        switch (frame)
        {
            case 3: Expect(got, "Child 3, 0 restarts, "); break;
            // One frame to quit, then the first of the new game
            case 7: Expect(got, "Kid 3, 1 restarts, "); break;
            case 11: Expect(got, "Kid 7, 1 restarts, there is no game in the program, a class : IGame"); break;
            case 15: Expect(got, "Kid 11, 1 restarts, "); break;
            case 19: Expect(got, "Kid 15, 1 restarts, "); break;
            case 23: Expect(got, "Child 3, 2 restarts, "); break;
            case 27: Expect(got, "Cave.Child 3, 3 restarts, "); break;
            case 31: Expect(got, "Cave.Child 7, 3 restarts, "); break;
            case 35:
                Expect(got, "Cave.Child 3, 4 restarts, ");
                if (!failed) Console.WriteLine("PASS");
                App.Quit(failed ? 1 : 0);
                break;
            default: break;
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    // The class that runs, and the frames that its object has counted
    static string Root(AppRef app)
    {
        List<string> names = ["Child", "Kid", "Cave.Child"];
        foreach (var name in names)
            foreach (var node in Sys.Inspect(app, $"game({name})", 0, 10))
                if (node.Name == "frames") return $"{name} {node.Text}";
        return "nothing";
    }

    static void Wait(float seconds)
    {
        var end = Sys.Seconds() + seconds;
        while (Sys.Seconds() < end) { }
    }

    void Expect(string got, string want)
    {
        if (got == want) return;
        Console.WriteLine($"FAIL in frame {frame}: {got}, not {want}");
        failed = true;
    }
}
