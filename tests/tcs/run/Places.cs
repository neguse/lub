namespace Places;

// Every kind of value in every place that can hold one: a local, a field, a static, an item of a list, a part, a case, an argument, a result,
// and what a lambda keeps.
enum Kind { Bat, Cat, Dog }
record struct Nothing();
record struct Point(int X, int Y);
record struct Named(string Name, Point At, bool IsOn, byte Small, double Wide);
record struct Deep(Named First, Kind Kind, long Long);
record struct Both(Deep Left, Deep Right);
record struct Leaf(string Name);
record struct Fork(Tree Left, Tree Right);
union Tree(Leaf, Fork);
union Flat(Point, Nothing, Kind, string, Thing);
class Thing
{
    public int Number = 0;
}
interface ISound
{
    string Sound(int times);
}
class Bell : ISound
{
    public required string Tone;
    public string Sound(int times) => $"{Tone} {times}";
}
class Horn : ISound
{
    public int Blown = 0;
    public string Sound(int times)
    {
        Blown += times;
        return $"horn {Blown}";
    }
}

class Holder<T>
{
    public required T Value;
    public int Reads = 0;
    public T Read()
    {
        Reads++;
        return Value;
    }
    public void Write(T value)
    {
        Value = value;
    }
}
record struct Planted(Point At, Tree Tree);
record struct Pair<T>(T A, T B)
{
    public Pair<T> Turned() => new Pair<T>(B, A);
}
record struct One<T>(T Only);
record struct Two<T>(T First, T Second);
union Some<T>(One<T>, Two<T>, Nothing);

static class Program
{
    static bool aBool = true;
    static byte aByte = 200;
    static int anInt = -5;
    static long aLong = 5000000000L;
    static float aFloat = 0.25f;
    static double aDouble = 1e100;
    static string aString = "static";
    static Kind aKind = Kind.Dog;
    static Nothing aNothing = new Nothing();
    static Deep aDeep = new Deep(new Named("n", new Point(1, 2), true, 3, 4.5), Kind.Cat, 6L);
    static Tree aTree = new Fork(new Leaf("l"), new Fork(new Leaf("m"), new Leaf("r")));
    static Flat aFlat = new Point(8, 9);
    static int? maybeInt = null;
    static Point? maybePoint = new Point(3, 4);
    static string? maybeString = null;
    static Thing? maybeThing = null;
    static Tree? maybeTree = null;
    static Thing aThing = new Thing { Number = 11 };
    static ISound aSound = new Bell { Tone = "ding" };
    static List<int> someInts = [1, 2, 3];
    static List<Deep> someDeeps = [];

    // No way leads to its result.
    static Deep Never(string why) => throw new Exception(why);

    static void Main()
    {
        Statics();
        Console.WriteLine($"{(aDeep.Long == 0L ? Never("no number") : aDeep).Long}");
        Through("bool", true, false, x => $"{x}");
        Through("byte", (byte)7, (byte)255, x => $"{x}");
        Through("int", 1, int.MinValue, x => $"{x}");
        Through("long", 1L, long.MaxValue, x => $"{x}");
        Through("float", 1.5f, -0f, x => $"{x}");
        Through("double", 0.1, 1e300, x => $"{x}");
        Through("string", "a", "", x => $"<{x}>");
        Through("enum", Kind.Bat, Kind.Dog, x => $"{x}");
        Through("nothing", new Nothing(), new Nothing(), x => $"{x}");
        Through("point", new Point(1, 2), new Point(3, 4), x => $"{x}");
        Through("deep", aDeep, aDeep with { Kind = Kind.Bat, First = aDeep.First with { Name = "other" } }, x => $"{x}");
        Through("tree", aTree, new Leaf("alone"), x => OfTree(x));
        Through<Flat>("flat", new Point(5, 6), "text", x => OfFlat(x));
        Through<Flat>("flat", Kind.Cat, new Nothing(), x => OfFlat(x));
        Through<Flat>("flat", aThing, "text", x => OfFlat(x));
        Through<int?>("int?", 5, null, x => $"{x ?? -1}");
        Through<Point?>("point?", null, new Point(7, 7), x => x is { } at ? $"{at}" : "none");
        Through<string?>("string?", "there", null, x => x ?? "none");
        Through<Tree?>("tree?", new Leaf("x"), null, x => x is { } tree ? OfTree(tree) : "none");
        Through<Thing?>("thing?", null, aThing, x => x is { } thing ? $"thing {thing.Number}" : "none");
        Through<ISound?>("sound?", new Horn { }, null, x => x is { } sound ? sound.Sound(1) : "none");
        Through("thing", aThing, new Thing { Number = 3 }, x => $"thing {x.Number}");
        Through<ISound>("sound", new Bell { Tone = "dong" }, new Horn { }, x => x.Sound(2));
        Through("list", someInts, [], x => $"[{x.Select(y => $"{y}").Join(",")}]");
        Through<List<List<string>>>("lists", [["a"], [], ["b", "c"]], [], x => $"[{x.Select(y => $"[{y.Join(",")}]").Join(",")}]");
        Itself();
        Turning();
        Unused(3);
        Tuples();
    }

    static string OfTree(Tree tree) => tree switch
    {
        Leaf leaf => leaf.Name,
        Fork fork => $"({OfTree(fork.Left)} {OfTree(fork.Right)})",
    };

    static string OfFlat(Flat flat) => flat switch
    {
        Point at => $"point {at.X} {at.Y}",
        Nothing => "nothing",
        Kind kind => $"kind {kind}",
        string text => $"string {text}",
        Thing thing => $"thing {thing.Number}",
    };

    static void Through<T>(string name, T a, T b, Func<T, string> show)
    {
        // Locals and arguments.
        var x = a;
        var y = b;
        var before = x;
        x = y;
        y = before;
        Console.WriteLine($"{name}: {show(x)} {show(y)} {show(Second(x, y))} {show(Later(3, x, y))}");
        // A field.
        var holder = new Holder<T> { Value = x };
        var first = holder.Value;
        holder.Value = y;
        var second = holder.Read();
        holder.Write(first);
        Console.WriteLine($"field {show(first)} {show(second)} {show(holder.Read())} {holder.Reads}");
        // Items.
        List<T> items = [a, b];
        items.Add(a);
        items.Add(a);
        items.Add(b);
        items.Insert(0, b);
        items.Insert(items.Count, a);
        items[1] = items[0];
        items.RemoveAt(2);
        List<T> more = [b, .. items, .. items, a];
        items.Clear();
        items.Add(more[more.Count - 1]);
        Console.WriteLine($"items {items.Select(item => show(item)).Join(" ")} | {more.Select(item => show(item)).Join(" ")}");
        // Parts.
        var pair = new Pair<T>(a, b);
        var turned = pair.Turned();
        var same = pair with { B = pair.A };
        List<Pair<T>> pairs = [pair, turned, same];
        foreach (var one in pairs) Console.WriteLine($"parts {show(one.A)} {show(one.B)}");
        // Cases.
        List<Some<T>> cases = [new One<T>(a), new Two<T>(b, a), new Nothing()];
        foreach (var one in cases)
            Console.WriteLine(one switch
            {
                One<T> only => $"one {show(only.Only)}",
                Two<T> two => $"two {show(two.First)} {show(two.Second)}",
                Nothing => "neither",
            });
        // Kept by a lambda, together with others.
        var number = 5;
        Console.WriteLine($"kept {Asked(() => show(x))} {Asked(() => $"{number} {show(y)} {show(pair.B)}")}");
        Console.WriteLine($"given back {show(Given(() => x))} {show(Given(() => number > 5 ? x : y))}");
        // By a key.
        Dictionary<int, T> byNumber = [(1, a), (2, b)];
        byNumber[1] = byNumber[2];
        byNumber[7] = a;
        Console.WriteLine($"by number {byNumber.Pairs().Select(p => $"{p.Key} {show(p.Value)}").Join(" ")}");
    }

    static T Second<T>(T a, T b) => b;
    static T Later<T>(int steps, T a, T b) => steps == 0 ? a : Later(steps - 1, b, a);
    static string Asked(Func<string> question) => question();
    static T Given<T>(Func<T> question) => question();

    static void Statics()
    {
        Console.WriteLine($"{aBool} {aByte} {anInt} {aLong} {aFloat} {aDouble} {aString} {aKind} {aNothing} {aDeep} {OfTree(aTree)} {OfFlat(aFlat)}");
        Console.WriteLine($"{maybeInt == null} {maybePoint != null} {maybeString ?? "none"} {maybeThing == null} {maybeTree == null} {aThing.Number} {aSound.Sound(1)}");
        aBool = false;
        aByte = 1;
        anInt = 2;
        aLong = 3L;
        aFloat = 4f;
        aDouble = 5.0;
        aString = $"new {aString}";
        aKind = Kind.Bat;
        aNothing = new Nothing();
        aDeep = aDeep with { Long = 60L };
        aTree = new Fork(aTree, aTree);
        aFlat = aKind;
        maybeInt = anInt;
        maybePoint = null;
        maybeString = aString;
        maybeThing = aThing;
        maybeTree = aTree;
        aThing = new Thing { Number = 12 };
        aSound = new Horn { };
        someInts.Add(someInts.Count);
        someInts = [.. someInts, 100];
        someDeeps.Add(aDeep);
        Console.WriteLine($"{aBool} {aByte} {anInt} {aLong} {aFloat} {aDouble} {aString} {aKind} {aNothing} {aDeep} {OfTree(aTree)} {OfFlat(aFlat)}");
        Console.WriteLine($"{maybeInt ?? 0} {maybePoint == null} {maybeString ?? "none"} {maybeThing == aThing} {maybeThing != null} {maybeTree != null} {aThing.Number} {aSound.Sound(3)}");
        Console.WriteLine($"{someInts.Select(x => $"{x}").Join(" ")} {someDeeps.Count} {someDeeps[0].First.At.Y}");
        aThing.Number += 5;
        aThing.Number++;
        Console.WriteLine($"{aThing.Number}");
    }

    static void Itself()
    {
        Flat flat = new Thing { Number = 3 };
        flat = flat;
        var named = new Named("itself", new Point(1, 2), true, 3, 0.5);
        named = named;
        Console.WriteLine($"{OfFlat(flat)} {named}");
    }

    // The result goes where the argument is, and each part of it comes from the other one.
    static void Turning()
    {
        var both = new Both(new Deep(new Named("left", new Point(1, 2), true, 3, 0.5), Kind.Cat, 4), new Deep(new Named("right", new Point(5, 6), false, 7, 1.5), Kind.Dog, 8));
        both = Turned(both);
        Console.WriteLine($"{both}");
    }

    static Both Turned(Both it) => new Both(it.Right, it.Left);

    // Fill leaves more than 0 and 1 where Unread has its variables, which nothing reads.
    static void Unused(int count)
    {
        for (var i = 201; i < 204; i++) Console.WriteLine($"{Fill(i)} {Unread(count)}");
    }

    static long Fill(int from)
    {
        var a = from * 0x01234567L;
        var b = a * 7919;
        var c = b ^ 0x7ACBCDEF01234567L;
        var d = c * 31 + a;
        var e = d ^ b;
        var f = e * 17;
        var g = f + c;
        var h = g ^ d;
        return a ^ b ^ c ^ d ^ e ^ f ^ g ^ h;
    }

    static int Unread(int count)
    {
        var isMore = count > 2;
        var isLess = count < 2;
        bool? isThree = count == 3;
        return count + 1;
    }

    static void Tuples()
    {
        var (low, high) = Range([4, 2, 9]);
        Console.WriteLine($"{low} {high}");
        var both = Range([7]);
        Console.WriteLine($"{both.Low} {both.High}");
        var (_, name, more) = Three();
        Console.WriteLine($"{name} {more.At} {OfTree(more.Tree)} {OfTree(more.Tree)}");
        List<(int Low, int High)> all = [Range([1]), both, (3, 4)];
        foreach (var (a, b) in all) Console.WriteLine($"{a} {b}");
        Console.WriteLine($"{MaybeRange([]) == null} {(MaybeRange([5, 6]) is { } found ? found.High : -1)}");
    }

    static (int Low, int High) Range(List<int> xs)
    {
        var low = xs[0];
        var high = xs[0];
        foreach (var x in xs)
        {
            low = Math.Min(low, x);
            high = Math.Max(high, x);
        }
        return (low, high);
    }

    static (int Low, int High)? MaybeRange(List<int> xs)
    {
        if (xs.Count == 0) return null;
        return Range(xs);
    }

    static (bool Is, string Name, Planted More) Three() => (true, "three", new Planted(new Point(1, 1), new Leaf("t")));
}
