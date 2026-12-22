// The app that ../game/Game.cs opens. Its object can not be made, until Game.cs corrects the size of the board.
using Lub;

class Child : IGame
{
    List<int> board = Lists.Repeat(7, Board.Width);
    int frames = 0;

    public void Init()
    {
        Console.WriteLine($"the child begins with {board.Count} fields");
    }

    public void Frame(float dt)
    {
        frames += 1;
        Console.WriteLine($"the child has frame {frames}");
    }
}

static class Board
{
    public const int Width = -1;
}
