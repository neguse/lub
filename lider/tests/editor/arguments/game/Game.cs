// The game that TestArguments opens. The lines that it types go where the empty line is.
using Lub;

class Game : IGame
{
    int count = 0;

    public void Init()
    {
        Board.Clear();
        count = 0;
    }

    public void Frame(float dt)
    {

    }
}
