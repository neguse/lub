namespace Declarations;

// ---- Classes

class Empty
{
}

interface IActor
{
    void Step(float dt);
    bool IsGone();
    List<int> Near(int x, int y);
}

interface IStore<T>
{
    T Take();
    void Put(T item, List<T> rest);
}

interface INothing { }

class Bat : IActor
{
    public int Hp = 3;
    public required Cell At;
    public required List<Cell> Path;
    Cell? wanted = null;
    float time = 0;
    static int made = 0;
    public static Bat? Last = null;
    const int MostHp = 3;
    public const string Kind = "bat";
    static readonly Cell Up = new Cell(0, 1);
    public static readonly List<int> Steps = [1, 2];

    public void Step(float dt) => Add(dt);
    public bool IsGone() => Hp <= 0;
    public List<int> Near(int x, int y)
    {
        return [x, y, At.X];
    }

    void Add(float dt)
    {
        time += dt;
        made++;
    }

    public static Bat Make(Cell at) => new Bat { At = at, Path = [Up], wanted = at };
    static int Made() => made + MostHp;
}

class Shelf<T> : IStore<T>, INothing
{
    List<T> items = [];

    public T Take()
    {
        var last = items[items.Count - 1];
        items.RemoveAt(items.Count - 1);
        return last;
    }

    public void Put(T item, List<T> rest)
    {
        items = [item, .. rest];
    }

    public Shelf<R> Turn<R>(Func<T, R> make) => new Shelf<R> { items = [] };
}

static class Tools
{
    const int Most = 10;
    static readonly Cell Zero = new Cell(0, 0);
    static int count = 0;

    public static int Sum(this Cell cell) => cell.X + cell.Y;
    public static T Last<T>(this List<T> list) => list[list.Count - 1];
    static bool IsBig(this Cell cell, int from = Most, string why = "", bool isLoud = false, Cell? near = null) => cell.Sum() > from;
    static void Nothing()
    {
    }
    static int Count() => count;
    static (int Low, int High) Ends(List<int> numbers) => (numbers[0], numbers.Last());
    static (Cell From, Cell To)? Way(Cell? to) => to is { } cell ? (Zero, cell) : null;
}

// ---- Values

record struct Title();
record struct Cell(int X, int Y);
record struct Pair<A, B>(A First, B Second);
record struct Look(string Name, int Size = 12, bool IsBold = false, Cell? At = null, float Turn = -1.5f, long Seed = -9223372036854775808L);
record struct Vec2(float X, float Y)
{
    public const float Small = 0.001f;
    const int Parts = 2;
    static readonly Vec2 Hidden = new Vec2(0, 0);
    public static readonly Vec2 Zero = new Vec2(0, 0);

    public float LengthSquared() => X * X + Y * Y;
    public static Vec2 Both(float x) => new Vec2(x, x);
    Vec2 Turned() => new Vec2(-Y, X);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator -(Vec2 a) => new Vec2(-a.X, -a.Y);
    public static Vec2 operator *(Vec2 a, float by) => new Vec2(a.X * by, a.Y * by);
    public static Vec2 operator *(float by, Vec2 a) => a * by;
    public static Vec2 operator /(Vec2 a, float by) { return new Vec2(a.X / by, a.Y / by); }
    public static Vec2 operator %(Vec2 a, float by) => new Vec2(a.X % by, a.Y % by);
}

// ---- Unions and enums

record struct Hit(Cell At, int Power);
record struct Miss();
union Shot(Hit, Miss);
union Tree<T>(Leaf<T>, Branch<T>);
record struct Leaf<T>(T Item);
class Branch<T>
{
    public required List<Tree<T>> Parts;
}
union Datum(long, string, bool, List<Datum>)
{
    public const int Kinds = 4;
    static readonly List<string> Names = ["long", "string", "bool", "list"];

    public bool IsText() => this is string;
    public static Datum Of(int number) => (long)number;
}

enum Side { Left, Right }
enum One { Only, }
enum Many
{
    First,
    Second,
    Third,
}
