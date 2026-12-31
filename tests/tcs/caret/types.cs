//---- where a type stands there are types of which there are values
enum Kind { Bat, Slime }
class Bat { }
record struct Cell(int X, int Y);
static class Paint { }
interface IActor { }
class Game
{
    int hp = 1;
    B
    //  ^ Kind Bat Cell IActor Game List float string -Paint -Math -hp -Run
    public B
    //     ^ Kind Bat -Paint
    void Run(B
    //       ^ Kind Bat -Paint -hp
    void Rest(int hp, List<B
    //                     ^ Kind Bat -Paint -hp
}
record struct Pair(int A, B
//                        ^ Kind Bat -Paint
class Last
{
    List<B
    //   ^ Kind Bat -Paint
    const B
    //    ^ Kind int bool string -Bat -Cell -List
}
//---- the types between < and >, also behind the first <
enum Kind { Bat, Slime }
class Bat { public int Hp = 1; public T Pick<T>(T one) => one; }
static class Tools { public static T Last<T>(List<T> all) => all[0]; }
class Game
{
    void Run(int hp, Bat bat)
    {
        List<
        //   ^ Kind Bat List int -Tools -Math -hp -bat -Run
        Dictionary<string, B
        //                 ^ Kind Bat List int -Tools -hp
        var own = List<B
        //             ^ Kind Bat List int -Tools -hp
        var last = Tools.Last<B
        //                    ^ Kind Bat List int -Tools -hp
        var best = bat.Pick<B
        //                  ^ Kind Bat List int -Tools -hp
        foreach (var kind in Enum.GetValues<K
        //                                  ^= Kind
        if (hp<h
        //     ^ hp Run -Bat
        if (bat.Hp<h
        //         ^ hp Run -Bat
    }
}
//---- in the middle of a value a type is there for what belongs to it, and in front of a new local by itself
enum Kind { Bat, Slime }
class Bat { public int Hp = 1; }
class Wolf { public static int Count = 0; }
class Bear { static int count = 0; }
static class Paint { public static int Ball() => 1; }
static class Hidden { static int Ball() => 1; }
class Game
{
    void Run<T>(int hp, T one)
    {
        hp = x
        //   ^ Kind Wolf Paint Math Grid int float Enum -Bat -Bear -Hidden -List -string -bool -T
        if (x
        //  ^ Kind Wolf Paint int -Bat -Bear -Hidden -string -T
        x
        //  ^ Kind Wolf Paint Bat Bear List string bool int T -Hidden
        (x
        //  ^ Kind Wolf Paint Bat Bear List string bool int T hp -Hidden
        (int Low, x
        //        ^ Kind Wolf Bat Bear List string bool int T -hp -Paint -Hidden
    }
}
//---- the interfaces of a class
interface IActor { }
class Bat { }
class Game : I
//           ^ IActor -Bat -Game -float
//---- the cases of a union
interface IActor { }
class Bat { }
union Any(Bat, B
//             ^ Bat float -IActor
//---- what can be made with new
enum Kind { Bat, Slime }
class Bat { }
record struct Cell(int X, int Y);
static class Paint { }
interface IActor { }
union Any(Bat, Cell);
class Game
{
    void Run()
    {
        var bat = new B
        //            ^ Bat Cell Game -Kind -Paint -IActor -Any -List -float
    }
}
//---- what an object gets, without what it has been given
class Bat
{
    public int Hp = 1;
    public required string Name;
    int hidden = 0;
    public static int Count = 0;
    public void Fly() { hidden += 1; }
}
class Game
{
    void Run()
    {
        var bat = new Bat { N
        //                  ^= Name Hp
        var other = new Bat { Hp = 3, N
        //                            ^= Name
    }
}
//---- the parts that a copy changes
record struct Cell(int X, int Y) { public const int Size = 16; }
class Game
{
    void Run(Cell cell)
    {
        var other = cell with { X
        //                      ^= X Y
        var third = cell with { X = 1, Y
        //                             ^= Y
    }
}
//---- what a value can turn out to be
record struct Hit(int By);
class Died { }
union Event(Hit, Died);
class Game
{
    void Run(Event happened, Event? maybe)
    {
        if (happened is H
        //              ^= Hit Died
        if (maybe is H
        //           ^= Hit Died
        if (happened is not H
        //                  ^= Hit Died
        if (maybe is not Hit or D
        //                      ^= Died
        switch (happened)
        {
            case Hit hit: break;
            case D
            //   ^= Died
        }
        var text = happened switch { Hit => "hit", D
        //                                         ^= Died
        var word = happened switch { Hit or D
        //                                  ^= Died
    }
}
//---- the names of an enum stand there with the enum in front
enum Kind { Bat, Slime, Wolf }
class Game
{
    const int Most = 3;
    void Run(Kind kind, int hp)
    {
        switch (kind)
        {
            case Kind.Bat: break;
            case S
            //   ^ Kind.Slime Kind.Wolf Kind -Kind.Bat -hp
        }
        var word = kind switch { Kind.Bat or Kind.Wolf or S
        //                                                ^= Kind.Slime Kind
        var both = (kind, kind) switch { (Kind.Bat or Kind.Wolf, S
        //                                                       ^= Kind.Bat Kind.Slime Kind.Wolf Kind
    }
}
//---- all other values are asked for a const, which has their type
enum Kind { Bat, Slime }
static class Limits { public const int Least = 1; public const float Gravity = 9.8f; const int hidden = 2; }
static class Words { public const string First = "a"; }
class Game
{
    const int Most = 3;
    const int Two = 2;
    const Kind Best = Kind.Slime;
    const string Name = "game";
    static int Now = 4;
    void Run(Kind kind, Kind? maybe, int hp, byte low, string word, Game other)
    {
        if (kind is B
        //          ^= Best
        if (maybe is not B
        //               ^= Best
        if (hp is M
        //        ^= Most Two
        if (hp is Most or T
        //                ^= Two
        if (low is M
        //         ^= Most Two
        if (word is N
        //          ^= Name
        if (other is G
        //           ^! a Game does not hold one of several types; only a union does
        switch (hp)
        {
            case Two: break;
            case M
            //   ^= Most Limits Game
        }
        var text = word switch { "" => 1, N
        //                                ^= Name Words Game
        var next = kind switch { Kind.Slime => 1, B
        //                                        ^= Kind.Bat Kind
    }
}
//---- the namespaces that a using can name
//-- cave.cs
namespace Cave;

class Bat { public Bat? Next = null; }
//-- hill.cs
namespace Hill;

class Wolf { }
//-- game.cs
using Cave;
using H
//    ^= Cave Hill
class Game
{
    void Run()
    {
        x
        //  ^ Bat Game -Wolf
        var bat = new Bat { Next = null }.
        //                                ^= Next
    }
}
//---- what only the library uses is not there for a game
//-- library.ref.cs
namespace Engine;
static class Paint
{
    public static void Ball() { }
    internal static void Dot() { }
}
internal static class Inner { internal static void Dot() { } }
class Shape { internal int number = 0; public int Size = 0; }
static class More
{
    static void Run(Shape shape)
    {
        shape.
        //    ^= number Size
        x
        //  ^ Inner Paint
    }
}
//-- game.cs
using Engine;
class Game
{
    void Run(Shape shape)
    {
        Paint.
        //    ^= Ball
        shape.
        //    ^= Size
        x
        //  ^ Paint Shape -More -Inner
    }
}
