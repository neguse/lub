// Throwaway. Sprites that show for 20 frames and are hidden for 130, again and again. In the hidden frames nothing declares what they are drawn with.
using Lub;
using Lubx;

class Hidden : IGame
{
    const int Shown = 20;
    const int Round = 150;

    SpriteBatch batch = new SpriteBatch { Key = "hidden/batch", LogicalW = 640, LogicalH = 360 };
    int frame = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        var isShown = frame % Round < Shown;
        frame++;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(0.1f, 0.1f, 0.2f) });
        if (isShown)
        {
            batch.Begin();
            for (var i = 0; i < 100; i++) batch.Rect(10 + i * 5, 50, 4, 40, new Color(1, 0.5f, 0));
            batch.Flush();
        }
        Gfx.EndPass();
    }
}
