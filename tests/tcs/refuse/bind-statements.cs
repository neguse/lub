//---- locals without a type of their own
static class Tools
{
    static void Show(bool isOpen)
    {
        var a = null; //! null
        var b = []; //! [ ]
        var c = isOpen ? 1 : null; //! two sides
        var d = isOpen switch { true => 1, false => "a" }; //! arms
        var e = (1, null); //! tuple
        int f = "3"; //! string
        List<int> g = [1, "a"]; //! string
        Shelf h = 3; //! Shelf
        _ = f + h + 3;
    }
}
//---- what gets a value
enum Size { Small, Big }
class Bat { public int Hp = 3; public int Bite() => 3; }
static class Tools
{
    static int now = 3;
    static void Show(Bat bat, List<int> all, Dictionary<string, int> map, Grid<int> grid, int one)
    {
        bat.Hp = 4;
        all[0] = 3;
        map["a"] = 3;
        grid[1, 2] = 3;
        now = 4;
        one = 5;
        bat.Hp = "4"; //! string
        all["a"] = 3; //! string
        map[3] = 3; //! int
        grid[1] = 3; //! 2 values
        all[1, 2] = 3; //! 1 value
        bat.Size = 3; //! Size
        nowhere = 3; //! nowhere
        bat[0] = 3; //! [ ]
        all.Count = 3; //! only read
        bat.Bite = 3; //! Bite
        Bat.Hp = 3; //! Hp belongs to a value of the type Bat, not to the type
        Bat.Hp++; //! Hp belongs to a value of the type Bat, not to the type
        Bat = bat; //! Bat
        Size.Small = Size.Big; //! Small is a name of an enum
        Enum.Small = 3; //! Enum has only Enum.GetValues<E>()
        Enum.Small++; //! Enum has only Enum.GetValues<E>()
    }
}
//---- += with a kind of number that does not fit
class Bat { public int Hp = 3; }
static class Tools
{
    static void Show(Bat bat, int n, long l, byte b, float f, bool isOpen, string text)
    {
        n += 1.5f; //! float
        n += l; //! long
        b += n; //! int
        b += 300; //! int
        b += 1;
        b <<= 9;
        b += b;
        f += 1.5; //! double
        l += n;
        f += n;
        l <<= n;
        n <<= l; //! <<
        n &= isOpen; //! &
        isOpen &= isOpen;
        isOpen += 1; //! +
        text += "a"; //! $"
        text++; //! string
        isOpen--; //! bool
        bat.Hp += 1.5f; //! float
        bat++; //! Bat
        n /= 0;
    }
}
//---- conditions that are no bool
static class Tools
{
    static void Show(int n, string text)
    {
        if (n) { } //! int
        while (text) { } //! string
        for (var i = 0; n; i++) { } //! int
        _ = n ? 1 : 2; //! int
        _ = !n; //! !
        _ = n && true; //! int
        _ = true || text; //! string
    }
}
//---- what foreach walks
class Bag { public List<int> Items() => []; }
static class Tools
{
    static (int Low, int High) Range() => (1, 2);
    static void Show(Dictionary<string, int> map, HashSet<int> set, Queue<int> queue, Bag bag, List<int> all)
    {
        foreach (var one in map) { } //! .Pairs()
        foreach (var one in set) { } //! .Items()
        foreach (var one in queue) { } //! .Items()
        foreach (var one in bag) { } //! Bag
        foreach (var one in 3) { } //! int
        foreach (var one in Range()) { } //! List
        foreach (var one in [1, 2]) { } //! [ ]
        foreach (var one in all) one = 3; //! one
        foreach (var one in all) one++; //! one
        foreach (var (key, value) in map.Pairs()) key = ""; //! key
        foreach (var (a, b) in all) { } //! int
        foreach (var (a, b, c) in map.Pairs()) { } //! 2 parts
    }
}
//---- a loop variable that a lambda reads and changes
static class Tools
{
    static List<int> Show(List<int> all) => all.Select(one => one + more); //! more
}
//---- a section that goes on
static class Tools
{
    static int Show(int n)
    {
        switch (n)
        {
            case 1: //! break
                n = 3;
            case 2: //! break
                if (n > 3) break;
            default: //! break
                while (n > 3) n--;
        }
        return n;
    }
}
//---- a jump without anything around it
static class Tools
{
    static void Show(bool isOpen)
    {
        if (isOpen) break; //! break
        if (isOpen) continue; //! continue
        switch (isOpen)
        {
            case true: continue; //! continue
            case false: break;
        }
    }
}
//---- the text of a bug
static class Tools
{
    static void Show() { throw new Exception(3); } //! int
    static int A(int? a) => a ?? throw new Exception(null); //! null
}
//---- a throw of what is no Exception
class Bat { }
static class Tools { static Exception? now = null; } //! Exception
//---- a part of a tuple that is left out
static class Tools
{
    static void Show()
    {
        var (a, a) = (1, 2); //! a
        var (b, c) = (1, null); //! part of the tuple
        var (d, e) = Show(); //! nothing
    }
}
