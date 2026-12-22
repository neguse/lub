// Chapters 9 to 12 and 15: every operator, the conversions, and how a type is found when it is not written.
namespace Workshop;

record struct Money(long Cents)
{
    public static Money operator +(Money a, Money b) => new Money(a.Cents + b.Cents);
    public static Money operator *(Money a, int times) => new Money(a.Cents * times);
}

record struct Color(byte Red, byte Green, byte Blue, byte Alpha = 255);

record struct Wood();

record struct Iron(int Weight);

union Material(Wood, Iron);

union Part(Material, string);

interface IPriced
{
    Money Price();
}

class Tool : IPriced
{
    public required string Name;
    public Money Cost = new Money(100);
    public Tool? Spare = null;

    public Money Price() => Cost;
}

static class Numbers
{
    const int Bits = 1 << 4 | 3;
    const bool IsBig = Bits > 10 && !(Bits == 12) || false;
    const string Name = "saw";
    const string Label = $"a {Name}";
    const int Chosen = IsBig ? Bits : -Bits;
    const byte Small = 200;

    static bool Compare(int a, long b, float c, double d) => a < b == c <= d && a >= 0 != d > 1;

    static long Mix(int a, long b, byte c)
    {
        var sum = a + b * c - a / 2 % 3;
        sum = sum & 0xFF | b ^ a;
        return -sum + ~a + (a << c) + (b >> 2) + (b >>> 3) + (c >>> 1);
    }

    static bool Logic(bool a, bool b) => a & b | a ^ !b || a && b;

    static byte Wrap(byte b)
    {
        b += 1;
        b <<= 2;
        b++;
        return (byte)(b + Small);
    }

    static int Cut(double d, float f, long l) => (int)d + (int)f + (int)l + (byte)300L.ToSmall() + (int)-1.5;

    static long ToSmall(this long number) => number % 256;

    static float Average(List<int> numbers) => (float)numbers.Sum(number => number) / numbers.Count;

    static double Widest(int a, float b, double c) => a > 0 ? b : c;

    static bool HasPart(int a, int b, int c, int d) => Both(a < b, c > d);

    static bool Both(bool first, bool second) => first == second;

    static double Limits() => int.MaxValue + float.MaxValue + double.NaN + byte.MaxValue + long.MinValue;

    static string Text() => $"{Label} {Chosen} {{ {(IsBig ? 1 : 2)} }}";
}

static class Bench
{
    static List<T> Two<T>(T first, T second) => [first, second];

    static List<R> Map<T, R>(List<T> list, Func<T, int, R> make, int start = 0)
    {
        List<R> made = [];
        foreach (var item in list) made.Add(make(item, start + made.Count));
        return made;
    }

    static string Call(Func<string> text) => text();

    static void Use(Tool tool, Tool? other, int? count, byte? level)
    {
        var both = Two(tool, tool);
        both = [tool, .. both, new Tool { Name = "axe", Cost = tool.Cost + new Money(5) }];
        List<double> mixed = [1, 2L, 2.5f, 3.5];
        Queue<int> waiting = [];
        HashSet<string> names = ["saw", "axe"];
        Dictionary<string, List<int>> sizes = [("saw", [1, 2]), ("axe", [])];
        var numbered = Map(both, (item, at) => $"{at} {item.Name}", start: 1);
        var made = Map(both, (item, at) => at * 2);
        var opaque = new Color(1, 2, 3);
        var glass = opaque with { Alpha = 100, Red = 0 };
        var plain = new Color(Green: 1, Red: 2, Blue: (byte)3);
        Material material = new Wood();
        Part part = material;
        part = "nail";
        IPriced priced = tool;
        var spare = other ?? tool.Spare ?? tool;
        var size = count ?? level ?? 7;
        long? far = 3;
        long wide = count ?? 5L;
        int? chosen = size > 3 ? size : null;
        Tool? kept = tool == other ? null : tool;
        var cost = (tool.Cost + priced.Price()) * 2;
        var isSame = cost == new Money(3) || priced == tool || count == 3 || count == size || kept != null || far != count;
        var name = other is { } found ? found.Name : throw new Exception("there is no tool");
        waiting.Enqueue(sizes["saw"][1]);
        Console.WriteLine($"{name} {isSame} {names.Contains(name)} {spare.Name} {wide} {glass == plain} {numbered.Count + made.Count + mixed.Count} {chosen == null}");
        Console.WriteLine(Call(() => part is Material ? "material" : "text"));
        var heavy = 3;
        Console.WriteLine($"{both.Count(heavy => heavy.Cost == cost)} {heavy}");
    }
}
