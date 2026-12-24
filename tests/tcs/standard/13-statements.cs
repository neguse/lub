//---- 13.2: a loop without an end, and two ways that both give a value
static class Dice
{
    static int Roll(List<int> rolls) { while (true) { rolls.Add(3); if (rolls.Count > 9) return rolls.Count; } }
    static int Show(int roll) { if (roll > 3) return 1; else throw new Exception("low"); }
    static int Name(int roll) { switch (roll) { case 1: return 1; default: return 2; } }
}
//---- 13.2: a condition that is always true, and a switch over everything
enum Kind { Bat, Slime }
static class Kinds
{
    static int First() { if (true) return 1; } //! return
    static int Second() { for (var i = 0; true; i++) { } } //! return
    static int Hp(Kind kind) { switch (kind) { case Kind.Bat: return 3; case Kind.Slime: return 5; } } //! return
}
//---- 13.2: a switch that gives back something for every case, and nothing behind it
static class Kinds
{
    static int Show(bool isBat) //! return
    {
        switch (isBat)
        {
            case true: return 1;
            case false: return 2;
        }
    }
}
//---- 13.2: a method that ends without a value
enum Kind { Bat, Slime }
static class Kinds
{
    static int Hp(Kind kind) //! Hp
    {
        switch (kind)
        {
            case Kind.Bat: return 1;
            case Kind.Slime: return 2;
        }
    }
}
//---- 13.2: where nothing comes to the end
static class Ends
{
    static int Endless() { while ((true)) { } }
    static int Block() { return 1; { } }
    static int Within() { { return 1; } }
    static int Inner(List<int> xs) { while (true) { foreach (var x in xs) { if (x > 3) break; } xs.Add(1); } }
    static int Switch(int n) { while (true) { switch (n) { case 1: break; default: return 2; } n += 1; } }
    static int Ways(bool isBat) { if (isBat) return 1; else { while (true) { } } }
    static int Rest(int n) { switch (n) { case 1: return 1; case var m: return m; } }
    static int Pair(int a, bool b) { switch ((a, b)) { case (1, true): return 1; case (_, _): return 2; } }
}
//---- 13.2: where something comes to the end
static class Ends
{
    const bool Always = true;
    static int Named() { while (Always) { } } //! return
    static int Not() { while (!false) { } } //! return
    static int Leave() { while (true) { { break; } } } //! return
    static int Outer(int n) { outer: while (true) { while (n > 1) { break outer; } } } //! return
    static int Switch(int n) { switch (n) { case 1: break; default: return 2; } } //! return
}
//---- 13.3.1, 13.3.2: blocks, and statements that nothing reaches
static class Dice
{
    static int Roll(int sum)
    {
        { var low = 1; sum += low; }
        { var low = 2; { sum += low; } }
        return sum;
        sum = 0;
        { }
    }
}
//---- 13.3.2, 9.4.4.2: what nothing reaches sees what was certain in front of it
static class Ways
{
    static int Of(int? a) { if (a is not { } b) return 1; return b; return b + 1; }
    static int Of2(int? a) { if (a is not { } b) return 1; while (true) { } return b; }
}
//---- 13.4: a statement that does nothing
static class Dice { static void Roll() {; } } //! ;
//---- 13.4: a loop that does nothing
static class Dice { static bool Roll() => false; static void Show() { while (Roll()) ; } } //! ;
//---- 13.5, 13.10.2, 13.10.3: loops with a name
static class Search
{
    static int Find(List<List<int>> rows, int wanted)
    {
        var count = 0;
    rows: foreach (var row in rows)
        {
        cells: for (var i = 0; i < row.Count; i++)
            {
                if (row[i] == 0) continue rows;
                if (row[i] < 0) break cells;
                if (row[i] == wanted) break rows;
                while (count < i) { count++; if (count == 3) continue; break; }
            }
        }
        return count;
    }
}
//---- 13.5: a name in front of what is no loop
static class Dice
{
    static void Roll(int sum)
    {
    start: sum += 3; //! loop
    end: { } //! loop
    }
}
//---- 13.5: two loops with one name
static class Search
{
    static void Run()
    {
    rows: while (true)
        {
        rows: while (true) break rows; //! rows
            break rows;
        }
    }
}
//---- 13.5: a named loop is no body of an if
static class Search
{
    static int First(List<List<int>> rows, bool wanted)
    {
        var found = -1;
        if (wanted)
        rows: foreach (var row in rows) //! loop
                foreach (var cell in row)
                    if (cell > 0)
                    {
                        found = cell;
                        break rows;
                    }
        return found;
    }
}
//---- 13.5: two loops with one name, the inner one first
static class Loops
{
    static void Run()
    {
        while (true) { { a: while (true) { break a; } } break; }
        while (true) { { b: while (true) { break b; } } b: while (true) { break b; } } //! another loop in this block is named b already
    }
}
//---- 13.6.1, 13.6.2.1, 13.6.2.2, 13.6.2.3: variables of a method
class Bat { }
static class Bats
{
    static void Show(Bat? last)
    {
        var hp = 3;
        var bat = new Bat { };
        var next = last;
        next = null;
        int? most = null;
        (int Low, int High) range = (1, 6);
        List<Bat?> bats = [bat, next];
    }
}
//---- 13.6.1, 13.6.3: a constant in a method
static class Dice { static int Roll() { const int Sides = 6; return Sides; } } //! const
//---- 13.6.2.1, 13.6.2.3: several locals in one line
static class Dice { static void Roll() { int a = 1, b = 2; } } //! ;
//---- 13.6.2.1: a local before its declaration
class Player
{
    int hp = 3;

    int Hit()
    {
        var left = hp - 1;
        var hp = 5; //! hp
        return left + hp;
    }
}
//---- 13.6.2.1: a local that reads itself
static class Dice
{
    static int Roll()
    {
        int sum = sum + 1; //! sum
        return sum;
    }
}
//---- 13.6.2.1, 13.6.2.2: var, and the name of its own type
enum Kind { Bat, Slime }
static class Kinds
{
    static bool IsBat()
    {
        var Kind = Kind.Bat; //! Kind
        return Kind == Kind.Bat;
    }
}
//---- 13.6.2.2: null behind var
class Bat { }
static class Bats
{
    static void Show()
    {
        var bat = new Bat { };
        bat = null; //! no Bat
        var name = "bat";
        name = null; //! no string
    }
}
//---- 13.6.2.2: [ ] and null without a type
static class Rules
{
    static void Show()
    {
        var bag = []; //! [ ]
        var none = null; //! null
        _ = [1, 2].Count; //! [ ]
    }
}
//---- 13.6.4: a method in a method
static class Dice
{
    static int Roll()
    {
        int Twice(int x) => x * 2; //! method
        static int Half(int x) => x / 2; //! method
        return Twice(3);
    }
}
//---- 13.6.4: methods in a method that others write
static class Dice
{
    static void Roll()
    {
        [Slow] static extern void Beep(); //! expected
    }
}
//---- 13.7: what is a statement
class Bat { public int Hp = 3; public void Step() { } public int Left() => Hp; }
static class Bats { static void Show(Bat bat) { bat.Step(); bat.Hp = 2; bat.Hp += 1; bat.Hp++; bat.Hp--; _ = bat.Left(); _ = new Bat { }; } }
//---- 13.7: a value that nobody uses
static class Bags
{
    static void Show(int x)
    {
        x + 1; //! value
    }
}
//---- 13.7: a result that nobody uses
static class Bags
{
    static int Count() => 1;
    static void Show() { Count(); } //! _ =
}
//---- 13.7: an object that nobody uses
class Bat { }
static class Bats { static void Show() { new Bat { }; } } //! value
//---- 13.7, 13.9.4: a call that gives nothing where a value stands, and a step that gives one
static class Calls
{
    static void Go() { }
    static int Of(int n) => n;
    static void Run()
    {
        for (var i = 0; i < 3; Go()) { }
        for (var i = 0; i < 3; Of(i)) { } //! the result is not used
        var a = Go(); //! Go gives nothing
        _ = Go(); //! Go gives nothing
        _ = Of(Go()); //! Go gives nothing
    }
}
//---- 13.8.2: if and else
static class Dice { static int Show(int roll, bool isOn) { if (roll > 3) if (isOn) return 1; else return 2; else if (isOn) { return 3; } return 4; } }
//---- 13.8.2: an else belongs to the last if
static class Dice
{
    static int Roll(bool isLow, bool isHigh)
    {
        if (isLow) if (isHigh) return 1; else return 2;
        return 3;
    }
}
//---- 13.8.3: a switch over names, numbers, strings and pairs
enum Kind { Bat, Slime }
static class Kinds
{
    static int Show(Kind kind, int number, string name, bool isOn)
    {
        switch (kind) { case Kind.Bat: number++; break; case Kind.Slime: return 1; }
        switch (number) { case 1 or 2: return 2; case 3: { break; } default: break; }
        switch (name) { case "bat": throw new Exception("a bat"); default: number = 5; break; }
        switch ((kind, isOn)) { case (Kind.Bat, _): return 3; case (_, true): return 4; default: return number; }
    }
}
//---- 13.8.3: a case with when
static class Rules
{
    static int Size(int x, bool isLarge)
    {
        switch (x)
        {
            case 3 when isLarge: //! when
                return 1;
            default: return 2;
        }
    }
}
//---- 13.8.3: a switch that does nothing for what it does not name
static class Dice { static void Show(int roll) { switch (roll) { case 1: break; } } } //! default
//---- 13.8.3: a local of another section of a switch
static class Dice
{
    static int Roll(int sides)
    {
        switch (sides)
        {
            case 6:
                var sum = 1;
                return sum;
            default:
                sum = 2; //! sum
                return 3;
        }
    }
}
//---- 13.8.3: two cases above each other
static class Bags
{
    static int Show(int x)
    {
        switch (x)
        {
            case 1: //! or
            case 2:
                return 3;
            default:
                return 4;
        }
    }
}
//---- 13.8.3: default that is not the last
static class Bags
{
    static int Show(int x)
    {
        switch (x)
        {
            default: return 4; //! behind all
            case 1: return 3;
        }
    }
}
//---- 13.8.3: a switch that falls through
static class Bags
{
    static void Show(int x)
    {
        switch (x)
        {
            case 1: //! ends with
                x--;
            default:
                break;
        }
    }
}
//---- 13.8.3: a switch with a pair that has no ( ) of its own
static class Bags
{
    static int Show(int x, bool y)
    {
        switch (x, y) //! )
        {
            case (1, true): return 3;
            default: return 4;
        }
    }
}
//---- 13.8.3, 13.10.1, 13.10.4: goto in a switch
static class Dice
{
    static int Roll(int x)
    {
        switch (x)
        {
            case 1: goto case 2; //! goto
            case 2: goto default; //! goto
            default: return x;
        }
    }
}
//---- 13.8.3: switch over a type
static class Save
{
    static void Load(System.Type kind) //! one word
    {
        switch (kind)
        {
            case System.IDisposable: break;
        }
    }
}
//---- 13.8.3: a last section that takes everything, and ways to end a section
static class Dice
{
    static int Pair(int a, int b) { switch ((a, b)) { case (1, 2): return 2; case (var x, var y): return x + y; } }
    static int Part(int? a, int b) { switch ((a, b)) { case (1, 2): return 2; case (var x, _): return x ?? b; } }
    static int Ends(int a, int b)
    {
        switch (a)
        {
            case 1: { break; }
            case 2: if (b > 1) return 1; else return 2;
            case 3: while (true) { b += 1; }
            case 4: switch (b) { case 1: return 1; default: return 3; }
            case 5: throw new Exception("nothing");
            default: return 2;
        }
        return 4;
    }
}
//---- 13.8.3: _ in a case
static class Dice { static int Read(int n) { switch (n) { case 1: return 1; case _: return 2; } } } //! default:
//---- 13.8.3, 13.10.3: continue in a switch goes on with the loop around it
static class Loops
{
    static int Sum(List<int> all)
    {
        var sum = 0;
        foreach (var one in all)
        {
            switch (one) { case 3: continue; default: break; }
            sum += one;
        }
        return sum;
    }
}
//---- 13.8.3: a last section without a statement
static class Dice
{
    static int Of(int n)
    {
        switch (n)
        {
            case 1: return 3;
            default: //! a section of a switch has statements
        }
        return 4;
    }
}
//---- 13.9.2: while
static class Dice { static int Show(int roll) { while (roll > 9) roll -= 3; while (roll > 0) { roll--; if (roll == 5) break; if (roll == 2) continue; } return roll; } }
//---- 13.9.4: for
static class Bags
{
    static void Next(List<int> bag) { bag.Add(1); }
    static void Show(List<int> bag)
    {
        for (var i = 0; i < 3; i++) bag.Add(i);
        for (long wide = 9; wide > 0; wide -= 2) { }
        for (int i = 1; i < 99; i = i * 2) { }
        for (var left = 3; bag.Count < left; Next(bag)) { }
    }
}
//---- 13.9.4: a loop with two variables
static class Bags { static void Show() { for (int i = 0, j = 1; i < j; i++) { } } } //! ;
//---- 13.9.4: a loop that leaves something out
static class Bags { static void Show() { for (; ; ) { } } } //! var
//---- 13.9.4: a variable outside of the loop
static class Bags { static void Show() { var i = 0; for (i = 1; i < 3; i++) { } } } //! var
//---- 13.9.4: a loop with two steps
static class Bags { static void Show(int last) { for (var i = 0; i < last; i++, last--) { } } } //! one step
//---- 13.9.5.1, 13.9.5.2: a loop over a List
static class Bags
{
    static int Sum(List<int> bag, HashSet<int> seen, string name)
    {
        var sum = 0;
        foreach (var item in bag) sum += item;
        foreach (var item in seen.Items()) sum += item;
        foreach (var letter in name.Chars()) { if (letter == " ") sum++; }
        return sum;
    }
}
//---- 13.9.5.1, 13.9.5.2: a loop that takes the parts by itself
class Bag { public int Size = 1; }
static class Bags { static void Show(Bag bag) { foreach (var item in bag) { } } } //! List
//---- 13.9.5.2: a loop over a type that an extension makes ready
class Bag { }
static class Bags
{
    static System.Collections.Generic.IEnumerator<int> GetEnumerator(this Bag bag) { yield return 1; } //! one word //! yield
    static void Show(Bag bag) { foreach (var item in bag) { } }
}
//---- 13.9.5.1: a loop with the type of its variable
static class Bags { static void Show(List<int> bag) { foreach (int item in bag) { } } } //! var
//---- 13.9.5.1: a loop that changes its variable
static class Bags { static void Show(List<int> bag) { foreach (var item in bag) item++; } } //! item
//---- 13.9.5.1, 13.9.5.2: a loop over a Dictionary and over a string
static class Bags
{
    static void Show(Dictionary<string, int> costs, string name)
    {
        foreach (var cost in costs) { } //! Pairs
        foreach (var letter in name) { } //! Chars
    }
}
//---- 13.9.5.1, 13.7: [ ] where nothing says what it makes
static class Dice
{
    static void Roll()
    {
        foreach (var roll in [1, 2]) { } //! type
        _ = [1]; //! type
        _ = [1, 2][0]; //! [ ] has no type by itself
    }
}
//---- 13.9.5.3, 13.14.1, 13.14.2: await using, and await in a loop
static class Save
{
    static async void Load(Save file) //! async
    {
        await using (file) { } //! await
        await using var other = file; //! await
        await foreach (var line in file) { } //! await
    }
}
//---- 13.9.5.3: await over a type that an extension makes ready
class Bag { }
static class Bags
{
    static System.Collections.Generic.IAsyncEnumerator<int> GetAsyncEnumerator(this Bag bag) => null!; //! one word //! !
    static async void Show(Bag bag) { await foreach (var item in bag) { } } //! async //! await
}
//---- 13.9.5.4: a loop over pairs
static class Bags { static int Sum(Dictionary<string, int> costs) { var sum = 0; foreach (var (_, cost) in costs.Pairs()) sum += cost; return sum; } }
//---- 13.9.5.4: a loop over pairs with a var for each part
static class Bags { static void Show(Dictionary<string, int> costs) { foreach ((var name, var cost) in costs.Pairs()) { } } } //! var
//---- 13.9.5.4: a loop over values that are taken apart
record struct Cell(int X, int Y);
static class Cells { static void Show(List<Cell> cells) { foreach (var (x, y) in cells) { } } } //! tuple
//---- 13.10.1, 13.10.5, 13.10.6: ways out of a method
static class Dice
{
    static int Roll(int sides) { if (sides < 1) throw new Exception($"{sides} sides"); return sides; }
    static void Show(bool isOn) { if (isOn) return; _ = Roll(6); }
}
//---- 13.10.5: a place that is given back
static class Dice { static int sum = 0; static ref int Sum() { return ref sum; } } //! ref //! ref
//---- 13.10.6: another exception
static class Bags
{
    static void Show(int x)
    {
        throw new System.ArgumentException("no"); //! Exception
    }
}
//---- 13.10.6: an exception without a text and a string that is thrown
static class Dice
{
    static void Roll() { throw new Exception(); } //! a value
    static void Show(string text) { throw text; } //! throw new Exception
}
//---- 13.11: try
static class Save
{
    static void Load()
    {
        try { Read(); } //! try
        catch (Exception wrong) when (wrong != null) { }
        catch { throw; } //! throw
        finally { Read(); }
    }

    static void Read() { }
}
//---- 13.12: checked and unchecked
static class Save
{
    static void Load(int x)
    {
        checked { x += 1; } //! checked
        x--;
        unchecked { x += 1; } //! unchecked
    }
}
//---- 13.13: a lock of its own kind
static class Save { static void Load(System.Threading.Lock gate) { lock (gate) { } } } //! one word //! lock
//---- 13.14.1: what the end of a block closes
ref struct File { public void Dispose() { } } //! ref //! record struct
static class Save { static void Load() { using (new File()) { } } } //! using
