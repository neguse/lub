// The limit for a single call of FrameData is 128 MiB; it draws up to the limit and stops with an error beyond it.
using Lub;

class TestFrameBufferLimit : IGame
{
    const int MaxFloats = 128 * 1024 * 1024 / 4;
    List<float> data = [];
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
        data = Lists.Repeat(0.0f, MaxFloats);
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        var vsFile = Io.LoadText("data/test_buffer_recording_order.vs.slang");
        var fsFile = Io.LoadText("data/test_buffer_recording_order.fs.slang");
        if (vsFile.Text is not { } vs || fsFile.Text is not { } fs)
            return;
        var sh = Gfx.UseShader("sh", vs, fs, vsFile.Version ^ fsFile.Version);
        frame++;
        if (frame == 1)
        {
            var col = Gfx.FrameData(data);
            Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
            Gfx.Draw(sh, 6, [new Binding("col", col), new Binding("side", new Vec4(0, 0, 0, 0))],
                new DrawOptions { Depth = false, Cull = GfxCull.None });
            Gfx.EndPass();
        }
        else if (frame == 2)
        {
            for (var i = 0; i < 4; i++) data.Add(0);
            Check.Error("a range over the limit must fail", "over the limit");
            _ = Gfx.FrameData(data);
        }
        else
        {
            Check.Pass();
        }
    }
}
