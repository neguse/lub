// The smallest game: Init runs once, Frame runs for every picture.
// Run: lub samples/00_hello/Hello00.csproj
using Lub;

class Hello00 : IGame
{
    public void Init()
    {
        Console.WriteLine("[hello] Init");
        // An enum prints as its name
        Console.WriteLine($"STORAGE=Storage RGBA8={GfxPixelFormat.Rgba8} CLEAR={GfxLoadAction.Clear}");
    }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        Gfx.EndPass();

        if (App.Quitting()) Console.WriteLine("[hello] quitting");
    }
}
