// Each draw draws with its own state even when the backend reuses the pipeline, descriptor set, and uniforms of the previous draw.
// Each draw fills one pixel of a single-row target; R is determined by the texture, G and B by uniforms.
// - Alternates the texture A, B, A with the same pipeline.
// - Moves to a shader with a different layout and comes back.
// - Alternates between a shader with 1 uniform block and a shader with 2.
//   On D3D12 the texture table of the 1-block shader and the second uniform block of the 2-block shader land on the same root parameter, so if the previous table is assumed to be still set after switching root signatures, the uniform block is read instead of the texture.
// - Unbinds a texture.
//   The unbound slot is filled with the placeholder texture of the backend, whose value differs per backend (TestUnboundBindings), so it only checks that R is not the value of the previous draw's texture.
// - Repaints the same pixel with a different texture.
// - A draw that omits uniforms does not use the values of the previous draw and is an error.
// - Draws with the same pipeline and set across passes.
// - The shader has 2 uniform blocks in one stage; mixing them up shifts the pixel position or the color.
// - The first draw of the frame that is read uses the same uniforms as the last draw of the previous frame, and after it more uniforms are written than in the previous frame.
// Several frames are drawn before reading, so nothing is drawn unless binds are redone at the start of the frame.
using Lub;

class TestDrawStateReuse : IGame
{
    const int w = 16;
    const int readFrame = 3;

    int frames = 0;
    bool omitted = false;

    public void Init()
    {
    }

    static List<Binding> U(int x, float g, float b)
    {
        List<Binding> bindings =
        [
            new Binding("cell", new Vec4(x, 0, w, 1)),
            new Binding("tint", new Vec4(g / 255.0f, b / 255.0f, 0, 0)),
        ];
        return bindings;
    }

    static List<Binding> UWithTexture(TextureRef tex, int x, float g, float b)
    {
        var bindings = U(x, g, b);
        bindings.Add(new Binding("tex", tex));
        return bindings;
    }

    static List<Binding> One(TextureRef tex, int x)
    {
        List<Binding> bindings = [new Binding("tex", tex), new Binding("cell", new Vec4(x, 0, w, 1))];
        return bindings;
    }

    static void Expect(Bytes bytes, int x, int r, int g, int b)
    {
        var ar = bytes.At(x * 4);
        var ag = bytes.At(x * 4 + 1);
        var ab = bytes.At(x * 4 + 2);
        Check.That(ar == r && ag == g && ab == b,
            $"test_draw_state_reuse: pixel {x} is ({ar}, {ag}, {ab}), want ({r}, {g}, {b})");
    }

    static void ExpectUnbound(Bytes bytes, int x, int g, int b)
    {
        var ar = bytes.At(x * 4);
        var ag = bytes.At(x * 4 + 1);
        var ab = bytes.At(x * 4 + 2);
        Check.That(ar != 40 && ar != 80 && ag == g && ab == b,
            $"test_draw_state_reuse: pixel {x} is ({ar}, {ag}, {ab}), want (not 40 or 80, {g}, {b})");
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (omitted)
        {
            Check.Pass();
            return;
        }
        frames++;
        Check.That(frames < 300, "test_draw_state_reuse: readback never became ready");

        var vsFile = Io.LoadText("data/test_draw_state_reuse.vs.slang");
        var vsOrNull = vsFile.Text;
        var fsFile = Io.LoadText("data/test_draw_state_reuse.fs.slang");
        var fsOrNull = fsFile.Text;
        var vs2File = Io.LoadText("data/test_draw_state_reuse_other.vs.slang");
        var fs2File = Io.LoadText("data/test_draw_state_reuse_other.fs.slang");
        var fs3File = Io.LoadText("data/test_draw_state_reuse_tex.fs.slang");
        if (vsOrNull is not { } vs || fsOrNull is not { } fs || vs2File.Text is not { } vs2 || fs2File.Text is not { } fs2 || fs3File.Text is not { } fs3)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var other = Gfx.UseShader("other", vs2, fs2, vs2File.Version ^ fs2File.Version);
        var one = Gfx.UseShader("one", vs2, fs3, vs2File.Version ^ fs3File.Version);
        var opts = new DrawOptions { Depth = false, Cull = GfxCull.None };
        var otherOpts = new DrawOptions { Depth = false, Cull = GfxCull.None };
        var oneOpts = new DrawOptions { Depth = false, Cull = GfxCull.None };
        var texOpts = new TextureOptions { Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp };
        List<byte> pixels = [40, 0, 0, 255];
        var a = Gfx.UseTexture("a", 1, 1, GfxPixelFormat.Rgba8, pixels, 1, texOpts);
        List<byte> pixels2 = [80, 0, 0, 255];
        var c = Gfx.UseTexture("c", 1, 1, GfxPixelFormat.Rgba8, pixels2, 1, texOpts);
        var rt = Gfx.UseTextureEmpty("rt", w, 1, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });

        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 6, UWithTexture(a, 0, 1, 2), opts);
        Gfx.Draw(sh, 6, UWithTexture(c, 1, 3, 4), opts);
        Gfx.Draw(sh, 6, UWithTexture(a, 2, 5, 6), opts);
        var both = UWithTexture(c, 3, 7, 0);
        both.Add(new Binding("tex2", a));
        Gfx.Draw(other, 6, both, otherOpts);
        Gfx.Draw(sh, 6, UWithTexture(a, 4, 8, 9), opts);
        Gfx.Draw(sh, 6, U(5, 10, 11), opts);
        Gfx.Draw(sh, 6, UWithTexture(c, 6, 12, 13), opts);
        Gfx.Draw(sh, 6, UWithTexture(a, 6, 12, 13), opts);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = rt, Load = GfxLoadAction.Load });
        Gfx.Draw(sh, 6, UWithTexture(a, 7, 14, 15), opts);
        Gfx.Draw(one, 6, One(c, 8), oneOpts);
        Gfx.Draw(sh, 6, UWithTexture(a, 9, 16, 17), opts);
        Gfx.Draw(one, 6, One(c, 10), oneOpts);
        if (frames == readFrame)
        {
            Gfx.Draw(sh, 6, UWithTexture(c, 12, 20, 21), opts);
            Gfx.Draw(sh, 6, UWithTexture(a, 13, 22, 23), opts);
        }
        else
        {
            Gfx.Draw(sh, 6, UWithTexture(a, 0, 1, 2), opts);
        }
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (frames < readFrame)
            return;
        if (frames == readFrame) _ = Gfx.RequestRead("draw_state_reuse", rt, 1);
        if (Gfx.TakeRead("draw_state_reuse") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == w && read.Height == 1, "unexpected readback result");
        Expect(read.Pixels, 0, 40, 1, 2);
        Expect(read.Pixels, 1, 80, 3, 4);
        Expect(read.Pixels, 2, 40, 5, 6);
        Expect(read.Pixels, 3, 80, 40, 7);
        Expect(read.Pixels, 4, 40, 8, 9);
        ExpectUnbound(read.Pixels, 5, 10, 11);
        Expect(read.Pixels, 6, 40, 12, 13);
        Expect(read.Pixels, 7, 40, 14, 15);
        Expect(read.Pixels, 8, 80, 0, 0);
        Expect(read.Pixels, 9, 40, 16, 17);
        Expect(read.Pixels, 10, 80, 0, 0);
        Expect(read.Pixels, 11, 0, 0, 0);
        Expect(read.Pixels, 12, 80, 20, 21);
        Expect(read.Pixels, 13, 40, 22, 23);

        omitted = true;
        Gfx.BeginPass(new PassOptions { Target = rt, Load = GfxLoadAction.Load });
        Check.Error("a draw without the uniforms must fail", "missing 'cell', 'tint'");
        Gfx.Draw(sh, 6, [new Binding("tex", a)], opts);
    }
}
