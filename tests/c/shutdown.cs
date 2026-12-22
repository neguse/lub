// The game of the test web-tcs.shutdown (tests/lub-test): the page unloads its player (Module._lub_player_shutdown), and the test reads these lines.
using Lub;

class ShutdownTest : IGame
{
    int frames = 0;

    public void Init() { }

    public void Frame(float dt)
    {
        if (App.Quitting())
        {
            Console.WriteLine($"quit after {frames} frames");
            return;
        }
        frames += 1;
        Console.WriteLine($"frame {frames}");
    }
}
