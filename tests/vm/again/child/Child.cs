using Lub;

class Child : IGame
{
    int count = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        count = Next(count);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex });
        Gfx.EndPass();
    }

    static int Next(int x) => x;
}
