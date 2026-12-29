// The game ../TestDragHandles.cs opens in lider.
using Lub;

class Game : IGame
{
    public Boat Boat = new Boat { };
    public Quat Heel = new Quat(0, 0, 0, 1);

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Heel = Boat.Heel();
    }
}
