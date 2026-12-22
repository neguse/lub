// What is evaluated in which order, and how often, wherever Bind puts the parts of an expression into other places.
namespace BindOrder;

class Box { public int N = 0; public List<int> Items = []; public Dictionary<string, int> Map = []; }
record struct P(int A, int B = 7, int C = 9);
static class Program
{
    static List<string> log = [];
    static int T(int n, string what = "t") { log.Add($"{what}{n}"); return n; }
    static Box B(Box b, string what) { log.Add(what); return b; }
    static List<int> L(List<int> xs, string what) { log.Add(what); return xs; }
    static bool Yes(string what) { log.Add(what); return true; }
    static bool No(string what) { log.Add(what); return false; }
    static int Three(int a, int b = 2, int c = 3) => a * 100 + b * 10 + c;
    static void Flush(string title) { Console.WriteLine($"{title}: {log.Join(" ")}"); log.Clear(); }
    static void Main()
    {
        var b = new Box { };
        _ = T(1) + T(2) * T(3) - T(4); Flush("binary");
        _ = Three(T(1), c: T(2), b: T(3)); Flush("named");
        Console.WriteLine($"{Three(T(1), c: T(2), b: T(3))}"); Flush("named value");
        Console.WriteLine($"{Three(4, c: 5)} {Three(1, 1)}");
        b.Items.Add(1); b.Items.Add(2);
        L(b.Items, "list")[T(1)] = T(5); Flush("store item");
        L(b.Items, "list")[T(1)] += T(5); Flush("compound item");
        Console.WriteLine($"{b.Items[1]}");
        L(b.Items, "list")[T(0)]++; Flush("step item");
        B(b, "box").N = T(6); Flush("store field");
        B(b, "box").N += T(6); Flush("compound field");
        B(b, "box").Map[$"k{T(1)}"] = T(2); Flush("store map");
        B(b, "box").Map[$"k{T(1)}"] += T(2); Flush("compound map");
        Console.WriteLine($"{b.N} {b.Map["k1"]} {b.Items[0]}");
        var i = 1;
        i = i + (T(2) + i); Console.WriteLine($"{i}");
        _ = Yes("a") && No("b") && Yes("c"); Flush("and");
        _ = No("a") || Yes("b") || Yes("c"); Flush("or");
        _ = Yes("a") ? T(1) : T(2); Flush("choice");
        var p = new P(T(1), C: T(2), B: T(3)); Flush("new named"); Console.WriteLine($"{p}");
        var q = p with { C = T(5), A = T(6) }; Flush("with"); Console.WriteLine($"{q} {new P(1)}");
        List<int> made = [T(1), .. L([8, 9], "spread"), T(2)]; Flush("list"); Console.WriteLine($"{made.Select(x => $"{x}").Join(",")}");
        var o = new Box { Items = [T(3)], N = T(4) }; Flush("new object"); Console.WriteLine($"{o.N} {o.Items.Count}");
        int? none = null;
        _ = none ?? T(3); Flush("??");
        int? some = 4;
        _ = some ?? T(3); Flush("?? some");
        var (low, high) = (T(1), T(2)); Flush("tuple"); Console.WriteLine($"{low} {high}");
        var x1 = 1; var y1 = 2;
        (int A, int B) pair = (y1, x1);
        x1 = pair.A; y1 = pair.B;
        Console.WriteLine($"{x1} {y1}");
        Console.WriteLine($"{T(1)} {T(2, "u")} {T(3)}"); Flush("text");
        var n = 5;
        n += n * 2 + Set(b, n); Console.WriteLine($"{n}");
        b.N = 1; b.N = b.N + Change(b) + b.N; Console.WriteLine($"{b.N}");
        b.N = 1; b.N += Change(b); Console.WriteLine($"{b.N}");
        List<int> xs = [1, 2, 3];
        xs[0] = Grow(xs); Console.WriteLine($"{xs.Count} {xs[0]}");
        Console.WriteLine($"{xs[0] + Grow(xs) + xs[0]}");
    }
    static int Set(Box b, int n) { b.N = n; return n; }
    static int Change(Box b) { b.N = 100; return 10; }
    static int Grow(List<int> xs) { xs.Add(xs.Count); xs[0] = 50; return 7; }
}
