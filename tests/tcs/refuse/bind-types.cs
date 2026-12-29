//---- how many types stand between the < >
class Box<T> { }
class Bag { }
static class Bags
{
    static int A(Box all) => 3; //! 1 type
    static int B(Box<int, int> all) => 3; //! 1 type
    static int C(Bag<int> all) => 3; //! no type
    static int D(List all) => 3; //! 1 type
    static int E(Dictionary<int> all) => 3; //! 2 types
    static int F<T>(T<int> one) => 3; //! T takes no types
    static int G(Grid<int> all) => all.Count; //! Width() and Height()
}
//---- a T? of a T?, and of a type parameter
static class Bags
{
    static T? A<T>(T one) => null; //! T?
    static int B<T>(List<T?> all) => 3; //! T?
}
//---- a T? of a T? that comes with filling in
static class Bags { static int? A(List<int?> all) => all.FirstOrNull(one => true); } //! int?
//---- nothing as a type
static class Bags
{
    static int A(List<void> all) => 3; //! void
    static int B(void one) => 3; //! void
}
//---- the inside of what may be missing
class Bat { public int Hp = 3; public int Bite() => 1; }
record struct Cell(int X, int Y);
static class Bats
{
    static int A(Bat? bat) => bat.Hp; //! may be null
    static int B(Bat? bat) => bat.Bite(); //! may be null
    static int C(Cell? cell) => cell.X; //! may be null
    static int D(int? a) => a + 1; //! may be null
    static bool E(int? a) => a < 1; //! may be null
    static int F(int? a) => -a; //! may be null
    static int G(List<int>? all) => all.Count; //! may be null
    static int H(List<int>? all) => all[0]; //! may be null
    static bool I(bool? a) => !a; //! may be null
    static int J(int? a) => (int)a; //! may be null
    static Cell K(Cell? cell) => cell with { X = 3 }; //! may be null
    static int L(Bat? bat)
    {
        if (bat == null) return 0;
        return bat.Hp; //! may be null
    }
    static void M(Bat? bat) { bat.Hp = 3; } //! may be null
    static void N(int? a) { a++; } //! may be null
    static void O(int? a) { a += 1; } //! may be null
    static void P(List<int>? all) { foreach (var one in all) { } } //! may be null
    static int Q(bool? a) => a ? 1 : 2; //! may be null
}
//---- what may be missing where something has to be
class Bat { }
static class Bats
{
    static int A(int? a) => a; //! may be null
    static Bat B(Bat? bat) => bat; //! may be null
    static int D() => null; //! null
    static Bat E() => null; //! null
    static string F() => null; //! null
    static List<int> G() => [1, null]; //! null
}
//---- asking for null where it never is
class Bat { }
static class Bats
{
    static bool A(int a) => a == null; //! never null
    static bool B(Bat bat) => bat != null; //! never null
    static bool C(string text) => text is { } word; //! always there
    static int D(int a) => a ?? 3; //! always there
    static int E(int a) => a switch { null => 1, _ => 2 }; //! never null
    static bool F() => null == null; //! null
}
//---- the other side of ??
static class Bags
{
    static int A(int? a) => a ?? "3"; //! string
    static byte B(byte? a) => a ?? 300; //! this number does not fit into a byte
    static int C(int? a) => a ?? null; //! null
    static long D(int? a, long b) => a ?? b;
    static int E(int? a, long b) => a ?? b; //! long
    static int F(int? a, byte? b) => (a ?? b) ?? 3; //! byte?
    static string G(int? a, byte? b)
    {
        var c = a ?? b; //! byte?
        return $"{c ?? 3}";
    }
}
//---- one T? is not another
class Bat : IActor { public void Act() { } }
interface IActor { void Act(); }
static class Bats
{
    static long? A(int? a) => a; //! int?
    static IActor? B(Bat? bat) => bat; //! Bat?
    static float? C(int? a) => a; //! int?
}
//---- the inside of a string
static class Texts
{
    static int A(string text) => text.Length; //! Length
    static string B(string text) => text[0]; //! Chars()
    static void C(string text) { foreach (var one in text) { } } //! List
    static string D(string a, string b) => a + b; //! $"
    static string E(string a, int b) => a + b; //! $"
    static bool F(string a, string b) => a < b; //! <
}
//---- tuples that are kept
class Bag { (int Low, int High) range = (1, 2); } //! tuple
record struct Two((int Low, int High) Range); //! tuple
union Some((int Low, int High), string); //! tuple
static class Bags
{
    static int A((int Low, int High) range) => 3; //! tuple
    static List<(int Low, int High)>? all = null; //! tuple
}
//---- parts of a tuple without a name, and with one that is not there
static class Bags
{
    static (int Low, int High) Range() => (1, 2);
    static int A() => Range().Most; //! Most
    static int B() => Range().Item1; //! Item1
    static int C()
    {
        var both = (1, 2);
        return both.Low; //! names
    }
}
//---- parts of a tuple with names that C# gives, or twice
static class Bags
{
    static (int Item1, int High) A() => (1, 2); //! Item1
    static (int Rest, int High) B() => (1, 2); //! Rest
    static (int Low, int Low) C() => (1, 2); //! Low
}
//---- a part of a tuple that gets a value
static class Bags
{
    static (int Low, int High) Range() => (1, 2);
    static void A()
    {
        var range = Range();
        range.Low = 3; //! tuple
    }
}
//---- taking apart what is no tuple, or into too many
record struct Cell(int X, int Y);
static class Bags
{
    static (int Low, int High) Range() => (1, 2);
    static void A()
    {
        var (x, y) = new Cell(1, 2); //! Cell
        var (a, b, c) = Range(); //! 2
        var (d, _) = 3; //! int
    }
}
//---- tuples that are compared and shown
static class Bags
{
    static (int Low, int High) Range() => (1, 2);
    static bool A() => Range() == Range(); //! tuple
    static string B() => $"{Range()}"; //! part
    static bool C() => (1, 2) == (1, 2); //! tuple
}
//---- a tuple of another size or with other types
static class Bags
{
    static (int Low, int High) A() => (1, 2, 3); //! 2
    static (int Low, int High) B() => (1, "2"); //! string
    static (int Low, int High) C(long a) => (1, a); //! long
    static (int Low, int High) D() => 3; //! int
    static int E() => (1, 2); //! a tuple is no int
    static List<int> F() => (1, 2); //! a tuple is no List<int>
}
//---- a Func where it can not be kept
class Bag { public required Func<int> Made; } //! Func
static class Bags
{
    static Func<int, int> A() => A(); //! Func
    static List<Func<int>>? all = null; //! Func
    static int D(Func<int, int, int, int, int, int> many) => 3; //! 4 values
    static int E(Func make) => 3; //! at least the type of its result
}
//---- a Func that is used as a value
static class Bags
{
    static void C(Func<int> make)
    {
        var kept = make; //! Func
        Func<int> other = make; //! only as the type of a parameter //! only called
    }
    static bool E(Func<int> one, Func<int> other) => one == other; //! Func
    static T G<T>(T one) => one;
    static void H(Func<int> one) { _ = G(one); } //! Func
    static void I(Func<int> one) { _ = G<Func<int>>(one); } //! Func
}
//---- a method instead of a lambda
static class Bags
{
    static bool IsNear(int x) => x < 3;
    static List<int> A(List<int> all) => all.Where(IsNear); //! x => IsNear(x)
}
//---- a character where C# has a char
static class Texts
{
    static void A()
    {
        var c = 'a'; //! character
        _ = 'a'; //! character
        string text = 'a'; //! character
        byte small = 'a'; //! byte
        bool isOpen = 'a'; //! character
    }
    static string B() => $"{'a'}"; //! character
    static List<int> C() => Lists.Repeat('a', 3); //! character
    static int D(bool isOpen) => isOpen ? 'a' : 'b'; //! character
    static bool E(string text) => text == 'a'; //! character
    static int F(string text) => text switch { 'a' => 1, _ => 2 }; //! character
    static int G(byte one) => one switch { 'a' => 1, _ => 2 }; //! character
    static int H(byte? one) => one ?? 'a'; //! character
    static byte I(bool isOpen, byte one) => isOpen ? one : 'a'; //! character
}
//---- types that C# does not tell apart
interface IBox<T> { T Open(); }
class Bat : IBox<string>, IBox<string?> { public string Open() => ""; } //! twice
union A(List<Bat>, List<Bat?>); //! already
union C<X, Y>(X, Y);
record struct D(int X)
{
    public static D operator +(D a, Bat bat) => a;
    public static D operator +(D a, Bat? bat) => a; //! already
}
//---- a union that gets types which C# does not tell apart
class Bat { }
union C<X, Y>(X, Y);
class E { public C<List<Bat>, List<Bat?>>? A = null; } //! twice
//---- extension methods of an object and of one that may be missing
class Bat { }
static class One { public static int Of(this Bat bat) => 1; public static int Near(this Bat bat) => 1; public static int Far(this Bat? bat) => 1; }
static class Two { public static int Of(this Bat? bat) => 2; public static int All(this List<Bat?> all) => 2; }
static class Use
{
    static int A(Bat bat) => bat.Of(); //! One or of Two
    static int B(Bat? bat) => bat.Of(); //! One or of Two
    static int C(Bat? bat) => bat.Near(); //! may be null
    static int D(Bat? bat) => bat.Far();
    static int E(Bat bat) => bat.Far();
    static int F(List<Bat> all) => all.All(); //! List<Bat?>
    static int G(int? n) => n.Far(); //! may be null
}
//---- types with a name that C# gives a member
class Equals { public const int Most = 3; } //! Equals is a name that C# gives by itself
class GetType { } //! GetType
static class ReferenceEquals { } //! ReferenceEquals
interface MemberwiseClone { } //! MemberwiseClone
enum Finalize { A } //! Finalize
union Value(int, string); //! Value is a name that C# gives by itself
record struct Deconstruct(int X); //! Deconstruct
record struct PrintMembers(); //! PrintMembers
record struct get_X(int X); //! get_X
enum op_Equality { A } //! op_Equality
//---- types with the name of a namespace of .NET or of the library
class System { } //! System is a namespace of .NET
record struct Microsoft(); //! Microsoft is a namespace of .NET
enum TinySystem { A } //! there is a namespace TinySystem too
//---- T's with such a name
class Bag<Value, Finalize> { } //! Value is a name that C# gives by itself //! Finalize
union Some<Value>(Value, string); //! Value
static class Tools { static int F<GetHashCode, T>(T x) => 1; } //! GetHashCode
