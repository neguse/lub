// Which class of a project runs: the one that is called as the .csproj, also when there are others (this one), and the only one there is, whatever its name (../child/Child.cs).
using Lub;

class Another : IGame
{
    public void Init() { }

    public void Frame(float dt)
    {
        if (App.Quitting()) return;
        Console.WriteLine("FAIL: Another runs, not Game");
        App.Quit(1);
    }
}

class Game : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (App.Quitting()) return;
        var target = Gfx.UseTextureEmpty("child", 64, 64, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        if (App.Step(child, target, dt, new StepInput { }))
        {
            Console.WriteLine("PASS");
            App.Quit();
            return;
        }
        Console.WriteLine($"FAIL: {App.Status(child).BuildErrors.Count} errors");
        App.Quit(1);
    }
}
