// The game ../TestRelayout.cs opens in lider. Increases the count by 1 every frame and reads the value of Target.cs.
using Lub;

class Game : IGame
{
    public int Count = 0;
    public int Seen = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Count++;
        Seen = Target.Value;
    }
}
