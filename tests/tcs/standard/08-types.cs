//---- 8.1, 8.3.1: values and objects
class Bat { public int Hp = 3; }
record struct Cell(int X, int Y);
class Cave { Bat? boss = null; Cell start = new Cell(1, 1); int depth = 3; }
//---- 8.1, 24.3.1: a pointer
class Player { unsafe int* hp = null; } //! unsafe //! pointers
//---- 8.2.1: two variables with one object
class Bat { public int Hp = 3; }
static class Bats { static int Bite(Bat bat) { var same = bat; same.Hp = 1; return bat.Hp; } }
//---- 8.2.1: variables for everything and for many
class Bag { object first = "key"; int[] sizes = [1, 2]; } //! object //! arrays
//---- 8.2.2: a class
class Bat { public int Hp = 3; }
//---- 8.2.2: classes that build on each other
class Actor { public int Hp = 3; }
class Bat : Actor { } //! Actor
//---- 8.2.3: a type that holds everything
class Player { object bag = 3; } //! object
//---- 8.2.3, 8.2.4, 8.7, 12.3.3, 12.6.5, 12.6.6.2: objects that hold everything
static class Bags
{
    static int Open(object box) => (int)box; //! object
    static int Look(dynamic box) => box.Size + box[0] + box(1); //! dynamic
    static object Close(int size) => size; //! object
    static dynamic Make(dynamic size) => new System.Collections.ArrayList(size) { size }; //! dynamic //! dynamic //! one word //! constructors
}
//---- 8.2.4, 8.7: a type that is found while running
class Player { dynamic bag = 3; } //! dynamic
//---- 8.2.5: strings
static class Words { static string Line(string name, int hp) => name == "" ? "nobody" : $"{name} {hp}"; }
//---- 8.2.5, 12.13.5: + for strings
static class Words { static string Line(string name, int hp) => name + hp; } //! +
//---- 8.2.5, 12.8.7.1, 12.8.12.1, 12.8.12.3: the insides of a string
static class Words
{
    static int Length(string word) => word.Length; //! Length
    static int First(string word) => word[0]; //! string
}
//---- 8.2.6: an interface as a type
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
class Cave { List<IActor> actors = [new Bat { }]; void Step() { foreach (var actor in actors) actor.Step(); } }
//---- 8.2.6, 19.2.4: an interface with a base
interface IActor { void Step(); }
interface IEnemy : IActor { void Bite(); } //! interface
//---- 8.2.6, 12.6.6.2, 16.2.5, 19.6.1: a value with an interface
interface IActor { void Step(); }
record struct Bat(int Hp) : IActor { public void Step() { } } //! class
//---- 8.2.7, 17.1, 17.2.1: an array
class Bag { int[] sizes = [1, 2]; } //! arrays
//---- 8.2.7, 17.2.1: an array of arrays with two numbers
class Bag { int[,] sizes = new int[2, 3]; } //! List<T> //! Lists.Repeat
//---- 8.2.7, 18.4.2: the last place of an array
static class Bags { static int Last(int[] sizes) => sizes[^1]; } //! arrays //! ^
//---- 8.2.8: a function as a parameter
static class Steps { static int Twice(Func<int, int> step, int x) => step(step(x)); static int Four() => Twice(x => x + 1, 2); }
//---- 8.2.8, 21.2: a type for functions
delegate int Step(int x); //! delegate
//---- 8.2.8, 21.1: a function in a field
class Player { Func<int, int>? step = null; } //! Func
//---- 8.2.8, 21.1: a function in a local
static class Steps
{
    static int Twice(Func<int, int> step, int x)
    {
        var kept = step; //! only called
        return step(step(x));
    }
}
//---- 8.2.8: a function is handed on as it is
static class Steps
{
    static int Run(Func<int> step) => step();
    static int Twice(this Func<int> step) => step() + step();
    static int Same(Func<int> one) => Run(one) + Run((one)) + Run(step: one) + one.Twice() + Run(() => one());
}
//---- 8.2.8: a function that is chosen, and one that takes the place of another
static class Steps
{
    static int Run(Func<int> step) => step();
    static int Pick(Func<int> one, Func<int> other, bool isFirst) => Run(isFirst ? one : other); //! only called, and handed on //! only called, and handed on
    static int Turn(Func<int> one, Func<int> other)
    {
        one = other; //! only called, and handed on
        _ = one; //! only called, and handed on
        return one();
    }
}
//---- 8.3.1, 8.3.4, 16.2.1: a struct without record
struct Cell { public int X; } //! record struct
//---- 8.3.2: a type for every value
static class Bag { static int Size(System.ValueType item) => 3; } //! one word
//---- 8.3.3: the value that is all 0
record struct Cell(int X, int Y);
static class Cells
{
    static Cell Start() => new Cell(); //! at least one part
    static int None() => new int(); //! no new
}
//---- 8.3.4: a record struct
record struct Cell(int X, int Y) { public Cell Right() => new Cell(X + 1, Y); }
//---- 8.3.4, 16.5.2: a value that names itself in type arguments of a part
record struct Held<T>(int Id);
record struct Cell(Held<Cell> Next);
//---- 8.3.4, 16.5.2: a part whose type arguments hold the value
record struct Held<T>(int Id);
record struct Cell(Held<Cell?> Next); //! the < > of a value in Cell names a type that
//---- 8.3.4: how much one value holds
record struct Eight<T>(T A, T B, T C, T D, T E, T F, T G, T H);
record struct Four(int A, int B, int C);
record struct Half(Eight<Eight<Eight<Four>>> Parts);
record struct Whole(Half Left, Half Right); //! a Whole would hold too much
record struct Listed(Half Left, List<Half> Rest);
//---- 8.3.4, 16.5.2: a value with a T that names itself in type arguments of a part
record struct Held<T>(int Id);
record struct Same<T>(Held<Same<T>> Next, T Of);
record struct Other<T>(Held<Other<int>> Next, T Of); //! the < > of a value in Other names a type that
//---- 8.3.5, 8.3.6: numbers and bool
class Player { bool isAlive = true; byte hp = 3; int score = 0; long time = 0; float x = 0; double far = 0; }
//---- 8.3.5, 8.3.6, 8.3.8: numbers of kinds that are not there
class Player
{
    sbyte a = 1; //! sbyte
    short b = 1; //! short
    ushort c = 1; //! ushort
    uint d = 1; //! uint
    ulong e = 1; //! ulong
    decimal f = 1; //! decimal
}
//---- 8.3.5, 8.3.6: a number as wide as an address
class Player { nint at = 1; } //! nint
//---- 8.3.5, 8.3.6: a char
class Player { char mark = '@'; } //! char
//---- 8.3.7: float and double
static class Rules
{
    static float Half(float x) => x / 2;
    static bool IsNone(double x) => double.IsNaN(x) || x == 1.0 / 0.0;
}
//---- 8.3.9: bool
static class Rules { static bool IsOver(bool isDead, bool isWon) => isDead | isWon && !(isDead ^ isWon); }
//---- 8.3.10: an enum
enum Kind { Bat, Slime }
static class Kinds { static Kind First() => Kind.Bat; }
//---- 8.3.10: an enum with numbers
enum Kind : byte { Bat, Slime } //! no type
enum Level { Easy, Hard = 9 } //! no numbers
//---- 8.3.11.1, 8.3.11.2: a tuple as a result and in a local
static class Dice
{
    static (int Low, int High) Order(int a, int b) => a < b ? (a, b) : (b, a);
    static int Width(int a, int b) { var range = Order(a, b); return range.High - range.Low; }
    static int Turn(int a, int b) { var (first, second) = (b, a); return first - second; }
}
//---- 8.3.11.1, 8.4.2: a tuple as a type argument
static class Dice
{
    static T Same<T>(T roll) => roll;
    static (int Low, int High) Range() => (1, 6);
    static int Low() => Same(Range()).Low + Same<(int Low, int High)>(Range()).Low;
}
//---- 8.3.11.1, 8.4.2: a tuple as a type argument of an object
class Box<T> { public required T Item; }
static class Boxes { static void Show() { _ = new Box<(int Low, int High)> { Item = (1, 6) }; } } //! tuple
//---- 8.3.11.1: a tuple in a field
class Player { (int X, int Y) at = (1, 2); } //! tuple
//---- 8.3.11.1: a tuple as a parameter
static class Cave { static int Sum((int X, int Y) cell) => cell.X; } //! tuple
//---- 8.3.11.1: a tuple without names
static class Cave { static (int Low, int) Start() => (1, 2); } //! name
//---- 8.3.11.1, 8.3.11.3: a tuple with a name that C# gives
static class Cave { static (int Item1, int Item2) Start() => (1, 2); } //! Item1
//---- 8.3.11.2: a tuple that goes into variables that are there
static class Dice { static int Turn(int a, int b) { (a, b) = (b, a); return a - b; } } //! var (a, b)
//---- 8.3.11.3: the struct behind a tuple
static class Dice
{
    static ValueTuple<int, int> Pair() => (1, 2); //! ValueTuple
    static (int Low, int High) Range() => (1, 6);
    static int Low() => Range().Item1; //! Item1
}
//---- 8.3.12: a number that may be missing
static class Scores
{
    static int Read(int? best) => best ?? 0;
    static int Double(int? best) { if (best is { } score) return score * 2; return best == null ? 0 : 1; }
}
//---- 8.3.12: the members of Nullable<T>
static class Scores
{
    static int Read(int? best) => best.HasValue ? best.Value : 0; //! take the int out //! take the int out
    static int? Next(int? best) => best + 1; //! take the int out
}
//---- 8.3.12: two ?
class Player { int?? hp = null; } //! ?
//---- 8.3.13, 10.2.9, 10.3.7: a number into an object and out of it
static class Bag
{
    static object Close(int size) => size; //! object
    static int Open(object item) => (int)item; //! object
}
//---- 8.4.1, 8.4.2, 8.4.3: types with type arguments
class Box<T> { public List<T> Items = []; }
record struct Slot<K, V>(K Key, V Value);
class Shelf { Box<int> sizes = new Box<int> { }; Box<string?> names = new Box<string?> { }; List<Slot<string, Box<int>>> slots = []; }
//---- 8.4.1, 8.5: a type parameter as a key and as an order
static class Bags
{
    static int Kinds<T>(List<T> all)
    {
        HashSet<T> found = [];
        foreach (var one in all) found.Add(one);
        return found.Count;
    }
    static bool Has<T>(List<T> all, T one) => all.Contains(one);
    static List<T> Sorted<T>(List<T> all) => all.OrderBy(one => one);
    static bool Use(List<int> xs) => Has(xs, Kinds(xs)) && Sorted(xs).Count > 0;
}
//---- 8.5: a type argument that is no key and has no order
record struct Path(List<int> Steps);
static class Bags
{
    static int Kinds<T>(List<T> all)
    {
        HashSet<T> found = [];
        return found.Count;
    }
    static List<T> Sorted<T>(List<T> all) => all.OrderBy(one => one);
    static int Count(List<Path> all) => Kinds(all); //! no HashSet<Path>: a List<int> can not be
    static int Order(List<Path> all) => Sorted(all).Count; //! Path has no order
}
//---- 8.4.2: a type argument that is no key, in a type that is only written
record struct Path(List<int> Steps);
static class Bags { static int Take(HashSet<Path> all) => 3; } //! no HashSet<Path>: a List<int> can not be
class Bag { public Dictionary<List<int>, int> Counts = []; } //! no Dictionary<List<int>
//---- 8.4.2: a function as a type argument
class Shelf { List<Func<int, int>> steps = []; } //! Func
//---- 8.4.2: a function that takes a function, and one that takes a tuple
static class Tools
{
    static int Twice(Func<Func<int, int>, int> of) => 1; //! Func
    static int Pair(Func<(int A, int B), int> of) => 1; //! tuple
}
//---- 8.4.4: a type without its type arguments
static class Boxes { static void Show() { _ = typeof(List<>); } } //! typeof
//---- 8.4.5, 8.8, 15.2.5: constraints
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
//---- 8.5: what a type parameter can do
class Box<T>
{
    public required T Item;
    public List<T> Old = [];
    public T Swap(T next) { var last = Item; Old.Add(last); Item = next; return last; }
}
static class Boxes { static R Turn<T, R>(T item, Func<T, R> turn) => turn(item); }
//---- 8.5: what C# has for every type parameter
static class Boxes
{
    static bool IsNone<T>(T item) => item == null; //! null
    static bool IsSame<T>(T a, T b) => a.Equals(b); //! T
    static bool IsText<T>(T item) => item is string; //! T
}
//---- 8.5: a type parameter with ?
static class Boxes { static T? First<T>(List<T> items) => items[0]; } //! T
//---- 8.5, 12.8.3: a T that is shown
static class Rules { static string Line<T>(T thing) => $"{thing}"; } //! T
//---- 8.5: a T where the library asks for a value, an object or an enum
static class Boxes
{
    static bool IsEmpty<T>(List<T> all) => all.FirstOrNull(one => true) == null; //! no method FirstOrNull
    static int Kinds<T>() => Enum.GetValues<T>().Count; //! T is no enum
}
//---- 8.5: a new object of a type parameter
static class Bags { static T Make<T>() => new T { }; } //! there is no new for a T
//---- 8.6: code that is data
static class Codes
{
    static int Sum(int a, int b = 1) => a + b;
    static System.Linq.Expressions.Expression<Func<int>> Code() => () => Sum(b: 1, a: 2); //! one word //! lambda
}
//---- 8.6, 10.7.3: a lambda that stays readable
static class Codes { static System.Linq.Expressions.Expression<Func<int, int>> Next() => x => x + 1; } //! one word //! lambda
//---- 8.9.1, 8.9.2: an object that is there, and one that may be missing
class Bat { public int Hp = 3; }
static class Bats { static int Hp(Bat bat, Bat? other) => other is { } second ? bat.Hp + second.Hp : bat.Hp; }
//---- 8.9.3, 8.9.4.5, 8.9.5.1, 8.9.5.2, 8.9.5.3: a T? is taken out first
class Bat { public int Hp = 3; }
static class Bats
{
    static Bat? Same(Bat bat) => bat;
    static int Hp(Bat? bat) { if (bat is { } found) return found.Hp; return 0; }
    static string Name(string? name) => name ?? "nobody";
}
//---- 8.9.3, 8.9.5.1, 8.9.5.2, 12.8.7.1: a T? that was looked at
class Bat { public int Hp = 3; }
static class Bats
{
    static int Hp(Bat? bat)
    {
        if (bat != null) return bat.Hp; //! null
        return 0;
    }
}
//---- 8.9.4.1, 8.9.4.2: null is not looked at any more
#nullable disable //! #
class Bat { }
//---- 8.9.4.1, 8.9.4.3: only ? is allowed
#nullable enable annotations //! #
class Bat { }
//---- 8.9.4.1, 8.9.4.4: only the warnings
#nullable enable warnings //! #
class Bat { }
//---- 8.9.4.5, 8.9.5.1, 12.8.9.1, 12.8.9.2: !
class Bat { public int Hp = 3; }
static class Bats { static int Hp(Bat? bat) => bat!.Hp; } //! !
//---- 8.9.5.2: a T? that just got a value
static class Bats { static string Name() { string? name = "Bat"; string same = name; return same; } } //! null
//---- 8.9.5.3: a list of what may be missing
static class Bats { static List<string?> Names(List<string> names) => names; } //! List<string>
