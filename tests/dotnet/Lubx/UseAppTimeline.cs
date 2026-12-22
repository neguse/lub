using Lub;
using Lubx;

namespace UseLubx;

/// `AppTimeline` の全部。app を開ける player でだけ動く。
class UseAppTimeline
{
    AppTimeline timeline = new AppTimeline { Capacity = 4, FirstSlot = 10 };
    int frame = 0;

    public void Frame(AppRef app, float dt)
    {
        frame += 1;
        var target = Assets.RenderTarget("use_app", 64, 64, GfxPixelFormat.Rgba8);
        if (frame == 6)
        {
            timeline.Pause(1);
            Check.That(timeline.Count == 4 && timeline.Position == 1, "the timeline stands one frame back");
            if (timeline.Edit(app, () => Sys.InspectSet(app, "frame", "3")) is { } why) Console.WriteLine($"not written: {why}");
        }
        if (frame == 8) timeline.Resume();
        Check.That(timeline.Step(app, target, dt, new StepInput { MouseAt = new Vec2(3, 4) }), "the app goes on");
        if (frame != 10) return;
        timeline.Clear();
        Check.That(timeline.Count == 0 && timeline.Position == -1, "Clear forgets all");
    }
}
