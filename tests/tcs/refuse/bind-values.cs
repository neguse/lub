//---- what is compared
class Bat : IActor { public void Act() { } }
class Slime : IActor { public void Act() { } }
interface IActor { void Act(); }
interface IOther { void Move(); }
union Some(int, string);
record struct Path(List<int> Steps);
record struct Held(Some Some);
record struct Deep(Path Path, int Size);
record struct Cell(int X, Bat? Bat);
static class Tools
{
    static void Show(Bat bat, Slime slime, IActor actor, IOther other, Path path, Held held, Deep deep, Cell cell, Some? maybe, int? a, long? b)
    {
        _ = bat == slime; //! ==
        _ = bat == actor;
        _ = bat == other; //! ==
        _ = actor == other; //! ==
        _ = path == path; //! List<int>
        _ = held == held;
        _ = deep == deep; //! List<int>
        _ = cell == cell;
        _ = maybe == maybe; //! Some
        _ = maybe == null;
        _ = a == b;
        _ = a == 3;
    }
}
//---- the keys of a dictionary, and what is in a set
union Some(int, string);
union Bad(int, List<int>);
record struct Path(List<int> Steps);
record struct Box<T>(T One);
static class Tools
{
    static void Show(List<List<int>> lists, List<Path> paths, List<int> numbers)
    {
        Dictionary<Some, int> a = [];
        Dictionary<Bad, int> b = []; //! List<int>
        HashSet<Path> c = []; //! List<int>
        HashSet<int?> d = [];
        HashSet<Box<int>> e = [];
        HashSet<Box<Path>> f = []; //! List<int>
        _ = lists.Contains([1]); //! List<int>
        _ = paths.Contains(new Path([])); //! List<int>
        _ = numbers.Contains(3);
    }
}
//---- a method that asks for a key inside
record struct Path(List<int> Steps);
static class Tools
{
    static bool Has<T>(List<T> all, T one) => all.Contains(one);
    static bool A(List<Path> paths, Path path) => Has(paths, path); //! List<int>
    static bool B(List<int> all) => Has(all, 3);
}
//---- keys that come with filling in
record struct Path(List<int> Steps);
static class Tools
{
    static int Count<T>(List<T> all)
    {
        HashSet<T> set = [];
        foreach (var one in all) set.Add(one);
        return set.Count;
    }
    static int A(List<int> all) => Count(all);
    static int B(List<Path> all) => Count(all); //! List<int>
}
//---- what has an order
enum Kind { Bat, Slime }
class Bat { public int Hp = 3; public Kind Kind = Kind.Bat; public string Name = "a"; }
record struct Cell(int X);
static class Tools
{
    static void Show(List<Bat> bats, List<Cell> cells)
    {
        _ = bats.OrderBy(bat => bat.Hp);
        _ = bats.OrderBy(bat => bat.Kind);
        _ = bats.OrderBy(bat => bat.Name);
        _ = bats.OrderBy(bat => bat.Hp > 3);
        _ = bats.OrderBy(bat => bat); //! Bat
        _ = bats.OrderBy(bat => new Cell(bat.Hp)); //! Cell
    }
}
//---- what has a text
class Bat { }
union Some(int, string);
record struct Cell(int X, string Name);
record struct Held(Cell Cell, bool IsOpen);
record struct Bad(int X, int? Y);
record struct Worse(Bad Bad);
static class Tools
{
    static void Show(Bat bat, Some some, Cell cell, Held held, Bad bad, Worse worse, List<int> all, int? a)
    {
        _ = $"{cell} {held}";
        _ = $"{bat}"; //! Bat
        _ = $"{some}"; //! Some
        _ = $"{bad}"; //! int?
        _ = $"{worse}"; //! int?
        _ = $"{all}"; //! List<int>
        _ = $"{a}"; //! null
        _ = $"{null}"; //! null
        _ = $"{[1]}"; //! [ ]
    }
}
//---- the form of a number
enum Kind { Bat }
static class Tools
{
    static void Show(int n, long l, byte b, float f, double d, string text, Kind kind, bool isOpen, int? a)
    {
        _ = $"{f:F2} {d:F0} {n:D3} {l:X1} {b:X2} {n:D9} {d:F99}";
        _ = $"{f:D3}"; //! F
        _ = $"{d:X2}"; //! F
        _ = $"{n:F2}"; //! int
        _ = $"{text:D3}"; //! string
        _ = $"{kind:D1}"; //! Kind
        _ = $"{isOpen:D1}"; //! bool
        _ = $"{a:D1}"; //! null
    }
}
