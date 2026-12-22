//---- another name for a type
using Point = Cell; //! one name
record struct Cell(int X, int Y);
//---- another name for a tuple
using Point = (int X, int Y); //! one name
class Player { }
//---- the static members of a type without its name
using static Cave; //! using
static class Cave { public const int Width = 3; }
//---- using for every file
global using TinySystem; //! file
class Player { }
//---- a library under another name
extern alias Physics; //! extern //! types
class Player { }
//---- a namespace that is not there
using Phisics; //! Phisics
class Player { }
//---- a namespace with { }
namespace Cave //! namespace A;
{
    class Player { }
}
//---- a namespace of two words
namespace Cave.Actors; //! one word

class Player { }
//---- statements outside of a method
Console.WriteLine("start"); //! file
class Player { }
//---- a name with its namespace
namespace Cave;

class Player { Cave.Bag bag = new Bag { }; } //! one word
class Bag { }
//---- a name with global::
class Player { global::Bag bag = new Bag { }; } //! global //! ::
class Bag { }
//---- attributes of the whole program
[assembly: Version(1)] //! attribute
class Player { }
//---- attributes of the module
[module: Unsafe] //! attribute
class Player { }
//---- attributes that say what they belong to
[type: Slow] //! attribute
class Player
{
    [method: Slow] void Step() { } //! attribute
    void Hurt([param: Slow] int amount) { } //! attribute
    static void Heal<[typevar: Slow] T>(T thing) { } //! attribute
}
//---- a namespace of .NET
namespace System; //! System

class Player { }
//---- a namespace and a type with one name
namespace Cave; //! Cave

class Cave { }
//---- two types with one name
class Bag { }
record struct Bag(int Size); //! Bag
//---- two types that differ in the number of type parameters
class Bag { }
class Bag<T> { } //! Bag
//---- a type in the namespace of the library
namespace TinySystem; //! TinySystem

class Player { }
//---- a type that only its own file can see
file class Player { } //! file
//---- a type that says who can see it
public class Player { } //! public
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
//---- a member that the other type hides
class Bag { int size = 3; }
static class Bags { static int Size(Bag bag) => bag.size; } //! size
//---- a local before its declaration
class Player
{
    int hp = 3;

    int Hit()
    {
        var left = hp - 1; //! hp
        var hp = 5;
        return left + hp;
    }
}
//---- a local that reads itself
static class Dice
{
    static int Roll()
    {
        int sum = sum + 1; //! sum
        return sum;
    }
}
//---- two locals with one name
static class Dice
{
    static int Roll(int sides)
    {
        if (sides > 6)
        {
            var sum = 1; //! sum
            return sum;
        }
        var sum = 2;
        return sum;
    }
}
//---- a local of another section of a switch
static class Dice
{
    static int Roll(int sides)
    {
        switch (sides)
        {
            case 6:
                var sum = 1;
                return sum;
            default:
                sum = 2; //! sum
                return 3;
        }
    }
}
//---- a static method through an object
class Player
{
    public static int Count() => 1;
}
static class Game { static int Players(Player player) => player.Count(); } //! Count
//---- a method of an object through its type
class Player
{
    public int Hp() => 3;
}
static class Game { static int Left() => Player.Hp(); } //! Hp
//---- this in a static method
class Player
{
    int hp = 3;
    static int Hp() => this.hp; //! this
}
//---- a local with the name of a type parameter
static class Boxes { static int Size<T>(T item, int T) => T; } //! T
//---- var, and the name of its own type
enum Kind { Bat, Slime }
static class Kinds
{
    static bool IsBat()
    {
        var Kind = Kind.Bat; //! Kind
        return Kind == Kind.Bat;
    }
}
//---- two loops with one name
static class Search
{
    static void Run()
    {
    rows: while (true)
        {
        rows: while (true) break rows; //! rows
            break rows;
        }
    }
}
//---- two starts
class Game { static void Main() { } }
class Other { static void Main() { } } //! Main
//---- a start with arguments
class Game { static void Main(List<string> arguments) { } } //! Main
//---- a start that waits
class Game
{
    static async System.Threading.Tasks.Task Main() => await System.Threading.Tasks.Task.Delay(1); //! async //! one word //! await
}
