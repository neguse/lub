//---- the types that a call does not say
class Bat : IActor { public void Act() { } }
class Slime : IActor { public void Act() { } }
interface IActor { void Act(); }
interface IBox<T> { T Get(); }
class Box : IBox<int> { public int Get() => 3; }
static class Tools
{
    static T Pick<T>(T one, T other) => one;
    static T First<T>(List<T> all, T other) => all[0];
    static List<T> None<T>() => [];
    static R Turn<T, R>(T one, Func<T, R> turn) => turn(one);
    static T Open<T>(IBox<T> box) => box.Get();
    static int Size<T>(T one, int by) => by;

    static void Show(int n, long l, float f, string text, Bat bat, Slime slime, IActor actor, List<int> all, List<Bat> bats, Box box, int? maybe)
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
        _ = Open(box); //! T
        _ = Open<int>(box);
        _ = Pick<int>(n, l); //! long
        _ = Pick<int, int>(n, n); //! 1 type
        _ = Size<string>(n, n); //! int
        _ = Pick<Shelf>(n, n); //! Shelf
        _ = Size([], 3); //! [ ]
        _ = Size('a', 3); //! character
        _ = n.Turned<int>(); //! Turned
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
