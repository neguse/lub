// ../game/Game.cs gives the class other names.
using Lub;

class Child : IGame
{
    int frames = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        frames += 1;
    }
}
