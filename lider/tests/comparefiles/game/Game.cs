// The game ../TestCompareFiles.cs opens in lider. Increases the count by Speed.Of() every frame.
using Lub;

class Game : IGame
{
    public int Count = 0;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Count += Speed.Of();
    }
}
