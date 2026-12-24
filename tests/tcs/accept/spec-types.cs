// Chapters 5 and 6: every kind of type, and every kind of declaration.
namespace Dungeon;

interface IActor
{
    string Name();
    void Hurt(int amount, bool isMagic);
}

interface IWatcher<T>
{
    void See(T seen);
}

enum Element { Fire, Water, Wind, }

record struct Vec2(float X = 0, float Y = 0)
{
    public const int Parts = 2;
    static readonly Vec2 One = new Vec2(1, 1);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator -(Vec2 a) => new Vec2(-a.X, -a.Y);
    public static Vec2 operator *(Vec2 a, float b) => new Vec2(a.X * b, a.Y * b);
    public static Vec2 operator *(float a, Vec2 b) => b * a;

    public static Vec2 operator /(Vec2 a, float b)
    {
        return a * (1 / b);
    }

    public static Vec2 operator %(Vec2 a, Vec2 b) => new Vec2(a.X % b.X, a.Y % b.Y);

    public float LengthSquared() => X * X + Y * Y;
    public Vec2 Next() => this + One;
}

record struct Pair<A, B>(A First, B Second);

record struct Nothing();

record struct Hit(int Damage, Element? Element = null, string? By = null);

record struct Miss();

union Attack(Hit, Miss);

union Tree<T>(T, List<Tree<T>>)
{
    public int Count() => this switch
    {
        T => 1,
        List<Tree<T>> branches => branches.Sum(branch => branch.Count()),
    };
}

union Event(Attack, string, int)
{
    const int Loudest = 16;
    static readonly Vec2 Origin = new Vec2(0);

    public static int Limit() => Loudest;
    public static Vec2 Root() => Origin;
}

union Nobody(Miss, Nothing)
{
}

class Knight : IActor, IWatcher<Hit>
{
    public required string Title;
    public int Hp = 10;
    public Vec2 At = new Vec2(1, 2);
    public IActor? Target = null;
    public List<Pair<int, string>> Bag = [];
    bool hasSeen = false;

    public string Name() => Title;

    public void Hurt(int damage, bool isMagic)
    {
        if (!isMagic) Hp -= damage;
    }

    public void See(Hit hit) => Hurt(hit.Damage, false);

    public bool HasSeen<T>(IWatcher<T> watcher, T thing)
    {
        watcher.See(thing);
        return hasSeen;
    }
}

class Shelf<T>
{
    List<T> items = [];

    public void Put(T item) => items.Add(item);
    public T Get(int at) => items[at];
    public int Count() => items.Count;
}

static class Elements
{
    static int asked = 0;
    static readonly Dictionary<Element, string> Names = [(Element.Fire, "fire"), (Element.Water, "water")];

    public static string? Name(this Element element)
    {
        asked++;
        return Names.GetOrNull(element);
    }

    public static bool IsStrong(this Element element, Element other) => element < other || element == Element.Wind;

    public static int All() => Enum.GetValues<Element>().Count;
}

static class Use
{
    static (int Low, int High)? Range(List<int> numbers)
    {
        if (numbers.Count == 0) return null;
        var low = numbers[0];
        var high = numbers[0];
        foreach (var number in numbers)
        {
            low = Math.Min(low, number);
            high = Math.Max(high, number);
        }
        return (low, high);
    }

    static (int Least, int Most) Teeth() => (2, 32);
    static (long Least, double Most) Lengths() => Teeth();

    static double Values(byte small, int whole, long big, float real, double fine, bool isLong)
    {
        double sum = small;
        sum += whole + big;
        return isLong ? sum + real * fine : sum;
    }

    static T Pick<T>(bool isFirst, T first, T second) => isFirst ? first : second;

    static int Twice(Func<int, int> step, int start) => step(step(start));

    static Attack Swing(Random random) => random.Next(2) == 0 ? new Miss() : new Hit(3, Element.Fire, "sword");

    // What is left out has the value behind the =
    static Hit Cast(int power, Element element = Element.Fire, Element foe = Element.Wind, Element? weak = Element.Water, string? by = null, Event? before = null) =>
        new Hit(before == null || element == foe ? power : power + 1, weak ?? element, by);

    static void Play()
    {
        var knight = new Knight { Title = "Sir", Hp = 12 };
        IActor actor = knight;
        actor.Hurt(1, isMagic: false);
        var shelf = new Shelf<IActor> { };
        shelf.Put(knight);
        Event happened = 3;
        happened = "rest";
        Attack swing = Swing(new Random { Seed = 1 });
        happened = swing;
        happened = Cast(4).Damage + Cast(4, by: "wand", before: happened).Damage;
        if (Range([3, 1, 2]) is { } range) Console.WriteLine($"{range.Low} {range.High}");
        var (first, _) = Range([5]) ?? (0, 0);
        Console.WriteLine($"{Lengths().Most}");
        Vec2? place = knight.At;
        int? wound = swing switch { Hit hit => hit.Damage, Miss => null };
        Tree<string> tree = "leaf";
        List<Tree<string>> branches = [tree, "other"];
        tree = branches;
        Console.WriteLine($"{Twice(x => x * 2, first)} {Pick(true, "a", "b")} {Pick<long>(true, 1, 2)} {place == null} {wound ?? 0}");
        Console.WriteLine($"{Element.Fire.Name() ?? "none"} {Element.Fire.IsStrong(Element.Wind)} {tree.Count()} {Values(1, 2, 3, 4, 5, happened is Attack)}");
    }
}
