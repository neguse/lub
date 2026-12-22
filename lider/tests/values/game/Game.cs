// The game ../TestValues.cs opens in lider. Increases Count and Thing's A by 1 every frame. Does not change Score and Flag itself.
using Lub;

class Thing
{
    public int A = 5;
}

class Game : IGame
{
    public int Count = 0;
    public const int Score = 0;
    public const bool Flag = false;
    public Thing T = new Thing { };

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Count++;
        T.A++;
        // An unread static does not go into the module
        if (Flag && Score < 0)
            Count = 0;
    }
}
