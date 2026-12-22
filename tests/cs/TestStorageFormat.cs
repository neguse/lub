// The format of a storage texture written by compute is determined by the [format] of the shader, or if there is none, by the element type (float4 = rgba32f, float = r32f).
// Each case writes a value that only that format can represent to a 1x1 texture, samples that value, and draws the verdict in its own column of rt.
// 40001 is rounded by a 16-bit float, and 1.5 does not fit in rgba8.
// A dispatch where the formats of the texture and the shader differ is an error.
using Lub;

class TestStorageFormat : IGame
{
    const string float4Decl = "RWTexture2D<float4> dst";
    const string float4Value = "float4(40001.0, 0.0, 0.0, 1.0)";

    List<StorageFormatCase> cases = [
        new StorageFormatCase
        {
            Decl = float4Decl,
            Format = GfxPixelFormat.Rgba32f,
            Value = float4Value,
            Expect = 40001,
            Tolerance = 0.25f,
        },
        new StorageFormatCase
        {
            Decl = "RWTexture2D<float> dst",
            Format = GfxPixelFormat.R32f,
            Value = "40001.0",
            Expect = 40001,
            Tolerance = 0.25f,
        },
        new StorageFormatCase
        {
            Decl = "[format(\"rgba32f\")] RWTexture2D<float4> dst",
            Format = GfxPixelFormat.Rgba32f,
            Value = float4Value,
            Expect = 40001,
            Tolerance = 0.25f,
        },
        new StorageFormatCase
        {
            Decl = "[format(\"rgba16f\")] RWTexture2D<float4> dst",
            Format = GfxPixelFormat.Rgba16f,
            Value = "float4(1.5, 0.0, 0.0, 1.0)",
            Expect = 1.5f,
            Tolerance = 0.01f,
        },
        new StorageFormatCase
        {
            Decl = "[format(\"rgba8\")] RWTexture2D<float4> dst",
            Format = GfxPixelFormat.Rgba8,
            Value = "float4(0.5, 0.0, 0.0, 1.0)",
            Expect = 0.5f,
            Tolerance = 0.01f,
        },
    ];

    int frames = 0;
    bool verified = false;
    bool mismatchTried = false;

    public void Init()
    {
    }

    static string Compute(string decl, string value)
    {
        return $"{decl};\n[shader(\"compute\")][numthreads(1, 1, 1)] void cs_main(uint3 tid : SV_DispatchThreadID) {{\n  dst[tid.xy] = {value};\n}}\n";
    }

    TextureOptions storageOpts = new TextureOptions { Storage = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_storage_format: readback never became ready");

        var vsFile = Io.LoadText("data/test_storage_preserve.vs.slang");
        var fsFile = Io.LoadText("data/test_storage_format.fs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs)
        {
            frames--;
            return;
        }

        if (verified)
        {
            var sh = Gfx.UseComputeShader("mismatch_cs", Compute(float4Decl, float4Value), 1);
            var tex = Gfx.UseTextureEmpty("mismatch", 1, 1, GfxPixelFormat.Rgba16f, storageOpts);
            if (mismatchTried)
            {
                Check.Pass();
                return;
            }
            mismatchTried = true;
            Check.Error("rgba16f texture for a float4 storage texture", "is rgba16f");
            Gfx.Dispatch(sh, 1, 1, 1, [new Binding("dst", tex)]);
            return;
        }

        var rt = Gfx.UseTextureEmpty("rt", cases.Count, 1, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var shR = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);

        if (frames == 1)
        {
            Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
            Gfx.EndPass();
            for (var i = 0; i < cases.Count; i++)
            {
                var c = cases[i];
                var cs = Gfx.UseComputeShader($"cs{i}", Compute(c.Decl, c.Value), 1);
                var tex = Gfx.UseTextureEmpty($"tex{i}", 1, 1, c.Format, storageOpts);
                Gfx.Dispatch(cs, 1, 1, 1, [new Binding("dst", tex)]);
                Gfx.BeginPass(new PassOptions { Target = rt, Load = GfxLoadAction.Load });
                Gfx.Draw(shR, 3,
                    [
                        new Binding("tex", tex),
                        new Binding("col", new Vec4(i, 0, 0, 0)),
                        new Binding("expect", new Vec4(c.Expect, c.Tolerance, 0, 0)),
                    ],
                    new DrawOptions { Depth = false, Cull = GfxCull.None });
                Gfx.EndPass();
            }
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (frames == 1) _ = Gfx.RequestRead("storage_format", rt, 1);
        if (Gfx.TakeRead("storage_format") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == cases.Count && read.Height == 1, "test_storage_format: unexpected readback result");
        List<string> bad = [];
        for (var x = 0; x < cases.Count; x++)
        {
            if (read.Pixels.At(x * 4) != 255)
                bad.Add($"{cases[x].Decl} wrote a different value (R {read.Pixels.At(x * 4)})");
        }
        Check.That(bad.Count == 0, $"test_storage_format: {bad.Join("; ")}");
        verified = true;
    }
}

class StorageFormatCase
{
    public required string Decl;
    public required GfxPixelFormat Format;
    public required string Value;
    public required float Expect;
    public required float Tolerance;
}
