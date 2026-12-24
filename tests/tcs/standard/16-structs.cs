//---- 16.2.1: values with parts, with a type parameter, and without parts
record struct Cell(int X, int Y = 1);
record struct Pair<A, B>(A First, B Second);
record struct Title();
//---- 16.2.1: a struct with everything that C# lets it have
struct Cell //! record struct
{
    int x = 3;
    int y;
    public Cell(int x) { this.x = x; }
    public static Cell Make() => new Cell { };
    public readonly int Sum() => x + y;
}
//---- 16.2.1: a record struct without ( )
record struct Title; //! expected (
record struct Rules { public const int Lives = 3; } //! expected (
//---- 16.2.2: a struct that says that it is readonly
readonly struct Cell { } //! readonly //! record struct
//---- 16.2.2: a record struct that says that it is readonly
readonly record struct Cell(int X, int Y); //! readonly
//---- 16.2.3: a ref struct
ref struct Cell { } //! ref //! record struct
//---- 16.2.3, 16.2.5: a ref struct with an interface
interface IActor { void Step(); }
ref struct Bat : IActor { public void Step() { } } //! ref //! record struct
//---- 16.2.4: a record struct in two parts
partial record struct Cell(int X, int Y); //! partial stands only in the files of a library
//---- 16.2.6: a value with a body
record struct Cell(int X, int Y)
{
    int Sum() => X + Y;
}
//---- 16.3.1: every kind of member that a value can have
record struct Cell(int X, int Y)
{
    public const int Most = 9;
    static readonly Cell Start = new Cell(1, 1);
    int Sum() => X + Y;
    static Cell Of(int number) => new Cell(number, number);
    public static Cell operator -(Cell cell) => new Cell(-cell.X, -cell.Y);
}
//---- 16.3.1: a field in a record struct
record struct Cell(int X, int Y) { int sum = 0; } //! ( )
//---- 16.3.1, 16.4.4.3: a part that is written again as a field
record struct Cell(int X, int Y) { public int X = X; } //! ( )
//---- 16.3.1: a static that changes in a value
record struct Cell(int X, int Y) { static int count = 0; } //! const, static readonly and methods
//---- 16.3.2, 16.5.12: a method that changes nothing and says so
record struct Cell(int X, int Y) { public readonly int Sum() => X + Y; } //! in front
//---- 16.4.1, 16.4.2: what a value can do without a word
record struct Cell(int X, int Y);
static class Cells
{
    static Cell Next(Cell cell) => cell with { X = cell.X + 1 };
    static bool IsStart(Cell cell) => cell == new Cell(1, 1);
    static HashSet<Cell> seen = [];
    static bool IsSeen(Cell cell) => seen.Contains(cell);
}
//---- 16.4.1: Equals that is written for a value
record struct Cell(int X, int Y) { public bool Equals(Cell other) => X == other.X; } //! Equals
//---- 16.4.2: the methods behind == and behind a key
record struct Cell(int X, int Y);
static class Cells
{
    static bool Same(Cell a, Cell b) => a.Equals(b); //! write ==
    static int Hash(Cell cell) => cell.GetHashCode(); //! a key needs none
}
//---- 16.4.2: a value with a list inside that is compared
record struct Path(List<int> Steps);
static class Paths { static bool Same(Path a, Path b) => a == b; } //! List<int>
//---- 16.4.3: a value as text
record struct Cell(int X, int Y);
static class Cells { static string Show(Cell cell) => $"at {cell}"; }
//---- 16.4.3: a record struct that says how it is shown
record struct Cell(int X, int Y) { public override string ToString() => "cell"; } //! override
//---- 16.4.3: ToString of a value
record struct Cell(int X, int Y) { static string Show(Cell cell) => cell.ToString(); } //! write $"{x}"
//---- 16.4.3, 16.4.4.4: names that C# gives to a record struct
record struct Cell(int X, int Y)
{
    int Deconstruct() => X; //! Deconstruct
    string PrintMembers() => ""; //! PrintMembers
}
//---- 16.4.4.2, 16.5.9: a value that is made from its parts
record struct Cell(int X, int Y = 1);
static class Cells
{
    static Cell Start() => new Cell(1);
    static Cell Next() => new Cell(Y: 3, X: 2);
}
//---- 16.4.4.2: a value without its parts, and one with { }
record struct Cell(int X, int Y);
static class Cells
{
    static Cell Start() => new Cell(); //! write at least one part of Cell
    static Cell Next() => new Cell { X = 1, Y = 2 }; //! write new Cell(...)
}
//---- 16.4.4.3: a part is read
record struct Cell(int X, int Y);
static class Cells { static int Sum(Cell cell) => cell.X + cell.Y; }
//---- 16.5.2: a value next to a list of its own kind
record struct Room(int Size, List<Room> Doors);
static class Rooms { static List<Room> Rest(Room room) => room.Doors; }
//---- 16.5.3: what every value inherits
record struct Cell(int X, int Y) { bool Same(Cell other) => this.Equals(other); } //! write ==
//---- 16.5.3: a value that is made from another one
record struct Cell(int X, int Y);
record struct Wall(int Height) : Cell; //! only a class implements an interface
//---- 16.5.4: a value in two variables
record struct Cell(int X, int Y);
static class Cells
{
    static bool Moves()
    {
        var a = new Cell(1, 1);
        var b = a;
        a = a with { X = 2 };
        return a != b;
    }
}
//---- 16.5.5: a value with 0 in every part
record struct Cell(int X, int Y);
static class Cells
{
    static Cell Zero() => default; //! there is no default
    static Cell None() => default(Cell); //! there is no default
}
//---- 16.5.6: a value in an object
record struct Cell(int X, int Y);
static class Cells { static object Box(Cell cell) => cell; } //! there is no object
//---- 16.5.6: a value in an interface
interface IActor { }
record struct Cell(int X, int Y);
static class Cells { static IActor Hide(Cell cell) => cell; } //! not an IActor
//---- 16.5.7: this in a value
record struct Cell(int X, int Y)
{
    Cell Up() => this with { Y = this.Y + 1 };
}
//---- 16.5.7: this gets another value
record struct Cell(int X, int Y) { void Reset() { this = new Cell(0, 0); } } //! can get a value
//---- 16.5.8.1: the values of a const, of a static readonly and of a part
record struct Cell(int X, int Y = 1)
{
    const string Name = "cell";
    static readonly Cell Start = new Cell(1);
}
//---- 16.5.8.1: a field with an initial value in a value
record struct Cell(int X, int Y) { public int Sum = X + Y; } //! stand in its ( )
//---- 16.5.8.2: a field that is a reference
ref struct Head { public ref int Part; } //! ref //! record struct
//---- 16.5.9: a constructor of a record struct
record struct Cell(int X, int Y) { public Cell() : this(1, 1) { } } //! constructor
//---- 16.5.9: a struct whose constructor leaves something out
struct Cell //! record struct
{
    int x;
    int y;
    public Cell(int x) { this.x = x; }
}
//---- 16.5.10: a static constructor in a value
record struct Cell(int X, int Y) { static Cell() { } } //! there are no constructors
//---- 16.5.11: a property of a value
record struct Cell(int X, int Y) { public int Sum => X + Y; } //! there are no properties
//---- 16.5.12: methods of a value
record struct Cell(int X, int Y)
{
    public int Sum() => X + Y;
    public Cell Next() => new Cell(Sum(), Y);
}
//---- 16.5.13: an indexer of a value
record struct Cell(int X, int Y) { public int this[int at] => at == 0 ? X : Y; } //! there are no indexers
//---- 16.5.14: an event of a value
record struct Cell(int X, int Y) { public event System.Action Moved; } //! there are no events
//---- 16.5.15.1, 16.5.15.4: a ref struct in a ref struct
ref struct Part { public int First; } //! there is no ref //! a struct is a record struct
ref struct Head { public Part Part; } //! there is no ref //! a struct is a record struct
//---- 16.5.15.2: a parameter of a ref struct that stays in the method
class Hits { static int First(scoped System.Span<int> hits) => hits[0]; } //! there is no scoped //! one word
//---- 16.5.15.3: a local of a ref struct
class Hits { static void Show() { scoped System.Span<int> hits = new int[3]; } } //! there is no scoped
//---- 16.5.15.5: an operator of a ref struct
ref struct Part //! there is no ref //! a struct is a record struct
{
    public int First;
    public static Part operator +(Part a, Part b) => a;
}
//---- 16.5.15.6: a method that gives back a part of its span
class Hits { static System.Span<int> Rest(System.Span<int> hits) => hits.Slice(1); } //! one word //! one word
//---- 16.5.15.7: a method that takes the place of a span
class Hits { static void Skip(ref System.Span<int> hits) { hits = hits.Slice(1); } } //! there is no ref //! one word
//---- 16.5.15.8: a span that a call gives through out
class Hits
{
    static void Take(out System.Span<int> hits) { hits = new int[3]; } //! there is no out //! one word //! there are no arrays
    static void Show() { Take(out var hits); } //! there is no out
}
//---- 16.5.15.9, 16.5.15.11: a ref struct that is made around a span
ref struct Part { public System.Span<int> Hits; } //! there is no ref //! a struct is a record struct
class Parts { static void Show() { var part = new Part { Hits = new int[3] }; } } //! there are no arrays
//---- 16.5.15.10: a span on the stack
class Hits { static int First() { System.Span<int> hits = stackalloc int[3]; return hits[0]; } } //! one word //! there is no stackalloc
