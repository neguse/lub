// Expressions that Slang has to translate with care give the same values on every backend.
// Members of a StructuredBuffer element are used in an expression without a local variable first (the vertex shader places the triangle with them too), and the sign of a whole vector sum is turned.
// The shader draws with R = 1 if the buffer members give the right values and G = 1 if the negated sums do, and the test reads it back and checks both.
using Lub;

record struct TestShaderExpressionsVertex(Vec3 Pos, float Pad, Vec3 Nrm, float Pad2);

class TestShaderExpressions : IGame
{
    static readonly List<TestShaderExpressionsVertex> vertices =
    [
        new TestShaderExpressionsVertex(new Vec3(-1, -1, 0), 0, new Vec3(0.25f, 0.5f, 1), 0),
        new TestShaderExpressionsVertex(new Vec3(3, -1, 0), 0, new Vec3(0.5f, 1, 0.25f), 0),
        new TestShaderExpressionsVertex(new Vec3(-1, 3, 0), 0, new Vec3(1, 0.25f, 0.5f), 0),
    ];

    int frames = 0;
    bool requested = false;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_shader_expressions: readback never became ready");
        var vsOrNull = Io.LoadText("data/test_shader_expressions.vs.slang").Text;
        var fsOrNull = Io.LoadText("data/test_shader_expressions.fs.slang").Text;
        if (vsOrNull is not { } vs || fsOrNull is not { } fs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs);
        var verts = Gfx.UseBuffer("verts", vertices, 1);
        var rt = Gfx.UseTextureEmpty("rt", 2, 2, GfxPixelFormat.Rgba8,
            new TextureOptions { Target = true, Filter = GfxFilter.Nearest, Wrap = GfxWrap.Clamp });

        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(sh, 3, [new Binding("verts", verts)], new DrawOptions { Depth = false, Cull = GfxCull.None });
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (!requested) Gfx.RequestRead("expressions", rt, 1);
        requested = true;
        if (Gfx.TakeRead("expressions") is not { } read)
            return;
        Check.That(read.Id == 1 && read.Width == 2 && read.Height == 2, "unexpected readback result");
        var off = 1 * read.Stride + 1 * 4;
        var r = read.Pixels.At(off);
        var g = read.Pixels.At(off + 1);
        Check.That(r > 247, $"members of a buffer element: the expression gave other values (R {r})");
        Check.That(g > 247, $"negated sums: the expression gave other values (G {g})");
        Check.Pass();
    }
}
