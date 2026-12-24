//---- 15.2.1: a class with type parameters and interfaces
interface IActor { void Step(); }
interface IBox<T> { T Get(); }
class Chest<T> : IActor, IBox<int>
{
    public required T Item;
    public void Step() { }
    public int Get() => 1;
}
//---- 15.2.1: a ; behind a class, and one for the whole body
class Bat { }; //! no ; behind a type
class Bag; //! expected {
//---- 15.2.2.1: static in front of a class
static class Rules { public const int Lives = 3; }
//---- 15.2.2.1: a type that only its own file can see
file class Player { } //! file
//---- 15.2.2.2, 15.6.7: a class that others build on
abstract class Actor //! abstract
{
    public abstract void Step(); //! abstract
}
//---- 15.2.2.3: a class that nobody builds on
sealed class Actor { } //! sealed
//---- 15.2.2.4.1: a static class with everything it can hold
static class Rules
{
    public const int Lives = 3;
    static int score = 0;
    static readonly List<int> Sizes = [1, 2];
    static void Win() { score += Lives; }
    public static int Twice(this int number) => number * 2;
}
//---- 15.2.2.4.1: a static class with a type parameter
static class Boxes<T> { static T Same(T item) => item; } //! no type parameters
//---- 15.2.2.4.2: a static class in front of a point
static class Rules { public const int Lives = 3; }
static class Game { static int Twice() => Rules.Lives * 2; }
//---- 15.2.2.4.2: typeof with a static class
static class Rules { }
static class Game { static void Show() { var rules = typeof(Rules); } } //! there is no typeof
//---- 15.2.3: a class with two type parameters
class Pair<A, B>
{
    public required A First;
    public required B Second;
}
//---- 15.2.3: an attribute in front of a type parameter
class Box<[Saved] T> { } //! there are no attributes
//---- 15.2.4.1: a class with two interfaces
interface IActor { void Step(); }
interface ISound { void Play(); }
class Bat : IActor, ISound
{
    public void Step() { }
    public void Play() { }
}
//---- 15.2.4.1: a base class in front of an interface
class Actor { }
interface ISound { }
class Bat : Actor, ISound { } //! Actor is no interface
//---- 15.2.4.2: a class with a base class
class Actor { }
class Bat : Actor { } //! Actor
//---- 15.2.4.2, 15.11.2: a class with a base class that takes parts
class Bat(int hp) : Actor(hp) { } //! constructors //! {
class Actor { }
//---- 15.2.4.3: an interface that is filled in with the type parameter of the class
interface IBox<T> { T Get(); }
class Pile<T> : IBox<List<T>>
{
    List<T> items = [];
    public List<T> Get() => items;
}
//---- 15.2.5, 15.6.5: a constraint of a method that overrides
class Boxes : Shelf
{
    public override T? Get<T>() where T : default => default; //! override //! where //! value
}
class Shelf { }
//---- 15.2.5, 19.4.3: static members that a type parameter has
static class Counting { static int Of<T>() where T : ICounted => T.Count(); } //! where
interface ICounted { static abstract int Count(); } //! no word
//---- 15.2.6: members in any order
class Bat
{
    void Hurt() { hp -= Bite; }
    const int Bite = 2;
    int hp = 3;
}
//---- 15.2.7: a class in two parts
partial class Bat { public int Hp = 3; } //! partial stands only in the files of a library
partial class Bat { public int Bite = 1; } //! partial stands only in the files of a library
//---- 15.3.1: every kind of member that a class can have
class Bat
{
    const int Most = 9;
    static int count = 0;
    int hp = 3;
    void Hurt() { hp--; }
    static void Count() { count++; }
}
//---- 15.3.1: a method with the name of its class
class Player { int Player() => 3; } //! Player
//---- 15.3.2: a class with type parameters as a type inside of itself
class Box<T>
{
    public required T Item;
    Box<T> Same() => this;
    static Box<T> Of(T item) => new Box<T> { Item = item };
}
//---- 15.3.3: the members of a class whose type parameters are filled in
class Box<T>
{
    public required T Item;
    public List<T> Both(T other) => [Item, other];
}
static class Boxes { static List<int> Next(Box<int> box) => box.Both(box.Item + 1); }
//---- 15.3.4: a member that comes from a base class
class Actor { public int Hp = 3; }
class Bat : Actor { int Twice() => this.Hp * 2; } //! Actor is no interface //! no Hp
//---- 15.3.5: a method that hides another
class Player { new int Hp() => 3; } //! new
//---- 15.3.6: public, and nothing in front
class Bat
{
    public int Hp = 3;
    int bite = 1;
    int Bite(Bat other) => other.bite;
}
//---- 15.3.7: a public member with a type of the program
class Nest { }
class Bat
{
    public Nest? Home = null;
    public Nest Build(Nest other) => other;
}
//---- 15.3.8: static through the type, the others through an object
class Bat
{
    static int count = 0;
    int hp = 3;
    static int Sum(Bat bat) => bat.hp + Bat.count + count;
    int Twice() => hp + this.hp;
}
//---- 15.3.9.1: a type in a type
class Player { class Bag { } } //! type
//---- 15.3.9.2: the name of a type in a type
class Player { public class Bag { } } //! a type does not stand in another one
class Game { Player.Bag? bag = null; } //! one word
//---- 15.3.9.3: a type in a type that only the outer one sees
class Player { private class Bag { } } //! there is no private //! a type does not stand in another one
//---- 15.3.9.4: a type in a type that hides another
class Actor { public class Bag { } } //! a type does not stand in another one
class Player : Actor { new class Bag { } } //! new is a word of C#
//---- 15.3.9.5: a type in a type that is told its outer object
class Player
{
    class Bag { public required Player Owner; } //! a type does not stand in another one
    Bag Make() => new Bag { Owner = this };
}
//---- 15.3.9.6: a type in a type that reads what its outer one keeps to itself
class Player
{
    static int count = 0;
    class Bag { int Number() => count; } //! a type does not stand in another one
}
//---- 15.3.9.7: a type in a type with a type parameter
class Box<T> { record struct Entry(T Item); } //! a type does not stand in another one
//---- 15.3.10.1: names next to those that C# gives
class Bat
{
    int Hp() => 3;
    int GetHp() => 3;
    int getHp() => 3;
}
//---- 15.3.10.1, 15.3.10.2, 15.3.10.6: names that C# gives to every type
class Player
{
    string ToString() => "player"; //! ToString
    bool Equals(Player other) => true; //! Equals
    int GetHashCode() => 1; //! GetHashCode
    int get_Hp() => 1; //! get_Hp
    int op_Addition() => 1; //! op_Addition
}
//---- 15.3.10.3: names that an event would take
class Bat
{
    void add_Died() { }
    void remove_Died() { }
}
//---- 15.3.10.4: the name Item
class Bag { int Item() => 3; }
//---- 15.3.10.4: the name of what an indexer would call
class Bag { int get_Item(int at) => at; } //! get_Item
//---- 15.3.10.5: the name of a destructor
class Bat { void Finalize() { } } //! Finalize
