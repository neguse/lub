// Storage-only textures (not render targets) can also be read back with Gfx.ReadTexture.
// Compute writes a value depending on x to each pixel of an rgba8 storage texture, and the test checks the read-back values.
using Lub;

class TestReadStorageTexture : IGame
{
    const int Width = 16;
    const string Cs = """

        [format("rgba8")] RWTexture2D<float4> dst;
        [shader("compute")][numthreads(1, 1, 1)] void cs_main(uint3 tid : SV_DispatchThreadID) {
          dst[tid.xy] = float4(float(tid.x) / 15.0, 1.0, 0.0, 1.0);
        }

        """;
    int frames = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_read_storage_texture: readback never became ready");
        var sh = Gfx.UseComputeShader("cs", Cs, 1);
        var tex = Gfx.UseTextureEmpty("storage_only", Width, 1, GfxPixelFormat.Rgba8,
            new TextureOptions { Storage = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        if (frames == 1)
        {
            Gfx.Dispatch(sh, Width, 1, 1, [new Binding("dst", tex)]);
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (frames == 1) _ = Gfx.RequestRead("read_storage_texture", tex, 1);
        if (Gfx.TakeRead("read_storage_texture") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == Width && read.Height == 1, "test_read_storage_texture: unexpected readback result");
        List<string> bad = [];
        for (var x = 0; x < Width; x++)
        {
            int r = read.Pixels.At(x * 4);
            int g = read.Pixels.At(x * 4 + 1);
            if (Math.Abs(r - x * 17) > 1 || g != 255)
                bad.Add($"x {x}: ({r}, {g})");
        }
        Check.That(bad.Count == 0, $"test_read_storage_texture: {bad.Join("; ")}");
        Check.Pass();
    }
}
