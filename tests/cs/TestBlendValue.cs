// Blend is a value, so changing a copy of a Blends preset does not change the preset itself.
// After changing Dst / DstAlpha of the copy to One (additive), draws with the copy and with the preset (Blends.Alpha), and checks via readback that the pixel drawn with the preset still follows the Blends.Alpha equation.
// A draw that omits DrawOptions.Blend overwrites without blending.
// The native gate runs on both the tcs VM player and .NET execution, and also compares the per-frame digest (including the Blend of each draw).
using Lub;

class TestBlendValue : IGame
{
    static readonly Color clear = new Color(0.25f, 0.25f, 0, 0.25f);
    static readonly List<float> color = [1, 0, 0, 0.5f];
    List<BlendValueCase> cases = [];
    List<string> mismatches = [];
    int frame = 0;
    bool requested = false;

    void Add(string name, Blend? blend, List<int> want)
    {
        cases.Add(new BlendValueCase { Name = name, Blend = blend, Want = want, Rb = $"blend_value_{name}" });
    }

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        var copy = Blends.Alpha with { Dst = GfxBlendFactor.One, DstAlpha = GfxBlendFactor.One };
        // Copy: rgb = drawn value × 0.5 + target, a = 0.5 + 0.25
        Add("copy", copy, [191, 64, 0, 191]);
        // Preset: rgb = drawn value × 0.5 + target × 0.5, a = 0.5 + 0.25 × 0.5
        Add("preset", Blends.Alpha, [159, 32, 0, 159]);
        Add("none", null, [255, 0, 0, 128]);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        Check.That(frame < 300, "test_blend_value: readback never became ready");
        var vsFile = Io.LoadText("data/test_buffer_recording_order.vs.slang");
        var fsFile = Io.LoadText("data/test_buffer_recording_order.fs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var rtOpts = new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        frame++;
        var allDone = true;
        foreach (var c in cases)
        {
            var rt = Gfx.UseTextureEmpty($"rt_{c.Name}", 4, 4, GfxPixelFormat.Rgba8, rtOpts);
            Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = clear });
                Gfx.Draw(sh, 6,
                [
                    new Binding("col", Gfx.FrameData(color)),
                    new Binding("side", new Vec4(0, 0, 0, 0)),
                ],
                new DrawOptions { Depth = false, Cull = GfxCull.None, Blend = c.Blend });
            Gfx.EndPass();
            if (c.Done)
                continue;
            if (!requested) _ = Gfx.RequestRead(c.Rb, rt, 1);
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

class BlendValueCase
{
    public required string Name;
    public required Blend? Blend;
    public required List<int> Want;
    public required string Rb;
    public bool Done = false;
}
