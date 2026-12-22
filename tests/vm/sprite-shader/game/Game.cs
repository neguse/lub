// Two SpriteBatches with keys of their own have the same shaders and the same pipeline: the counts of LUB_GPU_STATS say so (../expect.txt).
using Lub;
using Lubx;

class Game : IGame
{
    SpriteBatch first = new SpriteBatch { Key = "first", LogicalW = 64, LogicalH = 64 };
    SpriteBatch second = new SpriteBatch { Key = "second", LogicalW = 64, LogicalH = 64 };
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        first.Begin();
        first.Rect(0, 0, 8, 8);
        first.Flush();
        second.Begin();
        second.Rect(8, 8, 8, 8);
        second.Flush();
        Gfx.EndPass();
        frame += 1;
        if (frame == 3) App.Quit();
    }
}
