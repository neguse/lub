using Lub;
using Lubx;

namespace UseLubx;

/// `AppTimeline` の全部。app を開ける player でだけ動く。
/// Number は、開いた app の整数の field の path (`Sys.Inspect` の Path)。
class UseAppTimeline
{
    AppTimeline timeline = new AppTimeline { MaxBytes = 1000000, FirstSlot = 10 };
    public required string Number;
    int frame = 0;

    public void Frame(AppRef app, float dt)
    {
        frame += 1;
        var target = Assets.RenderTarget("use_app", 64, 64, GfxPixelFormat.Rgba8);
        if (frame == 6)
        {
            timeline.Pause(1);
            Check.That(timeline.Count == 5 && timeline.Position == 1, "the timeline stands one frame back");
            Check.That(timeline.Edit(app, () => Sys.InspectSet(app, "nothing", "100")) != null, "what is not there is not written");
            Check.That(timeline.Count == 5, "a change that failed forgets nothing");
            if (timeline.Edit(app, () => Sys.InspectSet(app, Number, "100")) is { } why) throw new Exception($"{Number}: {why}");
            Check.That(timeline.Count == 4 && timeline.Position == 0, "a change forgets what came after it");
        }
        if (frame == 8) timeline.Resume();
        Check.That(timeline.Step(app, target, dt, new StepInput { MouseAt = new Vec2(3, 4) }), "the app goes on");
        if (frame != 10) return;
        timeline.Clear();
        Check.That(timeline.Count == 0 && timeline.Position == -1, "Clear forgets all");
    }
}
