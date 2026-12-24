//---- the types that a call does not say
class Bat : IActor { public void Act() { } }
class Slime : IActor { public void Act() { } }
interface IActor { void Act(); }
interface IBox<T> { T Get(); }
class Box : IBox<int> { public int Get() => 3; }
class Both : IBox<int>, IMark<int>, IMark<string> { public int Get() => 3; public void Mark() { } }
interface IMark<T> { void Mark(); }
static class Tools
{
    static T Pick<T>(T one, T other) => one;
    static T First<T>(List<T> all, T other) => all[0];
    static List<T> None<T>() => [];
    static R Turn<T, R>(T one, Func<T, R> turn) => turn(one);
    static T Open<T>(IBox<T> box) => box.Get();
    static int Size<T>(T one, int by) => by;
    static List<T> Marked<T>(IMark<T> mark) => [];
    static T Later<T>(T one, Func<T> other) => other();
    static List<R> Listed<T, R>(T one, Func<T, List<R>> make) => make(one);
    static R Fold<T, R>(T one, R start, Func<T, R> step) => step(one);

    static void Show(int n, long l, float f, string text, Bat bat, Slime slime, IActor actor, List<int> all, List<Bat> bats, Box box, Both both, int? maybe, byte? small)
    {
        _ = Pick(n, text); //! T
        _ = Pick(bat, slime); //! T
        _ = Pick(bat, actor);
        _ = Pick(n, l);
        _ = Pick(n, null); //! null
        _ = Pick(null, null); //! null
        _ = Pick(n, maybe);
        _ = First(all, l); //! T
        _ = First(bats, actor); //! T
        _ = First(all, 3);
        _ = First(n, 3); //! int
        _ = None(); //! T
        _ = None<int>();
        List<int> none = None(); //! T
        _ = Turn(n, x => null); //! null
        _ = Turn(null, x => 3); //! null
        _ = Turn(n, x => x.Size); //! Size
        _ = Turn(n, x => Turn(text, y => (x, y).Item1)); //! names
        _ = Turn(n, () => 3); //! 1 value
        _ = Open(box);
        _ = Open(both);
        _ = Marked(both); //! T
        _ = Open<int>(box);
        _ = Pick<int>(n, l); //! long
        _ = Pick<int, int>(n, n); //! 1 type
        _ = Size<string>(n, n); //! int
        _ = Pick<Shelf>(n, n); //! Shelf
        _ = Size([], 3); //! [ ]
        _ = Size('a', 3); //! character
        _ = n.Turned<int>(); //! Turned
        _ = Later(maybe, () => 3);
        _ = Later(small, () => 3); //! T
        _ = Later(text, () => 3); //! T
        _ = Later(bat, () => slime); //! T
        _ = Fold(bat, slime, one => one); //! R
        _ = Fold(bat, actor, one => one);
        _ = Listed(n, one => [one, 2]); //! [ ]
        _ = Listed<int, int>(n, one => [one, 2]);
    }
}
//---- a T from which C# may take the ?
class Bat { public Bat? Next = null; public string? Name = null; }
record struct Slot(Bat? Bat, int Count);
static class Tools
{
    static Bat? kept = null;
    static List<T> One<T>(T it) => [it];
    static List<T> Two<T>(T one, T other) => [one, other];
    static List<T> Same<T>(List<T> all) => all;
    static (T One, R Made) Pair<T, R>(T one, Func<T, R> make) => (one, make(one));
    static T Itself<T>(T it) => it;
    static int Count<T>(T one, Func<T> other) => 2;
    static int CountAll<T>(T one, Func<List<T>> others) => 1 + others().Count;
    static Bat? Find(Bat bat) => bat.Next;

    static void Show(Bat bat, Bat? one, Slot slot, List<int> all, bool isOpen)
    {
        _ = One(one); //! T would be Bat?, and in C# Bat where it knows that the value is there; write One<Bat?>( )
        _ = One(bat.Next); //! One<Bat?>( )
        _ = One(bat.Name); //! One<string?>( )
        _ = One(kept); //! One<Bat?>( )
        _ = One(slot.Bat); //! One<Bat?>( )
        _ = One(isOpen ? one : bat); //! One<Bat?>( )
        _ = One(Find(bat) ?? one); //! One<Bat?>( )
        _ = One(isOpen switch { true => one, false => kept }); //! One<Bat?>( )
        _ = Two(one, bat); //! Two<Bat?>( )
        _ = Same([one, bat]); //! Same<Bat?>( )
        _ = Itself(one); //! Itself<Bat?>( )
        _ = all.Select(n => one); //! R would be Bat?, and in C# Bat where it knows that the value is there; write Select<int, Bat?>( )
        _ = Pair(3, n => one); //! Pair<int, Bat?>( )
        _ = Pair(one, x => 3); //! Pair<Bat?, int>( )
        _ = Pair(Find(bat), x => x); //! Pair<Bat?, Bat?>( )
        _ = Count(one, () => null); //! Count<Bat?>( )
        _ = CountAll(one, () => [null]); //! CountAll<Bat?>( )
    }
}
//---- a method that is there for several kinds of numbers
static class Tools
{
    static void Show(List<int> all, string text, bool isOpen, int? maybe)
    {
        _ = Math.Max(1, 2L);
        _ = Math.Max(text, 3); //! there is no Max for string and int
        _ = Math.Max(maybe, 3); //! there is no Max for int? and int
        _ = Math.Abs(isOpen); //! there is no Abs for bool
        _ = all.Sum(n => n * 0.5f);
        _ = all.Sum(n => text); //! there is no Sum for List<int> and a lambda that gives a string
        _ = all.Sum(n => null); //! there is no Sum for List<int> and this
        _ = all.Sum(n => n.Size); //! Size
    }
}
//---- two sides
class Bat : IActor { public void Act() { } }
class Slime : IActor { public void Act() { } }
interface IActor { void Act(); }
union Some(int, string);
static class Tools
{
    static void Show(bool isOpen, int n, long l, byte b, string text, Bat bat, Slime slime, IActor actor, Some some, int? maybe, List<int> all)
    {
        var a1 = isOpen ? n : text; //! two sides
        var a2 = isOpen ? bat : slime; //! two sides
        var a3 = isOpen ? bat : actor;
        var a4 = isOpen ? n : l;
        var a5 = isOpen ? n : null; //! two sides
        var a6 = isOpen ? null : null; //! two sides
        var a7 = isOpen ? [] : all;
        var a8 = isOpen ? [] : []; //! two sides
        var a9 = isOpen ? n : maybe;
        var b1 = isOpen ? some : n;
        IActor b2 = isOpen ? bat : slime;
        int? b3 = isOpen ? n : null;
        Some b4 = isOpen ? 3 : "a";
        int b5 = isOpen ? n : l; //! long
        byte b6 = isOpen ? 1 : 2; //! byte
        byte b7 = isOpen ? b : 2; //! byte
        byte b7a = n switch { 1 => b, _ => 256 }; //! byte
        byte b7b = n switch { 1 => b, _ => n }; //! byte
        string b8 = isOpen ? text : n; //! int
        List<int> b9 = isOpen ? [1] : ["a"]; //! string
        int c1 = isOpen ? throw new Exception("a") : text; //! string
        int c2 = isOpen ? throw new Exception("a") : throw new Exception("b"); //! both sides stop
        var c3 = isOpen ? throw new Exception("a") : throw new Exception("b"); //! both sides stop
        int c4 = isOpen ? null : n; //! null
    }
}
//---- the lines of a switch
class Bat : IActor { public void Act() { } }
class Slime : IActor { public void Act() { } }
interface IActor { void Act(); }
static class Tools
{
    static void Show(int n, long l, string text, Bat bat, Slime slime)
    {
        var a1 = n switch { 1 => n, _ => text }; //! arms
        var a2 = n switch { 1 => bat, _ => slime }; //! arms
        var a3 = n switch { 1 => n, 2 => l, _ => 3 };
        var a4 = n switch { 1 => n, _ => null }; //! arms
        IActor a5 = n switch { 1 => bat, _ => slime };
        int a6 = n switch { 1 => n, _ => l }; //! long
        string a7 = n switch { 1 => text, 2 => n, _ => text }; //! int
        var a8 = n switch { 1 => throw new Exception("a"), _ => throw new Exception("b") }; //! no arm
        int? a9 = n switch { 1 => null, _ => 3 };
        int b1 = n switch { 1 => null, _ => 3 }; //! null
    }
}
//---- null that C# makes into a union without anything in it
union Some(int, string);
static class Tools
{
    static Some A(bool isOpen) => isOpen ? 3 : null; //! null
    static Some? B(bool isOpen, Some some) => isOpen ? some : null; //! null
}
//---- what is wrong inside of a lambda that nobody takes
record struct Cell(int X, int Y);
static class Turns
{
    static int Turn<T>(T one, Func<T, int> by) => by(one);
    static int Plain(int one, Func<int, int> by) => by(one);
    static void Show(List<int> all)
    {
        _ = all.Missing(x => none); //! Missing //! none
        _ = lost.Where(x => x.Hp > none); //! lost //! none
        _ = Lost(x => none + x.Hp); //! Lost //! none
        _ = Turn(lost, x => none + x.Hp); //! lost //! none
        _ = Turn(3, 4, x => none); //! 2 arguments //! none
        _ = Turn<int, int>(3, x => none); //! 1 type //! none
        _ = Turn(x => none, x => x.Hp); //! which type //! none
        _ = Plain(3, (x, y) => none); //! 1 value //! none
        _ = Plain("a", x => none); //! string //! none
        _ = new Cell(x => none, 3); //! Func //! none
        _ = new Hall(x => none); //! Hall //! none
        _ = Turn(3, x => lost.Count(y => none)); //! lost //! none
    }
}
//---- keys and orders that can not be, at every place that asks for them
class Bat { public int Hp = 3; }
record struct Bag(List<int> All);
static class Bats
{
    static List<T> Sorted<T>(List<T> all) => all.OrderBy(one => one);
    static int Count<T>(List<T> all) => Sorted(all).Count;
    static void Show(List<Bat> bats, List<Bag> bags, List<bool> bools)
    {
        _ = Sorted(bats); //! Bat has no order
        _ = Sorted(bats); //! Bat has no order
        _ = Count(bats) + Count(bools); //! Bat has no order
        _ = bags.Contains(bags[0]); //! compared
        _ = bags.Contains(bags[1]); //! compared
        Dictionary<Bag, int> one = []; //! compared
        Dictionary<Bag, int> other = []; //! compared
    }
    static List<Bat> Again(List<Bat> bats) => Sorted(bats); //! Bat has no order
}
//---- the same beside another mistake, as far as the types are known there
class Bag { public List<int> All = []; public Dictionary<int, int> Marks = []; }
static class Bags
{
    static List<T> Sorted<T>(List<T> all) => all.OrderBy(one => one);
    static bool Has<T>(List<T> all, T one) => all.Contains(one);
    static readonly List<List<int>> Rows = [];
    static readonly List<List<int>> Wrong = nothing; //! there is no nothing here
    static int Show(List<List<int>> rows, List<Bag> bags)
    {
        _ = nothing; //! there is no nothing here
        _ = rows.OrderBy(row => row); //! List<int> has no order
        _ = Sorted(rows); //! List<int> has no order
        _ = Sorted(rows); //! List<int> has no order
        _ = Has(rows, rows[0]) || Sorted(rows).Count > none; //! can not be compared //! List<int> has no order //! there is no none here
        _ = rows.OrderBy(row => none); //! there is no none here
        _ = rows.Select(row => none).OrderBy(one => one); //! there is no none here
        _ = bags.Contains(bags[0]);
        var two = nothing; //! there is no nothing here
        _ = Sorted(two);
        return "three"; //! this is a string, not an int
    }
    static List<Bag> Behind(List<Bag> bags) => Sorted(bags); //! Bag has no order
    // Which types stand for the T is not asked of a wrong body.
    static int Open<T>(List<T> all, List<List<int>> rows) => Sorted(rows).Count + nothing; //! there is no nothing here
    static int Asks(List<int> all, List<List<int>> rows) => Open(all, rows);
}
//---- what can not be a key, inside of another type: the place is where that is used
class Group<T> { public HashSet<T> Items = []; public List<T> All = []; public bool Has(T item) => All.Contains(item); }
class Holder { public Group<List<int>>? Group = null; }
static class Groups
{
    static int Count(Group<List<int>> group) //! compared
    {
        var n = 1;
        return n + group.Items.Count;
    }
}
//---- the same of a local, of a field and behind a call
class Group<T> { public HashSet<T> Items = []; }
class Holder { public Group<List<string>>? Group = null; }
static class Groups
{
    static Group<T> Make<T>(T first) => new Group<T> { };
    static void Show(List<double> some)
    {
        Console.WriteLine("three");
        var one = new Group<List<int>> { }; //! compared
        var two = Make(some); //! compared
        var three = new Holder { }; //! compared
    }
}
//---- a method of a type that goes on for ever
class Tree<T>
{
    public int Down(int n)
    {
        var below = new Tree<List<T>> { };
        return n > 0 ? below.Down(n - 1) : 0; //! without an end
    }
}
