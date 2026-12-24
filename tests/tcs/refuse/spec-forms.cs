//---- a type whose name has only small letters
class player { } //! player
//---- a type parameter whose name has only small letters
class Box<t> { } //! t
//---- a character that is no part of C#
class Player { int hp = 3 ¤ 2; } //! signs
//---- a line that parts two versions of a file
class Player { int hp = 3; }
======== //! types
class Enemy { int hp = 3; }
//---- a script
#!/usr/bin/env dotnet //! #
class Player { }
//---- a file that asks for a package
#:package Physics@1.0 //! #
class Player { }
//---- files and libraries of a script
#r "Physics.dll" //! #
#load "Physics.csx" //! #
class Player { }
//---- a value that holds itself
record struct Node(int Value, Node? Next); //! Node
//---- a value that holds itself through a type parameter
record struct Box<T>(T Item);
record struct Node(int Value, Box<Node> Next); //! Node
//---- a union with one case
union Only(int); //! two cases
//---- a union with the same case twice
union Size(int, int); //! int
//---- a union with a case that can be missing
union Size(int, string?); //! string
//---- a union with an interface as a case
interface IActor { void Step(); }
union Target(IActor, int); //! IActor
//---- a class that lists its cases
closed class Shape { } //! types
//---- an extension block
static class Kinds { extension(int number) { public int Twice() => number * 2; } } //! extension
//---- an indexer in an extension block
static class Kinds { extension(List<int> list) { public int this[string name] => list[0]; } } //! extension
//---- as many values as the caller likes, as in C
class Printer
{
    void Print(__arglist) { Take(new System.ArgIterator(__arglist)); } //! __arglist //! one word //! __arglist
    void Take(System.ArgIterator values) { } //! one word
}
//---- an initial value that reads another field of the object
class Player
{
    int most = 3;
    int hp = most; //! most
}
//---- unsafe and fixed
static class Save
{
    static void Load(int[] parts) //! arrays
    {
        unsafe { } //! unsafe
        var x = 1;
        fixed (int* at = parts) { } //! fixed
    }
}
//---- break outside of a loop
static class Bags { static void Show() { break; } } //! break
//---- an attribute on a statement that hides warnings
static class Bags { static void Show() { [Quiet] var x = 1; } } //! expected
//---- a list that says how large it will be
static class Bags { static List<int> Make() => [with(capacity: 3), 1]; } //! value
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
//---- a list for a union
union Tree(int, List<Tree>);
static class Trees { static Tree Make() => [1, 2]; } //! Tree
//---- a case of a union that has to be converted first
union Size(long, string);
static class Sizes { static Size Make() => 3; } //! Size
//---- a call that is worked out from text
static class Words { static string Show(int hp) => string.Format("{0}", hp); } //! in string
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
//---- an order for values without one
record struct Cell(int X, int Y);
static class Cells
{
    static List<Cell> Sorted(List<Cell> cells) => cells.OrderBy(cell => cell); //! Cell
    static bool Less(Cell a, Cell b) => a < b; //! <
}
//---- a list as a key
class Shelf { Dictionary<List<int>, int> sizes = []; } //! List<int>
//---- a value with a list inside as a key
record struct Path(List<int> Steps);
class Shelf { HashSet<Path> paths = []; } //! Path
//---- a name in front of the index
static class Bags { static int First(List<int> bag) => bag[index: 0]; } //! ]
//---- the distance between two names of an enum
enum Kind { Bat, Slime }
static class Kinds { static int Steps(Kind kind) => kind - Kind.Bat; } //! -
//---- ++ as the body of a method
class Player { int hp = 3; void Heal() => hp++; } //! ++
//---- a call that gives back something as the body of a method that does not
class Player { int hp = 3; int Hp() => hp; void Heal() => Hp(); } //! the result is not used
//---- a cast to the type that it has
static class Words { static string Same(string word) => (string)word; } //! cast
//---- a cast to an interface, to a union and to a value
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
record struct Cell(int X, int Y);
union Place(Cell, string);
static class Casts
{
    static IActor Actor(Bat bat) => (IActor)bat; //! cast
    static Place Put(Cell cell) => (Place)cell; //! cast
    static Cell Same(Cell cell) => (Cell)cell; //! cast
}
//---- { } with a _ behind it
static class Bats { static bool Has(int? hp) => hp is { } _; } //! name
//---- a lambda with one parameter that is a _
static class Bags { static int All(List<int> bag) => bag.Count(_ => true); } //! _
//---- ++ behind ( )
static class Bags { static void Show(int size) { (size)++; } } //! ( )
//---- a with that changes nothing
record struct Cell(int X, int Y);
static class Cells { static Cell Copy(Cell cell) => cell with { }; } //! at least one
//---- >>> for a type of its own
record struct Bits(int All) { public static Bits operator >>>(Bits bits, int by) => new Bits(bits.All >>> by); } //! + - * / and %
//---- an object or null, behind var
class Bat { public Bat? Next = null; }
static class Bats { static void Show(bool isLast, Bat bat) { var next = isLast ? null : bat; } } //! two sides
//---- a line that ends as only C# ends it
class Player { int hp = 3; } class Bat { } //! character
//---- await behind the end of a try
static class Save
{
    static async void Load(File file) //! async
    {
        try { } //! try
        finally { await file; } //! await
    }
}
//---- an attribute that says who puts a method together while it waits
static class Save
{
    [System.Runtime.CompilerServices.AsyncMethodBuilder(typeof(System.Runtime.CompilerServices.AsyncValueTaskMethodBuilder))] //! attributes
    static async System.Threading.Tasks.ValueTask Load(File file) //! async //! one word
    {
        await file; //! await
    }
}
