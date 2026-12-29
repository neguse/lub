//---- 12.2.1, 12.2.2: a value, a variable, a type and a method in one expression
class Bat { public int Hp = 3; public static int Count() => 2; public int Left(int hit) => Hp - hit; }
static class Bats { static int Total(Bat bat, int hit) => Bat.Count() * bat.Left(hit) + bat.Hp; }
//---- 12.2.1: a method is no value
static class Dice { static int Roll() => 3; static void Show() { var roll = Roll; } } //! Roll
//---- 12.2.1: a type is no value
class Bat { }
static class Bats { static void Show() { var kind = Bat; } } //! Bat
//---- 12.3.2, 12.3.4: which + it is, is known before the program runs
static class Costs { static double Sum(int coins, long gems, double rate) => coins + gems * rate; }
//---- 12.3.3: a member that is looked up while running
static class Bags { static int Size(dynamic bag) => bag.Size; } //! dynamic
//---- 12.4.1, 12.4.2: the operands go from left to right, and * goes in front of +
static class Dice
{
    static int Roll(List<int> rolls) { rolls.Add(1); return rolls.Count; }
    static bool Show(List<int> rolls) => Roll(rolls) - Roll(rolls) * 2 + 1 << 1 < 5 == true && !(rolls.Count > 9 || rolls.Count == 0);
}
//---- 12.4.2, 12.18, 12.21: ?? and ? : go from right to left
static class Bats
{
    static int Hp(int? first, int? second) => first ?? second ?? 3;
    static string Name(bool isBat, bool isSlime) => isBat ? "bat" : isSlime ? "slime" : "ghost";
}
//---- 12.4.3, 12.4.4, 12.4.5, 12.4.6: the operators that a value can have
record struct Speed(float X)
{
    public static Speed operator +(Speed a, Speed b) => new Speed(a.X + b.X);
    public static Speed operator -(Speed a) => new Speed(-a.X);
    public static Speed operator *(Speed a, float times) => new Speed(a.X * times);
    public static float operator /(Speed a, Speed b) => a.X / b.X;
    public static float operator %(Speed a, Speed b) => a.X % b.X;
}
static class Speeds { static float Show(Speed a, Speed b) => (-a + b * 2) / a + a % b; }
//---- 12.4.3: a value has no operators but + - * / %
record struct Mask(int Bits)
{
    public static Mask operator &(Mask a, Mask b) => new Mask(a.Bits & b.Bits); //! + - * / and %
    public static Mask operator |(Mask a, Mask b) => new Mask(a.Bits | b.Bits); //! + - * / and %
    public static bool operator ==(Mask a, Mask b) => a.Bits == b.Bits; //! + - * / and %
    public static bool operator !=(Mask a, Mask b) => a.Bits != b.Bits; //! + - * / and %
}
//---- 12.4.3, 12.4.4: - is the only operator in front that a value can have
record struct Mask(int Bits)
{
    public static Mask operator ~(Mask a) => new Mask(~a.Bits); //! + - * / and %
    public static Mask operator --(Mask a) => new Mask(a.Bits - 1); //! + - * / and %
}
//---- 12.4.3, 12.4.4: what comes out of an operator, and - in front beside - between two
record struct Spot(int X)
{
    public static List<int> operator +(Spot a, Spot b) => [a.X, b.X];
    public static bool operator -(Spot a) => a.X > 0;
    public static Spot? operator -(Spot a, Spot b) => a == b ? null : a;
}
static class Spots { static int Of(Spot a, Spot b) => -a ? (a + b).Count : a - b is { } c ? c.X : 0; }
//---- 12.4.5, 15.10.1: two operators that fit
record struct Speed(float X)
{
    public static Speed operator *(Speed a, int b) => a;
    public static Speed operator *(Speed a, float b) => a;
    public static Speed Twice(Speed a) => a * 'c'; //! *
}
//---- 12.4.5: null does not say which operator it is for
record struct Hp(int Left) { public static Hp operator -(Hp a, int? hit) => a; }
static class Bats { static Hp Rest(Hp hp) => hp - null; } //! null
//---- 12.4.6: an operator that stands in the type on the right
record struct Speed(float X) { public static Speed operator *(float times, Speed a) => new Speed(a.X * times); }
static class Speeds { static Speed Half(Speed speed) => 0.5f * speed; }
//---- 12.4.6, 12.4.8: an operator of a value does not work for its ?
record struct Speed(float X) { public static Speed operator +(Speed a, Speed b) => new Speed(a.X + b.X); }
static class Speeds { static Speed? Sum(Speed? a, Speed b) => a + b; } //! +
//---- 12.4.7.1, 12.4.7.3: two numbers become one kind
static class Costs
{
    static float Float(long gems, float rate) => gems * rate;
    static double Double(float rate, double bonus) => rate - bonus;
    static long Long(int coins, long gems) => coins + gems;
    static int Int(byte red, byte green) => red + green;
}
//---- 12.4.7.1, 12.4.7.3, 12.13.2, 12.13.3, 12.13.5, 12.13.6: there is no decimal
static class Costs
{
    static void Show()
    {
        var half = 9.5m / 2; //! decimal
        var twice = 9.5m * 2; //! decimal
        var more = 9.5m + 2; //! decimal
        var less = 9.5m - 2; //! decimal
    }
}
//---- 12.4.7.1, 12.15.10: null beside every T?
union Scene(int, string);
static class Cave
{
    static bool Has(List<int>? xs, Scene? scene, float? best) => xs == null || scene != null || null == best;
    static bool Cuts(string text) => text.Cut("=") == null;
}
//---- 12.4.7.2: a byte becomes an int
static class Colors { static int Turn(byte red) => -red + ~red; }
//---- 12.4.7.2, 12.4.7.3: what comes out of bytes is no byte
static class Colors
{
    static byte Turn(byte red) => ~red; //! byte
    static byte Mix(byte red, byte green) => red + green; //! byte
}
//---- 12.4.8, 12.15.10: == and != take a T?
static class Bats { static bool IsHurt(int? hp, long? most) => hp != null && hp != most && !(hp == 3); }
//---- 12.4.8: + does not take a T?
static class Bags { static int? Next(int? size) => size + 1; } //! null
//---- 12.4.8: neither < nor - takes a T?
static class Bats
{
    static bool IsWeak(int? hp) => hp < 3; //! null
    static int? Turn(int? hp) => -hp; //! null
    static bool? Not(bool? isHurt) => !isHurt; //! null
}
//---- 12.5.1: a name stands for one member
class Bat { public int Hp = 3; public int Left(int hit) => Hp - hit; public T Same<T>(T thing) => thing; }
static class Bats { static int Show(Bat bat) => bat.Hp + bat.Left(1) + bat.Same(2) + bat.Same<int>(3); }
//---- 12.5.1: two methods of one name that differ in their type parameters
class Bag { void Put(int item) { } void Put<T>(T item) { } } //! Put
//---- 12.5.1, 12.5.2: no type has the members of object
static class Words { static string Line(int hp) => hp.ToString(); } //! ToString
//---- 12.5.2: an enum has not the members of System.Enum
enum Kind { Bat, Slime }
static class Kinds { static bool IsBat(Kind kind) => kind.HasFlag(Kind.Bat); } //! HasFlag
//---- 12.9.2: + in front
static class Bags { static int Size(int size) => +size; } //! +
//---- 12.9.3, 12.9.4, 12.9.5: - ! and ~ in front
static class Rules
{
    static double Turn(int a, long b, float c, double d) => -a - -b + -c * -d + -2147483648 + ~a + ~b;
    static bool Not(bool isOn) => !isOn && !!(isOn == true);
}
//---- 12.9.3, 12.13.4: neither - nor % for a decimal
static class Costs
{
    static void Show()
    {
        var debt = -9.5m; //! decimal
        var rest = 9.5m % 2; //! decimal
    }
}
//---- 12.9.5: ~ for an enum
enum Doors { North, East }
static class Rooms { static Doors Closed(Doors open) => ~open; } //! ~
//---- 12.9.6, 12.11: a range and an index from the end
static class Bags
{
    static List<int> Middle(List<int> bag) => bag[1..3]; //! ranges
    static int Last(List<int> bag) => bag[^1]; //! ^
}
//---- 12.9.7: ++ and -- in front
static class Bags { static void Show(int a) { ++a; --a; } } //! ++ //! --
//---- 12.9.8: a number becomes a number of another kind
static class Costs { static int Whole(double cost, long gems, float rate) => (int)cost + (byte)gems + (int)(float)rate + (byte)'a'; }
//---- 12.9.8: a union is not cast to its case
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
static class Swings { static Hit Take(Swing swing) => (Hit)swing; } //! x is Hit h
//---- 12.9.9.1, 12.9.9.2, 12.9.9.3, 12.9.9.4: await
static class Bags { static int Show(Bag bag) => await bag; } //! await
class Bag { }
//---- 12.10: a value with other parts
record struct Cell(int X, int Y);
static class Cells { static Cell Up(Cell cell) => cell with { X = 1, Y = cell.Y + 1 } with { X = 2 }; }
//---- 12.10: with for an object
class Bat { public int Hp = 3; }
static class Bats { static Bat Hurt(Bat bat) => bat with { Hp = 2 }; } //! Bat
//---- 12.10: with that changes nothing
record struct Cell(int X, int Y);
static class Cells { static Cell Same(Cell cell) => cell with { }; } //! at least one part
//---- 12.12: a switch that gives a value
enum Kind { Bat, Slime }
static class Kinds
{
    static int Hp(Kind kind) => kind switch { Kind.Bat => 3, Kind.Slime => 5 };
    static string Name(int number) => number switch { 1 or 2 => "few", 3 => throw new Exception("three"), _ => "many", };
}
//---- 12.12: when in a line of a switch
static class Kinds { static int Hp(int kind, bool isHard) => kind switch { 1 when isHard => 5, _ => 3 }; } //! when
//---- 12.12: a switch over a float
static class Kinds { static int Hp(float kind) => kind switch { 1.5f => 1, _ => 2 }; } //! float
//---- 12.12: a switch over a type parameter
static class Rules { static int Size<T>(T thing) => thing switch { int => 1, _ => 2 }; } //! T
//---- 12.12: a line that is missing
enum Kind { Bat, Slime }
static class Kinds { static int Hp(Kind kind) => kind switch { Kind.Bat => 5 }; } //! Slime
//---- 12.13.1, 12.13.2, 12.13.3, 12.13.4, 12.13.5, 12.13.6: + - * / % for numbers
static class Costs { static double Sum(int a, long b, float c, double d) => (a + b) * c / d % 3 - a / 2 - b % 7; }
//---- 12.13.1, 12.8.20: whether + may overflow is not chosen
static class Costs { static int More(int coins) => checked(coins + 1); } //! checked
//---- 12.13.3, 12.26: a constant is divided by 0
static class Costs { const int None = 3 / 0; } //! zero
//---- 12.13.5: an enum that is counted
enum Kind { Bat, Slime }
static class Kinds { static Kind Next(Kind kind) => kind + 1; } //! +
//---- 12.13.6: from one enum to another
enum Floor { First, Second }
static class Floors { static int Way(Floor from, Floor to) => to - from; } //! -
//---- 12.14: << >> and >>>
static class Masks { static long Shift(int bits, long wide, byte by) => (bits << 3) + (bits >> by) + (wide >>> bits); }
//---- 12.14: shifting by a long
static class Rules { static int Shift(int x, long by) => x << by; } //! <<
//---- 12.14, 12.15.2, 12.16.2: there is no uint and no ulong
static class Masks
{
    static void Show()
    {
        var top = 1u << 31; //! without a sign
        var low = 7ul & 3; //! without a sign
        var isLess = 1u < 2; //! without a sign
    }
}
//---- 12.15.1, 12.15.2, 12.15.3, 12.15.5, 12.15.6, 12.15.8: what is compared
enum Kind { Bat, Slime }
static class Rules
{
    static bool Ints(int a, long b, byte c) => a < b && b >= c && a != c;
    static bool Reals(float a, double b) => a <= b && b > 0 && a == 1.5f;
    static bool Others(bool isOn, Kind kind, string name) => isOn == true && kind == Kind.Bat && kind < Kind.Slime && name != "bat";
}
//---- 12.15.1, 12.15.7: == for what has none
static class Rules
{
    static bool Same(List<int> a, List<int> b) => a == b; //! List<int>
    static bool Equal<T>(T a, T b) => a == b; //! T can be
}
//---- 12.15.4: a decimal is compared
static class Costs { static bool IsCheap() => 9.5m < 10; } //! decimal
//---- 12.15.7: whether it is the same object
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors { static bool IsSame(Bat a, Bat b, IActor actor, Bat? last) => a == b || a == actor || actor != b || last == a || last == null; }
//---- 12.15.7: == between a class and an interface that it does not have
interface IActor { void Step(); }
class Door { }
static class Actors { static bool IsDoor(IActor actor, Door door) => actor == door; } //! ==
//---- 12.15.9: two functions are compared
static class Rules { static bool IsSame(Func<int> a, Func<int> b) => a == b; } //! Func
//---- 12.4.8, 12.15.7: two T? whose T has no ==
union Scene(int, string);
record struct Path(List<int> Steps);
static class Cave
{
    static bool Lists(List<int>? one, List<int>? other) => one == other; //! a List<int> can not be compared
    static bool Scenes(Scene? one, Scene? other) => one == other; //! the union Scene can not be compared
    static bool Paths(Path? one, Path? other) => one == other; //! a List<int> can not be compared
    static bool Pairs(string text) => text.Cut("=") == text.Cut(","); //! a tuple can not be compared
    static bool Nothing() => null == null; //! null has no type by itself
}
//---- 12.4.8, 12.15.2: a T? beside another kind of number
static class Numbers
{
    static bool Of(int? a, long b) => a == b;
    static bool Of2(int? a, double? b) => a != b;
    static bool Of3(long? a) => a == 3;
}
//---- 12.10: what stands in ( ) in front of with
record struct Cell(int X);
record struct Room(Cell Door);
class Cave
{
    Cell cell = new Cell(1);
    Room Make() => new Room((this.cell) with { X = 2 });
    Cell Same(List<Room> rooms, Cell own) => rooms.Count == 0 ? ((own)) with { X = 3 } : rooms.Count == 1 ? (rooms[0].Door) with { X = 4 } : (Make().Door) with { X = 5 };
}
//---- 12.10: a name in ( ) in front of with
record struct Cell(int X);
static class Cells { static Cell Next(Cell cell) => (cell) with { X = cell.X + 1 }; } //! C# reads a name in ( ) in front of with as a cast
//---- 12.13.3, 12.26: a number that is not known is divided by 0
static class Numbers { static int Of(int n) { n /= 0; return n / 0 + n % 0; } }
//---- 12.14, 12.26: a constant that is shifted out of its bits
static class Bits { const int High = 1 << 31; const int Low = 1 << 40; const long Far = 1L << 70; const int All = -1 >>> 1; }
//---- 12.15.7: whether it is the same Random
static class Dice { static bool Is(Random a, Random? b) => a == b && b != null; }
//---- 12.15.10: null beside null
static class Nothing { static bool Is() => null == null; } //! null has no type by itself
//---- 12.15.11, 12.8.6: tuples that are compared, and names that come from a variable
static class Bags
{
    static bool Same(int x, int y) => (x, y) == (1, 2); //! tuple
    static int First(int x, int y) => (x, y).x; //! names
}
//---- 12.15.12.1, 12.15.12.2: is asks for a case of a union, or for { }
record struct Hit(int Power);
record struct Miss();
record struct Late();
union Swing(Hit, Miss, Late);
static class Swings
{
    static bool IsHit(Swing swing) => swing is Hit || swing is Miss or Late;
    static int Power(Swing swing, int? bonus) => swing is not Hit hit ? 0 : bonus is { } more ? hit.Power + more : hit.Power;
}
//---- 12.15.12.1: is with the type below a T?
static class Bats { static bool HasHp(int? hp) => hp is int; } //! only a union
//---- 12.15.12.2: is with a value, a comparison and a part
record struct Cell(int X, int Y);
static class Rules
{
    static bool IsThree(int hp) => hp is 3; //! ==
    static bool IsWeak(int hp) => hp is < 3; //! <
    static bool IsEdge(Cell cell) => cell is { X: 0 }; //! name
}
//---- 12.15.13: as
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors { static Bat? Find(IActor actor) => actor as Bat; } //! as
//---- 12.16.1, 12.16.2, 12.16.4: & | and ^
static class Masks
{
    static long Bits(int bits, long wide, byte small) => bits & wide | small ^ bits;
    static bool Both(bool isOn, bool isHard) => isOn & isHard | isOn ^ isHard;
}
//---- 12.16.1, 12.16.3: & for an enum
enum Doors { North, East }
static class Rooms { static Doors Shared(Doors here, Doors there) => here & there; } //! &
//---- 12.16.5: & and | for a bool?
static class Rules { static bool? Both(bool? isOn, bool? isHard) => isOn & isHard; } //! null
//---- 12.17.1, 12.17.2: && and || look at the right side only when they need it
static class Bags { static bool IsFirst(List<int> bag, int item) => bag.Count > 0 && bag[0] == item || item == 0; }
//---- 12.17.3, 12.27: && for a type of its own
record struct Flag(bool IsOn)
{
    public static Flag operator &(Flag a, Flag b) => new Flag(a.IsOn & b.IsOn); //! + - * / and %
    public static bool operator true(Flag a) => a.IsOn; //! + - * / and %
    public static bool operator false(Flag a) => !a.IsOn; //! + - * / and %
}
static class Flags { static Flag Both(Flag a, Flag b) => a && b; }
//---- 12.18: what is there, or something else
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors
{
    static IActor Next(Bat? bat, IActor other) => bat ?? other;
    static byte Red(byte? red) => red ?? 255;
    static int Hp(int? hp) => hp ?? throw new Exception("no hp");
}
//---- 12.18: ?? behind what is never missing
static class Bags { static int Size(int size) => size ?? 3; } //! ??
//---- 12.18: ?? behind a string that is never missing, and ?? null
static class Bats
{
    static string Name(string name) => name ?? "bat"; //! ??
    static int? Hp(int? hp) => hp ?? null; //! ??
}
//---- 12.18: ?? for a type parameter
static class Bags { static T Either<T>(T a, T b) => a ?? b; } //! ??
//---- 12.18: ?? finds the type of what may be missing
class Bat { public Bat? Next = null; }
static class Bats
{
    static Bat? Find(Bat bat) => bat.Next;
    static List<T> One<T>(T item) => [item];
    static void Say(Bat bat, Bat? other)
    {
        _ = One(other ?? Find(bat));
        _ = One(Find(bat) ?? other); //! write One<Bat?>( )
    }
}
//---- 12.18, 12.19: throw behind ?? leaves the type inside of the ?
static class Bytes
{
    static List<T> One<T>(T one) => [one];
    static List<byte> Of(byte? a) => One(a ?? throw new Exception("nothing"));
}
//---- 12.19: the places where an expression throws
static class Rules
{
    static int Half(int? size) => (size ?? throw new Exception("no size")) / 2;
    static int Root(int size) => size < 0 ? throw new Exception("below 0") : size;
    static int Kind(int size) => size switch { 0 => 1, _ => throw new Exception("not 0") };
    static int Never() => throw new Exception("never");
}
//---- 12.19: a lambda that throws
static class Bags { static bool Show(List<int> bag) => bag.Any(item => throw new Exception("no")); } //! throw
//---- 12.19, 13.10.6: another exception
static class Bags { static int Size(int? size) => size ?? throw new ArgumentException("no size"); } //! Exception
//---- 12.19, 12.21: every way throws
static class Ways
{
    static int Of(bool isBat) => isBat ? throw new Exception("a") : throw new Exception("b"); //! both sides stop
    static int Of2(bool isBat) => isBat switch { true => throw new Exception("a"), false => throw new Exception("b") }; //! no arm gives a value
}
//---- 12.20, 12.24.2: names for the parts of a tuple, and _ for what nobody needs
static class Dice
{
    static (int Low, int High) Range() => (1, 6);
    static int Roll() { var (low, _) = Range(); _ = Range(); return low; }
}
//---- 12.20: a variable that a call fills
static class Bags { static int Show(string word) => int.TryParse(word, out var x) ? x : 0; } //! out
//---- 12.21, 12.6.3.17: ? : finds the type of its two sides
static class Rules
{
    static double Rate(bool isHard, int low, double high) { var rate = isHard ? high : low; return rate; }
    static int? Hp(bool isDead) => isDead ? null : 3;
    static List<int> Bag(bool isEmpty) => isEmpty ? [] : [1, 2];
}
//---- 12.21, 12.6.3.17: two sides without a common type
static class Rules
{
    static void Show(bool isOn)
    {
        var size = isOn ? 1 : null; //! different types
        var name = isOn ? 1 : "one"; //! different types
    }
}
//---- 12.21: null beside an object, without a type
class Bat { }
static class Bats { static void Show(bool isDead, Bat bat) { var target = isDead ? null : bat; } } //! different types
//---- 12.21: a condition that is no bool
static class Numbers { static int Of(int n, bool? isBat) => n ? 1 : isBat ? 2 : 3; } //! not a bool //! may be null
//---- 12.21, 12.12: a byte out of ? : and out of a switch
static class Bytes
{
    static byte Of(bool isBat) => isBat switch { true => 1, false => 2 };
    static byte Of2(bool isBat) => (byte)(isBat ? 1 : 2);
    static byte Of3(bool isBat) => isBat ? 1 : 2; //! write (byte)( ) around it
}
//---- 12.21: null beside a T? has its type
class Bat { }
static class Bats
{
    static List<T> One<T>(T item) => [item];
    static int? Of(int? hp, bool isIt) { var left = isIt ? null : hp; return left; }
    static List<Bat?> Of2(Bat? bat, bool isIt) => One(isIt ? bat : null);
    static List<Bat> Of3(Bat bat, bool isIt) => One(isIt ? bat : null); //! the two sides are of different types
}
