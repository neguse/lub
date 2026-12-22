// The game ../TestRestart.cs opens in lider. Increases the count by 1 every frame.
using Lub;

class Game : IGame
{
    public int Count = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Count++;
    }
}
