// The game ../TestRelayout.cs opens in lider. Increases the count by 1 every frame and holds a Target.
using Lub;

class Game : IGame
{
    public int Count = 0;
    public Target? Seen = null;

    public void Init()
    {
        Seen = Target.Make();
    }

    public void Frame(float dt)
    {
        Count++;
    }
}
