// The game ../TestDragColor.cs opens in lider.
using Lub;

class Game : IGame
{
    public Bird Bird = new Bird { };
    public Color Sky = Bird.Sky;

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Sky = Bird.Sky;
    }
}
