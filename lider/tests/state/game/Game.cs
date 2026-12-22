// The game ../TestState.cs opens in lider. Increases the count by 1 every frame, and also increases the value of Thing (Target.cs) by 1.
using Lub;

class Game : IGame
{
    public int Count = 0;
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
