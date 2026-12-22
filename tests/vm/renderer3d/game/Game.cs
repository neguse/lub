// Renderer3d lets go of what it was told to draw when the frame is drawn, so that it does not live on in a saved state. ../child/Child.cs draws, and
// its list is looked at behind App.Step.
using Lub;

class Game : IGame
{
    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        var target = Gfx.UseTextureEmpty("child", 64, 64, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        var child = App.Use("child", "test/child/Child.csproj", "");
        var ran = App.Step(child, target, dt, new StepInput { });
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        if (ran && Text(child, "game(Child)", "drawn") == "0") return;
        var draws = Text(child, "game(Child).renderer", "draws");
        Console.WriteLine($"{(ran && draws == "[0]" ? "PASS" : "FAIL")} the draws: {draws}");
        App.Quit(ran && draws == "[0]" ? 0 : 1);
    }

    static string Text(AppRef app, string path, string name)
    {
        foreach (var node in Sys.Inspect(app, path, 0, 100))
            if (node.Name == name) return node.Text;
        return $"no {name}";
    }
}
