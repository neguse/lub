//---- what is called says what it takes and what it gives
class Bat
{
    /// How fast it flies.
    /// In cells for each second.
    public float Speed = 1;
    /// Flies on.
    public bool Fly(float dt, int times = 3, List<Bat>? others = null) => true;
    /// How many there are.
    public const int Most = 3;
}
class Game
{
    void Run(Bat bat, int hp)
    {
        bat.
        //  ^ Speed: field float, line 6: How fast it flies.\nIn cells for each second.
        bat.
        //  ^ Fly: method (float dt, int times = 3, List<Bat>? others = null) bool, line 8: Flies on.
        Bat.
        //  ^ Most: const int, line 10: How many there are.
        x
        //  ^ hp: local int, line 14
        x
        //  ^ Run: method (Bat bat, int hp) void, line 14
    }
}
//---- a type says what it is
/// Flies.
class Bat { }
record struct Cell(int X, int Y);
union Any(Bat, Cell);
/// What it is.
enum Kind { Bat, /** */ Slime }
interface IActor { }
static class Paint { public static void Ball() { } }
class Box<T> { }
class Game
{
    void Run()
    {
        x
        //  ^ Bat: class, line 3: Flies.
        x
        //  ^ Cell: record struct, line 4
        x
        //  ^ Any: union, line 5
        x
        //  ^ Kind: enum, line 7: What it is.
        x
        //  ^ IActor: interface, line 8
        x
        //  ^ Paint: static class, line 9
        x
        //  ^ Box: class <T>, line 10
        x
        //  ^ float: built in
    }
}
//---- the names that a type of the engine has
//-- key.ref.cs
namespace Engine;
/// The keys.
enum Key
{
    /// The long one.
    Space,
    Enter,
}
//-- game.cs
using Engine;
class Game
{
    void Run()
    {
        var key = Key.
        //            ^ Space: enum name Key, key.ref.cs line 6: The long one.
    }
}
