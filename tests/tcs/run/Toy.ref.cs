namespace Lub;

using TinySystem;

// A small engine for Engine.cs and Game.cs: something of every kind goes to C and comes back. Its C is engine.c, its .NET side is dotnet/Engine.cs.

interface IGame
{
    void Init();
    void Frame(float dt);
}

enum Side { Left, Right = 5, Up }
record struct Point(byte Small, double Y, bool IsOn);
record struct Named(string Name, Point At, Side Side);
record struct Ring(int Radius);
union Shape(Ring, Named, int, string, List<int>);

class Options
{
    public byte Width = 3;
    public string Title = "options";
    public List<Point> Points = [];
    public Point? At = null;
    public Options? Next = null;
    public Shape Shape = 1;
}

static partial class Engine
{
    public static partial void Reset();
    public static partial bool Not(bool one);
    public static partial byte NextByte(byte one);
    public static partial int NextInt(int one);
    public static partial long NextLong(long one);
    public static partial float HalfFloat(float one);
    public static partial double HalfDouble(double one);
    public static partial string Twice(string text);
    public static partial Side Other(Side side);
    public static partial Point Moved(Point point, int by);
    public static partial Named? NamedOrNull(string name, Point? at);
    public static partial string? TextOrNull(string? text);
    public static partial int? NumberOrNull(int? number);
    public static partial Shape Turned(Shape shape);
    public static partial List<Named> Many(int count, string name);
    public static partial int Sum(List<int> numbers);
    // Puts something else in the place of the last one.
    public static partial void PutSum(List<int> numbers);
    public static partial void PutNamed(List<Named> all, string name);
    public static partial Options Grown(Options options);
    public static partial Options? NewOrNull(bool isNew);
    // `one` runs `times` times, each time with what it gave before.
    public static partial int Apply(Func<int, int> one, int times);
    public static partial string Told(Func<Named, string?, string> tell, string? more);
    // What `make` makes comes to the front of `into`.
    public static partial void Run(Func<Point>? make, List<Point> into);
    // A bug in the engine.
    public static partial int Broken(string text);
    // How often this was called since the program began.
    public static partial int Runs();
}

// What a program holds without looking inside.
partial class Canvas
{
    public int Id = 0;
    public partial void Draw(string line, Side side);
    public partial int Lines();
}
