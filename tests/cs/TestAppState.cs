// App.Save / App.Load / App.Drop: writes the state of an opened app to a saved copy and loads it into the same app or another app.
// TestAppStateChild fills main with a color determined by the random number sequence and the accumulated List.
// The opener opens 2 apps (a and b), reads back the textures they drew, and compares them.
//   frame 4: loads the state of a into b. After that, a and b draw the same color.
//   frame 8: saves a copy of the state of a. Loading it into a and b at frame 12 draws the colors from frame 8 again.
using Lub;

class TestAppStateChild : IGame
{
    int frame = 0;
    int seed = 12345;
    List<int> seen = [];

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        seed = (seed * 1103515245 + 12345) & 0x7fffffff;
        seen.Add((seed >> 8) % 251);
        var sum = 0;
        foreach (var v in seen) sum = (sum * 7 + v) % 256;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(sum / 255.0f, (frame % 256) / 255.0f, 0) });
        Gfx.EndPass();
        frame++;
    }
}

class TestAppState : IGame
{
    const int loadAt = 4;
    const int saveAt = 8;
    const int rewindAt = 12;
    const int frames = 18;
    int frame = 0;
    // Read-back colors (red and green per frame; -1 means not yet)
    List<int> redA = Lists.Repeat(0, frames);
    List<int> greenA = Lists.Repeat(0, frames);
    List<int> redB = Lists.Repeat(0, frames);
    List<int> greenB = Lists.Repeat(0, frames);

    public void Init()
    {
        App.Config(new ConfigOptions {
            ReadbackFixedLatency = true,
        });
        for (var i = 0; i < frames; i++)
        {
            redA[i] = -1;
            redB[i] = -1;
        }
    }

    static TextureRef Target(string key)
    {
        var rt = Gfx.UseTextureEmpty(key, 4, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        return rt;
    }

    void Read(string rb, TextureRef rt, List<int> red, List<int> green)
    {
        _ = Gfx.RequestRead(rb, rt, frame);
        var readOrNull = Gfx.TakeRead(rb);
        if (frame < 2) return;
        Check.That(readOrNull != null, $"frame {frame}: got {(readOrNull != null ? "Ready" : "Processing")}, want Ready");
        if (readOrNull is not { } read) return;
        red[read.Id] = read.Pixels.At(0);
        green[read.Id] = read.Pixels.At(1);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rtA = Target("a");
        var rtB = Target("b");
        var module = ".lub/all.tcsb";
        var a = App.Use("a", module, "TestAppStateChild");
        var b = App.Use("b", module, "TestAppStateChild");
        if (frame == 0)
        {
            var emptyOrNull = App.Load(a, 0);
            Check.That(emptyOrNull != null, "Load from an empty slot must fail");
            Check.That(emptyOrNull is { } empty && empty.Contains("slot 0 is empty"), $"empty slot: got {emptyOrNull ?? ""}");
        }
        if (frame == loadAt)
        {
            // b has not Stepped yet. Loading opens the module
            var e1 = App.Save(a, 0);
            Check.That(e1 == null, $"Save: {e1 ?? ""}");
            var e2 = App.Load(b, 0);
            Check.That(e2 == null, $"Load into another app: {e2 ?? ""}");
        }
        if (frame == saveAt)
            {
                var e3 = App.Save(a, 1);
                Check.That(e3 == null, $"Save: {e3 ?? ""}");
            }
        if (frame == rewindAt)
        {
            var e4 = App.Load(a, 1);
            Check.That(e4 == null, $"Load into the same app: {e4 ?? ""}");
            var e5 = App.Load(b, 1);
            Check.That(e5 == null, $"Load: {e5 ?? ""}");
            App.Drop(1);
            var droppedOrNull = App.Load(a, 1);
            Check.That(droppedOrNull != null, "Load from a dropped slot must fail");
            Check.That(droppedOrNull is { } dropped && dropped.Contains("slot 1 is empty"), $"dropped slot: got {droppedOrNull ?? ""}");
        }
        Check.That(App.Step(a, rtA, dt, new StepInput { }), $"frame {frame}: Step a failed");
        if (frame >= loadAt)
            Check.That(App.Step(b, rtB, dt, new StepInput { }), $"frame {frame}: Step b failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Read("app_state_a", rtA, redA, greenA);
        Read("app_state_b", rtB, redB, greenB);
        frame++;
        if (frame < frames) return;
        // The read-back of the last 2 frames has not arrived yet
        var last = frames - 2;
        for (var k = 0; k < last; k++)
            Check.That(redA[k] >= 0, $"frame {k}: no readback of a");
        // The green of frames advanced without pausing is the frame number
        for (var k = 0; k < rewindAt; k++)
            Check.That(Math.Abs(greenA[k] - k) <= 1, $"frame {k}: a drew frame {greenA[k]}");
        // b continues from the state of a
        for (var k = loadAt; k < last; k++)
        {
            Check.That(redB[k] == redA[k] && greenB[k] == greenA[k],
                $"frame {k}: b drew {redB[k]},{greenB[k]}, a drew {redA[k]},{greenA[k]}");
        }
        // After loading, draws the colors from the saved frame again
        for (var k = rewindAt; k < last; k++)
        {
            var from = saveAt + (k - rewindAt);
            Check.That(redA[k] == redA[from] && greenA[k] == greenA[from],
                $"frame {k}: a drew {redA[k]},{greenA[k]}, frame {from} drew {redA[from]},{greenA[from]}");
        }
        // Colors differ per frame (if all colors were the same, the comparison above would check nothing)
        HashSet<int> distinct = [];
        for (var k = 0; k < rewindAt; k++) distinct.Add(redA[k]);
        Check.That(distinct.Count >= 6, $"only {distinct.Count} distinct colors");
        Check.Pass();
    }
}
