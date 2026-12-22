// App.Use / App.Step: opens another app in the same process and receives its image as a texture.
// TestOpenApp opens TestOpenAppChild from the same bytecode, advances it every frame, and reads back the texture it drew.
// The opened app has its own VM, so its statics are separate from those of the opener.
// Build diagnostics (.errors) placed next to the module go into the Status of the opened app.
using Lub;

static class TestOpenAppShared
{
    // Only the opener writes it. The opened app sees its initial value
    public static int Mark = 0;
}

class TestOpenAppChild : IGame
{
    int frame = 0;

    // The red of main at frame k
    public static int Red(int k) { return (k % 4) * 64; }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        var (w, h) = Gfx.Size();
        // Green tells whether the size of main is the target size, blue whether the opener's static is invisible
        var green = w == 8 && h == 4 ? 1.0f : 0.0f;
        var blue = TestOpenAppShared.Mark == 0 ? 0.0f : 1.0f;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(Red(frame) / 255.0f, green, blue) });
        // Ui.* in the opened app does nothing
        Ui.Text("ignored");
        Ui.Render();
        Gfx.EndPass();
        frame++;
    }
}

class TestOpenApp : IGame
{
    const int frames = 8;
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions {
            ReadbackFixedLatency = true,
        });
        TestOpenAppShared.Mark = 1;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rt = Gfx.UseTextureEmpty("child", 8, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var child = App.Use("child", ".lub/all.tcsb", "TestOpenAppChild");
        // Build diagnostics placed next to the module go into the Status of the opened app at the next Step, and the file is removed
        if (frame == 3)
            _ = Io.SaveText(".lub/all.errors", "Child.cs(1,1): error: boom");
        Check.That(App.Step(child, rt, dt, new StepInput { }), $"frame {frame}: Step failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        _ = Gfx.RequestRead("open_app", rt, frame);
        var readOrNull = Gfx.TakeRead("open_app");
        if (frame >= 2)
        {
            Check.That(readOrNull != null, $"frame {frame}: got {(readOrNull != null ? "Ready" : "Processing")}, want Ready");
            if (readOrNull is not { } read) return;
            List<int> want = [TestOpenAppChild.Red(read.Id), 255, 0, 255];
            for (var i = 0; i < 4; i++)
            {
                var got = read.Pixels.At(i);
                Check.That(Math.Abs(got - want[i]) <= 1, $"frame {read.Id} byte {i}: got {got}, want {want[i]}");
            }
        }
        if (frame == 3)
        {
            var status = App.Status(child);
            Check.That(status.Running && status.BuildError.Contains("boom"), $"the build error did not arrive: {status.BuildError}");
            var left = Io.LoadText(".lub/all.errors").Text;
            Check.That(left == null, "the build error file was not removed");
        }
        frame++;
        if (frame == frames)
        {
            Check.Error("Step inside a pass", "outside a pass");
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
            _ = App.Step(child, rt, dt, new StepInput { });
        }
        if (frame == frames + 1)
            Check.Pass();
    }
}
