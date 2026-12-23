//---- 12.22.1, 12.22.2, 12.22.3, 12.22.4, 12.22.7: a lambda is an argument
static class Bags
{
    static int Fold(List<int> bag, int start, Func<int, int, int> step) { foreach (var item in bag) start = step(start, item); return start; }
    static int Ask(Func<int> number) => number() + number();
    static int Show(List<int> bag) => Fold(bag.Where(item => item > 1), 0, (sum, item) => sum + item) + Ask(() => bag.Count);
}
//---- 12.22.1, 12.22.2, 12.22.3: lambdas with more than their expression
static class Bags
{
    static int Count(List<int> bag)
    {
        _ = bag.Count(x => { return x > 1; }); //! lambda
        _ = bag.Count((int x) => x > 1); //! type
        _ = bag.Count(static x => x > 1); //! value
        _ = bag.Count(bool (int x) => x > 1); //! expected
        _ = bag.Count([Quick] (x) => x > 1); //! method
        _ = bag.Count(async x => x > 1); //! async
        _ = bag.Count((ref x) => x > 1); //! ref
        _ = bag.Count((int x = 1) => x > 1); //! type //! assignment
        _ = bag.Count((params int[] x) => true); //! params
        return 1;
    }
}
//---- 12.22.2: a lambda that ignores all it gets
static class Bags
{
    static int Both(Func<int, int, int> add) => add(1, 2);
    static int Three() => Both((_, _) => 3); //! _
}
//---- 12.22.2: a lambda that ignores the one thing it gets
static class Bags { static int Count(List<int> bag) => bag.Count(_ => true); } //! _
//---- 12.22.3: a lambda of a value that looks at a part of it
record struct Range(int Low, int High) { public bool HasAny(List<int> bag) => bag.Any(item => item >= Low); } //! the value itself
//---- 12.22.4: two methods that a lambda chooses from
static class Bags
{
    static int Sum(Func<int> size) => size();
    static int Sum(Func<string> name) => 1; //! Sum
}
//---- 12.22.5, 12.6.5: a lambda for what is looked up while running
static class Bags { static int Count(dynamic bag) => bag.Count(item => true); } //! dynamic
//---- 12.22.6.1, 12.22.6.2: a lambda reads what is around it
class Bat
{
    int hp = 3;
    int Weaker(List<int> others, int hit) { var left = hp; left -= hit; return others.Count(other => other < left && hit < hp); }
}
//---- 12.22.6.3: lambdas that keep a variable of their turn of the loop
static class Steps
{
    static void Show()
    {
        List<Func<int>> steps = []; //! Func
        for (var i = 0; i < 3; i++) { var step = i; steps.Add(() => step); }
    }
}
//---- 12.23.1, 12.23.3.1, 12.23.3.4, 12.23.3.6: a query
static class Bags { static void Show(List<int> bag) { var all = from item in bag select item; } } //! ;
//---- 12.23.2: the words of a query are names
record struct Range(int Low, int High);
static class Ranges { static int Show(int from, int select, Range orderby) { var into = from + select; from = orderby.Low; return into * from; } }
//---- 12.23.2: from right in front of with
record struct Range(int Low, int High);
static class Ranges { static Range Up(Range from) => from with { High = 9 }; } //! from
//---- 12.23.2, 12.10: a name in ( ) right in front of with
record struct Range(int Low, int High);
static class Ranges { static Range Up(Range from) => (from) with { High = 9 }; } //! with
//---- 12.23.1, 12.23.3.2, 12.23.3.3, 12.23.3.5, 12.23.3.7: a query with more parts
static class Bags
{
    static void Show(List<int> bag)
    {
        _ = from x in bag select x; //! ;
        _ = from x in bag let y = x + 1 where y > 2 orderby x ascending, y descending select x; //! ;
        _ = from x in bag join y in bag on x equals y into both select x; //! ;
        _ = from int x in bag group x by x into all select all; //! ;
    }
}
//---- 12.23.3.8: a query over two lists
static class Bags { static void Show(List<int> rows, List<int> places) { var all = from row in rows from place in places where row < place select row * place; } } //! ;
//---- 12.23.4: a query over a type of its own
class Bag { public int Select(Func<int, int> size) => size(3); }
static class Bags { static void Show(Bag bag) { var all = from item in bag select item * 2; } } //! ;
//---- 12.24.1, 12.24.2: what a value is put into
class Bat { public int Hp = 3; public static int Count = 0; }
static class Bats
{
    static void Show(Bat bat, List<int> bag, Dictionary<string, int> costs, Grid<int> cave, int hit)
    {
        var left = 3;
        left = hit;
        hit = 1;
        bat.Hp = left;
        Bat.Count = 1;
        bag[0] = 2;
        costs["gold"] = 3;
        cave[1, 2] = 4;
    }
}
//---- 12.24.1: an assignment in an expression
static class Bags { static int Show(int x) => (x = 3) + 1; } //! assignment
//---- 12.24.1: an assignment as a value
static class Bags { static void Show(int a, int b) { a = b = 3; } } //! assignment
//---- 12.20, 12.24.3.1: parts of a tuple that go to places that are there
static class Cells
{
    static void Move(int x)
    {
        (x, var y) = (1, 2); //! value
        (var a, var b) = (1, 2); //! value
    }
}
//---- 12.22.6.1: a lambda reads what a variable is when it runs
static class Dice
{
    static int Count(List<int> rolls)
    {
        var least = 1;
        least += 1;
        var sum = rolls.Count(roll => roll > least);
        for (var i = 0; i < 3; i++) sum += rolls.Count(roll => roll > i);
        return sum;
    }
}
//---- 12.24.3.1: two variables change places
static class Dice { static void Swap(int low, int high) { (low, high) = (high, low); } } //! new variables
//---- 12.24.3.1: names for the parts of what is on the right
static class Dice { static int Roll() { var (low, high) = (1, 6L); return low; } }
//---- 12.24.5: an operator and = in one
record struct Speed(float X) { public static Speed operator +(Speed a, Speed b) => new Speed(a.X + b.X); }
static class Rules
{
    static void Show(int hp, byte red, float rate, bool isOn, Speed speed)
    {
        hp += 1; hp -= red; hp *= 2; hp /= 2; hp %= 5; hp &= 7; hp |= 8; hp ^= 1; hp <<= 2; hp >>= 1; hp >>>= 1;
        red += 1; rate *= hp; isOn &= true; speed += speed;
    }
}
//---- 12.24.5: ??=
static class Bags { static void Show(int? a) { a ??= 3; } } //! ??=
//---- 12.24.5: a constant of the wrong width
static class Bags
{
    static void Show(byte small, int whole)
    {
        small += 300; //! byte
        whole += 1.5f; //! float
        whole <<= 3L; //! <<
    }
}
//---- 12.24.5: an operator of the value itself, and & | ^ for bool
record struct Volume(float V)
{
    public static Volume operator *(Volume one, float by) => new Volume(one.V * by);
}
static class Dice
{
    static bool Turn(Volume volume, byte small, bool isLoud)
    {
        volume *= 0.5f;
        volume *= 2;
        small += 200;
        small <<= 1;
        isLoud |= volume.V > 3;
        isLoud &= small > 1;
        isLoud ^= true;
        return isLoud;
    }
}
//---- 12.24.5: an operator and = for what may be missing, and for a string
static class Dice
{
    static void Add(int? hp, string name)
    {
        hp += 1; //! this may be null
        name += "s"; //! strings are put together with $"..."
    }
}
//---- 12.24.5: how far a number is shifted has a type of its own
static class Bits
{
    static long Show(byte small, long far, int by)
    {
        small <<= by; far <<= small; far >>= 'a'; small >>>= 1;
        return far + small;
    }
}
//---- 12.24.5: a variable that is wider than what it goes into
static class Bits
{
    static void Show(byte small, int whole, long far)
    {
        small += whole; //! byte
        whole += far; //! int
        far <<= far; //! <<
    }
}
//---- 12.24.6, 15.8.1: an event that somebody listens to
class Player
{
    public event System.Action Died; //! events
    void Die() { Died.Invoke(); }
}
static class Game
{
    static void Start(Player player)
    {
        player.Died += Stop;
        player.Died -= Stop;
    }

    static void Stop() { }
}
//---- 12.26: what is worked out before the program runs
enum Kind { Bat, Slime }
static class Rules
{
    const int Most = 1 << 4 | 3;
    const bool IsBig = Most > 10 && !(Most == 12);
    const float Half = (float)Most / 2;
    const string Name = $"{"slime"}s";
    const Kind First = IsBig ? Kind.Bat : Kind.Slime;
    static int Hp(int hp = Most * 2) => hp;
}
//---- 12.26: constants that can not be worked out
static class Rules
{
    const int Most = 2147483647 + 1; //! does not fit
    const int None = 1 / 0; //! zero
    const byte Large = (byte)300; //! byte
}
//---- 12.26: a name and a type that are worked out
static class Rules
{
    const string Name = nameof(Rules); //! nameof
    const int Size = sizeof(int); //! sizeof
    const int Hp = default; //! value
}
//---- 12.26: strings and the ends of the numbers as constants
static class Names
{
    const string Bat = "bat";
    const string Bats = $"{Bat}{(Bat)}{$"{Bat}s"}{(true ? Bat : "slime")}";
    const int Far = int.MaxValue;
    const long Further = int.MaxValue + 1L;
    const float Nothing = float.NaN;
    static float best = float.NegativeInfinity;
    static int Take(int most = int.MaxValue, float least = float.MinValue) => most;
}
//---- 12.26: a number in a constant string, and more than the highest number
static class Names
{
    const string One = $"{1}"; //! an initial value puts no string together
    const int Far = int.MaxValue + 1; //! the result does not fit into its kind of number
}
//---- 12.27: a condition is a bool
static class Rules { static int Show(bool isOn, int hp) { if (isOn) hp++; while (hp > 3 && !isOn) hp--; return isOn ? hp : 0; } }
//---- 12.27: an if with a number
static class Bags { static void Show(int x) { if (x) x--; } } //! bool
//---- 12.27: a bool? as a condition
static class Rules { static void Show(bool? isOn, int hp) { if (isOn) hp++; } } //! null
