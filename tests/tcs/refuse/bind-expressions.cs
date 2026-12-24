//---- signs and what stands around them
class Bat { }
enum Kind { Bat, Slime }
record struct Cell(int X);
union Some(int, string);
static class Tools
{
    static void Show(int n, long l, float f, double d, bool isOpen, string text, Bat bat, Kind kind, Cell cell, Some some, List<int> all)
    {
        _ = n + isOpen; //! +
        _ = isOpen * isOpen; //! *
        _ = f & 1; //! &
        _ = d | d; //! |
        _ = n ^ f; //! ^
        _ = f << 1; //! <<
        _ = 1 << l; //! <<
        _ = 1 >> f; //! >>
        _ = isOpen < isOpen; //! <
        _ = text < text; //! <
        _ = kind < n; //! <
        _ = bat < bat; //! <
        _ = -isOpen; //! -
        _ = -text; //! -
        _ = ~f; //! ~
        _ = ~isOpen; //! ~
        _ = !n; //! !
        _ = isOpen && n; //! int
        _ = text || isOpen; //! string
        _ = bat + bat; //! +
        _ = cell + cell; //! +
        _ = all + all; //! +
        _ = some == some; //! Some
        _ = all == all; //! List<int>
        _ = n == text; //! ==
        _ = n == isOpen; //! ==
        _ = kind == n; //! ==
        _ = cell == n; //! ==
        _ = bat == cell; //! ==
        _ = bat == null; //! never null
    }
}
//---- numbers that become others only when it is written
static class Tools
{
    static void Show(int n, long l, float f, double d, byte b)
    {
        int a1 = l; //! (int)
        int a2 = f; //! (int)
        int a3 = 1.5; //! (int)
        long a4 = f; //! (long)
        float a5 = d; //! (float)
        float a6 = 1.5; //! f behind
        byte a7 = n; //! (byte)
        byte a8 = 256; //! fit
        byte a9 = -1; //! fit
        byte b1 = b + b; //! (byte)
        byte b2 = b + 1; //! (byte)
        byte b3 = 1L; //! (byte)
        long c1 = n;
        float c2 = l;
        double c3 = f;
        byte c4 = 255;
        byte c5 = 100 + 100;
        int? c6 = b;
    }
}
//---- casts
class Bat { }
enum Kind { Bat, Slime }
static class Tools
{
    static void Show(int n, string text, Bat bat, Kind kind, bool isOpen, int? maybe)
    {
        _ = (int)text; //! string
        _ = (int)bat; //! Bat
        _ = (int)isOpen; //! bool
        _ = (long)maybe; //! may be null
        _ = (byte)256; //! byte
        _ = (int)1e10; //! int
        _ = (byte)(-1); //! byte
        _ = (long)1e30; //! long
        _ = (int)null; //! null
        _ = (byte)n;
        _ = (int)1.9;
    }
}
//---- constants that do not fit
static class Tools
{
    static void Show()
    {
        _ = 2147483647 + 1; //! fit
        _ = -2147483648 - 1; //! fit
        _ = 2147483647 * 2; //! fit
        _ = 9223372036854775807L + 1; //! fit
        _ = 1 / 0; //! zero
        _ = 1 % 0; //! zero
        _ = -(-2147483648); //! fit
        _ = (-2147483648) / -1; //! fit
        _ = 1.0 / 0;
        _ = 1 << 31;
        _ = 1 << 40;
    }
}
//---- where [ ] stands
class Bat { }
static class Tools
{
    static int Count(List<int> all) => all.Count;
    static void Show(List<int> all, List<string> words, HashSet<int> set)
    {
        int a = [1]; //! [ ]
        List<int> b = [.. words]; //! string
        List<long> c = [.. all];
        List<byte> c2 = [.. all]; //! byte
        List<int> d = [.. 3]; //! List
        List<int> e = [.. set]; //! .Items()
        Queue<int> f = [1]; //! queue
        Dictionary<string, int> g = [("a", 1), 3]; //! int
        Dictionary<string, int> h = [(1, 1)]; //! int
        HashSet<string> i = [1]; //! int
        Bat j = []; //! [ ]
        Grid<int> k = []; //! Grid
        _ = Count([1, "a"]); //! string
        List<int> l = [1L]; //! long
        string m = ["a"]; //! [ ]
    }
}
//---- what a lambda sees and does
class Bat { public int Hp = 3; }
record struct Cell(int X)
{
    public List<int> A(List<int> all) => all.Select(one => one + X); //! the value itself
    public List<int> B(List<int> all) => all.Select(one => one + this.X); //! the value itself
    public List<int> C(List<int> all) => all.Select(one => one + Twice()); //! the value itself
    int Twice() => X * 2;
}
union Some(int, string)
{
    public List<int> A(List<int> all) => all.Select(one => one + Twice()); //! the value itself
    int Twice() => 2;
}
static class Tools
{
    static int Call(Func<int, int> make) => make(3);
    static void Run(Func<int> make) { _ = make(); }
    static void Show(List<int> all, int more)
    {
        _ = Call(() => 3); //! 1 value
        _ = Call((a, b) => 3); //! 1 value
        _ = Call(a => "a"); //! string
        _ = Call(a => null); //! null
        _ = Call(3); //! int
        _ = Twice(a => 3); //! int
        Run(() => Run(() => 3)); //! Run
        _ = all.Where(one => one); //! int
        _ = all.Where(one => one > all); //! >
    }
    static int Twice(int number) => number * 2;
}
//---- how a Func is called
static class Tools
{
    static int A(Func<int, int> make) => make(); //! 1 argument
    static int B(Func<int, int> make) => make("a"); //! string
    static string C(Func<int, int> make) => make(3); //! int
    static int D(Func<int, int> make) => make(1, 2); //! 1
}
//---- where a nothing is used
static class Tools
{
    static void A() { }
    static int B() => A(); //! nothing
    static int C() => Twice(A()); //! nothing
    static bool D() => A() == A(); //! nothing
    static string E() => $"{A()}"; //! nothing
    static List<int> F() => [A()]; //! nothing
    static int G(bool isOpen) => isOpen ? A() : 3; //! nothing
    static int Twice(int number) => number * 2;
}
//---- the keys and the places of what is indexed
static class Tools
{
    static int A(List<int> all) => all[1L]; //! long
    static int B(List<int> all) => all["a"]; //! string
    static int C(Dictionary<string, int> all) => all[1]; //! int
    static int D(HashSet<int> all) => all[1]; //! [ ]
    static int E(Grid<int> all) => all[1]; //! 2 values
    static int F(int all) => all[1]; //! [ ]
}
