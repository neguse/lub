//---- an order for values without one
record struct Cell(int X, int Y);
static class Cells
{
    static List<Cell> Sorted(List<Cell> cells) => cells.OrderBy(cell => cell); //! Cell
    static bool Less(Cell a, Cell b) => a < b; //! <
}
//---- a list as a key
class Shelf { Dictionary<List<int>, int> sizes = []; } //! List<int>
//---- a value with a list inside as a key
record struct Path(List<int> Steps);
class Shelf { HashSet<Path> paths = []; } //! Path
//---- a value with a list inside that is compared
record struct Path(List<int> Steps);
static class Paths { static bool Same(Path a, Path b) => a == b; } //! List<int>
//---- text of what has none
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
