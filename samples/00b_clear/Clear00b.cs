// The screen is cleared with a color that changes with the time.
// Run: lub samples/00b_clear/Clear00b.csproj
using Lub;

class Clear00b : IGame
{
    float time = 0;

    public void Init()
    {
        Console.WriteLine("clear demo");
    }

    public void Frame(float dt)
    {
        time += dt;
        var color = new Color(Wave(time), Wave(time + 2), Wave(time + 4));
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = color });
        Gfx.EndPass();
    }

    // Goes up and down between 0 and 1
    static float Wave(float t) => 0.5f + 0.5f * Math.Sin(t);
}
