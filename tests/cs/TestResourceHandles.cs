// A resource can be looked up as long as its key keeps being declared, and can no longer be looked up after it is swept.
// Even code that creates and discards key strings every frame does not change which keys are alive.
// Whether a key is still there is asked with KeepBuffer.
// tests/c/resources_smoke.c checks that the table does not grow.
using Lub;

class TestResourceHandles : IGame
{
    const int sweep = 2;
    const int frames = 60;
    const int perFrame = 50;

    int frame = 0;
    BufferRef? keepRef = null;
    static readonly List<float> data = [0.0f, 0.0f, 0.0f];
    List<List<string>> history = [];

    public void Init()
    {
        App.Config(new ConfigOptions { ResourceSweepAfterFrames = sweep });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;

        var keep = Gfx.UseBuffer("handles_keep", data, 1);
        if (keepRef == null)
            keepRef = keep;

        List<string> keys = [];
        history.Add(keys);
        for (int i = 1; i <= perFrame; i++)
        {
            var key = $"handles_churn_{frame}_{i}";
            _ = Gfx.UseBuffer(key, data, 1);
            keys.Add(key);
        }

        // Keys declared before sweep + 2 frames have been swept
        int old = frame - sweep - 2;
        if (old >= 1)
        {
            foreach (var key in history[old - 1])
                Check.That(Gfx.KeepBuffer(key, 1) == null, $"swept key {key} must not resolve");
        }
        // Live keys can be looked up
        Check.That(Gfx.KeepBuffer("handles_keep", 1) == keepRef, "a key declared every frame must keep its ref");
        foreach (var key in keys)
            Check.That(Gfx.KeepBuffer(key, 1) != null, $"live key {key} must resolve");

        if (frame >= frames)
            Check.Pass();
    }
}
