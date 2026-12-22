//---- arrays made in an expression
static class Bags
{
    static int Sum(List<int> bag) => 1;
    static void Show()
    {
        _ = new[] { 1, 2 }; //! arrays
        _ = new int[] { 1, 2 }; //! arrays
        _ = new int[3]; //! arrays
        int[] kept = { 1, 2 }; //! arrays //! value
    }
}
//---- arrays of arrays and stackalloc
static class Bags
{
    static void Show()
    {
        _ = new int[2][]; //! arrays
        _ = stackalloc int[2]; //! stackalloc
        _ = stackalloc[] { 1, 2 }; //! stackalloc
    }
}
//---- new without a type
class Bag { public int Size = 3; }
static class Bags { static Bag Make() => new(); } //! type
//---- new with ( ) for a class
class Bag { public int Size = 3; }
static class Bags { static Bag Make() => new Bag(); } //! Bag
//---- new with { } behind ( )
class Bag { public int Size = 3; }
static class Bags { static Bag Make() => new Bag() { Size = 4 }; } //! constructors
//---- new for a record struct with { }
record struct Cell(int X, int Y);
static class Cells { static Cell Make() => new Cell { X = 3 }; } //! Cell
//---- a record struct without its parts
record struct Cell(int X = 1, int Y = 1);
static class Cells { static Cell Make() => new Cell(); } //! Cell
//---- an object without a type
static class Bags { static void Show() { var bag = new { Size = 3, Bags = 2 }; } } //! type
//---- a list with { }
static class Bags { static List<int> Make() => new List<int> { 1, 2 }; } //! {
//---- a dictionary with { }
static class Bags
{
    static Dictionary<int, int> Pairs() => new Dictionary<int, int> { { 1, 2 } }; //! {
    static Dictionary<int, int> Places() => new Dictionary<int, int> { [1] = 2 }; //! [
}
//---- a list that says how large it will be
static class Bags { static List<int> Make() => [with(capacity: 3), 1]; } //! value
//---- a required field that new leaves out
class Bag { public required int Size; }
static class Bags { static Bag Make() => new Bag { }; } //! Size
//---- a field that new sets twice
class Bag { public int Size = 3; }
static class Bags { static Bag Make() => new Bag { Size = 1, Size = 2 }; } //! Size
//---- default
static class Bags
{
    static int None() => default; //! value
    static int Zero() => default(int); //! value
}
//---- typeof, sizeof and nameof
static class Bags
{
    static void Show(int size)
    {
        _ = typeof(int); //! typeof
        _ = typeof(List<>); //! typeof
        _ = sizeof(int); //! sizeof
        _ = nameof(size); //! nameof
    }
}
//---- as
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors { static Bat? Find(IActor actor) => actor as Bat; } //! as
//---- is with a class
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors { static bool IsBat(IActor actor) => actor is Bat; } //! union
//---- from an interface back to the class
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors { static Bat Find(IActor actor) => (Bat)actor; } //! number
//---- a value in an interface
interface IActor { void Step(); }
static class Actors { static IActor Make() => 3; } //! IActor
//---- an enum and its number
enum Kind { Bat, Slime }
static class Kinds
{
    static int Number(Kind kind) => (int)kind; //! Kind
    static Kind First() => 0; //! Kind
}
//---- an enum that is counted
enum Kind { Bat, Slime }
static class Kinds { static Kind Next(Kind kind) => kind + 1; } //! +
//---- a cast of a T?
static class Bags { static int Size(int? size) => (int)size; } //! null
//---- a cast to a T?
static class Bags { static int? Size(long size) => (int?)size; } //! cast
//---- a cast of a tuple
static class Bags { static (int A, int B) Pair(long a) => ((int, int))(a, a); } //! value
//---- ?. and ?[ ]
class Bat { public Bat? Next = null; public List<int> Bites = []; public int Hp() => 3; }
static class Bats
{
    static int? Hp(Bat? bat) => bat?.Hp(); //! ?.
    static int? First(Bat? bat) => bat?.Bites[0]; //! ?.
    static int? Second(List<int>? bites) => bites?[1]; //! :
}
//---- ?. on the left
class Bat { public int Hp = 3; }
static class Bats { static void Heal(Bat? bat) { bat?.Hp = 4; } } //! ?.
//---- !
class Bat { public int Hp = 3; }
static class Bats { static int Hp(Bat? bat) => bat!.Hp; } //! !
//---- a T? that was looked at
class Bat { public int Hp = 3; }
static class Bats
{
    static int Hp(Bat? bat)
    {
        if (bat != null) return bat.Hp; //! null
        return 0;
    }
}
//---- arithmetic with a T?
static class Bags { static int? Next(int? size) => size + 1; } //! null
//---- a T? of a T that converts
static class Bags { static long? Wide(int? size) => size; } //! int?
//---- ?? behind what is never missing
static class Bags { static int Size(int size) => size ?? 3; } //! ??
//---- + in front
static class Bags { static int Size(int size) => +size; } //! +
//---- + for strings
static class Words { static string Line(string name, int hp) => name + hp; } //! +
//---- a width in a string
static class Words { static string Line(int hp) => $"{hp,5}"; } //! width
//---- a format that is not there
static class Words
{
    static string Cost(float cost) => $"{cost:0.00}"; //! :
    static string Share(float share) => $"{share:P1}"; //! :
}
//---- a format of another kind of number
static class Words { static string Whole(int number) => $"{number:F2}"; } //! F
//---- a line break in a hole
static class Words
{
    static string Line(int hp) =>
        $"{hp //! line
        }"; //! closes nothing
}
//---- ? : in a hole without ( )
static class Words { static string Line(bool isOn) => $"{isOn ? 1 : 2}"; } //! ( )
//---- the insides of a string
static class Words
{
    static int Length(string word) => word.Length; //! Length
    static int First(string word) => word[0]; //! string
}
//---- methods that C# has for every value
static class Words { static string Line(int hp) => hp.ToString(); } //! ToString
//---- a character where C# has a char
static class Words
{
    static string Line() => $"{'a'}"; //! character
    static void Show() { var first = 'a'; } //! character
    static int Either(bool isFirst) => isFirst ? 'a' : 'b'; //! character
}
//---- a range and an index from the end
static class Bags
{
    static List<int> Middle(List<int> bag) => bag[1..3]; //! ranges
    static int Last(List<int> bag) => bag[^1]; //! ^
}
//---- checked as an expression
static class Bags
{
    static int Twice(int x) => checked(x * 2); //! checked
    static int Thrice(int x) => unchecked(x * 3); //! unchecked
}
//---- a function without a name in the old way
static class Bags
{
    static int Count(List<int> bag) => bag.Count(delegate (int x) { return x > 1; }); //! delegate
}
//---- lambdas with more than their expression
static class Bags
{
    static int Count(List<int> bag)
    {
        _ = bag.Count(x => { return x > 1; }); //! lambda
        _ = bag.Count((int x) => x > 1); //! type
        _ = bag.Count(static x => x > 1); //! value
        _ = bag.Count(bool (int x) => x > 1); //! expected
        _ = bag.Count([Quick] (x) => x > 1); //! method
        _ = bag.Count(async x => x > 1); //! async
        _ = bag.Count((ref x) => x > 1); //! ref
        _ = bag.Count((int x = 1) => x > 1); //! type //! assignment
        _ = bag.Count((params int[] x) => true); //! params
        return 1;
    }
}
//---- a lambda in a variable
static class Bags { static void Show() { var twice = (int x) => x * 2; } } //! lambda
//---- a method handed over by its name
static class Bags
{
    static bool IsLarge(int x) => x > 3;
    static int Count(List<int> bag) => bag.Count(IsLarge); //! IsLarge
}
//---- a lambda that ignores all it gets
static class Bags
{
    static int Both(Func<int, int, int> add) => add(1, 2);
    static int Three() => Both((_, _) => 3); //! _
}
//---- a lambda that changes a variable around it
static class Bags { static void Show(List<int> bag, int sum) { bag.Select(x => sum += x); } } //! )
//---- a query
static class Bags
{
    static void Show(List<int> bag)
    {
        _ = from x in bag select x; //! ;
        _ = from x in bag let y = x + 1 where y > 2 orderby x ascending, y descending select x; //! ;
        _ = from x in bag join y in bag on x equals y into both select x; //! ;
        _ = from int x in bag group x by x into all select all; //! ;
    }
}
//---- an assignment in an expression
static class Bags { static int Show(int x) => (x = 3) + 1; } //! assignment
//---- a variable that a call fills
static class Bags { static int Show(string word) => int.TryParse(word, out var x) ? x : 0; } //! out
//---- tuples that are compared, and names that come from a variable
static class Bags
{
    static bool Same(int x, int y) => (x, y) == (1, 2); //! tuple
    static int First(int x, int y) => (x, y).x; //! names
}
//---- names in a tuple that is made
static class Bags { static (int X, int Y) Pair() => (X: 1, Y: 2); } //! names
//---- an argument with a name in front of one without
static class Bags { static int Sum(int a, int b) => a + b; static int Three() => Sum(a: 1, 2); } //! name
//---- an argument that is given twice
static class Bags { static int Sum(int a, int b = 1) => a + b; static int Three() => Sum(1, a: 2); } //! a
//---- await
static class Bags { static int Show(Bag bag) => await bag; } //! await
class Bag { }
//---- unsafe expressions
static class Bags
{
    static void Show(int x)
    {
        _ = &x; //! expected
        _ = *x; //! expected
        _ = __makeref(x); //! __makeref
        _ = __reftype(x); //! __reftype
        _ = __refvalue(x, int); //! __refvalue
        _ = __arglist(x); //! __arglist
    }
}
//---- constants that can not be worked out
static class Rules
{
    const int Most = 2147483647 + 1; //! does not fit
    const int None = 1 / 0; //! zero
    const byte Large = (byte)300; //! byte
}
//---- a constant that does not fit into a byte
static class Rules { static byte Large() => 256; } //! byte
//---- a number that would lose something
static class Rules
{
    static int Whole(float x) => x; //! int
    static float Real(double x) => x; //! float
    static int Narrow(long x) => x; //! int
}
//---- two sides without a common type
static class Rules
{
    static void Show(bool isOn)
    {
        var size = isOn ? 1 : null; //! different types
        var name = isOn ? 1 : "one"; //! different types
    }
}
//---- [ ] and null without a type
static class Rules
{
    static void Show()
    {
        var bag = []; //! [ ]
        var none = null; //! null
        _ = [1, 2].Count; //! [ ]
    }
}
//---- a list for a union
union Tree(int, List<Tree>);
static class Trees { static Tree Make() => [1, 2]; } //! Tree
//---- a case of a union that has to be converted first
union Size(long, string);
static class Sizes { static Size Make() => 3; } //! Size
//---- a list of cases that is a list of a union
class Bat { }
static class Bats { static List<Bat?> Make(List<Bat> bats) => bats; } //! List<Bat>
//---- a type parameter that nothing tells
static class Rules
{
    static T Same<T>(int x, T y) => y;
    static List<T> None<T>() => [];
    static void Show() { var none = None(); } //! T
}
//---- a type parameter that gets two types
static class Rules
{
    static void Both<T>(List<T> a, List<T> b) { }
    static void Show(List<int> a, List<long> b) { Both(a, b); } //! T
}
//---- shifting by a long
static class Rules { static int Shift(int x, long by) => x << by; } //! <<
//---- & for an enum
enum Kind { Bat, Slime }
static class Kinds { static Kind Both(Kind a, Kind b) => a | b; } //! |
//---- == for what has none
static class Rules
{
    static bool Same(List<int> a, List<int> b) => a == b; //! List<int>
    static bool Equal<T>(T a, T b) => a == b; //! T can be
}
//---- a T that is shown
static class Rules { static string Line<T>(T thing) => $"{thing}"; } //! T
//---- objects that hold everything
static class Bags
{
    static int Open(object box) => (int)box; //! object
    static int Look(dynamic box) => box.Size + box[0] + box(1); //! dynamic
    static object Close(int size) => size; //! object
    static dynamic Make(dynamic size) => new System.Collections.ArrayList(size) { size }; //! dynamic //! dynamic //! one word //! constructors
}
//---- a tuple that is cast
static class Bags
{
    static (byte A, byte B) Small((int A, int B) pair) => ((byte, byte))pair; //! value
}
//---- a place that is chosen
static class Bags
{
    static void Show(int a, int b, bool isFirst)
    {
        ref int chosen = ref (isFirst ? ref a : ref b); //! ref
    }
}
//---- ?? for a type parameter
static class Bags { static T Either<T>(T a, T b) => a ?? b; } //! ??
//---- the length of a string by its name
class Words
{
    string word = "";
    static string Show() => nameof(word.Length); //! nameof
    static string Kind() => nameof(List<>); //! nameof
}
//---- a call that is worked out from text
static class Words { static string Show(int hp) => string.Format("{0}", hp); } //! in string
//---- a namespace as a value
static class Words { static void Show() { _ = TinySystem; } } //! TinySystem
//---- && for a type of its own
record struct Flag(bool IsOn)
{
    public static Flag operator &(Flag a, Flag b) => new Flag(a.IsOn & b.IsOn); //! + - * / and %
    public static bool operator true(Flag a) => a.IsOn; //! + - * / and %
    public static bool operator false(Flag a) => !a.IsOn; //! + - * / and %
}
static class Flags { static Flag Both(Flag a, Flag b) => a && b; }
//---- an operator that changes a type and is used
record struct Money(long Cents) { public static explicit operator long(Money money) => money.Cents; } //! converts
static class Costs { static long Cents(Money money) => (long)money; }
//---- a name for what is made without a type
static class Bags { static void Show() { var bag = new { Size = 3 }; _ = bag with { Size = 4 }; } } //! type
//---- a function in a variable without its type
static class Bags { static void Show() { var twice = Twice; } static int Twice(int x) => x * 2; } //! Twice
//---- unsafe around an expression
static class Bags { static int Show(int x) => unsafe (x); } //! unsafe
//---- a span of a string
static class Words
{
    static void Show(string word)
    {
        System.ReadOnlySpan<char> letters = word; //! one word //! char
        System.Span<int> parts = new int[3]; //! one word //! arrays
        System.ReadOnlySpan<int> seen = parts; //! one word
        if (letters is "bat") return; //! ==
    }
}
//---- the last place of a list that is made
static class Bags { static void Show() { _ = new Shelf { [^1] = 3, Sizes = { 1, 2 } }; } } //! Name = value
class Shelf
{
    public List<int> Sizes = [];
    public int Length() => 3;
}
//---- the last place of a type that counts
static class Bags { static void Show() { _ = new Row { [^1] = 3 }; } } //! [
class Row
{
    public int Length => 3; //! propert
    public int this[int at] { get => 3; set { } } //! indexers
}
//---- a string that is written somewhere else at once
static class Words
{
    static void Write(ref System.Runtime.CompilerServices.DefaultInterpolatedStringHandler text) { } //! ref //! one word
    static void Show(int hp) { Write($"{hp}"); }
}
//---- code that is data
static class Codes
{
    static int Sum(int a, int b = 1) => a + b;
    static System.Linq.Expressions.Expression<Func<int>> Code() => () => Sum(b: 1, a: 2); //! one word //! lambda
}
//---- a part of a list in a pattern
static class Bags { static bool Begins(List<int> bag) => bag is [1, .. var rest]; } //! List
//---- a function that is made with new
static class Bags { static void Show() { _ = new System.Action(Show); } } //! one word
//---- dynamic from an object, and with parts
static class Bags
{
    static void Show(dynamic box) //! dynamic
    {
        int size = (int)box;
        Bag bag = new Bag { Box = { Size = 1 } }; //! value
    }
}
class Bag { public dynamic Box = 3; } //! dynamic
//---- a string that keeps its holes open
static class Words { static void Show(int hp) { System.FormattableString text = $"{hp}"; } } //! one word
