// A draw and a read see what the resource held when they were called, also when the resource gets other contents later in the same frame.
// The opener steps TestUpdateOrderChild twice in each of its frames, so the child gives the same keys other contents between two draws of one frame of the engine.
// The first step gives 64 and draws into one target, the second one gives 191 and draws into the other.
// Each channel of the picture comes from a resource of its own:
// - R: a buffer.
// - G: a texture.
// - B: the indices.
// - A: a buffer that a compute shader fills in the first step and the CPU in the second one.
// The opener itself reads a texture, gives it other pixels and reads it again.
// The frames follow each other without a wait, so the GPU can still be at the draws of the frame before when the contents change.
using Lub;

class TestUpdateOrderChild : IGame
{
    const string Vs = """
        static const float2 quad[6] = {float2(0, 0), float2(1, 0), float2(1, 1),
                                       float2(0, 0), float2(1, 1), float2(0, 1)};
        struct VSOut { float late : LATE; float4 pos : SV_Position; };
        [shader("vertex")] VSOut vs_main(uint vid : LUB_VERTEX_ID) {
          VSOut o;
          o.late = float(vid / 6);
          o.pos = float4(quad[vid % 6] * 2.0 - 1.0, 0.0, 1.0);
          return o;
        }

        """;
    const string Fs = """
        struct FSIn { float late : LATE; float4 pos : SV_Position; };
        StructuredBuffer<float4> given;
        StructuredBuffer<float4> mixed;
        LUB_TEXTURE2D(tex);
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target {
          return float4(given[0].x, LUB_SAMPLE(tex, float2(0.5, 0.5)).x, lerp(64.0, 191.0, i.late) / 255.0, mixed[0].x);
        }

        """;
    const string Cs = """
        StructuredBuffer<float4> src;
        RWStructuredBuffer<float4> dst;
        [shader("compute")][numthreads(1, 1, 1)] void cs_main() { dst[0] = src[0]; }

        """;

    int step = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        step++;
        var late = step % 2 == 0;
        var value = late ? 191 : 64;
        List<float> data = [value / 255.0f, 0, 0, 0];
        List<int> indices = [];
        for (var i = 0; i < 6; i++) indices.Add(late ? 6 + i : i);

        var sh = Gfx.UseShader("sh", Vs, Fs);
        var given = Gfx.UseBuffer("given", data, step);
        var mixed = late ? Gfx.UseBuffer("mixed", data, step) : Gfx.UseBufferEmpty("mixed", 4 * 4);
        if (!late)
            Gfx.Dispatch(Gfx.UseComputeShader("cs", Cs), 1, 1, 1, [new Binding("src", given), new Binding("dst", mixed)]);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0, 0) });
        Gfx.Draw(sh, 6,
            [
                new Binding("given", given),
                new Binding("mixed", mixed),
                new Binding("tex", TestUpdateOrder.Pixel("tex", value, step)),
                new Binding("indices", Gfx.UseIndices("indices", indices, step)),
            ],
            BindingsTestUtil.Flat());
        Gfx.EndPass();
    }
}

class TestUpdateOrder : IGame
{
    const int Frames = 6;
    static readonly List<string> keys = ["early", "late", "read_early", "read_late"];

    int frames = 0;
    int results = 0;

    public void Init()
    {
    }

    public static TextureRef Pixel(string key, int value, int version)
    {
        List<byte> pixels = [(byte)value, (byte)value, (byte)value, (byte)value];
        return Gfx.UseTexture(key, 1, 1, GfxPixelFormat.Rgba8, pixels, version, new TextureOptions { Filter = GfxFilter.Nearest });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_update_order: readback never became ready");
        for (var i = 0; i < keys.Count; i++)
        {
            if (Gfx.TakeRead(keys[i]) is not { } read) continue;
            results++;
            var want = i % 2 == 0 ? 64 : 191;
            for (var c = 0; c < 4; c++)
                Check.That(Math.Abs(read.Pixels.At(c) - want) <= 2, $"test_update_order: {keys[i]} of frame {read.Id}: channel {c} is {read.Pixels.At(c)}, want {want}");
        }
        BindingsTestUtil.EmptyMainPass();
        if (results == Frames * keys.Count)
        {
            Check.Pass();
            return;
        }
        if (frames > Frames) return;

        var child = App.Use("child", "all.tcsb", "TestUpdateOrderChild");
        for (var i = 0; i < 2; i++)
        {
            var target = BindingsTestUtil.Target(keys[i], 1, 1);
            Check.That(App.Step(child, target, dt, new StepInput { }), "Step failed");
            Gfx.RequestRead(keys[i], target, frames);
        }
        Gfx.RequestRead("read_early", Pixel("read", 64, frames * 2), frames);
        Gfx.RequestRead("read_late", Pixel("read", 191, frames * 2 + 1), frames);
    }
}
