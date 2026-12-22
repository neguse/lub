// [ ] and .. while what they read is changing, foreach over a list that changes, and what a lambda keeps.
namespace BindLists;

class Box { public List<int> Items = [1, 2, 3]; public int N = 1; }
record struct Pair(int A, string B);

static class Program
{
    static List<string> said = [];
    static int T(int n) { said.Add($"{n}"); return n; }
    static List<int> L(List<int> all, string what) { said.Add(what); return all; }
    static int Add(List<int> all, int n) { all.Add(n); return n; }
    static List<int> More(List<int> all, int n) { all.Add(n); return all; }
    static int Grow(Dictionary<int, int> map) { map[map.Count + 5] = map.Count; return map.Count; }
    static string Text(List<int> all) => all.Select(n => $"{n}").Join(",");
    static void Flush(string title) { Console.WriteLine($"{title}: {said.Join(" ")}"); said.Clear(); }

    static void Spreads()
    {
        List<int> a = [1, 2];
        List<int> b = [.. a, .. a, 9];
        List<long> c = [.. a, 5, 6L];
        List<int?> d = [.. a, null];
        Console.WriteLine($"{Text(b)} {c.Sum(n => n)} {d.Count} {d[1] ?? -1} {d[2] ?? -1}");
        List<int> e = [T(1), .. L(a, "a"), T(2), .. L(b, "b"), T(3)];
        Flush("order");
        Console.WriteLine(Text(e));
        List<int> f = [.. a];
        f[0] = 50;
        Console.WriteLine($"{a[0]} {f[0]}");
        HashSet<int> g = [1, .. a, 2, 7];
        Console.WriteLine($"{g.Count} {g.Contains(7)} {g.Contains(8)}");
        Dictionary<string, int> h = [("a", 1), ("b", 2), ("a", T(3))];
        Flush("pairs");
        Console.WriteLine($"{h.Count} {h["a"]} {h["b"]}");
        Dictionary<string, int> i = [.. h.Pairs(), ("c", 4)];
        Console.WriteLine($"{i.Count} {i["c"]}");
        List<Pair> j = [new Pair(1, "x"), new Pair(2, "y") with { A = T(5) }];
        Flush("values");
        Console.WriteLine(j.Select(pair => $"{pair}").Join(";"));
        List<List<int>> k = [[1], [], [2, 3], [.. a, .. b]];
        Console.WriteLine(k.Select(one => $"{one.Count}").Join(","));
        List<int> m = [.. a, Add(a, 7), .. More(a, 8), a.Count, Add(a, 9), a.Count];
        List<int> n = [Add(a, 1), .. a, Add(a, 2), a.Count];
        HashSet<int> o = [Add(a, 100), .. a, Add(a, 200), .. More(a, 300)];
        Console.WriteLine($"{Text(m)} | {Text(n)} | {Text(o.Items())}");
        Dictionary<int, int> from = [(1, 2)];
        Dictionary<int, int> p = [(9, Grow(from)), .. from.Pairs(), (8, Grow(from)), .. from.Pairs(), (Grow(from), 0)];
        Console.WriteLine(p.Pairs().Select(pair => $"{pair.Key}={pair.Value}").Join(","));
    }

    static void Walks()
    {
        List<int> all = [1, 2, 3, 4];
        foreach (var n in all) { if (n < 3) all[n] = n * 10; Console.WriteLine($"{n}"); }
        foreach (var n in all) { if (n == 10) { all.Add(5); break; } }
        Console.WriteLine($"{all.Count}");
        foreach (var n in L(all, "once")) { if (n > 3) continue; _ = T(n); }
        Flush("foreach");
        var sum = 0;
        foreach (var (key, value) in new Holder { }.Map.Pairs()) sum += key * value;
        Console.WriteLine($"{sum}");
        foreach (var one in new Holder { }.Pairs()) Console.WriteLine($"{one.Low} {one.High}");
    }

    static void Lambdas()
    {
        List<int> all = [3, 1, 2];
        var by = 10;
        var times = all.Select(n => n * by);
        by = 100;
        Console.WriteLine($"{Text(times)} {Text(all.Select(n => n * by))}");
        var box = new Box { };
        Console.WriteLine(Text(all.Select(n => box.N + n)));
        box.N = 5;
        Console.WriteLine(Text(all.Where(n => n < box.N - 2).Select(n => n + by)));
        Console.WriteLine(Text(all.Select(n => all.Where(m => m < n).Sum(m => m + n))));
        Console.WriteLine($"{all.OrderBy(n => -n)[0]} {all.OrderBy(n => n)[0]} {all.Any(n => n == by / 50)}");
        List<List<int>> made = [];
        for (var i = 0; i < 3; i++) { var kept = i; made.Add(all.Select(n => n * kept)); }
        Console.WriteLine(made.Select(one => Text(one)).Join("|"));
        Console.WriteLine($"{Twice(n => n + by, 1)} {Twice(n => Twice(m => m * n, n), 3)}");
        Console.WriteLine($"{all.FirstOrNull(n => n > 5) ?? -1} {all.FirstOrNull(n => n > 1) ?? -1}");
    }

    static int Twice(Func<int, int> turn, int n) => turn(turn(n));

    static void Places()
    {
        var box = new Box { };
        var i = 0;
        box.Items[i] = i + 5;
        box.Items[Step(box)] += Step(box);
        Console.WriteLine($"{Text(box.Items)} {box.N}");
        box.Items[0]++;
        box.Items[box.Items.Count - 1]--;
        Console.WriteLine(Text(box.Items));
        List<Box> boxes = [box, new Box { N = 8 }];
        boxes[1].Items = [.. boxes[0].Items, boxes[1].N];
        boxes[0].N = 0;
        Console.WriteLine(Text(boxes[1].Items));
    }

    static int Step(Box box) { box.N++; return box.N - 2; }

    static void Main()
    {
        Spreads();
        Walks();
        Lambdas();
        Places();
        List<int> grown = [1];
        Console.WriteLine($"{Add(grown, 2) + grown.Count + Add(grown, 3) + grown.Count} {More(grown, 4).Count + More(grown, 5).Count}");
    }
}

class Holder
{
    public Dictionary<int, int> Map = [(1, 2), (3, 4)];
    public List<(int Low, int High)> Pairs() => [(1, 2), (3, 4)];
}
