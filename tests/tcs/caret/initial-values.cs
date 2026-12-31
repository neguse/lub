//---- a field starts with what is known before there is an object
class Bat { public int Hp = 1; }
record struct Cell(int X, int Y) { public const int Size = 16; }
class Game
{
    const int Most = 3;
    static readonly Cell First = new Cell(1, 2);
    static int count = 0;
    int turn = 1;
    int hp = M
    //       ^ Most First Cell -count -turn -hp -Run -Bat
    static readonly Cell second = F
    //                            ^ Most First -second -third
    static readonly Cell third = new Cell(3, 4);
    const int More = M
    //               ^ Most -First -count
    int x = First.
    //            ^= X Y
    void Run() { }
}
//---- so do a part and a parameter that can be left out
record struct Cell(int X, int Y = L
//                                ^ Limits
static class Limits { public const int Most = 3; public static int Now = 1; }
class Game
{
    void Run(int hp = Limits.
    //                       ^= Most
}
