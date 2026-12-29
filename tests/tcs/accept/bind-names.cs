// Chapter 4: which thing a name means.
namespace Caves;

enum Kind { Bat, Slime }
// A type of the own namespace comes before the one of the library with the same name.
record struct Random(int Seed);
interface IActor { int Act(int by); }

class Enemy : IActor
{
    public Kind Kind = Kind.Slime;
    public Random Random = new Random(3);
    int hp = 3;
    static int count = 0;

    public int Act(int by)
    {
        var kind = Kind.Bat;
        if (Kind == Kind.Bat) return by;
        return kind == Kind ? hp : this.hp + by;
    }
    public static Enemy Make(Kind Kind)
    {
        count++;
        return new Enemy { Kind = Kind, hp = Kind == Kind.Bat ? 1 : 2 };
    }
    public int Hidden(int hp) => this.hp + hp + Seen(hp);
    int Seen(int Seen) => Seen * 2;
    public static int Count() => count;
    // The same type sees what is not public, also in another object.
    public bool IsLike(Enemy other) => other.hp == hp && other.Seen(1) == Seen(1);
}

// A name in front of a point that is meant as the type uses no value: a lambda here has no `this`, and a local may still be without one.
record struct Look(Kind Kind, int Size)
{
    public int CountOf(List<Kind> all) => all.Where(one => one == Kind.Bat).Count;
    public static bool IsBat(Mood? mood) => mood is Kind Kind ? Kind == Kind.Bat : Kind.Bat == Kind.Slime;
}

union Mood(Kind, int);

static class Rooms
{
    static int Beside(bool isOpen, List<int> all)
    {
        if (isOpen)
        {
            var size = 3;
            return size;
        }
        else
        {
            var size = 4;
            _ = size;
        }
        for (var i = 0; i < 3; i++) { }
        for (var i = 0L; i < 3; i++) { }
        foreach (var one in all) _ = one;
        foreach (var one in all) { var size = one; _ = size; }
        while (all.FirstOrNull(one => one > 3) is { } found) return found;
        while (all.FirstOrNull(one => one > 4) is { } found) return found;
        return 0;
    }

    static int Lambdas(List<int> all, int one)
    {
        var count = all.Where(one => one > 3).Select(one => one * 2).Count;
        var sum = all.Sum(n => all.Where(m => m > n).Sum(m => m + one));
        List<int?> holes = [1, null];
        var some = holes.Sum(hole => hole is { } there ? there : 0) + holes.Sum(hole => hole is { } there ? there : 1);
        return count + sum + some;
    }

    static int Sections(int n, int? maybe)
    {
        switch (n)
        {
            case 1:
                var first = n;
                return first;
            case 2:
                var second = n + 1;
                return second;
            default: break;
        }
        // What a condition gives a name is there behind the statement too.
        if (maybe is not { } known) return 3;
        if (n > 4) return known;
        var isThere = maybe is { } again && again > 3;
        return isThere ? known + 1 : known;
    }

    static int Loops(List<int> all)
    {
        var sum = 0;
    all: foreach (var a in all) foreach (var b in all)
        {
            if (a == b) continue all;
            if (a > 5) break all;
            sum += b;
        }
    down: while (sum > 3)
        {
            sum--;
            if (sum == 7) break down;
        }
        return sum;
    }

    static int Types(Enemy enemy) => enemy.Kind == Kind.Bat ? Enemy.Count() : enemy.Random.Seed;
}

static class Own
{
    // With its type in front a local is there in its own value already, and stands for its type there.
    static int Typed()
    {
        Kind Kind = Kind.Bat;
        Enemy Enemy = Enemy.Make(Kind);
        return Enemy.Act(Kind == Kind.Bat ? 1 : 2);
    }

    // Two loops that do not meet have one name, and one has the name of a local.
    static int Loops(List<int> all)
    {
        var sum = 0;
        if (all.Count > 3)
        {
        sum: foreach (var one in all) { if (one == 3) continue sum; sum += one; }
        }
        else
        {
        sum: foreach (var one in all) { if (one == 4) break sum; sum += one; }
        }
        return sum;
    }
}

record struct Crate<T>(T X)
{
    public static int Two() => 2;
}
union Held(Crate<int>, string);

// A method hides the type of its name only when it has as many T's.
static class Hall
{
    static int Crate<T, U>(T x, U y) => 1;
    static int Of(Held held) => Crate<int>.Two() + (held switch { Crate<int> => 1, string => 2 }) + Crate(1, 2);
}
static class Shed
{
    static int Crate(int x) => 1;
    static int Of(Held held) => Crate<int>.Two() + (held switch { Crate<int> => 1, string => 2 }) + Crate(1);
}

// With < > behind it the name is that of the type, also beside a parameter that is called the same.
static class Store
{
    static int Of(Crate<int> Crate) => Crate.X + Crate<int>.Two();
}

static class Reading
{
    // The names of parameters may differ from those of the interface, and an object goes where its interface stands.
    static int Of(IActor actor) => actor.Act(by: 3);
    static int All() => Of(new Enemy { }) + new Enemy { }.Act(4) + Enemy.Make(Kind.Bat).Hidden(3);
}

// What the errors say to write.
record struct Told(int X, int Y = Told.Top) { const int Top = 3; }
static class Telling
{
    static int None() => 1;
    static int Three(int a, int b, int c) => a;
    static int Take(Func<int> f) => f();
    static int TakeThree(Func<int, int, int, int> f) => f(1, 2, 3);
    static int Of() => Take(() => None()) + TakeThree((x1, x2, x3) => Three(x1, x2, x3));
    static void Of2(byte k, int n, int? maybe)
    {
        k += (byte)5L;
        k += (byte)n;
        var most = int.MaxValue;
        n = most + 1;
        _ = maybe == null;
        int? some = null;
    }
    const double Half = 0.5;
    const byte Letter = (byte)'a';
    static int Ask(byte k) => k switch { 98 => 1, Letter => 2, _ => 3 };
    static int Next(this int n) => n + 1;
    static int Cast(byte k, byte? maybe, int n, float f, bool on)
    {
        k = (byte)(k + 1);
        k = (byte)(maybe ?? n);
        k = (byte)(on ? n : k);
        k = (byte)(n switch { 1 => n, _ => k });
        k += (byte)(n + 1);
        k = (byte)-n;
        k = (byte)~n;
        k = (byte)Next(n);
        k = (byte)'a';
        n = (int)5L;
        n = (int)(5L + 5);
        n = ((int)'a').Next();
        f = -1.5f;
        f = (float)-(1.5);
        f = (float)(f * 1.5);
        f = (float)Half;
        f = (float)(Half * 1e300);
        var both = on ? ((int)'a', 1) : ('b', 2);
        List<int> all = [1, 2];
        return all.Count;
    }
}
