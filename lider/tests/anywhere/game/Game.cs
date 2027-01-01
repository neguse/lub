// The game ../TestPick.cs opens in lider. Draws one board in the center of the screen.
// The board is drawn by a Quad instance (Shown) in its own Draw.
// ../TestPick.cs's DrawLine looks at the line number of Gpu.Draw, so keep it in sync if you add lines.
using Lub;

// One board. Drawn by its own Draw
class Quad
{
    public void Draw()
    {
        Gpu.Draw(6, (i, k) => Square(i), color => color, new DrawOptions { Cull = GfxCull.None });
    }

    // The square is in the middle, and half as wide and high as the screen
    static Corner<Color> Square(int i) =>
        new Corner<Color>(new Vec4(i == 1 || i == 3 || i == 4 ? 0.5f : -0.5f, i == 2 || i == 4 || i == 5 ? 0.5f : -0.5f, 0.5f, 1), new Color(1, 0.8f, 0.2f));
}

class Game : IGame
{
    Quad Shown = new Quad { };

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Shown.Draw();
        Gfx.EndPass();
    }
}
