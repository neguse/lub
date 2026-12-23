// What docs/tcs/language.md says about the edges of its rules: here is what may be written there. What may not stands in refuse/spec-edges.cs.
namespace Edges;

record struct Cell(int X, int Y = Cell.Top)
{
    const int Top = 3;
    public int Move(int by) => X + by;
}
record struct Box<T>(T Value)
{
    int Uses() => 1;
    public static Box<T> Make(T value) => new Box<T>(value);
    public int Ask(Box<string> other) => other.Uses() + Uses();
}
record struct Wind(float Speed) { public static float operator *(float a, Wind b) => a * b.Speed; }
record struct Scaled(int N) { public static Scaled operator *(int a, Scaled b) => new Scaled(a * b.N); }
record struct Hit(int N);
union Tree(Tree, int);
union Mark(Hit, string);
union Wide(Mark, bool);
enum Kind { Open, Shut }
record struct Gate(int Id, Kind? Kind = Kind.Open);
record struct Rows(List<int> Of, int N);
record struct Told(int N) { public static int operator +(bool a, Told b) => b.N; }
record struct Tail(string Text) { public static string operator +(string a, Tail b) => $"{a}{b.Text}"; }
record struct More(int N) { public static int? operator +(int? a, More b) => a is { } some ? some + b.N : null; }
interface IFly { int Up(int by); }
class Bat : IFly
{
    public Cell At = Home;
    static readonly Cell Home = new Cell(1, 2);
    public int Up(int height = 3) => height;
}
class Bag<T>
{
    public List<T> Items = [];
    public bool Has(T item) => Items.Contains(item);
}
class Pile<T> { public HashSet<Box<T>> Boxes = []; }
class Nest<T>
{
    public required T Of;
    public Nest<Nest<T>> Up() => new Nest<Nest<T>> { Of = this };
    // With an interface that asks for this, whoever has a Nest could go on without an end.
    public void Grow() { _ = Up(); }
}
interface IGrow { void Grow(); }
interface IAsk { int Ask(Func<int, int> f); }
class Asked : IAsk { public int Ask(Func<int, int> f) => f(3); }
class Follower { public Follower? Next = null; }
static class Limits { public const int Most = 9; public const bool Big = true; }

// Chapters 2 to 5
static class Written
{
    static (bool A, bool B, bool C) Compared(int a, int b, int c, int d) => ((a < b), c > d, true);
    static (bool A, bool B) Two(int a, int b, int c, int d) => (a < b, c > d);
    static int Below(int x) => x switch { -1 or Limits.Most => 1, 1 or -2 => 2, _ => 3 };
    static List<List<List<int>>> Deep() => [];
    static string Holes(Cell cell, float f, List<int> all, bool on) => $"{cell with { X = 1 }}{f:F1}}} {all[on ? 0 : 1]} {(on ? 1 : 2)} {"a//b"}";
    static int Named(int Box) => Box<int>.Make(Box).Value;
    static T Same<T>(T value) => value;
    static Bat Give<Bat>(Bat bat) => bat;
    static Box<T> Wrap<T>(T value) => new Box<T>(value);

    static int Hidden()
    {
        var Bat = 3;
        Bat? none = null;
        return none == null ? Bat : 0;
    }

    static int Tuples()
    {
        List<(int Low, int High)> all = [(1, 2)];
        var same = Same<List<(int Low, int High)>>(all);
        var made = Wrap((1, 2));
        var both = ((1, 2), 3);
        var (pair, last) = both;
        var (low, high) = pair;
        var (first, second) = made.Value;
        return same.Count + low + high + last + first + second;
    }

    static int? Behind(int? none, bool on) => none ?? (on ? 3 : null);
    static Scaled Character(Scaled scaled) => 'a' * scaled;
    static int Chosen(bool on, byte small) => on ? 'd' : small;
    static int? Missing(bool on) => on ? 'a' : null;
    static (int X, long Y) Beside(bool on) => on ? (1, 'a') : ('b', 2);
    static int InTuple(int a, int b) => (a, b) switch { ('a', _) => 1, (_, 'b') => 2, _ => 3 };

    static (bool A, bool B, bool C) Apart(int a, int b, int c, int d) => (true, (a < b), c > d);
    static int Pick(bool isFirst, int other) => isFirst ? 1 : other;
    static int Shifted(int a, int b, int c, int d) => Pick(a < b, c >> (d));
    static string Inside(int n, bool on) => $"{n switch { 1 => on ? "a" : "b", _ => "c" }}{"""x"y"""}";
    static int Deepest()
    {
        var n = 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1;
        return n;
    }

    // What stands for a type above is no use of the name.
    static int Later()
    {
        Bat first = new Bat { };
        var Bat = 3;
        return first.Up(1) + Bat;
    }
    static int Typed()
    {
        Grid<int> Grid = Grid<int>.Make(8, 8, 0);
        Kind Kind = Kind.Shut;
        for (var i = 0; i < 2; i++) { }
        for (var i = 0; i < 2; i++) { }
        return Grid[0, 0] + (Kind == Kind.Shut ? 1 : 0);
    }
    static bool Has(Kind? Kind = Kind.Open) => Kind == null;
    static string Shown() => $"{Has()} {new Gate(1).Kind == null}";

    static double Wider(int? n) => n ?? 1.5;
    static byte Given(byte? b) => b ?? (byte)'a';
    static bool IsA(byte? b) => b == 'a';
    static int Around(int? n, Told told) => (n is { } some) + told;
    static bool Equal(int? n) => n is { } some == true && n is not { } other != false | n is { } third;
    static int Pairs(int a, int b, int c, int d)
    {
        var (on, first) = (a < b == c < d, a < (b * c));
        var (second, n) = (a < b, c * d);
        var (_, third) = (on, a < b + c);
        var (fourth, _) = (a < b * 2, (a < b * c));
        return first && second && third && fourth ? n : 0;
    }
    static bool Bare(int? n) => n == (null) && (byte)('a') == 97;
}

// Chapters 6 to 9
static class Used
{
    static Cell at = new Cell(1);
    static readonly Dictionary<string, int> Map = [("a", 1), ("b", 2)];

    static int Up(IFly fly, Bat bat) => fly.Up(by: 1) + bat.Up(height: 1) + bat.Up();
    static int Unasked() => new Bag<List<int>> { }.Items.Count + new Pile<int> { }.Boxes.Count;
    static Tree Grown(Tree tree) => tree is int ? tree : 3;
    static float Blown(float speed, Wind wind)
    {
        speed *= wind;
        return speed;
    }
    static int Paired()
    {
        var pair = ("a", 1);
        Dictionary<string, int> map = [pair];
        return map.Count + Map.Count;
    }
    static bool Alike(IFly fly, IFly? some, Bat? bat) => fly == bat && some == bat;
    static int Moved() => at.Move(new List2 { }.Size());

    const int Far = 3;
    static readonly string? Nick = null;
    static readonly int? Best = null;
    static bool isFirst = Best == null;
    static int rows = new Rows([1], 4).N;
    static int Walk(int Far = Far) => Far + rows;
    static string Name() => isFirst ? Nick ?? "none" : $"{Walk()}";
    static T Used2<T>(T a, T b, bool on)
    {
        _ = a;
        var (first, second) = (a, b);
        List<T> both = [first, second];
        return on ? both[0] : both[1];
    }
    static bool IsTree(Tree tree)
    {
        Tree copy = tree;
        return copy is Tree;
    }
    static string Joined(string text, int? n)
    {
        text += new Tail("!");
        n += new More(2);
        return $"{text}{n ?? 0}";
    }
    static (long Key, double Value) Pair() => (1, 2);
    static int Mapped()
    {
        List<(int A, int B)> all = [(3, 4)];
        Dictionary<long, double> map = [Pair(), all[0], .. all];
        return map.Count;
    }
    static int Deeper(Nest<int> nest, IAsk ask) => nest.Up().Of.Of + ask.Ask(x => x + 1);
}
class List2 { public int Size() => 3; }

// Chapters 10 to 13
static class Chosen
{
    static byte Added(byte b, bool big)
    {
        b += big switch { true => 1, false => 2 };
        return b;
    }
    static byte Known() => Limits.Big ? 1 : 2;
    static (int From, int To) Renamed()
    {
        (int Low, int High) range = (1, 2);
        return range;
    }
    static int Found(int k, int? none, byte b)
    {
        var some = k switch { 0 => 1, 1 => none, _ => b };
        return some ?? 0;
    }
    static Mark? Marked(int k) => k switch { 0 => new Hit(3), 1 => null, _ => "x" };
    static List<Box<int>> Boxes() => [new Box<int>(1)];
    static int Stepped(List<int?> all)
    {
        var sum = 0;
        for (var i = 0; all[i] is { } by; i += by) sum += by;
        return sum;
    }
    static int Nested(int a, int b, bool c) => ((a, b), c) switch { ((1, _), true) => 1, (_, false) => 2, var all => 3 };
    static int Rest(int a, int b)
    {
        switch ((a, b))
        {
            case (1, _): return 1;
            case (_, _): return 2;
        }
    }
    static int Missing(int? a) => a switch { 1 => 1, var n => n ?? 0 };
    static int Endlessly()
    {
    outer:
        while (true)
        {
            while (true) continue outer;
        }
    }
    static int Covered(int a, int b, int c)
    {
        switch (((a, b), c))
        {
            case ((1, 1), _): return 1;
            case ((_, var y), var z): return y + z;
        }
    }
    static int Same(Kind kind) => kind switch { First => 1, Kind.Shut => 2 };
    static int Beside(bool on, int? none, List<int> xs)
    {
        (int A, int? B) pair = (1, none);
        var a = on ? (1, null) : pair;
        var (b, c) = on ? (1, []) : (2, xs);
        var d = on ? (none == 3 ? 1 : null) : none;
        return a.A + b + c.Count + (d ?? 0);
    }
    static T Last<T>(T a, T b) => b;
    static int Size<K, V>(Dictionary<K, V> map) => map.Count;
    static T First2<T>(HashSet<T> set) => set.Items()[0];
    static int Long<T>(List<T>? list) => list is { } some ? some.Count : 0;
    static int Inferred(List<int> xs, Follower? one)
    {
        (int A, int? B) pair = (1, 2);
        var last = Last((1, null), pair);
        var (held, n) = Last((one, 1), (one, 2));
        Dictionary<byte, int> map = [(5, 1)];
        List<Follower> all = [new Follower { }];
        return Last([1], xs).Count + last.A + Size([(1, "a")]) + (int)First2([1, 1L]) + Long(xs) + Long([one, null]) + n + map[5] + all.Select<Follower, Follower?>(x => x.Next).Count;
    }
    static Wide? Wider(bool on, Wide wide) => on ? wide : null;
    const Kind First = Kind.Open;
    const string Plain = $"abc";
    const string Joined = $"{Plain}d";
    const float Endless = (float)1e300;
    const int Cut = (byte)255.9;
}
