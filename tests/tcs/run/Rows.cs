namespace Rows;

// Lists: what each operation does at the edges, lists that share their items' objects, and long ones.
enum Kind { A, B }
record struct Point(int X, int Y);
record struct Tagged(Point At, string Tag);
class Node
{
    public required int Value;
    public List<Node> Next = [];
}

static class Program
{
    static string Of(List<int> xs) => $"[{xs.Select(x => $"{x}").Join(" ")}]";

    static void Main()
    {
        Edges();
        Itself();
        Kinds();
        Filled();
        Long();
        Graph();
        Library();
        Containers();
        Sorting();
    }

    static void Edges()
    {
        List<int> xs = [];
        Console.WriteLine($"{xs.Count} {Of(xs)}");
        xs.Insert(0, 5);
        xs.Insert(1, 6);
        xs.Insert(0, 4);
        xs.Insert(2, 55);
        Console.WriteLine($"{xs.Count} {Of(xs)}");
        xs.RemoveAt(3);
        xs.RemoveAt(0);
        xs.RemoveAt(1);
        Console.WriteLine($"{xs.Count} {Of(xs)}");
        xs.RemoveAt(0);
        Console.WriteLine($"{xs.Count} {Of(xs)}");
        for (var i = 0; i < 40; i++) xs.Insert(i / 2, i);
        Console.WriteLine(Of(xs));
        for (var i = 0; i < 20; i++) xs.RemoveAt(i);
        Console.WriteLine(Of(xs));
        xs.Clear();
        xs.Add(1);
        Console.WriteLine($"{xs.Count} {Of(xs)}");
        xs.Clear();
        xs.Clear();
        List<int> ys = [.. xs, .. xs];
        ys.Add(3);
        Console.WriteLine($"{xs.Count} {Of(ys)}");
    }

    static void Itself()
    {
        List<int> xs = [1, 2, 3];
        xs = [.. xs, .. xs, xs.Count];
        Console.WriteLine(Of(xs));
        xs.Add(xs[0]);
        xs.Insert(0, xs[xs.Count - 1]);
        xs[1] = xs[2];
        xs[2] = xs[1];
        xs.Add(xs.Count);
        Console.WriteLine(Of(xs));
        var same = xs;
        same[0] = 100;
        List<int> copy = [.. xs];
        copy[0] = 200;
        Console.WriteLine($"{xs[0]} {same[0]} {copy[0]} {xs.Count == same.Count}");
        List<List<int>> rows = [xs, xs, copy];
        rows[0][1] = 7;
        rows[2].Add(8);
        Console.WriteLine($"{rows[1][1]} {copy[copy.Count - 1]} {rows.Count}");
        rows[rows[2][0] - 199] = [9, 9];
        Console.WriteLine($"{rows.Select(row => Of(row)).Join(" ")}");
    }

    // The same item many times, of every kind and size.
    static void Filled()
    {
        var node = new Node { Value = 4 };
        List<int> row = [1];
        var bools = Lists.Repeat(true, 3);
        var bytes = Lists.Repeat((byte)200, 300);
        var longs = Lists.Repeat(1L << 40, 2);
        var floats = Lists.Repeat(-0f, 5);
        var doubles = Lists.Repeat(0.1, 2);
        var strings = Lists.Repeat($"{row.Count}!", 1000);
        var points = Lists.Repeat(new Point(1, 2), 3);
        var tags = Lists.Repeat(new Tagged(new Point(3, 4), "t"), 2);
        List<int?> maybes = Lists.Repeat<int?>(null, 2);
        var nodes = Lists.Repeat(node, 3);
        var rows = Lists.Repeat(row, 2);
        var none = Lists.Repeat("", 0);
        nodes[1].Value++;
        rows[0].Add(2);
        points[1] = new Point(5, 6);
        points.Add(points[0]);
        maybes[1] = 7;
        none.Add("one");
        floats[4] = 1f / floats[0];
        Console.WriteLine($"{bools.Select(x => $"{x}").Join(" ")} {bytes.Count} {bytes.Sum(x => x)} {longs[1]} {floats.Select(x => $"{x}").Join(" ")} {doubles[1]} {strings.Count} {strings[999]}");
        Console.WriteLine($"{points.Select(x => $"{x}").Join(" ")} {tags[1]} {maybes.Select(x => $"{x ?? -1}").Join(" ")} {nodes[2].Value} {Of(rows[1])} {none.Count}");
    }

    static void Kinds()
    {
        List<bool> bools = [true, false];
        List<byte> bytes = [255, 0];
        List<long> longs = [1L << 40];
        List<float> floats = [0.5f];
        List<double> doubles = [0.25];
        List<string> strings = ["a"];
        List<Kind> kinds = [Kind.B];
        List<Point> points = [new Point(1, 2)];
        List<Tagged> tags = [new Tagged(points[0], "t")];
        List<int?> maybes = [null, 3];
        for (var i = 0; i < 9; i++)
        {
            bools.Add(!bools[i]);
            bytes.Add((byte)(bytes[i] + 7));
            longs.Add(longs[i] * 3L);
            floats.Add(floats[i] / 3f);
            doubles.Add(doubles[i] / 3.0);
            strings.Insert(0, $"{strings[0]}{i}");
            kinds.Insert(1, kinds[0] == Kind.A ? Kind.B : Kind.A);
            points.Add(points[i] with { Y = points[i].X + points[i].Y });
            tags.Insert(0, new Tagged(points[i], $"{tags[0].Tag}{i}"));
            maybes.Add(maybes[i + 1] is { } n && n < 5 ? n + 1 : null);
        }
        bytes[3]++;
        bytes[4] -= 200;
        Console.WriteLine($"{bools.Select(x => $"{x}").Join(" ")} | {bytes.Select(x => $"{x}").Join(" ")} | {longs.Select(x => $"{x}").Join(" ")}");
        Console.WriteLine($"{floats.Select(x => $"{x}").Join(" ")} | {doubles.Select(x => $"{x}").Join(" ")}");
        Console.WriteLine($"{strings.Join(" ")} | {kinds.Select(x => $"{x}").Join(" ")} | {points.Select(x => $"{x}").Join(" ")}");
        Console.WriteLine($"{tags.Select(x => $"{x}").Join(" ")} | {maybes.Select(x => $"{x ?? -1}").Join(" ")}");
    }

    static void Long()
    {
        List<int> xs = [];
        for (var i = 0; i < 300000; i++) xs.Add(i ^ 0x55);
        var sum = 0L;
        foreach (var x in xs) sum += x;
        for (var i = 0; i < xs.Count; i += 1000) xs[i] = -xs[i];
        var least = 0;
        foreach (var x in xs) least = Math.Min(least, x);
        Console.WriteLine($"{xs.Count} {sum} {least}");
        List<Tagged> tags = [];
        for (var i = 0; i < 50000; i++) tags.Add(new Tagged(new Point(i, -i), i % 2 == 0 ? "even" : $"odd {i}"));
        Console.WriteLine($"{tags.Count} {tags[49999]} {tags.Where(tag => tag.Tag == "even").Count}");
        while (xs.Count > 5) xs.RemoveAt(xs.Count - 1);
        Console.WriteLine(Of(xs));
    }

    static void Graph()
    {
        var first = new Node { Value = 1 };
        var second = new Node { Value = 2, Next = [first] };
        first.Next.Add(second);
        first.Next.Add(first);
        var at = first;
        List<int> seen = [];
        for (var i = 0; i < 8; i++)
        {
            seen.Add(at.Value);
            at = at.Next[i % at.Next.Count];
        }
        Console.WriteLine($"{Of(seen)} {first.Next[0] == second} {first.Next[1] == first} {second.Next[0] == second}");
        // Many objects, most of them dropped at once.
        var kept = new Node { Value = 0 };
        for (var i = 0; i < 100000; i++)
        {
            var next = new Node { Value = i };
            if (i % 1000 == 0) kept.Next.Add(next);
        }
        Console.WriteLine($"{kept.Next.Count} {kept.Next[99].Value} {kept.Next.Sum(node => node.Value)}");
    }

    static void Library()
    {
        List<int> xs = [5, 3, 8, 1, 9, 2];
        Console.WriteLine($"{Of(xs.Where(x => x > 2))} {Of(xs.Select(x => x * x))} {xs.Any(x => x == 8)} {xs.All(x => x > 0)} {xs.Any(x => x > 100)}");
        Console.WriteLine($"{xs.IndexOrNull(x => x == 1) ?? -1} {xs.FirstOrNull(x => x > 5) ?? -1} {xs.FirstOrNull(x => x > 50) ?? -1} {xs.Contains(9)} {xs.Contains(4)}");
        Console.WriteLine($"{Of(xs.Take(2))} {Of(xs.Take(100))} {Of(xs.Skip(4))} {Of(xs.Skip(100))} {xs.Sum(x => x)} {xs.Sum(x => x / 2f)} {xs.Sum(x => x * 0.1)}");
        Console.WriteLine($"{Of(Lists.Repeat(7, 4))} {xs.Count(x => x % 2 == 1)}");
        List<string> words = ["pear", "fig", "apple"];
        Console.WriteLine($"{words.FirstOrNull(word => word.StartsWith("f")) ?? "none"} {words.FirstOrNull(word => word == "") ?? "none"} {words.Contains("fig")}");
    }

    static void Containers()
    {
        Dictionary<string, List<int>> map = [];
        foreach (var word in "the cat the dog a cat the end".SplitBy(" "))
        {
            if (!map.ContainsKey(word)) map[word] = [];
            map[word].Add(map[word].Count);
        }
        Console.WriteLine($"{map.Pairs().Select(pair => $"{pair.Key}:{pair.Value.Count}").Join(" ")} {map.Count}");
        map.Remove("the");
        Console.WriteLine($"{map.Pairs().Select(pair => pair.Key).Join(" ")} {map.GetOrNull("the") == null} {(map.GetOrNull("cat") is { } cats ? cats.Count : 0)}");
        Dictionary<Point, string> names = [(new Point(1, 2), "a"), (new Point(2, 1), "b")];
        names[new Point(1, 2)] = "c";
        Console.WriteLine($"{names[new Point(1, 2)]} {names.GetOrNull(new Point(0, 0)) ?? "none"} {names.Count}");
        Dictionary<long, double> many = [];
        for (var i = 0L; i < 2000L; i++) many[i * 4294967296L] = i;
        for (var i = 0L; i < 2000L; i += 3L) many.Remove(i * 4294967296L);
        var sum = 0.0;
        foreach (var pair in many.Pairs()) sum += pair.Value;
        Console.WriteLine($"{many.Count} {sum}");
        HashSet<Kind> kinds = [Kind.B];
        kinds.Add(Kind.B);
        kinds.Add(Kind.A);
        Console.WriteLine($"{kinds.Count} {kinds.Contains(Kind.A)} {kinds.Items().Select(kind => $"{kind}").Join(" ")}");
        Queue<int> queue = [];
        for (var i = 0; i < 100; i++)
        {
            queue.Enqueue(i);
            if (i % 3 == 2) _ = queue.Dequeue();
        }
        Console.WriteLine($"{queue.Count} {queue.Peek()} {queue.Items().Count}");
        var grid = Grid<int>.Make(4, 3, 7);
        grid[1, 2] = 5;
        grid[3, 0] += grid[1, 2];
        Console.WriteLine($"{grid[1, 2]} {grid[3, 0]} {grid[0, 0]} {grid.Width()} {grid.Height()} {grid.Has(4, 0)} {grid.Has(3, 2)}");
    }

    static void Sorting()
    {
        List<Tagged> tags = [];
        for (var i = 0; i < 30; i++) tags.Add(new Tagged(new Point(i * 7 % 5, i * 11 % 13), $"{i}"));
        Console.WriteLine(tags.OrderBy(tag => tag.At.X).Select(tag => tag.Tag).Join(" "));
        Console.WriteLine(tags.OrderByDescending(tag => tag.At.Y).Select(tag => tag.Tag).Join(" "));
        Console.WriteLine(tags.OrderBy(tag => tag.Tag).Select(tag => tag.Tag).Join(" "));
        List<float> floats = [1f, float.NaN, -0f, 0f, float.NegativeInfinity, 1e30f, -1f];
        Console.WriteLine($"{floats.OrderBy(x => x).Select(x => $"{x}").Join(" ")} | {floats.OrderByDescending(x => x).Select(x => $"{x}").Join(" ")}");
        List<bool> bools = [true, false, true];
        Console.WriteLine(bools.OrderBy(x => x).Select(x => $"{x}").Join(" "));
    }
}
