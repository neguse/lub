// A draw that does not pass some or all of the textures / StructuredBuffers the shader declared in its bindings.
// The backend fills the slots that were not passed with placeholder resources, so the draw neither stops nor crashes, and draws.
// The values of the placeholder resources may differ per backend, so only the channels determined by the passed resources are checked.
// shader: R = tex_a, G = tex_b (the 2 textures in FS), B = item (VS).
using Lub;

class TestUnboundBindings : IGame
{
    const int a = 200;
    const int b = 100;
    const int itemValue = 153;

    static readonly List<string> names = ["none", "b_only", "a_only", "no_item", "all"];
    static readonly List<bool> useA = [false, false, true, true, true];
    static readonly List<bool> useB = [false, true, false, true, true];
    static readonly List<bool> useItem = [false, false, false, false, true];
    // Expected value per channel.
    // -1 is not checked
    static readonly List<int> wantR = [-1, -1, a, a, a];
    static readonly List<int> wantG = [-1, b, -1, b, b];
    static readonly List<int> wantB = [-1, -1, -1, -1, itemValue];

    List<string> readbacks = [];
    List<TextureRef> targets = [];
    List<bool> done = [false, false, false, false, false];
    int frames = 0;
    bool requested = false;

    public void Init()
    {
        for (int i = 0; i < names.Count; i++)
            readbacks.Add(names[i]);
    }

    static void CheckChannel(string name, int ch, int got, int want)
    {
        if (want < 0)
            return;
        Check.That(Math.Abs(got - want) <= 2, $"{name}: channel {ch} got {got}, want {want}");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "readback never became ready");

        var vsFile = Io.LoadText("data/test_unbound_bindings.vs.slang");
        var vs = vsFile.Text;
        var fsFile = Io.LoadText("data/test_unbound_bindings.fs.slang");
        var fs = fsFile.Text;
        Check.That(vs != null && fs != null, "shader source missing");
        var sh = Gfx.UseShader("sh", vs ?? throw new Exception("no vs"), fs ?? throw new Exception("no fs"), vsFile.Version ^ fsFile.Version);
        var texOpts = new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        List<byte> pixels = [a, 0, 0, 255];
        var texA = Gfx.UseTexture("tex_a", 1, 1, GfxPixelFormat.Rgba8, pixels, 1, texOpts);
        List<byte> pixels2 = [0, b, 0, 255];
        var texB = Gfx.UseTexture("tex_b", 1, 1, GfxPixelFormat.Rgba8, pixels2, 1, texOpts);
        var item = Gfx.UseBuffer("item", [0, 0, itemValue / 255.0f, 0], 1);

        targets.Clear();
        for (int i = 0; i < names.Count; i++)
        {
            var rt = Gfx.UseTextureEmpty($"rt_{names[i]}", 1, 1, GfxPixelFormat.Rgba8, new TextureOptions
            {
                Target = true,
                Filter = GfxFilter.Nearest,
                Wrap = GfxWrap.Clamp,
            });
            List<Binding> bindings = [];
            if (useA[i])
                bindings.Add(new Binding("tex_a", texA));
            if (useB[i])
                bindings.Add(new Binding("tex_b", texB));
            if (useItem[i])
                bindings.Add(new Binding("item", item));
            Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
            Gfx.Draw(sh, 3, bindings, new DrawOptions { Depth = false, Cull = GfxCull.None });
            Gfx.EndPass();
            targets.Add(rt);
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        bool all = true;
        for (int i = 0; i < names.Count; i++)
        {
            if (!done[i])
            {
                if (!requested) Gfx.RequestRead(readbacks[i], targets[i], 1);
                if (Gfx.TakeRead(readbacks[i]) is { } read)
                {
                    Check.That(read.Id == 1 && read.Width == 1 && read.Height == 1, $"{names[i]}: unexpected readback result");
                    CheckChannel(names[i], 1, read.Pixels.At(0), wantR[i]);
                    CheckChannel(names[i], 2, read.Pixels.At(1), wantG[i]);
                    CheckChannel(names[i], 3, read.Pixels.At(2), wantB[i]);
                    done[i] = true;
                }
            }
            if (!done[i])
                all = false;
        }
        requested = true;

        if (all)
            Check.Pass();
    }
}
