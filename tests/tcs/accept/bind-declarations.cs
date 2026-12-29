// Chapters 5 to 7: declarations of every kind, and what may stand in them.
interface IFirst { int Get(); }
interface ISecond { int Get(); string Other(int by); }
interface IBox<T> { T Open(); void Fill(T one); }
interface IPair { (int Low, int High) Pair(); }

// One method does what two interfaces ask for.
class Both : IFirst, ISecond, IPair
{
    public int Get() => 3;
    public string Other(int amount) => $"{amount}";
    public (int Low, int High) Pair() => (1, 2);
}
class Numbers<K> : IBox<int>, IBox2<K>
{
    int held = 0;
    public int Open() => held;
    public void Fill(int one) => Set(one);
    void Set(int one) { held = one; }
    public K Same(K one) => one;
}
interface IBox2<T> { T Same(T one); }
class Shelf : IBox<List<string?>> { public List<string?> Open() => []; public void Fill(List<string?> one) { } }

record struct Nothing();
record struct Cell(int X, int Y = 2, string Name = "", float Size = 1);
record struct Look(int X, string? Name = null, Kind Kind = Kind.Slime);
// Around a list, a class or a union a value can hold itself.
record struct Leaf(List<Leaf> Below, Node? Up, Tree Around);
class Node { public Leaf? Leaf = null; public Node? Next = null; }
union Tree(int, Leaf, Pair<Tree>);
// Its cases lead back to it through all the ways in which the types can stand.
union Turned<A, B, C, D, E, F>(int, Turned<B, A, C, D, E, F>, Turned<B, C, D, E, F, A>);
// Each has names of eight times the length for the next one. Nobody asks for one that is too long.
class Eight<A, B, C, D, E, F, G, H> { }
union Long1<T>(Long2<Eight<T, T, T, T, T, T, T, T>>, int);
union Long2<T>(Long3<Eight<T, T, T, T, T, T, T, T>>, int);
union Long3<T>(Long4<Eight<T, T, T, T, T, T, T, T>>, int);
union Long4<T>(Long5<Eight<T, T, T, T, T, T, T, T>>, int);
union Long5<T>(Long6<Eight<T, T, T, T, T, T, T, T>>, int);
union Long6<T>(Long7<Eight<T, T, T, T, T, T, T, T>>, int);
union Long7<T>(Long8<Eight<T, T, T, T, T, T, T, T>>, int);
union Long8<T>(Long9<Eight<T, T, T, T, T, T, T, T>>, int);
union Long9<T>(Long10<Eight<T, T, T, T, T, T, T, T>>, int);
union Long10<T>(Long11<Eight<T, T, T, T, T, T, T, T>>, int);
union Long11<T>(Long12<Eight<T, T, T, T, T, T, T, T>>, int);
union Long12<T>(T, bool);
// The one that is as large as a value may be is behind a pointer in the other, whichever of them stands first.
record struct Two<T>(T A, T B);
union First(Large, int);
union Large(First, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<byte>>>>>>>>>>>);
union Larger(Last, Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<Two<byte>>>>>>>>>>>);
union Last(Larger, int);
class Pair<T> { public required T Left; public required T Right; public Pair<T>? Next = null; }
record struct Money(long Cents)
{
    public static readonly Money None = new Money(0);
    const int Digits = 2;
    public static Money operator +(Money a, Money b) => new Money(a.Cents + b.Cents);
    public static Money operator -(Money a, Money b) => new Money(a.Cents - b.Cents);
    public static Money operator -(Money a) => new Money(-a.Cents);
    public static Money operator *(Money a, long by) => new Money(a.Cents * by);
    public static Money operator *(long by, Money a) => a * by;
    public static double operator /(Money a, Money b) => (double)a.Cents / b.Cents;
    public static bool operator %(Money a, int by) => a.Cents % by == 0;
    public string Show() => $"{Cents / 100}.{Cents % 100:D2}, {Digits}";
}
enum Kind { Bat, Slime }

static class More
{
    public static string Name(this Kind kind) => kind switch { Kind.Bat => "bat", Kind.Slime => "slime" };
    public static int Total(this List<int> all) => all.Sum(one => one);
    public static T Last<T>(this List<T> all) => all[all.Count - 1];
    public static int Of(this IFirst first, int by) => first.Get() * by;
    public static bool Is(this int? number, int other) => number == other;
    public static bool IsThere(this Both? both) => both != null;
    public static int Got(this IFirst? first) => first is { } one ? one.Get() : 0;
    public static T Opened<T>(this IBox<T>? box, T other) => box is { } one ? one.Open() : other;
    public static int Width(this IBox<List<string?>> box) => box.Open().Count;
    public static Cell Moved(this Cell cell, int by) => cell with { X = cell.X + by, Y = by };
}

static class Use
{
    const int Lives = 3;
    const string Title = "cave";
    const byte Small = Lives * 80;
    static readonly int? Never = null;
    static readonly List<Kind> kinds = [Kind.Bat];
    static int score = Lives;

    static int Many(int a, int b = Lives, long c = 4, string d = Title, float g = 'a', byte h = 7) => a + b;
    static int Few(int a, Kind kind = Kind.Slime, int? most = null) => a;

    static void Calls(List<int> all, Both both, Money money)
    {
        _ = Many(1);
        _ = Many(1, 2, 3);
        _ = Many(1, c: 3, b: 2);
        _ = Many(b: 1, a: 2, g: 4, h: 8);
        _ = Many(1, d: "other");
        _ = Few(3);
        _ = Few(1, most: 3, kind: Kind.Bat) + Few(2, Kind.Slime, null) + new Look(1, "a", Kind.Bat).X;
        _ = all.Total() + all.Last() + More.Total(all) + all.Select(one => $"{one}").Last().Utf8().Count;
        Both? none = null;
        _ = both.IsThere() || none.IsThere();
        IFirst? first = null;
        _ = both.Got() + first.Got() + More.Got(both) + new Numbers<int> { }.Opened(4) + new Shelf { }.Width();
        _ = both.Of(3) + (all.FirstOrNull(one => one > 3).Is(4) ? 1 : 0) + new Cell(1).Moved(3).X;
        _ = ((money + money * 3 - 2 * money) / -money, money % 3);
        money += money;
        money *= 3;
        score += Small;
        kinds.Add(Kind.Slime);
        _ = Never ?? score;
    }

    static void Boxes(Numbers<string> box)
    {
        IBox<int> ints = box;
        ints.Fill(3);
        IBox2<string> same = box;
        _ = same.Same("a");
        _ = ints.Open();
        _ = new Pair<Pair<int>> { Left = new Pair<int> { Left = 1, Right = 2 }, Right = new Pair<int> { Right = 1, Left = 2 } };
        Tree tree = new Leaf([], null, 3);
        tree = new Pair<Tree> { Left = tree, Right = 4 };
        _ = new Nothing() == new Nothing();
    }
}
