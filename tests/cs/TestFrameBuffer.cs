// However many times FrameData and FrameIndices are called within one frame, each draw / dispatch reads its own range.
// In every case the left half is drawn with the earlier range and the right half with the later range: the left is red and the right is green.
// - storage: one list of bindings, in which the range is replaced.
// - index: replaces the range of indices.
//   The earlier index points to the left quad, and the later one to the right quad.
// - compute: compute reads the range and copies it into a buffer, and the draw uses that buffer.
// - stride: creates a range with 12-byte elements after a range whose size is not aligned.
// - large: a range larger than a chunk.
// - record: a range of record structs.
using Lub;

record struct FrameBufferColor(float R, float G, float B, float A);

class TestFrameBuffer : IGame
{
    const int LargeElements = 400000;
    static readonly List<string> cases = ["storage", "index", "compute", "stride", "large", "record"];
    List<string> rbs = [];
    List<bool> done = Lists.Repeat(false, 6);
    List<string> mismatches = [];
    List<Binding> shared = [];
    List<float> largeRed = [];
    List<float> largeGreen = [];
    int frames = 0;
    bool requested = false;

    public void Init()
    {
        for (var i = 0; i < cases.Count; i++)
            rbs.Add($"frame_buffer_{cases[i]}");
        largeRed = Fill(LargeElements, 1, 0);
        largeGreen = Fill(LargeElements, 0, 1);
    }

    static List<float> Fill(int n, float r, float g)
    {
        List<float> data = [];
        for (var i = 0; i < n; i++)
        {
            data.Add(r);
            data.Add(g);
            data.Add(0);
            data.Add(1);
        }
        return data;
    }

    static List<float> Color(float r, float g)
    {
        return [r, g, 0, 1];
    }

    static List<int> QuadIndices(int first)
    {
        List<int> t = [];
        for (var i = 0; i < 6; i++)
            t.Add(first + i);
        return t;
    }

    void Side(ShaderRef sh, FrameRange col, float side)
    {
        BindingsTestUtil.Set(shared, "col", col);
        BindingsTestUtil.Set(shared, "side", new Vec4(side, 0, 0, 0));
        Gfx.Draw(sh, 6, shared, BindingsTestUtil.Flat());
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_frame_buffer: readback never became ready");

        var vsFile = Io.LoadText("data/test_buffer_recording_order.vs.slang");
        var vsOrNull = vsFile.Text;
        var fsFile = Io.LoadText("data/test_buffer_recording_order.fs.slang");
        var csFile = Io.LoadText("data/test_frame_buffer.cs.slang");
        var fs3File = Io.LoadText("data/test_frame_buffer_stride.fs.slang");
        if (vsOrNull is not { } vs || fsFile.Text is not { } fs || csFile.Text is not { } cs || fs3File.Text is not { } fs3)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var sh3 = Gfx.UseShader("sh3", vs, fs3, vsFile.Version ^ fs3File.Version);
        var shC = Gfx.UseComputeShader("cs", cs, csFile.Version);
        var opts = BindingsTestUtil.Flat();

        var rtOpts = new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        List<TextureRef> rts = [];
        for (var i = 0; i < cases.Count; i++)
            rts.Add(Gfx.UseTextureEmpty($"rt_{cases[i]}", 4, 4, GfxPixelFormat.Rgba8, rtOpts));
        var clear = new Color(0, 0, 0);

        Gfx.BeginPass(new PassOptions { Target = rts[0], ClearColor = clear });
        Side(sh, Gfx.FrameData(Color(1, 0)), 0);
        Side(sh, Gfx.FrameData(Color(0, 1)), 1);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = rts[1], ClearColor = clear });
        List<Binding> indexed =
        [
            new Binding("side", new Vec4(0, 0, 0, 0)),
            new Binding("col", Gfx.FrameData(Color(1, 0))),
            new Binding("indices", Gfx.FrameIndices(QuadIndices(0))),
        ];
        Gfx.Draw(sh, 6, indexed, opts);
        BindingsTestUtil.Set(indexed, "col", Gfx.FrameData(Color(0, 1)));
        BindingsTestUtil.Set(indexed, "indices", Gfx.FrameIndices(QuadIndices(6)));
        Gfx.Draw(sh, 6, indexed, opts);
        Gfx.EndPass();

        var left = Gfx.UseBufferEmpty("out_left", 4 * 4);
        var right = Gfx.UseBufferEmpty("out_right", 4 * 4);
        Gfx.Dispatch(shC, 1, 1, 1,
            [
                new Binding("src", Gfx.FrameData(Color(1, 0))),
                new Binding("dst", left),
            ]);
        Gfx.Dispatch(shC, 1, 1, 1,
            [
                new Binding("src", Gfx.FrameData(Color(0, 1))),
                new Binding("dst", right),
            ]);
        Gfx.BeginPass(new PassOptions { Target = rts[2], ClearColor = clear });
        List<Binding> drawn = [new Binding("col", left), new Binding("side", new Vec4(0, 0, 0, 0))];
        Gfx.Draw(sh, 6, drawn, opts);
        BindingsTestUtil.Set(drawn, "col", right);
        BindingsTestUtil.Set(drawn, "side", new Vec4(1, 0, 0, 0));
        Gfx.Draw(sh, 6, drawn, opts);
        Gfx.EndPass();

        _ = Gfx.FrameData([0f, 0, 0, 0, 0]);
        Gfx.BeginPass(new PassOptions { Target = rts[3], ClearColor = clear });
        Gfx.Draw(sh3, 6,
            [
                new Binding("col", Gfx.FrameData([1f, 0, 0, 1, 0, 0])),
                new Binding("side", new Vec4(0, 0, 0, 0)),
            ],
            opts);
        Gfx.Draw(sh3, 6,
            [
                new Binding("col", Gfx.FrameData([0f, 1, 0])),
                new Binding("side", new Vec4(1, 0, 0, 0)),
            ],
            opts);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = rts[4], ClearColor = clear });
        Side(sh, Gfx.FrameData(largeRed), 0);
        Side(sh, Gfx.FrameData(largeGreen), 1);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = rts[5], ClearColor = clear });
        List<FrameBufferColor> red = [new FrameBufferColor(1, 0, 0, 1), new FrameBufferColor(7, 7, 7, 7)];
        List<FrameBufferColor> green = [new FrameBufferColor(0, 1, 0, 1)];
        Side(sh, Gfx.FrameData(red), 0);
        Side(sh, Gfx.FrameData(green), 1);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = clear });
        Gfx.EndPass();

        var allDone = true;
        for (var i = 0; i < cases.Count; i++)
        {
            if (done[i])
                continue;
            if (!requested) _ = Gfx.RequestRead(rbs[i], rts[i], 1);
            if (Gfx.TakeRead(rbs[i]) is { } read)
            {
                var lr = read.Pixels.At(read.Stride + 4);
                var lg = read.Pixels.At(read.Stride + 5);
                var rr = read.Pixels.At(read.Stride + 8);
                var rg = read.Pixels.At(read.Stride + 9);
                if (!(lr == 255 && lg == 0 && rr == 0 && rg == 255))
                    mismatches.Add($"{cases[i]}: left ({lr}, {lg}) want (255, 0), right ({rr}, {rg}) want (0, 255)");
                done[i] = true;
            }
            else
            {
                allDone = false;
            }
        }
        requested = true;
        if (allDone)
        {
            Check.That(mismatches.Count == 0, mismatches.Join("; "));
            Check.Pass();
        }
    }
}
