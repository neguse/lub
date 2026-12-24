// An initial value stops: the program ends before it begins, whether something uses the value or not.
namespace StopsEarly;

record struct Size(int Width);

static class Zero
{
    public static readonly Size Nothing = new Size(0);
}

static class Unused
{
    static int tiles = 100 / Zero.Nothing.Width;
    public static int Twice(int n) => n * 2;
}

static class Program
{
    static void Main()
    {
        Console.WriteLine($"never here {Unused.Twice(3)}");
    }
}
