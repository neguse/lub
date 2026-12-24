//---- 9.1, 9.2.2, 9.2.3.2, 9.2.5, 9.2.9.1, 9.4.2: every variable starts with a value
class Player
{
    static int count = 0;
    int hp = 3;
    int Hurt(int amount, List<int> hits)
    {
        var sum = amount;
        foreach (var hit in hits) sum += hit;
        amount = 0;
        count++;
        return hp - sum - amount;
    }
}
//---- 9.2.2, 9.2.3.2, 9.3: fields that start with 0
class Player
{
    static int count; //! initial value
    int hp; //! initial value
}
//---- 9.2.3.3: the parts of a value
record struct Cell(int X, int Y);
class Player { Cell at = new Cell(1, 1); void Step() { at = at with { X = at.X + 1 }; } }
//---- 9.2.3.3, 12.24.2, 16.4.4.3: a part of a value
record struct Cell(int X, int Y);
static class Cells { static void Move(Cell cell) { cell.X = 3; } } //! X
//---- 9.2.6, 9.4.2, 9.5, 12.6.2.1: a parameter that is the variable of the caller
static class Dice { static void Roll(ref int sum) { sum += 3; } } //! ref
//---- 9.2.7: a parameter that the method fills
static class Dice { static bool Roll(out int sum) { sum = 3; return true; } } //! out
//---- 9.2.8: a parameter that is only read
record struct Cell(int X, int Y);
static class Cells { static int Sum(in Cell cell) => cell.X + cell.Y; } //! in
//---- 9.2.9.1, 9.4.4.5, 13.6.2.1, 13.6.2.3: a local without a value
static class Dice
{
    static int Roll()
    {
        int sum; //! value
        sum = 3;
        return sum;
    }
}
//---- 9.2.9.2: _ for what is not needed
static class Dice
{
    static int Roll() => 4;
    static (int Low, int High) Range() => (1, 6);
    static int High() { _ = Roll(); var (_, high) = Range(); return high switch { 6 => 1, _ => 2 }; }
}
//---- 9.2.9.2: _ where a name stands
static class Dice
{
    static int Roll() => 4;
    static void Throw() { var _ = Roll(); } //! _
    static void Look(List<int> dice) { foreach (var _ in dice) { } } //! _
    static int Count(List<int> dice) => dice.Sum(_ => 1); //! _
}
//---- 9.3: default
static class Dice { static int None() => default(int); } //! default
//---- 9.4.1, 9.4.3: a variable of a pattern
static class Bats { static int Hp(int? hp) { if (hp is { } left) return left; return 0; } }
//---- 9.4.1, 9.4.3: a local that gets its value later
static class Bats
{
    static int Hp(bool isBig)
    {
        int hp; //! value
        if (isBig) hp = 9; else hp = 3;
        return hp;
    }
}
//---- 9.4.3: a name on a path where the pattern did not match
record struct Hit(int Power);
record struct Miss();
union Swing(Hit, Miss);
static class Swings
{
    static int Power(Swing swing)
    {
        if (swing is Hit hit) return hit.Power;
        return hit.Power; //! hit
    }
}
//---- 9.4.4.2, 9.4.4.3, 9.4.4.6: behind an if whose other way leaves
static class Bats
{
    static int Hp(int? hp)
    {
        if (hp is not { } left) return 0;
        { left--; }
        return left;
    }
}
//---- 9.4.4.2: behind a statement that leaves
static class Bats
{
    static int Hp(int? hp)
    {
        if (hp is { } left) return left;
        return 0;
        return left; //! left
    }
}
//---- 9.4.4.3: a block with checked
static class Bats
{
    static int Hp(int? hp)
    {
        if (hp is not { } left) return 0;
        checked { left++; } //! checked
        return left;
    }
}
//---- 9.4.4.4, 9.4.4.32: behind a statement that throws where nothing fits
static class Bats
{
    static int Hp(int? hp)
    {
        _ = hp is { } left ? 1 : throw new Exception("no hp");
        return left;
    }
}
//---- 9.4.4.5, 9.4.4.24, 9.4.4.32: behind a declaration that throws where nothing fits
static class Bats
{
    static int Hp(int? hp)
    {
        var twice = Math.Min(hp is { } left ? 2 : throw new Exception("no hp"), left);
        return left * twice;
    }
}
//---- 9.4.4.21, 9.4.4.36: true in a condition does not decide which way is taken
static class Cave
{
    static int If(int? sent)
    {
        if (sent is { } left) { }
        if (true) left = 3;
        return left; //! left
    }
    static int Or(int? sent)
    {
        if (true || sent is { } left) return left; //! left
        return 1;
    }
}
//---- 9.4.4.7: every section gives it a value
static class Bats
{
    static int Hp(int? hp, bool isBig)
    {
        if (hp is { } left) return left;
        switch (isBig)
        {
            case true: left = 9; break;
            default: left = 3; break;
        }
        return left;
    }
}
//---- 9.4.4.7: every section gives it a value, without default
static class Bats
{
    static int Hp(int? hp, bool isBig)
    {
        if (hp is { } left) return left;
        switch (isBig)
        {
            case true: left = 9; break;
            case false: left = 3; break;
        }
        return left; //! left
    }
}
//---- 9.4.4.7: a section behind which nothing comes does not count
static class Cave
{
    static int Behind(int? sent, int way)
    {
        if (sent is { } left) { }
        switch (way) { case 1: left = 1; break; default: return 5; }
        return left;
    }
}
//---- 9.4.4.8, 9.4.4.36: in while, and behind while (true)
static class Bats
{
    static int Hp(int? hp)
    {
        while (hp is { } left && left > 3) hp = left - 1;
        while (true) { if (hp is { } rest) return rest; hp = 1; }
    }
}
//---- 9.4.4.8, 9.4.4.36: behind while (true) only what reaches a break counts
static class Cave
{
    static int Behind(int? sent)
    {
        if (sent is { } left) { }
        while (true) { left = 3; break; }
        return left;
    }
    static int Named(int? sent, bool isDone)
    {
        if (sent is { } left) { }
        outer:
        while (true) { while (isDone) { left = 3; break outer; } }
        return left;
    }
}
//---- 9.4.3, 9.4.4.21, 9.4.4.36: behind a loop that may end before its first turn
static class Cave
{
    const bool Always = true;
    static int Named(int? sent)
    {
        if (sent is { } left) { }
        while (Always) { left = 3; break; }
        return left; //! left
    }
    static int Each(int? sent, List<int> all)
    {
        if (sent is { } left) { }
        foreach (var one in all) left = one;
        return left; //! left
    }
}
//---- 9.4.4.9, 13.9.3: do
static class Dice { static void Roll(int x) { do x--; while (x > 0); } } //! do
//---- 9.4.4.10: in for
static class Bats
{
    static int Hp(int? hp)
    {
        var sum = 0;
        for (var i = 0; hp is { } left && i < left; i++) sum += left;
        return sum;
    }
}
//---- 9.4.4.11, 9.4.4.17: break and continue leave
static class Bats
{
    static int Hp(int? hp, List<int> bites)
    {
        foreach (var bite in bites)
        {
            if (bite < 0) continue;
            if (hp is not { } left) break;
            return left - bite;
        }
        return 0;
    }
}
//---- 9.4.4.11, 13.10.1, 13.10.4: goto
static class Dice
{
    static int Roll(int x)
    {
    again: x--; //! loop
        if (x > 0) goto again; //! goto
        return x;
    }
}
//---- 9.4.4.12, 9.4.4.13: throw and return leave
static class Bats
{
    static int Hp(int? hp)
    {
        if (hp is not { } left) throw new Exception("no hp");
        if (left == 0) return 0;
        return left;
    }
}
//---- 9.4.4.14, 9.4.4.15, 9.4.4.16: try
static class Save
{
    static void Read() { }
    static void Load()
    {
        try { Read(); } //! try
        catch (Exception wrong) { }
        try { Read(); } //! try
        finally { Read(); }
        try { Read(); } //! try
        catch (Exception wrong) { }
        finally { Read(); }
    }
}
//---- 9.4.4.18, 13.14.1, 13.14.2: using
static class Save
{
    static void Load(Save file)
    {
        using (file) { } //! using
        using var other = file; //! using
    }
}
//---- 9.4.4.19, 13.13: lock
static class Save { static void Load(Player player) { lock (player) { } } } //! lock
class Player { }
//---- 9.4.4.20, 13.15: yield
static class Dice
{
    static System.Collections.Generic.IEnumerable<int> Roll() //! one word
    {
        unsafe { int x = 1; } //! unsafe
        yield return 1; //! yield
        yield break; //! yield
    }
}
//---- 9.4.4.20: a method that gives back one value after the other
static class Dice { static System.Collections.Generic.IEnumerable<int> Rolls() { yield return 4; } } //! one word //! yield
//---- 9.4.4.21: while (true) ends only with break
static class Bats
{
    static int Hp(int? hp)
    {
        if (hp is { } left) return left;
        while (true) { left = 3; break; }
        return left;
    }
}
//---- 9.4.4.21, 9.4.4.36: true and false in other conditions
static class Bats
{
    static int Hp(int? hp, bool isBig)
    {
        if (hp is { } left) return left;
        if (true) left = 3;
        if (isBig || false) return left; //! left
        if (false || hp is { } rest) return rest; //! rest
        return 0;
    }
}
//---- 9.4.4.22, 9.4.4.23, 9.4.4.34: from the left to the right
static class Bats
{
    static int Hp(int? hp)
    {
        if (hp is { } left) return left;
        return (hp is { } rest ? 1 : throw new Exception("no hp")) + rest;
    }
}
//---- 9.4.4.25: a value where the pattern did not fit
static class Bats
{
    static int Hp(int? hp)
    {
        if (hp is not { } left) left = 3;
        return left;
    }
}
//---- 9.4.4.25: a value for a local that has none
static class Bats
{
    static int Hp()
    {
        int low; //! value
        low = 3;
        return low;
    }
}
//---- 9.4.4.26, 9.4.4.27, 9.4.4.28: &&, || and !
static class Bats
{
    static int Hp(int? hp, int? best)
    {
        if (hp is { } left && left > 3) return left;
        if (hp is not { } some || some < 0) return 0;
        if (!(best is { } most)) return some;
        return most;
    }
}
//---- 9.4.4.29: behind the left side of ??
static class Bats
{
    static int Hp(int? hp, int? best)
    {
        return (hp is { } left ? best : throw new Exception("no hp")) ?? left;
    }
}
//---- 9.4.3: a name that only the right side of ?? gives a value
static class Cave
{
    static int Right(int? sent, int? other)
    {
        var sum = other ?? (sent is { } left ? left : throw new Exception("nothing"));
        return sum + left; //! left
    }
}
//---- 9.4.4.2, 9.4.4.36: behind while (true) without a break it is as in front of it
static class Ways
{
    static int Of(int? a) { if (a is not { } b) { while (true) { } } return b; }
    static int Of2(int? a) { if (a is { } b) { } while (true) { b = 3; break; } return b; }
    static int Of3(int? a) { if (a is { } b) { } while (true) { b = 3; } return b; } //! b has no value here
}
//---- 9.4.4.22, 9.4.4.32: what a switch looks at goes in front of its lines
static class Bats
{
    static int Hp(int? hp) => (hp is { } left ? left : throw new Exception("no hp")) switch { 1 => left, _ => left + 1 };
}
//---- 9.4.4.30: in the side of ? : that fits
static class Bats
{
    static int Hp(int? hp)
    {
        return hp is { } left ? left : 0;
    }
}
//---- 9.4.4.30: ? : as a condition
static class Bats
{
    static int Hp(int? hp, bool isBig)
    {
        if (isBig ? hp is { } left : false) return left; //! left
        return 0;
    }
}
//---- 9.4.4.30, 9.4.4.32: a side that throws does not count
static class Cave
{
    static int Same(int? sent) => (sent is { } left ? 1 : throw new Exception("nothing")) + left;
    static int Behind(int? sent, int? other)
    {
        var sum = (sent is { } left ? other : throw new Exception("nothing")) ?? left;
        return sum + left;
    }
}
//---- 9.4.4.31: in a lambda
static class Bats
{
    static int Hp(int? hp, int? best, List<int> bites)
    {
        if (hp is not { } left) return 0;
        return bites.Sum(bite => best is { } most ? most : left - bite);
    }
}
//---- 9.4.4.31: a function that is a block
static class Bats
{
    static int Hp(int? hp, List<int> bites)
    {
        if (hp is not { } left) return 0;
        return bites.Sum(bite => { return left - bite; }); //! lambda
    }
}
//---- 9.4.4.33: a method in a method
static class Bats
{
    static int Hp(int? hp)
    {
        if (hp is not { } left) return 0;
        return Rest();
        int Rest() => left; //! method
    }
}
//---- 9.4.4.35: ?.
class Bat { public int Hp = 3; }
static class Bats { static int Hp(Bat? bat) => bat?.Hp ?? 0; } //! ?.
//---- 9.4.4.37: a question that is compared with true
static class Bats
{
    static int Hp(int? hp)
    {
        if ((hp is { } left) == true) return left; //! left
        return 0;
    }
}
//---- 9.4.4.38: is with a case
union Drop(int, string);
static class Drops { static int Worth(Drop drop) => drop is int coins ? coins : 0; }
//---- 9.4.4.38: a question that is asked with is true
static class Bats
{
    static int Hp(int? hp)
    {
        if ((hp is { } left) is true) return left; //! ==
        return 0;
    }
}
//---- 9.5: places that take a value
class Player
{
    int hp = 3;
    void Hurt(List<int> hits, int amount) { amount++; hits[0] = amount; hp -= amount; }
}
//---- 9.5, 12.8.10.2: a field that a method runs on, and a call that gives another object its value
record struct Pos(int X) { public Pos Plus(int n) => new Pos(X + n); }
class Ship
{
    public Pos Pos = new Pos(1);
    public static int Make() => new Ship { Pos = new Pos(3) }.Pos.X;
}
class Game { Ship ship = new Ship { }; Pos Next() => ship.Pos.Plus(Ship.Make()); }
//---- 9.6: a second thread
static class Cave { static void Start() { var thread = new System.Threading.Thread(Step); } static void Step() { } } //! one word
//---- 9.7.1, 9.7.2.2: a local that is another name of a variable
static class Dice { static int Roll(int sum) { ref int same = ref sum; same = 6; return sum; } } //! ref
//---- 9.7.3: a local that keeps its place for itself
static class Dice { static int Roll(int sum) { scoped ref int same = ref sum; return same; } } //! scoped
//---- 9.7.1, 9.7.2.2, 9.7.2.9, 9.7.3, 13.6.2.4, 12.24.4, 13.9.5.1: a place of another variable
static class Dice
{
    static void Roll(List<int> xs)
    {
        var x = 1;
        ref int same = ref x; //! ref
        ref readonly int seen = ref x; //! ref
        scoped ref int kept = ref x; //! scoped
        same = ref kept; //! ref
        for (ref int i = ref x; i < 3; i++) { } //! var
        foreach (ref var each in xs) { } //! var
    }
}
//---- 9.7.2.1, 9.7.2.3: a place out of a parameter
static class Dice { static ref int Same(ref int sum) => ref sum; } //! ref //! ref //! ref
//---- 9.7.2.4: the place of a field
class Player { int hp = 3; public ref int Hp() => ref hp; } //! ref //! ref
//---- 9.7.2.4, 15.6.1: a method that gives back a place
class Player
{
    int hp = 3;
    public ref int Hp() => hp; //! ref
}
//---- 9.7.2.5, 12.21: a place that is chosen
static class Bags
{
    static void Show(int a, int b, bool isFirst)
    {
        ref int chosen = ref (isFirst ? ref a : ref b); //! ref
    }
}
//---- 9.7.2.6: a place that a method gives back is handed on
static class Dice
{
    static ref int Same(ref int sum) => ref sum; //! ref //! ref //! ref
    static void Roll(int sum) { Same(ref sum) = 6; } //! ref
}
//---- 9.7.2.7: a value where a place is asked for
static class Dice { static int Look(in int sides) => sides; static int Six() => Look(6); } //! in
//---- 9.7.2.8: an object that keeps a place
static class Views { static int Hp(int hp) { var view = new System.Span<int>(ref hp); return view[0]; } } //! one word //! ref
//---- 9.7.4: a parameter that keeps less than that of the interface
interface ILook { int Look(ref int hp); } //! ref
class Bat : ILook { public int Look(scoped ref int hp) => hp; } //! scoped //! ref
