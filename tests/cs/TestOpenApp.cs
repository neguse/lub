// App.Use / App.Step: opens another app in the same process and receives its image as a texture.
// TestOpenApp opens TestOpenAppChild from the same bytecode, advances it every frame, and reads back the texture it drew.
// The opened app has a heap of its own, so its statics are separate from those of the opener.
// A module that cannot be read is an error in the Status of the opened app, and the opener goes on. So it does when the opened app stops in the middle of a frame, and when it ends: only then the Status has an exit code.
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

// Stops in the middle of its second frame
class TestOpenAppStops : IGame
{
    int frame = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        frame++;
        List<int> one = [1];
        if (frame == 2) frame += one[frame];
    }
}

// Asks for its end in its second frame, so the third is its last one
class TestOpenAppEnds : IGame
{
    int frame = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        frame++;
        if (frame == 2) App.Quit(3);
    }
}

class TestOpenApp : IGame
{
    const int Frames = 8;
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            ReadbackFixedLatency = true,
        });
        TestOpenAppShared.Mark = 1;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rt = Gfx.UseTextureEmpty("child", 8, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        var child = App.Use("child", "all.tcsb", "TestOpenAppChild");
        Check.That(App.Step(child, rt, dt, new StepInput { }), $"frame {frame}: Step failed");
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        Gfx.RequestRead("open_app", rt, frame);
        var readOrNull = Gfx.TakeRead("open_app");
        if (frame >= 2)
        {
            Check.That(readOrNull != null, $"frame {frame}: the picture is not there");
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
            var running = App.Status(child);
            Check.That(running.Running && running.BuildErrors.Count == 0, "the opened app must run without a build error");
            var missing = App.Use("missing", ".lub/missing.tcsb", "TestOpenAppChild");
            Check.That(!App.Step(missing, rt, dt, new StepInput { }), "Step of a missing module must be false");
            var status = App.Status(missing);
            Check.That(!status.Running && status.BuildErrors.Any(e => e.Path == ".lub/missing.tcsb"), "a missing module must be an error of the opened app");
        }
        if (frame >= 4 && frame < 7)
        {
            var stops = App.Use("stops", "all.tcsb", "TestOpenAppStops");
            Check.That(App.Step(stops, rt, dt, new StepInput { }) == (frame != 5), $"frame {frame}: Step of an app that stops in its second frame");
            var stopped = App.Status(stops);
            Check.That(stopped.Running && stopped.ExitCode == null, "an app goes on after a frame that it stopped in");
            var ends = App.Use("ends", "all.tcsb", "TestOpenAppEnds");
            Check.That(App.Step(ends, rt, dt, new StepInput { }), $"frame {frame}: Step of an app that ends with its third frame");
            var status = App.Status(ends);
            var code = status.ExitCode ?? -1;
            Check.That(frame < 6 ? status.Running && code == -1 : !status.Running && code == 3, $"frame {frame}: {status.Running} {code} of an app that ends with its third frame");
            if (frame == 6) Check.That(!App.Step(ends, rt, dt, new StepInput { }), "an app that has ended runs no more");
        }
        frame++;
        if (frame == Frames)
        {
            Check.Error("Step inside a pass", "outside a pass");
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
            _ = App.Step(child, rt, dt, new StepInput { });
        }
        if (frame == Frames + 1)
        {
            Check.Error("a text for a file that is no source", "app_edit: path must be that of a .cs file");
            App.Edit(child, "notes.txt", "");
        }
        if (frame == Frames + 2)
        {
            Check.Error("a text for a path of the machine", "app_edit: path must be that of a .cs file");
            App.Edit(child, "/Child.cs", "");
        }
        if (frame == Frames + 3)
            Check.Pass();
    }
}
