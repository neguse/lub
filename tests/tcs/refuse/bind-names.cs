//---- a type that is not there
class Bag { Shelf shelf = new Shelf { }; } //! there is no type Shelf //! there is no type Shelf
//---- an unknown type is said once, not again where it is used
static class Bags
{
    static Bag Make() => new Bag { }; //! there is no type Bag //! there is no type Bag
    static int Size() => Make().Size + 1;
    static bool IsSame() => Make() == Make();
}
//---- a type out of a namespace that is not used
class Bag { Parsed? file = null; } //! there is no type Parsed
//---- a namespace as a type
namespace Caves;

class Bag { Caves? cave = null; } //! namespace
//---- a member that is not there
class Bag { public int Size = 3; }
record struct Cell(int X, int Y);
static class Bags
{
    static int Weight(Bag bag) => bag.Weight; //! Weight
    static int Depth(Cell cell) => cell.Z; //! Z
    static int Call(Bag bag) => bag.Weigh(); //! Weigh
    static int Shared() => Bags.Most; //! Most
    static int Name() => size; //! size
    static int Method() => Weigh(3); //! Weigh
}
//---- a member that nobody else can see
class Bag
{
    int size = 3;
    int Weigh() => size;
    static int count = 0;
}
static class Bags
{
    static int Size(Bag bag) => bag.size; //! size
    static int Weigh(Bag bag) => bag.Weigh(); //! Weigh
    static int Count() => Bag.count; //! count
    static Bag Make() => new Bag { size = 4 }; //! size
}
//---- a type that the library has for itself
using TinyInside;

class Chain { Link? first = null; } //! Link is a name that only the library uses
//---- what the library has for itself is not there for a game
static class Bags
{
    static int Weigh(Dictionary<string, int> counts) => counts.Find("gold"); //! has no method Find
    static int Depth(Dictionary<string, int> counts) => counts.links.Count; //! has no links
    static void Fill(Dictionary<string, int> counts)
    {
        counts.values = []; //! has no values
        counts.Set("gold", 3); //! has no method Set
    }
}
//---- a parameter hides the type parameter
static class Bags { static int Count<T>(List<T> T) => 3; } //! T
class Bag<T> { int Count(int T) => T; } //! T is a type parameter
//---- a local hides the type parameter
static class Bags
{
    static int Count<T>(List<T> all)
    {
        var T = 3; //! T
        return T;
    }
}
//---- a type parameter with the name of a member, of the type and of another type parameter
class Bag<Size> { public int Size = 3; } //! Size
class Shelf<Shelf> { } //! Shelf
class Box<T> { public int Count<T>(T one) => 1; } //! T
class Pair<T, T> { } //! T
//---- a type parameter of a method with the name of a member and of the type
class Cave
{
    public int Depth = 3;
    static int Most() => 9;
    int A<Depth>(Depth one) => 1; //! Depth is a member of Cave
    static int B<Most>(Most one) => 1; //! Most is a member of Cave
    static int C<C>(C one) => 1; //! C is a member of Cave
    static int D<Cave>(Cave one) => 1; //! Cave is the name of the type itself
}
//---- a type parameter with the name of a parameter of a type
record struct Two<T>(int T); //! T
//---- two parameters with one name
static class Bags { static int Sum(int a, int a) => 3; } //! a
//---- a local with the name of a parameter
static class Bags
{
    static int Size(int size)
    {
        var size = 3; //! size
        return size;
    }
}
//---- the block inside comes first
static class Bags
{
    static void Show()
    {
        for (var i = 0; i < 3; i++) { }
        var i = 3; //! i
        _ = i;
    }
}
//---- the name stands for a type or a member above its local
enum Kind { Bat }
class Dog { }
union Pet(Dog, int);
static class Bags
{
    static int count = 0;
    static void Ask(Pet pet)
    {
        if (pet is not Dog) return;
        var Dog = 3; //! Dog
    }
    static bool Any(Pet pet)
    {
        var isAny = pet is Dog or int;
        var Dog = 3; //! Dog
        return isAny;
    }
    static int Which(Pet pet)
    {
        var which = pet switch { Dog or int => 1 };
        var Dog = which; //! Dog
        return Dog;
    }
    static void Sections(Pet pet)
    {
        switch (pet)
        {
            case Dog: break;
            case int: break;
        }
        var Dog = 3; //! Dog
    }
    static void Names()
    {
        foreach (var kind in Enum.GetValues<Kind>()) { }
        var Enum = 3; //! Enum
    }
    static void Fields()
    {
        count = 3;
        var count = 4; //! count
    }
    // Behind an `is` alone C# only looks for a type.
    static bool Is(Pet pet)
    {
        var isDog = pet is Dog;
        var Dog = 3;
        return isDog && pet is Dog;
    }
}
//---- a pattern gives a name that is there
static class Bags
{
    static int Size(int? size, int count)
    {
        if (size is { } count) return count; //! count
        return 0;
    }
}
//---- a name out of the condition of a loop
static class Bags
{
    static int Size(int? size)
    {
        while (size is { } count) return count;
        return count; //! count
    }
}
//---- a name out of the body of an if
static class Bags
{
    static int Size(int? size, bool isOpen)
    {
        if (isOpen) _ = size is { } count;
        return count; //! count
    }
}
//---- a name from the line of a switch
static class Bags
{
    static int Size(int? size)
    {
        var most = size switch { { } count => count, null => 0 };
        return most + count; //! count
    }
}
//---- the name of a pattern in another section
union Bag(int, string);
static class Bags
{
    static int Size(Bag bag)
    {
        switch (bag)
        {
            case int size: return size;
            case string text: return size; //! size
        }
        return 0;
    }
}
//---- two sections with one local
static class Bags
{
    static int Size(bool isOpen)
    {
        switch (isOpen)
        {
            case true:
                var size = 3;
                return size;
            case false:
                var size = 4; //! size
                return size;
        }
        return 0;
    }
}
//---- the local of another section
static class Bags
{
    static int Size(bool isOpen)
    {
        switch (isOpen)
        {
            case true:
                var size = 3;
                return size;
            case false:
                size = 4; //! size
                return 3;
        }
        return 0;
    }
}
//---- the parameters of a lambda with one name
static class Bags { static List<int> Sums(List<int> all) => all.SelectTwo((a, a) => 3); } //! SelectTwo //! already
static class Pairs { static int Fold(Func<int, int, int> add) => add(1, 2); static int Three() => Fold((a, a) => 3); } //! a
//---- a loop in a loop with its name
static class Bags
{
    static void Show(List<int> all)
    {
        outer: foreach (var a in all)
        {
            outer: foreach (var b in all) break outer; //! outer
        }
    }
}
//---- a loop behind another block with a loop of its name, and in another section of a switch
static class Bags
{
    static void Show(List<int> all)
    {
        foreach (var a in all)
        {
            inner: foreach (var b in all) break inner;
        }
        if (all.Count > 3)
        {
            inner: foreach (var b in all) break inner;
        }
        inner: foreach (var b in all) break inner; //! inner
        switch (all.Count)
        {
            case 1:
                one: foreach (var a in all) break one;
                break;
            default:
                one: foreach (var a in all) break one; //! one
                break;
        }
    }
}
//---- a local in its own value
enum Kind { Bat, Slime }
class Cave
{
    int hp = 3;
    void Show(List<int> all)
    {
        int n = n + 1; //! n has no value yet
        int count = all.Count(one => one == count); //! count has no value yet
        int hp = hp; //! hp has no value yet
        Kind Kind = Kind; //! Kind has no value yet
        int? some = all.FirstOrNull(one => one > 3) is { } some ? some : null; //! already a some //! some has no value yet
        _ = n + count + hp;
    }
    void Var()
    {
        var hp = hp; //! hp
        var Kind = Kind.Bat; //! Kind
    }
}
//---- a jump to a loop that is not there
static class Bags
{
    static void Show(List<int> all)
    {
        inner: foreach (var a in all) { }
        foreach (var a in all) break inner; //! inner
        foreach (var a in all) continue other; //! other
    }
}
//---- the object in a static method
class Bag
{
    int size = 3;
    int Weigh() => size;
    static int Size() => size; //! size
    static int Weight() => Weigh(); //! Weigh
    static Bag Me() => this; //! this
}
//---- static members through an object, and the others through the type
class Bag
{
    public int Size = 3;
    public static int Count = 0;
    public int Weigh() => Size;
    public static int Most() => 4;
}
static class Bags
{
    static int A(Bag bag) => bag.Count; //! Count
    static int B(Bag bag) => bag.Most(); //! Most
    static int C() => Bag.Size; //! Size
    static int D() => Bag.Weigh(); //! Weigh
}
//---- the name of a type with arguments, alone, is a value that is called the same
record struct Box<T>(T X)
{
    public static int Two() => 2;
    public int One() => 1;
}
union Held(Box<int>, string);
class Cave
{
    Box<int> Box = new Box<int>(3);
    int A() => Box.One() + Box.X + Box<int>.Two();
    int B() => Box.Two(); //! Two belongs to the type; write Box<int>.Two(...)
    static int C() => Box.Two(); //! Box belongs to an object
}
static class Caves
{
    static readonly Box<long> Box = new Box<long>(3);
    static int A() => Box.Two(); //! write Box<long>.Two(...)
    static int B(Box<int> Box) => Box.Two(); //! write Box<int>.Two(...)
    static int C(Held held) => held is Box<int> Box ? Box.Two() : 0; //! write Box<int>.Two(...)
    static int D(List<Box<int>> all)
    {
        foreach (var Box in all) return Box.Two(); //! write Box<int>.Two(...)
        return 0;
    }
    static Grid<int> E(Grid<int> Grid) => Grid.Make(2, 2, 0); //! write Grid<int>.Make(...)
}
//---- a method without its ( ), and a field that is called
class Bag
{
    public int Size = 3;
    public int Weigh() => Size;
    public static int Most() => 4;
    public static int all = 3;
    int Twice() => Size() * 2; //! Size is no method; without the ( ) it is a value
}
static class Bags
{
    static int A(Bag bag) => bag.Weigh; //! Weigh
    static int B() => Bag.Most + Bag.all(); //! Most //! all is no method; without the ( ) it is a value
    static int C(Bag bag) => bag.Size(); //! Size is no method; without the ( ) it is a value
    static int D(int size) => size(); //! size
}
//---- a method that is handed over without a lambda
static class Tools
{
    static int None() => 1;
    static int One(int a) => a;
    static int Three(int a, int b, int c) => a;
    static int Take(Func<int> f) => f();
    static int TakeOne(Func<int, int> f) => f(1);
    static int TakeThree(Func<int, int, int, int> f) => f(1, 2, 3);
    static int A() => Take(None); //! None is a method; it is called with ( ), and a lambda hands it over: () => None()
    static int B() => TakeOne(One); //! a lambda hands it over: x => One(x)
    static int C() => TakeThree(Three); //! a lambda hands it over: (x1, x2, x3) => Three(x1, x2, x3)
}
//---- what a value behind the = of a part can not read
record struct A(int X, int Y = X); //! X is a part, and the value behind a = reads none; write a literal, a const, or a calculation with them
record struct B(int X, int Y = X + 1); //! X is a part
record struct C(int X = X); //! X is a part
record struct D(int X, int Y = Top) { const int Top = 3; } //! write D.Top between the ( )
record struct E(int X, B Y = Top) { public static readonly B Top = new B(1, 2); } //! this has to be known before the program runs
record struct F(int X, int Y = Get) { public static int Get() => 3; } //! this has to be known before the program runs
//---- a method hides the type of its name
enum Kind { Bat, Slime }
class Enemy
{
    public Kind Kind() => Kind.Bat; //! hides the type Kind; give the method another name
    static bool Is(Kind kind) => kind == Kind.Bat; //! hides the type Kind; give the method another name
    static int Weigh() => 3;
    static int Weight() => Weigh.Bat; //! Weigh is a method; it is called with ( )
}
//---- a method with as many T's hides the type of its name
record struct Box<T>(T X) { public static int Two() => 2; }
union Held(Box<int>, string);
class Cave
{
    static int Box<T>(T x) => 1;
    int A() => Box<int>.Two(); //! Box is a method here, which hides the type Box
    int B(Held held) => held switch { Box<int> => 1, string => 2 }; //! Box is a member or a local here
    bool C(Held held) => held is not Box<int>; //! Box is a member or a local here
    bool D(Held held) => held is Box<int> or string; //! Box is a member or a local here
    bool E(Held held) => held is Box<int>;
    int F(Held held) => held switch { Box<int> box => box.X, string => 2 };
    int G() => Box(1) + Box<string>("");
    Box<int> H() => new Box<int>(3);
}
//---- a type where a value stands
enum Kind { Bat, Slime }
static class Kinds
{
    static Kind A() => Kind; //! Kind
    static int B(Kind kind) => kind == Kind ? 1 : 2; //! Kind
}
//---- a name of an enum that is not there
enum Kind { Bat, Slime }
static class Kinds
{
    static Kind A() => Kind.Ghost; //! Ghost
    static int B(Kind kind) => kind switch { Kind.Bat => 1, Kind.Ghost => 2, _ => 3 }; //! Ghost
}
//---- a type parameter as a value
static class Bags { static int A<T>(T one) => T.Count; } //! T
//---- two types with one short name are told apart
namespace Shop;

class List<T> { public int Size = 0; }
record struct Ware(int Price);
static class Shelf
{
    static List<string> Letters(string text) => text.Chars(); //! this is a TinySystem.List<string>, not a Shop.List<string>
    static Ware Priced(List<int> list) => list; //! this is a List<int>, not a Ware
}
