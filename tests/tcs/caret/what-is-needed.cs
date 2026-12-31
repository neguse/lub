//---- where an enum is needed its names stand in front
enum Key { Space, Enter }
static class Input { public static bool IsDown(Key key, int player = 0) => true; public static void Set(int player, Key key) { } }
class Game
{
    Key last = Key.Space;
    Key Run(Key other)
    {
        if (Input.IsDown(S
        //               ^= Key.Space Key.Enter other last ...
        Input.Set(1, S
        //           ^= Key.Space Key.Enter other last ...
        last = S
        //     ^= Key.Space Key.Enter other last ...
        Key next = S
        //         ^= Key.Space Key.Enter other last ...
        if (last == S
        //          ^= Key.Space Key.Enter other last ...
        return S
        //     ^= Key.Space Key.Enter other last ...
        last = Input.IsDown(other) ? S
        //                           ^= Key.Space Key.Enter other last ...
        last = Input.IsDown(other) ? Key.Space : S
        //                                       ^= Key.Space Key.Enter other last ...
        last = other switch { Key.Space => Key.Enter, _ => S
        //                                                 ^= Key.Space Key.Enter other last ...
    }
}
//---- the names that the arguments can have
record struct Cell(int X, int Y = 2);
class Game
{
    static void Ball(float radius, int times = 1) { }
    void Run()
    {
        Ball(r
        //   ^ radius: argument float, line 5
        Ball(1, r
        //      ^ times: -radius:
        var cell = new Cell(1, Y
        //                     ^ Y: argument int, line 2
    }
}
