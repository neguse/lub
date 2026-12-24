// The game ../TestRestart.cs opens in lider. Increases the count by 1 every frame, and ends by itself: its last frame is the one behind App.Quit.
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
        if (Count == 60)
            App.Quit();
    }
}
