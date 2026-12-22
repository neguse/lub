// A draw and a dispatch that do not pass the storage textures and compute resources the shader declared.
// The backend fills the slots that were not passed with placeholder resources, so the frame is not discarded and draws (the remaining kinds from TestUnboundBindings).
// - draw: does not pass the storage texture the fragment shader writes (a draw has no way to pass a storage texture).
//   Draws with the green of the bound col.
// - dispatch: passes no texture, StructuredBuffer, or storage texture, and writes green to the bound dst.
//   Draws with dst as col.
// In both cases the pixels of the left half become green.
using Lub;

class TestUnboundStorage : IGame
{
    static readonly List<string> cases = ["draw", "dispatch"];
    List<string> rbs = [];
    List<bool> done = Lists.Repeat(false, 2);
    List<string> mismatches = [];
    int frames = 0;
    bool requested = false;

    public void Init()
    {
        for (var i = 0; i < cases.Count; i++)
            rbs.Add($"unbound_storage_{cases[i]}");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_unbound_storage: readback never became ready");

        var vsFile = Io.LoadText("data/test_buffer_recording_order.vs.slang");
        var vsOrNull = vsFile.Text;
        var fsFile = Io.LoadText("data/test_buffer_recording_order.fs.slang");
        var fsSFile = Io.LoadText("data/test_unbound_storage.fs.slang");
        var csFile = Io.LoadText("data/test_unbound_storage.cs.slang");
        if (vsOrNull is not { } vs || fsFile.Text is not { } fs || fsSFile.Text is not { } fsS || csFile.Text is not { } cs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var shS = Gfx.UseShader("sh_storage", vs, fsS, vsFile.Version ^ fsSFile.Version);
        var shC = Gfx.UseComputeShader("cs", cs, csFile.Version);
        var rtOpts = new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        List<TextureRef> rts = [];
        for (var i = 0; i < cases.Count; i++)
            rts.Add(Gfx.UseTextureEmpty($"rt_{cases[i]}", 4, 4, GfxPixelFormat.Rgba8, rtOpts));
        Color clear = new Color(0, 0, 0);
        var green = Gfx.UseBuffer("green", [0f, 1, 0, 1], 1);

        Gfx.BeginPass(new PassOptions { Target = rts[0], ClearColor = clear });
        Gfx.Draw(shS, 6, [new Binding("col", green), new Binding("side", new Vec4(0, 0, 0, 0))],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        var dst = Gfx.UseBufferEmpty("dst", 4 * 4);
        Gfx.Dispatch(shC, 1, 1, 1, [new Binding("dst", dst)]);
        Gfx.BeginPass(new PassOptions { Target = rts[1], ClearColor = clear });
        Gfx.Draw(sh, 6, [new Binding("col", dst), new Binding("side", new Vec4(0, 0, 0, 0))],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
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
                var r = read.Pixels.At(read.Stride + 4);
                var g = read.Pixels.At(read.Stride + 5);
                var b = read.Pixels.At(read.Stride + 6);
                if (!(r == 0 && g == 255 && b == 0))
                    mismatches.Add($"{cases[i]}: ({r}, {g}, {b}) want (0, 255, 0)");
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
