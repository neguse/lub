namespace Order;

// What is evaluated when. Each call says so by writing its name into a list; some change what the rest of the expression has read before.
enum Side { Left, Right }
record struct Both(int A, int B)
{
    public static Both operator +(Both a, Both b) => new Both(a.A + b.A, a.B + b.B);
}
class Box
{
    public int X = 1;
    public Box? Inner = null;
    public List<int> Items = [1, 2, 3];
    public Both Pair = new Both(1, 2);
    public string Name = "box";
}
class Made
{
    public int First = 1;
    public required int Second;
    public int Third = 3;
    public required int Fourth;
}

static class Program
{
    static List<T> Of<T>(List<T> all) => all;

    static List<string> said = [];
    static int state = 0;
    static Box shared = new Box { };

    static int Say(string name, int value)
    {
        said.Add(name);
        return value;
    }
    static bool Ask(string name, bool value)
    {
        said.Add(name);
        return value;
    }
    static Box Get(string name, Box box)
    {
        said.Add(name);
        return box;
    }
    static List<int> GetList(string name, List<int> list)
    {
        said.Add(name);
        return list;
    }
    static int Grow()
    {
        state++;
        shared.X += 10;
        shared.Items[0] += 100;
        shared.Pair = new Both(shared.Pair.A + 1000, 0);
        shared.Name = $"{shared.Name}!";
        return state;
    }
    static int Swap()
    {
        shared = new Box { X = 77, Name = "other", Items = [70, 80, 90] };
        return 5;
    }
    static void Tell(string what)
    {
        Console.WriteLine($"{what}: {said.Join(" ")}");
        said = [];
    }

    static int Three(int a, int b, int c) => a * 100 + b * 10 + c;
    static string Text(string a, int b, string c) => $"{a} {b} {c}";

    static void Main()
    {
        Operands();
        Reads();
        Stores();
        Conditions();
        Made();
        Patterns();
        Compound();
    }

    static void Operands()
    {
        var sum = Say("a", 1) + Say("b", 2) * Say("c", 3) - Say("d", 4);
        Tell($"sum {sum}");
        var three = Three(Say("a", 1), Say("b", 2), Say("c", 3));
        Tell($"call {three}");
        three = Three(c: Say("c", 3), a: Say("a", 1), b: Say("b", 2));
        Tell($"named {three}");
        List<int> list = [Say("a", 1), Say("b", 2), .. GetList("more", [8, 9]), Say("c", 3)];
        Tell($"list {list.Count} {list[3]}");
        var text = $"{Say("a", 1)} {Say("b", 2)} {Say("c", 3)}";
        Tell($"text {text}");
        var both = new Both(Say("a", 1), Say("b", 2)) + new Both(Say("c", 3), Say("d", 4));
        Tell($"operator {both}");
        var item = GetList("list", list)[Say("at", 1)];
        Tell($"item {item}");
        var less = Say("a", 1) < Say("b", 2) == Say("c", 3) < Say("d", 1);
        Tell($"compare {less}");
        both = both with { B = Say("b", 5), A = Say("a", 6) };
        Tell($"with {both}");
        Dictionary<int, int> map = [(Say("k1", 1), Say("v1", 2)), (Say("k2", 3), Say("v2", 4))];
        Tell($"dictionary {map[3]}");
        // A value is made as a whole, also where only one part of it is read.
        var part = new Both(Say("a", 1), Say("b", 2)).A;
        Tell($"part {part}");
        part = (both with { A = Say("a", 7), B = Say("b", 8) }).B;
        Tell($"part of with {part}");
        _ = new Both(Say("a", 1), Say("b", 2)).B;
        Tell("part for nothing");
    }

    // The left side was read before the right side changed it.
    static void Reads()
    {
        Console.WriteLine($"static {state + Grow() * 10 + state}");
        Console.WriteLine($"field {shared.X + Grow() * 1000 + shared.X}");
        Console.WriteLine($"item {shared.Items[0] + Grow() * 10000 + shared.Items[0]}");
        Console.WriteLine($"part {shared.Pair.A + Grow() * 100000 + shared.Pair.A}");
        Console.WriteLine($"text {Text(shared.Name, Grow(), shared.Name)}");
        Console.WriteLine($"arguments {Three(state, Grow(), state)}");
        List<int> list = [state, Grow(), state];
        Console.WriteLine($"list {list[0]} {list[1]} {list[2]}");
        var pair = shared.Pair;
        var copied = pair;
        _ = Grow();
        Console.WriteLine($"value {pair == copied} {pair == shared.Pair}");
        Console.WriteLine($"another object {shared.X + Swap() + shared.X} {shared.Name}");
        shared = new Box { };
        Console.WriteLine($"another list {shared.Items[Swap() - 5]} {shared.Items[0]}");
    }

    static void Stores()
    {
        shared = new Box { };
        var box = shared;
        shared.X = Swap();
        Console.WriteLine($"store into the old one {box.X} {shared.X}");
        shared = box;
        shared.Items[1] = Swap();
        Console.WriteLine($"store into the old list {box.Items[1]} {shared.Items[1]}");
        Get("object", box).X = Say("value", 9);
        Tell($"field {box.X}");
        GetList("list", box.Items)[Say("at", 2)] = Say("value", 10);
        Tell($"item {box.Items[2]}");
        box.Inner = Get("inner", new Box { X = 5 });
        Tell("inner");
        GetList("list", box.Items).Insert(Say("at", 0), Say("value", 11));
        Tell($"insert {box.Items[0]}");
        GetList("list", box.Items).Add(Say("value", 12));
        Tell($"add {box.Items.Count}");
        GetList("list", box.Items).RemoveAt(Say("at", 0));
        Tell($"remove {box.Items.Count}");
    }

    static void Conditions()
    {
        foreach (var a in Of<bool>([false, true]))
            foreach (var b in Of<bool>([false, true]))
            {
                var both = Ask("a", a) && Ask("b", b);
                var either = Ask("c", a) || Ask("d", b);
                Tell($"{a} {b}: {both} {either}");
                if (Ask("a", a) && !Ask("b", b) || Ask("c", b)) said.Add("then");
                else said.Add("else");
                while (Ask("w", a) && Ask("x", b)) break;
                var one = Ask("a", a) ? Say("yes", 1) : Say("no", 0);
                var strict = Ask("a", a) & Ask("b", b) | Ask("c", a) ^ Ask("d", b);
                Tell($"{one} {strict}");
                if (!(Ask("a", a) || Ask("b", b)) == (a ? Ask("c", b) : Ask("d", b))) said.Add("same");
                Tell($"{!a && !b} {!(a || b)} {(a ? b : !b)}");
                // Into a variable that the expression itself reads.
                var x = a;
                x = !x && (x || b);
                var y = b;
                y = y || (y && a);
                var n = 5;
                n = a ? n + 1 : n - 1;
                n = n > 5 ? n * n : -n;
                Console.WriteLine($"{x} {y} {n}");
            }
        int? none = null;
        int? some = 4;
        Console.WriteLine($"{none ?? Say("right", 1)} {some ?? Say("not", 2)}");
        Tell("??");
        none = none ?? some;
        some = some ?? none;
        Console.WriteLine($"{none ?? 0} {some ?? 0}");
    }

    static void Made()
    {
        var made = new Made { Fourth = Say("fourth", 4), First = Say("first", 10), Second = Say("second", 2) };
        Tell($"new {made.First} {made.Second} {made.Third} {made.Fourth}");
        // The object is there only when all is evaluated.
        var box = new Box { X = 3 };
        box = new Box { X = box.X + 1, Inner = box };
        box = new Box { X = box.X + 1, Inner = box, Name = $"{box.Name} {box.X}" };
        Console.WriteLine($"{box.X} {box.Name} {(box.Inner is { } inner ? $"{inner.X} {inner.Inner == null}" : "none")}");
        var pair = new Both(1, 2);
        pair = new Both(pair.B, pair.A);
        pair = pair with { A = pair.B, B = pair.A };
        pair = new Both(pair.A + pair.B, pair.A - pair.B) + pair;
        Console.WriteLine($"{pair}");
        List<int> list = [1, 2, 3];
        list = [list[2], .. list, list[0]];
        list = [.. list, .. list];
        Console.WriteLine($"{list.Select(x => $"{x}").Join(" ")}");
    }

    static void Patterns()
    {
        var box = new Box { Inner = new Box { X = 2, Inner = new Box { X = 3 } } };
        if (Get("get", box).Inner is { } one && one.Inner is { } two) Console.WriteLine($"{one.X} {two.X}");
        Tell("is");
        if (box.Inner is not { } first) return;
        Console.WriteLine($"{first.X}");
        var next = box.Inner;
        var steps = 0;
        while (next is { } at)
        {
            steps += at.X;
            next = at.Inner;
        }
        Console.WriteLine($"{steps} {next == null}");
        var side = Say("on", 1) switch
        {
            0 => Side.Left,
            1 => Side.Right,
            _ => Side.Left,
        };
        Tell($"{side}");
        var word = (Say("x", 2), Ask("y", true)) switch
        {
            (1, _) => "one",
            (2, false) => "two no",
            (2, true) => "two yes",
            _ => "other",
        };
        Tell(word);
    }

    static void Compound()
    {
        shared = new Box { };
        Get("object", shared).X += Say("value", 4);
        Tell($"{shared.X}");
        GetList("list", shared.Items)[Say("at", 1)] *= Say("value", 5);
        Tell($"{shared.Items[1]}");
        GetList("list", shared.Items)[Say("at", 1)]++;
        Tell($"{shared.Items[1]}");
        state = 1;
        state += Grow();
        shared.X += Grow();
        shared.Items[0] -= Grow();
        Console.WriteLine($"{state} {shared.X} {shared.Items[0]}");
        Dictionary<string, int> counts = [("a", 1)];
        counts["a"] += Say("value", 6);
        counts["b"] = counts["a"] + counts.Pairs().Count;
        Tell($"{counts["a"]} {counts["b"]}");
        var i = 0;
        List<int> list = [0, 0, 0];
        while (i < list.Count)
        {
            var at = i;
            i++;
            list[at] = i * at;
        }
        Console.WriteLine($"{list[0]} {list[1]} {list[2]} {i}");
    }
}
