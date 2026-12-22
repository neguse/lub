// Patterns, switches, loops with names, and the library through the forms of the language.
namespace BindFlow;

record struct Hit(int By);
record struct Miss();
record struct Words(string Of);
union Event(Hit, Miss, Words);
union Tree(int, Pair);
class Pair { public required Tree Left; public required Tree Right; }
enum Kind { A, B, C }
interface INamed { string Name(); int Twice(int n); }
class Dog : INamed { public required string Called; public string Name() => Called; public int Twice(int n) => n * 2; }
class Cat : INamed { public int Lives = 9; public string Name() => $"cat{Lives}"; public int Twice(int n) { Lives -= 1; return n + n; } }

static class Program
{
    static int Sum(Tree tree) => tree switch { int n => n, Pair p => Sum(p.Left) + Sum(p.Right) };
    static string Say(Event e)
    {
        switch (e)
        {
            case Hit h:
                if (h.By > 5) return "big";
                break;
            case Miss: return "miss";
            case Words w: return w.Of;
        }
        return "small";
    }
    static string Of(Kind a, bool b) => (a, b) switch { (Kind.A, _) => "A", (Kind.B or Kind.C, true) => "BC+", (Kind.B, false) => "B-", (Kind.C, false) => "C-" };
    static string Number(int? n) => n switch { null => "none", 0 => "zero", 1 or 2 => "few", -1 => "minus", _ => "many" };
    static string Word(string s) => s switch { "a" => "first", "b" or "c" => "next", _ => s };
    static int Loops()
    {
        var sum = 0;
    outer:
        for (var i = 0; i < 10; i++)
        {
            for (var j = 0; j < 10; j++)
            {
                if (j == 5) continue outer;
                if (i == 7) break outer;
                if (j % 2 == 0) continue;
                sum += i * j;
            }
        }
        var k = 0;
        while (true)
        {
            k++;
            if (k > 20) break;
            switch (k % 3)
            {
                case 0: continue;
                case 1: sum += 1; break;
                default: sum += 2; break;
            }
        }
        while (k > 0) k -= 3;
        return sum * 100 + k;
    }
    static string Find(List<Event> all)
    {
        foreach (var e in all)
            if (e is Hit h && h.By > 1) return $"hit {h.By}";
        return "nothing";
    }
    static string Early(Event e)
    {
        if (e is not Hit h) return "no hit";
        return $"{h.By} {h}";
    }
    static string Maybe(Event? e) => e is Hit or Miss ? "hit or miss" : e is { } x ? Early(x) : "null";
    // Behind a return a name has a value where its pattern fits, as everywhere.
    static int Behind(int? n)
    {
        return 3;
        if (n is not { } some) return 4;
        return some;
    }
    static int Endless(int n)
    {
        while (true) n = n + 1;
    }
    static void Main()
    {
        Tree tree = new Pair { Left = 1, Right = new Pair { Left = 2, Right = 3 } };
        Console.WriteLine($"{Sum(tree)}");
        List<Event> all = [new Hit(1), new Miss(), new Words("w"), new Hit(9)];
        foreach (var e in all) Console.WriteLine($"{Say(e)} {Early(e)} {Maybe(e)}");
        Console.WriteLine($"{Find(all)} {Maybe(null)} {Loops()}");
        Kind Kind = Kind.B;
        Console.WriteLine($"{Of(Kind, true)} {Kind == Kind.B} {Behind(1)} {(all.Count > 100 ? Endless(1) : 2)}");
        foreach (var kind in Enum.GetValues<Kind>()) Console.WriteLine($"{kind} {Of(kind, true)} {Of(kind, false)}");
        Console.WriteLine($"{Number(null)} {Number(0)} {Number(2)} {Number(-1)} {Number(9)} {Word("a")} {Word("c")} {Word("zz")}");
        List<INamed> named = [new Dog { Called = "Rex" }, new Cat { }];
        foreach (var one in named) Console.WriteLine($"{one.Name()} {one.Twice(4)} {one.Name()}");
        var count = 0;
        foreach (var n in named.Select(x => x.Twice(count + 1))) count += n;
        Console.WriteLine($"{count}");
        Dictionary<Hit, string> map = [(new Hit(1), "one"), (new Hit(2), "two"), (new Hit(1), "uno")];
        Console.WriteLine($"{map.Count} {map[new Hit(1)]} {map.ContainsKey(new Hit(3))} {map.GetOrNull(new Hit(2)) ?? "?"} {map.GetOrNull(new Hit(5)) ?? "?"}");
        foreach (var (key, value) in map.Pairs()) Console.WriteLine($"{key} {value}");
        HashSet<Event> set = [new Hit(1), new Miss(), new Hit(1), new Words("a"), new Words("a")];
        Console.WriteLine($"{set.Count} {set.Contains(new Miss())}");
        var grid = Grid<int>.Make(3, 2, 7); grid[1, 1] = 4; grid[2, 0] += 1;
        Console.WriteLine($"{grid[1, 1]} {grid[2, 0]} {grid[0, 0]} {grid.Width()}");
        int? maybe = 3; Console.WriteLine($"{maybe == 3} {maybe == null} {maybe != 4} {(maybe is { } m ? m + 1 : 0)}");
        maybe = null; Console.WriteLine($"{maybe == null} {maybe ?? 5}");
        Console.WriteLine($"{new Hit(1) == new Hit(1)} {new Hit(1) != new Hit(2)} {named[0] == named[0]} {named[0] == named[1]} {Kind.A == Kind.B}");
        var sorted = all.Where(e => e is Hit).OrderByDescending(e => e is Hit h ? h.By : 0).Select(e => Say(e)).Join("|");
        Console.WriteLine(sorted);
    }
}
