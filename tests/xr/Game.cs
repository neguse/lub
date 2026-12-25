// A game in XR that counts its frames and writes the number down in its last one, for the tests of how it ends (tests/lub-test/Tests/Xr.cs).
// Its first argument, if there is one, is the frame in which it quits.
using Lub;

class Game : IGame
{
    int frames = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        frames++;
        // Draws in every frame, as a game does that does not ask whether it is seen
        var mirror = Gfx.UseTextureEmpty("mirror", 8, 8, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Gfx.BeginPass(new PassOptions { Target = mirror });
        Gfx.EndPass();
        int eyes = 0;
        List<XrEye> both = [XrEye.Left, XrEye.Right];
        foreach (var eye in both)
        {
            if (Xr.View(eye, 0.05f, 100) is not { } view) continue;
            Gfx.BeginPass(new PassOptions { Target = view.Target });
            Gfx.EndPass();
            eyes++;
        }
        if (!Xr.Active())
        {
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
            Gfx.EndPass();
        }
        var args = App.Args();
        if (args.Count > 0 && args[0] == $"{frames}") App.Quit(3);
        if (App.Quitting() && Io.SaveText("save/game/frames.txt", $"{frames}") is { } error) Console.WriteLine(error);
        string session = Xr.Active() ? $"drew {eyes} eyes" : "no session";
        // There are hands where there is a session
        string hands = Xr.Input(XrHand.Left) != null == Xr.Active() ? "" : ", wrong hands";
        string time = dt > 0 && dt <= 0.25f ? "" : $", dt {dt}";
        Console.WriteLine($"frame {frames}: {session}{hands}{time}{(App.Quitting() ? ", the last" : "")}");
    }
}
