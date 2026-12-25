//---- const and static readonly
record struct Cell(int X, int Y);
enum Kind { Bat, Slime }
class Bat { }
static class Rules
{
    static readonly int A = 3; //! const
    static readonly string B = "a"; //! const
    static readonly Kind C = Kind.Bat; //! const
    const Cell D = new Cell(1, 2); //! static readonly
    const List<int> E = []; //! static readonly
    const int? F = 3; //! static readonly
    const int G = null; //! null
}
//---- what never gets another value
record struct Cell(int X, int Y);
static class Rules
{
    const int Most = 3;
    static readonly Cell Start = new Cell(1, 2);
    static readonly List<int> All = [1];
    static void A()
    {
        Most = 4; //! Most
        Start = new Cell(3, 4); //! Start
        All = []; //! All
        All[0] = 3;
        Most++; //! Most
    }
}
//---- the initial value of a const
static class Rules
{
    static int now = 3;
    static readonly List<int> all = [1];
    static int Three() => 3;
    const int A = now; //! before the program runs
    const int B = Three(); //! before the program runs
    const int C = 1 / 0; //! zero
    const int D = 2147483647 + 1; //! fit
    const byte E = 300; //! byte
    const byte F = (byte)300; //! fit
    const int G = 3L; //! long
    const string H = $"{3}"; //! string
    const string I = "a" + "b"; //! $"
    const float J = 1.5; //! float
    const int K = all[0]; //! object
}
//---- consts that need each other
static class Rules
{
    const int A = B + 1; //! A
    const int B = C + 1;
    const int C = A + 1;
    const int D = D; //! D
}
//---- what an initial value does not do
record struct Vec(float X, float Y)
{
    public static Vec operator +(Vec a, Vec b) => new Vec(a.X + b.X, a.Y + b.Y);
    public static float Size(Vec a) => a.X;
    public float Length() => X;
}
class Bat
{
    public int Hp = 3;
    public int Most = Hp; //! Hp
    public int Least = this.Hp; //! this
}
static class Rules
{
    static readonly Vec Up = new Vec(0, 1);
    static readonly Bat First = new Bat { };
    static readonly List<int> All = [1, 2];
    static int now = 3;
    static int Three() => 3;
    static int a = Three(); //! Three
    static int b = now; //! now
    static int c = First.Hp; //! First
    static int d = All[0]; //! All
    static int e = All.Count; //! All
    static Vec f = Up + Up; //! operators
    static float g = Up.Length(); //! Length
    static float h = Vec.Size(Up); //! Size
    static string i = $"{Up}"; //! string
    static int j = Math.Max(1, 2);
    static float k = Up.X;
    static List<int> l = Lists.Repeat(0, 3);
    static List<Bat> m = [First]; //! First
    static bool n = "a" == "b";
    static List<int> o = [.. All]; //! All
}
//---- an object behind more than a thousand types in one value
union Turned<A, B, C, D, E, F>(int, Turned<B, A, C, D, E, F>, Turned<B, C, D, E, F, A>);
record struct Large(Turned<byte, int, long, float, double, bool> A, Turned<byte, int, long, float, double, string> B, List<int> C);
record struct Fine(Turned<byte, int, long, float, double, bool> A, Turned<byte, int, long, float, double, string> B, string C);
static class Uses
{
    static readonly Large One = new Large(1, 2, [3]);
    static readonly Large Other = One; //! made of values
    static readonly Fine Good = new Fine(1, 2, "3");
    static readonly Fine Better = Good;
    static bool Same(Large a, Large b) => a == b; //! a List<int> can not be compared
    static bool Has(List<Large> all, Large one) => all.Contains(one); //! a List<int> can not be compared
    static bool Can(Fine a, Fine b, List<Fine> all) => a == b || all.Contains(a);
}
//---- the same behind more than a thousand objects that may be null
class Left<A, B, C, D, E, F> { }
class Right<A, B, C, D, E, F> { }
record struct Hands<A, B, C, D, E, F>(Left<A, B, C, D, E, F>? One, Right<A, B, C, D, E, F>? Other);
union Turned<A, B, C, D, E, F>(Hands<A, B, C, D, E, F>, Turned<B, A, C, D, E, F>, Turned<B, C, D, E, F, A>);
record struct Large(Turned<byte, int, long, float, double, bool> A, List<int> B);
record struct Fine(Turned<byte, int, long, float, double, bool> A, string? B);
static class Uses
{
    static bool Same<T>(T one, Large a, Large b) => a == b; //! a List<int> can not be compared
    static bool Can<T>(T one, Fine a, Fine b) => a == b;
}
//---- an object that may be null, in a value
class Bat { }
record struct Row(int A, List<int>? B);
record struct Deep(int A, Row? B);
record struct Flight(Bat? Of);
record struct Name(int A, string? B, int? C);
static class Uses
{
    static bool Same(Deep a, Deep b) => a == b; //! a List<int> can not be compared
    static bool Has(List<Deep> all, Deep one) => all.Contains(one); //! a List<int> can not be compared
    static bool Can(Flight a, Flight b, List<Name?> all, Name one) => a == b || all.Contains(one);
    static readonly Flight One = new Flight(null);
    static readonly Flight Other = One; //! made of values
    static readonly Name Good = new Name(1, null, null);
    static readonly Name Better = Good;
}
//---- questions in an initial value
union Some(int, string);
enum Size { Small, Big }
static class Rules
{
    static readonly Some One = 3;
    const int Two = 2;
    static bool a = One is int; //! is
    static int b = Two switch { 2 => 3, _ => 4 }; //! switch
    static readonly int? None = null;
    static int c = None ?? 3; //! ??
    static List<int> d = Lists.Repeat(0, 3).Select(x => x + 1); //! Select
    static bool e = float.IsNaN(3); //! IsNaN
    static List<Size> f = Enum.GetValues<Size>(); //! Enum.GetValues
}
//---- members with one name
class Bat
{
    int hp = 3;
    int hp() => 3; //! hp
    void Bite() { }
    void Bite(int by) { } //! Bite
    int Bat() => 3; //! Bat
}
record struct Cell(int X, int X); //! X
record struct Room(int Size)
{
    public int Size() => 3; //! Size
}
//---- names that C# gives
class Bat
{
    int GetType() => 3; //! GetType
    bool Equals = true; //! Equals
    string ToString() => ""; //! ToString
    int get_Hp() => 3; //! get_Hp
    int op_Addition() => 3; //! op_Addition
}
record struct Cell(int Clone) //! Clone
{
    public void Deconstruct() { } //! Deconstruct
    public static readonly Cell PrintMembers = new Cell(3); //! PrintMembers
}
union Some(int, string)
{
    public int Value() => 3; //! Value
}
interface IBox { int GetHashCode(); } //! GetHashCode
//---- the values for parameters that are left out
enum Kind { Bat }
record struct Cell(int X);
static class Tools
{
    const int Most = 3;
    static int now = 3;
    static void A(int a = now) { } //! before the program runs
    static void B(int a = "3") { } //! string
    static void C(int a = null) { } //! null
    static void D(Cell a = new Cell(3)) { } //! before the program runs
    static void E(int a = 3, int b) { } //! without a value
    static void F(List<int> a = []) { } //! before the program runs
    static void G(byte a = 300) { } //! byte
    static void H(int a = Most, Kind b = Kind.Bat, int? c = null, string d = "a", float e = 1) { }
}
//---- how many values a call gives
static class Tools
{
    static int Two(int a, int b) => a + b;
    static int More(int a, int b = 3, int c = 4) => a + b + c;
    static int A() => Two(1); //! b
    static int B() => Two(1, 2, 3); //! 2
    static int C() => Two(1, c: 3); //! c
    static int D() => Two(a: 1, a: 3); //! a
    static int E() => Two(b: 1, 3); //! name
    static int F() => Two("1", 2); //! string
    static int G() => More(); //! a
    static int H() => More(1, a: 3); //! a
    static int I() => More(1, c: 3);
}
//---- what a method gives back
static class Tools
{
    static int A() { return; } //! int
    static void B() { return 3; } //! void
    static int C() { } //! return
    static int D(bool isOpen) { if (isOpen) return 3; } //! return
    static int E() => "3"; //! string
    static void F() => A(); //! not used
    static int G() => B(); //! B
}
//---- a result that nobody uses
static class Tools
{
    static int A() => 3;
    static void B()
    {
        A(); //! _ =
        _ = B(); //! B
        var b = B(); //! B
        _ = null; //! null
        _ = []; //! [ ]
    }
}
//---- extension methods
class Bat { int Bite() => 3; public int Hp = 3; }
interface IActor { void Act(); }
class Slime : IActor { public void Act() { } }
static class More
{
    public static int Bite(this Bat bat) => 3;
    public static int Hp(this Bat bat) => 3;
    public static int Twice(this long number) => 3;
    public static int First(this List<int> all) => 3;
    public static int Walk(this IActor actor) => 3;
    public static int Every<T>(this T one) => 3; //! every type
}
static class Tools
{
    static int A(Bat bat) => bat.Bite(); //! Bite
    static int B(Bat bat) => bat.Hp(); //! Hp
    static int C() => 3.Twice(); //! Twice
    static int D(long? one) => one.Twice(); //! may be null
    static int E(List<string> all) => all.First(); //! First
    static int F(Slime slime) => slime.Walk();
    static int G(Bat bat) => bat.Walk(); //! Walk
}
//---- an extension method that two classes have
static class One { public static int Twice(this int number) => 3; }
static class Two { public static int Twice(this int number) => 3; }
static class Tools
{
    static int A() => 3.Twice(); //! Twice
    static int B() => One.Twice(3);
}
//---- an extension method for the same object with a ? inside, and one that two interfaces of a class have
class Bat : IActor, IHolds<int> { public int Act() => 3; public int Get() => 3; }
interface IActor { int Act(); }
interface IHolds<T> { T Get(); }
static class One
{
    public static int Twice<T>(this IHolds<T> holds) => 3;
    public static int Take<T>(this List<List<T>> all, int count) => 3;
}
static class Two { public static int Twice(this IActor actor) => 3; }
static class Tools
{
    static int A(Bat bat) => bat.Twice(); //! Twice
    static int B(List<List<int>?> all) => all.Take(1); //! List<List<int>?>
}
//---- an extension method for an interface with a ?, or with a ? inside, extends each class that has it
interface IActor { int Act(); }
interface IHolds<T> { T Get(); }
class Bat : IActor { public int Act() => 3; }
class Slime { }
class Shelf : IHolds<string?> { public string? Get() => null; }
static class One
{
    public static int Near(this IActor? actor) => 3;
    public static int Size(this IHolds<string>? holds) => 3;
    public static T Got<T>(this IHolds<T>? holds, T other) => other;
}
static class Two { public static int Near(this Bat bat) => 4; }
static class Three { public static int Far(this IActor? actor) => 5; }
static class Tools
{
    static int A(Bat bat) => bat.Near(); //! Near is one of One or of Two
    static int B(Bat? bat) => bat.Far(); //! may be null
    static int C(Bat? bat) => bat is { } there ? there.Far() : 0;
    static int D(Shelf shelf) => shelf.Size(); //! Shelf, not
    static int E(Slime slime) => slime.Far(); //! Slime has no method Far
    static int F(Slime slime) => slime.Got(3); //! Slime has no method Got
}
//---- an extension method for one of two interfaces of a class, which only the types of the call can choose
interface IMark<T> { int Mark(); }
class Bat : IMark<int>, IMark<string> { public int Mark() => 3; }
static class One { public static int Marked<T>(this IMark<T> mark) => 3; }
static class Tools
{
    static int A(Bat bat) => bat.Marked<int>() + bat.Marked<string>();
    static int B(Bat bat) => bat.Marked(); //! Bat has no method Marked
    static int C(Bat bat) => bat.Marked<bool>(); //! Bat has no method Marked<bool>
    static int D(Bat bat) => bat.Marked<Slime>(); //! Slime
    static List<int> E(List<int> all) => all.Where<string>(text => true); //! List<int> has no method Where<string>
    static List<int> F(List<int> all) => all.Where<int, int>(n => true); //! Where takes 1 type, not 2
}
//---- names of extension methods that .NET has
enum Kind { Bat }
static class More
{
    public static int PadLeft(this string text) => 3; //! PadLeft
    public static int CompareTo(this int number) => 3; //! CompareTo
    public static int HasFlag(this Kind kind) => 3; //! HasFlag
    public static int GetValueOrDefault(this int? number) => 3; //! GetValueOrDefault
    public static int GetEnumerator(this List<int> all) => 3; //! GetEnumerator
    public static int Add(this Dictionary<int, int> all) => 3; //! Add
    public static int TryFormat(this float number) => 3; //! TryFormat
    public static int Trim(this string? text) => 3; //! Trim
    public static int Invoke(this Func<int, int> turn) => turn(3); //! Invoke
    public static int Clone(this Func<int, int> turn) => 3; //! Clone
}
//---- an extension method outside of a static class
class Bat { static int Bite(this Bat bat) => 3; } //! static class
//---- operators
record struct Cell(int X)
{
    public static int operator +(int a, int b) => 3; //! Cell
    public static Cell operator -(Cell a, Cell b) => a;
    public static Cell operator -(Cell a, Cell b) => b; //! already
    public static Cell operator *(Cell a, int b = 3) => a; //! value
}
//---- the sides of an operator
record struct Vec(float X)
{
    public static Vec operator +(Vec a, Vec b) => a;
    public static Vec operator *(Vec a, float b) => a;
    public static Vec operator *(Vec a, double b) => a;
    public static bool operator -(Vec a) => true;
}
static class Vecs
{
    static Vec A(Vec a) => a + 3; //! +
    static Vec B(Vec a) => 3 * a; //! *
    static Vec C(Vec a) => a * 3; //! *
    static Vec D(Vec a) => a * 3.0;
    static Vec E(Vec a) => a / a; //! /
    static Vec F(Vec a) => -a; //! bool
    static bool G(Vec a) => a < a; //! <
    static void H(Vec a) { a -= a; } //! -
    static void I(Vec a, float b) { b *= a; } //! *
}
//---- a static that reads one further down
record struct Vec(int X, int Y);
class Bat { public Vec At = Sizes.Small; }
static class Sizes
{
    static readonly Vec big = new Vec(Small.X, 3); //! put it above
    static List<Bat> all = [];
    public static readonly Vec Small = new Vec(1, 2);
    static readonly Vec wide = new Vec(Small.X, 3);
}
//---- a static whose objects read one further down
record struct Vec(int X, int Y);
class Bat { public Vec At = Sizes.Small; }
static class Sizes
{
    static List<Bat> all = [new Bat { }]; //! put it above
    public static readonly Vec Small = new Vec(1, 2);
    static List<Bat> others = [new Bat { }];
}
//---- statics of two types that read each other
record struct Vec(int X, int Y);
static class Caves
{
    public static readonly Vec Size = new Vec(Rooms.Door.X, 1); //! put them all into one type
    public static readonly Vec Least = new Vec(1, 1);
}
static class Rooms
{
    public static readonly Vec Door = new Vec(Caves.Least.X, 1); //! put them all into one type
}
