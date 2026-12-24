// Chapter 5: the types, and what may be done with each of them.
interface IActor { void Act(); }
class Bat : IActor { public int Hp = 3; public Bat? Next = null; public void Act() { } public int Bite(int by) => by; }
record struct Cell(int X, int? Y, Bat? Bat, string Name);
union Pet(Bat, Cell, int);
union Many(bool, byte, int, long, float, double, string, Kind, List<int>, Dictionary<string, Bat>, Pet);
enum Kind { Small, Big }

class Held
{
    public bool A = false;
    public byte B = 255;
    public int C = -2147483648;
    public long D = -9223372036854775808L;
    public float E = 1.5f;
    public double F = 1e300;
    public string G = "";
    public Kind H = Kind.Small;
    public Cell I = new Cell(1, null, null, "");
    public Pet J = 3;
    public Many K = 3L;
    public required Bat L;
    public required IActor M;
    public List<int?> N = [1, null];
    public Dictionary<Kind, List<Pet>> O = [];
    public HashSet<Cell> P = [];
    public Queue<Bat?> Q = [];
    public Grid<byte> R = Grid<byte>.Make(3, 4, 5);
    public Pet? S = null;
    public IActor? T = null;
    public List<int>? U = null;
    public int? V = 3;
}

static class Maybes
{
    static int Of(Bat? bat, int? n, Cell? cell, IActor? actor, Pet? pet, string? word, List<int>? all, long wide)
    {
        if (bat == null || null == n || cell != null) return 0;
        if (n == 3 || 3 == n || n == wide || wide != n || word == "a" || bat == bat.Next2()) return 1;
        if (cell == cell || actor == bat || actor == actor || word == word) return 2;
        if (n is { } a && word is not { } b) return a;
        if (bat is not { } there) return 3;
        there.Next = bat;
        there.Next = null;
        actor = there;
        pet = there;
        pet = 3;
        List<Bat?> bats = [bat, there, null];
        _ = Pass(n, bat);
        long c = n ?? wide;
        double d = n ?? 0.5;
        int? e = n ?? null_();
        byte? small = null;
        byte f = small ?? 7;
        Bat g = there.Next ?? there;
        Bat? h = there.Next ?? there.Next;
        IActor i = there.Next ?? actor ?? there;
        Pet j = pet ?? new Bat { };
        int k = n ?? throw new Exception("nothing");
        Pet l = pet ?? 3;
        List<int> m = all ?? [];
        List<int> o = all ?? [1, 2];
        _ = (c, d, e, f, g, h, i, j, k, l, m, o, bats);
        return n switch { null => 1, 3 => 4, _ => 5 };
    }
    static int? null_() => null;
    static int? Pass(int? n, Bat? bat) => bat is { } there ? there.Hp : n;
    static Bat? Next2(this Bat? bat) => bat is { } there ? there.Next : null;
}

static class Strings
{
    static string Of(string s, int n, float f, Cell cell, Kind kind, bool isOpen, long l, byte b)
    {
        var a = $"{s}{n}{f}{kind}{isOpen}{l}{b}";
        var c = $"{f:F2}{n:D3}{n:X2}{b:X2}{l:X1}{(double)f:F0}{{}}{'a' + 1}{(isOpen ? 1 : 2)}{(n)}";
        var d = $"{(isOpen ? "a" : $"{n}")}{s.Chars().Count}";
        var e = "\"\\\n\u0041";
        return s == a || c != d ? e : s.Utf8().ToTextOrNull() ?? "";
    }
}

static class Tuples
{
    static (int Low, int High) Range(List<int> all) => (all[0], all[all.Count - 1]);
    static (int ItemItem1, int Items) Counted(List<int> all) => (all.Count, all[0]);
    static (int Low, Bat? Bat, List<int> All) Many(bool isOpen)
    {
        if (isOpen) return (1, null, []);
        var three = (2, new Bat { }, 3);
        _ = three;
        return (1, new Bat { }, [1, 2]);
    }
    static (long A, double B)? Wide(int n) => n > 3 ? (n, n) : null;
    static (long Low, long High) Wider(List<int> all) => Range(all);
    static void Use(List<int> all)
    {
        var range = Range(all);
        var (low, high) = Range(all);
        var (_, bat, _) = Many(true);
        (long From, int? To) wider = range;
        (int From, int To) other = range;
        range = other;
        range = (range.High, range.Low);
        List<(int Low, int High)> ranges = [range, (1, 2), Range(all)];
        foreach (var (a, b) in ranges) _ = a + b;
        foreach (var one in ranges) _ = one.Low + low + high;
        if (Wide(3) is { } wide) _ = wide.A + wide.B;
        if (Wide(3) is not { } same) return;
        _ = same.A + wider.From + other.To;
        _ = bat ?? new Bat { };
        _ = all.Select(n => (n, n * 2)).Select(pair => 3);
        Dictionary<int, string> map = [(1, "a")];
        foreach (var (key, value) in map.Pairs()) _ = $"{key}{value}";
    }
}

static class Functions
{
    static int Zero(Func<int> make) => make() + make();
    static int Four(Func<int, long, string, Bat, bool> ask, Bat bat) => ask(1, 2, "", bat) ? 1 : Deeper(ask, bat);
    static int Deeper(Func<int, long, string, Bat, bool> ask, Bat bat) => ask(3, 4, "x", bat) ? 1 : 0;
    static R Through<T, R>(T one, Func<T, R> turn) => turn(one);
    static List<R> Each<T, R>(List<T> all, Func<T, R> turn) => all.Select(one => turn(one));
    static void Use(Bat bat, int n)
    {
        _ = Zero(() => 3) + Zero(() => n) + Four((a, b, c, d) => a > b && c == "" && d.Hp == n, bat);
        _ = Through(3, one => one > 2) && Through("a", a => true);
        _ = Each([1, 2], one => $"{one}").Join("");
        _ = Through<int, long>(3, one => one);
        _ = Through(bat, one => one.Bite(3));
    }
}

static class Characters
{
    const int Either = true ? 1 : 'a';
    const float Other = false ? 1.5f : 'b';
    static int Turn(int n) => n;
    static int Again(int n = Either > 1 ? 'c' : 3, long l = true ? 'd' : 4L) => n;
    static int? Maybe() => 'x';
    static int Of(string s, int n, long l, int? maybe, byte b)
    {
        int a = 'a';
        long c = 'b';
        float d = 'c';
        double? e = 'd';
        List<int> f = ['a', '\n', '\\'];
        List<long?> g = ['a', null];
        byte h = (byte)'a';
        var i = 'a' + 1;
        var j = 'z' - 'a';
        var k = n >= 'a' && 'z' >= n && l == 'x' && maybe == 'y' && b == 'a';
        var m = -'a' + ~'b';
        n += 'a';
        n = 'q';
        _ = (a, c, d, e, f, g, h, i, j, k, m);
        _ = n switch { 'a' => 1, 'b' or 'c' => 2, 3 => 3, _ => 4 } + l switch { 'a' => 1, _ => 2 } + maybe switch { 'a' => 1, null => 3, _ => 2 };
        return Turn('a') + (s.IndexOrNull("a") ?? Turn(98));
    }
}

// C# follows a value from line to line, and takes the ? off the T where it knows that the value is there. So the call says the T, unless
// something else says that the value may be missing.
static class Known
{
    static List<T> One<T>(T it) => [it];
    static List<T> Two<T>(T one, T other) => [one, other];
    static List<T> Same<T>(List<T> all) => all;
    static int Count<T>(T one, List<T> all) => all.Count;
    static Bat? Find(Bat bat) => bat.Next;

    static int Of(List<int> all, List<Bat?> some, Bat bat, bool isOpen)
    {
        Bat? one = new Bat { };
        int? number = 3;
        List<List<Bat?>> lists = [One<Bat?>(one), all.Select<int, Bat?>(n => one)];
        Dictionary<int, Bat?> bats = [];
        lists.Add(bats.Pairs().Select<(int Key, Bat? Value), Bat?>(pair => pair.Value));
        var lows = all.Select<int, (int Low, List<int>? High)>(n => (n, null));
        var a = One(Find(bat));
        var b = One(some[0]);
        var c = Two(null, one);
        var d = Two(one, Find(bat));
        var e = Same([one, .. some]);
        var f = all.Select(n => Find(bat));
        var g = One(isOpen ? one : Find(bat));
        var h = One(number);
        a.Add(null);
        b.Add(null);
        c.Add(null);
        d.Add(null);
        e.Add(null);
        f.Add(null);
        g.Add(null);
        h.Add(null);
        return Count(one, some) + Count(bat, [bat, one ?? bat]) + Count(Find(bat), [one, null]) + lists.Count + lows[0].Low;
    }
}

static class Nested
{
    static List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<int>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>> kept = [];
    static int Count()
    {
        List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<int>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>> local = kept;
        var other = Same<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<List<int>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>(local);
        return local.Count + other.Count;
    }
    static T Same<T>(T one) => one;
}
