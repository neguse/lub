// The game ../TestWhatis.cs opens in lider. Draws one square in the center of the screen.
using Lub;

class Game : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Quad();
        Gfx.EndPass();
    }

    static void Quad()
    {
        Gpu.Draw(6, (i, k) => Square(i), color => color, new DrawOptions { Cull = GfxCull.None });
    }

    // The square is in the middle, and half as wide and high as the screen
    static Corner<Color> Square(int i) =>
        new Corner<Color>(new Vec4(i == 1 || i == 3 || i == 4 ? 0.5f : -0.5f, i == 2 || i == 4 || i == 5 ? 0.5f : -0.5f, 0.5f, 1), new Color(1, 0.8f, 0.2f));
}
