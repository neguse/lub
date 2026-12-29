// Lubx.AppTimeline: records the frames of an opened app, pauses and goes back, and resumes.
// TestAppTimelineChild fills main with a color determined by the accumulated values and the mouse position.
//   frame 0..7: advance (the mouse position differs per frame).
//   frame 8..9: pause 3 back (frame 4). Keeps drawing the same color as frame 4.
//   frame 10: pause 1 back (frame 6). Same color as frame 6.
//   frame 11..: resume. Advances from the state of frame 6 with the current input.
using Lub;
using Lubx;

class TestAppTimelineChild : IGame
{
    int frame = 0;
    int sum = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        var x = Input.MousePos().X;
        sum = (sum * 5 + (int)x + 1) % 256;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(sum / 255.0f, frame / 255.0f, 0) });
        Gfx.EndPass();
        frame++;
    }
}

class TestAppTimeline : IGame
{
    const int Frames = 16;
    int frame = 0;
    AppTimeline timeline = new AppTimeline { MaxBytes = 1000000, FirstSlot = 100 };
    List<int> red = Lists.Repeat(0, Frames);
    List<int> green = Lists.Repeat(0, Frames);

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            ReadbackFixedLatency = true,
        });
        for (var i = 0; i < Frames; i++) red[i] = -1;
    }

    // The red of frame k of the opened app when advanced without pausing (mouse x is k % 5)
    static int Sum(int upTo, List<int> xs)
    {
        var s = 0;
        for (var k = 0; k <= upTo; k++) s = (s * 5 + xs[k] + 1) % 256;
        return s;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rt = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var child = App.Use("child", "all.tcsb", "TestAppTimelineChild");
        if (frame == 8)
        {
            Check.That(timeline.Count == 8, $"Count is {timeline.Count}, want 8");
            timeline.Pause(3);
            Check.That(timeline.Position == 3, $"Position is {timeline.Position}, want 3");
        }
        if (frame == 10) timeline.Pause(1);
        if (frame == 11)
        {
            timeline.Resume();
            Check.That(timeline.Position == -1, "Resume must leave the pause");
            Check.That(timeline.Count == 7, $"Count after Resume is {timeline.Count}, want frames 0..6");
        }
        // Input passed while paused is not used (frames are recreated from the recorded input)
        Check.That(timeline.Step(child, rt, dt, new StepInput { MouseAt = new Vec2(frame % 5, 0) }), $"frame {frame}: Step failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Gfx.RequestRead("app_timeline", rt, frame);
        var readOrNull = Gfx.TakeRead("app_timeline");
        if (frame >= 2)
        {
            Check.That(readOrNull != null, $"frame {frame}: the picture is not there");
            if (readOrNull is not { } read) return;
            red[read.Id] = read.Pixels.At(0);
            green[read.Id] = read.Pixels.At(1);
        }
        frame++;
        if (frame < Frames) return;
        // The sequence of mouse x seen by the opened app. Frames 0..7 as is; after resuming, the input of frames 11.. follows the state of frame 6
        var xs = Lists.Repeat(0, Frames);
        for (var k = 0; k < 8; k++) xs[k] = k % 5;
        for (var k = 0; k < 8; k++)
            Check.That(red[k] == Sum(k, xs) && green[k] == k, $"frame {k}: drew {red[k]},{green[k]}, want {Sum(k, xs)},{k}");
        for (var k = 8; k < 10; k++)
            Check.That(red[k] == red[4] && green[k] == 4, $"paused frame {k}: drew {red[k]},{green[k]}, frame 4 drew {red[4]},4");
        Check.That(red[10] == red[6] && green[10] == 6, $"paused frame 10: drew {red[10]},{green[10]}, frame 6 drew {red[6]},6");
        // After resuming: advances frames 6, 7, 8 of the opened app with the input of the opener's frames 11, 12, 13
        for (var k = 11; k < Frames - 2; k++)
        {
            var childFrame = 6 + (k - 11);
            xs[childFrame] = k % 5;
            Check.That(red[k] == Sum(childFrame, xs) && green[k] == childFrame,
                $"resumed frame {k}: drew {red[k]},{green[k]}, want {Sum(childFrame, xs)},{childFrame}");
        }
        Check.Pass();
    }
}
