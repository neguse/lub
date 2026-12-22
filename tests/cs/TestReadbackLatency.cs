// The frame in which readback results arrive.
// Every frame, clears a render target with a color that differs per frame, and reads it back with the frame number as the id.
// TestReadbackFixedLatency: in the latency-guaranteeing mode (ConfigOptions.ReadbackFixedLatency), a request from frame N arrives exactly in frame N+2, and is not there earlier even if the GPU has finished.
// TestReadbackNoWait: in the non-guaranteeing mode, the GPU is not waited for readbacks.
// The commands of a frame are not sent to the GPU until the end of that frame, so a poll within the frame that queued the request does not get it, and it arrives in a later frame.
using Lub;

static class TestReadbackLatency
{
    // The red of the render target at frame k.
    // Checks which frame the arrived pixels belong to.
    static int Red(int k) { return (k % 8) * 32; }

    public static TextureRef Draw(int frame)
    {
        var rt = Gfx.UseTextureEmpty("rt", 4, 4, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(Red(frame) / 255.0f, 0.0f, 1.0f) });
        Gfx.EndPass();
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        return rt;
    }

    public static void ExpectPixels(Bytes bytes, int id)
    {
        List<int> want = [Red(id), 0, 255, 255];
        for (var i = 0; i < 4; i++)
        {
            var got = bytes.At(i);
            Check.That(Math.Abs(got - want[i]) <= 1, $"readback {id} byte {i}: got {got}, want {want[i]}");
        }
    }
}

class TestReadbackFixedLatency : IGame
{
    const int frames = 12;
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
        var rt = TestReadbackLatency.Draw(frame);
        Gfx.RequestRead("fixed", rt, frame);
        var readOrNull = Gfx.TakeRead("fixed");
        if (frame < 2)
        {
            Check.That(readOrNull == null, $"frame {frame}: the readback came early");
        }
        else
        {
            Check.That(readOrNull != null, $"frame {frame}: the readback is not there");
            if (readOrNull is not { } read) return;
            Check.That(read.Id == frame - 2, $"frame {frame}: got readback {read.Id}, want {frame - 2}");
            TestReadbackLatency.ExpectPixels(read.Pixels, read.Id);
        }
        // The next request (frame - 1) is not handed over in this frame even if the GPU has finished
        var taken = Gfx.TakeRead("fixed");
        Check.That(taken == null, $"frame {frame}: a readback came early");
        frame++;
        if (frame == frames)
            Check.Pass();
    }
}

class TestReadbackNoWait : IGame
{
    const int rounds = 5;
    int frame = 0;
    int pending = -1;
    int done = 0;

    public void Init()
    {
        App.Config(new ConfigOptions
        {
            ReadbackFixedLatency = false,
        });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var rt = TestReadbackLatency.Draw(frame);
        if (pending < 0)
        {
            Gfx.RequestRead("no_wait", rt, frame);
            var read = Gfx.TakeRead("no_wait");
            Check.That(read == null, $"frame {frame}: the readback came early");
            pending = frame;
            var taken = Gfx.TakeRead("no_wait");
            Check.That(taken == null, $"readback {frame} arrived in the frame that requested it");
        }
        else
        {
            var arrivedOrNull = Gfx.TakeRead("no_wait");
            if (arrivedOrNull is { } arrived)
            {
                Check.That(arrived.Id == pending, $"frame {frame}: got readback {arrived.Id}, want {pending}");
                TestReadbackLatency.ExpectPixels(arrived.Pixels, arrived.Id);
                pending = -1;
                done++;
            }
            else
            {
                Check.That(frame - pending < 120, $"readback {pending} has not arrived in {frame - pending} frames");
            }
        }
        frame++;
        if (done == rounds)
            Check.Pass();
    }
}
