// A crash in another thread is none of the call of the game that runs meanwhile, and lub does not say so (../expect-crash.txt).
using Lub;

class Game : IGame
{
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        frame += 1;
        if (frame == 3) Crash.Elsewhere();
    }
}
