// The game ../TestInspectFit.cs opens in lider. Holds one value to show in the inspector.
using Lub;

static class Stage
{
    public static int ClearTicks = 4980;
}

class Game : IGame
{
    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Stage.ClearTicks = 4980;
    }
}
