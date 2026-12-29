//---- a field that gets another value while a method of its value runs on it
static class S
{
    public static Pos Pos = new Pos(1, 1);
    public static Pair Pair = new Pair(new Pos(1, 1), 0);
    public static State State = new Idle();
    public static List<Pos> All = [];
    public static readonly Pos First = new Pos(1, 1);
    public static Pos Never = new Pos(1, 1);
    public static int Bump()
    {
        Pos = new Pos(Pos.X + 10, 0);
        return 0;
    }
    public static int BumpAll()
    {
        Pair = new Pair(new Pos(9, 9), 0);
        All[0] = new Pos(9, 9);
        return Bump();
    }
}
record struct Pair(Pos At, int N);
record struct Pos(int X, int Y)
{
    public int Move()
    {
        S.Pos = new Pos(100, 0);
        return X;
    }
    public int Plus(int n) => X + n;
    public int Outer() => Inner() * 1000 + X;
    int Inner() => Move();
    public static Pos operator +(Pos a, Pos b) => new Pos(a.X + b.X, S.Bump());
}
static class Tools
{
    public static int Far(this Pos pos, int n) => pos.X + n;
    static void Show()
    {
        _ = S.Pos.Move(); //! S.Pos gets another value in Pos.Move before Move is done with it; put it into a local first
        _ = S.Pos.Plus(S.Bump()); //! S.Pos gets another value in S.Bump before Plus is done with it
        _ = S.Pos.Outer(); //! in Pos.Move before Outer is done
        _ = S.Pos.Plus((S.First + S.First).X); //! in S.Bump
        _ = S.Pos.Plus(S.First.Far(S.All.Count(one => one.Move() > 0))); //! in Pos.Move
        _ = S.Pos.Plus(1);
        _ = S.Never.Move();
        _ = S.First.Plus(S.BumpAll());
        _ = S.Pos.Far(S.Bump());
        _ = S.Pair.At.Plus(S.BumpAll());
        _ = S.All[0].Plus(S.BumpAll());
        _ = (S.Pos + S.Pos).Move();
        _ = (S.Pos with { Y = S.Bump() }).Move();
        var pos = S.Pos;
        _ = pos.Move() + pos.Outer() + pos.Plus(S.Bump());
    }
    static int Read()
    {
        S.State.Step(); //! S.State gets another value in State.Step before Step is done with it
        var state = S.State;
        state.Step();
        return S.State.Number();
    }
}
union State(Idle, Walk)
{
    public void Step()
    {
        if (this is Idle) S.State = new Walk(3);
    }
    public int Number() => this is Walk walk ? walk.N : 0;
}
record struct Idle();
record struct Walk(int N);
//---- beside something else that is wrong, as long as the call does not come to that
record struct Pos(int X)
{
    public int Plus(int n) => X + n;
}
class Ship
{
    public Pos At = new Pos(1);
    public int Step() { At = new Pos(2); return 1; }
    public int Wrong() => nothing; //! there is no nothing here
    public int Both() { At = new Pos(3); return Wrong(); }
    public int Ask(IStep step) => step.Next();
    public int Go() => At.Plus(Step()); //! Ship.At gets another value in Ship.Step before Plus is done with it
    public int GoOn() => At.Plus(Both());
    public int GoWrong() => At.Plus(Wrong()) + At.Plus(1);
    public int GoFar(IStep step) => At.Plus(Ask(step));
    public IStep Make() => new Two { };
    public int GoHere() => At.Plus(Step()) + nothing; //! there is no nothing here
}
interface IStep { int Next(); }
class One : IStep
{
    public required Ship Of;
    public int Next() => Of.Step();
}
class Two : IStep { public int Next() => nothing; } //! there is no nothing here
//---- beside a type that can not be
record struct Pos(int X)
{
    public int Plus(int n) => X + n;
}
class Ship
{
    public Pos At = new Pos(1);
    public int Step() { At = new Pos(2); return 1; }
    public int Count(HashSet<List<int>> all) => Step() + all.Count; //! can not be compared
    public int Go() => At.Plus(Step()); //! Ship.At gets another value in Ship.Step before Plus is done with it
}
//---- a field of an object, whichever it is
class Ship
{
    public Pos Pos = new Pos(1, 1);
    Pos last = new Pos(1, 1);
    int moves = 0;
    void Go(Ship other)
    {
        _ = Pos.Plus(Step()); //! Ship.Pos gets another value in Ship.Step
        _ = other.Pos.Plus(Step()); //! Ship.Pos
        _ = last.Plus(Step());
        _ = last.Plus(new Ship { Pos = new Pos(2, 2) }.moves);
        _ = Pos.Plus(new Ship { Pos = new Pos(2, 2) }.moves);
        Pos = new Pos(Pos.Plus(1), 0);
        last = Pos;
    }
    int Step()
    {
        moves++;
        Pos = new Pos(moves, 0);
        return moves;
    }
}
record struct Pos(int X, int Y) { public int Plus(int n) => X + n; }
//---- through an interface, every class that is one
interface IStep { int Step(Ship ship); int Rest(Ship ship); }
interface IOther { int Step(Ship ship); }
class Ship { public Pos Pos = new Pos(1, 1); }
class Quiet : IStep
{
    public int Step(Ship ship) => 1;
    public int Rest(Ship ship) => 1;
}
class Loud : IStep
{
    public int Step(Ship ship)
    {
        ship.Pos = new Pos(5, 5);
        return 1;
    }
    public int Rest(Ship ship) => 1;
}
class Other : IOther { public int Step(Ship ship) => 1; }
record struct Pos(int X, int Y)
{
    public int Plus(int n) => X + n;
    public int By(IStep step, Ship ship) => step.Step(ship) + X;
}
static class Tools
{
    static void Show(Ship ship, IStep step, IOther other)
    {
        _ = ship.Pos.Plus(step.Step(ship)); //! Ship.Pos gets another value in Loud.Step
        _ = ship.Pos.By(new Quiet { }, ship); //! Ship.Pos gets another value in Loud.Step
        _ = ship.Pos.Plus(step.Rest(ship));
        _ = ship.Pos.Plus(other.Step(ship));
        _ = ship.Pos.Plus(new Quiet { }.Step(ship));
    }
}
//---- what a Func from outside does, nobody knows
static class S { public static Pos Pos = new Pos(1, 1); }
record struct Pos(int X, int Y)
{
    public int Then(Func<int, int> then) => then(X);
    public int Plus(int n) => X + n;
}
static class Tools
{
    static int Bump(int n)
    {
        S.Pos = new Pos(n, n);
        return n;
    }
    static int Show(List<int> xs, Func<int, int> then)
    {
        _ = S.Pos.Then(then); //! S.Pos may get another value in then before Then is done with it; put it into a local first
        _ = S.Pos.Plus(then(1)); //! S.Pos may get another value in then before Plus
        _ = S.Pos.Then(x => then(x) + 1); //! may get another value in then
        _ = S.Pos.Then(x => x + 1);
        _ = S.Pos.Then(x => Bump(x)); //! S.Pos gets another value in Tools.Bump before Then is done with it
        _ = xs.Select(x => S.Pos.Plus(Bump(x))); //! in Tools.Bump
        _ = xs.Select(x => S.Pos.Plus(x));
        var pos = S.Pos;
        return pos.Then(then) + pos.Then(x => Bump(x));
    }
    static int Start(List<int> xs) => Show(xs, x => Bump(x));
}
//---- with types for the T's
class Box<T>
{
    public required Pair<T> Pair;
    public T Swap(T one)
    {
        var old = Pair.A;
        Pair = new Pair<T>(one, one);
        return old;
    }
    public T Ask(T one) => Pair.First(Swap(one)); //! Box.Pair gets another value in Box.Swap before First is done with it
}
record struct Pair<T>(T A, T B) { public T First(T other) => A; }
static class Tools
{
    static void Show(Box<int> numbers, Box<string> names)
    {
        _ = numbers.Ask(1);
        _ = names.Ask("a");
        _ = numbers.Pair.First(numbers.Swap(1)); //! Box.Pair
    }
}
