//---- a value has its fields and its methods, in the order of the text
class Bird
{
    public float Speed = 1;
    float hidden = 2;
    public static int Count = 0;
    public const int Most = 3;
    public void Flap() { hidden += 1; }
    void Hide() { }
    public static Bird Make() => new Bird { };
}
class Game
{
    void Run()
    {
        var bird = new Bird { };
        bird.
        //   ^= Speed Flap
    }
}
//---- the next line belongs to nothing of it
class Bird { public float Speed = 1; public int Hp = 2; }
class Game
{
    void Run(Bird bird, Bird other, float dt)
    {
        bird.
        //   ^= Speed Hp
        other.Speed += dt;
        bird.Sp
        //   ^= Speed Hp
        other.Hp = 3;
    }
}
//---- a type has what belongs to it
class Bird
{
    public float Speed = 1;
    public static int Count = 0;
    public static readonly List<int> Rows = [1];
    public const int Most = 3;
    static int secret = 0;
    public void Flap() { secret += 1; }
    public static Bird Make() => new Bird { };
}
static class Paint { public static void Ball(int x) { } }
class Game
{
    void Run()
    {
        Bird.
        //   ^= Count Rows Most Make
        Paint.
        //    ^= Ball
    }
}
//---- its own type shows what it hides from others
class Bird
{
    float hidden = 2;
    static int secret = 0;
    void Meet(Bird other)
    {
        other.
        //    ^= hidden Meet
        Bird.
        //   ^= secret
    }
}
//---- the names of an enum
enum Kind { Bat, Slime }
class Game
{
    void Run(Kind kind)
    {
        var next = Kind.
        //              ^= Bat Slime
        kind.
        //   ^=
    }
}
//---- the parts of a record struct, and what else it has
record struct Cell(int X, int Y)
{
    public const int Size = 16;
    public int Sum() => X + Y;
    public static Cell operator +(Cell a, Cell b) => new Cell(a.X + b.X, a.Y + b.Y);
}
class Game
{
    void Run(Cell cell)
    {
        cell.
        //   ^= X Y Sum
        Cell.
        //   ^= Size
        (cell + cell).
        //            ^= X Y Sum
    }
}
//---- a name that is a value and a type has both
enum Kind { Bat, Slime }
record struct Cell(int X, int Y) { public static Cell Of(int x) => new Cell(x, x); }
class Enemy
{
    public Kind Kind = Kind.Bat;
    public Cell Cell = new Cell(1, 2);
    void Run()
    {
        Kind.
        //   ^= Bat Slime
        Cell.
        //   ^= X Y Of
    }
}
//---- the parts of a tuple
class Game
{
    static (int Low, int High) Ends() => (1, 2);
    void Run()
    {
        var ends = Ends();
        ends.
        //   ^= Low High
        ends.
        //   ^ Low: part int
    }
}
//---- what may be null has nothing, and says why
class Bird { public float Speed = 1; }
class Game
{
    Bird? bird = null;
    void Run()
    {
        bird.
        //   ^=
        bird.
        //   ^! this may be null; take the Bird out with `is { } x` or ??
        if (bird is { } one) one.
        //                       ^= Speed
    }
}
//---- of what extends a type a null has only what takes it, and nothing that the type itself has by that name
class Bird { public float Speed = 1; }
static class Mine
{
    public static bool IsThere(this Bird? bird) => bird != null;
    public static bool Speed(this Bird? bird) => bird != null;
    public static void Fly(this Bird bird) { }
    public static int Twice(this int? number) => (number ?? 0) * 2;
}
class Game
{
    void Run(Bird? bird, Bird other, List<int>? rows, int? hp)
    {
        bird.
        //   ^= IsThere
        other.
        //    ^= Speed IsThere Fly
        hp.
        // ^= Twice
        rows.
        //   ^! this may be null; take the List<int> out with `is { } x` or ??
    }
}
//---- what is not known has nothing, and says why
class Game
{
    void Run()
    {
        bird.
        //   ^=
        bird.
        //   ^! there is no bird here
        Bat.
        //  ^! there is no Bat here
    }
}
//---- a list has its own methods, then those that extend it
class Bat { public int Hp = 1; }
class Game
{
    void Run(List<Bat> bats)
    {
        bats.
        //   ^ Count Add Insert RemoveAt Clear Where Select -Join -Sqrt
        bats.
        //   ^ Count: field int
        bats.
        //   ^ Where: method (Func<Bat, bool> test) List<Bat>
        bats.
        //   ^ Select: method (Func<Bat, R> make) List<R>
    }
}
//---- a method extends the types that it fits
class Bat { public int Hp = 1; }
static class Mine
{
    public static void Tame(this Bat bat, int by) { }
    public static void Count(this List<Bat> bats) { }
    static void Hidden(this Bat bat) { }
}
class Game
{
    void Run(Bat bat, List<int> rows)
    {
        bat.
        //  ^= Hp Tame
        bat.
        //  ^ Tame: method (int by) void
        rows.
        //   ^ Add -Tame
        Mine.
        //   ^= Tame Count
    }
}
//---- texts and numbers have what extends them
class Game
{
    void Run(string name, int hp)
    {
        name.
        //   ^ Contains SplitBy -Add -Count
        hp.
        // ^ -Contains
        float.
        //    ^= MaxValue MinValue PositiveInfinity NegativeInfinity NaN IsNaN IsFinite
        int.
        //  ^= MaxValue MinValue
        Enum.
        //   ^= GetValues
    }
}
//---- the parameter of a lambda has the type that the method hands it
class Bat { public int Hp = 1; public bool IsBig = true; }
class Game
{
    void Run(List<Bat> bats)
    {
        var big = bats.Where(bat => bat.
        //                              ^= Hp IsBig
        var most = bats.Where(bat => bat.Hp > 1 && bat.
        //                                             ^= Hp IsBig
        var sum = bats.Select(bat => bat.Hp).Where(hp => hp > 1 && bats[hp].
        //                                                                  ^= Hp IsBig
    }
}
//---- also when more has to follow the lambda
class Bat { public int Hp = 1; }
static class Each { public static void Do<T>(List<T> all, Func<T, bool> what, int times) { } }
class Game
{
    void Run(List<Bat> bats)
    {
        Each.Do(bats, bat => bat.
        //                       ^= Hp
    }
}
//---- the type with its arguments filled in
class Box<T>
{
    public required T Held;
    public T Take(T other) => other;
    public static Box<T> Of(T held) => new Box<T> { Held = held };
}
class Game
{
    void Run(Box<List<int>> box)
    {
        box.
        //  ^ Held: field List<int>
        box.
        //  ^ Take: method (List<int> other) List<int>
        Box<string>.
        //          ^ Of: method (string held) Box<string>
    }
}
//---- an interface has its methods
interface IActor { void Act(float dt); bool IsDone(); }
class Game { void Run(IActor actor) { actor.
        //                                  ^= Act IsDone
}}
//---- behind a call, an index and `this`
class Bat { public int Hp = 1; public Bat Next() => this; }
class Game
{
    int turn = 0;
    void Run(List<Bat> bats)
    {
        bats[0].Next().
        //             ^= Hp Next
        bats[turn].
        //         ^= Hp Next
        this.
        //   ^= turn Run
    }
}
//---- in the middle of a line, with all that follows it
class Bat { public int Hp = 1; public int Mp = 1; }
class Game
{
    void Run(Bat bat)
    {
        if (bat. > 3 && bat.Mp < 4) return;
        //      ^= Hp Mp
        var sum = bat.Hp + bat.Mp + 1;
        //            ^= Hp Mp
        Run(bat.);
        //      ^= Hp Mp
        var text = $"{bat.Hp} and {bat.}";
        //                ^= Hp Mp
        var other = $"{bat.Hp} and {bat.}";
        //                              ^= Hp Mp
    }
}
