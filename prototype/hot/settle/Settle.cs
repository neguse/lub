// Throwaway. A save that moves the statics and also changes what a lambda keeps.
using Lub;

record struct Pair(int A);

static class Table
{
    public static Pair First = new Pair(1);
    public static int Second = 2;
}

class Settle : IGame
{
    int frame = 0;

    public void Init() { }

    static int Ask(Func<int, int> f) => f(10);

    public void Frame(float dt)
    {
        frame++;
        var x = frame;
        var y = frame * 100;
        Console.WriteLine($"frame {frame}: {Ask(i => i + x)} {Table.First.A} {Table.Second} {y > 0} {Math.Sin(x)}");
    }
}
