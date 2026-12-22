// Within one frame, redeclares the texture with the same key with different pixels, and samples it in a draw after each declaration.
// A draw reads the contents in the order the declarations were recorded, so the left half, drawn after declaring red, is red, and the right half, drawn after redeclaring green, is green.
// On a backend where writes overtake the recording order, both become the final green.
// - rewrite: rewrites with the same size.
// - resize: redeclares with pixels of a different size, recreating the texture the draw used.
// In addition, redeclares textures with a different size right after they are used.
// The 3 kinds: color target, depth target, and storage texture written by compute.
// resize and these destroy resources the GPU has not used yet, so a backend that destroys them too early gets a validation error.
using Lub;

class TestTextureRecordingOrder : IGame
{
    static readonly List<string> cases = ["rewrite", "resize"];
    List<string> rbs = [];
    List<bool> done = Lists.Repeat(false, 2);
    List<string> mismatches = [];
    int frames = 0;
    bool requested = false;

    static readonly List<byte> red = [255, 0, 0, 255];
    static readonly List<byte> green = [0, 255, 0, 255];

    public void Init()
    {
        for (var i = 0; i < 2; i++)
            rbs.Add($"texture_recording_order_{cases[i]}");
    }

    static List<Binding> Side(TextureRef tex, float side)
    {
        List<Binding> bindings = [new Binding("tex", tex), new Binding("side", new Vec4(side, 0, 0, 0))];
        return bindings;
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_texture_recording_order: readback never became ready");

        var vsFile = Io.LoadText("data/test_texture_recording_order.vs.slang");
        var fsFile = Io.LoadText("data/test_texture_recording_order.fs.slang");
        var csFile = Io.LoadText("data/test_texture_recording_order.cs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs || csFile.Text is not { } cs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var shC = Gfx.UseComputeShader("cs", cs, csFile.Version);
        var texOpts = new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        var before = frames * 2;
        var after = frames * 2 + 1;
        var opts = new DrawOptions { Depth = false, Cull = GfxCull.None };

        var rtOpts = new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        List<TextureRef> rts = [];
        for (var i = 0; i < 2; i++)
            rts.Add(Gfx.UseTextureEmpty($"rt_{cases[i]}", 4, 4, GfxPixelFormat.Rgba8, rtOpts));

        Gfx.BeginPass(new PassOptions { Target = rts[0], ClearColor = new Color(0, 0, 0) });
        var tex = Gfx.UseTexture("tex", 1, 1, GfxPixelFormat.Rgba8, red, before, texOpts);
        Gfx.Draw(sh, 6, Side(tex, 0), opts);
        tex = Gfx.UseTexture("tex", 1, 1, GfxPixelFormat.Rgba8, green, after, texOpts);
        Gfx.Draw(sh, 6, Side(tex, 1), opts);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = rts[1], ClearColor = new Color(0, 0, 0) });
        var sized = Gfx.UseTexture("sized", 1, 1, GfxPixelFormat.Rgba8, red, before, texOpts);
        Gfx.Draw(sh, 6, Side(sized, 0), opts);
        List<byte> green4 = [];
        for (var i = 0; i < 16; i++)
            green4.Add((byte)green[i % 4]);
        sized = Gfx.UseTexture("sized", 2, 2, GfxPixelFormat.Rgba8, green4, after, texOpts);
        Gfx.Draw(sh, 6, Side(sized, 1), opts);
        Gfx.EndPass();

        var target = Gfx.UseTextureEmpty("target", 2, 2, GfxPixelFormat.Rgba8, rtOpts);
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 1) });
        Gfx.EndPass();
        _ = Gfx.UseTextureEmpty("target", 4, 4, GfxPixelFormat.Rgba8, rtOpts);

        var depth = Gfx.UseTextureEmpty("depth", 2, 2, GfxPixelFormat.Depth32f, rtOpts);
        Gfx.BeginPass(new PassOptions { DepthTarget = depth, ClearDepth = 1.0f });
        Gfx.EndPass();
        _ = Gfx.UseTextureEmpty("depth", 4, 4, GfxPixelFormat.Depth32f, rtOpts);

        var storageOpts = new TextureOptions { Target = true, Storage = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        var storage = Gfx.UseTextureEmpty("storage", 2, 2, GfxPixelFormat.Rgba32f, storageOpts);
        Gfx.Dispatch(shC, 1, 1, 1, [new Binding("dst", storage)]);
        _ = Gfx.UseTextureEmpty("storage", 4, 4, GfxPixelFormat.Rgba32f, storageOpts);

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        var allDone = true;
        for (var i = 0; i < 2; i++)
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
                    mismatches.Add($"test_texture_recording_order {cases[i]}: left ({lr}, {lg}, {lb}) want (255, 0, 0), right ({rr}, {rg}, {rb}) want (0, 255, 0)");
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
