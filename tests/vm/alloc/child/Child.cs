// The app that ../game/Game.cs measures. It names the lines below by their numbers.
using Lub;
using Lubx;

class Child : IGame
{
    SpriteBatch batch = new SpriteBatch { Key = "alloc", LogicalW = 64, LogicalH = 64 };
    Text? text = null;
    List<int> made = [];
    Color tint = new Color(1, 1, 1);
    Quat turn = Quat.Identity;
    Rect area = new Rect(0, 0, 0, 0);

    public void Init()
    {
        text = Text.Make("alloc_text", "data/fonts/MPLUS1p-subset.ttf", 16);
    }

    public void Frame(float dt)
    {
        if (text is not { } words) return;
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
