using Lub;

class Game : IGame
{
    int frame = 0;

    public void Init() { }

    static int Ask(Func<int, int> f) => f(10);

    public void Frame(float dt)
    {
        frame++;
        var x = frame;
        var y = frame * 100;
        Console.WriteLine($"{Ask(i => i + x)} {y} {Math.Sin(x)}");
    }
}
