// The uniforms of draws and dispatches are an error unless they exactly match the fields the shader declared.
// Checks a missing field, a name the shader does not have, and a different number of values, one per frame, and checks that matching draws and dispatches pass.
// A field name too long to fit in the reflection makes the shader compile fail with an error.
using Lub;

class TestUniformMatch : IGame
{
    const string Fs = """

        struct FsUniforms { float4 tint; float gain; };
        ConstantBuffer<FsUniforms> fu;
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return float4(fu.tint.rgb * fu.gain, 1.0); }
        """;

    // A 32-character field name (the limit is 31 characters)
    const string LongFs = """

        struct FsUniforms { float4 a_field_name_of_32_characters___; };
        ConstantBuffer<FsUniforms> fu;
        struct FSIn { float4 pos : SV_Position; };
        [shader("fragment")] float4 fs_main(FSIn i) : SV_Target { return fu.a_field_name_of_32_characters___; }
        """;

    int frame = 0;

    static List<Binding> Full()
    {
        List<Binding> b =
        [
            new Binding("cell", new Vec4(0, 0, 1, 1)),
            new Binding("tint", new Vec4(1, 0, 0, 1)),
            new Binding("gain", 1.0f),
        ];
        return b;
    }

    static void Draw(ShaderRef sh, List<Binding> b)
    {
        Gfx.BeginPass(new PassOptions { Target = BindingsTestUtil.Target("rt", 1, 1), ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 6, b, BindingsTestUtil.Flat());
        Gfx.EndPass();
    }

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var csFile = Io.LoadText("data/test_compute_uniform_block.cs.slang");
        if (csFile.Text is not { } cs)
            return;
        var sh = Gfx.UseShader("sh", BindingsTestUtil.Vs, Fs, 1);
        var shC = Gfx.UseComputeShader("cs", cs, csFile.Version);
        var buf = Gfx.UseBuffer("buf", [0f, 0, 0, 0, 0, 0, 0, 0], 1);
        frame++;
        switch (frame)
        {
            case 1:
                {
                    List<Binding> b = [new Binding("cell", new Vec4(0, 0, 1, 1))];
                    Check.Error("a draw without the fragment block must fail", "uniforms don't match shader 'sh': missing 'tint', 'gain'");
                    Draw(sh, b);
                    break;
                }
            case 2:
                {
                    var b = Full();
                    b.Add(new Binding("tnit", new Vec4(1, 0, 0, 1)));
                    b.Add(new Binding("unused", 1.0f));
                    Check.Error("a name the shader doesn't declare must fail", "uniforms don't match shader 'sh': not in the shader 'tnit', 'unused'");
                    Draw(sh, b);
                    break;
                }
            case 3:
                {
                    var b = Full();
                    BindingsTestUtil.Set(b, "tint", new Vec3(1, 0, 0));
                    BindingsTestUtil.Set(b, "gain", new Vec2(1, 1));
                    Check.Error("a value of the wrong size must fail", "uniforms don't match shader 'sh': values 'tint' has 3 (want 4), 'gain' has 2 (want 1)");
                    Draw(sh, b);
                    break;
                }
            case 4:
                {
                    List<Binding> b =
                    [
                        new Binding("cell", new Vec4(0, 0, 1, 1)),
                        new Binding("tint", new Vec3(1, 0, 0)),
                        new Binding("extra", 1.0f),
                    ];
                    Check.Error("every kind of mismatch is listed", "missing 'gain'; not in the shader 'extra'; values 'tint' has 3 (want 4)");
                    Draw(sh, b);
                    break;
                }
            case 5:
                {
                    Check.Error("a dispatch value of the wrong size must fail", "uniforms don't match shader 'cs': values 'value' has 2 (want 4)");
                    Gfx.Dispatch(shC, 1, 1, 1,
                        [
                            new Binding("out_buf", buf),
                            new Binding("value", new Vec2(0, 1)),
                        ]);
                    break;
                }
            case 6:
                Check.Error("a field name longer than the reflection holds must fail", "'a_field_name_of_32_characters___' in 'fu' is 32 characters; the limit is 31");
                _ = Gfx.UseShader("long", BindingsTestUtil.Vs, LongFs, 1);
                break;
            default:
                {
                    Draw(sh, Full());
                    Gfx.Dispatch(shC, 1, 1, 1,
                        [
                            new Binding("out_buf", buf),
                            new Binding("value", new Vec4(0, 1, 0, 1)),
                        ]);
                    BindingsTestUtil.EmptyMainPass();
                    Check.Pass();
                    break;
                }
        }
    }
}
