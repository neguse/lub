// A key that was declared empty and is now given contents holds them, whatever their number is. The other way around it holds 0 again.
// Draws what the texture and the buffer of the key hold, one column each, first empty, then given, then empty again.
using Lub;

class TestEmptyThenGiven : IGame
{
    const string Vs = """
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(vid == 1 ? 3.0 : -1.0, vid == 2 ? 3.0 : -1.0, 0.0, 1.0);
        }
        """;

    const string Fs = """
        LUB_TEXTURE2D(picture);
        StructuredBuffer<float4> values;
        [shader("fragment")] float4 fs_main(float4 at : SV_Position) : SV_Target {
          return at.x < 1.0 ? LUB_SAMPLE_LOD(picture, float2(0.5, 0.5)) : values[0];
        }
        """;

    static readonly TextureOptions target = new TextureOptions { Target = true, Filter = GfxFilter.Nearest };

    // 0 for empty
    static readonly List<int> versions = [0, 1, 0, 1, 2, 0];

    int step = 0;
    int frames = 0;
    // The step that the last frame declared
    int declared = -1;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "the readback never became ready");
        var version = versions[step];
        if (version == 0 && declared == step)
        {
            Check.That(Gfx.KeepBuffer("values", 1) == null, $"step {step}: the empty buffer was kept as version 1");
            Check.That(Gfx.KeepTexture("picture", 1) == null, $"step {step}: the empty texture was kept as version 1");
        }
        declared = step;
        List<byte> pixels = [255, 255, 255, 255];
        List<Vec4> ones = [new Vec4(1, 1, 1, 1)];
        var picture = version == 0
            ? Gfx.UseTextureEmpty("picture", 1, 1, GfxPixelFormat.Rgba8, target)
            : Gfx.UseTexture("picture", 1, 1, GfxPixelFormat.Rgba8, pixels, version, new TextureOptions { Filter = GfxFilter.Nearest });
        var values = version == 0 ? Gfx.UseBufferEmpty("values", 16) : Gfx.UseBuffer("values", ones, version);
        var drawn = Gfx.UseTextureEmpty("drawn", 2, 1, GfxPixelFormat.Rgba8, target);
        Gfx.BeginPass(new PassOptions { Target = drawn, ClearColor = new Color(0.5f, 0.5f, 0.5f) });
        Gfx.Draw(Gfx.UseShader("columns", Vs, Fs), 3, [new Binding("picture", picture), new Binding("values", values)],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        Gfx.RequestRead("empty_then_given", drawn, step);
        if (Gfx.TakeRead("empty_then_given") is not { } read || read.Id != step) return;
        var want = version == 0 ? 0 : 255;
        Check.That(read.Pixels.At(0) == want, $"step {step}: the texture holds {read.Pixels.At(0)}, want {want}");
        Check.That(read.Pixels.At(4) == want, $"step {step}: the buffer holds {read.Pixels.At(4)}, want {want}");
        step++;
        if (step == versions.Count) Check.Pass();
    }
}
