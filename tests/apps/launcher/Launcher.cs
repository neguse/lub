// Opens two games with App.Use and shows their pictures side by side. Each is a program of its own: they have classes, statics, resources and a file of the same names, and share none of them.
// The first one is away for some frames, and begins anew when it comes back.
// The VM builds their projects as the game opens them, and in C they are linked in (tests/lub-test/Tests/Samples.cs).
using Lub;
using Lubx;

class Launcher : IGame
{
    Fill show = new Fill
    {
        Key = "show",
        Source = """
            LUB_TEXTURE2D(picture);
            [shader("fragment")] float4 fs_main(float2 uv : TEXCOORD0) : SV_Target { return LUB_SAMPLE(picture, uv); }
            """,
    };
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 32, ResourceSweepAfterFrames = 1 });
    }

    public void Frame(float dt)
    {
        frame += 1;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
        if (frame < 40 || frame >= 50) Play("one", 0, dt);
        Play("two", 0.5f, dt);
    }

    void Play(string name, float x, float dt)
    {
        var picture = Assets.RenderTarget(name, 32, 32, GfxPixelFormat.Rgba8);
        var app = App.Use(name, $"apps/{name}/Game.csproj", "");
        if (frame == 70) App.Restart(app);
        if (!App.Step(app, picture, dt, new StepInput { })) Console.WriteLine($"{name} did not run");
        show.Draw(Gfx.MainTex, [new Binding("picture", picture)], new Vec4(x, 0, 0.5f, 1));
        var status = App.Status(app);
        if (frame % 30 == 0) Console.WriteLine($"{name}: {status.Running} {status.Reloads} {status.Restarts} {status.BuildErrors.Count}");
    }
}
