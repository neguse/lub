// An initial value of the game itself stops: the game has neither Init nor a frame.
using Toy;

namespace StopsUnmade;

record struct Size(int Width);

static class Zero
{
    public static readonly Size Nothing = new Size(0);
}

class Game : IGame
{
    int frames = 0;
    int tiles = 100 / Zero.Nothing.Width;

    public void Init()
    {
        Console.WriteLine("never here");
    }

    public void Frame(float dt)
    {
        frames++;
        Console.WriteLine($"nor here {frames} {tiles}");
    }
}
