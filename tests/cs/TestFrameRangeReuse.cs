// Every frame sends the same amounts with Gfx.FrameData, and other numbers in them: each draw of each frame reads what that frame sent for it.
// A pixel is drawn for each range, and each range is of another size.
// The runner checks in the statistics that no backend goes on making a buffer for each range (cs.TestFrameRangeReuse.buffers).
using Lub;

class TestFrameRangeReuse : IGame
{
    const string Fs = """
        StructuredBuffer<float4> col;
        [shader("fragment")] float4 fs_main() : SV_Target { return col[0]; }

        """;
    const string Key = "frame_range_reuse";
    const int Ranges = 4;
    const int Frames = 30;
    // So many pictures are asked for at a time
    const int Waiting = 4;

    int frame = 0;
    int asked = 0;
    int taken = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 16, Height = 16 });
    }

    // What the pixel of a range shows in a frame, in fifths
    static int Red(int frame, int at) => (frame * 2 + at) % 6;
    static int Green(int frame, int at) => (frame + at * 3) % 6;

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < Frames + 300, "the pictures never came");
        var shader = Gfx.UseShader("shader", BindingsTestUtil.Vs, Fs);
        var target = BindingsTestUtil.Target("target", Ranges, 1);
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 0) });
        for (var at = 0; at < Ranges; at++)
        {
            // The pixel shows the first color of its range
            List<float> colors = Lists.Repeat(1f, (at + 1) * 4);
            colors[0] = Red(frame, at) / 5f;
            colors[1] = Green(frame, at) / 5f;
            colors[2] = 0;
            Gfx.Draw(shader, 6, [new Binding("col", Gfx.FrameData(colors)), new Binding("cell", new Vec4(at, 0, Ranges, 1))], BindingsTestUtil.Flat());
        }
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (Gfx.TakeRead(Key) is { } read)
        {
            taken++;
            for (var at = 0; at < Ranges; at++)
            {
                var (r, g) = (Red(read.Id, at) * 51, Green(read.Id, at) * 51);
                Check.That(BindingsTestUtil.Is(read.Pixels, at * 4, r, g, 0),
                    $"frame {read.Id}, range {at}: ({read.Pixels.At(at * 4)}, {read.Pixels.At(at * 4 + 1)}, {read.Pixels.At(at * 4 + 2)}) want ({r}, {g}, 0)");
            }
        }
        if (frame <= Frames && asked - taken < Waiting)
        {
            asked++;
            Gfx.RequestRead(Key, target, frame);
        }
        if (frame > Frames && taken == asked)
        {
            Check.That(taken > Frames / 2, $"only {taken} pictures of {Frames} frames were seen");
            Check.Pass();
        }
    }
}
