// A Flush of a bucket that exceeds the FrameBuffer limit stops with an error instead of silently not drawing.
// The next frame draws normally.
using Lub;
using Lubx;

class TestSpriteBatchLimit : IGame
{
    const int OverLimit = 128 * 1024 * 1024 / (SpriteBatch.InstanceStride * 4) + 1;
    SpriteBatch batch = new SpriteBatch { Key = "limit", LogicalW = 64, LogicalH = 64 };
    int step = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        if (Check.Over()) return;
        step++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0, 0, 0) });
        batch.Begin();
        var sprites = step == 1 ? OverLimit : 4;
        for (var i = 0; i < sprites; i++)
            batch.Rect(0, 0, 1, 1);
        if (step == 1)
            Check.Error("a bucket over the limit must fail", "over the limit");
        batch.Flush();
        Gfx.EndPass();
        if (step == 2)
            Check.Pass();
    }
}
