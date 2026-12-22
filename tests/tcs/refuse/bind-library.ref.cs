//---- parts that do not fit
internal static partial class Window { public static partial int Open(string title); }
internal static partial class Window { public static partial int Open(string title); } //! Open
//---- methods for several kinds of numbers that are not alike
static partial class Tools
{
    public static partial int Most(int a, int b);
    public static partial long Most(long a, long b);
    public static partial string Most(string a, string b); //! Most
    public static partial long Most(long a); //! Most
}
//---- one kind of number twice
static partial class Tools
{
    public static partial int Most(int a, int b);
    public static partial long Most(int a, int b); //! Most
}
//---- a number of an enum that has to be known
enum Key { None = 0, First = Other.Three } //! whole number
static class Other { public const int Three = 3; }
//---- a game that needs something to begin with
namespace Engine;

interface IGame
{
    void Init();
    void Frame(float dt);
}

class Game : IGame
{
    public required int Hp; //! required
    public void Init() { }
    public void Frame(float dt) { }
}

class Other<T> : IGame //! type parameters
{
    public void Init() { }
    public void Frame(float dt) { }
}
//---- a name of an enum behind the highest number
enum Key { Space = 32, Last = 2147483647, None } //! highest number
enum Side { Left = 2147483647, Right = -1, Both }
