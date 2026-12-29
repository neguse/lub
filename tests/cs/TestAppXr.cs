// StepInput.Eyes / Xr of App.Step: the opener prepares the XR eyes shown to the opened app.
// Even when advanced with Lubx.AppTimeline, the passed eyes are visible to the opened app as is.
// If XR is running, TestAppXrChild fills each eye with a color made from the first value of the view-projection and the eye width; if not, it fills main with blue.
// A Step with wrong eyes is an error and leaves nothing of them behind: TestAppXrInitChild still finds no XR in its Init.
using Lub;
using Lubx;

class TestAppXrChild : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (!Xr.Active())
        {
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 1) });
            Gfx.EndPass();
            return;
        }
        foreach (var eye in Enum.GetValues<XrEye>())
        {
            if (Xr.View(eye, 0.05f, 100) is not { } view)
                return;
            Gfx.BeginPass(new PassOptions { Target = view.Target, ClearColor = new Color(view.ViewProjection.M00, view.Width / 16.0f, view.Orientation.W * 0.25f) });
            Gfx.EndPass();
        }
    }
}

// Paints main red if XR was running in its Init, green if not.
class TestAppXrInitChild : IGame
{
    bool wasActive = false;

    public void Init()
    {
        wasActive = Xr.Active();
    }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = wasActive ? new Color(1, 0, 0) : new Color(0, 1, 0) });
        Gfx.EndPass();
    }
}

class TestAppXr : IGame
{
    // 0..3: no eyes passed, 4..7: eyes passed, 8..11: eyes passed but Xr = false, 12..15: eyes passed while advancing with AppTimeline
    const int Frames = 18;
    AppTimeline timeline = new AppTimeline { MaxBytes = 1000000, FirstSlot = 200 };
    int frame = 0;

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
        var opts = new TextureOptions { Target = true, Filter = GfxFilter.Nearest };
        var rt = Gfx.UseTextureEmpty("child", 8, 8, GfxPixelFormat.Rgba8, opts);
        var left = Gfx.UseTextureEmpty("left", 8, 8, GfxPixelFormat.Rgba8, opts);
        var right = Gfx.UseTextureEmpty("right", 4, 4, GfxPixelFormat.Rgba8, opts);
        var child = App.Use("child", "all.tcsb", "TestAppXrChild");
        var input = new StepInput { };
        if (frame >= 4)
        {
            input.Eyes = [new StepEye(left, Mat4.Scale(new Vec3(0.5f, 1, 1))), new StepEye(right, Mat4.Scale(new Vec3(0.25f, 1, 1)))];
        }
        if (frame >= 8 && frame < 12)
            input.Xr = false;
        var stepped = frame >= 12 ? timeline.Step(child, rt, dt, input) : App.Step(child, rt, dt, input);
        Check.That(stepped, $"frame {frame}: Step failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        // While no eyes are passed and while Xr = false, reads the main image; while eyes are passed, reads the left and right eyes per frame
        var given = (frame >= 4 && frame < 8) || frame >= 12;
        var read = !given ? rt : (frame % 2 == 0 ? left : right);
        Gfx.RequestRead("app_xr", read, frame);
        var takenOrNull = Gfx.TakeRead("app_xr");
        if (frame >= 2)
        {
            Check.That(takenOrNull != null, $"frame {frame}: the picture is not there");
            if (takenOrNull is not { } taken) return;
            List<int> want = [0, 0, 255, 255];
            if ((taken.Id >= 4 && taken.Id < 8) || taken.Id >= 12)
                want = taken.Id % 2 == 0 ? [128, 128, 64, 255] : [64, 64, 64, 255];
            for (var i = 0; i < 4; i++)
            {
                var got = taken.Pixels.At(i);
                Check.That(Math.Abs(got - want[i]) <= 1, $"frame {taken.Id} byte {i}: got {got}, want {want[i]}");
            }
        }
        frame++;
        if (frame > Frames)
            WrongEyes(rt, left, dt);
    }

    void WrongEyes(TextureRef rt, TextureRef left, float dt)
    {
        var other = App.Use("other", "all.tcsb", "TestAppXrInitChild");
        if (frame == Frames + 1)
        {
            Check.Error("a single eye", "Eyes must have 2 items");
            _ = App.Step(other, rt, dt, new StepInput { Eyes = [new StepEye(left, Mat4.Identity)] });
            return;
        }
        // Init runs here, before a Step that is right
        if (frame == Frames + 2)
            Check.That(App.Save(other, 0) == null, "Save failed");
        Check.That(App.Step(other, rt, dt, new StepInput { }), "Step failed after one that was an error");
        Gfx.RequestRead("app_xr_init", rt, frame);
        if (Gfx.TakeRead("app_xr_init") is not { } taken)
            return;
        Check.That(taken.Pixels.At(0) == 0 && taken.Pixels.At(1) == 255, "the eyes of a Step that was an error are there in Init");
        Check.Pass();
    }
}
