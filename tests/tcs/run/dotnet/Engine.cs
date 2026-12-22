// Not TinyC#: what engine.c does, for .NET.
namespace Toy;

static partial class Engine
{
    internal static int Lines = 0;
    static int runs = 0;

    public static partial void Reset() => Lines = 0;
    public static partial bool Not(bool one) => !one;
    public static partial byte NextByte(byte one) => (byte)(one + 1);
    public static partial int NextInt(int one) => one + 1;
    public static partial long NextLong(long one) => one + 1;
    public static partial float HalfFloat(float one) => one / 2;
    public static partial double HalfDouble(double one) => one / 2;
    public static partial string Twice(string text) => $"{text}{text}";
    public static partial Side Other(Side side) => side == Side.Up ? Side.Left : Side.Up;
    public static partial Point Moved(Point point, int by) => new((byte)(point.Small + by), point.Y + by, !point.IsOn);
    public static partial Named? NamedOrNull(string name, Point? at) =>
        name == "" ? null : new Named(name, at ?? new Point(0, 0, false), at == null ? Side.Left : Side.Right);
    public static partial string? TextOrNull(string? text) => text == null ? "it was null" : null;
    public static partial int? NumberOrNull(int? number) => number == null ? -1 : null;

    public static partial Shape Turned(Shape shape) => shape switch
    {
        Ring ring => new List<int> { ring.Radius, ring.Radius + 1 },
        Named named => named with { Name = Twice(named.Name) },
        int number => -number,
        string text => Twice(text),
        List<int> numbers => new Ring(numbers.Count),
    };

    public static partial List<Named> Many(int count, string name)
    {
        List<Named> all = [];
        for (var i = 0; i < count; i++) all.Add(new Named(i % 2 != 0 ? Twice(name) : name, new Point((byte)i, i * 0.5, true), i % 2 != 0 ? Side.Right : Side.Up));
        return all;
    }

    public static partial int Sum(List<int> numbers)
    {
        var all = 0;
        foreach (var number in numbers) all += number;
        return all;
    }

    public static partial void PutSum(List<int> numbers) => numbers[numbers.Count - 1] = Sum(numbers);
    public static partial void PutNamed(List<Named> all, string name) => all[all.Count - 1] = all[all.Count - 1] with { Name = Twice(name) };

    public static partial Options Grown(Options options)
    {
        options.Width++;
        options.Title = "grown";
        List<Point> points = [];
        foreach (var point in options.Points) points.Add(point with { IsOn = true });
        options.Points = points;
        options.At = points[0];
        options.Next = new Options { Width = options.Width, Title = "next", Points = points, At = options.At, Shape = options.Shape };
        options.Shape = new Named("of the engine", new Point(1, 2, true), Side.Up);
        return options;
    }

    public static partial Options? NewOrNull(bool isNew) => isNew ? new Options { Width = 200, Title = "made", Shape = 11 } : null;

    public static partial int Apply(Func<int, int> one, int times)
    {
        var value = times;
        for (var i = 0; i < times; i++) value = one(value);
        return value;
    }

    public static partial string Told(Func<Named, string?, string> tell, string? more) => tell(new Named("told", new Point(1, 2.5, false), Side.Right), more);

    public static partial void Run(Func<Point>? make, List<Point> into)
    {
        if (make != null) into[0] = make();
    }

    public static partial int Broken(string text) => throw new Exception($"engine: {text}");
    public static partial int Runs() => ++runs;
}

partial class Canvas
{
    public partial void Draw(string line, Side side) => Engine.Lines += Id * 100 + System.Text.Encoding.UTF8.GetByteCount(line) * 10 + (int)side;
    public partial int Lines() => Engine.Lines;
}
