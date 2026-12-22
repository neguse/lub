// Within one frame, compute writes a buffer with other contents after a draw that reads it.
// A draw reads the contents in the order of the calls, so the left half is drawn with the contents before the second write and the right half with those after it: the left is red and the right is green.
// On a backend where writes overtake the recording order, the left is also drawn with the later contents.
// - rewrite: writes into the same buffer.
// - resize: declares the key with another size, so the buffer that the first draw used is destroyed before the GPU has run it.
using Lub;

class TestBufferRecordingOrder : IGame
{
    static readonly List<string> cases = ["rewrite", "resize"];
    List<string> rbs = [];
    List<bool> done = Lists.Repeat(false, 2);
    List<string> mismatches = [];
    int frames = 0;
    bool requested = false;

    public void Init()
    {
        for (var i = 0; i < cases.Count; i++)
            rbs.Add($"buffer_recording_order_{cases[i]}");
    }

    static void Copy(ShaderRef copy, BufferRef from, BufferRef to) =>
        Gfx.Dispatch(copy, 1, 1, 1, [new Binding("src", from), new Binding("dst", to)]);

    static List<Binding> Col(BufferRef col, float side) =>
        [new Binding("col", col), new Binding("side", new Vec4(side, 0, 0, 0))];

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_buffer_recording_order: readback never became ready");

        var vsFile = Io.LoadText("data/test_buffer_recording_order.vs.slang");
        var fsFile = Io.LoadText("data/test_buffer_recording_order.fs.slang");
        var csFile = Io.LoadText("data/test_frame_buffer.cs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs || csFile.Text is not { } cs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var copy = Gfx.UseComputeShader("cs", cs, csFile.Version);
        var opts = new DrawOptions { Depth = false, Cull = GfxCull.None };
        var red = Gfx.UseBuffer("red", [1f, 0, 0, 1], 1);
        var green = Gfx.UseBuffer("green", [0f, 1, 0, 1], 1);

        var rtOpts = new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        List<TextureRef> rts = [];
        for (var i = 0; i < cases.Count; i++)
            rts.Add(Gfx.UseTextureEmpty($"rt_{cases[i]}", 4, 4, GfxPixelFormat.Rgba8, rtOpts));

        // Both sides are drawn from one key. After the left side it holds green, in the same buffer or in a larger one made anew.
        for (var i = 0; i < cases.Count; i++)
        {
            var written = Gfx.UseBufferEmpty(cases[i], 4 * 4);
            Copy(copy, red, written);
            Gfx.BeginPass(new PassOptions { Target = rts[i], ClearColor = new Color(0, 0, 0) });
            Gfx.Draw(sh, 6, Col(written, 0), opts);
            Gfx.EndPass();
            if (cases[i] == "resize") written = Gfx.UseBufferEmpty(cases[i], 8 * 4);
            Copy(copy, green, written);
            Gfx.BeginPass(new PassOptions { Target = rts[i], Load = GfxLoadAction.Load });
            Gfx.Draw(sh, 6, Col(written, 1), opts);
            Gfx.EndPass();
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        var allDone = true;
        for (var i = 0; i < cases.Count; i++)
        {
            if (done[i])
                continue;
            if (!requested) _ = Gfx.RequestRead(rbs[i], rts[i], 1);
            if (Gfx.TakeRead(rbs[i]) is { } read)
            {
                Check.That(read.Id == 1 && read.Width == 4 && read.Height == 4, $"{cases[i]}: unexpected readback result");
                var lr = read.Pixels.At(read.Stride + 4);
                var lg = read.Pixels.At(read.Stride + 5);
                var lb = read.Pixels.At(read.Stride + 6);
                var rr = read.Pixels.At(read.Stride + 8);
                var rg = read.Pixels.At(read.Stride + 9);
                var rb = read.Pixels.At(read.Stride + 10);
                if (!(lr == 255 && lg == 0 && lb == 0 && rr == 0 && rg == 255 && rb == 0))
                {
                    mismatches.Add($"test_buffer_recording_order {cases[i]}: left ({lr}, {lg}, {lb}) want (255, 0, 0), right ({rr}, {rg}, {rb}) want (0, 255, 0)");
                }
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
