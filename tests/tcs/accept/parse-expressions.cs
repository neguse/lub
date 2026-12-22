namespace Expressions;

record struct Cell(int X, int Y);
record struct Look(string Name, int Size = 12, bool IsBold = false);
class Box
{
    public int Width = 1;
    public List<Cell> Cells = [];
    public Cell At = new Cell(0, 0);
    public Box? Inner = null;

    public Box Self() => this;
    public int Of(int a, int b = 2, int c = 3) => this.Width + a * b - c;
}

static class Every
{
    static int Numbers(int a, int b, int c)
    {
        var x = a + b * c - a / b % c;
        x += a << 1 + b >> 2 >>> 1;
        x -= a & b | c ^ a;
        x = (a + b) * c - (a - (b - c));
        x = ((a));
        return -x + ~a - -b * - -c - ~-a;
    }

    static bool Bools(int a, int b, bool c, bool d)
    {
        var x = a < b == c || a >= b && !c != d;
        x = a <= b | c & d ^ a > b;
        x = !(a == b) && !!c || (c || d) && a + 1 < b << 2;
        return x == (a != b) ? c : !d;
    }

    static int Choices(int? a, int? b, bool c, bool d)
    {
        var x = a ?? b ?? 3;
        x = c ? 1 : d ? 2 : 3;
        x = c ? d ? 1 : 2 : 3;
        x = a ?? (c ? 1 : 2);
        x = a ?? throw new Exception("no a");
        x = a ?? b ?? throw new Exception("neither");
        x = c ? throw new Exception("c") : 1;
        x = c ? 1 : throw new Exception($"{x}");
        return a == null || b != null ? x : a ?? 1 + 2;
    }

    static string Names(int x) => x switch
    {
        1 => "one",
        2 or 3 => "few",
        _ => throw new Exception($"{x}")
    };

    static int Withs(Cell cell, Box box)
    {
        var a = cell with { X = 1 };
        var b = cell with { X = 1, Y = a.X, };
        var c = box.At with { X = 3 } with { Y = 4 };
        var d = b switch { _ => 1 } + 1;
        var e = -c.X switch { 1 => 2, _ => 3, } * 2;
        return (cell with { X = 2 }).X + d + e;
    }

    static int Casts(int a, float b, long c, double d, byte e)
    {
        var x = (int)b + (int)-b * (int)(b + 1);
        var y = (long)a << 3;
        var z = (float)x / (float)a;
        var w = (double)(float)d;
        byte v = (byte)(a & 0xFF);
        return (int)c + (int)y + (int)z + (int)w + v + (int)e + -(int)d;
    }

    static int Behind(Box box, List<Box> boxes, Grid<int> grid)
    {
        var a = box.Width + box.Self().Self().Width + boxes[0].Cells[1].X;
        a += grid[1, 2] + grid[a, box.Width + 1] + new Box { }.Width + new Cell(1, 2).X + (box).Width;
        a += box.Of(1) + box.Of(1, 2) + box.Of(1, c: 4) + box.Of(a: 1, b: 2, c: 3) + box.Of(c: 1, a: 2);
        a += int.MaxValue / 2 - int.MinValue / 4 + "a b".Chars().Count;
        return a + Every.Numbers(1, 2, 3) + Grid<int>.Make(3, 3, 0).Width() + Lists.Repeat(1, 2)[0];
    }

    static List<int> Made(List<int> more)
    {
        var a = new Look("a");
        var b = new Look("b", 3, IsBold: true);
        var c = new Box { Width = 3, Cells = [new Cell(1, 2), b == a ? new Cell(1, 1) : new Cell(2, 2)] };
        var d = new Box { Width = c.Width, Inner = new Box { }, };
        var e = new List<List<int>> { };
        List<Cell> f = [];
        List<int> g = [1];
        List<int> h = [1, 2, .. g, .. d.Width > 1 ? g : more, 3,];
        HashSet<string> i = ["a", "b"];
        Dictionary<string, Cell> j = [("a", new Cell(1, 2)), ("b", new Cell(3, 4))];
        return [.. h, .. more.Where(x => x > 1), e.Count + f.Count + i.Count + j.Count];
    }

    static int Functions(List<int> numbers)
    {
        var a = numbers.Select(x => x + 1);
        var b = numbers.Select((x) => (x, x * 2));
        var c = Fold(numbers, 0, (sum, x) => sum + x);
        var d = Call(() => 3);
        var e = numbers.Select(x => numbers.Where(y => y > x)).Select(list => list.Count);
        var f = numbers.Select(x => x > 1 ? "a" : "b");
        var g = Call(make: () => c);
        return a.Count + b.Count + d + e.Count + f.Count + g;
    }

    static T Call<T>(Func<T> make) => make();
    static S Fold<T, S>(List<T> list, S start, Func<S, T, S> add)
    {
        var state = start;
        foreach (var item in list) state = add(state, item);
        return state;
    }

    static (int Low, int High) Tuples(int a)
    {
        var (b, c) = (a, a + 1);
        (int Low, int High) d = (b, c);
        return d.Low < 3 ? (d.High, (b)) : (1, 2);
    }
}
