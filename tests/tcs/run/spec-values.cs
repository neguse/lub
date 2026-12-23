// What docs/tcs/language.md says about single values: how they are shown, which are equal, in which order they stand, and what a method of the
// library gives at its edges.
namespace SpecValues;

enum Kind { Bat, Slime }
record struct Pair<T>(T A, T B);
record struct Leaf(int N);
record struct Node(Tree Left, Tree Right);
union Tree(Leaf, Node);
union Id(int, long, string);
interface IFly { }
class Bat : IFly { public int Hp = 3; }
union Nested(Nested, int);
record struct Spot(double? At, List<int> Of);
class Bag
{
    public List<int> Items = [1, 2, 3];
    public bool Grow(int x)
    {
        Items.Add(x);
        return x == 1;
    }
}

class Program
{
    static string Show(int? x) => x is { } some ? $"{some}" : "none";
    static string Real(float? x) => x is { } some ? $"{some}" : "none";

    static void Keys()
    {
        HashSet<Id> ids = [1, 1L, "1", 1, 1L, "1"];
        Tree a = new Node(new Leaf(1), new Leaf(2));
        Tree b = new Node(new Leaf(1), new Leaf(2));
        Tree c = new Node(new Leaf(2), new Leaf(1));
        HashSet<Tree> trees = [a, b, c];
        Console.WriteLine($"{ids.Count} {trees.Count}");

        Dictionary<string, int> map = [("a", 1), ("b", 2), ("c", 3)];
        map.Remove("a");
        map["a"] = 4;
        map["b"] = 5;
        Console.WriteLine(map.Pairs().Select(pair => $"{pair.Key}{pair.Value}").Join(" "));

        HashSet<double> zeros = [0.0];
        zeros.Add(-0.0);
        HashSet<double> minus = [-0.0, 0.0];
        Console.WriteLine($"{zeros.Items()[0]} {minus.Items()[0]} {minus.Count}");

        var bat = new Bat { };
        IFly fly = bat;
        Bat? some = bat;
        IFly? none = null;
        Console.WriteLine($"{fly == some} {none == some} {new Pair<Bat?>(null, bat) == new Pair<Bat?>(null, some)}");
    }

    static void Shown()
    {
        Console.WriteLine($"{new Pair<int>(1, 2)} {new Pair<Kind>(Kind.Bat, Kind.Slime)}");
        var five = -5;
        var zero = 0;
        Console.WriteLine($"{five:D3} {zero:D0} {five:X2} {255:X2}");
        var none = double.NaN;
        var most = double.PositiveInfinity;
        var small = -0.4;
        Console.WriteLine($"{none:F2} {most:F2} {small:F0} {2.5:F0} {3.5:F0} {1.5f:F1}}}");
        Console.WriteLine($"{123456789f} {1234567890f} {0.0001f} {0.00001f} {16777217} {(float)16777217}");
    }

    static void Written()
    {
        List<string> words = ["\uFFFD", "\U0001F44D", "b", "B", ""];
        Console.WriteLine(words.OrderBy(word => word).Select(word => $"{word.ByteCount()}").Join(" "));
        var text = "aé";
        Console.WriteLine($"{text.ByteAt(2):X2} [{text.Slice(3)}] {Texts.CharOf(0xFFFF).ByteCount()}");
        Console.WriteLine($"{Show("".ToIntOrNull())} {Show("-".ToIntOrNull())} {Show("+5".ToIntOrNull())} {Show("1.0".ToIntOrNull())}");
        Console.WriteLine($"{Real(".5".ToFloatOrNull())} {Real("5.".ToFloatOrNull())} {Real(".".ToFloatOrNull())} {Real("+Infinity".ToFloatOrNull())} {Real("1e400".ToFloatOrNull())}");
    }

    static void Counted()
    {
        Console.WriteLine($"{Math.Round(-0.4)} {Math.Ceiling(-0.5)} {Math.Clamp(-0.0, 0.0, 1.0)} {Math.Round(2.5)} {Math.Round(-3.5)}");
        var huge = 1e300;
        var x = 255.9;
        var seven = -7;
        var four = -4.0;
        Console.WriteLine($"{(float)huge} {(byte)x} {seven % 3} {four % 2} {5.5 % -2} {four % 0}");
        var random = new Random { Seed = 7 };
        var bits = random.NextBits();
        var again = new Random { Seed = 7, Given = 0 };
        Console.WriteLine($"{bits == again.NextBits()} {random.Given} {again.Next(0)} {again.Given}");
        List<int> all = [1, 2, 3];
        var sum = 0;
        foreach (var one in all)
        {
            sum += one;
            all[2] = 30;
        }
        Console.WriteLine($"{sum}");
    }

    static void Unusual()
    {
        var inf = float.PositiveInfinity;
        var nan = float.NaN;
        var minus = -0f;
        Console.WriteLine($"{Math.Atan2(0, 0)} {Math.Atan2(minus, 0)} {Math.Atan2(0, -1)} {Math.Atan2(minus, -1)} {Math.Atan2(inf, inf)} {Math.Atan2(1, inf)}");
        Console.WriteLine($"{Math.Pow(0, 0)} {Math.Pow(-8, 0.5f)} {Math.Pow(0, -1)} {Math.Pow(minus, -1)} {Math.Pow(nan, 0)} {Math.Pow(1, nan)} {Math.Pow(-1, inf)}");
        Console.WriteLine($"{Math.Sin(inf)} {Math.Cos(inf)} {Math.Sin(minus)} {Math.Exp(-inf)} {Math.Exp(1000)} {Math.Log(minus)} {Math.Sqrt(minus)} {Math.Floor(nan)} {Math.Ceiling(-inf)}");
        var five = 5.5;
        var most = double.PositiveInfinity;
        Console.WriteLine($"{five % most} {-five % most} {most % five} {-0.0 % five}");
        // A C compiler can work these out by itself.
        var big = 1e300;
        var nothing = 0.0;
        Console.WriteLine($"{big * big} {(float)big} {(float)-big} {1 / nothing} {-1 / nothing} {nothing / nothing} {five % nothing}");
        List<double> none = [-0.0];
        List<double> all = [1, double.NaN, 0];
        List<double> zeros = [0.0, -0.0];
        List<double> others = [-0.0, 0.0];
        Console.WriteLine($"{none.Sum(x => x)} {all.MinByOrNull(x => x) ?? 7} {all.MaxByOrNull(x => x) ?? 7} {zeros.MinByOrNull(x => x) ?? 7} {others.MaxByOrNull(x => x) ?? 7}");
        double? a = double.NaN;
        double? b = double.NaN;
        List<int> same = [];
        Console.WriteLine($"{a == b} {new Spot(a, same).At == new Spot(b, same).At} {new Pair<double?>(a, a) == new Pair<double?>(b, b)}");
        var zero = 0;
        Console.WriteLine($"[{zero:X0}] [{zero:X2}] [{10:X1}] [{10:X4}] [{12345:D3}]");
        Console.WriteLine($"{5e-324} {1e100} {-0.000015} {0.00012} {12345678912345678.0} {123456789012345678.0}");
        List<string> written = ["-1e-400", "-NaN", "infinity", "1e", "1E+5", "1e+", "-.5e1", "\uFF15", "1_000", "0.1000000000000000055"];
        Console.WriteLine(written.Select(one => one.ToDoubleOrNull() is { } some ? $"{some}" : "none").Join(" "));
    }

    static void Shared()
    {
        List<int> a = [1, 2];
        var b = a;
        b.Add(3);
        var spot = new Spot(null, a);
        var moved = spot with { At = 1 };
        moved.Of.Add(4);
        List<int> copy = [.. a];
        copy.Add(5);
        var rows = Lists.Repeat(a, 2);
        rows[0].Add(6);
        var rest = a.Skip(0);
        rest.Add(7);
        Console.WriteLine($"{a.Count} {copy.Count} {rows[1].Count} {rest.Count}");
        Nested leaf = 3;
        Nested node = leaf;
        Console.WriteLine($"{node is Nested} {node is int}");
    }

    static void Changed()
    {
        List<int> all = [1, 2, 3];
        List<int> seen = [];
        foreach (var one in all)
        {
            seen.Add(one);
            if (one > 1) continue;
            all.RemoveAt(0);
            all.Add(4);
        }
        Console.WriteLine(seen.Select(one => $"{one}").Join(" "));
        // The answer is there before the length is looked at.
        var bag = new Bag { };
        Console.WriteLine($"{bag.Items.Any(x => bag.Grow(x))} {bag.Items.IndexOrNull(x => bag.Grow(x)) ?? 7} {bag.Items.All(x => !bag.Grow(x))} {bag.Items.Count}");
    }

    public static void Main()
    {
        Keys();
        Shown();
        Written();
        Counted();
        Unusual();
        Shared();
        Changed();
    }
}
