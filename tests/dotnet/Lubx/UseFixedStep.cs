using Lub;
using Lubx;

namespace UseLubx;

/// `FixedStep` の全部。
class UseFixedStep
{
    FixedStep step = new FixedStep { Hz = 100, MaxCatchUp = 3 };
    int ticks = 0;
    int pressed = 0;

    public void Frame(float dt)
    {
        step.Add(dt);
        while (step.Next()) Tick();
        Check.That(step.Alpha() >= 0 && step.Alpha() < 1, "Alpha is between two ticks");
    }

    void Tick()
    {
        ticks += 1;
        if (step.KeyPressed(Key.Space) || step.KeyReleased(Key.Space)) pressed += 1;
        if (step.MousePressed() || step.MouseReleased(MouseButton.Right)) pressed += 1;
        if (step.GamepadPressed(0, InputPadButton.South) || step.GamepadReleased(3, InputPadButton.Start)) pressed += 1;
    }

    /// 決まった dt を渡して、tick の数を確かめる。
    public void Init()
    {
        Check.That(step.TickDt() == 0.01f, "TickDt is 1 / Hz");
        Check.That(TicksIn(0.005f) == 0, "half a tick is not yet one");
        Check.That(TicksIn(0.005f) == 1, "two halves are one tick");
        Check.That(TicksIn(0.02f) == 2, "a slow frame runs several ticks");
        Check.That(TicksIn(10) == 3, "MaxCatchUp is the most");
        Check.That(TicksIn(0) == 0, "what is above MaxCatchUp is dropped");
        step.Add(0.03f);
        var ran = 0;
        while (step.Next())
        {
            ran += 1;
            step.Stop();
        }
        Check.That(ran == 1 && step.Alpha() == 0, "Stop drops the rest");
        Check.That(pressed == 0, "nothing was pressed");
    }

    int TicksIn(float dt)
    {
        var before = ticks;
        step.Add(dt);
        while (step.Next()) Tick();
        return ticks - before;
    }
}
