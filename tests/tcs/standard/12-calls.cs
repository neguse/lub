//---- 12.6.1, 12.6.2.1, 12.6.6.1: methods, operators and new take values
record struct Cell(int X, int Y = 2) { public static Cell operator -(Cell a) => new Cell(-a.X, -a.Y); }
class Bat { public Cell At = new Cell(1); public void Go(Cell to) { At = to; } }
static class Bats { static void Turn(Bat bat) { bat.Go(-bat.At); } }
//---- 12.6.1, 12.8.17.1: a constructor
class Bat { public Bat(int hp) { } } //! constructors
//---- 12.6.1: a property is no function of its own
class Bat { public bool IsDead => false; } //! propert
//---- 12.6.2.2: arguments by their place and by their name
static class Bats
{
    static int Hurt(int hp, int hit = 1, int times = 1) => hp - hit * times;
    static int Show() => Hurt(9) + Hurt(9, times: 3) + Hurt(times: 2, hp: 5);
}
//---- 12.6.2.2: an argument with a name in front of one without
static class Bags { static int Sum(int a, int b) => a + b; static int Three() => Sum(a: 1, 2); } //! name
//---- 12.6.2.2: an argument that is given twice
static class Bags { static int Sum(int a, int b = 1) => a + b; static int Three() => Sum(1, a: 2); } //! a
//---- 12.6.2.3: arguments are worked out in the order in which they are written
static class Dice
{
    static int Roll(List<int> rolls) { rolls.Add(1); return rolls.Count; }
    static int Less(int from, int less) => from - less;
    static int Show(List<int> rolls) => Less(less: Roll(rolls), from: Roll(rolls));
}
//---- 12.6.3.1, 12.6.3.2, 12.6.3.13: the arguments say which type T is
static class Dice
{
    static T Pick<T>(bool isFirst, T first, T second) => isFirst ? first : second;
    static double Show(int low, long high, double rate) => Pick(true, low, high) + Pick(false, low, rate) + Pick<double>(true, low, high);
}
//---- 12.6.3.13: a type parameter that nothing tells
static class Rules
{
    static T Same<T>(int x, T y) => y;
    static List<T> None<T>() => [];
    static void Show() { var none = None(); } //! T
}
//---- 12.6.3.3, 12.6.3.4, 12.6.3.5, 12.6.3.6, 12.6.3.8, 12.6.3.14: a lambda is read when the types of its parameters are known
static class Steps
{
    static C Both<A, B, C>(Func<B, C> second, Func<A, B> first, A start) => second(first(start));
    static string Show() => Both(wide => $"{wide}", hp => hp + 1L, 3);
}
//---- 12.6.3.7: a list, a tuple and a ? : say it too
static class Bags
{
    static List<T> Same<T>(List<T> bag) => bag;
    static T Get<T>(T thing) => thing;
    static long Show(int small, long wide) { var (a, b) = Get((small, wide)); return Same([small, wide])[1] + a + b + Get(small > 0 ? small : wide); }
}
//---- 12.6.3.7, 12.6.3.9: a lambda that writes the type of its parameter
static class Steps
{
    static B Go<A, B>(Func<A, B> step, A start) => step(start);
    static int Show() => Go((int hp) => hp + 1, 3); //! type
}
//---- 12.6.3.10: a T inside of another type is that type
static class Bags
{
    static void Put<T>(List<T> bag, T item) { bag.Add(item); }
    static void Show(List<long> bag, int item) { Put(bag, item); }
}
//---- 12.6.3.13: a type parameter that gets two types
static class Rules
{
    static void Both<T>(List<T> a, List<T> b) { }
    static void Show(List<int> a, List<long> b) { Both(a, b); } //! T
}
//---- 12.6.3.11: a class says the T of the interface that it has
interface IBox<T> { T Open(); }
class Chest : IBox<string> { public string Open() => "gold"; }
static class Boxes
{
    static T Take<T>(IBox<T> box) => box.Open();
    static string Show(Chest chest) => Take(chest);
}
//---- 12.6.3.11: what a Func gives is not taken as something wider
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors
{
    static T Next<T>(Func<T> make, T last) => make();
    static IActor Show(Func<Bat> make, IActor last) => Next(make, last); //! T
}
//---- 12.6.3.12: what a Func takes is not taken as something narrower
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors
{
    static int Both<T>(Func<T, int> first, Func<T, int> second) => 1;
    static int Show(Func<IActor, int> first, Func<Bat, int> second) => Both(first, second); //! T
}
//---- 12.6.3.13: whether a Bat? in a variable is there, nobody asks the code in front of it
class Bat { }
static class Bats
{
    static T Same<T>(T thing) => thing;
    static Bat? Show(Bat? bat) => Same(bat); //! Bat?
}
//---- 12.6.3.14, 12.22.3: a lambda with statements
static class Bags { static List<int> Next(List<int> bag) => bag.Select(item => { return item + 1; }); } //! lambda
//---- 12.6.3.15: a lambda that writes the type of what it gives
static class Bags { static List<long> Wide(List<int> bag) => bag.Select(long (item) => item); } //! value
//---- 12.6.3.4, 12.6.3.5, 12.6.3.8, 12.6.3.16: the name of a method says nothing about T
static class Bags
{
    static int Twice(int item) => item * 2;
    static List<int> All(List<int> bag) => bag.Select(Twice); //! Twice
}
//---- 12.6.3.13, 12.6.3.5: what a lambda gives does not change the T of its parameters
static class Hits
{
    static R Fold<T, R>(List<T> all, R start, Func<R, T, R> next) => start;
    static long Sum(List<int> all) => Fold(all, 0, (sum, hit) => sum + 1L); //! a long does not become an int
}
//---- 12.6.3.13: a T? that a parameter of a lambda or a ? : brings
class Bat { public Bat? Next = null; }
static class Bats
{
    static List<T> One<T>(T item) => [item];
    static int Each(Bat? bat, Func<Bat?, int> each) => each(bat);
    static int Of(Bat? bat) => Each(bat, one => One(one).Count); //! write One<Bat?>( )
    static int Of2(Bat? bat, bool isIt) => One(isIt ? bat : null).Count + One<Bat?>(bat).Count;
    static int Of3(Bat? bat, Bat? other, bool isIt) => One(isIt ? bat : other).Count; //! write One<Bat?>( )
}
//---- 12.6.3.17, 12.8.17.5: the type of what is in an array
static class Bags { static void Show() { var sizes = new[] { 1, 2L }; } } //! arrays
//---- 12.6.4.1, 12.6.4.3, 12.6.4.7: the methods of the library for every kind of number
static class Dice
{
    static int Most(int a, byte b) => Math.Max(a, b);
    static double Highest(int a, float b, double c) => Math.Max(a, b) + Math.Max(a, c);
}
//---- 12.6.4.1: an extension is chosen by its first parameter
record struct Hit(int Power);
record struct Heal(int Hp);
static class Hits { public static int Size(this Hit hit) => hit.Power; }
static class Heals { public static int Size(this Heal heal) => heal.Hp; }
static class Game { static int Show(Hit hit, Heal heal) => hit.Size() + heal.Size(); }
//---- 12.6.4.1, 12.6.4.3, 12.6.4.5: two methods for two kinds of numbers
static class Dice
{
    static int Roll(int sides) => 3;
    static long Roll(long sides) => 3; //! Roll
}
//---- 12.6.4.2: arguments that change into the type of the parameter
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
union Prize(Bat, string);
static class Game
{
    static void Give(Prize prize, IActor? to, double weight, int? count) { }
    static void Show(Bat bat) { Give("gold", bat, 1, 3); }
}
//---- 12.6.4.2: as many arguments as one likes
static class Dice { static int Most(params List<int> rolls) => rolls[0]; } //! params
//---- 12.6.4.4: two methods that differ in ref
static class Dice
{
    static void Roll(int sum) { }
    static void Roll(ref int sum) { sum = 3; } //! ref
}
//---- 12.6.4.6: two methods that differ in what a lambda gives
static class Bags
{
    static int Sum(Func<int, int> size) => size(1);
    static long Sum(Func<int, long> size) => size(1); //! Sum
}
//---- 12.6.4.7: two methods for a class and its interface
interface IActor { void Step(); }
class Bat : IActor { public void Step() { } }
static class Actors
{
    static void Show(IActor actor) { }
    static void Show(Bat bat) { } //! Show
}
//---- 12.6.4.8: two methods that are the same for one T
class Bag<T>
{
    void Put(T item) { }
    void Put(int item) { } //! Put
}
//---- 12.7, 12.24.3.2: a tuple is taken apart
static class Dice
{
    static (int Low, int High) Range() => (1, 6);
    static int Width() { var (low, high) = Range(); return high - low; }
}
//---- 12.7, 16.4.4.4: a value is taken apart
record struct Cell(int X, int Y);
static class Cells { static int Sum(Cell cell) { var (x, y) = cell; return x + y; } } //! tuple
//---- 12.7, 12.24.3.2: a tuple in a tuple is taken apart at once
static class Dice { static int Roll() { var (low, (a, b)) = (1, (2, 3)); return low + a + b; } } //! name
//---- 12.7: a tuple type in a tuple type
static class Dice { static (int Low, (int A, int B) High) Roll() => (1, (2, 3)); } //! tuple
