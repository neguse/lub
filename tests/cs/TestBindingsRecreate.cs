// Buffer / texture handles in a list that is kept point to the recreated underlying resources.
// Fills the list once, and from stage 1 → 2 raises the version of the buffer and texture and changes their size (the handle stays the same and the underlying resource changes).
// Stage 3 stops declaring the key and lets it be swept, and checks that a draw with the old handle is an error and that the redeclared handle in its place lets it draw.
using Lub;

class TestBindingsRecreate : IGame
{
    const string Fs = """

        StructuredBuffer<float4> item;
        LUB_TEXTURE2D(tex);
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          return float4(item[0].r, LUB_SAMPLE(tex, float2(0.5, 0.5)).g, 0.0, 1.0);
        }
        """;

    const int sweep = 2;

    List<Binding> kept = [];
    int frames = 0;
    int stage = 1;
    int requested = 0;
    int sweepWait = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { ResourceSweepAfterFrames = sweep });
    }

    // Stage 1: a small resource with R = 1, G = 0. Stage 2 onward: a large resource with R = 0, G = 1.
    static BufferRef DeclareBuffer(string key, int v)
    {
        List<float> data = [];
        int n = v == 1 ? 1 : 64;
        for (int i = 0; i < n; i++)
        {
            data.Add(v == 1 ? 1 : 0);
            data.Add(0);
            data.Add(0);
            data.Add(0);
        }
        return Gfx.UseBuffer(key, data, v);
    }

    static TextureRef DeclareTexture(string key, int v)
    {
        List<byte> px = [];
        int n = v == 1 ? 1 : 4;
        for (int i = 0; i < n * n; i++)
        {
            px.Add(0);
            px.Add((byte)(v == 1 ? 0 : 255));
            px.Add(0);
            px.Add(255);
        }
        return Gfx.UseTexture(key, n, n, GfxPixelFormat.Rgba8, px, v, new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
    }

    static void Expect(Bytes bytes, int r, int g, string what)
    {
        Check.That(BindingsTestUtil.Is(bytes, 0, r, g, 0), $"{what}: want {r} {g} 0, got {bytes.At(0)} {bytes.At(1)} {bytes.At(2)}");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 600, $"test_bindings_recreate: stage {stage} never finished");
        var sh = Gfx.UseShader("sh", BindingsTestUtil.Vs, Fs, 1);
        var rt = BindingsTestUtil.Target("rt", 1, 1);
        var opts = BindingsTestUtil.Flat();

        if (stage <= 2)
        {
            var buf = DeclareBuffer("item", stage);
            var tex = DeclareTexture("tex", stage);
            if (kept.Count == 0)
            {
                kept.Add(new Binding("cell", new Vec4(0, 0, 1, 1)));
                kept.Add(new Binding("item", buf));
                kept.Add(new Binding("tex", tex));
            }
        }
        else if (stage == 3)
        {
            // Stop declaring "item" and wait for the sweep
            sweepWait++;
            BindingsTestUtil.EmptyMainPass();
            if (sweepWait < sweep + 4)
                return;
            Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
            stage = 4;
            Check.Error("swept buffer in the kept bindings", "buffer 'item' was swept");
            Gfx.Draw(sh, 6, kept, opts);
            return;
        }
        else
        {
            // A declaration with the same key gives a different handle, so it goes into the list again
            var buf = DeclareBuffer("item", 2);
            var tex = DeclareTexture("tex", 2);
            BindingsTestUtil.Set(kept, "item", buf);
            BindingsTestUtil.Set(kept, "tex", tex);
        }

        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 6, kept, opts);
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (requested < stage) _ = Gfx.RequestRead("bindings_recreate", rt, stage);
        requested = stage;
        if (Gfx.TakeRead("bindings_recreate") is not { } read || read.Id != stage)
            return;
        if (stage == 1)
        {
            Expect(read.Pixels, 255, 0, "first declaration");
            stage = 2;
        }
        else if (stage == 2)
        {
            Expect(read.Pixels, 0, 255, "recreated with the same handle");
            stage = 3;
        }
        else
        {
            Expect(read.Pixels, 0, 255, "declared again after the sweep");
            Check.Pass();
        }
    }
}
