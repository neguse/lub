//---- a comparison behind a comparison (2.5)
static class Cells { static bool In(int a, int b, int c) => a < b < c; } //! bool and int
//---- a minus that takes away from something, and one in front of a call (3)
static class Ints { public static int Same(this int x) => x; }
static class Cells
{
    static int A(int x) => x -2147483648; //! does not fit
    static int B() => -2147483648.Same(); //! does not fit
}
//---- a name in its own initial value (4.2)
class Bag { public List<int> all = []; }
static class Bags
{
    static List<int> all = [];
    static void Show()
    {
        foreach (var all in all) { } //! all
    }
}
//---- a type in the initial value of a local of its name (4.2)
static class Maps { static void Show() { var Grid = Grid<int>.Make(8, 8, 0); } } //! Grid
//---- a lambda with a pattern that gives its own parameter again (4.2)
static class Bags { static int Sum(List<int?> all) => all.Select(one => one is { } one ? 1 : 0).Count; } //! already an one
//---- the names of type parameters (4.2)
class Shelf<T>
{
    int item = 0;
    void Lock() { }
    public Lock Give<Lock>(Lock x) => x; //! Lock is a member of Shelf
    public List<T> Some(List<T> all) => all.Select(T => T); //! T is a type parameter
}
//---- a variable of its type with a ? (4.2)
enum Kind { Bat, Slime }
static class Kinds { static bool IsBat(Kind? Kind) => Kind == Kind.Bat; } //! may be null
//---- where a tuple can not be written (5.5)
record struct Box<T>(T Value);
static class Pairs
{
    static (List<(int A, int B)> Rows, int N) Rows() => ([], 1); //! a tuple stands only
    static int Count(List<(int A, int B)> all) => all.Count; //! a tuple stands only
    static int Wrap() { Box<(int A, int B)>? box = null; return 1; } //! a tuple stands only
}
//---- one part of a tuple after the other (5.5)
static class Pairs { static int Sum() { var ((a, b), c) = ((1, 2), 3); return a + b + c; } } //! a name or _
//---- tuples with other names (5.3, 5.5, 10)
static class Pairs
{
    static (string Key, string Word)? Cut() => "k=v".Cut("="); //! may be null
    static List<(int A, int B)> Rows(List<int> all) => all.Select(x => (x, x)); //! write [.. xs]
}
//---- a member of the type behind a ? (5.3)
class Bat { public int Hp() => 5; }
static class Bats
{
    public static int Hp(this Bat? bat) => 3;
    static int Show(Bat? bat) => bat.Hp(); //! may be null
}
//---- a character and a byte (5.7)
static class Bytes
{
    static void Add(byte b) { b += 'a'; } //! byte
    static byte Choose(bool on, byte small) => on ? 'd' : small; //! byte
}
//---- names and defaults through an interface (6.1)
interface IFly { int Up(int by); }
class Bat : IFly { public int Up(int height = 3) => height; }
static class Bats
{
    static int A(IFly fly) => fly.Up(height: 1); //! height
    static int B(IFly fly) => fly.Up(); //! by
    static int C(Bat bat) => bat.Up(by: 1); //! by
}
//---- a static class as a part and as a case (6.2)
static class Tools { }
record struct Part(Tools A); //! static class
union Two(Tools, int); //! static class
//---- one name for two parameters of an interface (6.6)
interface IFly { int Up(int by, int by); } //! by
//---- a value with a T in it (6.7)
record struct Box<T>(T Value);
class Bag<T>
{
    public bool Same(Box<T> a, Box<T> b) => a == b; //! T
    public string Show(Box<T> a) => $"{a}"; //! T
}
//---- a number that is no constant (7.1)
static class Numbers
{
    const float Root = Math.Sqrt(2); //! const
    static readonly float Other = Math.Sqrt(2); //! const
}
//---- a static that stands further down, through a new object (7.1)
record struct Cell(int X, int Y);
class Bat
{
    public Cell At = Home;
    static Bat first = new Bat { }; //! further down
    static readonly Cell Home = new Cell(1, 2);
}
//---- a character in front of two operators (7.4)
record struct Scaled(int N)
{
    public static Scaled operator *(int a, Scaled b) => new Scaled(a * b.N);
    public static Scaled operator *(float a, Scaled b) => new Scaled((int)a * b.N);
}
static class Scales { static Scaled Show(Scaled scaled) => 'a' * scaled; } //! 2 operators
//---- the same field of other types, and a Func that is handed on (9)
record struct Pos(int X) { public int Move(int by) => X + by; }
class Box<T>
{
    public required T Item;
    public Pos At = new Pos(1);
}
static class Boxes
{
    static Pos at = new Pos(1);
    static int Call(Func<int> f) => f();
    static int Set(Box<string> box)
    {
        box.At = new Pos(2);
        return 1;
    }
    static int A(Box<int> a, Box<string> b) => a.At.Move(Set(b)); //! another value
    static int B(Func<int> f) => at.Move(Call(f)); //! another value
}
//---- what has no one type (11)
static class Choices
{
    static (int Low, int High) Range() => (1, 2);
    static void Show(bool on, int? none)
    {
        var a = on ? Range() : (0, 0); //! different types
        var b = on ? 1L : none; //! different types
    }
}
//---- a list of lists as an argument (11)
static class Lists2
{
    static List<T> Same<T>(List<T> all) => all;
    static int Show() => Same([[1, 2], [3]]).Count; //! no type by itself
}
//---- a null beside a string, in the place of a union (11)
record struct Hit(int N);
union Mark(Hit, string);
static class Marks { static Mark? Of(int k) => k switch { 0 => "y", 1 => null, _ => "x" }; } //! without anything in it
//---- a tuple that may be missing, and the rest with its ? (13)
static class Cuts
{
    static int A(string text) => text.Cut("=") switch { { } x => 1, null => 2 }; //! switch
    static int B(int? a) => a switch { 1 => 1, var n => n }; //! may be null
}
//---- what is left out (20)
static class Left
{
    static int A() { const int n = 3; return n; } //! const
    static void B(List<int> all) { foreach (var _ in all) { } } //! _
    static int C() { var a = (low: 1, high: 2); return 1; } //! names
}
