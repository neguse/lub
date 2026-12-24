// Colors, places and what lubx draws with them make nothing for the collector once the characters have been seen. ../child/Child.cs draws, and
// Sys.TakeProfile tells what its lines made: Child.cs:24 makes a list each frame, 25 to 31 make nothing. A pass and a flush make their options.
using Lub;

class Game : IGame
{
    int frame = 0;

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
        // The first frames draw characters that they have not had
        if (frame == 3) Sys.ProfileLines(child, true);
        var ran = App.Step(child, target, dt, new StepInput { });
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        if (frame != 7 && ran) return;
        var lines = Sys.TakeProfile(child).Where(line => line.Allocs > 0).OrderBy(line => line.Site);
        var got = lines.Select(line => $"{line.Site} {line.Allocs}").Join(", ");
        var isGood = ran && lines.All(line => line.Site == "Child.cs:22" || line.Site == "Child.cs:24" || line.Site == "Child.cs:32")
            && lines.Any(line => line.Site == "Child.cs:24" && line.Allocs == 10);
        Console.WriteLine($"{(isGood ? "PASS" : "FAIL")} {got}");
        App.Quit(isGood ? 0 : 1);
    }
}
