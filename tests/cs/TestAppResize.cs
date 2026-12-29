// What an opened app is told of the size of its picture. Gfx.Size is that of the target of App.Step, and a WindowResizeEvent comes in the frame in which it is not what the app was told last.
// What the app was told belongs to its state: a state that is loaded into a picture of another size is told of that size.
// The events that the opener passes and the input that is replayed can hold the size of another picture, which the app never sees.
// TestAppResizeChild fills main with a color made from the size that it knows and the number of the events that told it so in this frame.
using Lub;

class TestAppResizeChild : IGame
{
    int width = 0;
    int height = 0;

    public void Init()
    {
        width = Gfx.Size().Width;
        height = Gfx.Size().Height;
    }

    public void Frame(float dt)
    {
        var events = 0;
        foreach (var e in Input.Events())
            if (e is WindowResizeEvent size)
            {
                width = size.Width;
                height = size.Height;
                events++;
            }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(width / 255.0f, height / 255.0f, events * 40 / 255.0f) });
        Gfx.EndPass();
    }
}

// The size of the picture of a frame, and the events that tell the app of it.
record struct Picture(int Width, int Height, int Events);

class TestAppResize : IGame
{
    const int Slot = 1;
    // The state and the input of this frame are kept under Slot
    const int KeepAt = 4;
    // The frames behind it up to this one begin with that state and show that input
    const int LastAgainAt = 7;
    const int RestartAt = 9;
    // From here on another app is in the picture, which begins with the state of Slot
    const int OtherAt = 11;
    const int Frames = 13;
    int frame = 0;

    static Picture At(int frame) => frame switch
    {
        0 => new Picture(8, 8, 0), // the size that Init saw
        1 => new Picture(16, 12, 1),
        2 => new Picture(16, 12, 0),
        3 => new Picture(16, 12, 0), // the opener passes the size of its own window
        KeepAt => new Picture(8, 10, 1),
        5 => new Picture(8, 10, 1), // the state knows 16 x 12
        6 => new Picture(16, 12, 0), // the input had an event
        LastAgainAt => new Picture(20, 10, 1), // a size that the app never had
        8 => new Picture(20, 10, 0),
        RestartAt => new Picture(8, 8, 1), // the last frame before Init
        10 => new Picture(8, 8, 0),
        OtherAt => new Picture(8, 8, 1),
        _ => new Picture(8, 8, 0),
    };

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
        var picture = At(frame);
        var rt = Gfx.UseTextureEmpty("child", picture.Width, picture.Height, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var child = App.Use(frame < OtherAt ? "child" : "other", "all.tcsb", "TestAppResizeChild");
        var isAgain = frame > KeepAt && frame <= LastAgainAt;
        if (frame == KeepAt) Done(App.Save(child, Slot));
        if (isAgain || frame == OtherAt) Done(App.Load(child, Slot));
        if (frame == RestartAt) App.Restart(child);
        List<InputEvent> events = [];
        if (frame == 3) events.Add(new WindowResizeEvent(200, 100));
        var input = new StepInput { Events = events, Keep = frame == KeepAt ? Slot : null, Replay = isAgain ? Slot : null };
        Check.That(App.Step(child, rt, dt, input), $"frame {frame}: Step failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Gfx.RequestRead("app_resize", rt, frame);
        var readOrNull = Gfx.TakeRead("app_resize");
        if (frame >= 2)
        {
            Check.That(readOrNull != null, $"frame {frame}: the picture is not there");
            if (readOrNull is not { } read) return;
            var want = At(read.Id);
            var got = new Picture(read.Pixels.At(0), read.Pixels.At(1), read.Pixels.At(2) / 40);
            Check.That(got == want, $"frame {read.Id}: the app knows {got}, want {want}");
        }
        frame++;
        if (frame == Frames)
            Check.Pass();
    }

    void Done(string? reason) => Check.That(reason == null, $"frame {frame}: {reason ?? ""}");
}
