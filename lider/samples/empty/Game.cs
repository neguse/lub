using Lub;

class Game : IGame
{
    public void Init() { }

    public void Frame(float dt)
    {
        Gfx.BeginPass(
            new PassOptions {
                Target = Gfx.MainTex,
                ClearColor = new Color(0.1f, 0.12f, 0.18f),
            }
        );
        Gfx.EndPass();
    }
}
