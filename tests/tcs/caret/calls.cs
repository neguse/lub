//---- the call that the place stands in, and which argument it is
class Bat { public void Hit(float power, int times = 1) { } }
class Game
{
    /// Rolls a ball.
    /// The way is in meters.
    static int Ball(string name, float way = -1.5f, List<Bat>? hits = null) => 1;
    void Rest() { }
    void Run(Bat bat, Func<string, int, bool> say)
    {
        Ball(n
        //   ^( Ball([string name], float way = -1.5f, List<Bat>? hits = null): Rolls a ball.\nThe way is in meters.
        Ball("a", 1 + n
        //            ^( Ball(string name, [float way = -1.5f], List<Bat>? hits = null): Rolls a ball.\nThe way is in meters.
        Ball("a", hits: n
        //              ^( Ball(string name, float way = -1.5f, [List<Bat>? hits = null]): Rolls a ball.\nThe way is in meters.
        Ball("a", 1, null, n
        //                 ^( Ball(string name, float way = -1.5f, List<Bat>? hits = null): Rolls a ball.\nThe way is in meters.
        bat.Hit(n
        //      ^( Hit([float power], int times = 1)
        Rest(n
        //   ^( Rest()
        say("a", n
        //       ^( say(string, [int])
        n
        //  ^(
        Ball(n("a"), b
        //   ^( Ball([string name], float way = -1.5f, List<Bat>? hits = null): Rolls a ball.\nThe way is in meters.
        if (n
        //  ^(
        bat.Hit(1, 2); n
        //             ^(
    }
}
//---- of several calls it is the innermost one that is open
class Bat { public static Bat Make(int life) => new Bat { }; public void Hit(float power) { } public bool Is(int life) => true; }
class Game
{
    static float Way(int from, int to) => 1;
    void Run(Bat bat, List<Bat> bats)
    {
        bat.Hit(Way(1, n
        //             ^( Way(int from, [int to])
        bat.Hit(Way(1, 2) + n
        //                  ^( Hit([float power])
        bat.Hit((1 + n
        //           ^( Hit([float power])
        Bat.Make(1).Hit(n
        //              ^( Hit([float power])
        var some = bats.Where(one => one.Is(n
        //                                  ^( Is([int life])
        var most = bats.Where(o
        //                    ^( Where([Func<Bat, bool> test])
    }
}
//---- the types are those of what it is called on, and of what is written already
class Bat { public int Life = 1; }
class Game
{
    static T Pick<T>(bool first, T one, T other) => first ? one : other;
    void Run(List<Bat> bats, Dictionary<string, Bat> byName)
    {
        bats.Add(n
        //       ^( Add([Bat item])
        byName.Remove(n
        //            ^( Remove([string key])
        var bat = Pick(true, n
        //                   ^( Pick(bool first, [T one], T other)
        var one = Pick(true, new Bat { }, n
        //                                ^( Pick(bool first, Bat one, [Bat other])
        var most = Math.Max(n
        //                  ^( Max([int a], int b) +3
        var more = Math.Max(1.5f, n
        //                        ^( Max(float a, [float b]) +3
        var isNone = float.IsNaN(n
        //                       ^( IsNaN([float x])
    }
}
//---- a new value takes its parts in the same way
/// A place on the map.
record struct Cell(int X, int Y = 2);
class Bat { public required Cell At; }
class Game
{
    void Run()
    {
        var cell = new Cell(n
        //                  ^( new Cell([int X], int Y = 2): A place on the map.
        var other = new Cell(1, Y: n
        //                         ^( new Cell(int X, [int Y = 2]): A place on the map.
        var bat = new Bat { At = n
        //                       ^(
    }
}
//---- where a type has only names, those that fit are worth seeing before one is typed
enum Key { Space, Enter }
record struct Cell(int X, int Y) { public static readonly Cell Zero = new Cell(0, 0); }
class Bat { public string Name = ""; }
class Map { public static readonly Cell Middle = new Cell(4, 4); public static readonly int Size = 8; }
interface IShow { }
union Mark(Cell, Bat);
union Text(Bat, int);
class Game
{
    Cell last = new Cell(1, 1);
    static bool Is(Key key) => true;
    static void Go(Cell to, float speed = 1) { }
    static void Take(Bat? bat, string name) { }
    static void Put(Mark mark, Text text) { }
    static void Show(IShow of, bool isOn) { }
    static void Each(List<Bat> bats, Func<Bat, bool> test) { }
    void Run(Bat bat, int count, List<Bat> bats)
    {
        Is(n
        // ^* Key.Space Key.Enter
        Go(n
        // ^* new_Cell last Cell.Zero Map.Middle
        Go(last, n
        //       ^*
        Take(n
        //   ^* new_Bat bat
        Take(bat, n
        //        ^*
        Put(n
        //  ^* new_Bat bat new_Cell last
        Put(bat, n
        //       ^*
        Show(n
        //   ^*
        Each(n
        //   ^* bats
        Each(bats, n
        //         ^*
        n
        //  ^*
        Go(last + n
        //        ^*
    }
}
//---- what always stands behind a name is known with it
record struct Cell(int X, int Y);
class Bat { public required Cell At; public int Life = 1; public void Hit(int power) { } public int Rest() => 1; }
class Game
{
    static bool Is(Bat bat, Cell cell) => true;
    void Run(Bat bat, List<Bat> bats)
    {
        bat.H
        //  ^+ Life Hit( Rest()
        bats.A
        //   ^+ Add( Clear() Count
        Is(b
        // ^+ bat new_Bat_{_ bats Is( bat:_
        Is(bat, b
        //      ^+ new_Cell(
        var other = new B
        //              ^+ Bat_{_ Cell(
        var one = new Bat { L
        //                  ^+ Life_=_ At_=_
        var cell = new Cell(1, 2) with { X
        //                               ^+ X_=_ Y_=_
        B
        //^+ Bat Run(
    }
}
