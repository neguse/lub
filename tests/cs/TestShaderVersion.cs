// A shader that is declared with a version is the one that the version stands for: with the same version the text that comes along is not read, and with another one it is.
// A shader that is declared by its text alone has no version, and the key forgets the one that it had.
// Each step declares a shader and a compute shader that give one color. The left pixel of the picture is what the shader drew, and the right one what the compute shader wrote.
// "broken" is the text of no shader. Where it is read, the shader before it stays, and without one it is an error.
using Lub;

// Version is null where the shader is declared by its text alone. Want is the color in the picture.
record struct TestShaderVersionStep(string Color, int? Version, string Want);

class TestShaderVersion : IGame
{
    const string Vs = """
        [shader("vertex")] float4 vs_main(uint vid : LUB_VERTEX_ID) : SV_Position {
          return float4(vid == 1 ? 3.0 : -1.0, vid == 2 ? 3.0 : -1.0, 0.0, 1.0);
        }
        """;

    const string Fs = """
        [shader("fragment")] float4 fs_main() : SV_Target { return float4(COLOR, 1); }
        """;

    const string Cs = """
        RWStructuredBuffer<float4> written;
        [shader("compute")][numthreads(1, 1, 1)] void cs_main() { written[0] = float4(COLOR, 1); }
        """;

    const string Right = """
        StructuredBuffer<float4> written;
        [shader("fragment")] float4 fs_main(float4 at : SV_Position) : SV_Target {
          if (at.x < 1.0) discard;
          return written[0];
        }
        """;

    static readonly List<TestShaderVersionStep> steps =
    [
        new TestShaderVersionStep("1, 0, 0", 1, "red"),
        new TestShaderVersionStep("0, 1, 0", 1, "red"),
        new TestShaderVersionStep("0, 1, 0", 2, "green"),
        new TestShaderVersionStep("0, 0, 1", null, "blue"),
        new TestShaderVersionStep("1, 0, 0", 2, "red"),
        // 0 and what is below it are versions like the others
        new TestShaderVersionStep("0, 1, 0", 0, "green"),
        new TestShaderVersionStep("0, 0, 1", 0, "green"),
        new TestShaderVersionStep("0, 0, 1", -7, "blue"),
        new TestShaderVersionStep("1, 0, 0", -7, "blue"),
        // A text that does not compile is what the version stands for, too
        new TestShaderVersionStep("broken", 3, "blue"),
        new TestShaderVersionStep("1, 0, 0", 3, "blue"),
        new TestShaderVersionStep("1, 0, 0", 4, "red"),
    ];

    int frame = 0;
    int seen = 0;
    int refused = 0;

    public void Init()
    {
    }

    static ShaderRef Shader(string key, string color, int? version) =>
        version is { } number ? Gfx.UseShaderMade(key, Vs, Fs.Replace("COLOR", color), number) : Gfx.UseShader(key, Vs, Fs.Replace("COLOR", color));

    static ShaderRef Compute(string key, string color, int? version) =>
        version is { } number ? Gfx.UseComputeShaderMade(key, Cs.Replace("COLOR", color), number) : Gfx.UseComputeShader(key, Cs.Replace("COLOR", color));

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (seen == steps.Count)
        {
            refused++;
            Refuse();
            return;
        }
        frame++;
        Check.That(frame < 300, "readback never became ready");
        var target = BindingsTestUtil.Target("target", 2, 1);
        if (frame <= steps.Count)
        {
            var step = steps[frame - 1];
            var shader = Shader("drawn", step.Color, step.Version);
            var compute = Compute("calculated", step.Color, step.Version);
            Check.That(shader == Shader("drawn", step.Color, step.Version) && compute == Compute("calculated", step.Color, step.Version), "one key must return the same ref");
            var written = Gfx.UseBufferEmpty("written", 16);
            Gfx.Dispatch(compute, 1, 1, 1, [new Binding("written", written)]);
            Gfx.BeginPass(new PassOptions { Target = target });
            Gfx.Draw(shader, 3, [], BindingsTestUtil.Flat());
            Gfx.Draw(Gfx.UseShader("right", Vs, Right), 3, [new Binding("written", written)], BindingsTestUtil.Flat());
            Gfx.EndPass();
        }
        BindingsTestUtil.EmptyMainPass();

        if (Gfx.TakeRead("target") is { } read)
        {
            var (left, right, want) = (NameOf(read, 0), NameOf(read, 1), steps[read.Id].Want);
            Check.That(left == want && right == want, $"step {read.Id}: the shader drew {left} and the compute shader wrote {right}, want {want}");
            seen++;
        }
        if (frame <= steps.Count) Gfx.RequestRead("target", target, frame - 1);
    }

    // Each of these ends its frame with an error.
    void Refuse()
    {
        switch (refused)
        {
            case 1:
                _ = Shader("refused", "1, 0, 0", 1);
                Check.Error("another version in the same frame", "declared twice in a frame with different versions");
                _ = Shader("refused", "1, 0, 0", 2);
                break;
            case 2:
                Check.Error("a text that does not compile, without a shader before it", "shader compile error");
                _ = Shader("never", "broken", 1);
                break;
            case 3:
                Check.Error("the same version stands for the same text", "shader compile error");
                _ = Shader("never", "1, 0, 0", 1);
                break;
            default:
                _ = Shader("never", "1, 0, 0", 2);
                Check.Pass();
                break;
        }
    }

    static string NameOf(TextureRead read, int x) =>
        BindingsTestUtil.Is(read.Pixels, x * 4, 255, 0, 0) ? "red"
        : BindingsTestUtil.Is(read.Pixels, x * 4, 0, 255, 0) ? "green"
        : BindingsTestUtil.Is(read.Pixels, x * 4, 0, 0, 255) ? "blue"
        : $"({read.Pixels.At(x * 4)}, {read.Pixels.At(x * 4 + 1)}, {read.Pixels.At(x * 4 + 2)})";
}
