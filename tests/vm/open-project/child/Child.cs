// The app that ../game/Game.cs opens. It draws a color of its own, and the frames it has counted in blue.
using Lub;

class Child : IGame
{
    int frame = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        frame += 1;
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, ClearColor = new Color(1, 0, frame / 255.0f) });
        Gfx.EndPass();
    }
}
