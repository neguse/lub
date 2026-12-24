// Methods of a value on every kind of place, where one that sets a field stands next to each: no call here has one that sets its own field.
namespace BindStanding;

record struct Pos(int X, int Y)
{
    public int Plus(int n) => X + n;
    public int By(IMover mover) => mover.Move(1) + X;
    public int With(Func<int, int> what) => what(X);
    public int SetHere()
    {
        S.Here = new Pos(X, Y);
        return Y;
    }
    public int SetAt(Ship ship)
    {
        ship.At = new Pos(X, Y);
        return Y;
    }
    public int Twice() => SetHere() + SetHere();
    public static Pos operator +(Pos a, Pos b) => new Pos(a.X + b.SetHere(), a.Y + b.Y);
}
record struct Pair(Pos A, Pos B);
interface IMover { int Move(int n); }
class Still : IMover { public int Move(int n) => n; }
class Mover : IMover
{
    public Pos Last = new Pos(1, 1);
    public int Move(int n)
    {
        Last = new Pos(n, n);
        return n;
    }
}
class Ship
{
    public Pos At = new Pos(1, 1);
    public Pos Old = new Pos(1, 1);
    public int Move(int n)
    {
        At = new Pos(n, n);
        return n;
    }
}
static class S
{
    public static Pos Here = new Pos(1, 1);
    public static Pos There = new Pos(1, 1);
    public static readonly Pos First = new Pos(1, 1);
    public static List<Pos> All = [];
    public static Pair Pair = new Pair(new Pos(1, 1), new Pos(2, 2));
    public static int SetThere(int n)
    {
        There = new Pos(n, n);
        return n;
    }
}
static class Tools
{
    static int Call(IMover mover) => mover.Move(3);
    static int Handed(Pos pos, Func<int, int> what) => pos.With(what) + S.First.With(what) + S.All[0].With(what);
    static int First(Pos pos, Ship ship)
    {
        var a = pos.Plus(1);
        var b = S.Here.Plus(S.SetThere(2));
        var c = S.There.Plus(S.First.SetHere());
        var d = S.First.Plus(pos.Twice());
        var e = ship.At.Plus(S.SetThere(4));
        var f = ship.Old.Plus(ship.Move(5));
        var g = S.All[0].Plus(ship.At.SetHere());
        var h = S.Pair.A.Plus(S.Pair.B.SetHere());
        return a + b + c + d + e + f + g + h;
    }
    static int Second(Pos pos, Ship ship, Mover mover)
    {
        var a = pos.By(mover);
        var b = S.Here.By(mover);
        var c = ship.At.By(new Still { });
        var d = mover.Last.Plus(S.SetThere(1));
        var e = S.There.With(x => x + ship.Move(x));
        var f = ship.Old.With(x => ship.Move(x));
        var g = S.Here.SetAt(ship);
        var h = (S.Here + S.There).Plus(Call(mover));
        return a + b + c + d + e + f + g + h + Handed(pos, x => S.SetThere(x));
    }
}
