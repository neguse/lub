// The app that ../game/Game.cs measures. It names the lines below by their numbers.
using Lub;
using Lubx;

class Child : IGame
{
    SpriteBatch batch = new SpriteBatch { Key = "alloc", LogicalW = 64, LogicalH = 64 };
    Text words = new Text { Key = "alloc_text", Path = "data/fonts/MPLUS1p-subset.ttf", Px = 16 };
    List<int> made = [];
    Color tint = new Color(1, 1, 1);
    Quat turn = Quat.Identity;
    Rect area = new Rect(0, 0, 0, 0);

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        // A letter is made when it is drawn for the first time
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        batch.Begin();
        made = [1];
        tint = new Color(1, 0.5f, 0.25f);
        words.Draw(batch, "abcdefghij", 0, 20, tint);
        words.Draw(batch, "klmnopqrst", 0, 40, tint);
        batch.Rect(0, 0, 4, 4, tint);
        batch.Rect(4, 0, 4, 4, tint);
        turn = Quat.FromAxisAngle(new Vec3(0, 1, 0), 1) * turn;
        area = new Rect(0, 0, 8, 8);
        batch.Flush();
        Gfx.EndPass();
    }
}
