// Lubx.AppTimeline: how many frames it remembers, which MaxBytes decides.
// TestAppTimelineBytesChild has a long list and writes over a part of it in each frame, so that each frame takes about as much. It draws which frame it is in.
//   frame 0..39: advance. The oldest frames are forgotten, so that the copies stay below MaxBytes
//   frame 40..41: pause at the oldest frame that is left
//   frame 42..: resume from there, which gives back at once what the later frames took
//   frame 46: with room for less than one frame, the last one is still there
//   frame 50: an app that does not run has no state to remember, and the frames from before are forgotten
using Lub;
using Lubx;

class TestAppTimelineBytesChild : IGame
{
    public const int Numbers = 50000;
    public const int Changes = 10000;
    List<int> numbers = Lists.Repeat(0, Numbers);
    int frame = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        var from = frame * Changes % Numbers;
        for (var i = from; i < from + Changes; i++) numbers[i] = frame + 1;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(frame / 255.0f, numbers[from] / 255.0f, 0) });
        Gfx.EndPass();
        frame++;
    }
}

class TestAppTimelineBytes : IGame
{
    const int MaxBytes = 1000000;
    const int Whole = TestAppTimelineBytesChild.Numbers * 4;
    const int PauseAt = 40;
    const int ResumeAt = 42;
    const int LittleAt = 46;
    const int Frames = 50;
    int frame = 0;
    int oldest = 0;
    AppTimeline timeline = new AppTimeline { MaxBytes = MaxBytes, FirstSlot = 100 };
    List<int> red = Lists.Repeat(-1, Frames);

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
        var target = Gfx.UseTextureEmpty("child", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var child = App.Use("child", "all.tcsb", "TestAppTimelineBytesChild");
        if (frame == PauseAt)
        {
            // Each frame takes a little more than the numbers that it changes
            var most = (MaxBytes - Whole) / (TestAppTimelineBytesChild.Changes * 4) + 1;
            Check.That(timeline.Count > most / 2 && timeline.Count <= most, $"{timeline.Count} frames are remembered, want at most {most}");
            oldest = frame - timeline.Count;
            timeline.Pause(timeline.Count);
            Check.That(timeline.Position == timeline.Count - 1, $"Position is {timeline.Position}, want {timeline.Count - 1}");
        }
        if (frame == ResumeAt)
        {
            // A pause in the same frame as the resume is at the same frame of the game
            timeline.Resume();
            timeline.Pause(0);
            timeline.Resume();
            Check.That(timeline.Count == 1, $"Count after Resume is {timeline.Count}, want the frame to resume from");
            Check.That(App.SavedBytes() < Whole * 3 / 2, $"the frame to resume from takes {App.SavedBytes()}");
        }
        if (frame == LittleAt)
        {
            timeline.MaxBytes = 1;
            Check.That(timeline.Count == LittleAt - ResumeAt, $"{timeline.Count} frames since the resume, want {LittleAt - ResumeAt}");
        }
        Check.That(timeline.Step(child, target, dt, new StepInput { }), $"frame {frame}: Step failed");
        if (frame < LittleAt) Check.That(App.SavedBytes() <= MaxBytes, $"frame {frame}: the copies take {App.SavedBytes()}");
        else Check.That(timeline.Count == 1, $"frame {frame}: {timeline.Count} frames are remembered, want the last one");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Gfx.RequestRead("app_timeline_bytes", target, frame);
        if (Gfx.TakeRead("app_timeline_bytes") is { } read) red[read.Id] = read.Pixels.At(0);
        frame++;
        if (frame < Frames) return;
        // The read-back of the last 2 frames has not arrived yet
        for (var k = 0; k < Frames - 2; k++)
        {
            var want = k < PauseAt ? k : k < ResumeAt ? oldest : oldest + k - ResumeAt;
            Check.That(red[k] == want, $"frame {k}: drew frame {red[k]}, want {want}");
        }
        Check.That(!timeline.Step(App.Use("none", "none.tcsb", ""), target, dt, new StepInput { }), "an app that does not run made a frame");
        Check.That(timeline.Count == 0 && App.SavedBytes() == 0, $"{timeline.Count} frames of another app are remembered, and take {App.SavedBytes()}");
        timeline.Pause(0);
        Check.That(timeline.Position == -1, "there is no frame to pause at");
        Check.Pass();
    }
}
