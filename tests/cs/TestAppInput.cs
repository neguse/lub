// StepInput of App.Step: sets the mouse position the opened app sees, and passes events to it. An event reaches the frame of its Step and no later one.
// The input kept under a number is shown again with Replay, also by a Step that keeps what it shows under the same number.
// TestAppInputChild paints main with a color made from the mouse position and the keys that went down.
using Lub;

class TestAppInputChild : IGame
{
    int blue = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        foreach (var e in Input.Events())
            if (e is KeyDownEvent down) blue += down.Key == Key.B ? 40 : 100;
        var mouse = Input.MousePos();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(mouse.X * 16 / 255.0f, mouse.Y * 16 / 255.0f, blue / 255.0f) });
        Gfx.EndPass();
    }
}

class TestAppInput : IGame
{
    const int sendAt = 4;
    // The frames that show the input of sendAt again
    const int againAt = 6;
    const int lastAgainAt = 7;
    const int frames = 10;
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            ReadbackFixedLatency = true,
        });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rt = Gfx.UseTextureEmpty("child", 8, 8, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var child = App.Use("child", "all.tcsb", "TestAppInputChild");
        List<InputEvent> events = [];
        if (frame == sendAt) events.Add(new KeyDownEvent(Key.B, 0, 0, 0));
        // Shows a different position each frame
        var mx = 1 + frame % 4;
        var my = 2 + frame % 3;
        var isAgain = frame >= againAt && frame <= lastAgainAt;
        var input = new StepInput { MouseAt = new Vec2(mx, my), Events = events, Keep = frame == sendAt || isAgain ? 1 : null, Replay = isAgain ? 1 : null };
        Check.That(App.Step(child, rt, dt, input), $"frame {frame}: Step failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Gfx.RequestRead("app_input", rt, frame);
        var readOrNull = Gfx.TakeRead("app_input");
        if (frame >= 2)
        {
            Check.That(readOrNull != null, $"frame {frame}: the picture is not there");
            if (readOrNull is not { } read) return;
            List<int> want = [(1 + read.Id % 4) * 16, (2 + read.Id % 3) * 16, Blue(read.Id), 255];
            for (var i = 0; i < 4; i++)
            {
                var got = read.Pixels.At(i);
                Check.That(Math.Abs(got - want[i]) <= 1, $"frame {read.Id} byte {i}: got {got}, want {want[i]}");
            }
        }
        frame++;
        if (frame == frames)
            Check.Pass();
    }

    // 40 for each frame up to at that showed the key
    static int Blue(int at) => at < sendAt ? 0 : 40 * (1 + Math.Clamp(at - againAt + 1, 0, lastAgainAt - againAt + 1));
}
