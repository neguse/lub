// One frame gives contents to many textures and buffers, and each of them holds its own.
// The sizes differ and are mostly not a multiple of a power of 2, one texture and one buffer are larger than 1 MiB, and together they are several MiB.
// So a backend that takes the memory of the uploads from shared pieces has to begin a new piece in the frame, to give a large upload its own, and to keep the parts apart.
using Lub;

class TestManyUploads : IGame
{
    // The first, the middle and the last value of the buffer
    const string Fs = """
        StructuredBuffer<float4> src;
        struct FsUniforms { float4 count; };
        ConstantBuffer<FsUniforms> fu;
        [shader("fragment")] float4 fs_main() : SV_Target {
          uint n = uint(fu.count.x);
          return float4(src[0].x, src[n / 2].x, src[n - 1].x, 1.0);
        }

        """;
    const int Count = 14;
    const int Large = 9;

    List<bool> textureDone = Lists.Repeat(false, Count);
    bool buffersDone = false;
    int frames = 0;

    public void Init()
    {
    }

    static int Width(int i) => i == Large ? 701 : 1 + i * 53 % 190;
    static int Height(int i) => i == Large ? 503 : 1 + i * 31 % 170;
    static bool Gray(int i) => i % 2 == 0;
    static int TextureByte(int i, int at) => (i * 31 + at * 7 + at / 251) % 256;
    static int Vectors(int i) => i == Large ? 70001 : 1 + i * 977;
    static int BufferValue(int i, int at) => (i * 17 + at * 5 + at / 253) % 256;

    static List<byte> TextureBytes(int i)
    {
        List<byte> bytes = [];
        var n = Width(i) * Height(i) * (Gray(i) ? 1 : 4);
        for (var at = 0; at < n; at++) bytes.Add((byte)TextureByte(i, at));
        return bytes;
    }

    static List<float> BufferFloats(int i)
    {
        List<float> floats = [];
        for (var at = 0; at < Vectors(i); at++)
        {
            floats.Add(BufferValue(i, at) / 255.0f);
            floats.Add(0);
            floats.Add(0);
            floats.Add(0);
        }
        return floats;
    }

    void CheckTexture(int i, Bytes pixels)
    {
        // Each 13th pixel, and the last one
        var n = Width(i) * Height(i);
        for (var p = 0; p < n; p = p < n - 1 && p + 13 > n - 1 ? n - 1 : p + 13)
            for (var c = 0; c < 4; c++)
            {
                var want = Gray(i) ? (c == 3 ? 255 : TextureByte(i, p)) : TextureByte(i, p * 4 + c);
                Check.That(pixels.At(p * 4 + c) == want, $"test_many_uploads: texture {i}, pixel {p}, channel {c}: {pixels.At(p * 4 + c)}, want {want}");
            }
    }

    void CheckBuffer(int i, Bytes pixels)
    {
        List<int> at = [0, Vectors(i) / 2, Vectors(i) - 1];
        for (var c = 0; c < 3; c++)
        {
            var want = BufferValue(i, at[c]);
            var got = pixels.At(i * 4 + c);
            Check.That(Math.Abs(got - want) <= 1, $"test_many_uploads: buffer {i}, vector {at[c]}: {got}, want {want}");
        }
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_many_uploads: readback never became ready");
        for (var i = 0; i < Count; i++)
        {
            if (Gfx.TakeRead($"texture{i}") is { } texture)
            {
                CheckTexture(i, texture.Pixels);
                textureDone[i] = true;
            }
        }
        if (Gfx.TakeRead("buffers") is { } buffers)
        {
            for (var i = 0; i < Count; i++) CheckBuffer(i, buffers.Pixels);
            buffersDone = true;
        }
        BindingsTestUtil.EmptyMainPass();
        if (!textureDone.Contains(false) && buffersDone)
        {
            Check.Pass();
            return;
        }
        if (frames > 1) return;

        // The pass is open while the contents are given, and draws with them
        var sh = Gfx.UseShader("sh", BindingsTestUtil.Vs, Fs);
        var target = BindingsTestUtil.Target("target", Count, 1);
        List<TextureRef> textures = [];
        Gfx.BeginPass(new PassOptions { Target = target, ClearColor = new Color(0, 0, 0, 0) });
        for (var i = 0; i < Count; i++)
        {
            textures.Add(Gfx.UseTexture($"texture{i}", Width(i), Height(i), Gray(i) ? GfxPixelFormat.R8 : GfxPixelFormat.Rgba8, TextureBytes(i), 1, new TextureOptions { }));
            var buffer = Gfx.UseBuffer($"buffer{i}", BufferFloats(i), 1);
            Gfx.Draw(sh, 6,
                [new Binding("cell", new Vec4(i, 0, Count, 1)), new Binding("src", buffer), new Binding("count", new Vec4(Vectors(i), 0, 0, 0))],
                BindingsTestUtil.Flat());
        }
        Gfx.EndPass();
        Gfx.RequestRead("buffers", target, 1);
        for (var i = 0; i < Count; i++) Gfx.RequestRead($"texture{i}", textures[i], 1);
    }
}
