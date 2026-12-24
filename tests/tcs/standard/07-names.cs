//---- 7.1.1, 7.1.2, 7.2: a program that starts in Main and ends with it
static class Dice { static void Main() { Console.WriteLine("3"); } }
//---- 7.1.1, 7.1.2, 7.2: a start that gives back a number
static class Dice { static int Main() => 0; } //! Main
//---- 7.1.1, 7.1.2: two starts
class Game { static void Main() { } }
class Other { static void Main() { } } //! Main
//---- 7.1.1, 7.1.2: a start with arguments
class Game { static void Main(List<string> arguments) { } } //! Main
//---- 7.1.2: a start that waits
class Game
{
    static async System.Threading.Tasks.Task Main() => await System.Threading.Tasks.Task.Delay(1); //! async //! one word //! await
}
//---- 7.1.2: a start that says public, and Main as the name of something else
static class Cave { public static void Main() { } }
class Player { int Main = 3; int Twice() => Main * 2; }
record struct Road(int Main);
static class Roads { static int Same(int Main) => Main; }
//---- 7.1.2: a start with a type parameter, in a class with one, of an object and in a value
static class Cave { static void Main<T>() { } } //! Main
//---- 7.1.2: a start in a class with a type parameter
class Cave<T> { static void Main() { } } //! Main
//---- 7.1.2: a start of an object
class Cave { void Main() { } } //! Main
//---- 7.1.2: a start in a value
record struct Cell(int X) { static void Main() { } } //! Main
//---- 7.1.2: a start that an interface asks for
interface IStart { void Main(); } //! Main
//---- 7.1.2: a start that is an extension
static class Cave { static void Main(this string name) { } } //! Main
//---- 7.1.3, 14.2: statements outside of a method
Console.WriteLine("start"); //! file
class Player { }
//---- 7.2: a method that runs at the end
class Save { ~Save() { } } //! destructors
//---- 7.3: one name in two methods, and in two blocks beside each other
class Player
{
    int Hurt(int amount) { var left = 3 - amount; return left; }
    void Rest() { { var left = 1; _ = Hurt(left); } { var left = 2; _ = Hurt(left); } }
}
//---- 7.3, 15.3.1: a field and a method with one name
class Player
{
    int hp = 3;
    int hp() => 3; //! hp
}
//---- 7.3: two types with one name
class Bag { }
record struct Bag(int Size); //! Bag
//---- 7.3: two types that differ in the number of type parameters
class Bag { }
class Bag<T> { } //! Bag
//---- 7.3: a namespace and a type with one name
namespace Cave; //! Cave

class Cave { }
//---- 7.3: two locals with one name
static class Dice
{
    static int Roll(int sides)
    {
        if (sides > 6)
        {
            var sum = 1;
            return sum;
        }
        var sum = 2; //! sum
        return sum;
    }
}
//---- 7.3: a local with the name of a type parameter
static class Boxes { static int Size<T>(T item, int T) => T; } //! T
//---- 7.3: one name for two patterns in one place
static class Cave
{
    static int Twice(int? sent)
    {
        _ = sent is { } found;
        _ = sent is { } found; //! found
        return 1;
    }
    static int Sides(int? sent, bool isBat) => isBat ? (sent is { } found ? found : 1) : (sent is { } found ? found : 2); //! already //! no value
}
//---- 7.4.1, 7.4.5: the members that a class writes
class Bat { public int Hp = 3; public static int Most() => 9; public int Left(int hit) => Hp - hit; }
static class Bats { static int Look(Bat bat) => bat.Hp + bat.Left(1) + Bat.Most(); }
//---- 7.4.1, 7.4.5: the members that C# takes over from object
class Bat { }
static class Bats
{
    static bool IsSame(Bat a, Bat b) => a.Equals(b); //! ==
    static string Name(Bat bat) => bat.GetType().Name; //! GetType
}
//---- 7.4.2: a namespace with types
namespace Cave;

class Bat { }
enum Kind { Bat, Slime }
//---- 7.4.2: a delegate in a namespace
namespace Cave;

delegate void Hit(int amount); //! delegate
//---- 7.4.3: the members that a record struct writes
record struct Cell(int X, int Y) { public const int Size = 8; public int Sum() => X + Y; }
static class Cells { static int Look(Cell cell) => cell.X + cell.Sum() * Cell.Size; }
//---- 7.4.3: the members that C# gives to every struct
record struct Cell(int X, int Y);
static class Cells
{
    static string Text(Cell cell) => cell.ToString(); //! ToString
    static bool IsSame(Cell a, Cell b) => a.Equals(b); //! ==
}
//---- 7.4.4: the names of an enum
enum Kind { Bat, Slime }
static class Kinds { static bool IsBat(Kind kind) => kind == Kind.Bat; }
//---- 7.4.4: the members that C# gives to every enum
enum Kind { Bat, Slime }
static class Kinds
{
    static string Name(Kind kind) => kind.ToString(); //! ToString
    static bool IsBat(Kind kind) => kind.HasFlag(Kind.Bat); //! HasFlag
}
//---- 7.4.6: the methods that an interface writes
interface IActor { int Hp(); }
static class Actors { static int Left(IActor actor) => actor.Hp(); }
//---- 7.4.6: the members that C# takes over from object
interface IActor { int Hp(); }
static class Actors { static string? Name(IActor actor) => actor.ToString(); } //! ToString
//---- 7.4.7, 9.2.4, 17.4, 17.5: places of an array
static class Bags
{
    static int Sum(int[] sizes, int[,] places) => sizes[0] + places[1, 2] + sizes.Length; //! arrays //! arrays
}
//---- 7.4.8: a member of a function
static class Steps { static int Run(Func<int, int> step) => step.Invoke(3); } //! Invoke
//---- 7.5.2, 7.5.3: public, and nothing
class Bat { public int Hp = 3; int hunger = 2; bool IsHungrier(Bat other) => hunger > other.hunger; }
static class Bats { static int Hp(Bat bat) => bat.Hp; }
//---- 7.5.3: a member that the other type hides
class Bag { int size = 3; }
static class Bags { static int Size(Bag bag) => bag.size; } //! size
//---- 7.5.2, 15.3.6: a private field that says so
class Player { private int hp = 3; } //! private
//---- 7.5.2, 15.2.2.1: a type that says who can see it
public class Player { } //! public
//---- 7.5.2, 7.5.3, 7.5.4, 15.3.6: protected, internal and both
class Player
{
    protected int hp = 3; //! protected
    internal int mana = 3; //! internal
}
//---- 7.5.2, 7.5.4, 15.3.6: private and protected
class Player { private protected int hp = 3; } //! private //! protected
//---- 7.5.5: a public member with a type of the game
class Bat { }
class Cave { public List<Bat> Bats = []; public Bat? First() => Bats.FirstOrNull(bat => true); }
//---- 7.6: operators that differ in their types
record struct Speed(float X)
{
    public static Speed operator *(Speed a, float b) => new Speed(a.X * b);
    public static Speed operator *(float a, Speed b) => new Speed(a * b.X);
}
//---- 7.6, 12.8.10.2, 15.3.1: two methods with one name
class Player
{
    void Hurt(int amount) { }
    void Hurt(string by) { } //! Hurt
}
//---- 7.6, 15.3.1: two methods with one name, one of them static
class Player
{
    void Hurt(int amount) { }
    static void Hurt(long amount) { } //! Hurt
    static void Show() { Hurt(1); } //! this
}
//---- 7.7.1: a name in front of its declaration
class Player
{
    int Left() => hp - Rules.Hit;
    int hp = 3;
}
static class Rules { public const int Hit = 1; }
//---- 7.7.1: where the variable of a pattern can be seen
static class Cave
{
    static int Behind(int? sent, List<int?> all)
    {
        _ = sent is { } found;
        found = 3;
        if (!(sent is { } other)) throw new Exception(sent is { } last ? $"{last}" : "nothing");
        return found + other + all.Count(one => one is { } here && here > 1);
    }
    static int Body(int? sent) => sent is { } found ? found : 0;
    static int Lines(int? sent, bool isBat) => isBat switch { true => sent is { } found ? found : 1, false => sent is { } found ? found : 2 };
}
//---- 7.7.2.2: a local, a parameter and a parameter of a lambda in front of another name
class Player
{
    int hp = 3;
    int Hurt(int hp) => this.hp - hp;
    int Rest() { var hp = 9; return hp; }
    static int Sum(List<int> hits, int x) => hits.Sum(x => x) + x;
}
//---- 7.7.2.2: a type in a type in front of another type
class Bat { }
class Cave { class Bat { public int Hp = 3; } } //! type
//---- 7.7.2.2, 7.8.1: a type beside a member and a local of its name
class Slime { public int Hp = 3; }
class Cave
{
    int Slime(Slime slime) => slime.Hp;
    static int List() { List<int> all = []; var Slime = new Slime { }; return all.Count + Slime.Hp; }
}
//---- 7.7.2.2: a local and a parameter in front of a method
class Cave
{
    int depth = 3;
    int Count() => depth;
    static int Most() => 9;
    int Read(int Most) { var Count = 2; return this.Count() + Cave.Most() + Count + Most; }
}
//---- 7.7.2.2: a method behind a local of its name
class Cave
{
    int Count() => 3;
    int Read() { var Count = 2; return Count(); } //! not a method
}
//---- 7.7.2.2: a local with a name that the language knows
enum Kind { Bat, Slime }
static class Caves
{
    static void Stop() { var Exception = 3; if (Exception > 2) throw new Exception("deep"); }
    static int Call(int Func, Func<int> more) => Func + more();
    static int Count() { var Enum = 3; return Enum.GetValues<Kind>().Count; } //! int has no method GetValues
}
//---- 7.7.2.3: a member in front of that of the base class
class Actor { public int Hp() => 3; }
class Bat : Actor { new public int Hp() => 1; } //! new
//---- 7.8.1, 7.8.2: a type by its one word
class Player { Slime? foe = null; Random dice = new Random { Seed = 1 }; }
class Slime { }
//---- 7.8.2: the own type in front of that of the library
namespace Cave;

class Random { public int Next = 4; }
class Dice { int Roll() => new Random { }.Next; }
//---- 7.8.1, 7.8.3: a name with its namespace
namespace Cave;

class Player { Cave.Bag bag = new Bag { }; } //! one word
class Bag { }
//---- 7.8.1, 7.8.3, 14.9.1: a name with global::
class Player { global::Bag bag = new Bag { }; } //! global
class Bag { }
//---- 7.8.1: a type that is not there, and a namespace where a type stands
namespace Cave;

class Player
{
    Dragon? foe = null; //! there is no type Dragon
    Cave? home = null; //! Cave is a namespace
}
//---- 7.8.1: Exception and Enum where a type stands
static class Caves { static void Say(Exception what) { } } //! Exception stands only in
class Bag { Enum? kind = null; } //! Enum stands only in
//---- 7.8.2: a List of the game, and the List that the library gives
class List<T> { public int Hp = 3; }
static class Cave
{
    static int Hp(List<int> all) => all.Hp;
    static int Bytes(string text)
    {
        var sum = 0;
        foreach (var one in text.Chars()) sum += one.ByteCount();
        return sum;
    }
}
//---- 7.9: an object that nobody holds
class Bat { }
static class Cave { static void Fill(List<Bat> bats) { bats.Add(new Bat { }); bats.Clear(); } }
//---- 7.9: a method that is called when nobody holds the object
class Bat { ~Bat() { } } //! destructors
//---- 7.10: effects in the order in which they are written
static class Dice
{
    static int Say(int x) { Console.WriteLine($"{x}"); return x; }
    static void Main() { Console.WriteLine($"{Say(1) + Say(2) * Say(3)}"); }
}
