// Even if ResourceSweepAfterFrames is not specified in Config, a resource whose declarations stopped for 120 frames is swept.
// A resource declared every frame remains no matter how many frames pass.
// Asking for a buffer with KeepBuffer declares it, so one buffer is asked for in the last frame before the sweep and another in the first one after it.
// Frames that ended with an error are not counted toward the sweep.
using Lub;

class TestResourceSweepDefault : IGame
{
    const int sweep = 120;
    const int errorFrames = 200;

    int frame = 0;
    static readonly List<float> data = [1.0f, 2.0f, 3.0f, 4.0f];

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        _ = Gfx.UseBuffer("sweep_default_kept", data, 1);

        if (frame == 1)
        {
            // Declare only in this frame
            _ = Gfx.UseBuffer("sweep_default_last", data, 1);
            _ = Gfx.UseBuffer("sweep_default_dropped", data, 1);
            _ = Audio.UseSound("sweep_default_snd", data, 1, 48000, 1);
            return;
        }
        if (frame <= 1 + errorFrames)
        {
            Check.Error("an error frame", "empty data");
            List<float> empty = [];
            _ = Gfx.UseBuffer("sweep_default_error", empty, 1);
            return;
        }

        // Number of frames that ended without a declaration (excluding frames that ended with an error)
        int ended = frame - 2 - errorFrames;
        if (ended == sweep) Check.That(Gfx.KeepBuffer("sweep_default_last", 1) != null, $"an undeclared buffer must stay for {sweep} counted frames (frame {frame})");
        if (ended <= sweep) return;
        Check.That(Gfx.KeepBuffer("sweep_default_dropped", 1) == null, $"an undeclared buffer must be swept after {sweep} counted frames");
        Check.That(Audio.KeepSound("sweep_default_snd", 1) == null, "an undeclared sound must be swept, too");
        Check.That(Gfx.KeepBuffer("sweep_default_kept", 1) != null, "a buffer declared every frame must stay");
        Check.Pass();
    }
}
