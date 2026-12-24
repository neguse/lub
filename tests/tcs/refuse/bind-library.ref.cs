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
//---- two kinds that change in different ways: neither is the narrower one for Most(1, 1)
static class Tools
{
    public static int Most(int a, long b) => a;
    public static int Most(long a, int b) => b; //! already a Most
    public static float Most(float a, float b) => a; //! already a Most
}
//---- a byte: C# reads the 1 of Most(1) as an int
static class Tools
{
    public static int Most(byte a) => a;
    public static int Most(int a) => a; //! already a Most
}
//---- a kind of number in a List, with a ? and in what a Func takes
static class Tools
{
    public static int Most(List<int> all) => 1;
    public static int Most(List<float> all) => 2; //! already a Most
    public static int Least(int? a) => 1;
    public static int Least(long? a) => 2; //! already a Least
    public static int First(Func<int, int> f) => 1;
    public static int First(Func<float, int> f) => 2; //! already a First
    public static int Last(Func<int> f) => 1;
    public static int Last(int f) => 2; //! already a Last
    public static int Middle(int f) => 2;
    public static int Middle(Func<int> f) => 1; //! already a Middle
}
//---- another name of a parameter, a default in only one of them, and one that fewer can see
static class Tools
{
    public static int Most(int a) => a;
    public static int Most(long b) => 2; //! already a Most
    public static int Least(int a, int b = 1) => a;
    public static int Least(long a, long b) => 2; //! already a Least
    public static int First(int a) => a;
    internal static int First(long a) => 2; //! already a First
}
//---- methods of an object and of an interface
class Tool
{
    public int Most(int a) => a;
    public float Most(float a) => a; //! already a Most
}
interface ITool
{
    int Most(int a);
    float Most(float a); //! already a Most
}
//---- the kind of number in front of the point of an extension
static class Tools
{
    public static int Half(this int a, int b) => a / b;
    public static float Half(this float a, float b) => a / b; //! already a Half
}
//---- a member that only its type sees, from another type of the library
class Bag
{
    int hidden = 4;
    internal int Half = 2;
    internal static int Twice(Bag bag) => bag.hidden * 2;
}
static class Bags { public static int Weigh(Bag bag) => Bag.Twice(bag) + bag.Half + bag.hidden; } //! only Bag itself sees hidden
//---- an internal method of an object, which C# would take before an extension method of a game
class Bag { internal int Weigh() => 3; } //! an internal method is static
record struct Cell(int X) { internal int Weigh() => X; } //! an internal method is static
//---- an internal extension method, which C# would look at beside one of a game
static class Tools { internal static int Loud(this string text) => 1; } //! an internal method is static and no extension method
//---- a Func that may be missing is asked, and nothing else
static class Tools
{
    static int A(Func<int>? step) => step(); //! step may be null; take the Func out
    static int B(Func<int>? step) => Run(step); //! may be null
    static int C(Func<int>? step, Func<int> other) => Run(step ?? other); //! only called //! only called
    static void D(Func<int>? step) { step = null; } //! only called
    static Func<int>? E() => null; //! only as the type of a parameter
    static int Run(Func<int> step) => step();
}
//---- a library, where no program begins
static class Tools { static void Main() { } } //! Main is where a program begins
interface ITool { int Main(int a); } //! Main is where a program begins
//---- a number of an enum that has to be known
enum Key { None = 0, First = Other.Three } //! whole number
static class Other { public const int Three = 3; }
//---- a game that needs something to begin with
namespace Lub;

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
//---- two names of an enum with one number
enum Key { None = 3, First = 2, Second, Last = 0x03, Other = 9 } //! None has the number 3 already //! None has the number 3 already
//---- a name of an enum behind the highest number
enum Key { Space = 32, Last = 2147483647, None } //! highest number
enum Side { Left = 2147483647, Right = -1, Both }
