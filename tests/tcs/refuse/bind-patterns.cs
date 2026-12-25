//---- a question about the type of what is no union
class Bat : IActor { public void Act() { } }
interface IActor { void Act(); }
union Some(int, string);
union More(Some, bool);
static class Tools
{
    static void Show(int n, Bat bat, IActor actor, Some some, Some? maybe, More more, int? number, string text)
    {
        _ = n is int; //! union
        _ = bat is Bat; //! union
        _ = actor is Bat a; //! union
        _ = text is string b; //! union
        _ = number is int c; //! union
        _ = some is bool; //! bool
        _ = some is bool d; //! bool
        _ = more is int; //! int
        _ = some is Some; //! Some
        _ = some is Shelf; //! Shelf
        _ = some is int e;
        _ = maybe is int f;
        _ = more is Some g;
        _ = some is { } h; //! always there
        _ = null is { } i; //! null
    }
}
//---- what a switch looks at
class Bat { }
record struct Cell(int X, int Y);
static class Tools
{
    static void Show(Bat bat, Cell cell, List<int> all, float f, double? d, Bat? maybe)
    {
        _ = bat switch { _ => 3 }; //! Bat
        _ = cell switch { _ => 3 }; //! Cell
        _ = all switch { _ => 3 }; //! List<int>
        _ = f switch { 1 => 3, _ => 4 }; //! float
        _ = d switch { null => 3, _ => 4 }; //! double?
        _ = maybe switch { null => 3, { } there => 4 }; //! Bat?
        _ = (f, 3) switch { _ => 3 }; //! float
        _ = null switch { _ => 3 }; //! null
        _ = [] switch { _ => 3 }; //! [ ]
    }
}
//---- values that do not fit
enum Kind { Bat, Slime }
enum Color { Red, Blue }
union Some(int, string);
static class Tools
{
    const int Two = 2;
    static int now = 3;
    static readonly int? Never = null;
    static int A(int n) => n switch { "a" => 1, _ => 2 }; //! string
    static int B(int n) => n switch { 1L => 1, _ => 2 }; //! long
    static int C(byte n) => n switch { 300 => 1, _ => 2 }; //! byte
    static int D(string text) => text switch { 1 => 1, _ => 2 }; //! int
    static int E(Kind kind) => kind switch { Color.Red => 1, _ => 2 }; //! Color
    static int F(int n) => n switch { now => 1, _ => 2 }; //! before the program runs
    static int G(int n) => n switch { Two => 1, 2 => 3, _ => 2 }; //! already
    static int H(Some some) => some switch { 3 => 1, _ => 2 }; //! cases
    static int I(bool isOpen) => isOpen switch { 1 => 1, _ => 2 }; //! int
    static int J(int n) => n switch { null => 1, _ => 2 }; //! never null
    static int K(long n) => n switch { 1 => 1, _ => 2 };
    static int L(int n) => n switch { Shelf => 1, _ => 2 }; //! Shelf
    static int M(int n) => n switch { int => 1 }; //! union
}
//---- what is left out
enum Kind { Bat, Slime, Ghost }
union Some(int, string, bool);
static class Tools
{
    static int A(Kind kind) => kind switch { Kind.Bat => 1, Kind.Slime => 2 }; //! Kind.Ghost
    static int B(bool isOpen) => isOpen switch { true => 1 }; //! false
    static int C(Some some) => some switch { int => 1, string => 2 }; //! bool
    static int D(int n) => n switch { 1 => 1, 2 => 2 }; //! _
    static int E(Kind? kind) => kind switch { Kind.Bat or Kind.Slime or Kind.Ghost => 1 }; //! null
    static int F(Kind? kind) => kind switch { null => 1, Kind.Bat => 1 }; //! Kind.Slime
    static int G(Some? some) => some switch { int => 1, string => 2, bool => 3 }; //! null
    static int H(bool a, bool b) => (a, b) switch { (true, true) => 1, (false, _) => 2 }; //! (true, false)
    static int I(Kind kind, bool b) => (kind, b) switch { (Kind.Bat, _) => 1, (_, true) => 2 }; //! (Kind.Slime, false)
    static int J(string text) => text switch { "a" => 1 }; //! _
    static int K(int? n) => n switch { null => 1, 3 => 2 }; //! { } x
    static int L(int n, bool b) => (n, b) switch { (1, _) => 1, (_, true) => 2 }; //! (_, false)
    static int M(int? n) => n switch { { } some => 2 }; //! null
    static int N(int n)
    {
        switch (n) //! default
        {
            case 3: return 1;
        }
        return 3;
    }
    static int O(Kind kind)
    {
        switch (kind) //! Kind.Ghost
        {
            case Kind.Bat or Kind.Slime: return 1;
        }
        return 3;
    }
}
//---- one error for a switch that is wrong
enum Kind { Bat, Slime }
static class Tools
{
    static int Of(string n)
    {
        switch (n.Length) //! a string has no Length
        {
            case 1: return 1;
            default: return 2;
        }
    }
    static int Of2(int n)
    {
        switch (n)
        {
            case Kind.Bat: return 1; //! Kind
            default: return 2;
        }
    }
    static int Of3(Kind n)
    {
        switch (n)
        {
            case Kind.Bat: return 1;
            case Kind.Ghost: return 2; //! Ghost
            default: return 3;
        }
    }
}
//---- lines that nothing reaches
enum Kind { Bat, Slime }
union Some(int, string);
static class Tools
{
    static int A(Kind kind) => kind switch { Kind.Bat => 1, Kind.Slime => 2, _ => 3 }; //! already
    static int B(int n) => n switch { 1 => 1, 1 => 2, _ => 3 }; //! already
    static int C(int n) => n switch { _ => 1, 1 => 2 }; //! already
    static int D(int n) => n switch { 1 or 2 => 1, 2 or 3 => 2, _ => 3 }; //! already
    static int E(Some some) => some switch { int => 1, int n => n, string => 3 }; //! already
    static int F(bool a, bool b) => (a, b) switch { (true, _) => 1, (_, true) => 2, (true, false) => 3, _ => 4 }; //! already
    static int G(int? n) => n switch { { } a => 1, 3 => 2, null => 3 }; //! already
    static int H(int? n) => n switch { null => 1, var a => 2, 3 => 3 }; //! already
    static int I(bool isOpen)
    {
        switch (isOpen)
        {
            case true: return 1;
            case false: return 2;
            default: return 3; //! already
        }
    }
    static int J(int n) => n switch { 1 or 1 => 1, _ => 2 }; //! already
    static int K(Some? some) => some switch { int => 1, int or string => 2, null => 3 }; //! already
    static int L(int a, int b) => (a, b) switch { (1, _) => 1, (1 or 2, _) => 2, _ => 3 }; //! already
    static int M(int a, int b) => (a, b) switch { (1, _) or (1 or 2, _) => 1, _ => 2 }; //! already
    static int N(int a, Some? some) => (a, some) switch { (1, int) => 1, (1 or 2, int or string) => 2, (2, string) => 3, _ => 4 }; //! already
}
//---- the number of patterns in a tuple
static class Tools
{
    static int A(int a, int b) => (a, b) switch { (1, 2, 3) => 1, _ => 2 }; //! 2
    static int B(int a) => a switch { (1, 2) => 1, _ => 2 }; //! tuple
    static int C(int a, string b) => (a, b) switch { ("a", _) => 1, _ => 2 }; //! string
}
//---- a name that not every way has
union Some(int, string, bool);
static class Tools
{
    static int B(Some some) => some switch { int or string => n, _ => 2 }; //! n
}
//---- a pattern in a pattern that is wrong keeps its names
union Some(int, string);
static class Tools
{
    static int A(Some some, int? n) => (some, n) switch { (bool a, { } b) => b, _ => 2 }; //! bool
    static int B(int a, int? n) => (a, n) switch { (_, { } b, _) => b, _ => 2 }; //! 3 patterns
}
//---- a case that a member hides
union Some(Bat, string);
class Bat { public int Hp = 3; }
class Cave
{
    public Bat Bat = new Bat { };
    int A(Some some) => some switch { Bat => 1, string => 2 }; //! Bat
    int B(Some some) => some switch { Bat bat => 1, string => 2 };
}
//---- a member with the name of a case
record struct Hit(int Power);
union Some(Hit, int);
class Held
{
    public Hit Hit = new Hit(1);
    public Some Some = 2;
    bool A() => this.Some is Hit;
    bool B() => this.Some is Hit hit;
    bool C() => this.Some is not Hit; //! Hit is a member or a local here
    int D() => this.Some switch { Hit => 1, int => 2 }; //! Hit is a member or a local here
}
//---- a number of another kind in a pattern, where no cast can stand
static class Numbers
{
    const long Far = 5;
    static int A(byte k) => k switch { 'a' => 1, _ => 2 }; //! a character is no byte by itself, and a pattern has no cast; write the number, or the name of a const byte
    static int B(int n) => n switch { 5L => 1, _ => 2 }; //! a long is no int by itself, and a pattern has no cast; write the number, or the name of a const int
    static int C(int? n) => n switch { Far => 1, _ => 2 }; //! a long is no int by itself
    static int D(byte k) => k switch { 300 => 1, _ => 2 }; //! this number does not fit into a byte
    static int E(byte k) => k switch { 'あ' => 1, _ => 2 }; //! does not fit into a byte
    static int F(string text) => text switch { 'a' => 1, _ => 2 }; //! a character is a whole number here, no string
}
