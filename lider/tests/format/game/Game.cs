// The game ../TestFormat.cs opens in lider. It shows the number of Target.cs.
using Lub;

class Game : IGame
{
    public int Number = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Number = Target.Number();
    }
}
