// Statics and initial values: which one is there first, what each new object gets, and what is worked out before the program runs.
namespace BindStatics;

record struct Vec(float X, float Y = 0.5f)
{
    public static readonly Vec Up = new Vec(0, 1);
    public static readonly Vec Far = Up with { X = Up.Y + 9 };
    const int Sides = 2;
    public static Vec operator +(Vec a, Vec b) => new Vec(a.X + b.X, a.Y + b.Y);
    public static Vec operator *(Vec a, float by) => new Vec(a.X * by, a.Y * by);
    public static Vec operator *(float by, Vec a) => a * by;
    public static Vec operator -(Vec a) => new Vec(-a.X, -a.Y);
    public static float operator %(Vec a, Vec b) => a.X * b.X + a.Y * b.Y;
    public static int Count() => Sides;
}
enum Kind { Bat, Slime }
class Item
{
    public int Hp = Rules.Lives * 2;
    public List<int> Seen = [Rules.Lives, 7];
    public Vec At = Vec.Up;
    public Item? Next = null;
    public string Name = $"{Rules.Title}!";
    public Kind Kind = Kind.Slime;
    public required int Id;
    public float Half = 1 / 2f + Rules.Lives;
    public Dictionary<Kind, Vec> Map = [(Kind.Bat, new Vec(1))];
}
static class Rules
{
    public const int Lives = Base + 1;
    const int Base = 2 * (int)3.9 - 'a' % 5;
    public const string Title = $"{Word} {Word}";
    const string Word = "go";
    public const bool IsHard = Lives > 3 && Title == "go go";
    public const Kind First = IsHard ? Kind.Slime : Kind.Bat;
    public const long Big = 1L << 40 | 0xFF;
    public const float Third = 1f / 3;
    public static int Score = Lives;
    static List<int> made = Lists.Repeat(Lives, 3);
    static readonly List<Vec> ways = [Vec.Up, Vec.Far, new Vec(Y: 2, X: 1)];
    public static int Sum() => made.Sum(n => n) + ways.Count;
    public static string Ways() => ways.Select(way => $"{way}").Join(" ");
}

static class Program
{
    static int Of(Kind kind) => kind switch { Rules.First => 1, _ => 2 };
    static void Main()
    {
        var a = new Item { Id = 1 };
        var b = new Item { Id = 2, Hp = 1, Next = a };
        a.Seen.Add(9);
        a.Map[Kind.Slime] = Vec.Far;
        Console.WriteLine($"{a.Hp} {b.Hp} {a.Seen.Count} {b.Seen.Count} {a.At} {a.Name} {a.Half} {b.Map.Count} {b.Next == a} {a.Next == null} {a.Kind}");
        Console.WriteLine($"{Rules.Lives} {Rules.Title} {Rules.IsHard} {Rules.First} {Rules.Big} {Rules.Third} {Of(Kind.Slime)} {Of(Kind.Bat)}");
        Rules.Score += 5;
        Rules.Score++;
        Console.WriteLine($"{Rules.Score} {Rules.Sum()} {Rules.Ways()} {Vec.Count()}");
        var at = Vec.Up;
        at += Vec.Far * 2;
        at *= 0.5f;
        Console.WriteLine($"{at} {-at} {2 * at + at} {at % Vec.Up} {Vec.Up}");
    }
}
