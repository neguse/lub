// The game ../TestProfile.cs opens in lider. Every frame it repeats additions, makes an array and puts it in a field (Game.keep), and emits two draws in a pass to MainTex.
// ../TestProfile.cs has the line numbers, so change them there if you add lines.
using Lub;

class Game : IGame
{
    List<int>? keep = null;
    int sum = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        for (int i = 0; i < 200000; i++)
            sum += i;
        keep = Lists.Repeat(0, 1000);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gpu.Draw(6, (i, k) => Everywhere(i), color => color, new DrawOptions { Cull = GfxCull.None });
        Gpu.Draw(6, (i, k) => Everywhere(i), color => color, new DrawOptions { Cull = GfxCull.None });
        Gfx.EndPass();
    }

    static Corner<Color> Everywhere(int i) =>
        new Corner<Color>(new Vec4(i == 1 || i == 3 || i == 4 ? 1 : -1, i == 2 || i == 4 || i == 5 ? 1 : -1, 0.5f, 1), new Color(0.1f, 0.1f, 0.1f));
}
