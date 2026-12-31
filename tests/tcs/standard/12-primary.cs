//---- 12.8.2: what is written as it is
static class Words
{
    static string Show(bool isOn, string? name)
    {
        var line = $"{12} {1_000L} {0xFF} {1.5} {2f} {true} {"a\tb"} {"""C:\bats"""}";
        int letter = 'a';
        return isOn == false || letter == 97 ? line : name ?? "";
    }
}
//---- 12.8.3: values in a string
record struct Cell(int X, int Y);
static class Words
{
    const string Name = "bat";
    const string Title = $"the {Name}";
    static string Show(int hp, double cost, Cell at) => $"{Title}: {hp} {hp:D3} {hp:X2} {cost:F1} {at} {{ {(hp > 0 ? "alive" : "dead")} {$"[{hp}]"} }}";
}
//---- 12.8.3: a width in a string
static class Words { static string Line(int hp) => $"{hp,5}"; } //! width
//---- 12.8.3: a format that is not there
static class Words
{
    static string Cost(float cost) => $"{cost:0.00}"; //! :
    static string Share(float share) => $"{share:P1}"; //! :
}
//---- 12.8.3: a format of another kind of number
static class Words { static string Whole(int number) => $"{number:F2}"; } //! F
//---- 12.8.3: a format without the number of its digits
static class Words { static string Show(int color) => $"{color:X}"; } //! digits
//---- 12.8.3: a line break in a hole
static class Words
{
    static string Line(int hp) =>
        $"{hp //! line
        }";
}
//---- 12.8.3: ? : in a hole without ( )
static class Words { static string Line(bool isOn) => $"{isOn ? 1 : 2}"; } //! ( )
//---- 12.8.3: text of what has none
class Bat { }
record struct Hit(Bat By);
union Swing(int, string);
static class Texts
{
    static string OfList(List<int> list) => $"{list}"; //! List<int>
    static string OfObject(Bat bat) => $"{bat}"; //! Bat
    static string OfValue(Hit hit) => $"{hit}"; //! Bat
    static string OfUnion(Swing swing) => $"{swing}"; //! Swing
    static string OfMissing(int? number) => $"{number}"; //! null
}
//---- 12.8.3: a string with @ and $
static class Paths { static string Save(string name) => @$"C:\{name}"; } //! @
//---- 12.8.3: a raw string with $
static class Shader { static string Source(string name) => $"""void {name}()"""; } //! $
//---- 12.8.3: a raw string with $ over some lines
static class Shader
{
    static string Source(string name) =>
        //! $
        $"""
        void {name}()
        """;
}
//---- 12.8.3: a string that is written somewhere else at once
static class Words
{
    static void Write(ref System.Runtime.CompilerServices.DefaultInterpolatedStringHandler text) { } //! ref //! one word
    static void Show(int hp) { Write($"{hp}"); }
}
//---- 12.8.4, 12.8.5: a name is a local, a member or a type, and ( ) changes nothing
class Bat
{
    static int most = 9;
    int hp = 3;
    int Left(int hit) { var rest = hp - hit; return ((rest)) * (most + (Twice<int>(hit))); }
    static int Twice<T>(int hit) => hit * 2;
}
//---- 12.8.4, 12.8.10.4: a Func is called with what a method with type arguments gives
static class Dice
{
    static T Same<T>(T one) => one;
    static int Roll(Func<int, int> twice) => twice(Same<int>(3));
}
//---- 12.8.6: a tuple
static class Dice
{
    static (int Low, long High) Range(int low) => (low, low + 5);
    static int Roll() { (int? Best, List<int> All) rolls = (null, [1, 2]); return rolls.Best ?? rolls.All[0]; }
}
//---- 12.8.7.1: a member of a type, of an object, of a value and of an enum
enum Kind { Bat, Slime }
record struct Cell(int X, int Y) { public const int Wide = 32; public static readonly Cell First = new Cell(1, 1); }
class Bat { public static int Count = 0; public Kind Kind = Kind.Bat; public int Hp() => 3; }
static class Bats { static int Show(Bat bat, Cell at, List<int> bag) => Bat.Count + bat.Hp() + at.X + Cell.First.Y * Cell.Wide + bag.Count + int.MaxValue; }
//---- 12.8.7.1: a member behind the name of a namespace
namespace Cave;

static class Bats { static int Count() => 3; static int Show() => Cave.Bats.Count(); } //! Cave
//---- 12.8.7.1: a static method through an object
class Player
{
    public static int Count() => 1;
}
static class Game { static int Players(Player player) => player.Count(); } //! Count
//---- 12.8.7.1: a method of an object through its type
class Player
{
    public int Hp() => 3;
}
static class Game { static int Left() => Player.Hp(); } //! Hp
//---- 12.8.7.1: a namespace as a value
static class Words { static void Show() { _ = TinySystem; } } //! TinySystem
//---- 12.8.7.1: a method with the name of its type
enum Kind { Bat, Slime }
class Bat
{
    Kind Kind() => new Kind2 { }.Of();
    bool IsBat() => Kind() == Kind.Bat; //! Kind is a method here
}
class Kind2 { public Kind Of() => Kind.Slime; }
//---- 12.8.7.2: a field with the name of its type
enum Kind { Bat, Slime }
class Actor { public Kind Kind = Kind.Bat; bool IsBat() => Kind == Kind.Bat; }
//---- 12.8.8, 12.8.11, 12.8.13: ?. and ?[ ]
class Bat { public Bat? Next = null; public List<int> Bites = []; public int Hp() => 3; }
static class Bats
{
    static int? Hp(Bat? bat) => bat?.Hp(); //! ?.
    static int? First(Bat? bat) => bat?.Bites[0]; //! ?.
    static int? Second(List<int>? bites) => bites?[1]; //! :
}
//---- 12.8.8: ?. on the left
class Bat { public int Hp = 3; }
static class Bats { static void Heal(Bat? bat) { bat?.Hp = 4; } } //! ?.
//---- 12.8.11: a method of what may be missing, as a statement
class Bat { public void Step() { } }
static class Bats { static void Go(Bat? bat) { bat?.Step(); } } //! ?.
//---- 12.8.9.2, 12.8.9.3: ! behind null and behind what is there
class Bat { public int Hp = 3; }
static class Bats
{
    static Bat None() => null!; //! !
    static int Hp(Bat bat) => bat!.Hp; //! !
}
//---- 12.8.10.1, 12.8.10.2, 12.8.10.4: a method and a Func are called
class Bat { public int Hp = 3; public int Left(int hit) => Hp - hit; }
static class Bats
{
    static double Ask(Bat bat, Func<int> hit, Func<double, int?, double> luck) => luck(bat.Left(hit()), null);
    static double Show(Bat bat) => Ask(bat, () => 1, (left, most) => left);
}
//---- 12.8.10.1, 12.8.10.4: a function that a method gives
static class Dice
{
    static Func<int> Make() => () => 3; //! only as an argument
    static int Roll() => Make()(); //! by its name
}
//---- 12.8.10.1, 12.8.10.4: Invoke
static class Dice { static int Roll(Func<int> roll) => roll.Invoke(); } //! Invoke
//---- 12.8.10.2: a method of a value in a field that changes on the way
record struct Cell(int X) { public int Way(int to) => to - X; }
class Bat
{
    Cell at = new Cell(1);
    int Go() { at = new Cell(5); return 9; }
    int Way() => at.Way(Go()); //! at
}
//---- 12.8.10.3: a method that is written elsewhere
interface IActor { int Hp(); }
class Bat : IActor { public int Hp() => 3; }
static class Actors
{
    public static bool IsDead(this IActor actor) => actor.Hp() <= 0;
    public static T Last<T>(this List<T> all) => all[all.Count - 1];
}
static class Game { static bool Show(Bat bat, List<Bat> bats) => bat.IsDead() || bats.Last().IsDead() || Actors.IsDead(bat); }
//---- 12.8.10.3: a method for long is not found for an int
static class Numbers { public static long Twice(this long number) => number * 2; }
static class Game { static long Show(int coins) => coins.Twice(); } //! Twice
//---- 12.8.10.3: a member goes first, even when its parameters do not fit
class Bat { public void Hurt(string by) { } }
static class Bats
{
    static void Hurt(this Bat bat, int hit) { }
    static void Show(Bat bat) { bat.Hurt(3); } //! string
}
//---- 12.5.1, 12.8.10.3: what nobody outside of the library can see does not stand in the way
static class Bags
{
    static int? Find(this Dictionary<string, int> costs, string name) => costs.GetOrNull(name);
    static int Size(this HashSet<int> bag) => bag.Count;
    static int Get(this Grid<int> cave, int at) => cave[at, 0];
    static int Show(Dictionary<string, int> costs, HashSet<int> bag, Grid<int> cave) => (costs.Find("gold") ?? 0) + bag.Size() + cave.Get(3);
}
//---- 12.5.1, 12.8.10.3: Count without ( ) is no method
static class Bags
{
    static int Count(this Dictionary<string, int> costs, int most) => costs.Pairs().Count(cost => cost.Value < most) + costs.Count;
    static int Show(Dictionary<string, int> costs) => costs.Count(3) + costs.Count;
}
//---- 12.8.2, 10.2.11: a character as a number
static class Marks
{
    const int At = '@';
    const byte Star = (byte)'*';
    static int Sum(int n) { n += 'a'; return n + 'a' * 2 - 'b'; }
    static bool Is(int n) => n == 'a' || n < '0' && 'a' != 'b';
    static int Get(List<int> all, int n) => all[' '] + Sum('b') + Math.Max(n, 'c') + (n >> '\0');
    static int Name(int n) => n switch { 'a' => 1, _ => -'a' + ~'a' };
    static int First(int? n) => n ?? 'a';
    static List<int> All() => ['a', 'b'];
}
//---- 12.8.2: a character where nothing asks for a number
static class Marks
{
    static T Same<T>(T one) => one;
    static void Run(bool isBat)
    {
        var a = 'a'; //! a character has no type by itself
        _ = 'a'; //! a character has no type by itself
        _ = $"{'a'}"; //! a character has no type by itself
        _ = Same('a'); //! a character has no type by itself
        var (b, c) = ('a', 'b'); //! a part of the tuple has no type by itself
        int d = isBat ? 'a' : 'b'; //! a character has no type by itself
        int e = isBat switch { true => 'a', false => 'b' }; //! a character has no type by itself
    }
}
//---- 12.8.3: what stands in a hole
static class Texts
{
    static string Show(Dictionary<string, int> map, string text) => $"{map["gold"]} {$"{text}!"} {/* the same */ text}";
}
//---- 12.8.3: a comment to the end of the line in a hole
static class Words
{
    static string Line(int hp) =>
        $"{hp // what is left //! line
        }";
}
//---- 12.8.3: a { by its number in a string with holes
static class Texts
{
    static string Of(int n) => $"{{{n}}}";
    static string Of2() => "\u007B";
    static string Of3() => $"\u007B"; //! a brace is written {{
}
//---- 12.8.6, 12.7: a tuple in a variable, which is taken apart or given back
static class Dice
{
    static (int Low, int High) Range(int low) { var both = (low, low + 5); return both; }
    static int Middle(int low) { var both = (low, low + 4); var (from, to) = both; return (from + to) / 2; }
}
//---- 12.8.6: a part of a tuple that has no name
static class Dice { static int Low(int low) { var both = (low, low + 5); return both.Item1; } } //! have no names
//---- 12.8.9.1, 12.8.10.4: a function with a name for its value
static class Steps { static int Run(Func<int, int> step) => step(1, 2); } //! takes 1
//---- 12.8.10.2, 15.6.10: an extension of the library by the name of its class
static class Hits
{
    static int Read(List<int> hits, List<string> names) =>
        Lists.Where(hits, hit => hit > 1).Count + (FindValue.FirstOrNull(hits, hit => true) ?? 0) + Texts.ByteCount(FindThing.FirstOrNull(names, name => true) ?? "");
}
//---- 12.8.10.4: what a function that was handed over takes
static class Dice
{
    static int Roll(Func<int, int> roll, byte by)
    {
        _ = roll(3);
        return roll(by) + roll('a');
    }
}
//---- 12.8.10.4: other ways to call a function that was handed over
static class Dice
{
    static int Brackets(Func<int, int> roll) => (roll)(3); //! a cast makes only one kind of number out of
    static int Choose(Func<int> one, Func<int> other, bool isOne) => (isOne ? one : other)(); //! what is called is a method
}
//---- 12.8.10.4: a name for what a function takes, a result that nobody uses, and two functions that are compared
static class Dice
{
    static int Named(Func<int, int> roll) => roll(arg: 1); //! the arguments of a Func have no names
    static void Unused(Func<int, int> roll) { roll(3); } //! the result is not used
    static bool Same(Func<int> one, Func<int> other) => one == other; //! a Func can not be compared
}
//---- 12.8.12.1, 12.8.12.4: an item of a List, a Dictionary and a Grid
static class Bags
{
    static void Show(List<int> bag, Dictionary<string, int> costs, Grid<int> cave)
    {
        bag[0] = costs["gold"] + cave[1, 2];
        costs["gold"] += 1;
        cave[1, 2]++;
    }
}
//---- 12.8.12.2: an item of an array
static class Bags { static int First(int[] bag) => bag[0]; } //! arrays
//---- 12.8.12.1, 12.8.12.4: [ ] for a type of its own
class Bag { public int this[int at] => 3; } //! indexers
//---- 12.8.12.1, 12.8.12.4: what is written only for the List of the library
class List<T> { public int Hp = 3; }
static class Cave
{
    static List<int> Make() => [1]; //! [ ] makes no List<int>
    static int First(List<int> all) => all[0]; //! a List<int> has no [ ]
    static int Count(List<int> all) => all.Count; //! List<int> has no Count
}
//---- 12.8.14: the object and the value itself
class Bat { int hp = 3; Bat Hurt(int hp) { this.hp -= hp; return this; } }
record struct Cell(int X) { public Cell Same() => this; public int Twice() => this.X * 2; }
//---- 12.8.14: this in a static method
class Player
{
    int hp = 3;
    static int Hp() => this.hp; //! this
}
//---- 12.8.14: a value that changes itself
record struct Cell(int X) { public void Go() { this = new Cell(3); } } //! only a variable
//---- 12.8.15: what the base class does
class Bat { string Name() => base.ToString(); } //! base
//---- 12.8.16: ++ and -- behind a number
class Bat { public int Hp = 3; }
static class Bats { static void Show(Bat bat, List<float> costs) { bat.Hp++; costs[0]--; for (var i = 0; i < 3; i++) { } } }
//---- 12.8.16: ++ as a value
static class Bags { static void Show(int a, int b) { a = b++; } } //! statement
//---- 12.8.16: ++ behind an enum and behind a T?
enum Floor { First, Second }
static class Floors
{
    static void Up(Floor floor, int? hp)
    {
        floor++; //! only a number
        hp++; //! null
    }
}
//---- 12.8.17.1, 12.8.17.2.1, 12.8.17.3: an object and a value are made
class Bat { public required string Name; public int Hp = 3; }
class Box<T> { public List<T> Things = []; }
record struct Cell(int X, int Y = 2);
record struct Title();
static class Game { static void Show() { _ = new Bat { Name = "bat", Hp = 2, }; _ = new Box<int> { }; _ = new Cell(1); _ = new Cell(Y: 1, X: 3); _ = new Title(); } }
//---- 12.8.17.1, 12.8.17.2.1: new with ( ) for a class
class Bag { public int Size = 3; }
static class Bags { static Bag Make() => new Bag(); } //! Bag
//---- 12.8.17.2.1: new with { } behind ( )
class Bag { public int Size = 3; }
static class Bags { static Bag Make() => new Bag() { Size = 4 }; } //! constructors
//---- 12.8.17.2.1: new for a record struct with { }
record struct Cell(int X, int Y);
static class Cells { static Cell Make() => new Cell { X = 3 }; } //! Cell
//---- 12.8.17.2.1: a record struct without its parts
record struct Cell(int X = 1, int Y = 1);
static class Cells { static Cell Make() => new Cell(); } //! Cell
//---- 12.8.17.2.1: a required field that new leaves out
class Bag { public required int Size; }
static class Bags { static Bag Make() => new Bag { }; } //! Size
//---- 12.8.17.2.1, 12.8.17.3: a field that new sets twice
class Bag { public int Size = 3; }
static class Bags { static Bag Make() => new Bag { Size = 1, Size = 2 }; } //! Size
//---- 12.8.17.2.1, 12.8.17.3: the last place of a list that is made
static class Bags { static void Show() { _ = new Shelf { [^1] = 3, Sizes = { 1, 2 } }; } } //! Name = value //! expected a value
class Shelf
{
    public List<int> Sizes = [];
    public int Length() => 3;
}
//---- 12.8.17.2.1: the last place of a type that counts
static class Bags { static void Show() { _ = new Row { [^1] = 3 }; } } //! [
class Row
{
    public int Length => 3; //! propert
    public int this[int at] { get => 3; set { } } //! indexers
}
//---- 12.8.17.2.1: a value without parts
record struct None();
static class Cave { static None Make() => new None(); }
//---- 12.8.17.3.1: a list with { }
static class Bags { static List<int> Make() => new List<int> { 1, 2 }; } //! {
//---- 12.8.17.3.1: a dictionary with { }
static class Bags
{
    static Dictionary<int, int> Pairs() => new Dictionary<int, int> { { 1, 2 } }; //! {
    static Dictionary<int, int> Places() => new Dictionary<int, int> { [1] = 2 }; //! [
}
//---- 12.8.17.3.1: the containers of the library with new
static class Cave
{
    static void Make()
    {
        var one = new HashSet<int> { }; //! [ ]
        var two = new Queue<int> { }; //! [ ]
        var three = new Grid<int> { }; //! Make
    }
}
//---- 12.8.17.4: an object without a type
static class Bags { static void Show() { var bag = new { Size = 3, Bags = 2 }; } } //! type
//---- 12.8.17.4: a name for what is made without a type
static class Bags { static void Show() { var bag = new { Size = 3 }; _ = bag with { Size = 4 }; } } //! type
//---- 12.8.17.5: arrays made in an expression
static class Bags
{
    static int Sum(List<int> bag) => 1;
    static void Show()
    {
        _ = new[] { 1, 2 }; //! arrays
        _ = new int[] { 1, 2 }; //! arrays
        _ = new int[3]; //! arrays
        int[] kept = { 1, 2 }; //! arrays //! value
    }
}
//---- 12.8.17.5, 12.8.22: arrays of arrays and stackalloc
static class Bags
{
    static void Show()
    {
        _ = new int[2][]; //! arrays
        _ = stackalloc int[2]; //! stackalloc
        _ = stackalloc[] { 1, 2 }; //! stackalloc
    }
}
//---- 12.8.17.6: a Func that is made with new
static class Bags { static bool Show(List<int> bag) => bag.Any(new Func<int, bool>(item => item > 3)); } //! Func
//---- 12.8.17.6: a function that is made with new
static class Bags { static void Show() { _ = new System.Action(Show); } } //! one word
//---- 12.8.18, 12.8.19, 12.8.23: typeof, sizeof and nameof
static class Bags
{
    static void Show(int size)
    {
        _ = typeof(int); //! typeof
        _ = typeof(List<>); //! typeof
        _ = sizeof(int); //! sizeof
        _ = nameof(size); //! nameof
    }
}
//---- 12.8.23: the length of a string by its name
class Words
{
    string word = "";
    static string Show() => nameof(word.Length); //! nameof
    static string Kind() => nameof(List<>); //! nameof
}
//---- 12.8.20: checked as an expression
static class Bags
{
    static int Twice(int x) => checked(x * 2); //! checked
    static int Thrice(int x) => unchecked(x * 3); //! unchecked
}
//---- 12.8.24: a function without a name in the old way
static class Bags
{
    static int Count(List<int> bag) => bag.Count(delegate (int x) { return x > 1; }); //! delegate
}
