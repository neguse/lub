// Shaders that declare textures and samplers without LUB_TEXTURE2D.
// 1. A shader that writes `Texture2D left; SamplerState left_sampler; ...` with the declarations out of order,
//    and also has a lut read only with Load, produces the same image as LUB_TEXTURE2D, and so does one with Sampler2D.
//    left is a REPEAT and right a CLAMP 2x1 texture, and if each texture samples with its own sampler,
//    the 2x1 target becomes (texel 0 of left, texel 1 of right).
// 2. A shader that shares one sampler between 2 textures, and a shader that uses a sampler without
//    a paired texture, produce a shader compile error instead of crashing at draw time,
//    and the error points to LUB_TEXTURE2D.
using Lub;

class TestSeparateSampler : IGame
{
    static readonly List<byte> left = [255, 0, 0, 255, 0, 255, 0, 255];
    static readonly List<byte> right = [0, 0, 255, 255, 255, 255, 0, 255];
    static readonly List<int> want = [255, 0, 0, 255, 255, 255, 0, 255];
    static readonly List<byte> white = [255, 255, 255, 255];
    static readonly List<Vec4> ones = [new Vec4(1, 1, 1, 1)];

    static readonly List<string> names = ["separate", "combined", "macro"];
    List<string> rbs = [];
    List<bool> requested = Lists.Repeat(false, 3);
    List<bool> got = Lists.Repeat(false, 3);
    int frames = 0;
    bool compared = false;
    int errStep = 0;

    public void Init()
    {
        for (var i = 0; i < names.Count; i++)
            rbs.Add(names[i]);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_separate_sampler: read_texture never became ready");
        var vsOrNull = Io.LoadText("data/test_separate_sampler.vs.slang").Text;
        var sharedFsOrNull = Io.LoadText("data/test_separate_sampler_shared.fs.slang").Text;
        var extraFsOrNull = Io.LoadText("data/test_separate_sampler_extra.fs.slang").Text;
        var separateFsOrNull = Io.LoadText("data/test_separate_sampler.fs.slang").Text;
        var combinedFsOrNull = Io.LoadText("data/test_separate_sampler_combined.fs.slang").Text;
        var macroFsOrNull = Io.LoadText("data/test_separate_sampler_macro.fs.slang").Text;
        if (vsOrNull is not { } vs || separateFsOrNull is not { } separateFs || combinedFsOrNull is not { } combinedFs || macroFsOrNull is not { } macroFs || sharedFsOrNull is not { } sharedFs || extraFsOrNull is not { } extraFs)
            return;

        if (compared)
        {
            // One expected error per callback.
            // Advance the stage and check them one by one
            var s = errStep;
            errStep++;
            if (s == 0) { Check.Error("shared", "second"); _ = Gfx.UseShader("shared", vs, sharedFs); }
            else if (s == 1) { Check.Error("shared", "shared"); _ = Gfx.UseShader("shared", vs, sharedFs); }
            else if (s == 2) { Check.Error("shared", "LUB_TEXTURE2D"); _ = Gfx.UseShader("shared", vs, sharedFs); }
            else if (s == 3) { Check.Error("extra", "extra"); _ = Gfx.UseShader("extra", vs, extraFs); }
            else if (s == 4) { Check.Error("extra", "LUB_TEXTURE2D"); _ = Gfx.UseShader("extra", vs, extraFs); }
            else Check.Pass();
            return;
        }

        List<ShaderRef> shaders = [Gfx.UseShader("separate", vs, separateFs), Gfx.UseShader("combined", vs, combinedFs), Gfx.UseShader("macro", vs, macroFs)];
        var leftTex = Gfx.UseTexture("left", 2, 1, GfxPixelFormat.Rgba8, left, 1,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Repeat });
        var rightTex = Gfx.UseTexture("right", 2, 1, GfxPixelFormat.Rgba8, right, 1,
            new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });
        var lut = Gfx.UseTexture("lut", 1, 1, GfxPixelFormat.Rgba8, white, 1, new TextureOptions { });
        var tints = Gfx.UseBuffer("tints", ones, 1);

        var pending = 0;
        for (var i = 0; i < names.Count; i++)
        {
            var rt = Gfx.UseTextureEmpty($"{names[i]}_rt", 2, 1, GfxPixelFormat.Rgba8,
                new TextureOptions { Target = true, Filter = GfxFilter.Nearest });
            Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0.0f, 0.0f, 0.0f) });
            Gfx.Draw(shaders[i], 3,
                [
                    new Binding("left", leftTex),
                    new Binding("right", rightTex),
                    new Binding("lut", lut),
                    new Binding("tints", tints),
                ],
                new DrawOptions { Depth = false, Cull = GfxCull.None });
            Gfx.EndPass();

            if (!got[i])
            {
                // Queue a readback the first time, then poll until the result arrives
                int? reqOrNull = requested[i] ? null : 1;
                requested[i] = true;
                if (reqOrNull is { } req) Gfx.RequestRead(rbs[i], rt, req);
                if (Gfx.TakeRead(rbs[i]) is { } read)
                {
                    Check.That(read.Width == 2 && read.Height == 1 && read.Format == GfxPixelFormat.Rgba8 && read.Stride == 8,
                        $"{names[i]}: unexpected readback shape");
                    // bytes cannot be kept across frames, so compare them here
                    for (var j = 0; j < 8; j++)
                    {
                        var g = read.Pixels.At(j);
                        Check.That(Math.Abs(g - want[j]) <= 1, $"{names[i]}: byte {j + 1}: got {g}, want {want[j]}");
                    }
                    got[i] = true;
                }
                else
                {
                    pending++;
                }
            }
        }

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.0f, 0.0f, 0.0f) });
        Gfx.EndPass();
        if (pending > 0)
            return;
        compared = true;
    }
}
