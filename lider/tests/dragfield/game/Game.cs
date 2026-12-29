// The game ../TestDragField.cs opens in lider. It moves its mover and burns its fuel in every frame.
using Lub;

class Game : IGame
{
    public Mover Mover = new Mover { };
    public List<Twin> Twins = [new Twin { }, new Twin { }];

    public void Init()
    {
    }

    public void Frame(float dt)
    {
        Mover.At += new Vec3(1, 0, 0);
        Mover.Fuel -= 1;
    }
}
