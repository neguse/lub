//---- making things
class A
{
    static void B()
    {
        var c = new(); //! behind new stands the type
        var d = new { X = 1 }; //! behind new stands the type
        var e = new int[3]; //! there are no arrays
        var f = new[] { 1, 2 }; //! there are no arrays
        var g = new int[] { 1 }; //! there are no arrays
        var h = new List<int> { 1, 2 }; //! Name = value
        var i = new Dictionary<int, int> { [1] = 2 }; //! Name = value
        var j = new Enemy(1) { Hp = 2 }; //! there are no constructors
        var k = new Enemy; //! behind the type stands ( )
        var l = c with { }; //! changes at least one part
        var m = new Cave.World { }; //! a name of one word
        var n = new uint(); //! there is no uint
        var o = stackalloc int[3]; //! there is no stackalloc
        var p = new Enemy { Hp = 1; Mp = 2 }; //! expected }
        var q = [1; 2]; //! expected ]
        var r = [,]; //! expected a value
        var s = new Enemy { Hp: 1 }; //! Name = value
        var t = [with(capacity: 3), 1]; //! expected a value
    }
}
//---- words that only C# has
class A
{
    static void B(int c)
    {
        var d = typeof(A); //! there is no typeof
        var e = sizeof(int); //! there is no sizeof
        var f = nameof(c); //! there is no nameof
        var g = c as A; //! there is no as
        var h = default; //! there is no default
        var i = default(int); //! there is no default
        var j = checked(c + 1); //! there is no checked
        var k = await c; //! there is no await
        var l = base.B(); //! there is no base
        var m = global::A.B; //! there is no global
        var n = ref c; //! there is no ref
        var o = delegate(int a) { }; //! there is no delegate
        var p = from a in c select a; //! there are no queries
        var q = string.Format("a", c); //! there is no Format in string
        var r = string.Empty; //! there is no Empty in string
        var s = char.IsDigit(c); //! there is no char
        var t = bool.Parse(c); //! there is no Parse in bool
        var u = object.Equals(c, c); //! there is no object
        var v = int; //! expected a value
        var w = _ + 1; //! _ is no name
        var x = __arglist(c); //! __arglist is a word of the C# compiler
        var y = __makeref(c); //! __makeref is a word of the C# compiler
        var z = __reftype(c); //! __reftype is a word of the C# compiler
        c = __refvalue(c, int); //! __refvalue is a word of the C# compiler
        c = Cave.Grid<int>.Make(3); //! nothing stands in front of the name of a type
    }
}
//---- casts
class A
{
    static void B(int c)
    {
        var d = (A)c; //! a cast makes only one kind of number
        var e = (string)c; //! a cast makes only one kind of number
        var f = (bool)c; //! a cast makes only one kind of number
        var g = (uint)c; //! there is no uint
        var h = (char)c; //! there is no char
        var i = (object)c; //! there is no object
        var j = (A)"a"; //! a cast makes only one kind of number
        var k = (List<int>)c; //! a cast makes only one kind of number
        var l = (int?)c; //! a cast makes only one kind of number
        var la = (Gfx.Format)c; //! a cast makes only one kind of number
        var m = (A)new A { }; //! a cast makes only one kind of number
        var n = (A)!c; //! a cast makes only one kind of number
        var o = (A)(c); //! a cast makes only one kind of number
    }
}
//---- functions
class A
{
    static void B(int c)
    {
        var d = x => x; //! a lambda can stand only as an argument
        var e = (x, y) => x; //! a lambda can stand only as an argument
        var f = () => 1; //! a lambda can stand only as an argument
        Each(x => { return x; }); //! a lambda is one expression
        Each((int x) => x); //! the parameters of a lambda have no types
        Each((int x, int y) => x); //! the parameters of a lambda have no types
        Each(_ => 1); //! _ is no name
        Each(static x => x); //! expected a value
        Each(async x => x); //! there is no async
        Each(ref c); //! there is no ref
        Each(out var g); //! there is no out
        Each(out c); //! there is no out
        Each(in c); //! there is no in
        Each(x => c = x); //! an assignment is a statement
        Each(x => c++); //! x++ and x-- are statements
        Each(x => throw new Exception("a")); //! a throw stands as a statement
        Each(delegate { return 1; }); //! there is no delegate
        Each(1)(2); //! what is called is a method
        d[0](1); //! what is called is a method
        (x => x)(1); //! a lambda can stand only as an argument
        "a"(1); //! what is called is a method
        Each(,1); //! expected a value
        Each(1,); //! expected a value
        Each(x x); //! expected )
        Each(1 //! expected )
            ;
    }
}
//---- values in ( )
class A
{
    static void B(int c)
    {
        var d = (x: 1, y: 2); //! the parts of a tuple get their names from its type
        var e = (); //! expected a value
        var f = (1, ); //! expected a value
        var h = c); //! expected ;
        var g = (c; //! expected )
        var i = c[; //! expected a value
        var j = c[1, 2, 3]; //! expected ]
        var k = c[]; //! expected a value
        var l = c.; //! the name
        var m = c.Of<int>; //! expected
        var n = c ? 1; //! expected :
        var o = c ?; //! expected a value
        var p = c ? 1 : ; //! expected a value
        var q = c +; //! expected a value
        var r = c c; //! expected ;
        var s = A<int>[0]; //! beginning of type arguments
    }
}
//---- is
class A
{
    static bool B(int c) => c is 1; //! a value is compared with ==
    static bool C(int c) => c is -1; //! a value is compared with ==
    static bool D(int c) => c is "a"; //! a value is compared with ==
    static bool E(int c) => c is true; //! a value is compared with ==
    static bool F(int c) => c is null; //! x == null
    static bool G(int c) => c is not null; //! x == null
    static bool H(int c) => c is Side.Left; //! a value is compared with ==
    static bool I(int c) => c is > 1; //! no patterns with < and >
    static bool J(int c) => c is var d; //! a new name is made with var
    static bool K(int c) => c is { }; //! x != null
    static bool L(int c) => c is { X: 1 } d; //! between these { } stands nothing
    static bool M(int c) => c is Hit { X: 1 }; //! expected ;
    static bool N(int c) => c is Hit(1); //! expected ;
    static bool O(int c) => c is Hit _; //! leave out the _
    static bool P(int c) => c is Hit h or Miss; //! gives no name
    static bool Q(int c) => c is Hit or Miss m; //! without a name
    static bool R(int c) => c is not not Hit; //! at most one not
    static bool S(int c) => c is not Hit or Miss; //! write `x is not Hit && x is not Miss`
    static bool T(int c) => c is not Hit or Miss or Late; //! write `x is not Hit && x is not Miss && x is not Late`
    static bool U(int c) => c is Hit and Miss; //! there is no and
    static bool V(int c) => c is (Hit); //! expected
    static bool W(int c) => c is []; //! no patterns for a List
    static bool X(int c) => c is int[]; //! there are no arrays
    static bool Y(int c) => c is int?; //! expected
    static bool Z(int c) => c is; //! expected a type
}
//---- a name in ( ) is a type to C# when with comes
record struct Cell(int X, int Y);
class Held
{
    public Cell Cell = new Cell(1, 2);
    Cell A(Cell c) => (c) with { X = 3 }; //! take the ( ) away
    Cell C(Held held) => (held.Cell) with { X = 3 }; //! take the ( ) away
}
//---- < and > in a tuple, where C# reads a<b, c> d as a new variable
class A
{
    static void B(int a, int b, int c, int d, Grid<int> e)
    {
        var (f, g, h) = (a < b, c > d, true); //! C# reads this < as the beginning of type arguments
        var (i, j, k) = (true, a < b, c > d); //! C# reads this < as the beginning of type arguments
        var (l, m, n, o) = (1, a < b, c > d, 2); //! C# reads this < as the beginning of type arguments
        var (p, q, r, s) = (a < b, c < d, a >> b, 1); //! C# reads this < as the beginning of type arguments
        var (t, u, v) = (Limits.Low < b, c > d, 1); //! C# reads this < as the beginning of type arguments
    }
}
//---- from is the beginning of a query
class A { static Range B(Range from) => from with { C = 1 }; } //! another name
