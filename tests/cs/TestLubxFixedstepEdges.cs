// Runs Lubx.FixedStep headless with no input, and checks that 1 tick runs per frame and that no edges of keys, mouse buttons and pads are raised.
using Lub;
using Lubx;

class TestLubxFixedstepEdges : IGame
{
    FixedStep step = new FixedStep { Hz = 60, MaxCatchUp = 1 };
    int frame = 0;
    int ticks = 0;

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            Width = 320,
            Height = 180,
        });
    }

    void Tick()
    {
        ticks++;
        Check.That(!step.KeyPressed(Key.R), $"tick {ticks}: key_pressed(r) must stay false");
        Check.That(!step.KeyPressed(Key.Space), $"tick {ticks}: key_pressed(space) must stay false");
        Check.That(!step.MousePressed(), $"tick {ticks}: mouse_pressed(1) must stay false");
        Check.That(!step.KeyReleased(Key.R), $"tick {ticks}: key_released(r) must stay false");
        Check.That(!step.GamepadPressed(0, InputPadButton.South), $"tick {ticks}: gamepad_pressed(0, south) must stay false");
        foreach (var key in Enum.GetValues<Key>())
        {
            Check.That(!step.KeyPressed(key), $"tick {ticks}: key_pressed({key}) must stay false");
            Check.That(!step.KeyReleased(key), $"tick {ticks}: key_released({key}) must stay false");
        }
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        // dt = TickDt, so 1 tick runs per frame
        step.Add(step.TickDt());
        while (step.Next()) Tick();
        Check.That(ticks == frame, $"frame {frame} must run exactly one tick (ran {ticks})");
        if (frame == 3)
            Check.Pass();
    }
}
