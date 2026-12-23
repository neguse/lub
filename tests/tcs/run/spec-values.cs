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

static class Program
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

    static void Main()
    {
        Keys();
        Shown();
        Written();
        Counted();
    }
}
