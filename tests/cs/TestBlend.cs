// The DrawOptions.Blend equation applies as is to both color and alpha.
// Each case clears a 4x4 target, draws once on the left half, and reads the rgba of a left pixel.
// Combinations that use a color factor as the alpha factor, and Min / Max with a factor other than One, are errors.
using Lub;

class TestBlend : IGame
{
    List<BlendCase> cases = [];
    List<string> mismatches = [];
    int frame = 0;
    bool requested = false;

    void Add(string name, Color clear, List<float> color, Blend blend, List<int> want)
    {
        cases.Add(new BlendCase { Name = name, Clear = clear, Color = color, Blend = blend, Want = want, Rb = $"blend_{name}" });
    }

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        var half = new Color(0.5f, 0.5f, 0.5f, 0.5f);
        // rgb = 1 * 0.5, a = 0.5 + 0 * 0.5
        Add("alpha", Color.Clear, [1, 0, 0, 0.5f], Blends.Alpha, [128, 0, 0, 128]);
        // Multiplying alpha by SrcAlpha too gives a = 0.5 * 0.5
        Add("alpha_src_alpha", Color.Clear, [1, 0, 0, 0.5f],
            new Blend(GfxBlendFactor.SrcAlpha, GfxBlendFactor.OneMinusSrcAlpha, GfxBlendOp.Add,
                GfxBlendFactor.SrcAlpha, GfxBlendFactor.OneMinusSrcAlpha, GfxBlendOp.Add),
            [128, 0, 0, 64]);
        Add("additive", new Color(0.25f, 0.25f, 0, 0.25f), [0.5f, 0, 0, 0.5f], Blends.Additive,
            [191, 64, 0, 191]);
        // Both color and alpha are multiplied by the target value
        Add("multiply", half, [0.5f, 1, 0, 0.5f], Blends.Multiply, [64, 128, 0, 64]);
        Add("max", half, [0.25f, 0.75f, 0, 1],
            new Blend(GfxBlendFactor.One, GfxBlendFactor.One, GfxBlendOp.Max,
                GfxBlendFactor.One, GfxBlendFactor.One, GfxBlendOp.Max),
            [128, 191, 128, 255]);
        // target - drawn value
        Add("reverse_subtract", new Color(0.75f, 0.75f, 0.75f, 0.75f), [0.25f, 0.5f, 0, 0.25f],
            new Blend(GfxBlendFactor.One, GfxBlendFactor.One, GfxBlendOp.ReverseSubtract,
                GfxBlendFactor.One, GfxBlendFactor.One, GfxBlendOp.ReverseSubtract),
            [128, 64, 191, 128]);
        // Each of the six values by itself, beside those of Blends.Additive: it changes only the color or only the alpha, and only its own share
        var target = new Color(0.25f, 0.5f, 0.75f, 0.5f);
        List<float> drawn = [0.5f, 0.25f, 0, 0.25f];
        Add("only_src", target, drawn, Blends.Additive with { Src = GfxBlendFactor.SrcAlpha }, [96, 143, 191, 191]);
        Add("only_dst", target, drawn, Blends.Additive with { Dst = GfxBlendFactor.OneMinusSrcAlpha }, [175, 159, 143, 191]);
        Add("only_op", target, drawn, Blends.Additive with { Op = GfxBlendOp.Max }, [128, 128, 191, 191]);
        Add("only_src_alpha", target, drawn, Blends.Additive with { SrcAlpha = GfxBlendFactor.Zero }, [191, 191, 191, 128]);
        Add("only_dst_alpha", target, drawn, Blends.Additive with { DstAlpha = GfxBlendFactor.Zero }, [191, 191, 191, 64]);
        Add("only_op_alpha", target, drawn, Blends.Additive with { OpAlpha = GfxBlendOp.Max }, [191, 191, 191, 128]);
    }

    void Draw(ShaderRef sh, TextureRef target, Color clear, List<float> color, Blend blend)
    {
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = clear });
        Gfx.Draw(sh, 6,
            [
                new Binding("col", Gfx.FrameData(color)),
                new Binding("side", new Vec4(0, 0, 0, 0)),
            ],
            new DrawOptions { Depth = false, Cull = GfxCull.None, Blend = blend });
        Gfx.EndPass();
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Check.That(frame < 300, "test_blend: readback never became ready");
        var vsOrNull = Io.LoadText("data/test_buffer_recording_order.vs.slang").Text;
        var fsOrNull = Io.LoadText("data/test_buffer_recording_order.fs.slang").Text;
        if (vsOrNull is not { } vs || fsOrNull is not { } fs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs);
        var rtOpts = new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        List<float> red = [1, 0, 0, 1];
        frame++;
        if (frame == 1)
        {
            var rt = Gfx.UseTextureEmpty("rt_error", 4, 4, GfxPixelFormat.Rgba8, rtOpts);
            Check.Error("a color factor for alpha must fail", "alpha factors are");
            Draw(sh, rt, Color.Clear, red, new Blend(GfxBlendFactor.One, GfxBlendFactor.Zero, GfxBlendOp.Add,
                GfxBlendFactor.Src, GfxBlendFactor.Zero, GfxBlendOp.Add));
            return;
        }
        if (frame == 2)
        {
            var rt = Gfx.UseTextureEmpty("rt_error", 4, 4, GfxPixelFormat.Rgba8, rtOpts);
            Check.Error("Min with a factor other than One must fail", "Min / Max need factor One");
            Draw(sh, rt, Color.Clear, red, new Blend(GfxBlendFactor.SrcAlpha, GfxBlendFactor.One, GfxBlendOp.Min,
                GfxBlendFactor.One, GfxBlendFactor.Zero, GfxBlendOp.Add));
            return;
        }

        var allDone = true;
        foreach (var c in cases)
        {
            var rt = Gfx.UseTextureEmpty($"rt_{c.Name}", 4, 4, GfxPixelFormat.Rgba8, rtOpts);
            Draw(sh, rt, c.Clear, c.Color, c.Blend);
            if (c.Done)
                continue;
            if (!requested) Gfx.RequestRead(c.Rb, rt, 1);
            if (Gfx.TakeRead(c.Rb) is not { } read)
            {
                allDone = false;
                continue;
            }
            // Left end of the 2nd row (inside the quad drawn on the left half)
            var got = Lists.Repeat(0, 4);
            for (var i = 0; i < 4; i++)
                got[i] = read.Pixels.At(read.Stride + i);
            for (var i = 0; i < 4; i++)
                if (got[i] < c.Want[i] - 1 || got[i] > c.Want[i] + 1)
                {
                    mismatches.Add($"{c.Name}: got ({got[0]}, {got[1]}, {got[2]}, {got[3]}) want ({c.Want[0]}, {c.Want[1]}, {c.Want[2]}, {c.Want[3]})");
                    break;
                }
            c.Done = true;
        }
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();
        requested = true;
        if (allDone)
        {
            Check.That(mismatches.Count == 0, mismatches.Join("; "));
            Check.Pass();
        }
    }
}

class BlendCase
{
    public required string Name;
    public required Color Clear;
    public required List<float> Color;
    public required Blend Blend;
    public required List<int> Want;
    public required string Rb;
    public bool Done = false;
}
