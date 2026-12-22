// Passing 0 or less as the instances of Draw skips the draw itself (as the stub describes).
// With 1 it draws.
// Draws into a render target and reads it back to check.
// Draws one case per frame, queues a readback, and polls until the result arrives.
using Lub;

class TestInstanceCountZero : IGame
{
    static readonly List<int> counts = [0, -3, 1];
    static readonly List<int> wantR = [255, 255, 0];
    static readonly List<int> wantG = [0, 0, 255];
    static readonly List<string> whats = [
        "instance_count = 0 must not draw",
        "instance_count < 0 must not draw",
        "instance_count = 1 must draw",
    ];

    int stage = 1;
    bool requested = false;
    int frames = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        if (stage > counts.Count)
        {
            Check.Pass();
            return;
        }
        frames++;
        Check.That(frames < 300, $"readback {stage} never became ready");
        var vsFile = Io.LoadText("data/test_instance_count_zero.vs.slang");
        var vs = vsFile.Text;
        var fsFile = Io.LoadText("data/test_instance_count_zero.fs.slang");
        var fs = fsFile.Text;
        Check.That(vs != null && fs != null, "shader source missing");
        var s = Gfx.UseShader("ic_sh", vs ?? throw new Exception("no vs"), fs ?? throw new Exception("no fs"), vsFile.Version ^ fsFile.Version);
        // A triangle that covers the whole screen
        var verts = Gfx.UseBuffer("ic_vb", [-1f, -1, 3, -1, -1, 3], 1);

        int ci = stage - 1;
        var tex = Gfx.UseTextureEmpty("ic_rt", 4, 4, GfxPixelFormat.Rgba8, new TextureOptions { Target = true });
        Gfx.BeginPass(new PassOptions { Target = tex, ClearColor = new Color(1.0f, 0.0f, 0.0f) });
        Gfx.Draw(s, 3, [new Binding("verts", verts)], new DrawOptions { Cull = GfxCull.None }, counts[ci]);
        Gfx.EndPass();

        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        Gfx.EndPass();

        if (!requested) _ = Gfx.RequestRead("test", tex, stage);
        var readOrNull = Gfx.TakeRead("test");
        requested = true;
        if (readOrNull is not { } read)
            return;
        Check.That(read.Id == stage, $"readback id {read.Id}, want {stage}");
        Check.That(read.Width == 4 && read.Height == 4 && read.Format == GfxPixelFormat.Rgba8, "unexpected readback shape");
        int o = 1 * read.Stride + 1 * 4;
        int r = read.Pixels.At(o);
        int g = read.Pixels.At(o + 1);
        int b = read.Pixels.At(o + 2);
        int a = read.Pixels.At(o + 3);
        Check.That(r == wantR[ci] && g == wantG[ci] && b == 0 && a == 255, $"{whats[ci]} (got {r},{g},{b},{a})");
        stage++;
        requested = false;
    }
}
