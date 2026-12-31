// The game that TestComplete opens. The lines that it types go where the empty line is.
using Lub;

class Game : IGame
{
    Bird bird = new Bird { };
    float gravity = 9.8f;
    int elseCount = 0;

    public void Init()
    {
        bird.Speed = 1;
        elseCount = 0;
    }

    public void Frame(float dt)
    {

    }
}
