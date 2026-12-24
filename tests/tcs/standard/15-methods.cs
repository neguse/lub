//---- 15.6.1: methods with every word that can stand in front
class Bat
{
    void Step() { }
    public int Hp() => 3;
    static int Count() => 1;
    public static T Same<T>(T item) => item;
}
//---- 15.6.2.1: a default value that is worked out
class Player { void Hurt(int amount = Most()) { } static int Most() => 3; } //! known before
//---- 15.6.2.1: a default value for a union
record struct Coin(int Worth);
record struct Heart();
union Drop(Coin, Heart, int);
class Chest
{
    void Fill(Drop drop = 3) { } //! null
    void Hide(Drop? drop = 3) { } //! null
    void Empty(Drop? drop = null) { }
}
record struct Slot(int Index, Drop Drop = 3); //! null
//---- 15.6.2.1: a parameter without a default value behind one with one
class Player { void Hurt(int amount = 1, string by) { } } //! without a value
//---- 15.6.2.1: values for parameters that are left out
enum Kind { Bat, Slime }
class Cave
{
    static void Put(int count, Kind kind = Kind.Bat, float speed = 1, string? name = null) { }
    static void Fill() { Put(1); Put(1, Kind.Slime); Put(1, name: "boss"); }
}
//---- 15.6.2.1: default for a parameter that is left out
class Bat { void Hurt(int amount = default) { } } //! there is no default
//---- 15.6.2.1: a new value for a parameter that is left out
record struct Cell(int X, int Y);
class Cave { void Go(Cell to = new Cell()) { } } //! write at least one part of Cell
//---- 15.6.2.1: what a default value sees
enum Side { Left, Right }
static class Caves
{
    const int Most = 3;
    static int Of(int Side, Side other = Side.Right, int most = Most) => Side + most;
    static int Of2(int a, int b = a) => b; //! there is no a here
}
//---- 15.6.2.1, 12.6.2.1: too many values, and too few
static class Caves
{
    static int Of(int a, int b = 2) => a + b;
    static int Of2() => Of(1) + Of(1, 2) + Of(1, b: 3);
    static int Of3() => Of(); //! Of needs a value for a
    static int Of4() => Of(1, 2, 3); //! Of takes 2 arguments, not 3
}
//---- 15.6.2.2: a parameter that gets another value
class Bat
{
    static int Next(int number)
    {
        number++;
        return number;
    }
}
//---- 15.6.2.3.1: a parameter that is the variable of the caller
class Bat { static void Heal(ref int hp) { hp = 9; } } //! there is no ref
//---- 15.6.2.3.2, 15.6.2.3.3, 15.6.2.3.4, 15.6.2.4: ref, out, in and params
class Player
{
    void Swap(ref int a) { } //! ref
    void Read(out int a) { a = 1; } //! out
    void Look(in int a) { } //! in
    void Peek(ref readonly int a) { } //! no ref //! readonly
    void All(params List<int> a) { } //! params
    void Keep(scoped int a) { } //! scoped
}
//---- 15.6.2.4: a list that a method takes in pieces
static class Bags { static int Count(params System.ReadOnlySpan<int> sizes) => 1; } //! params //! one word
//---- 15.6.3: a method of an object and one of the type
class Bat
{
    int hp = 3;
    int Hp() => this.hp;
    static int Sum(Bat a, Bat b) => a.Hp() + b.Hp();
}
//---- 15.6.4, 15.6.5: virtual, override and base
class Actor { public virtual int Hp() => 1; } //! virtual
class Bat : Actor
{
    public override int Hp() => base.Hp(); //! override //! base
}
//---- 15.6.4, 15.6.5: a class that gives back more than its base
class Actor { public virtual Actor Copy() => new Actor { }; } //! virtual
class Bat : Actor { public override Bat Copy() => new Bat { }; } //! override
//---- 15.6.6: an override that is the last one
class Bat { public sealed override string ToString() => "bat"; } //! there is no sealed //! there is no override
//---- 15.6.8: a method that others write
class Player { extern static void Beep(); } //! extern
//---- 15.6.8: a method that says that it is safe
static class Speaker { safe static extern void Beep(); } //! name
//---- 15.6.9.1: a partial method in a game
partial class Bat { public partial void Hurt(); } //! partial stands only //! partial stands only
//---- 15.6.10: extension methods for each kind of type
interface IActor { void Step(); }
enum Kind { Bat, Slime }
static class Tools
{
    static void Twice(this IActor actor) { actor.Step(); actor.Step(); }
    static string Name(this Kind kind) => $"{kind}";
    static T Last<T>(this List<T> list) => list[list.Count - 1];
    static int OrZero(this int? number) => number ?? 0;
    static int Sum(List<int> list) => list.Last() + Last(list);
}
//---- 15.6.10: an extension of every type
static class Everything { static int Twice<T>(this T thing) => 2; } //! this
//---- 15.6.10: an extension in a class with objects
class Player { static int Twice(this int number) => number * 2; } //! this
//---- 15.6.10: an extension by reference
static class Numbers { static void Add(this ref int number) { } } //! ref
//---- 15.6.10: an extension that C# never finds
static class Words { static string PadLeft(this string word, int width) => word; } //! PadLeft
//---- 15.6.10: an extension that a member hides
class Player { int hp = 3; }
static class Players
{
    static int hp(this Player player) => 4;
    static int Hp(Player player) => player.hp(); //! hp
}
//---- 15.6.10: two extensions that fit
static class Numbers { public static int Twice(this int number) => number * 2; }
static class Others { public static int Twice(this int number) => number + number; }
static class Game { static int Four() => 2.Twice(); } //! Twice
//---- 15.6.10: an extension of a wider number
static class Numbers { public static long Twice(this long number) => number * 2; }
static class Game { static long Four() => 2.Twice(); } //! Twice
//---- 15.6.10: an extension of a tuple and of a T that may be missing
static class Tools
{
    static int Width(this (int Low, int High) range) => range.High - range.Low; //! a tuple
    static T Or<T>(this T? value, T other) => other; //! T can stand for a T? itself
}
//---- 15.6.10, 12.8.10.3: an extension that only its own class sees does not stand in the way
static class One { static int Twice(this int number) => number * 2; }
static class Two { public static int Twice(this int number) => number * 3; }
static class Three { static int Read() => 1.Twice(); }
//---- 15.6.11: bodies with { } and with =>
class Bat
{
    int hp = 3;
    int Hp() => hp;
    void Hurt() { hp--; }
    void Bite() => Hurt();
    int Kind() => throw new Exception("a bat has no kind");
}
//---- 15.6.11: an arrow in front of a call in ( )
class Bat { static int count = 0; static void Hurt() { count++; } static void Bite() => (Hurt()); } //! without ( ) around it
//---- 15.6.11: an arrow in front of an assignment
class Player { int hp = 3; void Hurt() => hp -= 1; } //! ;
//---- 15.6.11: a method that gives back a value and does not
class Player { int Hp() { } } //! Hp
//---- 15.6.11: a method that gives back nothing and does
class Player { void Hurt() { return 3; } } //! gives nothing
//---- 15.6.11: an arrow in front of a new object and of a value that is dropped
class Bat
{
    static int Count() => 3;
    static void Make() => new Bat { }; //! has a call behind its =>
    static void Show() => Count(); //! not used
}
