//---- 10.1, 10.3.1, 10.3.2: a number of another kind
static class Rules { static float Half(int x) => (float)x / 2; static int Whole(double x) => (int)x; static byte Low(long x) => (byte)x; static long Wide(int x) => x; }
//---- 10.1, 10.3.1: a cast that makes no number
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Bats
{
    static IActor Actor(Bat bat) => (IActor)bat; //! number
    static string Text(string name) => (string)name; //! number
}
//---- 10.1: places that ask for a type
class Bat { public float Hp = 3; }
record struct Cell(long X, float Y = 1);
static class Cave
{
    static float Half(Func<int, float> half) => half(1);
    static Bat? Pick(Func<int, Bat?> pick) => pick(1);
    static List<int> All(Func<int, List<int>> all) => all(1);
    static float Lambdas(int sum) => Half(x => x + sum) + Half(x => 'a');
    static Bat? Missing() => Pick(x => null);
    static List<int> Empty() => All(x => []);
    static int Keys(Dictionary<long, int> map, int key, byte small) => map[key] + map[small] + map['a'];
    static int At(List<int> xs, Grid<int> grid, byte at) => xs[at] + xs['a'] + grid[at, 'b'];
    static Cell With(Cell cell, int x) => cell with { X = x, Y = 'a' };
    static Bat Made(int hp) => new Bat { Hp = hp };
    static (int Low, int? High) Null() => (6, null);
    static (List<int> Low, float High) List() => ([], 1);
}
//---- 10.1: a long where an int is asked for
static class Cave
{
    static int InList(List<int> xs, long at) => xs[at]; //! long
    static int InGrid(Grid<int> grid, long at) => grid[at, 1]; //! long
}
//---- 10.1: parts of a tuple that nothing gives a type
static class Cave
{
    static void Take()
    {
        var (a, b) = (1, null); //! a part of the tuple has no type by itself
        var (c, d) = (1, []); //! a part of the tuple has no type by itself
    }
}
//---- 10.2.2: the same type, and other names of the parts of a tuple
static class Dice
{
    static (int Low, int High) Range() => (1, 6);
    static List<int> Same(List<int> dice) => dice;
    static int First() { (int From, int To) range = Range(); return range.From; }
}
//---- 10.2.2: other names of the parts inside of a list
static class Dice
{
    static List<(int Low, int High)> Ranges() => [(1, 6)];
    static int First() { List<(int From, int To)> ranges = Ranges(); return ranges[0].From; } //! List
}
//---- 10.2.2: a list of what may be missing
class Bat { }
static class Bats { static List<Bat?> Make(List<Bat> bats) => bats; } //! List<Bat>
//---- 10.2.3: a number into a wider kind
static class Rules { static double Wide(byte hp) { int a = hp; long b = a; float c = b; double d = c; int letter = 'a'; return d + letter; } }
//---- 10.2.3: a number of a kind that is not there
static class Rules { static int Wide(short hp) => hp; } //! short
//---- 10.2.3: a number that would lose something
static class Rules
{
    static int Whole(float x) => x; //! int
    static float Real(double x) => x; //! float
    static int Narrow(long x) => x; //! int
}
//---- 10.3.3: a number that becomes an enum
enum Kind { Bat, Slime }
static class Kinds { static Kind At(int number) => (Kind)number; } //! a cast
//---- 10.2.4, 10.3.3: an enum that becomes a number
enum Kind { Bat, Slime }
static class Kinds
{
    static int Number(Kind kind) => (int)kind; //! numbers
    static Kind First() => 0; //! Kind
}
//---- 10.2.5, 12.8.3: a string that keeps its holes open
static class Words { static void Show(int hp) { System.FormattableString text = $"{hp}"; } } //! one word
//---- 10.2.6, 10.6.1: a number into a number that may be missing
static class Scores { static int? Same(int score) => score; static long? Wide(int score) => score; static double? Real(float score) => score; }
//---- 10.2.6, 10.6.1: a T? of a T that converts
static class Bags { static long? Wide(int? size) => size; } //! int?
//---- 10.2.7: null
class Bat { }
record struct Cell(int X, int Y);
class Cave { Bat? boss = null; Cell? door = null; string? name = null; List<int>? depths = null; }
//---- 10.2.8: an object into its interface
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Bats { static IActor Actor(Bat bat) => bat; }
//---- 10.2.8: an object into an object that can be everything
class Bat { }
static class Bag { static object Close(Bat bat) => bat; } //! object
//---- 10.2.8: a list of objects into a list of their interface
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Bats { static List<IActor> Actors(List<Bat> bats) => bats; } //! List<Bat>
//---- 10.2.9: a value in an interface
interface IActor { void Step(); }
static class Actors { static IActor Make() => 3; } //! IActor
//---- 10.2.10, 12.3.3, 12.8.17.2.1: dynamic from an object, and with parts
static class Bags
{
    static void Show(dynamic box) //! dynamic
    {
        int size = (int)box;
        Bag bag = new Bag { Box = { Size = 1 } }; //! value
    }
}
class Bag { public dynamic Box = 3; } //! dynamic
//---- 10.2.11: a constant that fits into a byte
static class Rules { const int Most = 200; static byte Full() => Most; static byte Half() { byte hp = Most / 2; hp += 1; return hp; } }
//---- 10.2.11: a constant that does not fit into a byte
static class Rules { static byte Large() => 256; } //! byte
//---- 10.2.11: a constant into another kind of number
static class Rules { static short Full() => 200; } //! short
//---- 10.2.11: a variable into a byte
static class Rules { static byte Low(int hp) => hp; } //! byte
//---- 10.2.12: a T into an object
static class Boxes { static object? Close<T>(T item) => item; } //! object
//---- 10.2.12: a T into an interface
interface IActor { void Step(); }
static class Boxes { static IActor Actor<T>(T item) => item; } //! IActor
//---- 10.3.8: a T into a number
static class Boxes { static int Number<T>(T item) => (int)item; } //! T
//---- 10.3.8: an object into a T
static class Boxes { static T Open<T>(object item) => (T)item; } //! object //! cast
//---- 10.2.13: tuples whose parts change
static class Dice
{
    static (int Low, int High) Range() => (1, 6);
    static (long Low, double? High) Wide() => Range();
    static (byte Low, string? Name) Six() => (6, null);
}
//---- 10.2.13, 12.8.6: names in a tuple that is made
static class Bags { static (int X, int Y) Pair() => (X: 1, Y: 2); } //! names
//---- 10.2.14, 10.4.1, 10.4.2, 10.5.1, 10.5.4: a number that becomes money by itself
record struct Money(long Cents) { public static implicit operator Money(long cents) => new Money(cents); } //! converts
static class Shop { static Money Price() => 3; }
//---- 10.2.15, 10.7.1: a lambda into a function
static class Dice
{
    static float Half(Func<int, float> turn) => turn(3);
    static float Show(int sum) => Half(x => x + sum);
}
//---- 10.2.15, 10.7.1: lambdas with types, with a block and into another type
static class Dice
{
    static int Turn(Func<int, int> turn) => turn(3);
    static void Show()
    {
        _ = Turn((int x) => x); //! type
        _ = Turn(x => { return x; }); //! lambda
    }
}
//---- 10.2.16, 12.8.21: default
static class Bags
{
    static int None() => default; //! value
    static int Zero() => default(int); //! value
}
//---- 10.2.17: throw where a value stands
static class Rules
{
    static int Hp(int? hp) => hp ?? throw new Exception("no hp");
    static int Size(bool isBig) => isBig ? 3 : throw new Exception("small");
    static int Lives(int level) => level switch { 1 => 3, _ => throw new Exception("no level") };
    static string Name() => throw new Exception("no name");
}
//---- 10.2.17: throw in a lambda
static class Rules { static int Sum(List<int> hits) => hits.Sum(hit => throw new Exception("no hit")); } //! throw
//---- 10.2.18, 10.2.20: every side changes into the type that is asked for
union Drop(int, string);
static class Drops
{
    static Drop Read(bool isCoin) => isCoin ? 3 : "key";
    static long Wide(bool isCoin) => isCoin switch { true => 3, false => 4L };
    static float? Weight(bool isCoin) => isCoin ? 1 : null;
    static List<int> Coins(bool isCoin) => isCoin switch { true => [1, 2], false => [] };
}
//---- 10.2.19, 12.8.17.2.1: new without a type
class Bag { public int Size = 3; }
static class Bags { static Bag Make() => new(); } //! type
//---- 10.2.21, 12.22.8, 13.6.2.2: a lambda in a variable
static class Bags { static void Show() { var twice = (int x) => x * 2; } } //! lambda
//---- 10.3.2: a number into a kind that is not there
static class Rules { static uint Mask(int bits) => (uint)bits; } //! uint //! uint
//---- 10.3.2: a constant that does not fit
static class Rules { static byte Full() => (byte)300; } //! byte
//---- 10.3.4, 12.9.8: a cast of a T?
static class Bags { static int Size(int? size) => (int)size; } //! null
//---- 10.3.4, 12.9.8: a cast to a T?
static class Bags { static int? Size(long size) => (int?)size; } //! cast
//---- 10.3.5, 12.9.8: from an interface back to the class
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors { static Bat Find(IActor actor) => (Bat)actor; } //! number
//---- 10.3.6: a cast of a tuple
static class Bags { static (int A, int B) Pair(long a) => ((int, int))(a, a); } //! value
//---- 10.3.6: a tuple that is cast
static class Bags
{
    static (byte A, byte B) Small((int A, int B) pair) => ((byte, byte))pair; //! value
}
//---- 10.3.9, 10.4.3, 10.5.1, 10.5.5: an operator that changes a type and is used
record struct Money(long Cents) { public static explicit operator long(Money money) => money.Cents; } //! converts
static class Costs { static long Cents(Money money) => (long)money; }
//---- 10.5.2, 10.5.3: two operators that change a type
record struct Money(long Cents)
{
    public static implicit operator Money(int coins) => new Money(coins * 100L); //! converts
    public static implicit operator Money(long cents) => new Money(cents); //! converts
}
//---- 10.6.2: an operator that changes what may be missing
record struct Money(long Cents) { public static explicit operator long(Money money) => money.Cents; } //! converts
static class Shop { static long? Cents(Money? money) => (long?)money; } //! cast
//---- 10.7.2: a lambda reads the variables around it
static class Dice { static int Add(List<int> dice, int more) { more++; return dice.Sum(x => x + more); } }
//---- 10.7.2, 12.22.6.1, 12.22.6.2: a lambda that changes a variable around it
static class Bags { static void Show(List<int> bag, int sum) { bag.Select(x => sum += x); } } //! )
//---- 10.2.15, 10.8, 12.2.1: a method handed over by its name
static class Bags
{
    static bool IsLarge(int x) => x > 3;
    static int Count(List<int> bag) => bag.Count(IsLarge); //! IsLarge
}
//---- 10.3.2: a number becomes the kind that it is
static class Cave { static float Same(float x, int y, byte z) => (float)x + (int)y + (byte)z; }
//---- 10.8, 13.6.2.2: a function in a variable without its type
static class Bags { static void Show() { var twice = Twice; } static int Twice(int x) => x * 2; } //! Twice
