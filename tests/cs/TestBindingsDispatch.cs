// Gfx.Dispatch with one list that is cleared and filled again.
// Uses the same shader as TestComputeUniformBlock.
// Expected: the center pixel is (128, 128, 255).
using Lub;

class TestBindingsDispatch : IGame
{
    List<Binding> kept = [];
    int frames = 0;
    bool requested = false;

    static readonly List<float> zeros = [0, 0, 0, 0, 0, 0, 0, 0];

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        frames++;
        Check.That(frames < 300, "test_bindings_dispatch: readback never became ready");

        var csFile = Io.LoadText("data/test_compute_uniform_block.cs.slang");
        var vsFile = Io.LoadText("data/test_compute_uniform_block.vs.slang");
        var fsFile = Io.LoadText("data/test_compute_uniform_block.fs.slang");
        if (csFile.Text is not { } cs || vsFile.Text is not { } vs || fsFile.Text is not { } fs)
            return;
        var shC = Gfx.UseComputeShader("cs", cs, csFile.Version);
        var shR = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        var mark = Gfx.UseBuffer("mark", zeros, 1);
        var val = Gfx.UseBuffer("val", zeros, 1);
        var rt = BindingsTestUtil.Target("rt", 4, 4);

        kept.Clear();
        kept.Add(new Binding("out_buf", mark));
        kept.Add(new Binding("value", new Vec4(0, 0, 0, 0)));
        Gfx.Dispatch(shC, 2, 1, 1, kept);
        kept.Clear();
        kept.Add(new Binding("out_buf", val));
        kept.Add(new Binding("value", new Vec4(0, 0.5f, 1, 0)));
        Gfx.Dispatch(shC, 1, 1, 1, kept);

        kept.Clear();
        kept.Add(new Binding("mark", mark));
        kept.Add(new Binding("val", val));
        Gfx.BeginPass(new PassOptions { Target = rt, ClearColor = new Color(0, 0, 0) });
        Gfx.Draw(shR, 6, kept, BindingsTestUtil.Flat());
        Gfx.EndPass();
        BindingsTestUtil.EmptyMainPass();

        if (!requested) _ = Gfx.RequestRead("bindings_dispatch", rt, 1);
        requested = true;
        if (Gfx.TakeRead("bindings_dispatch") is not { } read) return;
        var bytes = read.Pixels;
        var off = 2 * read.Stride + 2 * 4;
        Check.That(Math.Abs(bytes.At(off) - 128) <= 3 && Math.Abs(bytes.At(off + 1) - 128) <= 3 && Math.Abs(bytes.At(off + 2) - 255) <= 3,
            $"test_bindings_dispatch: pixel ({bytes.At(off)}, {bytes.At(off + 1)}, {bytes.At(off + 2)}), want (128, 128, 255)");
        Check.Pass();
    }
}
