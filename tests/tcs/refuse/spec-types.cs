//---- an array
class Bag { int[] sizes = [1, 2]; } //! arrays
//---- an array of arrays with two numbers
class Bag { int[,] sizes = new int[2, 3]; } //! List<T> //! Lists.Repeat
//---- numbers of kinds that are not there
class Player
{
    sbyte a = 1; //! sbyte
    short b = 1; //! short
    ushort c = 1; //! ushort
    uint d = 1; //! uint
    ulong e = 1; //! ulong
    decimal f = 1; //! decimal
}
//---- a number as wide as an address
class Player { nint at = 1; } //! nint
//---- a char
class Player { char mark = '@'; } //! char
//---- a type that holds everything
class Player { object bag = 3; } //! object
//---- a type that is found while running
class Player { dynamic bag = 3; } //! dynamic
//---- a pointer
class Player { unsafe int* hp = null; } //! unsafe //! name
//---- a pointer to a function
class Player { unsafe delegate*<int, void> hit = null; } //! unsafe //! delegate
//---- a pointer to a function of C
class Player { unsafe delegate* unmanaged[Cdecl]<int, void> hit = null; } //! unsafe //! delegate
//---- a type for functions
delegate int Step(int x); //! delegate
//---- a function in a field
class Player { Func<int, int>? step = null; } //! Func
//---- a function in a local
static class Steps
{
    static int Twice(Func<int, int> step, int x)
    {
        var kept = step; //! kept
        return step(step(x));
    }
}
//---- a tuple in a field
class Player { (int X, int Y) at = (1, 2); } //! tuple
//---- a tuple as a parameter
static class Cave { static int Sum((int X, int Y) cell) => cell.X; } //! tuple
//---- a tuple without names
static class Cave { static (int Low, int) Start() => (1, 2); } //! name
//---- a tuple with a name that C# gives
static class Cave { static (int Item1, int Item2) Start() => (1, 2); } //! Item1
//---- two ?
class Player { int?? hp = null; } //! ?
//---- a type parameter with ?
static class Boxes { static T? First<T>(List<T> items) => items[0]; } //! T
//---- a struct
struct Cell { public int X; } //! struct
//---- a struct that says that it is readonly
readonly struct Cell { } //! readonly //! record struct
//---- a ref struct
ref struct Cell { } //! ref //! record struct
//---- a ref struct with an interface
interface IActor { void Step(); }
ref struct Bat : IActor { public void Step() { } } //! ref //! record struct //! interface
//---- a record that is an object
record Cell(int X, int Y); //! record struct
//---- a record that says that it is an object
record class Cell(int X, int Y); //! record struct
//---- a record struct that says that it is readonly
readonly record struct Cell(int X, int Y); //! readonly
//---- a class that others build on
abstract class Actor //! abstract
{
    public abstract void Step(); //! abstract //! body
}
//---- a class that nobody builds on
sealed class Actor { } //! sealed
//---- a class with a base class
class Actor { }
class Bat : Actor { } //! Actor
//---- a class with a base class that takes parts
class Bat(int hp) : Actor(hp) { } //! constructors //! {
class Actor { }
//---- a record with a base record
record Cell(int X); //! record struct
record Wall(int X) : Cell(X); //! record struct //! class
//---- virtual, override and base
class Actor { public virtual int Hp() => 1; } //! virtual
class Bat : Actor
{
    public override int Hp() => base.Hp(); //! override //! base
}
//---- a class with parts
class Player(int hp) { int left = 3; } //! constructors
//---- constructors
class Player
{
    int hp = 3;
    Player() : this(3) { } //! constructor
    Player(int hp) : base() { this.hp = hp; } //! constructor
}
//---- a constructor for the type itself
class Player
{
    static int count = 0;
    static Player() { count = 1; } //! constructor
}
//---- a destructor
class Player { ~Player() { } } //! destructors
//---- properties
class Player
{
    int hp = 3;
    public int Hp { get; set; } //! propert
    public int Left { get; private set; } //! propert
    public int Most { get; } = 5; //! propert
    public int Half => hp / 2; //! propert
    public int Next { get => hp; set => hp = value; } //! propert
    public int Start { get; init; } //! propert
    public int Kept { get => field; set => field = value; } //! propert
}
//---- attributes of a property and what is behind it
class Player
{
    [property: Slow] public int Hp { get; set; } //! attribute //! propert
    [field: Slow] public int Left { get; set; } //! attribute //! propert
    public int Next { [System.Obsolete] get { return 3; } } //! propert
    public int Last { got; } //! propert
}
//---- a property in two parts
partial class Player //! partial
{
    public partial int Hp { get; } //! partial //! propert
}
//---- indexers
class Bag
{
    List<int> sizes = [];
    public int this[int at] => sizes[at]; //! indexers
    public int this[string name] { get { return sizes[0]; } } //! indexers
}
//---- events
class Player
{
    public event Step Died; //! event
    public event Step Hit { add { } remove { } } //! event
}
//---- events and constructors in two parts
partial class Player //! partial
{
    partial event Step Died; //! partial //! events
    partial Player() { } //! partial //! constructors
}
//---- a type in a type
class Player { class Bag { } } //! type
//---- the operators of a class
class Player { public static Player operator +(Player a, Player b) => a; } //! operator
//---- an interface with a base
interface IActor { void Step(); }
interface IEnemy : IActor { void Bite(); } //! interface
//---- an interface that says in which direction it changes
interface IBox<out T> { T Get(); } //! out
interface ISink<in T> { void Put(T item); } //! in
//---- a method with a body in an interface
interface IActor { int Hp() => 3; } //! no body
//---- a static method of an interface
interface IActor { static int Count() => 3; } //! no word //! no body
//---- a static method that every class has to have
interface IActor { static abstract int Count(); } //! no word
//---- static members of an interface
interface IActor
{
    static int count = 0; //! no word //! only methods
    static abstract IActor operator +(IActor a, IActor b); //! no word //! operator
}
//---- a property in an interface
interface IActor { int Hp { get; } } //! propert
//---- a method for one interface only
interface IActor { void Step(); }
class Bat : IActor { void IActor.Step() { } } //! public
//---- a method that the interface asks for is missing
interface IActor { void Step(); }
class Bat : IActor { } //! Step
//---- a method of an interface that nobody else can see
interface IActor { void Step(); }
class Bat : IActor { void Step() { } } //! Step
//---- a value with an interface
interface IActor { void Step(); }
record struct Bat(int Hp) : IActor { public void Step() { } } //! class
//---- the numbers of an enum
enum Kind { Bat, Slime = 2 } //! no numbers
//---- the type below an enum
enum Kind : byte { Bat, Slime } //! no type
//---- an enum of two halves
enum Kind { Bat, Slime, Bat } //! Bat
//---- constraints
static class Boxes
{
    static T Same<T>(T a) where T : struct => a; //! where
    static T Thing<T>(T a) where T : class => a; //! where
    static T Made<T>() where T : new() => new T(); //! where
    static T Actor<T>(T a) where T : IActor => a; //! where
    static T Named<T>(T a) where T : notnull => a; //! where
    static T Flat<T>(T a) where T : unmanaged => a; //! where
    static T Loose<T>(T a) where T : allows ref struct => a; //! where
    static T Kind<T>(T a) where T : System.Enum => a; //! where
    static T Step<T>(T a) where T : System.Delegate => a; //! where
}
interface IActor { }
//---- a constraint of a method that overrides
class Boxes : Shelf
{
    public override T? Get<T>() where T : default => default; //! override //! where //! value
}
class Shelf { }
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
//---- an attribute in a game
class Player { [Obsolete] public void Hit() { } } //! attribute
//---- an attribute with arguments
class Player { [Obsolete("no", error: true)] public void Hit() { } } //! attribute
//---- an attribute with a type parameter, and one of a field behind a property
[Tag<int>] //! attribute
class Player { }
//---- an attribute of a parameter, with a named value
class Player { void Hit([Range(Low = 1)] int amount) { } } //! attribute
//---- a buffer of a fixed size
struct Head { public unsafe fixed int Parts[3]; } //! struct
//---- a field that is a reference
ref struct Head { public ref int Part; } //! ref //! record struct
//---- a struct with everything that C# lets it have
struct Cell //! record struct
{
    int x = 3;
    int y;
    public Cell(int x) { this.x = x; }
    public static Cell Make() => new Cell { };
    public readonly int Sum() => x + y;
}
//---- a record that is an object, with everything that C# lets it have
record Cell(int X, int Y) //! record struct
{
    public sealed override string ToString() => "cell";
}
record Wall(int X, int Y) : Cell(X, Y); //! record struct //! class
//---- a class that gives back more than its base
class Actor { public virtual Actor Copy() => new Actor { }; } //! virtual
class Bat : Actor { public override Bat Copy() => new Bat { }; } //! override
//---- static members that a type parameter has
static class Counting { static int Of<T>() where T : ICounted => T.Count(); } //! where
interface ICounted { static abstract int Count(); } //! no word
//---- static members that change with a type parameter
interface IBox<in T> { static T First() => default; } //! in front
//---- a method of an interface that is not public
interface IActor { internal void Step(); } //! no word
class Bat : IActor { public void Step() { } }
//---- attributes that the C# compiler reads
class Player
{
    int hp = 3;
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(hp))] void Fill() { } //! attribute
    [System.Runtime.CompilerServices.ModuleInitializer] public static void Start() { } //! attribute
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)] void Hurt() { } //! attribute
}
//---- pointers
class Memory
{
    static unsafe void Read(int* a, void* b, byte* c, Box<int>* d, nint e) //! unsafe //! name of a parameter
    {
        b = a;
        a = null;
        a = (int*)b; //! value
        c = (byte*)a; //! value
        a = (int*)e; //! value
        e = (nint)a; //! cast
        a[1] = *a + a[0]; //! value
        a = a + 1;
        if (a is null) return; //! == null
        fixed (int* at = &size) { } //! fixed
        System.Span<int> parts = stackalloc int[3]; //! one word //! stackalloc
        int* more = stackalloc int[3]; //! name of the variable
        fixed (int* at = parts) { } //! fixed
        fixed (char* at = "bat") { } //! fixed
        Look(stackalloc int[3]); //! stackalloc
        delegate*<int, void> call = &Hit; //! delegate
        delegate* managed<int, void> other = call; //! delegate
        call(3);
        head.Parts[a[0]] = 3;
    }

    static int size = 3;
    static Head head; //! initial value
    static void Hit(int x) { }
    static void Look(System.Span<int> parts) { } //! one word
}
struct Box<T> { public T Item; } //! record struct
unsafe struct Head { public fixed int Parts[3]; } //! unsafe //! record struct
//---- places of an array
static class Bags
{
    static int Sum(int[] sizes, int[,] places) => sizes[0] + places[1, 2] + sizes.Length; //! arrays //! arrays
}
//---- a struct whose constructor leaves something out
struct Cell //! record struct
{
    int x;
    int y;
    public Cell(int x) { this.x = x; }
}
//---- a buffer that is a value
[System.Runtime.CompilerServices.InlineArray(3)] //! attribute
struct Three { int first; } //! record struct
static class Threes
{
    static int Last(Three three) => three[2];
    static System.Span<int> All(ref Three three) => three; //! one word //! ref
}
//---- static members of an interface with everything
interface ICounted
{
    const int Most = 3; //! no word //! only methods
    static ICounted() { } //! no word //! name of a method
    static void Main() { } //! no word //! no body
}
//---- a list that a method takes in pieces
static class Bags { static int Count(params System.ReadOnlySpan<int> sizes) => 1; } //! params //! one word
//---- pointers to functions, taken and handed on
static class Hits
{
    static unsafe void Show(delegate*<object, void> hit) //! unsafe //! delegate
    {
        delegate*<string, void> narrow = hit; //! delegate
        var taken = &Hit; //! value
    }

    static void Hit(object thing) { } //! object
}
//---- the last place of an array
static class Bags { static int Last(int[] sizes) => sizes[^1]; } //! arrays //! ^
//---- an array that is cast to a part of it
static class Bags { static void Show(object[] things) { _ = (System.Span<string>)things; } } //! object //! cast
//---- as many values as the caller likes, as in C
class Printer
{
    void Print(__arglist) { Take(new System.ArgIterator(__arglist)); } //! __arglist //! one word //! __arglist
    void Take(System.ArgIterator values) { } //! one word
}
//---- a method that says that it is safe
static class Speaker { safe static extern void Beep(); } //! name
