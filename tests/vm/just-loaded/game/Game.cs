// App.JustLoaded is true in exactly one frame for each code that an app comes to run: at the start, after an edit, after a state that other code
// has written, and after it starts again.
using Lub;

class Game : IGame
{
    // The numbers of the states
    const int BeforeStart = 1;
    const int OldCode = 2;
    const int SameCode = 3;

    static readonly List<int> FirstFrames = [1, 8, 12, 20, 25];

    int frame = 0;
    bool failed = false;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        frame += 1;
        var target = Gfx.UseTextureEmpty("target", 16, 16, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        switch (frame)
        {
            case 1: Told("save", App.Save(child, BeforeStart)); break;
            case 4: Told("save", App.Save(child, OldCode)); break;
            case 6: Told("load", App.Load(child, OldCode)); break;
            case 8:
                var text = Io.LoadText("test/child/Child.cs").Text ?? "";
                App.Edit(child, "Child.cs", text.Replace("Pace() => 1", "Pace() => 2"));
                break;
            case 12: Told("load", App.Load(child, OldCode)); break;
            case 15: Told("save", App.Save(child, SameCode)); break;
            case 16: Told("load", App.Load(child, SameCode)); break;
            case 20: Told("load", App.Load(child, BeforeStart)); break;
            // The step of this frame is the last one before the new start
            case 24: App.Restart(child); break;
            case 28:
                if (!failed) Console.WriteLine("PASS");
                App.Quit(failed ? 1 : 0);
                break;
            default: break;
        }
        if (!App.Step(child, target, dt, new StepInput { })) Fail("the child stopped");
        foreach (var node in Sys.Inspect(child, "game(Child)", 0, 1))
        {
            var wanted = FirstFrames.Contains(frame) ? "true" : "false";
            if (node.Text != wanted) Fail($"{node.Name} is {node.Text}");
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    void Told(string what, string? error)
    {
        if (error is { } reason) Fail($"{what}: {reason}");
    }

    void Fail(string message)
    {
        Console.WriteLine($"FAIL frame {frame}: {message}");
        failed = true;
    }
}
