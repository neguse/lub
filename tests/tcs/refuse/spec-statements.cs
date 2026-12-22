//---- a named loop is no body of an if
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
//---- a statement that does nothing
static class Dice { static void Roll() {; } } //! ;
//---- a local without a value
static class Dice
{
    static int Roll()
    {
        int sum; //! value
        sum = 3;
        return sum;
    }
}
//---- several locals in one line
static class Dice { static void Roll() { int a = 1, b = 2; } } //! ;
//---- a constant in a method
static class Dice { static int Roll() { const int Sides = 6; return Sides; } } //! const
//---- a method in a method
static class Dice
{
    static int Roll()
    {
        int Twice(int x) => x * 2; //! method
        static int Half(int x) => x / 2; //! method
        return Twice(3);
    }
}
//---- methods in a method that others write
static class Dice
{
    static void Roll()
    {
        [Slow] static extern void Beep(); //! expected
    }
}
//---- do
static class Dice { static void Roll(int x) { do x--; while (x > 0); } } //! do
//---- goto
static class Dice
{
    static int Roll(int x)
    {
    again: x--; //! loop
        if (x > 0) goto again; //! goto
        return x;
    }
}
//---- goto in a switch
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
//---- try
static class Save
{
    static void Load()
    {
        try { Read(); } //! try
        catch (Exception wrong) when (wrong != null) { } //! when
        catch { throw; } //! throw
        finally { Read(); }
    }

    static void Read() { }
}
//---- using
static class Save
{
    static void Load(Save file)
    {
        using (file) { } //! using
        using var other = file; //! using
    }
}
//---- await using, and await in a loop
static class Save
{
    static async void Load(Save file) //! async
    {
        await using (file) { } //! await
        await using var other = file; //! await
        await foreach (var line in file) { } //! await
    }
}
//---- await over a type that an extension makes ready
class Bag { }
static class Bags
{
    static System.Collections.Generic.IAsyncEnumerator<int> GetAsyncEnumerator(this Bag bag) => null!; //! one word //! !
    static async void Show(Bag bag) { await foreach (var item in bag) { } } //! async //! await
}
//---- lock
static class Save { static void Load(Player player) { lock (player) { } } } //! lock
class Player { }
//---- checked and unchecked
static class Save
{
    static void Load(int x)
    {
        checked { x += 1; } //! checked
        x--;
        unchecked { x += 1; } //! unchecked
    }
}
//---- unsafe and fixed
static class Save
{
    static void Load(int[] parts) //! arrays
    {
        unsafe { } //! unsafe
        var x = 1;
        fixed (int* at = parts) { } //! fixed
    }
}
//---- yield
static class Dice
{
    static System.Collections.Generic.IEnumerable<int> Roll() //! one word
    {
        unsafe { int x = 1; } //! unsafe
        yield return 1; //! yield
        yield break; //! yield
    }
}
//---- a place of another variable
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
//---- a loop that takes the parts by itself
class Bag { public int Size = 1; }
static class Bags { static void Show(Bag bag) { foreach (var item in bag) { } } } //! List
//---- a loop with the type of its variable
static class Bags { static void Show(List<int> bag) { foreach (int item in bag) { } } } //! var
//---- a loop that changes its variable
static class Bags { static void Show(List<int> bag) { foreach (var item in bag) item++; } } //! item
//---- a loop with two variables
static class Bags { static void Show() { for (int i = 0, j = 1; i < j; i++) { } } } //! ;
//---- a loop that leaves something out
static class Bags { static void Show() { for (; ; ) { } } } //! var
//---- a variable outside of the loop
static class Bags { static void Show() { var i = 0; for (i = 1; i < 3; i++) { } } } //! var
//---- a value that nobody uses
static class Bags
{
    static void Show(int x)
    {
        x + 1; //! value
    }
}
//---- a result that nobody uses
static class Bags
{
    static int Count() => 1;
    static void Show() { Count(); } //! _ =
}
//---- an assignment as a value
static class Bags { static void Show(int a, int b) { a = b = 3; } } //! assignment
//---- ++ as a value
static class Bags { static void Show(int a, int b) { a = b++; } } //! statement
//---- ++ in front
static class Bags { static void Show(int a) { ++a; --a; } } //! ++ //! --
//---- ??=
static class Bags { static void Show(int? a) { a ??= 3; } } //! ??=
//---- a part of a value
record struct Cell(int X, int Y);
static class Cells { static void Move(Cell cell) { cell.X = 3; } } //! X
//---- parts of a tuple that go to places that are there
static class Cells
{
    static void Move(int x)
    {
        (x, var y) = (1, 2); //! value
        (var a, var b) = (1, 2); //! value
    }
}
//---- a constant of the wrong width
static class Bags
{
    static void Show(byte small, int whole)
    {
        small += 300; //! byte
        whole += 1.5f; //! float
        whole <<= 3L; //! <<
    }
}
//---- an if with a number
static class Bags { static void Show(int x) { if (x) x--; } } //! bool
//---- a switch that falls through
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
//---- two cases above each other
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
//---- default that is not the last
static class Bags
{
    static int Show(int x)
    {
        switch (x)
        {
            default: return 4;
            case 1: return 3; //! take all
        }
    }
}
//---- a switch with a pair that has no ( ) of its own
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
//---- another exception
static class Bags
{
    static void Show(int x)
    {
        throw new System.ArgumentException("no"); //! Exception
    }
}
//---- break outside of a loop
static class Bags { static void Show() { break; } } //! break
//---- an attribute on a statement that hides warnings
static class Bags { static void Show() { [Quiet] var x = 1; } } //! expected
//---- an event that somebody listens to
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
//---- a loop over a type that an extension makes ready
class Bag { }
static class Bags
{
    static System.Collections.Generic.IEnumerator<int> GetEnumerator(this Bag bag) { yield return 1; } //! one word //! yield
    static void Show(Bag bag) { foreach (var item in bag) { } }
}
//---- a lock of its own kind
static class Save { static void Load(System.Threading.Lock gate) { lock (gate) { } } } //! one word //! lock
//---- what the end of a block closes
ref struct File { public void Dispose() { } } //! ref //! record struct
static class Save { static void Load() { using (new File()) { } } } //! using
//---- switch over a type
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
