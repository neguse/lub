// The places where C# has to look ahead to know what it reads.
namespace Spots;

record struct Cell(int X, int Y);
record struct Two(int First, int Second);
record struct Box<T>(T Item)
{
    public T Get() => Item;
}
class Shelf<T>
{
    public List<T> Items = [];
    public static Shelf<T> Make(int count) => new Shelf<T> { };
    public R As<R>(Func<T, R> make) => make(Items[0]);
}

static class Every
{
    static int F(bool a, bool b) => 1;
    static int G<A, B>(int a) => a;
    static T Same<T>(T a) => a;

    // < and > as signs, and around type arguments
    static void Angles(int a, int b, int c, int d, List<int> xs)
    {
        var e = F(a < b, c > d);
        var f = G<int, float>(a);
        var g = F(G<Cell, Cell>(a) < b, c > d);
        var h = a < b && c > d;
        var i = Same<int>(a) < Same<int>(b);
        var j = (a < b) == c > d;
        var k = Same<List<int>>(xs).Count > d;
        var l = Same<List<List<int>>>([xs])[0];
        var m = a < xs.Count;
        var n = xs[a] < b | xs[b] > c;
        var o = Shelf<int>.Make(3).As<float>(x => x);
        var p = Shelf<List<Shelf<int>>>.Make(a >> b);
        var q = a >> b >>> c > d >> 1;
        var r = a > b == c >= d;
        var s = F(a < b, c >> 1 > d);
        a >>= b >> c;
        a >>>= b >>> c;
        List<Box<List<int>>> t = [];
        Dictionary<int, List<int?>>? u = null;
        Box<Box<int>?>? v = null;
        var w = a < b;
        var x = a > b;
        var y = G<int, List<int>>(a) > -b;
        var z = new Box<Box<int>>(new Box<int>(a)).Item.Item < b;
        var (aa, ab) = (a < b, c > d);
        var (ac, ad, ae) = ((a < b), c > d, 1);
        var (af, ag, ah) = (a < b, c < d, a >> b);
        List<bool> ai = [true, a < b, c > d, false];
        foreach (var item in Same<List<int>>(xs)) a = item;
    }

    // ( ) around a value, a cast, a tuple, a lambda
    static void Rounds(int a, int b, float c, List<int> xs)
    {
        var d = (a) + b;
        var e = (a) - b;
        var f = (int)c - b;
        var g = (int)-c;
        var h = (int)(c) + (a);
        var i = (long)(int)c;
        var j = (a + b) * (a - b);
        var k = (float)a / b;
        var l = (a, b);
        var m = ((a, b), (a), (a + b, (c, d)));
        var n = (xs)[0] + (xs).Count + (xs[0]);
        var o = Fold((x, y) => x + y) + Fold((x, y) => (x) + (y)) + Fold((x, y) => (int)(x * c) + y);
        var p = Pair(x => new Two(x, x), 1).Second + Pair(x => new Two(x, (x)), (a)).First;
        var q = !(a < b) && !(a > b) == false;
        var r = ((int)c, (a) < b);
        var s = -(a) - (-b) - -(b);
        var t = Zero(() => (a));
    }
    static int Fold(Func<int, int, int> add) => add(1, 2);
    static Two Pair(Func<int, Two> make, int a) => make(a);
    static int Zero(Func<int> make) => make();

    // ? between two values, behind a type, in front of a list
    static int Questions(bool a, bool b, int? c, Cell? d, List<int> xs)
    {
        int? e = a ? 1 : null;
        Cell? f = d;
        List<Cell?>? g = null;
        (int X, int Y)? h = (1, 2);
        var i = a ? b ? 1 : 2 : 3;
        var j = a ? (b) : (b);
        var k = a ? [1] : xs;
        var l = a ? -1 : ~1 - 1;
        var m = a ? (b ? 1 : 2) : c ?? 3;
        var n = c ?? (a ? 1 : 2);
        var o = a ? xs[0] : xs[1];
        var p = a ? x(1) : x(2);
        var q = c is { } r ? r : 0;
        var s = d is { } cell && cell.X > 1 ? cell.Y : 0;
        var t = (g ?? [])[0];
        var u = (g ?? [d])[0];
        return a ? (1) : (2);
    }
    static int x(int a) => a;
}
