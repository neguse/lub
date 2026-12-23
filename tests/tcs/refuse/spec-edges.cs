//---- a comparison behind a comparison (2.5)
static class Cells
{
    static bool In(int a, int b, int c) => a < b < c; //! write a < b && b < c
    static bool Is(int? a, int b) => a < b is { } c; //! write a < b && b < c
}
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
//---- a lambda that hides a variable behind a place where it reads it (4.2)
class Bat { public int? Hp = 3; }
static class Bats
{
    static int A(int? one, List<int> xs) => xs.Select(x => one is { } one ? one : x).Count; //! one already stands for something else
    static int B(Bat one, List<int> xs) => xs.Select(x => one.Hp is { } one ? one : x).Count; //! one already stands for something else
    static int C(int? one, List<int> xs) => xs.Select(x => xs.Select(y => one ?? y).Count + (xs.FirstOrNull(z => z > x) is { } one ? one : x)).Count; //! already
}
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
//---- the elements of a tuple that C# reads as a variable (2.5)
static class Pairs
{
    static void Show(int a, int b, int c, int d)
    {
        var t = (true, a < b, c > d); //! type arguments
        var u = (a < b, c > d, true); //! type arguments
        var v = (true, a < b * c); //! type arguments
        var w = (a < b * c, true); //! type arguments
        var x = (true, a < b, c * d); //! type arguments
        var y = (true, a < b, c < d * a); //! type arguments //! type arguments
    }
}
//---- one + more than there may be (2)
static class Sums
{
    static int A()
    {
        var n = 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1 + 1; //! nested too deeply
        return n;
    }
}
//---- words in another order (2.2)
class Bat { required public int Hp; } //! stand in the order
static class Bats { static public int Hp() => 3; } //! stand in the order
//---- a comment that would end where it begins (3)
static class Notes { }
//! this comment has no end
/*/
//---- a word right behind a number, and the ways to write one (3)
static class Numbers
{
    static int A(int n) => n switch { 1or 2 => 1, _ => 2 }; //! this is no number //! expected =>
    static int B() => 0x_FF; //! between two digits
    static double C() => 1E5; //! an exponent is written
    static double D() => 1e+5; //! an exponent is written
    static int E() => '\uD83D'; //! there is no character with this number
}
//---- a name that stands for something else further up (4.2)
record struct Box<T>(T Value) { public static Box<T> Make(T value) => new Box<T>(value); }
enum Kind { Open, Shut }
class Gate { public Kind? Kind = Kind.Open; } //! belongs to an object
static class Names
{
    static int hp = 3;
    static void A()
    {
        var b = Box<int>.Make(2);
        var Box = 3; //! further up
    }
    static void B()
    {
        { var a = hp; }
        var hp = 4; //! further up
    }
    static void C()
    {
        var a = Kind.Open;
        Kind Kind = a; //! further up
    }
    static void D()
    {
        for (var i = 0; i < 2; i++) { }
        var i = 3; //! has an i already
    }
}
//---- the name of a type in ( ) (4.2)
enum Kind { Open, Shut }
class Door
{
    public static int Doors = 0;
    public static int Count() => Doors;
}
static class Names
{
    static Kind A() => (Kind).Open; //! Kind is a type, not a value
    static int B() => (Door).Count(); //! Door is a type, not a value
    static void C() { (Door).Doors = 3; } //! Door is a type, not a value
    static int D(Kind Kind) => (Kind).Open == Kind ? 1 : 0; //! Open belongs to the type
}
//---- a character beside what is no int (5.7)
static class Characters
{
    static int A(byte? b) => b ?? 'a'; //! no byte
    static int B(bool on) => on ? 'a' : throw new Exception("no"); //! no type by itself
    static (int X, int Y) C(bool on) => on ? (1, 'a') : (2, 'b'); //! no type by itself
    static (int X, int Y) D(bool on) => on switch { true => (1, 'a'), false => throw new Exception("no") }; //! no type by itself
}
//---- a Func on one side of an operator, and a value that may be missing (5.6, 7.4)
record struct Cell(int X)
{
    public static Cell operator *(Cell a, Func<int, int> f) => a; //! a parameter of a method
    public static int operator +(Cell? a, int b) => b; //! one side of the operator is a Cell
}
//---- a key in a method that an interface asks for (6.7)
interface ICheck { bool Check(); }
class Bag<T> : ICheck
{
    public required T Item;
    public bool Check()
    {
        HashSet<T> all = [Item];
        return all.Count == 1;
    }
}
static class Bags
{
    static ICheck A() => new Bag<List<int>> { Item = [] }; //! can not be compared
    static bool B(Bag<int> bag) => bag.Check();
}
//---- a const that may be missing (7.1)
static class Consts { const string? Nick = null; } //! a const is a number
//---- an extension method of its own hides one of the library (7.3)
static class Lists2
{
    static int Count<T>(this List<T> list) => 7;
    static int Show(List<int> xs) => xs.Count(x => x > 1); //! takes 1 argument, not 2
}
//---- the names that a loop takes a tuple apart into (8)
static class Maps
{
    static void Show(Dictionary<int, int> map)
    {
        foreach (var (key, value) in map.Pairs()) value = 3; //! value is not set here
    }
    static void Add(int? n) { n += 1; } //! may be null
}
//---- a Func from outside for the method of a field (9)
record struct Cell(int X) { public int Map(Func<int, int> f) => f(X); }
class Cave
{
    Cell at = new Cell(1);
    public int Go(Func<int, int> f) => at.Map(f); //! may get another value in f
}
//---- a copy with other parts of what is no record struct (9)
record struct Hit(int N);
union Mark(Hit, string);
static class Copies
{
    static (int A, int B) A((int A, int B)? none) => (1, 2); //! a tuple stands only
    static Mark B(Mark mark) => mark with { N = 3 }; //! with makes a copy of a record struct
    static Hit? C(Hit? hit) => hit with { N = 3 }; //! may be null
    static void D()
    {
        (int A, int B) pair = (1, 2);
        var other = pair with { A = 3 }; //! with makes a copy of a record struct
    }
}
//---- the sides of == are no place of a type (10)
static class Sides { static bool A(int? n, bool on) => n == (on ? 97 : null); } //! different types
//---- what says nothing about a type parameter (11)
record struct Box<T>(T Value);
class Bat { public Bat? Next = null; }
static class Asked
{
    static int Has<T>(Box<T>? box) => box == null ? 0 : 1;
    static int A(Box<int> box) => Has(box); //! do not say which type T is
    static int B(List<Bat> bats) => bats.Select(b => b.Next).Count; //! write Select<Bat, Bat?>( )
    static bool C(List<byte> bytes) => bytes.Contains(5); //! do not say which type T is
}
//---- a null beside a list, in the place of a union (11)
union Text(List<int>, int);
static class Texts2
{
    static Text? Of(bool on, List<int> xs) => on ? xs : null; //! without anything in it
    static Text? Deeper(bool on, List<int> xs) => on ? xs : (on ? null : null); //! without anything in it
    static Text? InSwitch(int n, List<int> xs) => n switch { 1 => xs, 2 => null, _ => n switch { 3 => null, _ => null } }; //! without anything in it
    static Text? OnlyDeeper(int n, List<int> xs) => n switch { 1 => xs, _ => n switch { 3 => null, _ => null } }; //! without anything in it
}
//---- constants that do not fit (12.1)
static class Consts
{
    const int A = int.MinValue % -1; //! does not fit
    const int B = (int)float.NaN; //! does not fit
}
//---- a switch with statements that has every case, and no rest (12.2)
static class Ways
{
    static int A(int? n) //! not every way through A ends with return
    {
        switch (n)
        {
            case { } v: return v;
            case null: return 0;
        }
    }
}
//---- a pattern in one side of a ? : (12.3)
static class Ways { static int A(bool on, int? x) { if (on ? x is { } v : throw new Exception("no")) return v; return 0; } } //! v has no value here
//---- the same value in other words, and a tuple without a type (13)
static class Patterns
{
    static int A(int n) => n switch { 'a' or 97 => 1, _ => 3 }; //! take all of this already
    static int B(int n) => (n, null) switch { (1, _) => 1, _ => 2 }; //! null has no type by itself
}
//---- what is written in another way (20)
static class Other
{
    static bool A(int? n) => n is null; //! asked for with x == null
    static void B(int a, int b) { (a, b) = (b, a); } //! taken apart into new variables
    static string C(List<string> xs) => string.Join(", ", xs); //! there is no Join in string
    static string E(int n) => $"{n:x2}"; //! a format is F, D or X
    static int F(int a, int b) { switch (a, b) { default: return 1; } } //! a tuple has ( ) of its own
}
//---- a number of .NET that is not there (20)
static class Least { static float A() => float.Epsilon; } //! float has no Epsilon
//---- an operator that binds closer than is, behind it (2.5)
record struct Mark(int N) { public static int operator +(bool a, Mark b) => b.N; }
static class Asked
{
    static int A(int? n, Mark mark) => n is { } some + mark; //! write ( ) around the is
    static bool B(int? n) => n is not { } some << 2; //! write ( ) around the is
    static bool C(int? n) => n is { } some is { } other; //! write ( ) around the is
    static bool D(int? n) => n is { } some > 3; //! write ( ) around the is
}
