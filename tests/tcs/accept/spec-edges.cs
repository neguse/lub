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
    static int InTuple(int a, int b) => (a, b) switch { ('a', _) => 1, (_, 'b') => 2, _ => 3 };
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
    const float Endless = (float)1e300;
    const int Cut = (byte)255.9;
}
