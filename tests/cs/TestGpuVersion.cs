// tcs gives each stage a number that stands for its text, and a draw with functions says by the numbers of its two stages which shader it is. So lub reads the texts only for a shader that it has not made.
// Every picture is drawn twice in its frame, the second time without the texts. If lub compared them, that would be another source for the same key in one frame, which is an error.
// What an edit does to a stage is a value with the same key, another text and another number: then the draw is another one, whether the pixels or the corners were edited.
using Lub;

class TestGpuVersion : IGame
{
    // The left and the right pixel
    static readonly List<string> wants = ["red red", "green green", "green none"];

    int frame = 0;
    int seen = 0;

    public void Init()
    {
    }

    static GpuCode Edited(GpuCode was, GpuCode now) => now with { Key = was.Key };
    static GpuCode Bare(GpuCode code) => code with { Text = "" };

    static void Draw(TextureRef target, GpuCode corner, GpuCode pixel)
    {
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 0) });
        Gpu.DrawWith(3, new GpuCorners<float>(corner), new GpuPixels<float>(pixel), BindingsTestUtil.Flat());
        Gfx.EndPass();
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frame++;
        Check.That(frame < 300, "readback never became ready");
        var target = BindingsTestUtil.Target("target", 2, 1);
        List<Vec4> whole = [new Vec4(-1, 3, 0, 1), new Vec4(3, -1, 0, 1), new Vec4(-1, -1, 0, 1)];
        var corner = Gpu.Corners((i, k) => new Corner<float>(whole[i], 1)).Code;
        var pixel = Gpu.Pixels<float, Color>(one => new Color(one, 0, 0)).Code;
        if (frame >= 2) pixel = Edited(pixel, Gpu.Pixels<float, Color>(one => new Color(0, one, 0)).Code);
        // Only over the left pixel
        if (frame >= 3) corner = Edited(corner, Gpu.Corners((i, k) => new Corner<float>(new Vec4(i == 1 ? 0 : -1, i == 0 ? 3 : -1, 0, 1), 1)).Code);
        Draw(target, corner, pixel);
        Draw(target, Bare(corner), Bare(pixel));
        BindingsTestUtil.EmptyMainPass();

        if (Gfx.TakeRead("target") is { } read)
        {
            var got = $"{NameOf(read, 0)} {NameOf(read, 1)}";
            Check.That(got == wants[read.Id], $"picture {read.Id} is {got}, want {wants[read.Id]}");
            seen++;
        }
        if (frame <= wants.Count) Gfx.RequestRead("target", target, frame - 1);
        if (seen == wants.Count) Check.Pass();
    }

    static string NameOf(TextureRead read, int x) =>
        BindingsTestUtil.Is(read.Pixels, x * 4, 255, 0, 0) ? "red"
        : BindingsTestUtil.Is(read.Pixels, x * 4, 0, 255, 0) ? "green"
        : BindingsTestUtil.Is(read.Pixels, x * 4, 0, 0, 0) ? "none"
        : $"({read.Pixels.At(x * 4)}, {read.Pixels.At(x * 4 + 1)}, {read.Pixels.At(x * 4 + 2)})";
}
