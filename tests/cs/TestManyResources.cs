// More buffers and textures than a Vulkan device promises allocations (4096) live at the same time, and each holds its own contents, also when the memory of others is used again.
// - Those with an even number stay for the whole run and get their contents once.
// - Those with an odd number are made new in each round, with other sizes. The ones of the round before are no longer declared, so they are swept.
// Each draw fills one pixel with the first and the last value of a resource: a part of memory that belongs to two resources, or that is given back too early, changes the values.
// The runner checks in the statistics that the Vulkan backend asked the driver for memory only a few times (cs.TestManyResources.memory).
using Lub;

class TestManyResources : IGame
{
    const string BufferFs = """
        struct FsUniforms { float4 count; };
        ConstantBuffer<FsUniforms> fu;
        StructuredBuffer<float4> src;
        [shader("fragment")] float4 fs_main() : SV_Target { return float4(src[0].x, src[uint(fu.count.x) - 1].x, 0.0, 1.0); }

        """;
    const string TextureFs = """
        LUB_TEXTURE2D(tex);
        [shader("fragment")] float4 fs_main() : SV_Target { return float4(LUB_SAMPLE(tex, float2(0.0, 0.0)).x, LUB_SAMPLE(tex, float2(1.0, 1.0)).y, 1.0, 1.0); }

        """;
    const int Buffers = 4200;
    const int Textures = 200;
    const int W = 80;
    const int H = 55;
    const int Rounds = 4;
    const int RoundFrames = 6;

    int frames = 0;
    int round = 0;
    int roundFrame = 0;
    bool seen = false;
    List<List<float>> buffers = [];
    List<List<byte>> textures = [];

    public void Init()
    {
        App.Config(new ConfigOptions { ResourceSweepAfterFrames = 2 });
    }

    // The round that made resource i
    int Made(int i) => i % 2 == 0 ? 0 : round;
    int First(int i) => (i * 37 + Made(i) * 101) % 256;
    int Last(int i) => (i * 59 + Made(i) * 43 + 7) % 256;
    int Vectors(int i) => 1 + (i * 7 + Made(i) * 13) % 40;
    int Width(int i) => 2 + (i * 5 + Made(i) * 11) % 60;
    int Height(int i) => 2 + (i * 3 + Made(i) * 17) % 50;

    List<float> BufferData(int i)
    {
        List<float> data = Lists.Repeat(0.5f, Vectors(i) * 4);
        data[0] = First(i) / 255.0f;
        // A buffer of one vector shows one value twice
        if (Vectors(i) > 1) data[data.Count - 4] = Last(i) / 255.0f;
        return data;
    }

    List<byte> TextureData(int i)
    {
        List<byte> data = Lists.Repeat((byte)128, Width(i) * Height(i) * 4);
        data[0] = (byte)First(i);
        data[data.Count - 3] = (byte)Last(i);
        return data;
    }

    void MakeData()
    {
        for (var i = 0; i < Buffers; i++)
            if (round == 0) buffers.Add(BufferData(i));
            else if (i % 2 == 1) buffers[i] = BufferData(i);
        for (var i = 0; i < Textures; i++)
            if (round == 0) textures.Add(TextureData(i));
            else if (i % 2 == 1) textures[i] = TextureData(i);
    }

    void Verify(Bytes pixels)
    {
        for (var k = 0; k < Buffers + Textures; k++)
        {
            var isBuffer = k < Buffers;
            var i = isBuffer ? k : k - Buffers;
            var first = First(i);
            var last = isBuffer && Vectors(i) == 1 ? first : Last(i);
            var what = isBuffer ? "buffer" : "texture";
            var got = pixels.At(k * 4);
            Check.That(Math.Abs(got - first) <= 1, $"test_many_resources: round {round}, {what} {i}: the first value is {got}, want {first}");
            got = pixels.At(k * 4 + 1);
            Check.That(Math.Abs(got - last) <= 1, $"test_many_resources: round {round}, {what} {i}: the last value is {got}, want {last}");
        }
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 600, "test_many_resources: readback never became ready");
        if (Gfx.TakeRead("pixels") is { } read)
        {
            Verify(read.Pixels);
            seen = true;
        }
        BindingsTestUtil.EmptyMainPass();
        if (seen && roundFrame >= RoundFrames)
        {
            round++;
            roundFrame = 0;
            seen = false;
            if (round == Rounds)
            {
                Check.Pass();
                return;
            }
        }
        if (roundFrame == 0) MakeData();
        roundFrame++;

        List<BufferRef> bufferRefs = [];
        for (var i = 0; i < Buffers; i++)
            bufferRefs.Add(Gfx.UseBuffer(i % 2 == 0 ? $"buffer{i}" : $"buffer{i} of round {round}", buffers[i], 1));
        List<TextureRef> textureRefs = [];
        for (var i = 0; i < Textures; i++)
            textureRefs.Add(Gfx.UseTexture(i % 2 == 0 ? $"texture{i}" : $"texture{i} of round {round}", Width(i), Height(i), GfxPixelFormat.Rgba8, textures[i], 1,
                new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp }));
        // The last frame of a round draws, when the memory of the round before was given back
        if (roundFrame != RoundFrames) return;

        var target = BindingsTestUtil.Target("target", W, H);
        var bufferShader = Gfx.UseShader("buffers", BindingsTestUtil.Vs, BufferFs);
        var textureShader = Gfx.UseShader("textures", BindingsTestUtil.Vs, TextureFs);
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 0, 0) });
        for (var k = 0; k < Buffers + Textures; k++)
        {
            var cell = new Binding("cell", new Vec4(k % W, k / W, W, H));
            if (k < Buffers)
                Gfx.Draw(bufferShader, 6, [cell, new Binding("src", bufferRefs[k]), new Binding("count", new Vec4(Vectors(k), 0, 0, 0))], BindingsTestUtil.Flat());
            else
                Gfx.Draw(textureShader, 6, [cell, new Binding("tex", textureRefs[k - Buffers])], BindingsTestUtil.Flat());
        }
        Gfx.EndPass();
        Gfx.RequestRead("pixels", target, round);
    }
}
