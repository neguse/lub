// Saves a change that its state can not follow: a `required` field that the objects it holds do not have. The game has a last frame and begins
// anew with the saved code, and lub says why (../expect.txt).
using Lub;

class Crate
{
    public int Weight = 1;/* more */
}

class Game : IGame
{
    const int Version = 1;
    Crate crate = new Crate { /* more */ };
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        if (Version == 1) return;
        Console.WriteLine($"PASS {frame}");
        App.Quit();
    }

    public void Frame(float dt)
    {
        frame += 1;
        if (App.Quitting() && Version == 1) Console.WriteLine($"the last frame is {(frame > 5 ? "a later one" : "too early")}");
        if (frame == 5) Save();
        if (frame > 500) App.Quit(1);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    void Save()
    {
        var text = Io.LoadText("Game.cs").Text ?? "";
        text = text.Replace("Version = 1;", "Version = 2;").Replace("= 1;/* more */", "= 1; public required int Height;").Replace("{ /* more */ }", "{ Height = 2 }");
        _ = Io.SaveText("Game.cs", text);
    }
}
