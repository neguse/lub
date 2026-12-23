//---- 15.4: a const of every kind
enum Kind { Bat, Slime }
static class Rules
{
    public const int Lives = 3;
    const long Most = Lives * 2;
    const float Speed = 1.5f;
    const bool IsHard = Lives > 2;
    const string Title = "cave";
    const Kind First = Kind.Bat;
}
//---- 15.4: const for what can not be
record struct Cell(int X, int Y);
static class Rules { const Cell Start = new Cell(1, 1); } //! static readonly
//---- 15.4: a constant that is worked out while running
static class Rules
{
    static int Twice(int x) => x * 2;
    const int Lives = Twice(3); //! known before
}
//---- 15.4: two constants that read each other
static class Rules
{
    const int Lives = Hearts + 1; //! Lives
    const int Hearts = Lives - 1;
}
//---- 15.4: two constants in one line
static class Rules { const int Lives = 3, Hearts = 5; } //! one field
//---- 15.4, 15.5.2: a const and a static in a type with a type parameter
class Pool<T>
{
    const int Most = 9; //! no static fields and no consts
    static int count = 0; //! no static fields and no consts
}
//---- 15.4, 15.5.6.1: a const further down, and a part of a value that is made
record struct Cell(int X, int Y);
static class Cave
{
    const int Wide = High + 1;
    const int High = 2;
    static readonly Cell At = new Cell(1, 2) with { X = Wide };
    static int left = new Cell(1, 2).X;
    static bool isOpen = !(Wide > 3) && High == 2;
}
//---- 15.5.1: a field with a value, and one that new sets
class Bat
{
    public int Hp = 3;
    public required string Name;
}
//---- 15.5.1: several fields in one line
class Player { int hp = 3, mana = 2; } //! ;
//---- 15.5.1: required with a value
class Player { public required int Hp = 3; } //! required
//---- 15.5.1: required that others can not see
class Player { required int hp; } //! public
//---- 15.5.2: a field for each object, and one for all
class Bat
{
    static int count = 0;
    int number = 0;
    void Name() { count++; number = count; }
}
//---- 15.5.3.1: static readonly
record struct Cell(int X, int Y);
static class Rules { static readonly Cell Start = new Cell(1, 1); }
//---- 15.5.3.1: readonly for an object
class Player { readonly int hp = 3; } //! readonly
//---- 15.5.3.1: static readonly for what can be const
static class Rules { static readonly int Lives = 3; } //! const
//---- 15.5.3.1: a static that is changed after it is set
record struct Cell(int X, int Y);
static class Rules
{
    static readonly Cell Start = new Cell(1, 1);
    static void Move() { Start = new Cell(2, 2); } //! Start
}
//---- 15.5.3.2: constants of a type that can not be const
record struct Tint(int Red, int Green, int Blue)
{
    public static readonly Tint Black = new Tint(0, 0, 0);
    public static readonly Tint White = new Tint(255, 255, 255);
}
//---- 15.5.4: volatile
class Player { volatile int hp = 3; } //! volatile
//---- 15.5.5: a field without a value
class Player { int hp; } //! initial value
//---- 15.5.5: a field whose value is default
class Player { int hp = default; } //! there is no default
//---- 15.5.6.1: initial values that are data
class Bat { public int Hp = 3; }
class Cave
{
    List<int> sizes = [1, 2];
    Bat boss = new Bat { Hp = 9 };
    int? door = null;
    float speed = 1 / 3f;
}
//---- 15.5.6.1: an initial value that calls a method
class Player
{
    static int Roll() => 4;
    int hp = Roll(); //! Roll
}
//---- 15.5.6.1: an initial value that reads what can change
class Player
{
    static int most = 3;
    int hp = most; //! most
}
//---- 15.5.6.1: an initial value that reads the list of a static readonly
class Player
{
    static readonly List<int> Hits = [1, 2];
    static int most = Hits.Count; //! Hits
    static List<int> same = Hits; //! Hits
}
//---- 15.5.6.1: an initial value that asks for a case
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
static class Rules
{
    static readonly Swing First = new Hit(3);
    const int Lives = 3;
    static int power = First is Hit hit ? hit.Power : Lives; //! is
}
//---- 15.5.6.2: a static that reads one further up
record struct Cell(int X, int Y);
static class Rules
{
    static readonly Cell Start = new Cell(1, 1);
    static readonly Cell Next = Start with { X = 2 };
}
//---- 15.5.6.2: a static that reads one further down
record struct Cell(int X, int Y);
static class Rules
{
    static readonly Cell Next = Start with { X = 2 }; //! put it above
    static readonly Cell Start = new Cell(1, 1);
}
//---- 15.5.6.3: a new list for every object
class Bat { public List<int> Hits = []; }
static class Bats { static List<Bat> Two() => [new Bat { }, new Bat { }]; }
//---- 15.5.6.1: an initial value that throws
static class Rules
{
    const bool IsHard = true;
    static int lives = IsHard ? 3 : throw new Exception("too easy"); //! throw
}
//---- 15.5.6.1: what an initial value can not calculate
union Scene(int, string);
static class Cave
{
    const int Way = 3;
    static readonly int? Best = 3;
    static int lines = Way switch { 3 => 1, _ => 2 }; //! an initial value has no switch
    static int best = Best ?? 2; //! an initial value has no ??
    static string name = $"{Way}"; //! an initial value puts no string together
    static int first = Lists.Repeat(1, 3)[0]; //! an initial value does not look into an object
    static int count = Lists.Repeat(1, 3).Count; //! an initial value does not look into an object
}
//---- 15.5.6.2: a static readonly that reads itself
record struct Vec(int X);
static class Sizes { static readonly Vec Small = new Vec(Small.X); } //! Small needs its own value
