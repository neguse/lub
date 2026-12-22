// When the process crashes, lub says what the game was doing and where: each function with its line, from the inside out (../expect-crash.txt).
using Lub;

class Game : IGame
{
    int frame = 0;

    public void Init()
    {
        App.Config(new ConfigOptions { Width = 64, Height = 64 });
    }

    public void Frame(float dt)
    {
        frame += 1;
        if (frame == 3) Fall(frame);
    }

    static void Fall(int depth)
    {
        if (depth > 0) Fall(depth - 1);
        else Crash.Now();
    }
}
