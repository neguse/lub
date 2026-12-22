// The game ../TestValues.cs opens in lider. Increases Count and Thing's A by 1 every frame. Does not change Score and Flag.
using Lub;

class Thing
{
    public int A = 5;
}

class Game : IGame
{
    public int Count = 0;
    public int Score = 0;
    public bool Flag = false;
    public Thing T = new Thing { };

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Count++;
        T.A++;
    }
}
