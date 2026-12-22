// Capture after the following in the same frame: clear MainTex → render target pass → a readback of a render target → pass on MainTex with Load.
// MainTex stays the same image after the readback, and the capture is the clear color of this frame.
// The clear color changes per frame, so if the image of the previous frame is copied, the color is off.
// With the word no-load the final Load pass is omitted, checking that a frame with no MainTex pass after the readback can also be captured.
// Readback is in the latency-guaranteeing mode, and each frame receives the result from 2 frames before.
//
// Run with --capture <path> and the word out=<the path of the same file in the game>.
// The app exits after the capture, so the captured PNG is checked in the last frame.
using Lub;

class TestReadbackCapture : IGame
{
    static readonly List<int> rtColor = [0, 0, 255, 255];
    int frame = 0;
    List<int> want = [];
    int rtVerified = 0;

    static Color ClearColor(int k)
    {
        var r = (k % 5) * 0.25f;
        return new Color(r, 1.0f - r, 0.0f);
    }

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
        if (App.Quitting())
        {
            Captured();
            return;
        }
        frame++;
        if (frame >= 300)
        {
            Check.Fail("capture never happened");
            return;
        }
        var c = ClearColor(frame);
        want = [(int)Math.Floor(c.R * 255 + 0.5f), (int)Math.Floor(c.G * 255 + 0.5f), 0, 255];

        var rt = Gfx.UseTextureEmpty("rt", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true, Filter = GfxFilter.Nearest });

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = c });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0.0f, 0.0f, 1.0f) });
        Gfx.EndPass();

        Gfx.RequestRead("rt", rt, frame);
        var readOrNull = Gfx.TakeRead("rt");
        if ((readOrNull != null) != (frame > 2))
        {
            Check.Fail($"frame {frame}: the picture is {(readOrNull == null ? "not there" : "there")}");
            return;
        }
        if (readOrNull is { } read)
        {
            if (read.Id != frame - 2)
            {
                Check.Fail($"frame {frame}: got readback {read.Id}");
                return;
            }
            for (var i = 0; i < 4; i++)
            {
                var got = read.Pixels.At(i);
                if (got != rtColor[i])
                {
                    Check.Fail($"rt byte {i + 1}: got {got}");
                    return;
                }
            }
            rtVerified++;
        }

        if (!Words.Has("no-load"))
        {
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
            Gfx.EndPass();
        }
    }

    void Captured()
    {
        if (frame == 0)
        {
            Check.Fail("no frame was rendered");
            return;
        }
        if (rtVerified != frame - 2)
        {
            Check.Fail($"{rtVerified} pictures of the render target arrived in {frame} frames");
            return;
        }
        var path = Words.Value("out") ?? "";
        var image = Png.Load(path);
        if (image.Status != IoStatus.Ready || image.Pixels is not { } bytes)
        {
            Check.Fail($"capture {path} not loaded: {image.Status} {image.Error ?? "no error"}");
            return;
        }
        // Center and four corners
        List<int> px = [image.Width / 2, 0, image.Width - 1, 0, image.Width - 1];
        List<int> py = [image.Height / 2, 0, 0, image.Height - 1, image.Height - 1];
        for (var k = 0; k < 5; k++)
        {
            var off = py[k] * image.Stride + px[k] * 4;
            for (var i = 0; i < 4; i++)
            {
                var got = bytes.At(off + i);
                if (Math.Abs(got - want[i]) > 2)
                {
                    Check.Fail($"capture ({px[k]}, {py[k]}) channel {i + 1}: got {got}, want {want[i]} (frame {frame})");
                    return;
                }
            }
        }
        Check.Pass();
    }
}
