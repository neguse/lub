// A method of a value while something sets the place from which the value came: what C# copies too, and what nothing sets.
namespace BindStanding;

record struct Pos(int X, int Y)
{
    public int Move()
    {
        S.Pos = new Pos(100, 0);
        S.Pair = new Pair(new Pos(200, 0), 0);
        S.All[0] = new Pos(300, 0);
        return X;
    }
    public int Plus(int n) => X * 1000 + n;
    public int With(Func<int, int> what) => what(X) * 1000 + X;
    public Pos Turned() => new Pos(Y, X);
    public static Pos operator +(Pos a, Pos b) => new Pos(a.X * 1000 + b.X, a.Y * 1000 + b.Y);
}
record struct Pair(Pos At, int N) { public Pos Sum() => At + At.Turned(); }
record struct Idle();
record struct Walk(int N);
union State(Idle, Walk)
{
    public int Step()
    {
        if (this is Walk walk)
        {
            S.State = new Idle();
            return walk.N + Number();
        }
        S.State = new Walk(3);
        return Number() - 1;
    }
    public int Number() => this switch { Idle => 0, Walk walk => walk.N };
}
interface IMover { int Move(Ship ship); }
class Ship : IMover
{
    public Pos At = new Pos(1, 2);
    public Pos Last = new Pos(3, 4);
    public int Moves = 0;
    public int Step()
    {
        Moves++;
        At = At + new Pos(Moves, Moves);
        return Moves;
    }
    public int Move(Ship ship) => Last.Plus(ship.Step()) + Last.Turned().Plus(Step());
}
static class S
{
    public static Pos Pos = new Pos(1, 1);
    public static Pair Pair = new Pair(new Pos(1, 1), 0);
    public static State State = new Idle();
    public static List<Pos> All = [];
    public static readonly Pos First = new Pos(5, 6);
    public static Dictionary<string, Pos> Named = [];
    public static int Bump()
    {
        Pos = new Pos(Pos.X + 10, 7);
        Pair = new Pair(Pos, 1);
        All[0] = Pos;
        Named["a"] = Pos;
        return 3;
    }
}
static class Tools { public static int Far(this Pos pos, int n) => pos.X * 1000 + n; }
static class Program
{
    static void Main()
    {
        S.All = [new Pos(1, 1), new Pos(2, 2)];
        S.Named["a"] = new Pos(1, 1);
        var pos = S.Pos;
        Console.WriteLine($"a local: {pos.Move()} {pos.Plus(S.Bump())} {pos} {S.Pos}");
        Console.WriteLine($"a readonly static: {S.First.Move()} {S.First.Plus(S.Bump())} {S.First.With(x => x + S.Bump())} {S.Pos}");
        Console.WriteLine($"an extension: {S.Pos.Far(S.Bump())} {S.Pos}");
        Console.WriteLine($"a part: {S.Pair.At.Move()} {S.Pair.At.Plus(S.Bump())} {S.Pair.Sum()}");
        Console.WriteLine($"an item: {S.All[0].Move()} {S.All[0].Plus(S.Bump())} {S.All[0].With(x => x + S.Bump())}");
        Console.WriteLine($"of a dictionary: {S.Named["a"].Plus(S.Bump())} {S.Named["a"].Move()}");
        Console.WriteLine($"an operator: {(S.Pos + S.First).Plus(S.Bump())} {S.Pos + new Pos(S.Bump(), 1)}");
        Console.WriteLine($"with: {(S.Pos with { Y = S.Bump() }).Turned()} {S.Pos == new Pos(S.Bump(), 7)}");
        foreach (var one in S.All) Console.WriteLine($"of a loop: {one.Plus(S.Bump())} {one.Move()}");
        Console.WriteLine($"nothing sets it: {S.Pos.Turned()} {S.Pos.Plus(S.Pos.X)} {S.Pos.With(x => x + S.Pos.Y)}");
        var state = S.State;
        Console.WriteLine($"a union: {state.Step()} {S.State.Number()} {state.Number()}");
        state = S.State;
        Console.WriteLine($"a union: {state.Step()} {S.State.Number()} {state.Number()}");
        var ship = new Ship { };
        IMover mover = ship;
        Console.WriteLine($"another field: {mover.Move(ship)} {ship.At} {ship.At.Plus(ship.Moves)} {ship.Last.With(x => x + ship.Step())}");
    }
}
