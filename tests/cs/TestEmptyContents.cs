// An empty texture and an empty buffer hold 0, also when they are made again with another size.
// Each frame makes them again, draws what they hold, and then fills them, so that the memory that they leave behind is not 0.
using Lub;

class TestEmptyContents : IGame
{
    const int Frames = 8;
    const int Width = 64;

    const string Vs = """
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(vid == 1 ? 3.0 : -1.0, vid == 2 ? 3.0 : -1.0, 0.0, 1.0);
        }
        """;

    // One channel for each of the four: 1 where it holds something else than 0
    const string Fs = """
        LUB_TEXTURE2D(drawn);
        LUB_TEXTURE2D(written);
        LUB_TEXTURE2D(depth);
        StructuredBuffer<float4> values;
        struct FsUniforms { float4 size; };
        ConstantBuffer<FsUniforms> fu;
        float holds(float4 v) { return any(v != 0.0) ? 1.0 : 0.0; }
        [shader("fragment")] float4 fs_main(float4 at : SV_Position) : SV_Target {
          float2 uv = at.xy / fu.size.xy;
          uint i = uint(at.y) * uint(fu.size.x) + uint(at.x);
          return float4(holds(LUB_SAMPLE_LOD(drawn, uv)), holds(LUB_SAMPLE_LOD(written, uv)),
                        LUB_SAMPLE_LOD(depth, uv).r != 0.0 ? 1.0 : 0.0, holds(values[i]));
        }
        """;

    const string Fill = """
        RWTexture2D<float4> written;
        RWStructuredBuffer<float4> values;
        struct CsUniforms { float4 size; };
        ConstantBuffer<CsUniforms> cu;
        [shader("compute")][numthreads(8, 8, 1)] void cs_main(uint3 id : SV_DispatchThreadID) {
          uint2 size = uint2(cu.size.xy);
          if (id.x >= size.x || id.y >= size.y) return;
          written[id.xy] = float4(1.0, 1.0, 1.0, 1.0);
          values[id.y * size.x + id.x] = float4(1.0, 1.0, 1.0, 1.0);
        }
        """;

    static readonly List<string> names = ["the target", "the storage texture", "the depth texture", "the buffer"];

    int frame = 0;
    int seen = 0;

    static TextureRef Empty(string key, int height, GfxPixelFormat format, bool storage) =>
        Gfx.UseTextureEmpty(key, Width, height, format,
            new TextureOptions { Target = !storage, Storage = storage, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (seen >= Frames)
        {
            Check.Pass();
            return;
        }
        frame++;
        Check.That(frame < 300, $"only {seen} of {Frames} pictures came");

        var height = 60 + frame % 4;
        var size = new Vec4(Width, height, 0, 0);
        var drawn = Empty("drawn", height, frame % 2 == 0 ? GfxPixelFormat.Rgba8 : GfxPixelFormat.Rgba16f, false);
        var written = Empty("written", height, GfxPixelFormat.Rgba32f, true);
        var depth = Empty("depth", height, frame % 2 == 0 ? GfxPixelFormat.Depth32f : GfxPixelFormat.Depth16, false);
        var values = Gfx.UseBufferEmpty("values", Width * height * 16);
        var picture = Empty("picture", height, GfxPixelFormat.Rgba8, false);

        Gfx.BeginPass(new PassOptions { Target = picture, ClearColor = new Color(0, 0, 0, 0) });
        Gfx.Draw(Gfx.UseShader("holds", Vs, Fs, 1), 3,
            [
                new Binding("drawn", drawn),
                new Binding("written", written),
                new Binding("depth", depth),
                new Binding("values", values),
                new Binding("size", size),
            ],
            new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = drawn, DepthTarget = depth, ClearColor = new Color(1, 1, 1), ClearDepth = 1 });
        Gfx.EndPass();
        Gfx.Dispatch(Gfx.UseComputeShader("fill", Fill, 1), Width / 8, 8, 1,
            [new Binding("written", written), new Binding("values", values), new Binding("size", size)]);

        BindingsTestUtil.EmptyMainPass();

        if (BindingsTestUtil.Read("picture", picture, true) is not { } pixels) return;
        for (var i = 0; i < pixels.Count; i++)
        {
            if (pixels.At(i) == 0) continue;
            Check.Fail($"{names[i % 4]} did not hold 0 at {i / 4 % Width}, {i / 4 / Width} ({seen + 1}. picture)");
            return;
        }
        seen++;
    }
}
