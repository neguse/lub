// Which type and which value comes out where several could: ? :, switch, ??, unions, T? and [ ].
namespace BindChoices;

interface INamed { string Name(); }
class Dog : INamed { public string Name() => "dog"; public int Legs = 4; }
class Cat : INamed { public string Name() => "cat"; }
union Pet(Dog, Cat, int);
union Outer(Pet, string);
record struct Cell(int X, float Y = 2.5f, int? Z = null, string Name = "cell", Side Side = Side.Right);
record struct Edge(int Side, Side Other = Side.Right, int Most = Edge.Top) { const int Top = 3; }
enum Side { Left, Right }

static class OfInt { public static string Kind(this int n) => "int"; }
static class OfByte { public static string Kind(this byte n) => "byte"; }

static class Program
{
    static int calls = 0;
    static bool Yes() { calls++; return true; }
    static bool No() { calls++; return false; }
    static int? None() => null;
    static int? Some(int n) => n;
    static string Of(Pet pet) => pet switch { Dog d => $"dog{d.Legs}", Cat => "cat", int n => $"n{n}" };
    static string Deep(Outer? outer) => outer switch { null => "null", string s => s, Pet pet => Of(pet) };
    static string Size(long l) => $"long {l}";
    static string Show(double d) => $"{d}";
    static T Same<T>(T one, T other, bool isFirst) => isFirst ? one : other;
    static int Count(List<int> all) => all.Count;
    static string Left(int n, Side side = Side.Right, int? most = null, string text = "x") => $"{n} {side} {most ?? -1} {text}";
    static float Half(bool isFloat, int n) => isFloat ? 0.5f : n;

    static void Sides()
    {
        var a = Yes() ? 1 : 2.5;
        var b = No() ? 1 : 2L;
        long c = Yes() ? int.MaxValue : 0;
        double d = No() ? 1 : 16777217;
        float e = Yes() ? 16777217 : 1.5f;
        int? f = No() ? 3 : null;
        int? g = Yes() ? 3 : null;
        double? h = Yes() ? 3 : 4.5;
        Console.WriteLine($"{a} {b} {c} {d} {e} {f ?? -1} {g ?? -1} {h ?? -1} {Half(false, 3)}");
        INamed one = Yes() ? new Dog { } : new Cat { };
        INamed two = No() ? new Dog { } : new Cat { };
        var three = Yes() ? one : new Dog { };
        Console.WriteLine($"{one.Name()} {two.Name()} {three.Name()} {calls}");
        List<int> list = No() ? [1] : [2, 3];
        var other = Yes() ? list : [];
        Console.WriteLine($"{list.Count} {other.Count} {Count(No() ? [] : list)}");
        byte small = 3;
        byte picked = Yes() ? small : (byte)4;
        Console.WriteLine($"{picked} {(No() ? small : 300)}");
        var chain = No() ? 1 : No() ? 2 : 3.5f;
        Console.WriteLine($"{chain}");
        Pet pet = Yes() ? new Dog { } : 7;
        Console.WriteLine(Of(pet));
        Console.WriteLine(Deep(Yes() ? pet : "text"));
    }

    static void Arms()
    {
        for (var i = 0; i < 4; i++)
        {
            var a = i switch { 0 => 1, 1 => 2L, _ => 3 };
            var b = i switch { 0 => 1, 1 => 0.5f, 2 => 7L, _ => 2.25 };
            int? c = i switch { 0 => null, 1 => 5, _ => Some(i) };
            Pet d = i switch { 0 => new Cat { }, 1 => 8, _ => new Dog { } };
            List<string> e = i switch { 0 => [], 1 => ["a"], _ => ["b", $"{i}"] };
            INamed f = i switch { 0 => new Cat { }, _ => new Dog { } };
            Console.WriteLine($"{a} {b} {c ?? -1} {Of(d)} {e.Join("+")} {f.Name()}");
        }
        Console.WriteLine(Size(1 switch { 1 => 3, _ => 4 }));
        Console.WriteLine(Show(2 switch { 1 => 3, _ => 4 }));
        // An int by itself, and a byte where one is wanted.
        var small = (byte)7;
        byte? none = null;
        byte one = calls switch { 0 => 200, _ => 2 switch { 1 => small, _ => 3 } };
        List<byte> bytes = [calls switch { 0 => 1, _ => small }, one];
        Console.WriteLine($"{one} {bytes.Select(x => $"{x}").Join(" ")} {(none ?? (calls switch { 0 => 1, _ => small })).Kind()} {(none ?? (calls switch { 0 => 1, _ => 256 })).Kind()}");
        Console.WriteLine($"{(calls switch { 0 => 1, _ => small }).Kind()} {(none ?? calls).Kind()} {(none ?? 5).Kind()} {(none ?? 256).Kind()}");
    }

    static void Missing()
    {
        long wide = 9;
        byte? small = null;
        byte filled = small ?? 7;
        var asInt = small ?? 300;
        int? both = None() ?? Some(4);
        var asLong = None() ?? wide;
        var asDouble = None() ?? 0.5;
        Console.WriteLine($"{filled} {asInt} {both ?? -1} {asLong} {asDouble} {None() ?? None() ?? 6}");
        INamed? pet = null;
        INamed there = pet ?? new Cat { };
        Dog? dog = null;
        INamed either = dog ?? there;
        Console.WriteLine($"{there.Name()} {either.Name()} {pet == null} {pet == there} {there == there}");
        int? x = 3;
        long? y = 3;
        Console.WriteLine($"{x == y} {x == 3} {3L == x} {x != None()} {None() == None()} {x == 3.0}");
        Pet? none = null;
        Pet? some = new Dog { };
        Console.WriteLine($"{none is Dog} {some is Dog} {some is Dog d && d.Legs == 4} {some is not int} {none is not int} {none == null}");
        Console.WriteLine($"{new Edge(7)}");
        Cell cell = new Cell(1);
        Cell? maybe = cell with { Z = 4 };
        Console.WriteLine($"{cell.Name} {cell.Side} {cell.Y} {cell.Z ?? -1} {(maybe is { } m ? m.Z ?? 0 : -2)} {maybe == cell} {maybe != null}");
        Console.WriteLine($"{Same(1, 2L, true)} {Same(there, new Dog { }, false).Name()} {Same<int?>(1, null, false) ?? -1} {Same(None(), 5, false) ?? -1}");
    }

    static void Unions()
    {
        Outer a = "text";
        Pet five = 5;
        Outer b = five is int n ? $"{n}" : "no";
        Pet inner = new Cat { };
        Outer c = inner;
        Outer? d = c;
        Outer? e = null;
        Console.WriteLine($"{Deep(a)} {Deep(b)} {Deep(c)} {Deep(d)} {Deep(e)}");
        List<Pet> pets = [new Dog { }, 3, inner];
        Console.WriteLine(pets.Select(pet => Of(pet)).Join(","));
        List<Pet?> holes = [null, 4, inner, new Dog { }];
        Console.WriteLine(holes.Select(hole => hole is { } pet ? Of(pet) : "-").Join(","));
    }

    static void Main()
    {
        Sides();
        Arms();
        Missing();
        Unions();
        Console.WriteLine($"{Left(1)}, {Left(2, text: "y")}, {Left(3, most: 4)}, {Left(5, Side.Left)}");
        Console.WriteLine($"{(Side.Left < Side.Right ? "less" : "more")} {Side.Left == Side.Right} {calls}");
    }
}
