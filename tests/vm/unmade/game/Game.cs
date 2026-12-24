// A game whose initial values stop does not run: it has neither Init nor a frame. It begins when they are right.
using Lub;

class Game : IGame
{
    int frames = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        frames += 1;
        var target = Gfx.UseTextureEmpty("target", 16, 16, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        if (frames == 3) CorrectChild(child);
        var went = App.Step(child, target, dt, new StepInput { });
        var isRunning = App.Status(child).Running;
        Console.WriteLine($"frame {frames}: {went} {isRunning}");
        if (went != (frames >= 3) || isRunning != (frames >= 3)) End("FAIL");
        else if (frames == 4) End("PASS");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    static void CorrectChild(AppRef child)
    {
        if (Io.LoadText("test/child/Child.cs").Text is { } source) App.Edit(child, "Child.cs", source.Replace("Width = -1", "Width = 12"));
    }

    static void End(string how)
    {
        Console.WriteLine(how);
        App.Quit(how == "PASS" ? 0 : 1);
    }
}
